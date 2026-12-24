using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace Ara;

public readonly record struct Bounds(Vector3 Min, Vector3 Max)
{
    /// <summary>A box from its middle and its size, as World.Box takes them.</summary>
    public static Bounds Around(Vector3 middle, Vector3 size) => new(middle - size / 2, middle + size / 2);
    public Vector3 Size => Max - Min;
    public Vector3 Center => (Min + Max) / 2;
    public float Radius => Size.Length() / 2;
    public Bounds With(Bounds b) => new(Vector3.Min(Min, b.Min), Vector3.Max(Max, b.Max));
    public Bounds With(Vector3 p) => new(Vector3.Min(Min, p), Vector3.Max(Max, p));
    public bool Contains(Vector3 p) => p.X >= Min.X && p.Y >= Min.Y && p.Z >= Min.Z && p.X <= Max.X && p.Y <= Max.Y && p.Z <= Max.Z;
    public Bounds Moved(Matrix4x4 m)
    {
        var c = Vector3.Transform(Center, m);
        var h = Size / 2;
        Vector3 e = new(MathF.Abs(m.M11) * h.X + MathF.Abs(m.M21) * h.Y + MathF.Abs(m.M31) * h.Z, MathF.Abs(m.M12) * h.X + MathF.Abs(m.M22) * h.Y + MathF.Abs(m.M32) * h.Z, MathF.Abs(m.M13) * h.X + MathF.Abs(m.M23) * h.Y + MathF.Abs(m.M33) * h.Z);
        return new(c - e, c + e);
    }
}

/// <summary>Finds files. Paths are relative to the game's Assets folder, or "engine/..." for what ships with the engine.</summary>
public static class Assets
{
    /// <summary>Full path of an asset, or null with one warning when it does not exist.</summary>
    public static string? Find(string path)
    {
        var full = Full(path);
        if (File.Exists(full)) return full;
        if (missing.TryAdd(path, true)) Log.Error($"Missing asset: {path}");
        return null;
    }
    public static string Full(string path) => Path.IsPathRooted(path) ? path : Mods.Over(path) ?? Own(path);
    /// <summary>The same without mods.</summary>
    static string Own(string path) => path.StartsWith("engine/") ? Path.Combine(App.EngineRoot, "assets", path[7..]) : Path.Combine(App.AssetRoot, path);
    /// <summary>What there is in a folder of Assets, such as Files("levels", "*.scene"), in the order of the names. What mods bring is among them, so players can add levels.</summary>
    public static IReadOnlyList<string> Files(string folder, string pattern = "*")
    {
        folder = folder.Replace('\\', '/').Trim('/'); var full = Own(folder); var own = Directory.Exists(full) ? Directory.EnumerateFiles(full, pattern, SearchOption.AllDirectories).Select(f => (folder == "" ? "" : folder + "/") + Path.GetRelativePath(full, f).Replace('\\', '/')) : [];
        return [.. own.Concat(Mods.Files.Where(f => (folder == "" || f.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)) && System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, Path.GetFileName(f)))).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
    }
    public static bool Exists(string path) => File.Exists(Full(path));
    static readonly ConcurrentDictionary<string, bool> missing = [];
    internal static uint Stamp(ref uint slot, uint value) => slot = value;
    /// <summary>Work that must finish on the main thread, such as handing a loaded model to the renderer.</summary>
    internal static readonly ConcurrentQueue<Action> Arrivals = [];
    internal static int Loading;
    /// <summary>True while something requested with an Async method is still on its way.</summary>
    public static bool Busy => Volatile.Read(ref Loading) > 0 || !Arrivals.IsEmpty;
    /// <summary>Once a frame. Tests and captures wait for what is on its way, so that it comes at the same moment every time.</summary>
    internal static void Arrive()
    {
        Deliver(4); if (App.Headless) for (var clock = System.Diagnostics.Stopwatch.StartNew(); Busy && clock.Elapsed.TotalSeconds < 10; Thread.Yield()) Deliver(20);
    }
    internal static void Deliver(float budgetMs)
    {
        long until = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000);
        while (Arrivals.TryDequeue(out var a)) { a(); if (System.Diagnostics.Stopwatch.GetTimestamp() > until) break; }
    }
}

/// <summary>Whatever is loaded in the middle of play holds up that frame: the smoke of the first explosion, the sound of the first shot. So it is written down, and the
/// next start loads it behind the loading screen. Packages bring the list along. Games that load whole levels in play use LoadAsync: the list ends at 100 MB of files.</summary>
internal static class Late
{
    static readonly HashSet<string> known = []; static readonly List<string> list = []; static long bytes;
    static bool Room(string path) => File.Exists(Assets.Full(path)) && (bytes += new FileInfo(Assets.Full(path)).Length) < 100 << 20;
    /// <summary>Start reading on the other threads.</summary>
    internal static void Ahead()
    {
        foreach (var file in App.KeptAll("late.txt")) foreach (var line in File.ReadAllLines(file)) if (line.Split('|') is [var kind, var path] && known.Add(line) && Room(path))
        {
            list.Add(line); if (kind == "model") Model.Ahead(path); else if (kind == "sound") Sound.Ahead(path); else Texture.Ahead(path, kind.Contains("colour"), !kind.Contains("whole"));
        }
    }
    /// <summary>Hand it all over, at the end of the loading screen.</summary>
    internal static void Fetch()
    {
        foreach (var line in list) { var (kind, path) = (line[..line.IndexOf('|')], line[(line.IndexOf('|') + 1)..]); if (kind == "model") Model.Load(path); else if (kind == "sound") Sound.Load(path); else Texture.Load(path, kind.Contains("colour"), !kind.Contains("whole")); App.Busy(); }
        if (list.Any(l => l.EndsWith("explosionA.png"))) Fx.Ahead();
    }
    /// <summary>Something was loaded. Write it down when that was in play.</summary>
    internal static void Saw(string kind, string path)
    {
        if (App.starting || App.Editing || App.Tested || !World.Playing || Path.IsPathRooted(path) || !known.Add($"{kind}|{path}") || !Room(path)) return;
        try { File.AppendAllText(App.KeptNew("late.txt"), $"{kind}|{path}\n"); } catch (IOException) { }
    }
}

