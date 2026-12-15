// Walking the dungeon: the top-down map, encounters, story markers and events, and taking the stairs down.
static partial class World
{
    static Map _map = null!;
    static int _floor;
    static (int X, int Y) _pos;
    static readonly List<string> _log = [];
    static readonly Random _rng = new();

    // The title screen; a game over comes back here, so the player can load their save.
    public static void Play()
    {
        string? note = null;
        while (true)
        {
            List<string> options = HasSave ? ["Continue", "New game", "Quit"] : ["New game", "Quit"];
            int pick = Menu(Db.Game.Title, options, note, overMap: false);
            if (pick < 0 || options[pick] == "Quit") return;
            try
            {
                if (options[pick] == "Continue" && (note = LoadGame()) != null) continue;
                if (options[pick] == "New game")
                {
                    NewState();
                    Party.Gold = Db.Game.Gold;
                    foreach (var (id, n) in Db.Game.Items ?? []) Party.AddItem(id, n);
                    Enter(0);
                }
                Explore();
                return;
            }
            catch (GameOver) { End("GAME OVER", Rgb.Red); }
        }
    }

    static void NewState()
    {
        Script.Flags.Clear(); // before making heroes, whose skills and trees read flags
        Party.Reset();
        Script.Fired.Clear();
        _log.Clear();
    }

    // A small centered menu, on its own screen or over the map. Returns the pick, or -1 for Esc.
    static int Menu(string title, List<string> options, string? note, bool overMap)
    {
        int sel = 0;
        while (true)
        {
            if (overMap) DrawMap(); else Screen.Clear();
            int w = Math.Max(title.Length, options.Max(o => o.Length) + 4) + 8, h = options.Count + 4;
            int x = (Screen.W - w) / 2, y = (Screen.H - h) / 2;
            if (overMap) Screen.Box(x, y, w, h, Rgb.White);
            Screen.Center(y + 1, title, Rgb.Yellow);
            for (int i = 0; i < options.Count; i++)
                Screen.Center(y + 3 + i, (i == sel ? "> " : "  ") + options[i] + "  ", i == sel ? Rgb.Yellow : Rgb.White);
            if (note != null) Screen.Center(y + h + 1, note, Rgb.Red);
            Screen.Present();
            switch (Screen.Key().Key)
            {
                case ConsoleKey.UpArrow or ConsoleKey.W: sel = (sel + options.Count - 1) % options.Count; break;
                case ConsoleKey.DownArrow or ConsoleKey.S: sel = (sel + 1) % options.Count; break;
                case ConsoleKey.Enter or ConsoleKey.Spacebar: return sel;
                case ConsoleKey.Escape: return -1;
            }
        }
    }

