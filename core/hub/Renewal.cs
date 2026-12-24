using System.Diagnostics;

/// <summary>How the Hub and the engine get newer without being asked: fetched while the Hub is open, and a new Hub takes over when it starts the next time.</summary>
sealed partial class Hub
{
    /// <summary>The version of the Hub that is unpacked and waits for the next start.</summary>
    static string ready = "";
    static bool Automatic { get => field; set { field = value; Book.Automatic = value; } } = Book.Automatic;

    /// <summary>At the very start: when a newer Hub waits, it takes the place of this one and starts instead.</summary>
    public static bool Renewed(string[] args)
    {
        try { if (!Book.Swap(AppContext.BaseDirectory)) return false; }
        catch (Exception e) when (e is Ara.Tool.Stop or IOException or UnauthorizedAccessException) { return false; } // another Hub holds the files. The next start tries again
        Launch(args); return true;
    }
    const string Flag = "ARA_RENEWED";
    static void Launch(IEnumerable<string> args)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { WorkingDirectory = AppContext.BaseDirectory }; foreach (var a in args) start.ArgumentList.Add(a);
        start.Environment[Flag] = "1"; Process.Start(start);
    }
    /// <summary>The new Hub says so once, and corrects the version in the list of installed programs of Windows.</summary>
    static void Told()
    {
        if (!App.Shipped) return;
        if (OperatingSystem.IsWindows() && Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Ara Engine", true) is { } entry) using (entry) if (Book.Same(entry.GetValue("InstallLocation") as string ?? "", Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!)) entry.SetValue("DisplayVersion", version);
        if (Environment.GetEnvironmentVariable(Flag) == null) return;
        Environment.SetEnvironmentVariable(Flag, null); /* not for what this one starts */ Skin.Say($"The Hub is on version {version} now", "sparkles");
    }
    /// <summary>Close this Hub and start the one that waits.</summary>
    static void Again()
    {
        try { Book.Swap(AppContext.BaseDirectory); } catch (Exception e) when (e is Ara.Tool.Stop or IOException or UnauthorizedAccessException) { Trouble("The Hub could not be updated", e.Message); return; }
        Launch([]); App.Quit();
    }

    /// <summary>Fetch whatever is newer than what is here, quietly. Called whenever the list of versions has arrived.</summary>
    static void StayNew()
    {
        if (!App.Shipped || !Automatic || Room < 5e9) return;
        if (newHub is { } hub && hub.Version != ready) Fetch(hub, true);
        if (Fresh is { } o && Engines.Any(e => e.Ours) && Job.Of("engine") == null) Job.Start("engine", $"Ara {o.Version}", () => Book.Get(o), j => { looked = -10; Refresh(false); if (j.Code == 0) Skin.Say($"{j.Title} is here", "box"); });
    }
    static long Room { get { try { Directory.CreateDirectory(Book.Folder); return new DriveInfo(Book.Folder).AvailableFreeSpace; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return 0; } } }
    /// <summary>Get a Hub and unpack it beside this one.</summary>
    static void Fetch(Book.Offer o, bool quiet)
    {
        if (Job.Of("hub") != null) return;
        Job.Start("hub", $"The Hub {o.Version}", () =>
        {
            var file = Path.Combine(Book.Folder, $"hub-{o.Version}.zip"); Shell.Fetch(o.Url, file, o.Digest, "Downloading");
            try { using var s = File.OpenRead(file); Book.Prepare(s, AppContext.BaseDirectory); } finally { File.Delete(file); }
        }, j =>
        {
            if (j.Code == 0) { ready = o.Version; if (!quiet) Again(); } else if (!quiet) Trouble("The Hub could not be updated", j.Text);
        });
    }
}