/// <summary>An image on the graphics card.</summary>
public sealed unsafe class Texture
{
    internal uint Id { get; private set; }
    public string? Source { get; private init; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    static readonly Dictionary<(string, bool), Texture> cache = []; static readonly Dictionary<(string, bool), Task<uint>> ahead = [];
    internal static void Ahead(string path, bool color, bool compress) { var full = Assets.Full(path); ahead[(path, color)] = Task.Run(() => Native.ara_texture_load(full, color ? 1 : 0, compress ? 2 : 0)); }
    Texture() { }
    internal Texture(uint id) { Id = id; Measure(); }
    void Measure() { int w, h; Native.ara_texture_size(Id, &w, &h); (Width, Height) = (w, h); }
    /// <summary>Load PNG, JPG, TGA, BMP, HDR, DDS or KTX2. Colour images are sRGB; normal, roughness and mask images are not. compress uses a quarter of the memory; turn it off for smooth gradients and pixel art.</summary>
    public static Texture? Load(string path, bool color = true, bool compress = true)
    {
        if (cache.TryGetValue((path, color), out var t)) return t;
        if (Assets.Find(path) is not { } full) return null;
        Late.Saw($"image{(color ? " colour" : "")}{(compress ? "" : " whole")}", path);
        t = new() { Source = path, Id = ahead.Remove((path, color), out var soon) ? soon.Result : Native.ara_texture_load(full, color ? 1 : 0, compress ? 2 : 0) };
        if (t.Id == 0) { Log.Error($"Cannot read image {path}"); return null; }
        t.Measure();
        return cache[(path, color)] = t;
    }
    /// <summary>Make an image from code. pixels holds one RGBA value per pixel, see Color.Bytes. cutout keeps leaves and fences dense far away.</summary>
    public static Texture Create(int width, int height, ReadOnlySpan<uint> pixels, bool color = true, bool mips = true, bool sharp = false, bool cutout = false)
    {
        if (pixels.Length < width * height) throw new ArgumentException("Too few pixels");
        fixed (uint* p = pixels) return new() { Width = width, Height = height, Id = Native.ara_texture_create(width, height, (byte*)p, color ? 1 : 0, cutout ? 2 : mips ? 1 : 0, sharp ? 1 : 0) };
    }
    /// <summary>A camera draws into it.</summary>
    internal bool Filmed;
    /// <summary>An empty image to draw into, with Ui.Canvas or with Camera.Into. bright keeps real brightness, as cameras need.</summary>
    public static Texture Canvas(int width, int height, bool bright = false) { var t = new Texture { Id = Native.ara_texture_canvas(width, height, bright ? 1 : 0) }; t.Measure(); return t; }
    /// <summary>Paint an image with a function of u and v in 0..1.</summary>
    public static Texture Paint(int width, int height, Func<float, float, Color> pixel, bool color = true)
    {
        using var clock = new App.Timed("Texture.Paint"); var data = new uint[width * height];
        Parallel.For(0, height, y => { for (int x = 0; x < width; ++x) data[y * width + x] = pixel((x + .5f) / width, (y + .5f) / height).Bytes; });
        return Create(width, height, data, color);
    }
    public void Update(ReadOnlySpan<uint> pixels) { fixed (uint* p = pixels) Native.ara_texture_update(Id, (byte*)p); }
    public void Free() { Native.ara_texture_free(Id); Id = 0; foreach (var k in cache.Where(c => c.Value == this).Select(c => c.Key).ToList()) cache.Remove(k); }
}

public enum Look { Standard, Mirror = 1, Brushed = 3, Water = 4, Cartoon = 5, Unlit = 6, Cloth = 7, Clearcoat = 8, Terrain = 10 }
public enum Blend { Solid, Alpha, Premultiplied, Add, Multiply = 5 }

/// <summary>How a surface looks. Change any property at any time.</summary>
public sealed unsafe class Material
{
    internal ulong Id { get; }
    AraMaterial data;
    bool dirty;
    static readonly List<Material> changed = [];
    static readonly Dictionary<string, Material> cache = [];
    public string? Source { get; internal set; }
    [Hide] public string Name { get; set; } = "";