    static void Explore()
    {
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
            if (key == ConsoleKey.T) { if (Db.Grid != null) GridScreen.Show(); else TreeScreen.Show(); }
            if (key == ConsoleKey.I) Items.Inventory();
            if (key == ConsoleKey.Escape)
            {
                List<string> options = Db.Game.SaveAnywhere ? ["Resume", "Save game", "Quit"] : ["Resume", "Quit"];
                int pick = Menu("Paused", options, null, overMap: true);
                if (pick >= 0 && options[pick] == "Save game") Log(SaveGame());
                if (pick >= 0 && options[pick] == "Quit") return;
            }
            if ((dx, dy) == (0, 0)) continue;

            var next = (X: _pos.X + dx, Y: _pos.Y + dy);
            if (_map.Encounters.TryGetValue(next, out var enc))
            {
                if (Fight(enc) == Outcome.Won) { _map.Encounters.Remove(next); _pos = next; }
                continue;
            }
            if (Marker(next) is { Solid: true }) { Trigger(next); continue; } // talk to an NPC, read a sign, open a chest
            if (!_map.Walkable(next.X, next.Y)) continue;
            _pos = next;
            if (Marker(_pos) != null) Trigger(_pos); // stepped onto a trigger
            if (_map.Tile(_pos.X, _pos.Y).Stairs)
            {
                if (_floor == Db.Game.Floors.Count - 1)
                {
                    Script.Fire("end");
                    End($"You have conquered {Db.Game.Title}.", Rgb.Yellow);
                    return;
                }
                Enter(_floor + 1);
            }
        }
    }

    // Any battle, from the map or a story scene, with its story events around it. Losing ends the game.
    public static Outcome Fight(string encounter)
    {
        Script.Fire("battleStart", encounter: encounter);
        var outcome = Battle.Fight(encounter, _rng);
        if (outcome == Outcome.Lost) throw new GameOver();
        if (outcome == Outcome.Won) Script.Fire("battleWon", encounter: encounter);
        return outcome;
    }

    // A marker only exists while its condition holds.
    static MarkerDef? Marker((int X, int Y) p) =>
        _map.Markers.TryGetValue(p, out var g) && Script.Met(Db.Markers[g].If) ? Db.Markers[g] : null;

    static void Trigger((int X, int Y) p)
    {
        var m = Db.Markers[_map.Markers[p]];
        if (m.Once) _map.Markers.Remove(p);
        Script.Run(m.Scene);
    }

    static void Enter(int i)
    {
        var f = Db.Game.Floors[i];
        _floor = i;
        _map = f.Map != null ? Map.Load(f.Map) : Map.Generate(f.Gen!, f.Gen!.Seed is int seed ? new Random(seed) : _rng);
        _pos = _map.Start;
        if (i > 0) Party.Award(r => r.PerFloor, Party.Heroes);
        // floorRest off: no free rest; a game can still rest on its own terms with a floor event that runs @heal.
        if (Db.Game.FloorRest) foreach (var h in Party.Heroes) (h.Hp, h.Mp) = (h.Stat("hp"), h.Stat("mp"));
        Log(i == 0 ? $"Welcome to {Db.Game.Title}." : $"You descend to floor {i + 1}." + (Db.Game.FloorRest ? " The party rests." : ""));
        if (i == 0) Script.Fire("start");
        Script.Fire("floor", floor: i + 1);
    }

    static void Log(string s) => _log.Add(s);

    static void Draw()
    {
        DrawMap();
        Screen.Present();
    }

    // The map and status bar, without presenting, so story boxes can draw on top.
    public static void DrawMap()
    {
        Screen.Clear();
        int viewW = Screen.W, viewH = Screen.H - 4;
        // Follow the party; center maps smaller than the view.
        int cx = Math.Clamp(_pos.X - viewW / 2, 0, Math.Max(0, _map.W - viewW));
        int cy = Math.Clamp(_pos.Y - viewH / 2, 0, Math.Max(0, _map.H - viewH));
        int ox = Math.Max(0, (viewW - _map.W) / 2), oy = Math.Max(0, (viewH - _map.H) / 2);
        int? sight = Db.Game.Floors[_floor].Sight + Party.Heroes.Max(h => h.Stat("sight"));
        void At(int x, int y, char c, Rgb color)
        {
            // ponytail: light ignores walls and nothing is remembered; add line of sight and a seen-map if dark floors need them
            if (sight is int r && !InSight(x - _pos.X, y - _pos.Y, r)) return;
            if (x >= cx && y >= cy && x - cx < viewW && y - cy < viewH) Screen.Put(ox + x - cx, oy + y - cy, c, color);
        }

        for (int x = 0; x < _map.W; x++)
            for (int y = 0; y < _map.H; y++)
                At(x, y, _map.Cells[x, y], Rgb.Hex(_map.Tile(x, y).Color));
        foreach (var ((x, y), id) in _map.Encounters)
            At(x, y, Db.Encounters[id].Glyph, Rgb.Hex(Db.Encounters[id].Color));
        foreach (var (p, g) in _map.Markers)
            if (Marker(p) is { } m) At(p.X, p.Y, m.Show ?? g, Rgb.Hex(m.Color));
        At(_pos.X, _pos.Y, '@', Rgb.Hex(Db.Game.PlayerColor));

        int hud = Screen.H - 4;
        Screen.Text(0, hud, new string('-', Screen.W), Rgb.Gray);
        Screen.Text(2, hud, $" arrows/WASD move   I items   T {(Db.Grid != null ? "sphere grid" : "skill trees")}   Esc menu", Rgb.Gray);
        var status = $"{Db.Game.Title}  floor {_floor + 1}/{Db.Game.Floors.Count}   {Party.Gold} {Db.Game.Currency}   " +
            string.Join("   ", Party.Heroes.Select(h => $"{h.Name} Lv{h.Level} {h.Hp}/{h.Stat("hp")}"));
        Screen.Text(1, hud + 1, status, Rgb.Yellow);
        if (Party.Progress.Points > 0 || Party.Heroes.Any(h => h.Progress.Points > 0))
            Screen.Text(1 + status.Length + 3, hud + 1, "(skill points to spend)", Rgb.Green);
        var shown = _log.TakeLast(2).ToList();
        for (int i = 0; i < shown.Count; i++) Screen.Text(1, hud + 2 + i, shown[i], Rgb.White);
    }

    // A circle of r rows; terminal cells are about twice as tall as wide, so it reaches 2r columns sideways.
    public static bool InSight(int dx, int dy, int r) => dx * dx + 4 * dy * dy <= 4 * r * r;

    static void End(string text, Rgb color)
    {
        Screen.Clear();
        Screen.Center(Screen.H / 2 - 1, text, color);
        Screen.Center(Screen.H / 2 + 1, "press any key", Rgb.Gray);
        Screen.Present();
        Screen.Key();
    }
}
