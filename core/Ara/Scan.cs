namespace Ara;

/// <summary>A photographed surface with its relief: a ground, rock, wall or bark. Used by Surfaces.Scanned, by terrain, and by your own surface functions through Material.Scans.</summary>
public sealed unsafe class Scan
{
    static readonly Dictionary<string, Scan> cache = [];
    public string Name { get; private init; } = "";
    /// <summary>Metres that one repeat covers.</summary>
    public float Size { get; private init; }
    internal uint Color, Detail;

    static string Folder => Path.Combine(App.EngineRoot, "scans");
    /// <summary>The scans that come with the engine. Their credits are in core/scans.json, all of them CC0.</summary>
    public static IReadOnlyList<string> All => field ??= [.. Directory.GetFiles(Folder, "*.scan").Select(f => Path.GetFileNameWithoutExtension(f)!).Order()];

    /// <summary>One of the engine's by name, or your own: "Walls/old" takes Assets/Walls/old_color.jpg with old_height, old_normal (green up), old_rough and old_ao beside it. size is what the photo shows, in metres.</summary>
    public static Scan Load(string name, float size = 2)
    {
        if (cache.TryGetValue(name, out var s)) return s;
        App.Busy();
        var file = Path.Combine(Folder, name + ".scan");
        if (!File.Exists(file))
        {
            var own = Cook(name, size);
            if (own == null && App.Shipped && All.Count > 0) // a wrong ground is better than a crash at the player's
            {
                Log.Warn($"The scan {name} is not in this package. Name it in a string of the game"); return cache[name] = Load(All[0]);
            }
            file = own ?? throw new FileNotFoundException($"No scan called {name}. The engine has: {string.Join(", ", All)}");
        }
        else if (!App.Shipped) Saw(name);
        uint color, detail; float wide;
        if (Native.ara_scan_load(file, World.Picture.Quality == Quality.Low ? 1 : 0, &color, &detail, &wide) == 0) throw new InvalidDataException($"Cannot read the scan {name}");
        return cache[name] = new() { Name = name, Size = wide, Color = color, Detail = detail };
    }
    /// <summary>Write down which of the engine's scans the game has ever shown, for ara pack.</summary>
    internal static void Saw(string name)
    {
        var list = App.Kept("scans.txt");
        try { if (!File.Exists(list) || !File.ReadAllLines(list).Contains(name)) File.AppendAllText(list, name + "\n"); } catch (IOException) { }
    }
    static string? Cook(string name, float size)
    {
        string? Has(params string[] kinds) => kinds.SelectMany(k => (string[])[$"{name}_{k}.jpg", $"{name}_{k}.png"]).Where(Assets.Exists).Select(Assets.Full).FirstOrDefault();
        var target = Assets.Full(name + ".scan"); var color = Has("color", "albedo", "diff");
        if (color == null) return File.Exists(target) ? target : null;
        string?[] maps = [color, Has("height", "disp"), Has("normal", "nor"), Has("rough", "roughness"), Has("ao", "occlusion")];
        if (File.Exists(target) && maps.All(m => m == null || File.GetLastWriteTimeUtc(m) <= File.GetLastWriteTimeUtc(target))) return target;
        return Native.ara_scan_cook(maps[0], maps[1], maps[2], maps[3], maps[4], size, 0, target) != 0 ? target : null;
    }

    /// <summary>The colour and normal pictures of a twig, for Flora.</summary>
    internal static (Texture, Texture) Twig(string name)
    {
        uint color, detail; float size;
        if (Native.ara_scan_load(Path.Combine(App.EngineRoot, "leaves", name + ".scan"), 0, &color, &detail, &size) == 0) throw new InvalidDataException($"Cannot read the leaves {name}");
        return (new(color), new(detail));
    }

    // Grounds
    public static Scan Grass => Load("grass");
    public static Scan Turf => Load("turf");
    public static Scan Litter => Load("litter");
    public static Scan Leaves => Load("leaves");
    public static Scan Soil => Load("soil");
    public static Scan Mud => Load("mud");
    public static Scan Dirt => Load("dirt");
    public static Scan Gravel => Load("gravel");
    public static Scan Pebbles => Load("pebbles");
    public static Scan Stones => Load("stones");
    public static Scan Sand => Load("sand");
    public static Scan Beach => Load("beach");
    public static Scan Snow => Load("snow");
    // Rocks
    public static Scan Rock => Load("rock");
    public static Scan Cliff => Load("cliff");
    public static Scan Boulder => Load("boulder");
    public static Scan Slate => Load("slate");
    public static Scan MossRock => Load("mossrock");
    // Built
    public static Scan Asphalt => Load("asphalt");
    public static Scan Tarmac => Load("tarmac");
    public static Scan Concrete => Load("concrete");
    public static Scan Boards => Load("boards");
    public static Scan Brick => Load("brick");
    public static Scan OldBrick => Load("oldbrick");
    public static Scan StoneWall => Load("stonewall");
    public static Scan Cobbles => Load("cobbles");
    public static Scan Plaster => Load("plaster");
    public static Scan Peeling => Load("peeling");
    public static Scan Slates => Load("slates");
    public static Scan Clay => Load("clay");
    public static Scan Planks => Load("planks");
    public static Scan Timber => Load("timber");
    // Barks
    public static Scan Pine => Load("pine");
    public static Scan Bark => Load("bark");
}
