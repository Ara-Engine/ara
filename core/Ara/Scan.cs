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

    /// <summary>One of the engine's by name, or your own: "Walls/old" takes Assets/Walls/old_color.jpg with old_height, old_normal (green up), old_rough and old_ao beside it. size is what the photo shows, in metres; 0 takes what "ara get" or Grow noted, or else 2.</summary>
    public static Scan Load(string name, float size = 0)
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
    /// <summary>Whether there is one of this name, in the engine or among the game's files.</summary>
    internal static bool Has(string name) => File.Exists(Path.Combine(Folder, name + ".scan")) || Assets.Exists(name + ".scan") || new[] { "color", "albedo", "diff" }.Any(k => Assets.Exists($"{name}_{k}.jpg") || Assets.Exists($"{name}_{k}.png"));
    /// <summary>Write down which of the engine's scans the game has ever shown, for ara pack.</summary>
    internal static void Saw(string name)
    {
        var list = App.Kept("scans.txt");
        try { if (!File.Exists(list) || !File.ReadAllLines(list).Contains(name)) File.AppendAllText(list, name + "\n"); } catch (IOException) { }
    }
    /// <summary>Cook every photographed surface among the game's files, so that no player waits for it.</summary>
    internal static void Ready()
    {
        var files = Assets.Files("").Where(f => f.EndsWith(".jpg") || f.EndsWith(".png")).Select(f => Path.ChangeExtension(f, null)).ToHashSet();
        foreach (var f in files) foreach (var end in new[] { "_color", "_albedo", "_diff" }) if (f.EndsWith(end) && f[..^end.Length] is var name && new[] { "_normal", "_nor", "_height", "_disp", "_rough", "_roughness" }.Any(k => files.Contains(name + k))) Cook(name, 0);
    }
    static string? Cook(string name, float size)
    {
        string? Map(params string[] kinds) => kinds.SelectMany(k => (string[])[$"{name}_{k}.jpg", $"{name}_{k}.png"]).Where(Assets.Exists).Select(Assets.Full).FirstOrDefault();
        var target = Assets.Full(name + ".scan"); var color = Map("color", "albedo", "diff");
        if (color == null) return File.Exists(target) ? target : null;
        if (size <= 0) size = Noted(name)?["metres"]?.GetValue<float>() ?? 2;
        string?[] maps = [color, Map("height", "disp"), Map("normal", "nor"), Map("rough", "roughness"), Map("ao", "occlusion")];
        if (File.Exists(target) && maps.All(m => m == null || File.GetLastWriteTimeUtc(m) <= File.GetLastWriteTimeUtc(target))) return target;
        return Native.ara_scan_cook(maps[0], maps[1], maps[2], maps[3], maps[4], size, 0, target) != 0 ? target : null;
    }

    /// <summary>
    /// Grows a surface from one photo of it (texture synthesis): more of the same without seams or repeats, size pixels wide and high, with the relief, the gloss and the shade in the joints that the photo suggests.
    /// Any photo from straight above will do. metres is what it shows from left to right. The result lies beside the game's other files as name_color.jpg and so on, so this happens once; a newer photo makes it anew.
    /// relief is how deep the surface is in metres: 0 chooses, below 0 the light parts lie deep. even takes away light that comes from one side, 0 to 1.
    /// </summary>
    public static Scan Grow(string photo, string name, float metres = 2, int size = 2048, int seed = 1, float relief = 0, float roughness = .8f, float even = .8f)
    {
        var from = Path.IsPathRooted(photo) ? photo : Assets.Find(photo) ?? Path.GetFullPath(photo); var color = Assets.Full(name + "_color.jpg");
        if (App.Shipped || File.Exists(color) && (!File.Exists(from) || File.GetLastWriteTimeUtc(from) <= File.GetLastWriteTimeUtc(color))) return Load(name);
        if (!File.Exists(from)) throw new FileNotFoundException($"There is no photo {photo}");
        if (size is < 256 or > 8192 || !System.Numerics.BitOperations.IsPow2(size)) throw new ArgumentException("The size of a grown surface is 256, 512, 1024, 2048, 4096 or 8192");
        App.Busy(); using var clock = new App.Timed("Scan.Grow"); int w, h; var rgba = Native.ara_image_read(from, &w, &h); if (rgba == null || Math.Min(w, h) < 64) throw new InvalidDataException($"Cannot read {photo}, or it is smaller than 64 pixels");
        var p = new Synthesis.Plane(w, h); for (int i = 0; i < w * h; ++i) p.At[i] = new Vector3(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2]) / 255; float fewer = MathF.Min(1, size / (float)Math.Max(w, h));
        if (fewer < 1) p = Synthesis.Resized(p, (int)(w * fewer), (int)(h * fewer));
        float dot = metres / p.W; var grown = Synthesis.Grow(p, size, seed, even, out var scale); dot /= (scale.X + scale.Y) / 2; float wide = dot * size;
        var height = Synthesis.Relief(grown); if (relief < 0) for (int i = 0; i < height.Length; ++i) height[i] = 1 - height[i];
        float deep = relief == 0 ? Math.Clamp(metres * .012f, .002f, .05f) : MathF.Abs(relief), rise = deep / (2 * dot); var near = Synthesis.Sunken(height, size, size / 256f); var far = Synthesis.Sunken(height, size, size / 48f);
        Directory.CreateDirectory(Path.GetDirectoryName(color)!);
        Write("height.png", (x, y, i) => new(height[i]));
        Write("normal.png", (x, y, i) => Vector3.Normalize(new((At(x - 1, y) - At(x + 1, y)) * rise, (At(x, y + 1) - At(x, y - 1)) * rise, 1)) / 2 + new Vector3(.5f));
        Write("rough.jpg", (x, y, i) => new(roughness + .12f - .24f * height[i])); // what stands out is worn
        Write("ao.jpg", (x, y, i) => new(Shade(i)));
        Write("color.jpg", (x, y, i) => grown.At[i] * MathF.Min(1.25f, MathF.Pow(Shade(i), -.3f))); // the photo has that shade already
        var book = Assets.Full("sources.json"); var all = File.Exists(book) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(book))!.AsObject() : [];
        all[name] = new System.Text.Json.Nodes.JsonObject { ["from"] = Path.GetFileName(from), ["metres"] = MathF.Round(wide, 3) }; File.WriteAllText(book, all.ToJsonString(new() { WriteIndented = true })); noted = null;
        var grownScan = Load(name, wide); Surfaces.Scanned(grownScan).Save(name + ".mat"); return grownScan; // the material is for scene files and the editor
        float At(int x, int y) => height[(y & size - 1) * size + (x & size - 1)]; float Shade(int i) => Math.Clamp(1 - 1.1f * MathF.Max(0, near[i]) - .9f * MathF.Max(0, far[i]), .25f, 1);
        void Write(string kind, Func<int, int, int, Vector3> dot)
        {
            var all = new uint[size * size]; Parallel.For(0, size, y => { for (int x = 0; x < size; ++x) { var c = Vector3.Clamp(dot(x, y, y * size + x), Vector3.Zero, Vector3.One) * 255 + new Vector3(.5f); all[y * size + x] = 0xff000000 | (uint)c.Z << 16 | (uint)c.Y << 8 | (uint)c.X; } });
            var path = Assets.Full($"{name}_{kind}"); fixed (uint* q = all) if (Native.ara_image_save(path, (byte*)q, size, size) == 0) throw new IOException($"Cannot write {path}");
        }
    }
    static System.Text.Json.Nodes.JsonObject? noted;
    /// <summary>What Assets/sources.json says about it.</summary>
    static System.Text.Json.Nodes.JsonNode? Noted(string name)
    {
        var book = Assets.Full("sources.json"); if (noted == null) try { noted = File.Exists(book) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(book))!.AsObject() : []; } catch (System.Text.Json.JsonException e) { Log.Error($"sources.json: {e.Message}"); noted = []; }
        return noted[name];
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
