// The sphere grid's rules: moving tokens, activating nodes with spheres, and opening locks.
static class SphereGrid
{
    static Dictionary<string, List<string>> _links = [];

    // Links are written one way in grid.json and walked both ways.
    public static void Link()
    {
        _links = (Db.Grid?.Nodes ?? []).Keys.ToDictionary(id => id, _ => new List<string>());
        foreach (var (id, n) in Db.Grid?.Nodes ?? [])
            foreach (var to in n.To ?? [])
                if (!_links[id].Contains(to)) { _links[id].Add(to); _links[to].Add(id); }
    }

    public static List<string> Links(string id) => _links[id];
    public static GridNode Node(string id) => Db.Grid!.Nodes[id];

    // The sphere a node takes: its lock's, its own, or the default for its stat (or "skill"); null for an empty node.
    public static string? SphereFor(GridNode n)
    {
        var kind = n.Stat ?? (n.Skill != null ? "skill" : null);
        return n.Lock ?? n.Sphere ?? (kind == null ? null : Db.Grid!.Spheres?.GetValueOrDefault(kind));
    }

    // A lock opened by anyone stays open for everyone.
    public static bool Opened(string id) => Party.Heroes.Any(h => h.Lit.Contains(id));
    static bool Blocked(string id) => Node(id).Lock != null && !Opened(id);

    // Points to walk a hero's token to a node, or null if locks cut it off.
    // ponytail: every step onto a node the hero hasn't activated costs 1 and the rest are free; FFX's 4-per-level backtracking isn't modeled
    public static int? Cost(Hero h, string to)
    {
        var dist = new Dictionary<string, int> { [h.GridAt!] = 0 };
        var todo = new PriorityQueue<string, int>([(h.GridAt!, 0)]);
        while (todo.TryDequeue(out var at, out var d))
        {
            if (at == to) return d;
            if (d > dist[at]) continue;
            foreach (var next in Links(at).Where(n => !Blocked(n)))
            {
                int nd = d + (h.Lit.Contains(next) ? 0 : 1);
                if (dist.TryGetValue(next, out var old) && old <= nd) continue;
                dist[next] = nd;
                todo.Enqueue(next, nd);
            }
        }
        return null;
    }

    // Returns why the token can't move there, or null after moving it.
    public static string? Move(Hero h, string to)
    {
        if (to == h.GridAt) return $"{h.Name} is already here.";
        if (Cost(h, to) is not int cost) return "A lock blocks the way.";
        if (cost > h.Progress.Points) return $"Moving there takes {cost} point(s); {h.Name} has {h.Progress.Points}.";
        h.Progress.Points -= cost;
        h.GridAt = to;
        return null;
    }

    // Why a hero can't activate a node, or null if they can: it must be under or next to their token, and a sphere must be on hand.
    public static string? WhyNot(Hero h, string id)
    {
        var n = Node(id);
        if (SphereFor(n) is not { } sphere) return "An empty node.";
        if (n.Lock != null ? Opened(id) : h.Lit.Contains(id)) return n.Lock != null ? "Open." : "Activated.";
        if (id != h.GridAt && !Links(h.GridAt!).Contains(id)) return "Out of reach: move next to it first.";
        return Party.Count(sphere) == 0 ? $"Needs a {Db.Items[sphere].Name}." : null;
    }

    public static bool Activate(Hero h, string id)
    {
        if (WhyNot(h, id) != null) return false;
        Party.AddItem(SphereFor(Node(id))!, -1);
        h.Lit.Add(id);
        h.Refresh();
        return true;
    }

    // Add the bonuses of every node a hero has activated.
    public static void Apply(Hero h)
    {
        foreach (var id in h.Lit)
        {
            var n = Node(id);
            if (n.Stat != null) h.Stats[n.Stat] = h.Stat(n.Stat) + n.Amount;
            if (n.Skill != null && !h.Skills.Contains(n.Skill)) h.Skills.Add(n.Skill);
        }
    }

    public static string Label(GridNode n) => n.Lock != null ? "Lock" : n.Skill != null ? Db.Skills[n.Skill].Name
        : n.Stat != null ? $"{n.Amount:+0;-0} {n.Stat}" : "Empty node";
}

// The sphere grid drawn as pixels: each terminal cell shows two stacked pixels with '▀' (text color on top, background below).
static class GridScreen
{
    const int Scale = 5, R = 2; // pixels per grid unit, sphere radius in pixels
    const int Panel = 5;        // text rows under the board
    static readonly Rgb Line = new(45, 55, 90), LitLine = new(120, 150, 225), EmptyNode = new(90, 95, 115);
    static readonly Rgb[] HeroColors = [Rgb.Yellow, new(90, 220, 230), new(235, 120, 220), new(240, 150, 70)];