    public Material()
    {
        Id = Native.ara_material_create(); byId[Id] = new(this);
        AraMaterial d;
        Native.ara_material_get(Id, &d);
        data = d;
        data.color = Vector4.One; data.roughness = .6f; data.reflectance = .04f; data.normal = 1; data.uv = new(1, 1, 0, 0); data.saturation = 1; data.weathering = 1;
        Touch();
    }
    internal Material(ulong id, string name) { Id = id; byId[id] = new(this); Name = name; AraMaterial d; Native.ara_material_get(id, &d); data = d; }
    public Material(Color color, float roughness = .6f, float metalness = 0) : this() { Color = color; Roughness = roughness; Metalness = metalness; }
    /// <summary>A material from maps that follow the usual names: name_color, name_normal, name_orm (occlusion, roughness, metalness), name_height.</summary>
    public static Material FromMaps(string prefix, float tiling = 1)
    {
        var m = new Material { Tiling = new(tiling) };
        string? Has(params string[] kinds) { foreach (var k in kinds) foreach (var e in new[] { ".jpg", ".png", ".ktx2", ".dds" }) if (Assets.Exists(prefix + "_" + k + e)) return prefix + "_" + k + e; return null; }
        if (Has("color", "albedo", "diff") is { } c) m.Map = Texture.Load(c);
        if (Has("normal", "nor") is { } n) m.NormalMap = Texture.Load(n, false);
        if (Has("orm", "arm") is { } o) { m.SurfaceMap = Texture.Load(o, false); m.PackedOcclusion = true; m.Roughness = 1; m.Metalness = 1; }
        if (Has("height", "disp") is { } h) m.HeightMap = Texture.Load(h, false);
        return m;
    }
    /// <summary>Load a .mat file. The same file always gives the same material.</summary>
    public static Material? Load(string path)
    {
        if (cache.TryGetValue(path, out var m)) return m;
        if (Assets.Find(path) is not { } full) return null;
        m = new() { Source = path, Name = Path.GetFileNameWithoutExtension(path) };
        try { Serial.Fill(m, JsonDocument.Parse(File.ReadAllText(full)).RootElement); } catch (JsonException e) { Log.Error($"{path}: {e.Message}"); }
        return cache[path] = m;
    }
    public void Save(string path) { Source = path; cache[path] = this; File.WriteAllText(Assets.Full(path), Serial.Text(this)); }
    public Material Copy()
    {
        var m = new Material { Name = Name };
        m.data = data; m.textures = (Texture?[])textures.Clone(); m.scans = scans; m.function = function; m.Stuff = Stuff;
        m.Touch();
        return m;
    }

    internal void Become(Material other) { data = other.data; textures = (Texture?[])other.textures.Clone(); scans = other.scans; function = other.function; Touch(); }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<ulong, WeakReference<Material>> byId = [];
    /// <summary>The object for a material that the renderer knows. Made again when the game kept none.</summary>
    internal static Material? Of(ulong id) => !byId.TryGetValue(id, out var w) ? null : w.TryGetTarget(out var m) ? m : new(id, "");
    void Touch() { if (dirty) return; dirty = true; changed.Add(this); }
    internal static void Flush()
    {
        foreach (var m in changed) m.Send();
        changed.Clear();
    }
    internal bool Ready { get { if (dirty) { Send(); changed.Remove(this); } return true; } }
    void Send()
    {
        Surfaces.Furnish(this); dirty = false;
        var d = data; if (Blend == Blend.Add) d.flags |= 2; // light casts no shadow
        Native.ara_material_set(Id, &d);
    }
    void Set(ref float slot, float v) { if (slot == v) return; slot = v; Touch(); }
    void Flag(uint bit, bool on) { uint f = on ? data.flags | bit : data.flags & ~bit; if (f == data.flags) return; data.flags = f; Touch(); }

    public Color Color { get => Color.FromLinear(data.color); set { data.color = value.Linear; Touch(); } }
    [Range(0, 1)] public float Roughness { get => data.roughness; set => Set(ref data.roughness, value); }
    [Range(0, 1)] public float Metalness { get => data.metalness; set => Set(ref data.metalness, value); }
    [Range(0, 1)] public float Reflectance { get => data.reflectance; set => Set(ref data.reflectance, value); }
    /// <summary>Colour of its own light.</summary>
    public Color Glow { get => Color.FromLinear(data.emissive with { W = 1 }); set { float w = data.emissive.W; data.emissive = value.Linear with { W = w == 0 ? 1 : w }; Touch(); } }
    /// <summary>Brightness of the glow. Above about 4 it blooms strongly.</summary>
    public float GlowPower { get => data.emissive.W; set => Set(ref data.emissive.W, value); }
    public Look Look { get => (Look)data.type; set { data.type = (int)value; Touch(); } }
    public Blend Blend { get => (Blend)data.blend; set { data.blend = (int)value; Touch(); } }
    /// <summary>Cuts holes where the map's opacity is below this.</summary>
    [Range(0, 1)] public float Cutout { get => data.cutoff; set => Set(ref data.cutoff, value); }

