// Anyone who fights. Stats are free-form names from the game data; combat reads hp, mp, atk, def, mag and spd.
class Fighter
{
    public string Name = "";
    public int Hp, Mp;
    public Dictionary<string, int> Stats = [];
    public List<string> Skills = [];
    public bool Defending;
    public Rgb Color = Rgb.White;
    public bool Alive => Hp > 0;
    public int Stat(string s) => Stats.GetValueOrDefault(s);
}

class Enemy : Fighter
{
    public readonly EnemyDef Def;

    public Enemy(EnemyDef d, string name)
    {
        (Def, Name, Stats, Color) = (d, name, new(d.Stats), Rgb.Hex(d.Color));
        Skills = [.. (d.Skills ?? []).Where(s => Script.Met(Db.Skills[s].If))];
        (Hp, Mp) = (Stat("hp"), Stat("mp"));
    }
}

// Ranks learned in skill trees, and the points to spend on them. Each hero has one; so does the party.
class Progress
{
    public int Points;
    public readonly Dictionary<(string Tree, string Node), int> Ranks = [];

    public int Rank(string tree, string node) => Ranks.GetValueOrDefault((tree, node));

    // Why a node can't be learned right now, or null if it can.
    public string? WhyNot(string tree, string node)
    {
        var n = Db.Trees[tree].Nodes[node];
        if (Rank(tree, node) >= n.MaxRank) return "Fully learned.";
        var missing = (n.Requires ?? []).FirstOrDefault(r => Rank(tree, r) == 0);
        if (missing != null) return $"Requires {Db.Trees[tree].Nodes[missing].Name}.";
        return Points < n.Cost ? $"Needs {n.Cost} point(s)." : null;
    }

    public bool Learn(string tree, string node)
    {
        if (WhyNot(tree, node) != null) return false;
        Points -= Db.Trees[tree].Nodes[node].Cost;
        Ranks[(tree, node)] = Rank(tree, node) + 1;
        return true;
    }

    // Add learned bonuses (stats per rank, skills from rank 1) to a fighter's totals.
    public void Apply(IEnumerable<string> trees, Dictionary<string, int> stats, List<string> skills)
    {
        foreach (var t in trees)
            foreach (var (id, n) in Db.Trees[t].Nodes)
            {
                int r = Rank(t, id);
                if (r == 0) continue;
                foreach (var (s, v) in n.Stats ?? []) stats[s] = stats.GetValueOrDefault(s) + v * r;
                foreach (var s in n.Skills ?? []) if (!skills.Contains(s)) skills.Add(s);
            }
    }
}

class Hero : Fighter
{
    public readonly HeroDef Def;
    public readonly ClassDef Class;
    public readonly Progress Progress = new();
    public readonly Dictionary<string, string> Equipped = []; // slot -> item id
    public int Level = 1, Xp;
    public string? GridAt; // the sphere grid node this hero's token stands on
    public readonly HashSet<string> Lit = []; // sphere grid nodes this hero has activated

    public Hero(HeroDef d)
    {
        (Def, Class, Name) = (d, Db.Classes[d.Class], d.Name);
        GridAt = Db.Grid?.Starts.GetValueOrDefault(d.Name);
        foreach (var id in d.Equip ?? []) Equipped[Db.Items[id].Slot!] = id;
        Refresh();
        (Hp, Mp) = (Stat("hp"), Stat("mp"));
    }

    // A hero's own unlocked trees: those of their class, plus any given to them by name.
    public List<string> Trees => Party.Unlocked([.. Class.Trees ?? [], .. Def.Trees ?? []]);
    public int XpToNext => Db.Game.XpBase * Level;

