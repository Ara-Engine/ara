using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json.Nodes;
namespace Ara.Tool;

/// <summary>The .NET SDK that compiles games: the one Ara fetched, or one that is installed.</summary>
static class Dotnet
{
    /// <summary>The folder of an engine, which may hold one in .tools.</summary>
    public static string Beside = "";
    static readonly string program = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
    /// <summary>Where Ara puts its own, for all engines together.</summary>
    static string Own => Path.Combine(Book.Folder, "dotnet");

    static IEnumerable<string> Places()
    {
        yield return Own;
        if (Beside != "") yield return Path.Combine(Beside, ".tools", "dotnet");
        yield return Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".dotnet");
        foreach (var folder in (System.Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            if (folder != "" && File.Exists(Path.Combine(folder, program))) yield return Path.GetDirectoryName(new FileInfo(Path.Combine(folder, program)) is { LinkTarget: not null } link ? link.ResolveLinkTarget(true)!.FullName : Path.Combine(folder, program))!;
        yield return OperatingSystem.IsWindows() ? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles), "dotnet") : "/usr/lib/dotnet";
    }
    static string? Find() => Places().FirstOrDefault(f => File.Exists(Path.Combine(f, program)) && Directory.Exists(Path.Combine(f, "sdk")) && Directory.GetDirectories(Path.Combine(f, "sdk"), "10.*").Length > 0);
    static string? home;
    public static string Home => home ??= Find() ?? throw new Stop("The .NET 10 SDK is missing. Run: ara setup");
    public static string Program => Path.Combine(Home, program);
    public static bool Here => (home ??= Find()) != null;

    /// <summary>What a program needs to find this SDK.</summary>
    public static void Environment(IDictionary<string, string?> env)
    {
        if (!Here) return;
        env["DOTNET_ROOT"] = home; env["DOTNET_CLI_TELEMETRY_OPTOUT"] = env["DOTNET_NOLOGO"] = "1"; env["DOTNET_CLI_UI_LANGUAGE"] = "en";
        var path = env.Keys.FirstOrDefault(k => k.Equals("PATH", StringComparison.OrdinalIgnoreCase)) ?? "PATH";
        env[path] = home + Path.PathSeparator + env[path];
        if (!OperatingSystem.IsWindows() && !env.ContainsKey("MESA_SHADER_CACHE_DIR"))
        {
            var cache = Path.Combine(env.TryGetValue("XDG_CACHE_HOME", out var x) && x is { Length: > 0 } ? x : Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".cache"), "ara");
            Directory.CreateDirectory(cache); env["MESA_SHADER_CACHE_DIR"] = cache;
        }
    }

    /// <summary>Get the newest one from Microsoft when there is none. Nothing is installed: it is a folder.</summary>
    public static void Fetch()
    {
        if (Here) return;
        var releases = JsonNode.Parse(Shell.Fetch("https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json"))!;
        var newest = (string?)releases["latest-sdk"]; var rid = OperatingSystem.IsWindows() ? "win-x64" : "linux-x64";
        var file = releases["releases"]!.AsArray().SelectMany(r => r!["sdks"]?.AsArray() ?? []).Where(s => (string?)s!["version"] == newest).SelectMany(s => s!["files"]!.AsArray())
            .FirstOrDefault(f => (string?)f!["rid"] == rid && ((string)f["name"]!).StartsWith("dotnet-sdk") && ((string)f["name"]!).EndsWith(OperatingSystem.IsWindows() ? ".zip" : ".tar.gz")) ?? throw new Stop("Microsoft's list has no .NET 10 SDK for this computer");
        var archive = Path.Combine(Book.Folder, (string)file["name"]!); var part = Own + ".part";
        Shell.Fetch((string)file["url"]!, archive, (string)file["hash"]!, $".NET SDK {newest}");
        if (Directory.Exists(part)) Directory.Delete(part, true);
        Directory.CreateDirectory(part); Console.WriteLine("Unpacking");
        if (OperatingSystem.IsWindows()) ZipFile.ExtractToDirectory(archive, part);
        else { using var s = new GZipStream(File.OpenRead(archive), CompressionMode.Decompress); TarFile.ExtractToDirectory(s, part, true); }
        File.Delete(archive);
        if (Directory.Exists(Own)) Directory.Delete(Own, true);
        Directory.Move(part, Own);
    }
}
