// Usage: Wrecca [game folder] [--test]
//        Wrecca export <game folder> [platform|all] [--single] [--needs-dotnet]
// With no folder, the game is the one packed inside the program (export --single), else game/ beside it.
try
{
    if (args.FirstOrDefault() == "export") return Export.Run(args[1..]);
    var dir = args.FirstOrDefault(a => !a.StartsWith("--"));
    Files.UsePacked = dir == null && Files.HasPacked;
    Db.Load(dir ?? Path.Combine(AppContext.BaseDirectory, "game"));
}
catch (Exception e) when (e is InvalidDataException or IOException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

if (args.Contains("--test"))
{
    Tests.Run();
    return 0;
}

Screen.Open();
try { World.Play(); }
finally { Screen.Close(); }
return 0;
