using System.IO.Compression;
using System.Text.Json.Nodes;
namespace Ara.Tool;

/// <summary>What Ara knows on this computer: its engines, and the projects somebody worked on. The command line and the Hub share this file.</summary>
static class Book
{
    public sealed record Project(string Path, DateTime Opened)
    {
        public string Name => System.IO.Path.GetFileName(Path);
        /// <summary>The engine it was made with. Empty when it takes whatever there is.</summary>
        public string Version => VersionOf(Path);
    }
    public sealed record Installed(string Root, string Version, bool Ours)
    {
        /// <summary>Its command line.</summary>
        public string Tool => Path.Combine(Root, !OperatingSystem.IsWindows() ? "ara" : File.Exists(Path.Combine(Root, "ara.exe")) ? "ara.exe" : "ara.cmd");
    }
    /// <summary>A version that can be downloaded.</summary>
    public sealed record Offer(string Version, DateTime Date, string Notes, string Url, long Size, string Digest);

    /// <summary>Engines, the .NET SDK and this list. ARA_HOME moves it.</summary>
    public static string Folder { get; } = Environment.GetEnvironmentVariable("ARA_HOME") is { Length: > 0 } set ? Path.GetFullPath(set)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Ara Engine");
    static string List => Path.Combine(Folder, "ara.json");

    static JsonObject Read() { try { return File.Exists(List) ? JsonNode.Parse(File.ReadAllText(List)) as JsonObject ?? [] : []; } catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { return []; } }
    static void Change(Action<JsonObject> change)
    {
        Directory.CreateDirectory(Folder);
        using var one = Alone();
        var all = Read(); change(all);
        File.WriteAllText(List + ".part", all.Pretty()); File.Move(List + ".part", List, true);
    }
    /// <summary>The Hub and a command may write at the same moment.</summary>
    static FileStream? Alone()
    {
        for (int tries = 0; tries < 100; ++tries) try { return new(List + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(20); }
        return null;
    }
    public static bool Same(string a, string b) => a != "" && b != "" && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // ---- projects
    public static bool IsGame(string folder) => Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.csproj").Any();
    /// <summary>The newest first. Folders that are gone are left out, but stay in the list: they may be on a drive that is not connected.</summary>
    public static List<Project> Projects => [.. (Read()["projects"] as JsonObject ?? []).Where(p => IsGame(p.Key)).Select(p => new Project(p.Key, DateTime.TryParse((string?)p.Value, null, System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at : default)).OrderByDescending(p => p.Opened)];
    public static void Remember(string folder) => Change(all =>
    {
        var list = all["projects"] as JsonObject; if (list == null) all["projects"] = list = [];
        foreach (var old in list.Select(p => p.Key).Where(k => Same(k, folder)).ToList()) list.Remove(old);
        list[Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))] = DateTime.UtcNow.ToString("o");
    });
    /// <summary>Take it off the list. The folder stays.</summary>
    public static void Forget(string folder) => Change(all => { if (all["projects"] is JsonObject list) foreach (var old in list.Select(p => p.Key).Where(k => Same(k, folder)).ToList()) list.Remove(old); });
    public static string VersionOf(string game) => Directory.EnumerateFiles(game, "*.csproj").FirstOrDefault() is { } file && File.ReadAllText(file) is var text && text.IndexOf("<AraVersion>") is >= 0 and var i ? text[(i + 12)..text.IndexOf('<', i + 12)].Trim() : "";

