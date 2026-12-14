using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;

// `Wrecca export <game folder> [platform|all] [--single] [--needs-dotnet]`: package a game for players.
// It builds the engine with `dotnet publish`, so it needs the Wrecca source folder and the .NET SDK.
static class Export
{
    const string Usage = """
        Usage: Wrecca export <game folder> [platform] [--single] [--needs-dotnet]
          platform        win-x64, linux-x64, osx-x64, osx-arm64, several with commas, or all (default: this computer's)
          --single        pack the game's data inside the program: one file, but players can't open or mod the data
          --needs-dotnet  a program under 1 MB that only runs where .NET 10 is installed
        """;
    static readonly string[] All = ["win-x64", "linux-x64", "osx-x64", "osx-arm64"];

    public static int Run(string[] args)
    {
        var words = args.Where(a => !a.StartsWith("--")).ToList();
        var unknown = args.Where(a => a.StartsWith("--") && a is not ("--single" or "--needs-dotnet")).ToList();
        if (words.Count is 0 or > 2 || unknown.Count > 0) { Console.Error.WriteLine(Usage); return 1; }
        bool single = args.Contains("--single"), needsDotnet = args.Contains("--needs-dotnet");
        var platforms = words.Count < 2 ? [RuntimeInformation.RuntimeIdentifier] : words[1] == "all" ? All : words[1].Split(',');

        var game = Path.GetFullPath(words[0]);
        Db.Load(game); // a game with problems is never exported; Program prints them
        var project = FindProject();
        if (project == null)
        {
            Console.Error.WriteLine("Exporting needs the Wrecca source folder: run it with `dotnet run -- export ...` from there.");
            return 1;
        }

        var name = Db.ShortName;
        var exports = Path.GetFullPath("exports");
        foreach (var rid in platforms)
        {
            var dir = Path.Combine(exports, $"{name}-{rid}");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Console.WriteLine($"Building {Db.Game.Title} for {rid}...");
            List<string> cmd = ["publish", project, "-c", "Release", "-r", rid, "-o", dir, "-nologo", "-v", "quiet",
                $"-p:AssemblyName={name}", $"-p:WreccaGame={game}", $"-p:WreccaPack={single}",
                "-p:PublishSingleFile=true", $"-p:SelfContained={!needsDotnet}", "-p:DebugType=none"];
            // The size savings: drop the parts of .NET the engine never calls, then compress what's left.
            if (!needsDotnet) cmd.AddRange(["-p:PublishTrimmed=true", "-p:EnableCompressionInSingleFile=true"]);
            using (var p = Process.Start("dotnet", cmd))
            {
                p.WaitForExit();
                if (p.ExitCode != 0) { Console.Error.WriteLine($"dotnet publish failed for {rid}."); return 1; }
            }
            var archive = Pack(dir, rid.StartsWith("win") ? null : name);
            Console.WriteLine($"  {archive}  ({new FileInfo(archive).Length / 1024.0 / 1024:0.0} MB)");
        }
        return 0;
    }

    static string? FindProject()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Wrecca.csproj"))) return Path.Combine(d.FullName, "Wrecca.csproj");
        return null;
    }

    // Windows gets a zip. Linux and macOS get a tar.gz, because the program must be marked executable
    // there and zips made on Windows can't carry that mark.
    static string Pack(string dir, string? unixProgram)
    {
        var root = Path.GetFileName(dir);
        if (unixProgram == null)
        {
            var zip = dir + ".zip";
            File.Delete(zip);
            ZipFile.CreateFromDirectory(dir, zip, CompressionLevel.Optimal, includeBaseDirectory: true);
            return zip;
        }
        var tgz = dir + ".tar.gz";
        using var file = File.Create(tgz);
        using var gz = new GZipStream(file, CompressionLevel.Optimal);
        using var tar = new TarWriter(gz);
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(dir, f).Replace('\\', '/');
            using var data = File.OpenRead(f);
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, $"{root}/{rel}")
            {
                DataStream = data,
                Mode = rel == unixProgram ? (UnixFileMode)0b111_101_101 : (UnixFileMode)0b110_100_100, // rwxr-xr-x or rw-r--r--
            });
        }
        return tgz;
    }
}