    // Recompute stats and skills from class, level and every learned node; current HP/MP move with their maximums.
    public void Refresh()
    {
        int oldHp = Stat("hp"), oldMp = Stat("mp");
        Stats = new(Class.Base);
        foreach (var (s, v) in Class.Growth ?? []) Stats[s] = Stats.GetValueOrDefault(s) + v * (Level - 1);
        foreach (var id in Equipped.Values.Where(id => Script.Met(Db.Items[id].If)))
            foreach (var (s, v) in Db.Items[id].Stats ?? []) Stats[s] = Stats.GetValueOrDefault(s) + v;
        Skills = [.. Class.Skills ?? []];
        Progress.Apply(Trees, Stats, Skills);
        Party.Progress.Apply(Party.Trees, Stats, Skills);
        SphereGrid.Apply(this);
        Skills.RemoveAll(s => !Script.Met(Db.Skills[s].If));
        if (!Alive) return;
        Hp = Math.Clamp(Hp + Stat("hp") - oldHp, 1, Stat("hp"));
        Mp = Math.Clamp(Mp + Stat("mp") - oldMp, 0, Stat("mp"));
    }

    public List<string> GainXp(int xp)
    {
        var news = new List<string>();
        Xp += xp;
        while (Xp >= XpToNext)
        {
            Xp -= XpToNext;
            Level++;
            Party.Award(r => r.PerLevel, [this]);
            news.Add($"{Name} reached level {Level}!");
        }
        Refresh();
        return news;
    }
}

static class Party
{
    public static List<Hero> All = []; // every hero in game.json, in order, whether in the party or not
    public static List<Hero> Heroes => [.. All.Where(h => Script.Met(h.Def.If))]; // the party right now
    public static readonly Progress Progress = new();
    public static int Gold;
    static readonly Dictionary<string, int> _items = [];

    public static IEnumerable<string> ItemIds => _items.Keys;
    public static int Count(string item) => _items.GetValueOrDefault(item);

    // Add (or with a negative count, remove) items; an item at zero leaves the bag.
    public static void AddItem(string item, int n)
    {
        int left = Count(item) + n;
        if (left > 0) _items[item] = left; else _items.Remove(item);
    }

    public static void Refresh() => All.ForEach(h => h.Refresh());

    // Change a flag and say who joined or left because of it. A joining hero catches up to the party's highest level,
    // with the skill points those levels would have given, and arrives rested.
    public static List<string> SetFlag(string flag, bool on)
    {
        var before = Heroes;
        if (on) Script.Flags.Add(flag); else Script.Flags.Remove(flag);
        Refresh();
        var news = before.Except(Heroes).Select(h => $"{h.Name} leaves the party.").ToList();
        foreach (var h in Heroes.Except(before))
        {
            int top = before.Select(o => o.Level).DefaultIfEmpty(1).Max();
            for (; h.Level < top; h.Level++) h.Progress.Points += (Db.Game.HeroPoints ?? new()).PerLevel;
            h.Refresh();
            (h.Hp, h.Mp) = (h.Stat("hp"), h.Stat("mp"));
            news.Add($"{h.Name} joins the party.");
        }
        return news;
    }

    // Trees whose condition holds; a locked tree keeps its learned ranks but gives nothing until it unlocks again.
    public static List<string> Unlocked(IEnumerable<string> trees) => [.. trees.Where(t => Script.Met(Db.Trees[t].If))];
    public static List<string> Trees => Unlocked(Db.Game.PartyTrees ?? []);

    // A fresh party from game.json, with no gold, items or learned nodes.
    public static void Reset()
    {
        (Progress.Points, Gold) = (0, 0);
        Progress.Ranks.Clear(); // before making heroes, whose stats read the party trees
        _items.Clear();
        All = Db.Game.Party.Select(d => new Hero(d)).ToList();
    }

    // Give skill points for one event (a level, a battle, a floor) as the game's point rules say.
    public static void Award(Func<PointRule, int> source, IEnumerable<Hero> who)
    {
        foreach (var h in who) h.Progress.Points += source(Db.Game.HeroPoints ?? new());
        Progress.Points += source(Db.Game.PartyPoints ?? new());
    }
}
