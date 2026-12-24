// Installs Ara for one person, without administrator rights: the Hub, an engine, and "ara" for terminals.
//   ara-setup.exe [--quiet] [--to FOLDER] [--no-path]      uninstall.exe [--quiet]
// The archives of the Hub and of the engine follow the program inside its own file, then their two lengths and a mark.
using System.Diagnostics;
using System.Reflection;
using System.Text;
using Microsoft.Win32;
using Ara.Setup;
[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

static class Program
{
    static readonly string version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    static string Folder => Book.Folder;
    static string Hub => Path.Combine(Folder, "hub", "AraHub.exe");
    static string Start => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Ara Hub.lnk");
    static string Desktop => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Ara Hub.lnk");
    static string Commands => Path.Combine(Folder, "bin");
    const string Entry = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Ara Engine";

    [STAThread]
    static int Main(string[] args)
    {
        var list = args.ToList(); bool quiet = list.Remove("--quiet"), path = !list.Remove("--no-path");
        if (list.IndexOf("--to") is >= 0 and var at && at + 1 < list.Count) { Environment.SetEnvironmentVariable("ARA_HOME", Path.GetFullPath(list[at + 1])); list.RemoveRange(at, 2); }
        using var self = File.OpenRead(Environment.ProcessPath!); var (hub, engine) = Payload(self);
        bool remove = list.Remove("--uninstall") || hub == null;
        if (list.Count > 0) return Fail(quiet, $"Unknown: {string.Join(' ', list)}\n\nara-setup.exe [--quiet] [--to FOLDER] [--no-path]");
        return remove ? Uninstall(quiet) : Install(hub!, engine!, quiet, path);
    }
    static int Fail(bool quiet, string text)
    {
        Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder, "setup.txt"), text + "\n");
        if (!quiet) Dialog.Show("That did not work", text, ["Close"]);
        return 1;
    }

    // ---- what comes with this program
    static (Stream? hub, Stream? engine) Payload(FileStream self)
    {
        Span<byte> end = stackalloc byte[24]; self.Seek(-24, SeekOrigin.End); self.ReadExactly(end);
        if (!end[16..].SequenceEqual("ARASETUP"u8)) return (null, null);
        long hub = BitConverter.ToInt64(end), engine = BitConverter.ToInt64(end[8..]), first = self.Length - 24 - hub - engine;
        return (new Part(self, first, hub), new Part(self, first + hub, engine));
    }
    /// <summary>A stretch of a file as a file of its own.</summary>
    sealed class Part(FileStream all, long first, long length) : Stream
    {
        long at;
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer) { int n = RandomAccess.Read(all.SafeFileHandle, buffer[..(int)Math.Min(buffer.Length, length - at)], first + at); at += n; return n; }
        public override long Seek(long offset, SeekOrigin origin) => at = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? at : length);
        public override long Position { get => at; set => at = value; }
        public override long Length => length;
        public override bool CanRead => true; public override bool CanSeek => true; public override bool CanWrite => false;
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // ---- install
    static int Install(Stream hub, Stream engine, bool quiet, bool path)
    {
        if (!quiet && Dialog.Show($"Install Ara {version}", $"The Hub, the engine and its example games go into\n{Folder}\n\nNo administrator rights are needed, and nothing outside this folder changes except for the shortcuts.", ["Install"], ref path, "Let every terminal know the command \"ara\"") != 0) return 2;
        void Work(CancellationToken stop)
        {
            Book.Prepare(hub, Path.Combine(Folder, "hub"), stop); Book.Swap(Path.Combine(Folder, "hub"));
            var made = Book.Unpack(engine, stop);
            Directory.CreateDirectory(Commands); File.Copy(made.Tool, Path.Combine(Commands, "ara.exe"), true);
            Rest(path);
        }
        if (quiet) { try { Work(default); } catch (Exception e) when (Known(e)) { return Fail(true, e.Message); } return 0; }
        if (Dialog.Progress($"Installing Ara {version}", Work, Known) is { } trouble) return trouble == "" ? 2 : Fail(false, trouble);
        if (Dialog.Show("Ara is installed", "The Hub is in the start menu and on the desktop. It makes new games, opens the examples and keeps engines up to date.", ["Open the Hub", "Close"]) == 0) Process.Start(new ProcessStartInfo(Hub) { WorkingDirectory = Path.GetDirectoryName(Hub) });
        return 0;
    }
    static bool Known(Exception e) => e is Stop or IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception;
    /// <summary>Shortcuts, the command, and the entry in the list of installed programs.</summary>
    static void Rest(bool path)
    {
        Shortcut.Make(Start, Hub, "Games, examples and engines of Ara"); Shortcut.Make(Desktop, Hub, "Games, examples and engines of Ara");
        if (path) OnPath(true);
        // the uninstaller is this program without what it carries
        var tool = Path.Combine(Folder, "uninstall.exe");
        using (var self = File.OpenRead(Environment.ProcessPath!)) using (var copy = File.Create(tool))
        {
            Span<byte> end = stackalloc byte[24]; self.Seek(-24, SeekOrigin.End); self.ReadExactly(end); long left = self.Length - 24 - BitConverter.ToInt64(end) - BitConverter.ToInt64(end[8..]);
            self.Position = 0; var block = new byte[1 << 20]; while (left > 0) { int n = self.Read(block, 0, (int)Math.Min(block.Length, left)); copy.Write(block, 0, n); left -= n; }
        }
        using var key = Registry.CurrentUser.CreateSubKey(Entry);
        foreach (var (name, value) in new[] { ("DisplayName", "Ara"), ("DisplayVersion", version), ("Publisher", "Ara Engine"), ("DisplayIcon", Hub), ("InstallLocation", Folder), ("UninstallString", $"\"{tool}\""), ("QuietUninstallString", $"\"{tool}\" --quiet"), ("URLInfoAbout", "https://github.com/Ara-Engine/ara") }) key.SetValue(name, value);
        key.SetValue("EstimatedSize", (int)(new DirectoryInfo(Folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1024)); key.SetValue("NoModify", 1); key.SetValue("NoRepair", 1);
    }
    static void OnPath(bool there)
    {
        using var key = Registry.CurrentUser.CreateSubKey("Environment"); var old = key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
        var parts = old.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.TrimEnd('\\').Equals(Commands, StringComparison.OrdinalIgnoreCase)).ToList();
        // ahead of another ara.exe, such as the one of the first engine: the terminal starts the first it finds
        if (there) { int other = parts.FindIndex(p => File.Exists(Path.Combine(Environment.ExpandEnvironmentVariables(p), "ara.exe"))); parts.Insert(other < 0 ? parts.Count : other, Commands); }
        var now = string.Join(';', parts); if (now == old) return;
        key.SetValue("Path", now, RegistryValueKind.ExpandString); Dialog.Tell("Environment");
    }

    // ---- uninstall
    static int Uninstall(bool quiet)
    {
        // A program cannot delete its own file, so a copy in the folder for temporary files does the work.
        var here = Environment.ProcessPath!; var temp = Path.Combine(Path.GetTempPath(), "ara-uninstall.exe");
        if (!here.Equals(temp, StringComparison.OrdinalIgnoreCase))
        {
            var folder = Path.GetDirectoryName(here)!; if (!File.Exists(Path.Combine(folder, "hub", "AraHub.exe")) && !Directory.Exists(Path.Combine(folder, "engines"))) return Fail(quiet, "There is nothing of Ara beside this program.");
            File.Copy(here, temp, true); var start = new ProcessStartInfo(temp) { WorkingDirectory = Path.GetTempPath() }; foreach (var a in new[] { "--uninstall", "--to", folder }) start.ArgumentList.Add(a); if (quiet) start.ArgumentList.Add("--quiet");
            using var p = Process.Start(start)!; if (quiet) return 0; return 0;
        }
        if (!quiet && Dialog.Show("Remove Ara?", $"The Hub, all engines and the .NET SDK in\n{Folder}\nare deleted. Your games stay where they are.", ["Remove"]) != 0) return 2;
        void Work(CancellationToken stop)
        {
            Thread.Sleep(500); // until the first copy of this program has ended
            foreach (var part in new[] { "hub", "engines", "dotnet", "bin" }) { Console.WriteLine($"Deleting {part}"); if (Path.Combine(Folder, part) is var f && Directory.Exists(f)) try { Directory.Delete(f, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new Stop($"{e.Message}\nClose the Hub, the editor and the games that run, and try again."); } }
            foreach (var f in new[] { "ara.json", "models.json", "setup.txt", "uninstall.exe" }) File.Delete(Path.Combine(Folder, f));
            if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
            File.Delete(Start); File.Delete(Desktop); OnPath(false); Registry.CurrentUser.DeleteSubKeyTree(Entry, false);
        }
        if (quiet) { try { Work(default); } catch (Exception e) when (Known(e)) { return Fail(true, e.Message); } }
        else if (Dialog.Progress("Removing Ara", Work, Known) is { } trouble) return trouble == "" ? 2 : Fail(false, trouble);
        else Dialog.Show("Ara is removed", "Your games are still where they were.", ["Close"]);
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 >nul & del \"{here}\"") { CreateNoWindow = true, UseShellExecute = false });
        return 0;
    }
}