    // maps
    Texture?[] textures = new Texture?[16];
    Texture? Get(int i) => textures[i];
    void Set(int i, Texture? t) { textures[i] = t; if (i < 8) data.maps[i] = t?.Id ?? 0; else data.extra[i - 8] = t?.Id ?? 0; Touch(); }
    public Texture? Map { get => Get(0); set => Set(0, value); }
    public Texture? NormalMap { get => Get(1); set => Set(1, value); }
    /// <summary>Red occlusion, green roughness, blue metalness.</summary>
    public Texture? SurfaceMap { get => Get(2); set => Set(2, value); }
    public Texture? GlowMap { get => Get(3); set => Set(3, value); }
    public Texture? HeightMap { get => Get(4); set => Set(4, value); }
    public Texture? OcclusionMap { get => Get(5); set => Set(5, value); }
    [Range(0, 3)] public float NormalStrength { get => data.normal; set => Set(ref data.normal, value); }
    /// <summary>Depth of the height map in the surface, for bricks and cobbles.</summary>
    [Range(0, .2f)] public float Parallax { get => data.parallax; set => Set(ref data.parallax, value); }
    public Vector2 Tiling { get => new(data.uv.X, data.uv.Y); set { data.uv.X = value.X; data.uv.Y = value.Y; Touch(); } }
    public Vector2 Shift { get => new(data.uv.Z, data.uv.W); set { data.uv.Z = value.X; data.uv.W = value.Y; Touch(); } }

    // special looks
    [Range(0, 1)] public float Clearcoat { get => data.clearcoat; set { Set(ref data.clearcoat, value); if (value > 0 && data.type == 0) data.type = 8; } }
    [Range(0, 1)] public float ClearcoatRoughness { get => data.clearcoat_roughness; set => Set(ref data.clearcoat_roughness, value); }
    [Range(0, 1)] public float Transmission { get => data.transmission; set => Set(ref data.transmission, value); }
    [Range(0, 1)] public float Refraction { get => data.refraction; set => Set(ref data.refraction, value); }
    [Range(0, 1)] public float Brushing { get => data.anisotropy; set { Set(ref data.anisotropy, value); if (value > 0 && data.type == 0) data.type = 3; } }
    /// <summary>Light that passes through skin, wax and leaves.</summary>
    public Color Scatter { get => Color.FromLinear(data.subsurface with { W = 1 }); set { float w = data.subsurface.W; data.subsurface = value.Linear with { W = w }; Touch(); } }
    [Range(0, 1)] public float ScatterAmount { get => data.subsurface.W; set => Set(ref data.subsurface.W, value); }
    public Color Sheen { get => Color.FromLinear(data.sheen with { W = 1 }); set { float w = data.sheen.W; data.sheen = value.Linear with { W = w }; Touch(); } }
    [Range(0, 1)] public float SheenRoughness { get => data.sheen.W; set => Set(ref data.sheen.W, value); }
    [Range(0, 2)] public float Saturation { get => data.saturation; set => Set(ref data.saturation, value); }
    /// <summary>How much rain, puddles and snow show on it. 0 stays dry.</summary>
    [Range(0, 1)] public float Weathering { get => data.weathering; set => Set(ref data.weathering, value); }
    /// <summary>Metres over which it blends into the terrain it stands on.</summary>
    public float TerrainBlend { get => data.terrain_blend; set => Set(ref data.terrain_blend, value); }
    /// <summary>Metres over which it blends into whatever it intersects.</summary>
    public float MeshBlend { get => data.mesh_blend; set => Set(ref data.mesh_blend, value); }
    public bool TwoSided { get => (data.flags & 1) != 0; set => Flag(1, value); }
    public bool NoShadow { get => (data.flags & 2) != 0; set => Flag(2, value); }
    public bool VertexColors { get => (data.flags & 8) != 0; set => Flag(8, value); }
    public bool Wind { get => (data.flags & 16) != 0; set => Flag(16, value); }
    public bool Outline { get => (data.flags & 32) != 0; set => Flag(32, value); }
    public bool PackedOcclusion { get => (data.flags & 64) != 0; set => Flag(64, value); }

    // surface functions
    string? function;
    /// <summary>Name of a function in Shaders/, or one of the engine's own, that computes this surface for every pixel.</summary>
    public string? Surface { get => function; set { function = value; data.surface = Shaders.Id(value); Touch(); } }
    /// <summary>What it sounds like. Auto guesses from the surface, the scan and the name.</summary>
    public Stuff Stuff { get; set; }
    /// <summary>Param(0..7) in the surface function.</summary>
    [Hide] public Vector4 this[int i] { get => data.@params[i]; set { if (data.@params[i] == value) return; data.@params[i] = value; Touch(); } }
    /// <summary>All eight Param values, for scene files and the editor.</summary>
    public Vector4[] Params { get { var a = new Vector4[8]; for (int i = 0; i < 8; ++i) a[i] = data.@params[i]; return a; } set { for (int i = 0; i < Math.Min(8, value.Length); ++i) data.@params[i] = value[i]; Touch(); } }
    /// <summary>Tex(slot, uv) in the surface function reads this.</summary>
    public Material Bind(int slot, Texture? texture) { Set(8 + slot, texture); return this; }
    /// <summary>Names of the scans that the surface function reads as Scan...(slot).</summary>
    public string[] Scans
    {
        get => scans == null ? [] : [.. scans.Select(s => s?.Name ?? "")];
        set { scans = null; for (int i = 0; i < Math.Min(8, value.Length); ++i) if (value[i] != "") With(i, Scan.Load(value[i])); }
    }
    Scan?[]? scans;
    internal bool Has(int slot) => scans?.Length > slot && scans[slot] != null;
    /// <summary>Give the surface function a scan to read. Null keeps what is there.</summary>
    public Material With(int slot, Scan? scan)
    {
        if (scan == null) return this;
        scans = [.. scans ?? []]; if (scans.Length <= slot) Array.Resize(ref scans, slot + 1); scans[slot] = scan;
        data.scans[slot * 2] = scan.Color; data.scans[slot * 2 + 1] = scan.Detail; data.scan_scale[slot] = 1 / scan.Size; Touch(); return this;
    }
    public Material With(int param, Vector4 value) { this[param] = value; return this; }
    /// <summary>The same with plain numbers: With(0, .3f, 2).</summary>
    public Material With(int slot, float x, float y = 0, float z = 0, float w = 0) => With(slot, new Vector4(x, y, z, w));
    public Material With(int param, Color value) { this[param] = value.Linear; return this; }

