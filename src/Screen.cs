using System.Runtime.InteropServices;
using System.Text;

readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Hex(string hex)
    {
        var v = Convert.ToInt32(hex.TrimStart('#'), 16);
        return new((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public static readonly Rgb White = new(220, 220, 220), Gray = new(110, 110, 110), Black = new(0, 0, 0),
        Yellow = new(240, 200, 80), Red = new(220, 80, 70), Green = new(110, 200, 110), Blue = new(110, 160, 240);
}

// A grid of colored characters, drawn to the terminal in one write per frame with ANSI true color.
static class Screen
{
    public static int W, H;
    static char[,] _ch = new char[0, 0];
    static Rgb[,] _fg = new Rgb[0, 0], _bg = new Rgb[0, 0];

    public static void Open()
    {
        if (OperatingSystem.IsWindows() && GetConsoleMode(GetStdHandle(-11), out var mode))
            SetConsoleMode(GetStdHandle(-11), mode | 0x4); // ENABLE_VIRTUAL_TERMINAL_PROCESSING
        Console.OutputEncoding = Encoding.UTF8;
        Console.Write("\e[?1049h\e[?25l"); // alternate screen, hide cursor
    }

    public static void Close() => Console.Write("\e[0m\e[?25h\e[?1049l");

    public static ConsoleKeyInfo Key() => Console.ReadKey(true);

    public static void Clear()
    {
        W = Console.WindowWidth;
        H = Console.WindowHeight;
        if (_ch.GetLength(0) != H || _ch.GetLength(1) != W)
            (_ch, _fg, _bg) = (new char[H, W], new Rgb[H, W], new Rgb[H, W]);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                (_ch[y, x], _fg[y, x], _bg[y, x]) = (' ', Rgb.White, Rgb.Black);
    }

    public static void Put(int x, int y, char c, Rgb fg, Rgb? bg = null)
    {
        if (x < 0 || y < 0 || x >= W || y >= H) return;
        (_ch[y, x], _fg[y, x], _bg[y, x]) = (c, fg, bg ?? Rgb.Black);
    }

    public static void Text(int x, int y, string s, Rgb fg, Rgb? bg = null)
    {
        for (int i = 0; i < s.Length; i++) Put(x + i, y, s[i], fg, bg);
    }

    public static void Center(int y, string s, Rgb fg) => Text((W - s.Length) / 2, y, s, fg);

    public static List<string> WrapText(string text, int width)
    {
        var lines = new List<string>();
        var cur = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (cur.Length > 0 && cur.Length + 1 + word.Length > width) { lines.Add(cur); cur = word; }
            else cur = cur.Length == 0 ? word : cur + " " + word;
        }
        if (cur.Length > 0) lines.Add(cur);
        return lines;
    }

    // Word-wrap text into a column; returns the number of lines used.
    public static int Wrap(int x, int y, int width, string text, Rgb fg)
    {
        var lines = WrapText(text, width);
        for (int i = 0; i < lines.Count; i++) Text(x, y + i, lines[i], fg);
        return lines.Count;
    }

    // A +--+ box with a blank interior.
    public static void Box(int x, int y, int w, int h, Rgb fg)
    {
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                bool top = j == 0 || j == h - 1, side = i == 0 || i == w - 1;
                Put(x + i, y + j, top && side ? '+' : top ? '-' : side ? '|' : ' ', fg);
            }
    }

    public static string Bar(int val, int max, int width)
    {
        int n = max <= 0 ? 0 : Math.Clamp((int)Math.Ceiling((double)val * width / max), 0, width);
        return "[" + new string('#', n) + new string('-', width - n) + "]";
    }

    public static void Present()
    {
        var sb = new StringBuilder();
        Rgb? fg = null, bg = null;
        for (int y = 0; y < H; y++)
        {
            sb.Append($"\e[{y + 1};1H");
            for (int x = 0; x < (y == H - 1 ? W - 1 : W); x++) // skip the very last cell so the terminal never scrolls
            {
                if (_fg[y, x] != fg) { fg = _fg[y, x]; sb.Append($"\e[38;2;{fg.Value.R};{fg.Value.G};{fg.Value.B}m"); }
                if (_bg[y, x] != bg) { bg = _bg[y, x]; sb.Append($"\e[48;2;{bg.Value.R};{bg.Value.G};{bg.Value.B}m"); }
                sb.Append(_ch[y, x]);
            }
        }
        Console.Write(sb.ToString());
    }

    [DllImport("kernel32.dll")] static extern nint GetStdHandle(int handle);
    [DllImport("kernel32.dll")] static extern bool GetConsoleMode(nint handle, out uint mode);
    [DllImport("kernel32.dll")] static extern bool SetConsoleMode(nint handle, uint mode);
}
