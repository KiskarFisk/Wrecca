using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

// Everything a game is made of lives in its game folder as JSON, text maps and story scripts.
record TileDef(string Name, string Color = "#aaaaaa", bool Walk = true, bool Stairs = false);
// "If" on a skill, item or tree is a story condition: while it fails, the thing is switched off everywhere.
record SkillDef(string Name, string Desc = "", int Mp = 0, int Power = 10, string Stat = "atk", string Kind = "damage", string Target = "enemy", string? If = null);
record ClassDef(string Name, Dictionary<string, int> Base, Dictionary<string, int>? Growth = null, List<string>? Skills = null, List<string>? Trees = null);
// If: the hero is only in the party while this story condition holds (a hero who joins later, or leaves).
record HeroDef(string Name, string Class, List<string>? Trees = null, List<string>? Equip = null, string? If = null);
record EnemyDef(string Name, Dictionary<string, int> Stats, string Color = "#cc5544", List<string>? Skills = null, int Xp = 1,
    int Gold = 0, Dictionary<string, int>? Drops = null);
// kind: consumable (Hp/Mp/Revive/Damage effects), equipment (Slot + Stats), key (story items, checked with item:id).
record ItemDef(string Name, string Desc = "", string Kind = "consumable", int Price = 0, string Target = "ally",
    int Hp = 0, int Mp = 0, bool Revive = false, int Damage = 0, string? Slot = null, Dictionary<string, int>? Stats = null, List<string>? Classes = null, string? If = null);
record EventDef(string On, string Scene, int? Floor = null, string? Encounter = null, string? If = null, bool Once = true);
record MarkerDef(string Scene, string Color = "#ffffff", char? Show = null, bool Solid = true, bool Once = false, string? If = null);
record StoryDef(Dictionary<string, string>? Speakers = null, List<EventDef>? Events = null,
    Dictionary<string, MarkerDef>? Markers = null, Dictionary<string, List<string>>? Shops = null);
record EncounterDef(char Glyph, List<string> Enemies, string Color = "#cc5544", bool CanRun = true);
record NodeDef(string Name, string Desc = "", int Cost = 1, int MaxRank = 1, List<string>? Requires = null, Dictionary<string, int>? Stats = null, List<string>? Skills = null);
record TreeDef(string Name, Dictionary<string, NodeDef> Nodes, string? If = null);
// The sphere grid (grid.json), the alternative to skill trees: one board, a token per hero that spends points to move,
// and spheres (items) spent to activate nodes. A node holds a stat bonus, a skill, a lock (opened with the lock's sphere) or nothing.
record GridNode(int X, int Y, List<string>? To = null, string? Stat = null, int Amount = 0, string? Skill = null, string? Sphere = null, string? Lock = null);
record GridDef(Dictionary<string, GridNode> Nodes, Dictionary<string, string> Starts, Dictionary<string, string>? Spheres = null,
    Dictionary<string, string>? Colors = null);
record PointRule(int PerLevel = 0, int PerBattle = 0, int PerFloor = 0);
record GenDef(int W = 60, int H = 24, int Rooms = 8, int MinRoom = 4, int MaxRoom = 12, List<string>? Encounters = null, int EncounterCount = 4, int? Seed = null);
// Sight makes a floor dark: the party sees this many rows around them, plus the best "sight" stat among the heroes.
record FloorDef(string? Map = null, GenDef? Gen = null, int? Sight = null);
record GameDef(string Title, List<HeroDef> Party, List<FloorDef> Floors, List<string>? PartyTrees = null,
    PointRule? HeroPoints = null, PointRule? PartyPoints = null, int XpBase = 10, string PlayerColor = "#ffffff",
    string Currency = "gold", int Gold = 0, Dictionary<string, int>? Items = null, bool SaveAnywhere = true, bool FloorRest = true);

// JSON code generated at build time instead of reflection, so exports can be trimmed small. Every type read or written goes here.
[JsonSerializable(typeof(GameDef))]
[JsonSerializable(typeof(Dictionary<string, TileDef>))]
[JsonSerializable(typeof(Dictionary<string, SkillDef>))]
[JsonSerializable(typeof(Dictionary<string, ClassDef>))]
[JsonSerializable(typeof(Dictionary<string, EnemyDef>))]
[JsonSerializable(typeof(Dictionary<string, EncounterDef>))]
[JsonSerializable(typeof(Dictionary<string, TreeDef>))]
[JsonSerializable(typeof(Dictionary<string, ItemDef>))]
[JsonSerializable(typeof(StoryDef))]
[JsonSerializable(typeof(GridDef))]
[JsonSerializable(typeof(SaveData))]
partial class JsonTypes : JsonSerializerContext;

// Game files come from the game folder, or from inside the program when an export packed them in (export --single).
static class Files
{
    static readonly Assembly Self = typeof(Files).Assembly;
    static readonly Dictionary<string, string> Packed = Self.GetManifestResourceNames()
        .Where(n => n.Replace('\\', '/').StartsWith("game/"))
        .ToDictionary(n => n.Replace('\\', '/')[5..], n => n);
    public static bool HasPacked => Packed.Count > 0;
    public static bool UsePacked;

