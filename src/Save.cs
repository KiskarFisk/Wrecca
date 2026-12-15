using System.Text.Json;

record Spot(int X, int Y, string Id);
record Ranked(string Tree, string Node, int Rank);
record HeroSave(int Level, int Xp, int Hp, int Mp, Dictionary<string, string> Equipped, int Points, List<Ranked> Ranks,
    string? GridAt = null, List<string>? Lit = null);
record SaveData(int Floor, int X, int Y, List<string> Rows, List<Spot> Encounters, List<Spot> Markers, List<HeroSave> Heroes,
    int PartyPoints, List<Ranked> PartyRanks, int Gold, Dictionary<string, int> Items, List<string> Flags, List<int> Fired);

// One save slot per game, in the player's app-data folder under the game's name, so exported games never share saves.
static partial class World
{
    static string SavePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Wrecca", Db.ShortName, "save.json");
    static bool HasSave => File.Exists(SavePath);

    // Returns what to tell the player.
    public static string SaveGame()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);
            var tmp = SavePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Snapshot(), Db.Info<SaveData>()));
            File.Move(tmp, SavePath, true); // a crash mid-write never ruins the old save
            return "Game saved.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Couldn't save: {e.Message}"; }
    }

    // Returns null when the save loaded, or why it didn't.
    static string? LoadGame()
    {
        try
        {
            Restore(JsonSerializer.Deserialize(File.ReadAllText(SavePath), Db.Info<SaveData>()) ?? throw new JsonException());
            return null;
        }
        catch (InvalidDataException e) { return e.Message; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return "Couldn't load the save: it's damaged or unreadable."; }
    }

    public static SaveData Snapshot() => new(_floor, _pos.X, _pos.Y, _map.Rows(),
        [.. _map.Encounters.Select(e => new Spot(e.Key.X, e.Key.Y, e.Value))],
        [.. _map.Markers.Select(m => new Spot(m.Key.X, m.Key.Y, m.Value.ToString()))],
        [.. Party.All.Select(h => new HeroSave(h.Level, h.Xp, h.Hp, h.Mp, new(h.Equipped), h.Progress.Points, Ranks(h.Progress), h.GridAt, [.. h.Lit]))],
        Party.Progress.Points, Ranks(Party.Progress), Party.Gold,
        Party.ItemIds.ToDictionary(id => id, Party.Count), [.. Script.Flags], [.. Script.Fired]);

    static List<Ranked> Ranks(Progress p) => [.. p.Ranks.Select(r => new Ranked(r.Key.Tree, r.Key.Node, r.Value))];

    // Checks everything against the game's current data first: a save from an older version of the game is refused, not half-loaded.
    public static void Restore(SaveData s)
    {
        static void Need(bool ok)
        {
            if (!ok) throw new InvalidDataException("This save doesn't match the game's current data, so it can't be loaded.");
        }
        Need(s.Floor >= 0 && s.Floor < Db.Game.Floors.Count && s.Heroes.Count == Db.Game.Party.Count);
        Need(s.Rows.Count > 0 && s.Rows[0].Length > 0 && s.Rows.All(r => r.Length == s.Rows[0].Length && r.All(Db.Tiles.ContainsKey)));
        var map = Map.FromRows(s.Rows);
        Need(map.In(s.X, s.Y) && s.Encounters.Concat(s.Markers).All(p => map.In(p.X, p.Y)));
        Need(s.Encounters.All(e => Db.Encounters.ContainsKey(e.Id)) && s.Markers.All(m => m.Id.Length == 1 && Db.Markers.ContainsKey(m.Id[0])));
        Need(s.Items.All(i => Db.Items.ContainsKey(i.Key) && i.Value > 0) && s.Fired.All(i => i >= 0 && i < (Db.Story.Events?.Count ?? 0)));
        Need(s.Heroes.SelectMany(h => h.Ranks).Concat(s.PartyRanks).All(r =>
            Db.Trees.TryGetValue(r.Tree, out var t) && t.Nodes.TryGetValue(r.Node, out var n) && r.Rank >= 1 && r.Rank <= n.MaxRank));
        Need(s.Heroes.All(h => h.Level >= 1 && h.Equipped.Values.All(id => Db.Items.TryGetValue(id, out var it) && it.Kind == "equipment")));
        Need(s.Heroes.All(h => (h.Lit ?? []).Append(h.GridAt).All(id => id == null || Db.Grid?.Nodes.ContainsKey(id) == true)));

        NewState();
        Script.Flags.UnionWith(s.Flags); // before Refresh: conditions switch skills, gear and trees
        Party.Gold = s.Gold;
        foreach (var (id, n) in s.Items) Party.AddItem(id, n);
        foreach (var r in s.PartyRanks) Party.Progress.Ranks[(r.Tree, r.Node)] = r.Rank;
        Party.Progress.Points = s.PartyPoints;
        for (int i = 0; i < s.Heroes.Count; i++)
        {
            var (h, hs) = (Party.All[i], s.Heroes[i]);
            (h.Level, h.Xp, h.Progress.Points) = (hs.Level, hs.Xp, hs.Points);
            h.Equipped.Clear();
            foreach (var (slot, id) in hs.Equipped) h.Equipped[slot] = id;
            foreach (var r in hs.Ranks) h.Progress.Ranks[(r.Tree, r.Node)] = r.Rank;
            h.GridAt = hs.GridAt ?? h.GridAt;
            h.Lit.UnionWith(hs.Lit ?? []);
        }
        Party.Refresh();
        for (int i = 0; i < s.Heroes.Count; i++) // after Refresh, which moves HP/MP with their maximums
            (Party.All[i].Hp, Party.All[i].Mp) = (Math.Clamp(s.Heroes[i].Hp, 0, Party.All[i].Stat("hp")), Math.Clamp(s.Heroes[i].Mp, 0, Party.All[i].Stat("mp")));
        Script.Fired.UnionWith(s.Fired);

        (_floor, _map, _pos) = (s.Floor, map, (s.X, s.Y));
        foreach (var e in s.Encounters) _map.Encounters[(e.X, e.Y)] = e.Id;
        foreach (var m in s.Markers) _map.Markers[(m.X, m.Y)] = m.Id[0];
        Log("Game loaded.");
    }
}
