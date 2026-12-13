using System.Text.Json;
using System.Text.RegularExpressions;

// Everything a game is made of lives in its game folder as JSON, text maps and text art.
record TileDef(string Name, string Color = "#aaaaaa", bool Walk = true, bool Stairs = false);
record SkillDef(string Name, string Desc = "", int Mp = 0, int Power = 10, string Stat = "atk", string Kind = "damage", string Target = "enemy");
record ClassDef(string Name, Dictionary<string, int> Base, Dictionary<string, int>? Growth = null, List<string>? Skills = null, List<string>? Trees = null);
record HeroDef(string Name, string Class, List<string>? Trees = null);
record EnemyDef(string Name, Dictionary<string, int> Stats, string Color = "#cc5544", string? Art = null, List<string>? Skills = null, int Xp = 1);
record EncounterDef(char Glyph, List<string> Enemies, string Color = "#cc5544", bool CanRun = true);
record NodeDef(string Name, string Desc = "", int Cost = 1, int MaxRank = 1, List<string>? Requires = null, Dictionary<string, int>? Stats = null, List<string>? Skills = null);
record TreeDef(string Name, Dictionary<string, NodeDef> Nodes);
record PointRule(int PerLevel = 0, int PerBattle = 0, int PerFloor = 0);
record GenDef(int W = 60, int H = 24, int Rooms = 8, int MinRoom = 4, int MaxRoom = 12, List<string>? Encounters = null, int EncounterCount = 4, int? Seed = null);
record FloorDef(string? Map = null, GenDef? Gen = null);
record GameDef(string Title, List<HeroDef> Party, List<FloorDef> Floors, List<string>? PartyTrees = null,
    PointRule? HeroPoints = null, PointRule? PartyPoints = null, int XpBase = 10, string PlayerColor = "#ffffff");

static class Db
{
    public static string Dir = "";
    public static GameDef Game = null!;
    public static Dictionary<char, TileDef> Tiles = [];
    public static Dictionary<string, SkillDef> Skills = [];
    public static Dictionary<string, ClassDef> Classes = [];
    public static Dictionary<string, EnemyDef> Enemies = [];
    public static Dictionary<string, EncounterDef> Encounters = [];
    public static Dictionary<string, TreeDef> Trees = [];

    static readonly JsonSerializerOptions Opt = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    public static void Load(string dir)
    {
        Dir = dir;
        Game = Read<GameDef>("game.json");
        Tiles = Read<Dictionary<string, TileDef>>("tiles.json").ToDictionary(
            t => t.Key.Length == 1 ? t.Key[0] : throw new InvalidDataException($"tiles.json: key '{t.Key}' must be one character"),
            t => t.Value);
        Skills = Read<Dictionary<string, SkillDef>>("skills.json");
        Classes = Read<Dictionary<string, ClassDef>>("classes.json");
        Enemies = Read<Dictionary<string, EnemyDef>>("enemies.json");
        Encounters = Read<Dictionary<string, EncounterDef>>("encounters.json");
        Trees = Read<Dictionary<string, TreeDef>>("trees.json");
        Validate();
    }