    public static Material White { get => field ??= new(Color.White); private set; }
    /// <summary>Glows with the colour, unaffected by light.</summary>
    public static Material Light(Color color, float power = 4) => new(Color.Black) { Glow = color, GlowPower = power };
    /// <summary>Clear glass: it mirrors what is around it, more so at a flat angle, and hardly catches light itself. A darker tint lets less through.</summary>
    public static Material Glass(Color? tint = null)
    {
        var c = tint ?? "#e8f4f2"; float light = MathF.Max(c.R, MathF.Max(c.G, c.B)); // premultiplied, so that its reflections stay at full strength however clear it is
        return new(new(c.R * .08f, c.G * .08f, c.B * .08f, 1.04f - .95f * light), .03f) { Blend = Blend.Premultiplied, Reflectance = .045f, NoShadow = true };
    }
}

/// <summary>Triangles on the graphics card. Use the generators, a MeshBuilder, or a Model's meshes. One that you built goes from memory by itself once nothing holds or shows it.</summary>
public sealed unsafe class Mesh
{
    internal ulong Id { get; }
    /// <summary>How to make it again, for scene files: "box 1 2 1" or "Models/tree.glb#2".</summary>
    public string? Source { get; internal set; }
    public Bounds Bounds { get; internal set; }
    internal Func<Shape>? Simple;
    internal int parts = 1; internal bool Painted;
    static readonly ConcurrentDictionary<string, Mesh> cache = [];
    internal Mesh(ulong id) { Id = id; Measure(); }
    readonly long weight; // what it takes in memory. Above 0 this object is the only one for its triangles, and takes them along when it goes
    readonly Mesh? of; Dictionary<ulong, Mesh>? dressed; // the one it is a copy of in other materials, and its own copies
    internal Mesh(ulong id, Bounds bounds, int parts, long weight = 0, Mesh? of = null) // safe on any thread
    {
        Id = id; Bounds = bounds; this.parts = parts; this.of = of; this.weight = weight; if (weight == 0) { GC.SuppressFinalize(this); return; }
        GC.AddMemoryPressure(weight); Interlocked.Add(ref all, weight);
    }
    ~Mesh() { if (weight == 0) return; Native.ara_mesh_unused(Id); GC.RemoveMemoryPressure(weight); Interlocked.Add(ref all, -weight); }
    static long all; // bytes
    /// <summary>When a level ends, before the next one is made: a large one goes from memory at once, or both would be there together.</summary>
    internal static void Tidy() { if (Interlocked.Read(ref all) < 200 << 20) return; GC.Collect(); GC.WaitForPendingFinalizers(); Native.ara_mesh_tidy(); }
    void Measure() { AraBounds b; Native.ara_mesh_bounds(Id, &b); Bounds = new(b.min, b.max); int n = 0; Native.ara_mesh_parts(Id, &n, null); parts = Math.Max(1, n); }
    public int Parts => parts;
    public void SetMaterial(Material m, int part = 0) { _ = m.Ready; Native.ara_mesh_material(Id, part, m.Id); }
    /// <summary>The same triangles with some materials exchanged for others, such as the paint of a single car. The geometry is shared.</summary>
    public Mesh With(params (Material old, Material now)[] swaps)
    {
        foreach (var s in swaps) _ = s.now.Ready;
        ulong id = Variant([.. swaps.SelectMany(s => (ulong[])[s.old.Id, s.now.Id])]); if (id == Id) return this;
        return (dressed ??= []).TryGetValue(id, out var m) ? m : dressed[id] = new(id, Bounds, parts, 0, this) { MainMaterial = Array.Find(swaps, s => s.old == MainMaterial).now ?? MainMaterial };
    }
    /// <summary>A copy whose surface can bend with Reshape, for dents, waves and soft things. It shares triangles, texture coordinates and levels of detail with this one.</summary>
    public Mesh Bendable() => Native.ara_mesh_own(Id) is not 0 and var id ? new(id, Bounds, parts, Math.Max(1, weight)) { MainMaterial = MainMaterial } : throw new InvalidOperationException($"{Source ?? "This mesh"} has nothing to bend");
    /// <summary>Move the surface of a Bendable mesh. As many points as Read gives, in the same order.</summary>
    public void Reshape(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> normals)
    {
        fixed (Vector3* p = positions) fixed (Vector3* n = normals) Native.ara_mesh_shape(Id, p, n);
        AraBounds b; Native.ara_mesh_bounds(Id, &b); Bounds = new(b.min, b.max);
    }
    internal ulong Variant(params ulong[] swaps) { fixed (ulong* s = swaps) return Native.ara_mesh_variant(Id, s, swaps.Length / 2); }
    /// <summary>The material this mesh was made with, null when it uses the default one.</summary>
    public Material? MainMaterial { get; internal set; }
    /// <summary>Beyond this distance a picture of the mesh is drawn instead. For trees and rocks by the thousand.</summary>
    public Mesh Impostor(float distance) { Native.ara_mesh_impostor(Id, distance); return this; }
    /// <summary>The triangles that wear a material, as numbers into what Read gives: to find a car's lamps, or the glass of a monitor to draw on.</summary>
    public uint[] TrianglesOf(Material material)
    {
        var index = Read().indices; return [.. Worn().Where(p => p.material == material.Id).SelectMany(p => index[(int)p.first..(int)(p.first + p.count)])];
    }
    AraMeshPart[] Worn() { int n = 0; Native.ara_mesh_parts(Id, &n, null); var list = new AraMeshPart[n]; fixed (AraMeshPart* p = list) Native.ara_mesh_parts(Id, &n, p); return list; }
    /// <summary>What it wears, a material for each part.</summary>
    public IReadOnlyList<Material> Materials => [.. Worn().Select(p => Material.Of(p.material)).OfType<Material>().Distinct()];
    /// <summary>Copy the triangles back, for collision, fracture or editing.</summary>
    public (Vector3[] positions, Vector3[] normals, Vector2[] uvs, uint[] indices) Read()
    {
        int v = 0, i = 0;
        Native.ara_mesh_read(Id, &v, &i, null, null, null, null);
        var (p, n, u, x) = (new Vector3[v], new Vector3[v], new Vector2[v], new uint[i]);
        fixed (Vector3* pp = p) fixed (Vector3* np = n) fixed (Vector2* up = u) fixed (uint* xp = x) Native.ara_mesh_read(Id, &v, &i, pp, np, up, xp);
        GC.KeepAlive(this); return (p, n, u, x);
    }
    public static Mesh Build(Action<MeshBuilder> build) { using var clock = new App.Timed("Mesh.Build"); var b = new MeshBuilder(); build(b); return b.Create(); }

