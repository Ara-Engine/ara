using System.IO.Compression;
using System.Text.Json;
namespace Ara;

/// <summary>
/// What players add to a game: a folder or a .zip in "mods", beside the game or in its folder for saves. It holds files as Assets does, and wherever the game asks for one of that name it gets the mod's:
/// textures, models, sounds, scenes, languages, conversations. A mod.json with title, about and by introduces it. Mods never bring code, so they can do no harm.
/// They are on as soon as they are there. The settings list them, with a switch for each.
/// </summary>
public static class Mods
{
    public sealed record Mod(string Name, string Folder, string Title, string About, string By)
    {
        /// <summary>A change counts from the next start of the program.</summary>
        public bool On { get => !Settings.Now.ModsOff.Contains(Name); set { if (value) Settings.Now.ModsOff.Remove(Name); else if (On) Settings.Now.ModsOff.Add(Name); Settings.Apply(); } }
    }
    public static IReadOnlyList<Mod> All => all; static readonly List<Mod> all = [];
    /// <summary>The player switched some on or off, which needs a new start.</summary>
    public static bool Changed => all.Any(m => m.On != used.Contains(m.Name)); static readonly HashSet<string> used = [];
    /// <summary>Where players put them.</summary>
    public static string Folder => Path.Combine(App.Home, "mods");

    static readonly Dictionary<string, string> over = new(StringComparer.OrdinalIgnoreCase);
    internal static string? Over(string path) => over.Count == 0 ? null : over.GetValueOrDefault(path);
    internal static IEnumerable<string> Files => over.Keys;

    /// <summary>At the start. more is a folder that somebody is working on, from the command line.</summary>
    internal static void Open(bool players, string? more, IReadOnlyCollection<string> off)
    {
        var places = new List<string>(); foreach (var folder in players ? [Path.Combine(App.Root, "mods"), Folder] : Array.Empty<string>()) if (Directory.Exists(folder)) places.AddRange(Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.OrdinalIgnoreCase));
        if (more != null) places.Add(Path.GetFullPath(more));
        foreach (var place in places)
            try
            {
                var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(place)); var folder = place;
                if (place.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { name = name[..^4]; folder = Path.Combine(App.Home, "cache", "mods", $"{name}-{File.GetLastWriteTimeUtc(place).Ticks:x}"); if (!Directory.Exists(folder)) Unpack(place, folder); } else if (!Directory.Exists(place)) continue;
                while (Directory.EnumerateFileSystemEntries(folder).Take(2).ToList() is [var only] && Directory.Exists(only) && !Directory.Exists(Path.Combine(App.AssetRoot, Path.GetFileName(only)))) folder = only; // a zip often holds one folder that holds everything
                var about = new Dictionary<string, string>(); if (Path.Combine(folder, "mod.json") is var card && File.Exists(card)) about = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(card)) ?? about;
                all.RemoveAll(m => m.Name == name); all.Add(new(name, folder, about.GetValueOrDefault("title", name), about.GetValueOrDefault("about", ""), about.GetValueOrDefault("by", "")));
            }
            catch (Exception e) when (e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException) { Log.Error($"The mod {place} cannot be read: {e.Message}"); }
        foreach (var m in all) if (!off.Contains(m.Name) || more != null && m == all[^1])
        {
            used.Add(m.Name); int n = 0; foreach (var f in Directory.EnumerateFiles(m.Folder, "*", SearchOption.AllDirectories)) if (Path.GetRelativePath(m.Folder, f).Replace('\\', '/') is not "mod.json" and var path) { over[path] = f; ++n; }
            Log.Info($"Mod {m.Title}{(m.By != "" ? $" by {m.By}" : "")}: {n} files");
        }
    }
    internal static void Fresh() { all.Clear(); over.Clear(); used.Clear(); }
    static void Unpack(string zip, string folder) { var fresh = folder + ".new"; if (Directory.Exists(fresh)) Directory.Delete(fresh, true); ZipFile.ExtractToDirectory(zip, fresh); Directory.Move(fresh, folder); } // half of one never stays
}