    public static void Show()
    {
        int hero = 0;
        var sel = Party.Heroes[0].GridAt!;
        var msg = "";
        while (true)
        {
            var h = Party.Heroes[hero];
            Draw(h, hero, sel, msg);
            msg = "";
            var key = Screen.Key().Key;
            var (dx, dy) = key switch
            {
                ConsoleKey.UpArrow or ConsoleKey.W => (0, -1),
                ConsoleKey.DownArrow or ConsoleKey.S => (0, 1),
                ConsoleKey.LeftArrow or ConsoleKey.A => (-1, 0),
                ConsoleKey.RightArrow or ConsoleKey.D => (1, 0),
                _ => (0, 0),
            };
            if ((dx, dy) != (0, 0)) sel = Nearest(sel, dx, dy) ?? sel;
            switch (key)
            {
                case ConsoleKey.Escape or ConsoleKey.T: return;
                case ConsoleKey.Tab:
                    hero = (hero + 1) % Party.Heroes.Count;
                    sel = Party.Heroes[hero].GridAt!;
                    break;
                case ConsoleKey.C: sel = h.GridAt!; break;
                case ConsoleKey.M: msg = SphereGrid.Move(h, sel) ?? $"{h.Name} moves."; break;
                case ConsoleKey.Enter or ConsoleKey.Spacebar:
                    msg = SphereGrid.Activate(h, sel) ? $"{h.Name}: {SphereGrid.Label(SphereGrid.Node(sel))}!" : SphereGrid.WhyNot(h, sel)!;
                    break;
            }
        }
    }

    // The closest node in a direction, favoring ones straight ahead.
    static string? Nearest(string from, int dx, int dy)
    {
        var a = SphereGrid.Node(from);
        return Db.Grid!.Nodes.Where(kv => kv.Key != from)
            .Select(kv => (kv.Key, Along: (kv.Value.X - a.X) * dx + (kv.Value.Y - a.Y) * dy, Side: Math.Abs((kv.Value.X - a.X) * dy - (kv.Value.Y - a.Y) * dx)))
            .Where(c => c.Along > 0).OrderBy(c => c.Along + 2 * c.Side).Select(c => c.Key).FirstOrDefault();
    }

    static Rgb ColorOf(GridNode n) => SphereGrid.SphereFor(n) is { } s && Db.Grid!.Colors?.GetValueOrDefault(s) is { } hex ? Rgb.Hex(hex) : EmptyNode;
    static Rgb Mix(Rgb a, Rgb b, double t) => new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static Rgb Bright(Rgb c, double f) => new((byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f));

    // The board as pixels, centered on the selected node.
    public static Rgb[,] Render(Hero h, string sel, int pw, int ph)
    {
        var px = new Rgb[pw, ph];
        var s = SphereGrid.Node(sel);
        int ox = s.X * Scale - pw / 2, oy = s.Y * Scale - ph / 2; // the world pixel at the top left
        void Set(int x, int y, Rgb c) { if (x >= 0 && y >= 0 && x < pw && y < ph) px[x, y] = c; }

        // Night sky: a dark gradient with faint stars fixed to the board, so they scroll with it.
        for (int x = 0; x < pw; x++)
            for (int y = 0; y < ph; y++)
            {
                var sky = Mix(new Rgb(5, 7, 18), new Rgb(16, 12, 32), (double)y / ph);
                px[x, y] = (uint)((x + ox) * 73856093 ^ (y + oy) * 19349663) % 173 == 0 ? new Rgb(70, 70, 95) : sky;
            }

        // Paths, bright where the hero has activated both ends.
        foreach (var (id, n) in Db.Grid!.Nodes)
            foreach (var to in SphereGrid.Links(id).Where(t => string.CompareOrdinal(id, t) < 0))
            {
                var m = SphereGrid.Node(to);
                var color = h.Lit.Contains(id) && h.Lit.Contains(to) ? LitLine : Line;
                int x0 = n.X * Scale - ox, y0 = n.Y * Scale - oy, x1 = m.X * Scale - ox, y1 = m.Y * Scale - oy;
                int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
                for (int i = 0; i <= steps; i++)
                    Set(x0 + (x1 - x0) * i / Math.Max(1, steps), y0 + (y1 - y0) * i / Math.Max(1, steps), color);
            }

        // Spheres: activated ones are lit and glow; the rest are dark with a colored rim.
        // Locks are solid with a keyhole until opened, then fade to a faint ring. Empty nodes are small dots.
        foreach (var (id, n) in Db.Grid.Nodes)
        {
            var color = ColorOf(n);
            bool lit = n.Lock != null ? SphereGrid.Opened(id) : h.Lit.Contains(id), empty = SphereGrid.SphereFor(n) == null;
            int cx = n.X * Scale - ox, cy = n.Y * Scale - oy;
            for (int dx = -R - 3; dx <= R + 3; dx++)
                for (int dy = -R - 3; dy <= R + 3; dy++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || y < 0 || x >= pw || y >= ph) continue;
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    if (empty) { if (d <= 1) px[x, y] = color; }
                    else if (n.Lock != null && lit) { if (d <= R + 0.5 && d > R - 0.5) px[x, y] = Mix(px[x, y], color, 0.3); }
                    else if (n.Lock != null) { if (d <= R + 0.5) px[x, y] = dx == 0 && dy is 0 or 1 ? new Rgb(20, 20, 30) : Bright(color, 0.85); }
                    else if (d <= R + 0.5)
                        px[x, y] = lit ? Bright(color, 1.25 - 0.3 * d / R + (dx + dy < 0 ? 0.15 : 0))
                            : d > R - 0.5 ? Bright(color, 0.7) : Bright(color, 0.22);
                    else if (lit && d <= R + 3) px[x, y] = Mix(px[x, y], color, 0.4 * (1 - (d - R - 0.5) / 2.5));
                }
        }