    static Mesh Cached(FormattableString key, Action<MeshBuilder> build, Func<Shape>? simple = null)
    {
        var name = FormattableString.Invariant(key);
        return cache.GetOrAdd(name, _ => { var m = Build(build); m.Source = name; m.Simple = simple; return m; });
    }
    public static Mesh Box(float x, float y, float z) => Box(new Vector3(x, y, z));
    public static Mesh Box(Vector3 size) => Cached($"box {size.X} {size.Y} {size.Z}", b => b.Box(default, size), () => Shape.Box(size));
    public static Mesh Cube => Box(Vector3.One);
    /// <summary>A box with rounded edges, which catch the light like real objects do.</summary>
    public static Mesh RoundBox(Vector3 size, float radius = .05f, int steps = 4) => Cached($"roundbox {size.X} {size.Y} {size.Z} {radius} {steps}", b => b.RoundBox(default, size, radius, steps), () => Shape.Box(size));
    public static Mesh Ball(float radius = .5f, int detail = 48) => Cached($"ball {radius} {detail}", b => b.Ball(default, radius, detail), () => Shape.Ball(radius));
    public static Mesh Cylinder(float radius = .5f, float height = 1, int sides = 40) => Cached($"cylinder {radius} {height} {sides}", b => b.Cylinder(default, radius, radius, height, sides), () => Shape.Cylinder(radius, height));
    public static Mesh Cone(float radius = .5f, float height = 1, int sides = 40) => Cached($"cone {radius} {height} {sides}", b => b.Cylinder(default, radius, 0, height, sides));
    public static Mesh Capsule(float radius = .3f, float height = 1.8f, int sides = 32) => Cached($"capsule {radius} {height} {sides}", b => b.Capsule(default, radius, height, sides), () => Shape.Capsule(radius, height));
    public static Mesh Torus(float radius = .5f, float thickness = .15f, int sides = 48) => Cached($"torus {radius} {thickness} {sides}", b => b.Torus(default, radius, thickness, sides));
    /// <summary>A natural stone about this wide, another shape for every seed. rough: 0 river pebble, 1 broken shard.</summary>
    public static Mesh Rock(float size = 1, int seed = 1, float rough = .5f, int detail = 16) => Cached($"rock {size} {seed} {rough} {detail}", b => b.Rock(default, size, seed, rough, detail));
    /// <summary>Flat ground in the XZ plane, facing up.</summary>
    public static Mesh Plane(float width = 10, float depth = 10, int cells = 1) => Cached($"plane {width} {depth} {cells}", b => b.Plane(width, depth, cells));
    /// <summary>Upright rectangle facing -Z, towards a viewer that looks along +Z.</summary>
    public static Mesh Quad(float width = 1, float height = 1) => Cached($"quad {width} {height}", b => b.Quad(new(-width / 2, -height / 2, 0), new(width, 0, 0), new(0, height, 0)));
    /// <summary>A rectangle that looks along +Z and shows a picture once, upright for whoever stands in front.</summary>
    public static Mesh Panel(float width = 1, float height = 1, bool mirrored = false) => Cached($"panel {width} {height} {mirrored}", b =>
    {
        float w = width / 2, h = height / 2; int V(float x, float y, float u, float v) => b.Vertex(new(x, y, 0), Vector3.UnitZ, new(mirrored ? 1 - u : u, v));
        int a = V(w, -h, 0, 1), t = V(w, h, 0, 0), c = V(-w, h, 1, 0), d = V(-w, -h, 1, 1); b.Triangle(a, d, c).Triangle(a, c, t);
    });

