// Usage: Wrecca [game folder] [--test]. The game folder defaults to the bundled demo in game/.
var dir = args.FirstOrDefault(a => !a.StartsWith("--")) ?? Path.Combine(AppContext.BaseDirectory, "game");
try { Db.Load(dir); }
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
