namespace Ara.Tool;

/// <summary>The engine this command line belongs to.</summary>
static class Engine
{
    /// <summary>The folder with core, games and the built library. Empty for a copy of this program that stands alone, so that "ara" works everywhere: it hands over to the newest engine.</summary>
    public static readonly string Root = Find();
    static string Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "core", "Game.props"))) return Path.TrimEndingDirectorySeparator(d.FullName); // the first one ends with a slash
        return "";
    }
    public static readonly string Core = Path.Combine(Root, "core"), Built = Path.Combine(Root, "out", "core", "engine");
    public static string Version => File.ReadAllText(Path.Combine(Core, "version.txt")).Trim();
    /// <summary>A copy of the repository, not a download.</summary>
    static bool Cloned => File.Exists(Path.Combine(Core, "build.py"));
    public static readonly string Here = OperatingSystem.IsWindows() ? "windows" : "linux";
    public static string Library(string system) => Path.Combine(Built, system == "windows" ? "ara.dll" : "libara.so");
    /// <summary>How to start this command line from elsewhere.</summary>
    public static string Tool => new Book.Installed(Root, Version, false).Tool;

    public static void Command(List<string> args)
    {
        if (args.Count == 0)
        {
            if (Book.Installs.Count == 0) Console.WriteLine("No engine yet. ara engine get   downloads the newest one");
            foreach (var e in Book.Installs) Console.WriteLine($"  {e.Version,-12}{(Book.Same(e.Root, Root) ? "this one    " : "            ")}{e.Root}");
            return;
        }
        if (args is ["get"])
        {
            args.Add("newest"); var newest = Book.Offers().FirstOrDefault();
            if (newest != null && Book.Installs.Find(e => e.Ours && e.Version == newest.Version) is { } here) { Console.WriteLine($"Ara {here.Version} is the newest there is, and it is here: {here.Root}"); return; }
        }
        if (args is ["get", var what])
        {
            using var file = File.Exists(what) ? File.OpenRead(what) : null;
            var engine = file != null ? Book.Unpack(file) : Book.Get(Book.Offers().Find(o => o.Version == what || what == "newest") ?? throw new Stop($"There is no Ara {what} for {Here}. There is: {string.Join(", ", Book.Offers().Select(o => o.Version))}"));
            Console.WriteLine($"Ara {engine.Version} is ready in {engine.Root}\nA game stays with the version it was made with. ara upgrade   in its folder moves it to this one");
        }
        else if (args is ["remove", var which]) { Book.Remove(Book.Installs.Find(e => e.Version == which && e.Ours) ?? throw new Stop($"No downloaded engine {which}")); Console.WriteLine($"Ara {which} is gone"); }
        else throw new Stop("ara engine            list them\nara engine get        download the newest one, or name a version or an archive\nara engine remove 0.1.0");
    }

    /// <summary>The .NET SDK and an engine when there is none, and in a copy of the repository the engine library.</summary>
    public static int Setup()
    {
        Dotnet.Fetch(); if (Root == "") { if (Book.Installs.Count == 0) Command(["get"]); else Console.WriteLine("Everything is here"); return 0; } Book.Know(Root);
        if (!Cloned) { Console.WriteLine("Everything is here"); return 0; }
        bool renderer = Directory.Exists(Path.Combine(Root, "out", "core", OperatingSystem.IsWindows() ? "wicked-windows" : "wicked-linux", "WickedEngine"));
        try { return Shell.Run(OperatingSystem.IsWindows() ? "python" : "python3", [Path.Combine(Core, "build.py"), .. renderer ? (string[])[] : ["--setup"]]); }
        catch (System.ComponentModel.Win32Exception) { throw new Stop("Building the engine itself needs Python 3. Games do not: download an engine instead of the repository"); }
    }
}