    // ---- engines
    static string Engines => Path.Combine(Folder, "engines");
    static Installed? At(string root, bool ours) => File.Exists(Path.Combine(root, "core", "Game.props")) && Path.Combine(root, "core", "version.txt") is var file && File.Exists(file) ? new(Path.TrimEndingDirectorySeparator(root), File.ReadAllText(file).Trim(), ours) : null;
    /// <summary>Every engine here, the newest first: downloaded ones, and copies of the repository that were used.</summary>
    public static List<Installed> Installs
    {
        get
        {
            var all = Directory.Exists(Engines) ? Directory.GetDirectories(Engines).Select(d => At(d, true)) : [];
            all = all.Concat((Read()["engines"] as JsonArray ?? []).Select(e => At((string)e!, false)));
            return [.. all.OfType<Installed>().OrderByDescending(e => e.Version, Newer).ThenByDescending(e => e.Ours)];
        }
    }
    public static void Know(string root)
    {
        if (Same(Path.GetDirectoryName(root)!, Engines) || Installs.Any(e => Same(e.Root, root))) return;
        Change(all => { var list = all["engines"] as JsonArray; if (list == null) all["engines"] = list = []; list.Add((JsonNode)root); });
    }
    public static void Remove(Installed engine)
    {
        if (engine.Ours) { var going = engine.Root + ".old"; Directory.Move(engine.Root, going); Directory.Delete(going, true); } // a program that still runs from it stops the move, and nothing is half gone
        else Change(all => { if (all["engines"] is JsonArray list) foreach (var e in list.Where(e => Same((string)e!, engine.Root)).ToList()) list.Remove(e); });
    }
    public static readonly Comparer<string> Newer = Comparer<string>.Create((a, b) =>
    {
        static (Version, string) Parts(string v) { var i = v.IndexOf('-'); return (System.Version.TryParse(i < 0 ? v : v[..i], out var n) ? n : new(), i < 0 ? "~" : v[i..]); } // 0.2.0-beta comes before 0.2.0
        var (x, y) = (Parts(a), Parts(b)); return x.Item1 != y.Item1 ? x.Item1.CompareTo(y.Item1) : string.CompareOrdinal(x.Item2, y.Item2);
    });

