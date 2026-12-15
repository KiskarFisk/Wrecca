// Using, equipping, buying and selling items, plus the full-screen list these screens share.
static class Items
{
    static string Currency => Db.Game.Currency;

    // Apply a consumable to one target; returns what happened.
    public static string Apply(ItemDef it, Fighter t)
    {
        var parts = new List<string>();
        if (!t.Alive)
        {
            if (!it.Revive) return $"{t.Name} is down.";
            t.Hp = Math.Clamp(it.Hp, 1, t.Stat("hp"));
            parts.Add("gets back up");
        }
        else
        {
            if (it.Hp > 0) { int a = Math.Min(it.Hp, t.Stat("hp") - t.Hp); t.Hp += a; parts.Add($"recovers {a} HP"); }
            if (it.Damage > 0) { t.Hp = Math.Max(0, t.Hp - it.Damage); parts.Add($"takes {it.Damage} damage" + (t.Alive ? "" : " and falls")); }
        }
        if (it.Mp > 0 && t.Alive) { int a = Math.Min(it.Mp, t.Stat("mp") - t.Mp); t.Mp += a; parts.Add($"recovers {a} MP"); }
        return parts.Count == 0 ? $"Nothing happens to {t.Name}." : $"{t.Name} {string.Join(", ", parts)}.";
    }

    // Who a consumable can be used on: fallen heroes for revives, living ones otherwise, or living foes.
    public static List<Fighter> Targets(ItemDef it, List<Fighter> foes) => it.Target is "enemy" or "allEnemies"
        ? foes.Where(f => f.Alive).ToList()
        : Party.Heroes.Where(h => it.Revive ? !h.Alive : h.Alive).Cast<Fighter>().ToList();

    public static List<(string, Rgb)> Info(ItemDef it)
    {
        var rows = new List<(string, Rgb)> { (it.Name, Rgb.Yellow) };
        if (it.Desc != "") rows.Add((it.Desc, Rgb.White));
        rows.Add(("", Rgb.White));
        if (it.Kind == "equipment")
        {
            rows.Add(($"Equipment, {it.Slot}: " + string.Join(", ", (it.Stats ?? []).Select(kv => $"{kv.Value:+0;-0} {kv.Key}")), Rgb.Green));
            if (it.Classes != null) rows.Add(("Worn by: " + string.Join(", ", it.Classes.Select(c => Db.Classes[c].Name)), Rgb.White));
        }
        else if (it.Kind == "key") rows.Add(("Key item", Rgb.Blue));
        else if (it.Kind == "sphere") rows.Add(("Sphere: activates nodes on the sphere grid (T)", Rgb.Blue));
        else
        {
            var effects = new List<string>();
            if (it.Revive) effects.Add(it.Hp > 0 ? $"revives with {it.Hp} HP" : "revives");
            else if (it.Hp > 0) effects.Add($"restores {it.Hp} HP");
            if (it.Mp > 0) effects.Add($"restores {it.Mp} MP");
            if (it.Damage > 0) effects.Add($"deals {it.Damage} damage");
            var who = it.Target switch { "ally" => "one ally", "allAllies" => "the party", "enemy" => "one foe", _ => "all foes" };
            rows.Add(($"Use: {string.Join(", ", effects)} ({who})", Rgb.Green));
        }
        if (!Script.Met(it.If)) rows.Add(("It has lost its power.", Rgb.Red));
        if (it.Price > 0) rows.Add(($"Value: {it.Price} {Currency}", Rgb.White));
        return rows;
    }

    public static void Inventory()
    {
        int sel = 0;
        var msg = "";
        while (true)
        {
            var ids = Party.ItemIds.OrderBy(id => Db.Items[id].Kind).ThenBy(id => Db.Items[id].Name).ToList();
            var rows = ids.Select(id => ($"{Db.Items[id].Name,-22} x{Party.Count(id)}", Db.Items[id].Kind == "key" ? Rgb.Blue : Rgb.White)).ToList();
            int i = Pick($"Items      {Party.Gold} {Currency}", rows, k => [.. Info(Db.Items[ids[k]]), ("", Rgb.White), .. Gear()],
                "up/down select   Enter use or equip   Esc back", msg, ref sel);
            if (i == -1) return;
            if (i >= 0) msg = Use(ids[i]);
        }
    }

    static List<(string, Rgb)> Gear()
    {
        var rows = new List<(string, Rgb)> { ("Equipped", Rgb.Yellow) };
        foreach (var h in Party.Heroes)
            rows.Add(($"{h.Name}: " + (h.Equipped.Count == 0 ? "nothing" : string.Join(", ", h.Equipped.Select(kv => $"{kv.Key} {Db.Items[kv.Value].Name}"))), Rgb.White));
        return rows;
    }