    static string Norm(string rel) => rel.Replace('\\', '/');
    public static bool Exists(string rel) => UsePacked ? Packed.ContainsKey(Norm(rel)) : File.Exists(Path.Combine(Db.Dir, rel));

    public static string Read(string rel)
    {
        if (!UsePacked) return File.ReadAllText(Path.Combine(Db.Dir, rel));
        if (!Packed.TryGetValue(Norm(rel), out var name)) throw new FileNotFoundException($"{rel} is missing");
        using var r = new StreamReader(Self.GetManifestResourceStream(name)!);
        return r.ReadToEnd();
    }

    public static string[] Lines(string rel) => Read(rel).ReplaceLineEndings("\n").Split('\n');

    // The files directly in a folder with an extension, as sorted relative paths.
    public static List<string> List(string folder, string ext)
    {
        var dir = Path.Combine(Db.Dir, folder);
        var names = UsePacked ? Packed.Keys.Where(k => k.StartsWith(folder + "/") && !k[(folder.Length + 1)..].Contains('/')).Select(Path.GetFileName)
            : Directory.Exists(dir) ? Directory.GetFiles(dir, "*" + ext).Select(Path.GetFileName) : [];
        return [.. names.Where(n => n!.EndsWith(ext)).Order().Select(n => $"{folder}/{n}")];
    }
}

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
    public static Dictionary<string, ItemDef> Items = [];
    public static StoryDef Story = new();
    public static Dictionary<char, MarkerDef> Markers = [];
    public static GridDef? Grid; // null: the game uses skill trees

    // A file-name-safe version of the title: the exported program's name and its save folder.
    public static string ShortName => string.Concat(Game.Title.Where(char.IsAsciiLetterOrDigit)) is { Length: > 0 } s ? s : "Game";

    public static JsonTypeInfo<T> Info<T>() => (JsonTypeInfo<T>)Json.GetTypeInfo(typeof(T)); // the trimmer-safe way to name a type

    public static readonly JsonSerializerOptions Json = new()
    {
        TypeInfoResolver = JsonTypes.Default,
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
        Tiles = Glyphs(Read<Dictionary<string, TileDef>>("tiles.json"), "tiles.json");
        Skills = Read<Dictionary<string, SkillDef>>("skills.json");
        Classes = Read<Dictionary<string, ClassDef>>("classes.json");
        Enemies = Read<Dictionary<string, EnemyDef>>("enemies.json");
        Encounters = Read<Dictionary<string, EncounterDef>>("encounters.json");
        // Items, story and the skill system are optional: trees.json, grid.json, or neither.
        Trees = Files.Exists("trees.json") ? Read<Dictionary<string, TreeDef>>("trees.json") : [];
        Grid = Files.Exists("grid.json") ? Read<GridDef>("grid.json") : null;
        Items = Files.Exists("items.json") ? Read<Dictionary<string, ItemDef>>("items.json") : [];
        Story = Files.Exists("story.json") ? Read<StoryDef>("story.json") : new();
        Markers = Glyphs(Story.Markers ?? [], "story.json markers");
        Validate();
        SphereGrid.Link();
    }

    static Dictionary<char, T> Glyphs<T>(Dictionary<string, T> d, string where) => d.ToDictionary(
        t => t.Key.Length == 1 ? t.Key[0] : throw new InvalidDataException($"{where}: key '{t.Key}' must be one character"),
        t => t.Value);

    static T Read<T>(string file)
    {
        try { return JsonSerializer.Deserialize(Files.Read(file), Info<T>()) ?? throw new InvalidDataException("file is empty"); }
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

        Need(Game.Party.Any(h => h.If == null), "game.json: at least one hero needs no if, so the party is never empty");
        foreach (var h in Game.Party) errs.AddRange(Script.CondErrors(h.If, $"game.json party {h.Name}"));
        foreach (var c in " #.>") Need(Tiles.ContainsKey(c), $"tiles.json: must define '{c}'");
        foreach (var (c, t) in Tiles) Color(t.Color, $"tiles.json '{c}'");

        Need(Skills.ContainsKey("attack"), "skills.json: must define 'attack' (the basic attack)");
        Need(Skills.GetValueOrDefault("attack")?.If == null, "skills.json attack: the basic attack can't have an if");
        foreach (var (id, s) in Skills)
        {
            errs.AddRange(Script.CondErrors(s.If, $"skills.json {id}"));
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
            Need(e.Gold >= 0, $"enemies.json {id}: gold can't be negative");
            Refs(e.Drops?.Keys, Items, $"enemies.json {id} drops");
            Need((e.Drops ?? []).Values.All(p => p is > 0 and <= 100), $"enemies.json {id}: drop chances are percents from 1 to 100");
        }

        foreach (var (id, it) in Items)
        {
            var where = $"items.json {id}";
            Need(it.Kind is "consumable" or "equipment" or "key" or "sphere", $"{where}: kind must be consumable, equipment, key or sphere");
            Need(it.Target is "ally" or "allAllies" or "enemy" or "allEnemies", $"{where}: unknown target '{it.Target}'");
            Need(it.Price >= 0, $"{where}: price can't be negative");
            Need(it.Kind != "equipment" || it.Slot != null, $"{where}: equipment needs a slot");
            Refs(it.Classes, Classes, $"{where} classes");
            errs.AddRange(Script.CondErrors(it.If, where));
        }
        Need(Game.Gold >= 0, "game.json: gold can't be negative");
        Refs(Game.Items?.Keys, Items, "game.json items");
        foreach (var h in Game.Party)
            foreach (var e in h.Equip ?? [])
                Need(Items.TryGetValue(e, out var it) && it.Kind == "equipment" && (it.Classes == null || it.Classes.Contains(h.Class)),
                    $"game.json party {h.Name}: '{e}' isn't equipment a {h.Class} can wear");

        foreach (var (name, c) in Story.Speakers ?? []) Color(c, $"story.json speaker {name}");
        foreach (var (g, m) in Markers)
        {
            Color(m.Color, $"story.json marker '{g}'");
            Need(g != '@' && !Tiles.ContainsKey(g) && Encounters.Values.All(e => e.Glyph != g), $"story.json marker '{g}': clashes with '@', a tile or an encounter");
        }
        foreach (var (id, list) in Story.Shops ?? []) Refs(list, Items, $"story.json shop {id}");
        errs.AddRange(Script.Load());
        foreach (var e in Story.Events ?? [])
        {
            Need(e.On is "start" or "floor" or "battleStart" or "battleWon" or "end", $"story.json event '{e.On}': on must be start, floor, battleStart, battleWon or end");
            Need(e.Floor is null || (e.Floor >= 1 && e.Floor <= Game.Floors.Count), $"story.json event {e.On}: floor {e.Floor} doesn't exist");
            Refs(e.Encounter == null ? null : [e.Encounter], Encounters, $"story.json event {e.On}");
        }
        var scenes = (Story.Events ?? []).Select(e => (e.Scene, $"story.json event {e.On}"))
            .Concat(Markers.Select(m => (m.Value.Scene, $"story.json marker '{m.Key}'")));
        foreach (var (scene, where) in scenes) Need(Script.Scenes.ContainsKey(scene), $"{where}: unknown scene '{scene}'");
        foreach (var cond in (Story.Events ?? []).Select(e => e.If).Concat(Markers.Values.Select(m => m.If)))
            errs.AddRange(Script.CondErrors(cond, "story.json"));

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
            errs.AddRange(Script.CondErrors(t.If, $"trees.json {id}"));
            foreach (var (nid, n) in t.Nodes)
            {
                Need(n.MaxRank >= 1 && n.Cost >= 0, $"trees.json {id}.{nid}: maxRank must be at least 1 and cost at least 0");
                Refs(n.Requires, t.Nodes, $"trees.json {id}.{nid} requires");
                Refs(n.Skills, Skills, $"trees.json {id}.{nid} skills");
            }
            Need(TreeScreen.Rows(t).Count == t.Nodes.Count, $"trees.json {id}: some nodes can never be reached (their first requirement is unknown or loops back)");
        }

        if (Grid is { } grid)
        {
            Need(grid.Nodes.Count > 0, "grid.json: no nodes");
            Need(Classes.Values.All(c => c.Trees is null or []) && Game.Party.All(h => h.Trees is null or []) && Game.PartyTrees is null or [],
                "grid.json: a game uses skill trees or the sphere grid, not both (remove the trees from classes.json and game.json)");
            foreach (var (id, n) in grid.Nodes)
            {
                var where = $"grid.json node {id}";
                Refs(n.To, grid.Nodes, $"{where} to");
                Need((n.Stat != null ? 1 : 0) + (n.Skill != null ? 1 : 0) + (n.Lock != null ? 1 : 0) <= 1, $"{where}: give at most one of stat, skill or lock");
                Need(n.Stat == null || n.Amount != 0, $"{where}: a stat node needs an amount");
                Refs(n.Skill == null ? null : [n.Skill], Skills, where);
                if (n.Stat != null || n.Skill != null || n.Lock != null)
                    Need(SphereGrid.SphereFor(n) is { } s && Items.ContainsKey(s),
                        $"{where}: its sphere isn't a known item (set sphere, or map '{n.Stat ?? "skill"}' in spheres)");
            }
            Refs(grid.Spheres?.Values, Items, "grid.json spheres");
            foreach (var (s, c) in grid.Colors ?? []) Color(c, $"grid.json colors {s}");
            foreach (var h in Game.Party)
                Need(grid.Starts.TryGetValue(h.Name, out var s) && grid.Nodes.TryGetValue(s, out var sn) && sn.Lock == null,
                    $"grid.json starts: {h.Name} needs a start node that isn't a lock");
        }

        Need(Game.Floors.Count > 0, "game.json: no floors");
        for (int i = 0; i < Game.Floors.Count; i++)
        {
            var f = Game.Floors[i];
            var where = $"game.json floor {i + 1}";
            Need((f.Map == null) != (f.Gen == null), $"{where}: give exactly one of map or gen");
            Need(f.Sight is null or >= 0, $"{where}: sight can't be negative");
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
