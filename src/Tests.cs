// `dotnet run -- --test`: engine self-checks, run against the loaded game folder.
static class Tests
{
    public static void Run()
    {
        // Generated floors: every walkable cell is reachable from the start.
        var gen = new GenDef(Encounters: [Db.Encounters.Keys.First()]);
        for (int seed = 0; seed < 200; seed++)
        {
            var m = Map.Generate(gen, new Random(seed));
            var seen = Reachable(m);
            for (int x = 0; x < m.W; x++)
                for (int y = 0; y < m.H; y++)
                    Check(!m.Walkable(x, y) || seen.Contains((x, y)), $"seed {seed}: ({x},{y}) is unreachable");
            Check(!m.Encounters.ContainsKey(m.Start), $"seed {seed}: encounter on the start");
        }

        // Every floor of the loaded game has reachable stairs.
        foreach (var f in Db.Game.Floors.Where(f => f.Map != null))
        {
            var m = Map.Load(f.Map!);
            Check(Reachable(m).Any(p => m.Tile(p.X, p.Y).Stairs), $"{f.Map}: stairs can't be reached");
        }

        // Skill trees: requirements, cost, max rank, stacking bonuses.
        Db.Trees["_test"] = new TreeDef("Test", new()
        {
            ["a"] = new NodeDef("A", MaxRank: 2, Stats: new() { ["atk"] = 3 }),
            ["b"] = new NodeDef("B", Cost: 2, Requires: ["a"]),
        });
        var p = new Progress { Points = 2 };
        Check(!p.Learn("_test", "b"), "learned b without a");
        Check(p.Learn("_test", "a") && p.Learn("_test", "a"), "a should reach rank 2");
        Check(!p.Learn("_test", "a"), "a went past max rank");
        Check(p.Points == 0 && !p.Learn("_test", "b"), "learned b without points");
        var stats = new Dictionary<string, int>();
        p.Apply(["_test"], stats, []);
        Check(stats["atk"] == 6, "rank bonuses should stack");
        Check(TreeScreen.Rows(Db.Trees["_test"]) is [("a", ""), ("b", "`-- ")], "outline layout");
        Db.Trees.Remove("_test");

        Check(Battle.Damage(1, 999, 10, true, new Random(1)) == 1, "damage never drops below 1");

        // Items and story conditions.
        var anyItem = Db.Items.Keys.First();
        Party.AddItem(anyItem, 2);
        Party.AddItem(anyItem, -2);
        Check(!Party.ItemIds.Contains(anyItem), "an item at zero leaves the bag");
        Script.Flags.Add("_seen");
        Party.Gold = 10;
        Check(Script.Met("_seen, !_unseen, gold:10") && Script.Met(null), "conditions that hold");
        Check(!Script.Met("_unseen") && !Script.Met("gold:11") && !Script.Met($"item:{anyItem}"), "conditions that fail");
        Party.AddItem(anyItem, 1);
        Check(Script.Met($"item:{anyItem}"), "item condition");
        var potion = new ItemDef("Test Potion", Hp: 30);
        var hurt = new Fighter { Hp = 5, Stats = new() { ["hp"] = 20 } };
        Items.Apply(potion, hurt);
        Check(hurt.Hp == 20, "healing stops at max HP");
        hurt.Hp = 0;
        Items.Apply(potion, hurt);
        Check(hurt.Hp == 0, "a plain potion doesn't revive");

        // Conditions switch trees, enemy skills and equipment off; dark floors see an ellipse.
        Db.Trees["_locked"] = new TreeDef("Locked", new() { ["n"] = new NodeDef("N") }, If: "_unlock");
        Db.Skills["_holy"] = new SkillDef("Holy", If: "!_godDead");
        Db.Items["_lamp"] = new ItemDef("Lamp", Kind: "equipment", Slot: "_test", Stats: new() { ["sight"] = 3 }, If: "!_godDead");
        var foeDef = new EnemyDef("Foe", new() { ["hp"] = 1 }, Skills: ["_holy"]);
        Party.Reset();
        var hero = Party.Heroes[0];
        int sight = hero.Stat("sight"); // from the game's own gear, which no test flag touches
        hero.Equipped["_test"] = "_lamp";
        hero.Refresh();
        Check(Party.Unlocked(["_locked"]).Count == 0 && new Enemy(foeDef, "Foe").Skills.Count == 1 && hero.Stat("sight") == sight + 3, "before the flags");
        Script.Flags.UnionWith(["_unlock", "_godDead"]);
        hero.Refresh();
        Check(Party.Unlocked(["_locked"]).Count == 1 && new Enemy(foeDef, "Foe").Skills.Count == 0 && hero.Stat("sight") == sight, "after the flags");
        Check(World.InSight(4, 0, 2) && World.InSight(0, 2, 2) && !World.InSight(4, 2, 2) && !World.InSight(5, 0, 2) && !World.InSight(0, 3, 2), "sight reaches 2r columns and r rows");
        hero.Equipped.Remove("_test");
        Db.Trees.Remove("_locked");
        Db.Skills.Remove("_holy");
        Db.Items.Remove("_lamp");

        // A hero with an if is only in the party while it holds.
        var ghost = new Hero(new HeroDef("_Ghost", Db.Classes.Keys.First(), If: "_ghost_joins"));
        Party.All.Add(ghost);
        Check(!Party.Heroes.Contains(ghost), "a hero whose condition fails is away");
        Party.Heroes[0].Level = 5;
        Check(Party.SetFlag("_ghost_joins", true) is ["_Ghost joins the party."] && Party.Heroes.Contains(ghost), "a hero joins when the condition holds");
        Check(ghost.Level == 5 && ghost.Hp == ghost.Stat("hp"), "a joining hero catches up to the party's level, rested");
        Check(Party.SetFlag("_ghost_joins", false) is ["_Ghost leaves the party."], "and leaves when it fails");
        Party.All.Remove(ghost);

        // Sphere grid: a point per step onto an unactivated node, locks block until opened, activating spends a sphere.
        var orb = Db.Items.Keys.First(); // any item can serve as a sphere
        var realGrid = Db.Grid;
        Db.Grid = new GridDef(new()
        {
            ["a"] = new GridNode(0, 0, To: ["b"]),
            ["b"] = new GridNode(2, 0, To: ["c"], Stat: "atk", Amount: 5, Sphere: orb),
            ["c"] = new GridNode(4, 0, To: ["d"], Lock: orb),
            ["d"] = new GridNode(6, 0),
        }, []);
        SphereGrid.Link();
        Party.Reset();
        var g = Party.Heroes[0];
        (g.GridAt, g.Progress.Points) = ("a", 1);
        Party.AddItem(orb, 2 - Party.Count(orb));
        int atk = g.Stat("atk");
        Check(SphereGrid.Cost(g, "b") == 1 && SphereGrid.Cost(g, "d") == null, "a closed lock blocks the path");
        Check(SphereGrid.WhyNot(g, "c") != null, "a node two steps away is out of reach");
        Check(SphereGrid.Move(g, "b") == null && g.Progress.Points == 0 && SphereGrid.Move(g, "a") != null, "moving spends points");
        Check(SphereGrid.Activate(g, "b") && g.Stat("atk") == atk + 5, "activating the node under the token");
        Check(SphereGrid.Activate(g, "c") && SphereGrid.Cost(g, "d") == 1 && Party.Count(orb) == 0, "an opened lock lets the token through");
        Check(SphereGrid.Cost(g, "b") == 0, "walking onto your own activated nodes is free");
        Db.Grid = realGrid;
        SphereGrid.Link();

        // Saves: restoring a save and saving again gives back the same save; a save that doesn't fit the game is refused.
        // A rank in the game's first tree, or a token on its grid, whichever the game uses.
        List<Ranked> ranks = Db.Trees.FirstOrDefault() is { Key: not null } tree ? [new(tree.Key, tree.Value.Nodes.Keys.First(), 1)] : [];
        var lit = Db.Grid?.Nodes.FirstOrDefault(n => n.Value.Lock == null).Key;
        var save = new SaveData(0, 1, 1, ["#####", "#..>#", "#####"], [new(2, 1, Db.Encounters.Keys.First())], [],
            [.. Db.Game.Party.Select(h => new HeroSave(3, 5, 7, 1, (h.Equip ?? []).ToDictionary(e => Db.Items[e].Slot!, e => e), 2,
                ranks, lit, lit == null ? [] : [lit]))],
            4, [], 99, new() { [anyItem] = 3 }, ["_flag"], []);
        World.Restore(save);
        var json = System.Text.Json.JsonSerializer.Serialize(save, Db.Info<SaveData>());
        Check(System.Text.Json.JsonSerializer.Serialize(World.Snapshot(), Db.Info<SaveData>()) == json, "save round trip");
        Check(System.Text.Json.JsonSerializer.Deserialize(json, Db.Info<SaveData>()) is { Gold: 99 }, "save reads back");
        try { World.Restore(save with { Items = new() { ["_no_such_item"] = 1 } }); Check(false, "a bad save was loaded"); }
        catch (InvalidDataException) { }
        Console.WriteLine("All checks passed.");
    }

    static HashSet<(int X, int Y)> Reachable(Map m)
    {
        var seen = new HashSet<(int X, int Y)> { m.Start };
        var todo = new Queue<(int X, int Y)>([m.Start]);
        while (todo.TryDequeue(out var c))
            foreach (var n in new[] { (c.X + 1, c.Y), (c.X - 1, c.Y), (c.X, c.Y + 1), (c.X, c.Y - 1) })
                if (m.Walkable(n.Item1, n.Item2) && seen.Add(n)) todo.Enqueue(n);
        return seen;
    }

    static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception("FAILED: " + what);
    }
}