    /// <summary>Get a mesh from its Source text.</summary>
    public static Mesh? Named(string source)
    {
        if (cache.TryGetValue(source, out var m)) return m;
        int hash = source.IndexOf('#');
        if (hash > 0) return Model.Load(source[..hash])?.MeshAt(int.Parse(source[(hash + 1)..]));
        var w = source.Split(' ');
        float F(int i, float d = 1) => i < w.Length ? float.Parse(w[i], System.Globalization.CultureInfo.InvariantCulture) : d;
        if (w.Length > 1 && int.TryParse(w[1], out int seed) && Flora.Make(w[0], seed, F(2), F(3)) is { } plant) { App.Busy("Growing plants"); plant.Source = source; return cache[source] = plant; }
        switch (w[0])
        {
            case "box": return Box(new(F(1), F(2), F(3)));
            case "roundbox": return RoundBox(new(F(1), F(2), F(3)), F(4, .05f), (int)F(5, 4));
            case "ball": return Ball(F(1, .5f), (int)F(2, 48));
            case "cylinder": return Cylinder(F(1, .5f), F(2), (int)F(3, 40));
            case "cone": return Cone(F(1, .5f), F(2), (int)F(3, 40));
            case "capsule": return Capsule(F(1, .3f), F(2, 1.8f), (int)F(3, 32));
            case "torus": return Torus(F(1, .5f), F(2, .15f), (int)F(3, 48));
            case "rock": return Rock(F(1), (int)F(2), F(3, .5f), (int)F(4, 16));
            case "plane": return Plane(F(1, 10), F(2, 10), (int)F(3));
            case "quad": return Quad(F(1), F(2));
            case "panel": return Panel(F(1), F(2), w.Length > 3 && w[3] == "True");
        }
        if (Path.HasExtension(source)) return Model.Load(source)?.MeshAt(0);
        Log.Error($"Unknown mesh {source}");
        return null;
    }
    /// <summary>Remove it from memory now, when you know that nothing shows it. Without this it goes a little later by itself.</summary>
    public void Free() { Native.ara_remove(Id); if (Source != null) cache.TryRemove(Source, out _); }
}

/// <summary>A loaded glTF, GLB, FBX or OBJ file. Spawn it with World.Model or a ModelView.</summary>
public sealed unsafe partial class Model
{
    internal int Id { get; }
    public string Source { get; }
    public Bounds Bounds { get; }
    public int Triangles { get; }
    public IReadOnlyList<Clip> Clips => clips;
    /// <summary>Stride is the speed over the ground in m/s at which its feet do not slide, 0 for movements on the spot.</summary>
    public readonly record struct Clip(string Name, float Seconds, float Stride)
    {
        /// <summary>Metres from where the figure stands at the start to where it stands at the end.</summary>
        public float Travel { get; init; }
        /// <summary>Pairs of steps in it, 0 when it does not walk.</summary>
        public int Cycles { get; init; }
        internal float Phase { get; init; }
    }
    public sealed class Part
    {
        public required string Name { get; init; }
        public required int Index { get; init; }
        public required int Parent { get; init; }
        public Mesh? Mesh { get; internal set; }
        public bool Skinned { get; init; }
        public Vector3 Position { get; init; }
        public Quaternion Rotation { get; init; }
        public Vector3 Scale { get; init; }
        /// <summary>Rest pose relative to the model.</summary>
        public Matrix4x4 Matrix { get; internal set; }
    }
    public IReadOnlyList<Part> Parts => nodes;
    readonly List<Part> nodes = [];
    readonly List<Clip> clips = [];
    readonly List<Material> materials = [];
    readonly List<Mesh> meshes = [];
    readonly List<string> names = [];
    static readonly Dictionary<string, Model> cache = [];
    static string Text(byte* p) => Marshal.PtrToStringUTF8((nint)p) ?? "";

