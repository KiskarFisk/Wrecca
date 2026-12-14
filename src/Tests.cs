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

        // Saves: restoring a save and saving again gives back the same save; a save that doesn't fit the game is refused.
        var tree = Db.Trees.First();
        var save = new SaveData(0, 1, 1, ["#####", "#..>#", "#####"], [new(2, 1, Db.Encounters.Keys.First())], [],
            [.. Db.Game.Party.Select(h => new HeroSave(3, 5, 7, 1, (h.Equip ?? []).ToDictionary(e => Db.Items[e].Slot!, e => e), 2,
                [new(tree.Key, tree.Value.Nodes.Keys.First(), 1)]))],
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
