using System.Runtime.InteropServices;
namespace Ara;

/// <summary>One kind of thing that a Scatter spreads: a tree species, a rock, a grass.</summary>
public sealed class Crop
{
    /// <summary>Variants. Each place gets one of them at random.</summary>
    public Mesh[] Meshes { get; set; } = [];
    /// <summary>Lighter versions of the same variants, used beyond Near.</summary>
    public Mesh[] Far { get; set; } = [];
    public float Near { get; set; } = 25;
    /// <summary>Replaces the materials of the meshes.</summary>
    public Material? Material { get; set; }
    /// <summary>Average metres between neighbours.</summary>
    public float Every { get; set; } = 6;
    /// <summary>0 anywhere, 1 in rows and columns. Carpets such as grass need some, or they have holes.</summary>
    [Range(0, 1)] public float Regular { get; set; }
    /// <summary>Smallest and largest scale.</summary>
    public Vector2 Size { get; set; } = new(.8f, 1.25f);
    /// <summary>Beyond this many metres only a flat picture of each one is drawn, for every one on the terrain up to the horizon. For trees that
    /// stand upright. 0 never does, and Distance ends it.</summary>
    public float PictureFrom { get; set; }
    /// <summary>Metres from the camera at which it fades out.</summary>
    public float Distance { get; set; } = 250;
    /// <summary>Steepest ground in degrees.</summary>
    [Range(0, 90)] public float MaxSlope { get; set; } = 35;
    /// <summary>Lowest and highest ground.</summary>
    public Vector2 Heights { get; set; } = new(-10000, 10000);
    /// <summary>0 spreads evenly, 1 grows in groves with clearings between.</summary>
    [Range(0, 1)] public float Groves { get; set; }
    public float GroveSize { get; set; } = 60;
    /// <summary>Stand on the slope like grass and rocks instead of upright like trees.</summary>
    public bool Tilt { get; set; }
    /// <summary>How deep it sits in the ground, in metres.</summary>
    public float Sink { get; set; }
    /// <summary>Stay away from painted paths and rock.</summary>
    public bool KeepOffPaths { get; set; } = true;
    public bool Shadows { get; set; } = true;
    /// <summary>Solid part of each copy, near the camera only.</summary>
    public Shape? Solid { get; set; }
    /// <summary>0 nowhere to 1 everywhere, for a point on the ground.</summary>
    [Hide] public Func<Vector3, float>? Where { get; set; }
    /// <summary>How tall it grows at a point on the ground, 1 is normal: short grass on a village green, low trees near the snow.</summary>
    [Hide] public Func<Vector3, float>? Tall { get; set; }
    /// <summary>What it is, for hits: Hit.Surface.</summary>
    public int Seed { get; set; } = 1;
}

/// <summary>Covers the land with thousands of plants, stones or anything else. Only the surroundings of the camera exist at any time,
/// and the same place always gets the same things, so a world can be as large as you like.</summary>
[Menu("World", "trees")]
public sealed unsafe class Scatter : Component
{
    public List<Crop> Crops { get; set; } = [];
    /// <summary>Clear circles: x, z and radius of places where nothing grows.</summary>
    public List<Vector3> Clearings { get; set; } = [];
    protected internal override bool InEditor => true;

    sealed class Cell { public ulong[] ids = []; public int[] variant = []; public Matrix4x4[] places = []; public int level = -1; public Node? solid; public bool ready, wanted; }
    sealed class Field { public required Crop crop; public float side; public readonly Dictionary<(int, int), Cell> cells = []; public ulong[] near = [], far = []; public float reach; public bool crowd; public List<AraPlace>[]? crowds; }
    readonly List<Field> fields = [];