    // Use or equip an item outside battle; returns a message for the screen.
    static string Use(string id)
    {
        var it = Db.Items[id];
        if (it.Kind == "key") return $"{it.Name} can't be used here.";
        if (it.Kind == "sphere") return $"{it.Name} is used on the sphere grid (T).";
        if (it.Kind == "equipment")
        {
            var wearers = Party.Heroes.Where(h => it.Classes == null || it.Classes.Contains(h.Def.Class)).ToList();
            if (wearers.Count == 0) return "No one can wear that.";
            var hero = PickHero($"Who equips {it.Name}?", wearers);
            if (hero == null) return "";
            if (hero.Equipped.TryGetValue(it.Slot!, out var old)) Party.AddItem(old, 1);
            hero.Equipped[it.Slot!] = id;
            Party.AddItem(id, -1);
            hero.Refresh();
            return $"{hero.Name} equips {it.Name}.";
        }
        if (!Script.Met(it.If)) return $"The {it.Name} has lost its power.";
        if (it.Target is "enemy" or "allEnemies") return $"{it.Name} is for battle.";
        var targets = Targets(it, []);
        if (targets.Count == 0) return "No one needs that.";
        if (it.Target == "ally")
        {
            var hero = PickHero($"Use {it.Name} on whom?", targets.Cast<Hero>().ToList());
            if (hero == null) return "";
            targets = [hero];
        }
        Party.AddItem(id, -1);
        return string.Join(" ", targets.Select(t => Apply(it, t)));
    }

    static Hero? PickHero(string title, List<Hero> heroes)
    {
        int sel = 0;
        var rows = heroes.Select(h => ($"{h.Name,-10} Lv {h.Level,-3} HP {h.Hp}/{h.Stat("hp")}  MP {h.Mp}/{h.Stat("mp")}", h.Alive ? Rgb.White : Rgb.Red)).ToList();
        int i = Pick(title, rows, k => HeroInfo(heroes[k]), "Enter choose   Esc back", "", ref sel);
        return i >= 0 ? heroes[i] : null;
    }

    static List<(string, Rgb)> HeroInfo(Hero h) =>
    [
        ($"{h.Name} the {h.Class.Name}", Rgb.Yellow),
        (string.Join("  ", h.Stats.Select(kv => $"{kv.Key} {kv.Value}")), Rgb.White),
        ("", Rgb.White),
        .. h.Equipped.Select(kv => ($"{kv.Key}: {Db.Items[kv.Value].Name}", Rgb.Green)),
    ];

    public static void Shop(string id)
    {
        bool selling = false;
        int sel = 0;
        var msg = "";
        int Price(string item) => selling ? Db.Items[item].Price / 2 : Db.Items[item].Price;
        while (true)
        {
            var ids = selling
                ? Party.ItemIds.Where(i => Db.Items[i].Kind != "key" && Db.Items[i].Price > 0).OrderBy(i => Db.Items[i].Name).ToList()
                : Db.Story.Shops![id];
            var rows = ids.Select(i => ($"{Db.Items[i].Name,-22}{Price(i),6} {Currency}" + (selling ? $"   x{Party.Count(i)}" : ""),
                selling || Party.Gold >= Price(i) ? Rgb.White : Rgb.Gray)).ToList();
            int k = Pick($"{(selling ? "Sell" : "Buy")}      {Party.Gold} {Currency}", rows,
                j => [.. Info(Db.Items[ids[j]]), ("", Rgb.White), ($"You have {Party.Count(ids[j])}.", Rgb.White)],
                $"Enter {(selling ? "sell" : "buy")}   Tab buy/sell   Esc leave", msg, ref sel);
            if (k == -1) return;
            if (k == -2) { (selling, sel, msg) = (!selling, 0, ""); continue; }
            var item = ids[k];
            var name = Db.Items[item].Name;
            if (selling) { Party.AddItem(item, -1); Party.Gold += Price(item); msg = $"Sold {name}."; }
            else if (Party.Gold < Price(item)) msg = $"Not enough {Currency}.";
            else { Party.Gold -= Price(item); Party.AddItem(item, 1); msg = $"Bought {name}."; }
        }
    }

    // A full-screen list with details of the selected row on the right. Returns the chosen index, -1 for Esc or -2 for Tab.
    static int Pick(string title, List<(string Text, Rgb Color)> rows, Func<int, List<(string, Rgb)>> detail, string help, string msg, ref int sel)
    {
        while (true)
        {
            sel = Math.Clamp(sel, 0, Math.Max(0, rows.Count - 1));
            Screen.Clear();
            Screen.Text(1, 0, title, Rgb.Yellow);
            Screen.Text(0, 1, new string('-', Screen.W), Rgb.Gray);
            if (rows.Count == 0) Screen.Text(3, 2, "(nothing)", Rgb.Gray);
            int listH = Screen.H - 5, top = Math.Max(0, sel - listH + 1);
            for (int i = top; i < rows.Count && i - top < listH; i++)
                Screen.Text(1, 2 + i - top, (i == sel ? "> " : "  ") + rows[i].Text, i == sel ? Rgb.Yellow : rows[i].Color);
            if (rows.Count > 0)
            {
                int dx = Screen.W / 2 + 2, y = 2;
                foreach (var (t, c) in detail(sel)) y += Math.Max(1, Screen.Wrap(dx, y, Screen.W - dx - 1, t, c));
            }
            Screen.Text(1, Screen.H - 2, help, Rgb.Gray);
            Screen.Text(1, Screen.H - 1, msg, Rgb.White);
            Screen.Present();
            switch (Screen.Key().Key)
            {
                case ConsoleKey.UpArrow or ConsoleKey.W: if (rows.Count > 0) sel = (sel + rows.Count - 1) % rows.Count; break;
                case ConsoleKey.DownArrow or ConsoleKey.S: if (rows.Count > 0) sel = (sel + 1) % rows.Count; break;
                case ConsoleKey.Enter or ConsoleKey.Spacebar: if (rows.Count > 0) return sel; break;
                case ConsoleKey.Escape or ConsoleKey.I: return -1;
                case ConsoleKey.Tab: return -2;
            }
        }
    }
}
