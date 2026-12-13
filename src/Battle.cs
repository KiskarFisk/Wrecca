enum Outcome { Won, Lost, Fled }

// Classic JRPG battle: foes drawn as ASCII art up top, the party below, everyone acting in speed order each round.
static class Battle
{
    static List<Enemy> _foes = [];
    static readonly List<string> _log = [];
    static Fighter? _active, _target;
    static List<string>? _menu;
    static int _menuSel;
    static Random _rng = new();

    public static Outcome Fight(string encounterId, Random rng)
    {
        _rng = rng;
        var enc = Db.Encounters[encounterId];
        _foes = enc.Enemies.Select((id, i) => new Enemy(Db.Enemies[id], Label(enc.Enemies, i))).ToList();
        _log.Clear();
        Log(string.Join(", ", _foes.Select(f => f.Name)) + " appear!");

        while (true)
        {
            var order = Party.Heroes.Cast<Fighter>().Concat(_foes).Where(f => f.Alive)
                .OrderByDescending(f => f.Stat("spd") + rng.Next(4)).ToList();
            foreach (var f in order)
            {
                if (!f.Alive) continue;
                f.Defending = false;
                if (f is Hero h) { if (HeroTurn(h, enc)) return Outcome.Fled; }
                else { EnemyTurn(f); Draw(); Thread.Sleep(450); }

                if (_foes.All(e => !e.Alive)) { Victory(); return Outcome.Won; }
                if (Party.Heroes.All(e => !e.Alive)) { Log("The party has fallen..."); Pause(); return Outcome.Lost; }
            }
        }
    }

    // "Slime" alone, or "Slime A", "Slime B" when there are several.
    static string Label(List<string> ids, int i)
    {
        var name = Db.Enemies[ids[i]].Name;
        return ids.Count(x => x == ids[i]) == 1 ? name : $"{name} {(char)('A' + ids.Take(i).Count(x => x == ids[i]))}";
    }

    // Returns true if the party ran away.
    static bool HeroTurn(Hero h, EncounterDef enc)
    {
        _active = h;
        try
        {
            while (true)
            {
                switch (Choose(["Attack", "Skill", "Defend", "Run"]))
                {
                    case 0:
                        if (Act(h, Db.Skills["attack"])) return false;
                        break;
                    case 1:
                        var list = h.Skills.Where(s => s != "attack").ToList();
                        if (list.Count == 0) { Log($"{h.Name} knows no skills yet."); break; }
                        int pick = Choose(list.Select(id => $"{Db.Skills[id].Name,-14}{Db.Skills[id].Mp,3} MP").ToList());
                        if (pick < 0) break;
                        var skill = Db.Skills[list[pick]];
                        if (skill.Mp > h.Mp) { Log("Not enough MP."); break; }
                        if (Act(h, skill)) return false;
                        break;
                    case 2:
                        h.Defending = true;
                        Log($"{h.Name} defends.");
                        return false;
                    case 3:
                        if (!enc.CanRun) { Log("There is no escape!"); break; }
                        if (_rng.Next(100) < RunChance()) { Log("The party escaped."); Pause(); return true; }
                        Log("Couldn't escape!");
                        return false;
                }
            }
        }
        finally { _active = null; }
    }

    // Pick targets for a hero's skill and use it; false if the player backed out.
    static bool Act(Fighter user, SkillDef s)
    {
        List<Fighter>? targets = s.Target switch
        {
            "enemy" => PickOne(Opponents(user)),
            "ally" => PickOne(Allies(user)),
            "allEnemies" => Opponents(user),
            "allAllies" => Allies(user),
            _ => [user],
        };
        if (targets == null) return false;
        Use(user, s, targets);
        return true;
    }

    static List<Fighter>? PickOne(List<Fighter> options)
    {
        int i = Choose(options.Select(o => o.Name).ToList(), sel => _target = options[sel]);
        _target = null;
        return i < 0 ? null : [options[i]];
    }

    static List<Fighter> Opponents(Fighter f) => (f is Hero ? _foes.Cast<Fighter>() : Party.Heroes).Where(x => x.Alive).ToList();
    static List<Fighter> Allies(Fighter f) => (f is Hero ? Party.Heroes.Cast<Fighter>() : _foes).Where(x => x.Alive).ToList();

    static void EnemyTurn(Fighter e)
    {
        var usable = e.Skills.Where(id => Db.Skills[id].Mp <= e.Mp).Append("attack").ToList();
        var s = Db.Skills[usable[_rng.Next(usable.Count)]];
        var foes = Opponents(e);
        var friends = Allies(e);
        List<Fighter> targets = s.Target switch
        {
            "enemy" => [foes[_rng.Next(foes.Count)]],
            "ally" => [friends.MinBy(f => f.Hp * 100 / Math.Max(1, f.Stat("hp")))!],
            "allEnemies" => foes,
            "allAllies" => friends,
            _ => [e],
        };
        Use(e, s, targets);
    }

    static void Use(Fighter user, SkillDef s, List<Fighter> targets)
    {
        user.Mp -= s.Mp;
        Log(s == Db.Skills["attack"] ? $"{user.Name} attacks!" : $"{user.Name} uses {s.Name}!");
        foreach (var t in targets)
        {
            if (s.Kind == "heal")
            {
                int amount = Math.Min(Heal(user.Stat(s.Stat), s.Power, _rng), t.Stat("hp") - t.Hp);
                t.Hp += amount;
                Log($"  {t.Name} recovers {amount} HP.");
            }
            else
            {
                int dmg = Damage(user.Stat(s.Stat), t.Stat("def"), s.Power, t.Defending, _rng);
                t.Hp = Math.Max(0, t.Hp - dmg);
                Log($"  {t.Name} takes {dmg} damage." + (t.Alive ? "" : $" {t.Name} falls!"));
            }
        }
    }