    public Scatter Add(Crop crop) { Crops.Add(crop); if (started) Plant(crop); return this; }
    public override void Start() { foreach (var c in Crops) Plant(c); }
    void Plant(Crop c)
    {
        if (c.Meshes.Length == 0) return;
        ulong Id(Mesh m) { if (c.Material == null) return m.Id; _ = c.Material.Ready; return m.Variant(0, c.Material.Id); }
        var f = new Field { crop = c, reach = c.Distance, near = [.. c.Meshes.Select(Id)], far = [.. c.Far.Select(Id)] };
        if (c.PictureFrom > 0 && Terrain.Main is { } land)
        {
            f.crowd = true; f.reach = c.PictureFrom + 30; f.near = [.. f.near.Select(id => Native.ara_crowd(id, c.PictureFrom))];
            f.side = 64; Crowd(f, land);
        }
        else f.side = Math.Clamp(MathF.Max(f.reach / 6, c.Every * 2), 6, 96);
        fields.Add(f);
    }
    // Every one on the land, as places for the far pictures
    void Crowd(Field f, Terrain land)
    {
        Interlocked.Increment(ref Assets.Loading);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var kinds = Enumerable.Range(0, f.near.Length).Select(_ => new List<AraPlace>()).ToArray();
            try
            {
                Vector3 p = land.Position; float half = land.Size / 2;
                int x0 = (int)MathF.Floor((p.X - half) / f.side), x1 = (int)MathF.Floor((p.X + half) / f.side), z0 = (int)MathF.Floor((p.Z - half) / f.side), z1 = (int)MathF.Floor((p.Z + half) / f.side);
                Parallel.For(z0, z1 + 1, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, z =>
                {
                    var row = Enumerable.Range(0, kinds.Length).Select(_ => new List<AraPlace>()).ToArray();
                    for (int x = x0; x <= x1; ++x)
                    {
                        var cell = new Cell(); Grow(f, (x, z), cell, (a, b) => land.Covers(a, b) ? (land.Height(a, b), land.Normal(a, b)) : null, land);
                        for (int i = 0; i < cell.places.Length; ++i) { ref var m = ref cell.places[i]; row[cell.variant[i]].Add(new() { at = m.Translation, turn = MathF.Atan2(m.M31, m.M11), size = new Vector3(m.M11, m.M12, m.M13).Length() }); }
                    }
                    lock (kinds) for (int k = 0; k < kinds.Length; ++k) kinds[k].AddRange(row[k]);
                });
            }
            catch (Exception e) { Log.Error($"Scatter: {e.Message}"); }
            Assets.Arrivals.Enqueue(() => { if (!fields.Contains(f)) return; f.crowds = kinds; for (int k = 0; k < kinds.Length; ++k) Send(f, k); });
            Interlocked.Decrement(ref Assets.Loading);
        });
    }
    /// <summary>Grow everything again after the land or the crops changed.</summary>
    public void Regrow() { Stop(); Start(); }
    protected override void Apply() => Regrow();
    public override void Stop() { foreach (var f in fields) { foreach (var c in f.cells.Values) Drop(c); if (f.crowd) foreach (var id in f.near) Native.ara_mesh_remove(id); } fields.Clear(); }
    static void Drop(Cell c) { c.wanted = false; fixed (ulong* p = c.ids) Native.ara_remove_many(c.ids.Length, p); c.ids = []; c.solid?.Destroy(); c.solid = null; }

    public override void Frame()
    {
        if (!Ara.Camera.Seeing) return;
        foreach (var f in fields) foreach (var (key, cell) in f.cells)
        {
            float far = Gap(key, f.side);
            if (far > f.reach + f.side) { Drop(cell); f.cells.Remove(key); continue; }
            if (cell.ready) Level(f, cell, far);
        }
        foreach (var eye in Ara.Camera.Eyes) foreach (var f in fields)
        {
            float side = f.side, reach = f.reach; int r = (int)MathF.Ceiling(reach / side);
            int cx = (int)MathF.Floor(eye.X / side), cz = (int)MathF.Floor(eye.Z / side);
            for (int z = -r; z <= r; ++z) for (int x = -r; x <= r; ++x)
            {
                var key = (cx + x, cz + z);
                if (f.cells.ContainsKey(key) || Gap(key, side, eye) > reach) continue;
                var cell = f.cells[key] = new() { wanted = true };
                if (Terrain.Main != null)
                {
                    Interlocked.Increment(ref Assets.Loading);
                    var land = Terrain.Main;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { Grow(f, key, cell, (x, z) => land.Covers(x, z) ? (land.Height(x, z), land.Normal(x, z)) : null, land); } catch (Exception e) { Log.Error($"Scatter: {e.Message}"); }
                        Assets.Arrivals.Enqueue(() => { if (cell.wanted) Show(f, cell, Gap(key, side)); });
                        Interlocked.Decrement(ref Assets.Loading);
                    });
                }
                else { Grow(f, key, cell, (x, z) => Physics.Ray(new(x, eye.Y + 300, z), -Vector3.UnitY, out var hit, 1000, Layers.Only(Layers.World)) ? (hit.Point.Y, hit.Normal) : null, null); Show(f, cell, Gap(key, side, eye)); }
            }
        }
    }
    static float Gap((int x, int z) key, float side) { float least = float.MaxValue; foreach (var eye in Ara.Camera.Eyes) least = MathF.Min(least, Gap(key, side, eye)); return least; }
    static float Gap((int x, int z) key, float side, Vector3 eye)
    {
        float dx = MathF.Max(0, MathF.Max(key.x * side - eye.X, eye.X - (key.x + 1) * side)), dz = MathF.Max(0, MathF.Max(key.z * side - eye.Z, eye.Z - (key.z + 1) * side));
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    void Grow(Field f, (int x, int z) key, Cell cell, Func<float, float, (float y, Vector3 n)?> ground, Terrain? land)
    {
        var c = f.crop; float side = f.side;
        var rng = new Rng((ulong)(key.x * 73856093L ^ key.z * 19349663L ^ c.Seed * 83492791L));
        int n = Math.Max(1, (int)MathF.Round(side / c.Every)); float step = side / n, steep = MathF.Cos(c.MaxSlope * Maths.Degrees);
        var places = new List<Matrix4x4>(); var variants = new List<int>();
        for (int j = 0; j < n; ++j) for (int i = 0; i < n; ++i)
        {
            float a = Maths.Lerp(rng.Value, .5f, c.Regular), b = Maths.Lerp(rng.Value, .5f, c.Regular), pick = rng.Value, chance = rng.Value, size = rng.Range(c.Size.X, c.Size.Y), turn = rng.Range(0, MathF.Tau);
            float x = key.x * side + (i + a) * step, z = key.z * side + (j + b) * step;
            if (c.Groves > 0 && chance < c.Groves * (1 - Maths.Smooth(-.05f, .35f, Noise.Fbm(x / c.GroveSize, z / c.GroveSize, 3, .5f, c.Seed)))) continue;
            if (Clearings.Any(k => (new Vector2(k.X, k.Y) - new Vector2(x, z)).LengthSquared() < k.Z * k.Z)) continue;
            if (ground(x, z) is not { } g || g.n.Y < steep || g.y < c.Heights.X || g.y > c.Heights.Y) continue;
            var at = new Vector3(x, g.y - c.Sink * size, z);
            if (land != null && land.Uprooted(x, z, Roots(c))) continue;
            if (c.KeepOffPaths && land != null) { var cover = land.Cover(x, z); if (cover.R > .3f || cover.B > .5f) continue; }
            if (c.Where != null && chance > c.Where(at)) continue;
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn);
            if (c.Tilt) q = Quaternion.Normalize(Maths.Arc(Vector3.UnitY, g.n) * q);
            places.Add(Matrix4x4.CreateScale(size, size * (c.Tall?.Invoke(at) ?? 1), size) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(at));
            variants.Add((int)(pick * c.Meshes.Length));
        }
        cell.places = [.. places]; cell.variant = [.. variants];
    }

    // Metres around its middle in which a plant needs ground: a patch of a carpet covers all of its place, a tree stands on its roots
    static float Roots(Crop c) => c.Regular > 0 ? c.Every * .6f : c.Every > 2.5f ? .5f : 0;
    /// <summary>Take away what stood on ground that somebody dug up or buried, between two corners on the map.</summary>
    internal void Thin(Terrain land, Vector2 low, Vector2 high)
    {
        low -= Vector2.One; high += Vector2.One;
        foreach (var f in fields)
        {
            float roots = Roots(f.crop); bool Gone(Vector3 p) => p.X >= low.X && p.X <= high.X && p.Z >= low.Y && p.Z <= high.Y && land.Uprooted(p.X, p.Z, roots);
            foreach (var (key, cell) in f.cells)
            {
                if (!cell.ready || (key.Item1 + 1) * f.side < low.X || key.Item1 * f.side > high.X || (key.Item2 + 1) * f.side < low.Y || key.Item2 * f.side > high.Y) continue;
                var stay = Enumerable.Range(0, cell.places.Length).Where(i => !Gone(cell.places[i].Translation)).ToArray(); if (stay.Length == cell.places.Length) continue;
                for (int i = 0; i < cell.ids.Length; ++i) if (Array.BinarySearch(stay, i) < 0) Native.ara_remove(cell.ids[i]);
                cell.ids = [.. stay.Select(i => cell.ids[i])]; cell.places = [.. stay.Select(i => cell.places[i])]; cell.variant = [.. stay.Select(i => cell.variant[i])];
                cell.solid?.Destroy(); cell.solid = null;
            }
            if (f.crowds != null) for (int k = 0; k < f.crowds.Length; ++k) if (f.crowds[k].RemoveAll(p => Gone(p.at)) > 0) Send(f, k);
        }
    }
    static void Send(Field f, int kind) { fixed (AraPlace* at = CollectionsMarshal.AsSpan(f.crowds![kind])) Native.ara_crowd_places(f.near[kind], f.crowds[kind].Count, at); }

    void Show(Field f, Cell cell, float gap)
    {
        cell.ready = true;
        if (Terrain.Main is { } land && cell.places.Any(m => land.Uprooted(m.M41, m.M43, Roots(f.crop)))) // dug while it grew
        {
            var stay = Enumerable.Range(0, cell.places.Length).Where(i => !land.Uprooted(cell.places[i].M41, cell.places[i].M43, Roots(f.crop))).ToArray();
            cell.places = [.. stay.Select(i => cell.places[i])]; cell.variant = [.. stay.Select(i => cell.variant[i])];
        }
        int n = cell.places.Length;
        if (n == 0) return;
        cell.ids = new ulong[n];
        var c = f.crop;
        cell.level = f.far.Length > 0 && gap > c.Near ? 1 : 0;
        var look = new AraObject { color = Vector4.One, emissive = Vector4.One, rim = new(0, 0, 0, 8), draw_distance = f.reach, flags = (c.Shadows ? 0 : 2u) };
        // One call per variant
        var order = Enumerable.Range(0, n).GroupBy(i => cell.variant[i]);
        foreach (var g in order)
        {
            var which = g.ToArray(); var m = new Matrix4x4[which.Length]; var ids = new ulong[which.Length];
            for (int i = 0; i < which.Length; ++i) m[i] = cell.places[which[i]];
            fixed (Matrix4x4* p = m) fixed (ulong* o = ids) Native.ara_scatter(MeshAt(f, cell.level, g.Key), which.Length, p, &look, o);
            for (int i = 0; i < which.Length; ++i) cell.ids[which[i]] = ids[i];
        }
        Level(f, cell, gap);
    }
    static ulong MeshAt(Field f, int level, int variant) => level == 1 ? f.far[variant % f.far.Length] : f.near[variant];

    void Level(Field f, Cell cell, float gap)
    {
        int want = f.far.Length == 0 ? 0 : cell.level == 1 ? (gap < f.crop.Near * .9f ? 0 : 1) : (gap > f.crop.Near ? 1 : 0);
        if (want != cell.level && cell.ids.Length > 0) { cell.level = want; for (int i = 0; i < cell.ids.Length; ++i) Native.ara_object_mesh(cell.ids[i], MeshAt(f, want, cell.variant[i])); }
        if (f.crop.Solid is not { } solid || cell.places.Length == 0) return;
        if (gap < 45 && cell.solid == null)
        {
            cell.solid = World.Spawn("Solid"); cell.solid.Helper = true;
            cell.solid.Add<Body>(b =>
            {
                b.Kind = BodyKind.Static;
                foreach (var m in cell.places) { Matrix4x4.Decompose(m, out var s, out var r, out var t); b.Shapes.Add(solid.Scaled(s.X).At(t + Vector3.Transform(solid.offset * s.X, r), r * solid.rotation)); }
            });
        }
        else if (gap > 70 && cell.solid != null) { cell.solid.Destroy(); cell.solid = null; }
    }
}

