// A floor of the dungeon: a grid of tile glyphs plus where the party starts and where encounters wait.
class Map
{
    public readonly int W, H;
    public readonly char[,] Cells;
    public (int X, int Y) Start;
    public readonly Dictionary<(int X, int Y), string> Encounters = [];
    public readonly Dictionary<(int X, int Y), char> Markers = []; // story markers: NPCs, signs, chests, hidden triggers

    Map(int w, int h, char fill)
    {
        (W, H, Cells) = (w, h, new char[w, h]);
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
                Cells[x, y] = fill;
    }

    public bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
    public TileDef Tile(int x, int y) => Db.Tiles[Cells[x, y]];
    public bool Walkable(int x, int y) => In(x, y) && Tile(x, y).Walk;

    // Handmade map: a text file drawn with tile glyphs, '@' for the start, encounter glyphs for foes and marker glyphs for story.
    public static Map Load(string file)
    {
        var lines = Files.Lines(file);
        int n = lines.Length;
        while (n > 0 && string.IsNullOrWhiteSpace(lines[n - 1])) n--;
        if (n == 0) throw new InvalidDataException($"{file}: map is empty");
        lines = lines[..n];

        var byGlyph = new Dictionary<char, string>();
        foreach (var (id, e) in Db.Encounters) byGlyph[e.Glyph] = id;

        var m = new Map(lines.Max(l => l.Length), n, ' ');
        bool hasStart = false;
        for (int y = 0; y < m.H; y++)
            for (int x = 0; x < lines[y].Length; x++)
            {
                var c = lines[y][x];
                if (c == '@') { m.Start = (x, y); hasStart = true; c = '.'; }
                else if (byGlyph.TryGetValue(c, out var enc)) { m.Encounters[(x, y)] = enc; c = '.'; }
                else if (Db.Markers.ContainsKey(c)) { m.Markers[(x, y)] = c; c = '.'; }
                else if (!Db.Tiles.ContainsKey(c)) throw new InvalidDataException($"{file} line {y + 1} column {x + 1}: unknown glyph '{c}'");
                m.Cells[x, y] = c;
            }
        if (!hasStart) throw new InvalidDataException($"{file}: no '@' start position");
        return m;
    }

    // A floor as saved: rows of tile glyphs (encounters and markers are kept separately).
    public static Map FromRows(List<string> rows)
    {
        var m = new Map(rows[0].Length, rows.Count, ' ');
        for (int y = 0; y < m.H; y++)
            for (int x = 0; x < m.W; x++)
                m.Cells[x, y] = rows[y][x];
        return m;
    }

    public List<string> Rows() => [.. Enumerable.Range(0, H).Select(y => string.Concat(Enumerable.Range(0, W).Select(x => Cells[x, y])))];

    // Generated map: rooms joined in order by L-shaped corridors, start in the first room, stairs in the last.
    public static Map Generate(GenDef g, Random rng)
    {
        var m = new Map(g.W, g.H, '#');
        var rooms = new List<(int X, int Y, int W, int H)>();
        int minH = Math.Max(3, g.MinRoom / 2), maxH = Math.Max(3, g.MaxRoom / 2); // terminal cells are about twice as tall as wide
        for (int tries = 0; tries < g.Rooms * 50 && rooms.Count < g.Rooms; tries++)
        {
            int w = rng.Next(g.MinRoom, g.MaxRoom + 1), h = rng.Next(minH, maxH + 1);
            int x = rng.Next(1, g.W - w - 1), y = rng.Next(1, g.H - h - 1);
            if (rooms.Any(r => x <= r.X + r.W && x + w >= r.X && y <= r.Y + r.H && y + h >= r.Y)) continue; // keeps a wall between rooms
            m.Floor(x, y, w, h);
            if (rooms.Count > 0)
            {
                var (ax, ay) = Center(rooms[^1]);
                var (bx, by) = (x + w / 2, y + h / 2);
                if (rng.Next(2) == 0) { m.Floor(Math.Min(ax, bx), ay, Math.Abs(ax - bx) + 1, 1); m.Floor(bx, Math.Min(ay, by), 1, Math.Abs(ay - by) + 1); }
                else { m.Floor(ax, Math.Min(ay, by), 1, Math.Abs(ay - by) + 1); m.Floor(Math.Min(ax, bx), by, Math.Abs(ax - bx) + 1, 1); }
            }
            rooms.Add((x, y, w, h));
        }
        if (rooms.Count < 2) throw new InvalidDataException($"a {g.W}x{g.H} generated floor is too small for its rooms");

        m.Start = Center(rooms[0]);
        var stairs = Center(rooms[^1]);
        m.Cells[stairs.X, stairs.Y] = '>';
        var pool = g.Encounters ?? [];
        for (int i = 0; i < g.EncounterCount && pool.Count > 0; i++)
        {
            var r = rooms[rng.Next(1, rooms.Count)]; // never in the starting room
            var p = (rng.Next(r.X, r.X + r.W), rng.Next(r.Y, r.Y + r.H));
            if (p != stairs) m.Encounters[p] = pool[rng.Next(pool.Count)];
        }
        return m;
    }

    static (int X, int Y) Center((int X, int Y, int W, int H) r) => (r.X + r.W / 2, r.Y + r.H / 2);

    void Floor(int x, int y, int w, int h)
    {
        for (int i = 0; i < w; i++)
            for (int j = 0; j < h; j++)
                Cells[x + i, y + j] = '.';
    }
}