    // Power 10 is a plain hit with the skill's stat; defense soaks half its value; defending halves the rest.
    public static int Damage(int atk, int def, int power, bool defending, Random rng)
    {
        int d = (atk * power / 10 - def / 2) * rng.Next(90, 111) / 100;
        return Math.Max(1, defending ? d / 2 : d);
    }

    static int Heal(int stat, int power, Random rng) => Math.Max(1, stat * power / 10 * rng.Next(90, 111) / 100);

    static int RunChance()
    {
        double heroes = Party.Heroes.Where(h => h.Alive).Average(h => h.Stat("spd"));
        double foes = _foes.Where(f => f.Alive).Average(f => f.Stat("spd"));
        return Math.Clamp(50 + (int)((heroes - foes) * 5), 10, 95);
    }

    static void Victory()
    {
        int xp = _foes.Sum(f => f.Def.Xp);
        var survivors = Party.Heroes.Where(h => h.Alive).ToList();
        Log($"Victory! Survivors gain {xp} XP.");
        foreach (var h in survivors)
            foreach (var news in h.GainXp(xp)) Log(news);
        Party.Award(r => r.PerBattle, survivors);
        // ponytail: fallen heroes wake at 1 HP after a win; add revive items or a game.json option if a game wants them to stay down
        foreach (var h in Party.Heroes.Where(h => !h.Alive)) h.Hp = 1;
        Pause();
    }

    static void Log(string s) => _log.Add(s);

    static void Pause()
    {
        Draw("press any key");
        Screen.Key();
    }

    // Arrow keys move, Enter picks, Esc backs out (-1). onMove lets the screen highlight what is selected.
    static int Choose(List<string> options, Action<int>? onMove = null)
    {
        (_menu, _menuSel) = (options, 0);
        while (true)
        {
            onMove?.Invoke(_menuSel);
            Draw();
            switch (Screen.Key().Key)
            {
                case ConsoleKey.UpArrow or ConsoleKey.LeftArrow or ConsoleKey.W or ConsoleKey.A:
                    _menuSel = (_menuSel + options.Count - 1) % options.Count;
                    break;
                case ConsoleKey.DownArrow or ConsoleKey.RightArrow or ConsoleKey.S or ConsoleKey.D:
                    _menuSel = (_menuSel + 1) % options.Count;
                    break;
                case ConsoleKey.Enter or ConsoleKey.Spacebar:
                    _menu = null;
                    return _menuSel;
                case ConsoleKey.Escape or ConsoleKey.Backspace:
                    _menu = null;
                    return -1;
            }
        }
    }

    static void Draw(string? hint = null)
    {
        Screen.Clear();
        int W = Screen.W, H = Screen.H;

        // Foes, each in its own column, art bottom-aligned above name and health bar.
        int col = W / Math.Max(1, _foes.Count);
        int artH = _foes.Max(f => f.Art.Length);
        for (int i = 0; i < _foes.Count; i++)
        {
            var f = _foes[i];
            if (!f.Alive) continue;
            int cx = col * i + col / 2, artW = f.Art.Select(l => l.Length).DefaultIfEmpty(0).Max();
            for (int j = 0; j < f.Art.Length; j++) Screen.Text(cx - artW / 2, 1 + artH - f.Art.Length + j, f.Art[j], f.Color);
            bool targeted = f == _target;
            var label = (targeted ? "> " : "") + f.Name;
            Screen.Text(cx - label.Length / 2, artH + 2, label, targeted ? Rgb.Yellow : Rgb.White);
            Screen.Text(cx - 6, artH + 3, Screen.Bar(f.Hp, f.Stat("hp"), 10), Rgb.Red);
        }

        // Battle log.
        int logTop = artH + 5, partyTop = H - Party.Heroes.Count - 2;
        Screen.Box(0, logTop, W, partyTop - logTop, Rgb.Gray);
        var shown = _log.TakeLast(Math.Max(0, partyTop - logTop - 2)).ToList();
        for (int i = 0; i < shown.Count; i++) Screen.Text(2, logTop + 1 + i, shown[i], Rgb.White);

        // Party.
        Screen.Box(0, partyTop, W, Party.Heroes.Count + 2, Rgb.Gray);
        for (int i = 0; i < Party.Heroes.Count; i++)
        {
            var h = Party.Heroes[i];
            bool lit = h == _active || h == _target;
            var row = $"{(h == _active ? ">" : h == _target ? "*" : " ")} {h.Name,-10} Lv {h.Level,-3}" +
                $"HP {Screen.Bar(h.Hp, h.Stat("hp"), 10)} {h.Hp,4}/{h.Stat("hp"),-4} MP {h.Mp,3}/{h.Stat("mp"),-3}" +
                (h.Defending ? " guard" : "");
            Screen.Text(2, partyTop + 1 + i, row, !h.Alive ? Rgb.Red : lit ? Rgb.Yellow : Rgb.White);
        }
        if (hint != null) Screen.Text(2, H - 1, $" {hint} ", Rgb.Gray);

        // Command menu, sitting on the party box's right edge.
        if (_menu != null)
        {
            int mw = _menu.Max(m => m.Length) + 6, mh = _menu.Count + 2;
            int mx = W - mw, my = partyTop - mh + 1;
            Screen.Box(mx, my, mw, mh, Rgb.White);
            for (int i = 0; i < _menu.Count; i++)
                Screen.Text(mx + 2, my + 1 + i, (i == _menuSel ? "> " : "  ") + _menu[i], i == _menuSel ? Rgb.Yellow : Rgb.White);
        }
        Screen.Present();
    }
}