public static partial class World
{
    /// <summary>A landscape. height gets world x and z and returns metres. erode lets rain carve it, 1 is a normal amount; the result is kept on disk, so only the first start waits for it.</summary>
    public static Terrain Terrain(float size, int cells, Func<float, float, float> height, Material? material = null, float erode = 0)
        => Spawn("Terrain").Add<Terrain>(t => { t.Size = size; t.Cells = cells; t.Material = material; if (erode > 0) t.Carved(height, erode); else t.Shape(height); }).Ready();
    /// <summary>Grass that covers the terrain around the camera.</summary>
    public static Scatter Meadow(float height = .32f, float distance = 70, float flowers = .4f)
    {
        var s = Spawn("Meadow").Add<Scatter>();
        s.Add(new() { Meshes = [Flora.Grass(1, height), Flora.Grass(2, height), Flora.Grass(3, height)], Far = [Flora.Grass(1, height, 34), Flora.Grass(2, height, 34)], Near = 16, Every = 1.6f, Regular = .75f, Size = new(.9f, 1.2f), Distance = distance, MaxSlope = 32, Tilt = true, Shadows = false });
        if (flowers > 0) s.Add(new() { Meshes = [.. Enumerable.Range(1, 4).Select(i => Flora.Flowers(i, height * 1.1f))], Every = 3.2f, Groves = 1 - flowers * .6f, GroveSize = 14, Distance = distance * .6f, MaxSlope = 28, Tilt = true, Shadows = false, Seed = 5 });
        return s;
    }
    /// <summary>A forest of one or more trees that covers the whole terrain in groves, up to the horizon.</summary>
    public static Scatter Forest(float every = 7, float groves = .8f, params Mesh[] trees)
    {
        if (trees.Length == 0) trees = [Flora.Oak(1), Flora.Oak(2, 11), Flora.Birch(1), Flora.Pine(1), Flora.Pine(2, 17)];
        var n = Spawn("Forest"); n.Add<Wildlife>();
        return n.Add<Scatter>(s => s.Add(new() { Meshes = trees, Every = every, Size = new(.75f, 1.3f), PictureFrom = 120, MaxSlope = 30, Groves = groves, Sink = .1f, Solid = Shape.Capsule(.24f, 4).At(new(0, 2, 0)), Seed = 11 }));
    }
}