    static string System_ => OperatingSystem.IsWindows() ? "windows" : "linux";
    /// <summary>What can be downloaded, the newest first.</summary>
    public static List<Offer> Offers(string part = "engine")
    {
        var from = Environment.GetEnvironmentVariable("ARA_RELEASES") is { Length: > 0 } set ? set : "https://api.github.com/repos/Ara-Engine/ara/releases?per_page=50";
        var all = JsonNode.Parse(from.StartsWith("http") ? Shell.Fetch(from) : File.ReadAllBytes(from))!.AsArray(); var found = new List<Offer>();
        foreach (var r in all)
            if ((string?)r!["tag_name"] is ['v', .. var version] && (bool?)r["draft"] != true)
                foreach (var a in r["assets"]!.AsArray())
                    if ((string)a!["name"]! == $"ara-{part}-{version}-{System_}.zip" && (string?)a["digest"] is { } digest && digest.StartsWith("sha256:"))
                        found.Add(new(version, DateTime.Parse((string?)r["published_at"] ?? "2000-01-01", null, System.Globalization.DateTimeStyles.RoundtripKind), (string?)r["body"] ?? "", (string)a["browser_download_url"]!, (long)a["size"]!, digest[7..]));
        return [.. found.OrderByDescending(o => o.Version, Newer)];
    }
    public static Installed Get(Offer offer)
    {
        var file = Path.Combine(Folder, $"engine-{offer.Version}.zip");
        Shell.Fetch(offer.Url, file, offer.Digest, $"Ara {offer.Version}");
        try { using var s = File.OpenRead(file); return Unpack(s); } finally { File.Delete(file); }
    }
    /// <summary>Put an engine from its archive next to the others.</summary>
    public static Installed Unpack(Stream archive, CancellationToken stop = default)
    {
        var part = Path.Combine(Engines, ".part"); var root = Unzip(archive, part, "The engine", stop);
        if (At(root, true) is not { } engine) { Directory.Delete(part, true); throw new Stop("This archive holds no Ara engine for this system"); }
        var place = Path.Combine(Engines, engine.Version);
        if (Directory.Exists(place)) Remove(engine with { Root = place });
        Patient(() => Directory.Move(root, place)); if (Directory.Exists(part)) Directory.Delete(part, true);
        engine = engine with { Root = place }; Renew(engine); return engine;
    }
    /// <summary>Unpack into a new folder. Returns the folder inside where everything is.</summary>
    static string Unzip(Stream archive, string part, string title, CancellationToken stop)
    {
        if (Directory.Exists(part)) Directory.Delete(part, true);
        Directory.CreateDirectory(part);
        try
        {
            using var zip = new ZipArchive(archive); long all = zip.Entries.Sum(e => e.Length), done = 0; int said = -1;
            foreach (var e in zip.Entries)
            {
                stop.ThrowIfCancellationRequested();
                var target = Path.GetFullPath(Path.Combine(part, e.FullName));
                if (!target.StartsWith(part + Path.DirectorySeparatorChar)) throw new Stop("This archive wants to write outside its folder");
                if (e.FullName.EndsWith('/')) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!); e.ExtractToFile(target);
                done += e.Length; if ((int)(done * 50 / Math.Max(1, all)) is var now && now != said) { said = now; Console.WriteLine($"{title}  {now * 2} %"); }
            }
        }
        catch { Directory.Delete(part, true); throw; }
        return Directory.GetDirectories(part) is [var single] && Directory.GetFiles(part).Length == 0 ? single : part;
    }
    /// <summary>A virus scanner may still hold what was just written.</summary>
    static void Patient(Action move) { for (int tries = 0; ; ++tries) try { move(); return; } catch (Exception e) when (e is IOException or UnauthorizedAccessException && tries < 20) { Thread.Sleep(250); } }

    // ---- the Hub
    /// <summary>New Hubs and engines come by themselves. On until somebody switches it off in the Hub.</summary>
    public static bool Automatic { get => (bool?)Read()["automatic"] ?? true; set => Change(all => all["automatic"] = value); }
    static string Next(string place) => Path.TrimEndingDirectorySeparator(place) + ".next";
    /// <summary>Unpack a Hub beside the folder of the present one. Nothing there changes before Swap.</summary>
    public static void Prepare(Stream archive, string place, CancellationToken stop = default)
    {
        string part = Path.TrimEndingDirectorySeparator(place) + ".part", next = Next(place); var root = Unzip(archive, part, "The Hub", stop);
        if (Directory.Exists(next)) Directory.Delete(next, true);
        Patient(() => Directory.Move(root, next)); if (Directory.Exists(part)) Directory.Delete(part, true);
    }
    /// <summary>Put the prepared Hub in the place of the present one. False when none waits. It works while the old one runs from there: files in use can be moved away, only not deleted.
    /// Only what a Hub brings is replaced: somebody may have unpacked it between other files.</summary>
    public static bool Swap(string place)
    {
        place = Path.TrimEndingDirectorySeparator(place); string next = Next(place), old = place + ".old"; if (!Directory.Exists(next)) return false;
        LoadWhole(); Sweep(place); List<(string from, string to)> moved = [];
        void Move(string from, string to)
        {
            foreach (var f in Directory.Exists(from) ? Directory.GetFiles(from, "*", SearchOption.AllDirectories) : File.Exists(from) ? [from] : [])
            {
                var t = f == from ? to : Path.Combine(to, Path.GetRelativePath(from, f)); Directory.CreateDirectory(Path.GetDirectoryName(t)!); File.Move(f, t); moved.Add((f, t));
            }
        }
        try { foreach (var e in Directory.GetFileSystemEntries(next).Select(e => Path.GetFileName(e)!)) Move(Path.Combine(place, e), Path.Combine(old, e)); Move(next, place); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { foreach (var (from, to) in Enumerable.Reverse(moved)) File.Move(to, from); throw new Stop($"{e.Message}\nClose the Hub and try again."); }
        Directory.Delete(next, true); Sweep(place); return true;
    }
    /// <summary>Load every part of this program now. A program in one file fetches its parts from there when it first needs them, and finds nothing once another program lies in its place.</summary>
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "What was trimmed away is not needed either")]
    static void LoadWhole()
    {
        HashSet<string> seen = [];
        void Load(System.Reflection.Assembly part) { foreach (var name in part.GetReferencedAssemblies()) if (seen.Add(name.Name!)) try { Load(System.Reflection.Assembly.Load(name)); } catch (FileNotFoundException) { } }
        if (System.Reflection.Assembly.GetEntryAssembly() is { } program) Load(program);
    }
    /// <summary>Delete what an update left behind, as far as nothing runs from it any more.</summary>
    public static void Sweep(string place) { try { Directory.Delete(Path.TrimEndingDirectorySeparator(place) + ".old", true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    /// <summary>The "ara" of terminals is a copy of an engine's: the installer makes it, and a newer engine renews it.</summary>
    static void Renew(Installed engine)
    {
        var here = Path.Combine(Folder, "bin", "ara.exe"); if (!File.Exists(here) || Installs.FirstOrDefault(e => e.Ours)?.Version != engine.Version) return;
        LoadWhole(); try { File.Copy(engine.Tool, here + ".new", true); File.Move(here, here + ".old", true); File.Move(here + ".new", here); File.Delete(here + ".old"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // one that runs right now is deleted the next time
    }
}