    static T Read<T>(string file)
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(Dir, file)), Opt) ?? throw new InvalidDataException("file is empty"); }
        catch (Exception e) when (e is JsonException or InvalidDataException) { throw new InvalidDataException($"{file}: {e.Message}"); }
    }

    // Catch broken references and bad values at startup, with messages a game author can act on.
    static void Validate()
    {
        var errs = new List<string>();
        void Need(bool ok, string msg) { if (!ok) errs.Add(msg); }
        void Color(string c, string where) => Need(Regex.IsMatch(c, "^#[0-9a-fA-F]{6}$"), $"{where}: color '{c}' should look like #rrggbb");
        void Refs<T>(IEnumerable<string>? ids, Dictionary<string, T> table, string where)
        {
            foreach (var id in ids ?? []) Need(table.ContainsKey(id), $"{where}: unknown id '{id}'");
        }

        foreach (var c in " #.>") Need(Tiles.ContainsKey(c), $"tiles.json: must define '{c}'");
        foreach (var (c, t) in Tiles) Color(t.Color, $"tiles.json '{c}'");

        Need(Skills.ContainsKey("attack"), "skills.json: must define 'attack' (the basic attack)");
        foreach (var (id, s) in Skills)
        {
            Need(s.Kind is "damage" or "heal", $"skills.json {id}: kind must be damage or heal");
            Need(s.Target is "enemy" or "ally" or "allEnemies" or "allAllies" or "self", $"skills.json {id}: unknown target '{s.Target}'");
        }

        foreach (var (id, c) in Classes)
        {
            Need(c.Base.GetValueOrDefault("hp") > 0, $"classes.json {id}: base needs hp");
            Refs(c.Skills, Skills, $"classes.json {id} skills");
            Refs(c.Trees, Trees, $"classes.json {id} trees");
        }

        Need(Game.Party.Count > 0, "game.json: party is empty");
        foreach (var h in Game.Party)
        {
            Need(Classes.ContainsKey(h.Class), $"game.json party {h.Name}: unknown class '{h.Class}'");
            Refs(h.Trees, Trees, $"game.json party {h.Name} trees");
        }
        Refs(Game.PartyTrees, Trees, "game.json partyTrees");
        Color(Game.PlayerColor, "game.json playerColor");
        Need(Game.XpBase > 0, "game.json: xpBase must be positive");

        foreach (var (id, e) in Enemies)
        {
            Need(e.Stats.GetValueOrDefault("hp") > 0, $"enemies.json {id}: stats need hp");
            Refs(e.Skills, Skills, $"enemies.json {id} skills");
            Color(e.Color, $"enemies.json {id}");
            Need(e.Art == null || File.Exists(Path.Combine(Dir, e.Art)), $"enemies.json {id}: art file '{e.Art}' not found");
        }

        foreach (var (id, e) in Encounters)
        {
            Need(e.Enemies.Count > 0, $"encounters.json {id}: no enemies");
            Refs(e.Enemies, Enemies, $"encounters.json {id}");
            Color(e.Color, $"encounters.json {id}");
            Need(e.Glyph != '@' && !Tiles.ContainsKey(e.Glyph), $"encounters.json {id}: glyph '{e.Glyph}' clashes with '@' or a tile");
        }
        foreach (var g in Encounters.GroupBy(e => e.Value.Glyph).Where(g => g.Count() > 1))
            errs.Add($"encounters.json: glyph '{g.Key}' is used by {string.Join(", ", g.Select(e => e.Key))}");

        foreach (var (id, t) in Trees)
        {
            Need(t.Nodes.Count > 0, $"trees.json {id}: no nodes");
            foreach (var (nid, n) in t.Nodes)
            {
                Need(n.MaxRank >= 1 && n.Cost >= 0, $"trees.json {id}.{nid}: maxRank must be at least 1 and cost at least 0");
                Refs(n.Requires, t.Nodes, $"trees.json {id}.{nid} requires");
                Refs(n.Skills, Skills, $"trees.json {id}.{nid} skills");
            }
            Need(TreeScreen.Rows(t).Count == t.Nodes.Count, $"trees.json {id}: some nodes can never be reached (their first requirement is unknown or loops back)");
        }

        Need(Game.Floors.Count > 0, "game.json: no floors");
        for (int i = 0; i < Game.Floors.Count; i++)
        {
            var f = Game.Floors[i];
            var where = $"game.json floor {i + 1}";
            Need((f.Map == null) != (f.Gen == null), $"{where}: give exactly one of map or gen");
            if (f.Map != null)
            {
                try { Map.Load(f.Map); }
                catch (Exception e) when (e is IOException or InvalidDataException) { errs.Add($"{where}: {e.Message}"); }
            }
            if (f.Gen is { } g)
            {
                Refs(g.Encounters, Encounters, $"{where} encounters");
                Need(g.MinRoom >= 3 && g.MinRoom <= g.MaxRoom && g.Rooms >= 2 && g.W >= g.MaxRoom + 3 && g.H >= Math.Max(3, g.MaxRoom / 2) + 3,
                    $"{where}: needs 3 <= minRoom <= maxRoom, rooms >= 2, w >= maxRoom + 3, h >= maxRoom / 2 + 3");
            }
        }

        if (errs.Count > 0) throw new InvalidDataException($"Game data in {Dir} has problems:\n  " + string.Join("\n  ", errs));
    }
}