    Model(int id, string source, Model? larger = null)
    {
        Id = id; Source = source;
        AraModelInfo info;
        Native.ara_model_info(id, &info);
        Bounds = new(info.bounds.min, info.bounds.max); Triangles = info.triangles;
        if (larger != null) (materials, meshes, names) = (larger.materials, larger.meshes, larger.names);
        else for (int i = 0; i < info.materials; ++i) { ulong m; var name = Text(Native.ara_model_material(id, i, &m)); materials.Add(new(m, name)); names.Add(name); }
        if (larger == null) for (int i = 0; i < info.meshes; ++i) meshes.Add(new(Native.ara_model_mesh(id, i)) { Source = $"{source}#{i}" });
        for (int i = 0; i < info.nodes; ++i)
        {
            AraNode n;
            var name = Text(Native.ara_model_node(id, i, &n));
            var m = Matrix4x4.CreateScale(n.scale) * Matrix4x4.CreateFromQuaternion(n.rotation) * Matrix4x4.CreateTranslation(n.position);
            nodes.Add(new() { Name = name, Index = i, Parent = n.parent, Mesh = n.mesh >= 0 ? meshes[n.mesh] : null, Skinned = n.skinned != 0, Position = n.position, Rotation = n.rotation, Scale = n.scale, Matrix = n.parent >= 0 ? m * nodes[n.parent].Matrix : m });
        }
        ReadClips();
    }
    void ReadClips()
    {
        AraModelInfo info;
        Native.ara_model_info(Id, &info);
        clips.Clear();
        for (int i = 0; i < info.clips; ++i) { float s, phase; Vector3 way; var name = Text(Native.ara_model_clip(Id, i, &s)); int steps = Native.ara_model_steps(Id, i, &phase); Native.ara_model_travel(Id, i, 0, 0, s, &way); clips.Add(new(name, s, Native.ara_model_stride(Id, i)) { Cycles = steps, Phase = phase, Travel = way.Length() }); }
    }
    /// <summary>Load a model, or get it again. Another scale shares the meshes and materials. Large meshes get detail levels.</summary>
    public static Model? Load(string path, float scale = 1)
    {
        if (cache.TryGetValue(path, out var m)) return m.At(scale);
        if (Assets.Find(path) is not { } full) return null;
        App.Busy(); if (App.starting) early.Add(path); else Late.Saw("model", path);
        using var clock = new App.Timed("models");
        return Ready(path, ahead.Remove(path, out var soon) ? soon.Result : Native.ara_model_parse(full, 1, 1))?.At(scale);
    }
    static readonly Dictionary<string, Task<int>> ahead = [];
    static readonly List<string> early = [];
    /// <summary>Read the models that the last start needed, all at once on the other threads, while the game sets itself up.</summary>
    internal static void Ahead()
    {
        var list = App.Kept("models.txt");
        if (File.Exists(list)) foreach (var path in File.ReadAllLines(list)) if (Assets.Exists(path)) Ahead(path);
    }
    internal static void Ahead(string path) { var full = Assets.Full(path); if (!ahead.ContainsKey(path)) ahead[path] = Task.Run(() => Native.ara_model_parse(full, 1, 1)); }
    internal static void Remember()
    {
        var list = App.Kept("models.txt");
        if (!App.Shipped && early.Count > 0 && (!File.Exists(list) || !File.ReadAllLines(list).SequenceEqual(early))) try { File.WriteAllLines(list, early); } catch (IOException) { }
    }
    /// <summary>Load without holding up the game. The task finishes on the main thread.</summary>
    public static Task<Model?> LoadAsync(string path, float scale = 1)
    {
        if (cache.TryGetValue(path, out var m)) return Task.FromResult<Model?>(m.At(scale));
        if (Assets.Find(path) is not { } full) return Task.FromResult<Model?>(null);
        var done = new TaskCompletionSource<Model?>();
        Interlocked.Increment(ref Assets.Loading);
        Task.Run(() =>
        {
            int id = Native.ara_model_parse(full, 1, 1);
            Assets.Arrivals.Enqueue(() => { Interlocked.Decrement(ref Assets.Loading); done.SetResult(Ready(path, id)?.At(scale)); });
        });
        return done.Task;
    }
    static Model? Ready(string path, int id)
    {
        if (cache.TryGetValue(path, out var m)) return m;
        if (id < 0 || Native.ara_model_commit(id) == 0) { Log.Error($"Cannot read model {path}: {Text(Native.ara_error())}"); return null; }
        return cache[path] = new(id, path);
    }
    Model At(float scale)
    {
        if (scale == 1) return this;
        var key = $"{Source}*{scale}";
        return cache.TryGetValue(key, out var m) ? m : cache[key] = new(Native.ara_model_scaled(Id, scale), Source, this);
    }
    /// <summary>Add the animations of another file: one with the same bones, or any human figure for another, whatever their bones are called and however they are built.</summary>
    public Model AddClips(string path) { if (Assets.Find(path) is { } full && Native.ara_model_append(Id, full) == 0) Log.Error($"No matching animations in {path}: {Text(Native.ara_error())}"); ReadClips(); return this; }
    int Slot(string name) { int i = names.FindIndex(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)); return i >= 0 ? i : names.FindIndex(n => n.Contains(name, StringComparison.OrdinalIgnoreCase)); }
    /// <summary>What stands for a material the file calls by this name.</summary>
    public Material? Material(string name) => Slot(name) is >= 0 and var i ? materials[i] : null;
    /// <summary>Use your own material wherever the file has the named one, for every copy of the model. ModelView.Dress does it for a single copy.</summary>
    public Model Dress(string name, Material material)
    {
        int i = Slot(name); if (i < 0) { Log.Warn($"{Source}: no material named {name}. It has: {string.Join(", ", names)}"); return this; }
        _ = material.Ready; foreach (var m in meshes) Native.ara_mesh_dress(m.Id, materials[i].Id, material.Id);
        materials[i] = material; return this;
    }
    public IReadOnlyList<Material> Materials => materials;
    public Mesh? MeshAt(int i) => i >= 0 && i < meshes.Count ? meshes[i] : null;
    public Part? Find(string name) => nodes.Find(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? nodes.Find(n => n.Name.Contains(name, StringComparison.OrdinalIgnoreCase)) ?? Named(name);
    internal int ClipIndex(string name)
    {
        int i = clips.FindIndex(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 ? i : clips.FindIndex(c => c.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
    }
    /// <summary>One collision shape per mesh: exact triangles for scenery, convex hulls for things that move.</summary>
    public IEnumerable<Shape> Shapes(bool exact)
    {
        foreach (var n in nodes)
            if (n.Mesh != null && Matrix4x4.Decompose(n.Matrix, out var s, out var r, out var t))
            {
                if (n.Skinned) { yield return Shape.Box(Bounds.Size).At(Bounds.Center); yield break; }
                yield return (exact ? Shape.Exact(n.Mesh) : Shape.Hull(n.Mesh)).Sized(s).At(t, r);
            }
    }
}
