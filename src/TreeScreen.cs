// Spend skill points. One page per hero, plus a party page when the game has party-wide trees.
static class TreeScreen
{
    record Page(string Title, Progress Progress, List<string> Trees, Action Refresh);

    public static void Show()
    {
        var pages = Party.Heroes.Select(h => new Page($"{h.Name} - {h.Class.Name} Lv {h.Level}", h.Progress, h.Trees, h.Refresh)).ToList();
        if (Db.Game.PartyTrees is { Count: > 0 } shared) pages.Add(new Page("Party (shared)", Party.Progress, shared, Party.Refresh));
        int page = 0, tree = 0, sel = 0;
        var msg = "";
        while (true)
        {
            var p = pages[page];
            List<(string Id, string Prefix)> rows = p.Trees.Count == 0 ? [] : Rows(Db.Trees[p.Trees[tree]]);
            Draw(p, tree, sel, rows, msg);
            switch (Screen.Key().Key)
            {
                case ConsoleKey.Escape or ConsoleKey.T:
                    return;
                case ConsoleKey.LeftArrow or ConsoleKey.A:
                    (page, tree, sel, msg) = ((page + pages.Count - 1) % pages.Count, 0, 0, "");
                    break;
                case ConsoleKey.RightArrow or ConsoleKey.D:
                    (page, tree, sel, msg) = ((page + 1) % pages.Count, 0, 0, "");
                    break;
                case ConsoleKey.Tab:
                    if (p.Trees.Count > 0) (tree, sel, msg) = ((tree + 1) % p.Trees.Count, 0, "");
                    break;
                case ConsoleKey.UpArrow or ConsoleKey.W:
                    if (rows.Count > 0) sel = (sel + rows.Count - 1) % rows.Count;
                    break;
                case ConsoleKey.DownArrow or ConsoleKey.S:
                    if (rows.Count > 0) sel = (sel + 1) % rows.Count;
                    break;
                case ConsoleKey.Enter or ConsoleKey.Spacebar:
                    if (rows.Count == 0) break;
                    var (tid, nid) = (p.Trees[tree], rows[sel].Id);
                    if (p.Progress.Learn(tid, nid)) { p.Refresh(); msg = $"Learned {Db.Trees[tid].Nodes[nid].Name}."; }
                    else msg = p.Progress.WhyNot(tid, nid)!;
                    break;
            }
        }
    }

    // The tree as an indented outline: each node sits under its first requirement.
    public static List<(string Id, string Prefix)> Rows(TreeDef t)
    {
        var rows = new List<(string, string)>();
        void Walk(string? parent, string indent)
        {
            var kids = t.Nodes.Keys.Where(id => t.Nodes[id].Requires?.FirstOrDefault() == parent).ToList();
            for (int i = 0; i < kids.Count; i++)
            {
                bool last = i == kids.Count - 1;
                rows.Add((kids[i], parent == null ? "" : indent + (last ? "`-- " : "|-- ")));
                Walk(kids[i], parent == null ? "" : indent + (last ? "    " : "|   "));
            }
        }
        Walk(null, "");
        return rows;
    }

    static void Draw(Page p, int tree, int sel, List<(string Id, string Prefix)> rows, string msg)
    {
        Screen.Clear();
        Screen.Text(1, 0, $"< {p.Title} >", Rgb.Yellow);
        var points = $"Points: {p.Progress.Points}";
        Screen.Text(Screen.W - points.Length - 1, 0, points, Rgb.Green);
        int x = 1;
        for (int i = 0; i < p.Trees.Count; i++)
        {
            var name = Db.Trees[p.Trees[i]].Name;
            Screen.Text(x, 1, i == tree ? $"[{name}]" : $" {name} ", i == tree ? Rgb.Yellow : Rgb.Gray);
            x += name.Length + 3;
        }
        Screen.Text(0, 2, new string('-', Screen.W), Rgb.Gray);
        Screen.Text(1, Screen.H - 2, "<-/-> character   Tab tree   up/down select   Enter learn   Esc back", Rgb.Gray);
        Screen.Text(1, Screen.H - 1, msg, Rgb.White);
        if (rows.Count == 0) { Screen.Text(1, 4, "No skill trees here.", Rgb.Gray); Screen.Present(); return; }

        var tid = p.Trees[tree];
        var t = Db.Trees[tid];
        int listH = Screen.H - 6, top = Math.Max(0, sel - listH + 1);
        for (int i = top; i < rows.Count && i - top < listH; i++)
        {
            var (id, prefix) = rows[i];
            var n = t.Nodes[id];
            int r = p.Progress.Rank(tid, id);
            var color = i == sel ? Rgb.Yellow : r >= n.MaxRank ? Rgb.Green : r > 0 ? Rgb.Blue
                : p.Progress.WhyNot(tid, id) == null ? Rgb.White : Rgb.Gray;
            Screen.Text(1, 3 + i - top, (i == sel ? "> " : "  ") + prefix + $"[{r}/{n.MaxRank}] {n.Name}", color);
        }

        // Details of the selected node.
        var sid = rows[sel].Id;
        var sn = t.Nodes[sid];
        int dx = Screen.W / 2 + 2, dw = Screen.W - dx - 1, y = 4;
        Screen.Text(dx, 3, sn.Name, Rgb.Yellow);
        y += Screen.Wrap(dx, y, dw, sn.Desc, Rgb.White) + 1;
        Screen.Text(dx, y++, $"Rank {p.Progress.Rank(tid, sid)}/{sn.MaxRank}   Cost {sn.Cost}", Rgb.White);
        if (sn.Stats is { Count: > 0 })
            Screen.Text(dx, y++, "Per rank: " + string.Join(", ", sn.Stats.Select(kv => $"{kv.Value:+0;-0} {kv.Key}")), Rgb.Green);
        if (sn.Skills is { Count: > 0 })
            Screen.Text(dx, y++, "Teaches: " + string.Join(", ", sn.Skills.Select(s => Db.Skills[s].Name)), Rgb.Blue);
        if (sn.Requires is { Count: > 0 })
            Screen.Text(dx, y++, "Requires: " + string.Join(", ", sn.Requires.Select(r => t.Nodes[r].Name)), Rgb.White);
        var why = p.Progress.WhyNot(tid, sid);
        Screen.Text(dx, y + 1, why ?? "Enter to learn.", why == null ? Rgb.Green : Rgb.Red);
        Screen.Present();
    }
}
