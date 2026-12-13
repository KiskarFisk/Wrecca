// Walking the dungeon: the top-down map, bumping into encounters, and taking the stairs down.
static class World
{
    static Map _map = null!;
    static int _floor;
    static (int X, int Y) _pos;
    static readonly List<string> _log = [];
    static readonly Random _rng = new();

    public static void Play()
    {
        Party.Heroes = Db.Game.Party.Select(d => new Hero(d)).ToList();
        Enter(0);
        while (true)
        {
            Draw();
            var key = Screen.Key().Key;
            var (dx, dy) = key switch
            {
                ConsoleKey.UpArrow or ConsoleKey.W or ConsoleKey.NumPad8 => (0, -1),
                ConsoleKey.DownArrow or ConsoleKey.S or ConsoleKey.NumPad2 => (0, 1),
                ConsoleKey.LeftArrow or ConsoleKey.A or ConsoleKey.NumPad4 => (-1, 0),
                ConsoleKey.RightArrow or ConsoleKey.D or ConsoleKey.NumPad6 => (1, 0),
                _ => (0, 0),
            };
            if (key == ConsoleKey.T) TreeScreen.Show();
            if (key == ConsoleKey.Escape)
            {
                Log("Quit? Press Y to confirm.");
                Draw();
                if (Screen.Key().Key == ConsoleKey.Y) return;
            }
            if ((dx, dy) == (0, 0)) continue;

            var next = (X: _pos.X + dx, Y: _pos.Y + dy);
            if (_map.Encounters.TryGetValue(next, out var enc))
            {
                var outcome = Battle.Fight(enc, _rng);
                if (outcome == Outcome.Lost) { End("GAME OVER", Rgb.Red); return; }
                if (outcome == Outcome.Won) { _map.Encounters.Remove(next); _pos = next; }
                continue;
            }
            if (!_map.Walkable(next.X, next.Y)) continue;
            _pos = next;
            if (_map.Tile(next.X, next.Y).Stairs)
            {
                if (_floor == Db.Game.Floors.Count - 1) { End($"You have conquered {Db.Game.Title}.", Rgb.Yellow); return; }
                Enter(_floor + 1);
            }
        }
    }

    static void Enter(int i)
    {
        var f = Db.Game.Floors[i];
        _floor = i;
        _map = f.Map != null ? Map.Load(f.Map) : Map.Generate(f.Gen!, f.Gen!.Seed is int seed ? new Random(seed) : _rng);
        _pos = _map.Start;
        if (i > 0) Party.Award(r => r.PerFloor, Party.Heroes);
        // ponytail: full rest on every new floor; make it a game.json option if a game wants attrition between floors
        foreach (var h in Party.Heroes) (h.Hp, h.Mp) = (h.Stat("hp"), h.Stat("mp"));
        Log(i == 0 ? $"Welcome to {Db.Game.Title}." : $"You descend to floor {i + 1}. The party rests.");
    }

    static void Log(string s) => _log.Add(s);

    static void Draw()
    {
        Screen.Clear();
        int viewW = Screen.W, viewH = Screen.H - 4;
        // Follow the party; center maps smaller than the view.
        int cx = Math.Clamp(_pos.X - viewW / 2, 0, Math.Max(0, _map.W - viewW));
        int cy = Math.Clamp(_pos.Y - viewH / 2, 0, Math.Max(0, _map.H - viewH));
        int ox = Math.Max(0, (viewW - _map.W) / 2), oy = Math.Max(0, (viewH - _map.H) / 2);
        void At(int x, int y, char c, Rgb color)
        {
            if (x >= cx && y >= cy && x - cx < viewW && y - cy < viewH) Screen.Put(ox + x - cx, oy + y - cy, c, color);
        }

        for (int x = 0; x < _map.W; x++)
            for (int y = 0; y < _map.H; y++)
                At(x, y, _map.Cells[x, y], Rgb.Hex(_map.Tile(x, y).Color));
        foreach (var ((x, y), id) in _map.Encounters)
            At(x, y, Db.Encounters[id].Glyph, Rgb.Hex(Db.Encounters[id].Color));
        At(_pos.X, _pos.Y, '@', Rgb.Hex(Db.Game.PlayerColor));

        int hud = Screen.H - 4;
        Screen.Text(0, hud, new string('-', Screen.W), Rgb.Gray);
        Screen.Text(2, hud, " arrows/WASD move   T skill trees   Esc quit ", Rgb.Gray);
        var status = $"{Db.Game.Title}  floor {_floor + 1}/{Db.Game.Floors.Count}   " +
            string.Join("   ", Party.Heroes.Select(h => $"{h.Name} Lv{h.Level} {h.Hp}/{h.Stat("hp")}"));
        Screen.Text(1, hud + 1, status, Rgb.Yellow);
        if (Party.Progress.Points > 0 || Party.Heroes.Any(h => h.Progress.Points > 0))
            Screen.Text(1 + status.Length + 3, hud + 1, "(skill points to spend)", Rgb.Green);
        var shown = _log.TakeLast(2).ToList();
        for (int i = 0; i < shown.Count; i++) Screen.Text(1, hud + 2 + i, shown[i], Rgb.White);
        Screen.Present();
    }

    static void End(string text, Rgb color)
    {
        Screen.Clear();
        Screen.Center(Screen.H / 2 - 1, text, color);
        Screen.Center(Screen.H / 2 + 1, "press any key", Rgb.Gray);
        Screen.Present();
        Screen.Key();
    }
}