        // A white ring around the selection.
        for (int a = 0; a < 64; a++)
            Set(pw / 2 + (int)Math.Round((R + 2) * Math.Cos(a * Math.PI / 32)), ph / 2 + (int)Math.Round((R + 2) * Math.Sin(a * Math.PI / 32)), Rgb.White);
        return px;
    }

    static void Draw(Hero h, int heroIndex, string sel, string msg)
    {
        Screen.Clear();
        int rows = Math.Max(1, Screen.H - Panel), pw = Screen.W, ph = rows * 2;
        var px = Render(h, sel, pw, ph);
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < pw; x++)
                Screen.Put(x, y, '▀', px[x, 2 * y], px[x, 2 * y + 1]);

        // Tokens: each hero's initial on their node, the current hero drawn last so they sit on top.
        var s = SphereGrid.Node(sel);
        int ox = s.X * Scale - pw / 2, oy = s.Y * Scale - ph / 2;
        foreach (var (other, i) in Party.Heroes.Select((o, i) => (o, i)).OrderBy(t => t.o == h))
        {
            var n = SphereGrid.Node(other.GridAt!);
            int x = n.X * Scale - ox, y = (n.Y * Scale - oy) / 2;
            if (x >= 0 && x < pw && y >= 0 && y < rows) Screen.Put(x, y, other.Name[0], HeroColors[i % HeroColors.Length], Rgb.Black);
        }

        // The panel: hero, points and spheres; the selected node; keys; the last message.
        int top = rows;
        Screen.Text(0, top, new string('-', Screen.W), Rgb.Gray);
        var head = $"< {h.Name} - {h.Class.Name} Lv {h.Level} >   Points: {h.Progress.Points}   ";
        Screen.Text(1, top + 1, head, HeroColors[heroIndex % HeroColors.Length]);
        var spheres = Db.Grid!.Nodes.Values.Select(SphereGrid.SphereFor).OfType<string>().Distinct()
            .Select(id => $"{Db.Items[id].Name} x{Party.Count(id)}");
        Screen.Text(1 + head.Length, top + 1, string.Join("   ", spheres), Rgb.White);

        var node = SphereGrid.Node(sel);
        var about = SphereGrid.Label(node) + (node.Skill != null && Db.Skills[node.Skill].Desc != "" ? $": {Db.Skills[node.Skill].Desc}" : "")
            + (SphereGrid.SphereFor(node) is { } sp ? $"   ({(node.Lock != null ? "opened" : "activated")} with a {Db.Items[sp].Name})" : "");
        Screen.Text(1, top + 2, about, ColorOf(node) == EmptyNode ? Rgb.White : ColorOf(node));
        var why = SphereGrid.WhyNot(h, sel);
        var where = sel == h.GridAt ? "You are here." : SphereGrid.Cost(h, sel) is int c ? $"M: move here for {c} point(s)." : "A lock blocks the way.";
        Screen.Text(1, top + 3, $"{why ?? "Enter to activate."}   {where}", why == null ? Rgb.Green : Rgb.Gray);
        var help = "arrows select   Enter activate   M move   C find hero   Tab next hero   Esc back";
        Screen.Text(Math.Max(1, Screen.W - help.Length - 1), top + 4, help, Rgb.Gray);
        Screen.Text(1, top + 4, msg, Rgb.Yellow);
        Screen.Present();
    }
}
