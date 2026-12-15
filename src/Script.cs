// One line of a scene. Kind: 'n' narration, 's' speech (Arg = speaker), '?' choice (Arg = scene to jump to, or ""),
// '@' command (Text = command name, Arg = its arguments).
record Line(char Kind, string Text, string Arg, string Where);
record Scene(string Id, bool Full, List<Line> Lines);

class GameOver : Exception { }

// Story scenes from the game's story/*.txt files, the events that play them, and the flags they set.
static class Script
{
    public static Dictionary<string, Scene> Scenes = [];
    public static readonly HashSet<string> Flags = [];
    public static readonly HashSet<int> Fired = []; // indexes of story.json events already played

    // Parse every story file; returns the problems found.
    public static List<string> Load()
    {
        var errs = new List<string>();
        Scenes = [];
        var speakers = (Db.Story.Speakers ?? []).Keys.Concat(Db.Game.Party.Select(h => h.Name)).ToHashSet();
        foreach (var file in Files.List("story", ".txt"))
        {
            Scene? scene = null;
            var lines = Files.Lines(file);
            for (int n = 0; n < lines.Length; n++)
            {
                var raw = lines[n].Trim();
                var where = $"{file} line {n + 1}";
                if (raw.Length == 0 || raw.StartsWith("//")) continue;
                if (raw[0] == '#')
                {
                    var words = raw[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (words.Length == 0) { errs.Add($"{where}: a scene needs a name"); continue; }
                    scene = new Scene(words[0], words.Contains("full"), []);
                    if (!Scenes.TryAdd(scene.Id, scene)) errs.Add($"{where}: scene '{scene.Id}' is defined twice");
                    continue;
                }
                if (scene == null) { errs.Add($"{where}: text before the first # scene"); continue; }
                if (raw[0] == '?')
                {
                    var (text, target) = Arrow(raw[1..]);
                    scene.Lines.Add(new('?', text, target, where));
                }
                else if (raw[0] == '@')
                {
                    var cmd = raw[1..].Split(' ', 2);
                    scene.Lines.Add(new('@', cmd[0], cmd.Length > 1 ? cmd[1].Trim() : "", where));
                }
                else
                {
                    // "Name: words" is speech when Name is a hero or a speaker in story.json; anything else is narration.
                    int colon = raw.IndexOf(':');
                    bool speech = colon > 0 && speakers.Contains(raw[..colon].Trim());
                    scene.Lines.Add(speech ? new('s', raw[(colon + 1)..].Trim(), raw[..colon].Trim(), where) : new('n', raw, "", where));
                }
            }
        }
        foreach (var s in Scenes.Values)
            foreach (var l in s.Lines) errs.AddRange(LineErrors(l));
        return errs;
    }

    static List<string> LineErrors(Line l)
    {
        var errs = new List<string>();
        void Need(bool ok, string msg) { if (!ok) errs.Add($"{l.Where}: {msg}"); }
        void SceneRef(string id) => Need(Scenes.ContainsKey(id), $"unknown scene '{id}'");
        if (l.Kind == '?' && l.Arg != "") SceneRef(l.Arg);
        if (l.Kind != '@') return errs;
        var args = l.Arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (l.Text)
        {
            case "set" or "clear":
                Need(args.Length == 1, $"@{l.Text} takes one flag name");
                break;
            case "goto":
                Need(args.Length == 1, "@goto takes a scene");
                if (args.Length == 1) SceneRef(args[0]);
                break;
            case "if":
                var (cond, target) = Arrow(l.Arg);
                Need(cond != "" && target != "", "@if needs a condition and '-> scene'");
                if (target != "") SceneRef(target);
                errs.AddRange(CondErrors(cond, l.Where));
                break;
            case "give" or "take":
                Need(args.Length is 1 or 2 && Db.Items.ContainsKey(args[0]) && (args.Length == 1 || int.TryParse(args[1], out var count) && count > 0),
                    $"@{l.Text} takes an item id and an optional count");
                break;
            case "gold":
                Need(args.Length == 1 && (int.TryParse(args[0], out _) || args[0].StartsWith('=') && int.TryParse(args[0][1..], out var to) && to >= 0),
                    "@gold takes a number to add (negative to take), or =N to set");
                break;
            case "xp":
                Need(args.Length == 1 && int.TryParse(args[0], out _), $"@{l.Text} takes a number");
                break;
            case "points":
                var who = l.Arg.Split(' ', 2) is [_, var w] ? w.Trim() : null;
                Need(args.Length >= 1 && int.TryParse(args[0], out var pts) && pts > 0 && (who is null or "party" || Db.Game.Party.Any(h => h.Name == who)),
                    "@points takes a positive number, then optionally a hero's name or 'party'");
                break;
            case "battle":
                Need(args.Length == 1 && Db.Encounters.ContainsKey(args[0]), "@battle takes an encounter id");
                break;
            case "shop":
                Need(args.Length == 1 && (Db.Story.Shops ?? []).ContainsKey(args[0]), "@shop takes a shop id from story.json");
                break;
            case "end" or "heal" or "save":
                break;
            default:
                Need(false, $"unknown command @{l.Text}");
                break;
        }
        return errs;
    }

    static (string Left, string Right) Arrow(string s)
    {
        int i = s.IndexOf("->");
        return i < 0 ? (s.Trim(), "") : (s[..i].Trim(), s[(i + 2)..].Trim());
    }

    // Conditions are comma-separated and must all hold: flag, !flag, item:id (have at least one), gold:N (have at least N).
    public static bool Met(string? cond) => string.IsNullOrWhiteSpace(cond) || cond.Split(',').All(term =>
    {
        term = term.Trim();
        bool not = term.StartsWith('!');
        if (not) term = term[1..];
        bool holds = term.StartsWith("item:") ? Party.Count(term[5..]) > 0
            : term.StartsWith("gold:") ? Party.Gold >= int.Parse(term[5..])
            : Flags.Contains(term);
        return holds != not;
    });

    public static List<string> CondErrors(string? cond, string where)
    {
        var errs = new List<string>();
        foreach (var raw in (cond ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = raw.Trim().TrimStart('!');
            if (t.StartsWith("item:") && !Db.Items.ContainsKey(t[5..])) errs.Add($"{where}: unknown item '{t[5..]}' in condition '{cond}'");
            if (t.StartsWith("gold:") && !int.TryParse(t[5..], out _)) errs.Add($"{where}: '{t}' needs a number after gold:");
        }
        return errs;
    }

    // Play every scene whose event matches, in story.json order.
    public static void Fire(string on, int? floor = null, string? encounter = null)
    {
        var events = Db.Story.Events ?? [];
        for (int i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e.On != on || (e.Floor != null && e.Floor != floor) || (e.Encounter != null && e.Encounter != encounter)) continue;
            if ((e.Once && Fired.Contains(i)) || !Met(e.If)) continue;
            Fired.Add(i);
            Run(e.Scene);
        }
    }

    public static void Run(string id)
    {
        var scene = Scenes[id];
        var page = new List<(string Text, Rgb Color)>(); // what is on screen: a whole page for full scenes, the last line otherwise
        int i = 0;
        void Jump(string to) { scene = Scenes[to]; i = 0; page = []; }
        void Note(string text, Rgb color) => Say(scene, page, text, color);

        while (i < scene.Lines.Count)
        {
            var l = scene.Lines[i++];
            switch (l.Kind)
            {
                case 'n':
                    Say(scene, page, l.Text, Rgb.White);
                    break;
                case 's':
                    Say(scene, page, l.Text, Rgb.White, l.Arg);
                    break;
                case '?':
                    var options = scene.Lines.Skip(i - 1).TakeWhile(x => x.Kind == '?').ToList();
                    i += options.Count - 1;
                    var pick = options[Choose(scene, page, options.Select(o => o.Text).ToList())];
                    if (pick.Arg != "") Jump(pick.Arg);
                    break;
                case '@':
                    var args = l.Arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    switch (l.Text)
                    {
                        // Flags can switch skills, equipment, trees and heroes on or off, so heroes are recomputed.
                        // ponytail: only flag changes re-check them; refresh on gold/item changes too if a game gates on item: or gold:
                        case "set" or "clear":
                            foreach (var news in Party.SetFlag(l.Arg, l.Text == "set")) Note(news, Rgb.Green);
                            break;
                        case "goto": Jump(l.Arg); break;
                        case "if":
                            var (cond, target) = Arrow(l.Arg);
                            if (Met(cond)) Jump(target);
                            break;
                        case "end": return;
                        case "give" or "take":
                            int n = args.Length > 1 ? int.Parse(args[1]) : 1;
                            var name = Db.Items[args[0]].Name + (n > 1 ? $" x{n}" : "");
                            if (l.Text == "give") { Party.AddItem(args[0], n); Note($"Received {name}.", Rgb.Yellow); }
                            else { Party.AddItem(args[0], -Math.Min(n, Party.Count(args[0]))); Note($"Handed over {name}.", Rgb.Yellow); }
                            break;
                        case "gold" when l.Arg.StartsWith('='): // "@gold =0": set, not add
                            Party.Gold = int.Parse(l.Arg[1..]);
                            Note($"You have {Party.Gold} {Db.Game.Currency}.", Rgb.Yellow);
                            break;
                        case "gold":
                            int gold = int.Parse(l.Arg);
                            Party.Gold = Math.Max(0, Party.Gold + gold);
                            Note(gold >= 0 ? $"Received {gold} {Db.Game.Currency}." : $"Paid {-gold} {Db.Game.Currency}.", Rgb.Yellow);
                            break;
                        case "xp":
                            int xp = int.Parse(l.Arg);
                            Note($"The party gains {xp} XP.", Rgb.Yellow);
                            foreach (var h in Party.Heroes.Where(h => h.Alive))
                                foreach (var news in h.GainXp(xp)) Note(news, Rgb.Green);
                            break;
                        case "points":
                            // "@points 2" for every hero, "@points 2 Mira" for one, "@points 2 party" for the shared trees.
                            int pts = int.Parse(args[0]);
                            var to = l.Arg.Split(' ', 2) is [_, var w] ? w.Trim() : null;
                            if (to == "party") Party.Progress.Points += pts;
                            else foreach (var h in Party.Heroes.Where(h => to == null || h.Name == to)) h.Progress.Points += pts;
                            Note($"{to ?? "The party"} gains {pts} skill point{(pts == 1 ? "" : "s")}" + (to == "party" ? " to share." : "."), Rgb.Green);
                            break;
                        case "heal":
                            foreach (var h in Party.Heroes) (h.Hp, h.Mp) = (h.Stat("hp"), h.Stat("mp"));
                            Note("The party is fully restored.", Rgb.Green);
                            break;
                        case "battle": World.Fight(l.Arg); break; // throws GameOver if the party falls
                        case "shop": Items.Shop(l.Arg); break;
                        case "save": Note(World.SaveGame(), Rgb.Green); break; // save points, for games that turn saveAnywhere off
                    }
                    break;
            }
        }
    }

    static Rgb SpeakerColor(string name) =>
        Db.Story.Speakers?.GetValueOrDefault(name) is { } hex ? Rgb.Hex(hex) : Rgb.Green;

    static void Say(Scene s, List<(string Text, Rgb Color)> page, string text, Rgb color, string? speaker = null)
    {
        if (s.Full) page.Add(speaker == null ? (text, color) : ($"{speaker}: {text}", SpeakerColor(speaker)));
        else
        {
            page.Clear();
            if (speaker != null) page.Add((speaker, SpeakerColor(speaker)));
            page.Add((text, color));
        }
        Draw(s, page, null, 0);
        Screen.Key();
    }

    static int Choose(Scene s, List<(string Text, Rgb Color)> page, List<string> options)
    {
        int sel = 0;
        while (true)
        {
            Draw(s, page, options, sel);
            switch (Screen.Key().Key)
            {
                case ConsoleKey.UpArrow or ConsoleKey.W: sel = (sel + options.Count - 1) % options.Count; break;
                case ConsoleKey.DownArrow or ConsoleKey.S: sel = (sel + 1) % options.Count; break;
                case ConsoleKey.Enter or ConsoleKey.Spacebar: return sel;
            }
        }
    }

    // Full scenes fill the screen with centered text; others sit in a box over the map.
    static void Draw(Scene s, List<(string Text, Rgb Color)> lines, List<string>? options, int sel)
    {
        if (s.Full) Screen.Clear(); else World.DrawMap();
        int w = s.Full ? Math.Min(72, Screen.W - 4) : Screen.W - 6;
        var rows = new List<(string Text, Rgb Color)>();
        foreach (var (t, c) in lines)
        {
            rows.AddRange(Screen.WrapText(t, w).Select(r => (r, c)));
            if (s.Full) rows.Add(("", c));
        }
        if (options != null)
        {
            if (!s.Full && rows.Count > 0) rows.Add(("", Rgb.White));
            for (int i = 0; i < options.Count; i++)
                rows.Add(((i == sel ? "> " : "  ") + options[i], i == sel ? Rgb.Yellow : Rgb.White));
        }

        if (s.Full)
        {
            var fit = rows.TakeLast(Screen.H - 2).ToList();
            int top = Math.Max(1, (Screen.H - fit.Count) / 2), x = (Screen.W - w) / 2;
            for (int i = 0; i < fit.Count; i++) Screen.Text(x, top + i, fit[i].Text, fit[i].Color);
        }
        else
        {
            var fit = rows.TakeLast(Screen.H / 2).ToList();
            int y = Screen.H - fit.Count - 2;
            Screen.Box(0, y, Screen.W, fit.Count + 2, Rgb.White);
            for (int i = 0; i < fit.Count; i++) Screen.Text(3, y + 1 + i, fit[i].Text, fit[i].Color);
        }
        Screen.Present();
    }
}
