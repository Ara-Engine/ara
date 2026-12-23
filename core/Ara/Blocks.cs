using System.Collections.Concurrent;
namespace Ara;

/// <summary>What a look or a ray at Blocks found.</summary>
public readonly record struct BlockHit(Block Block, Vector3 At, Vector3 Before, Vector3 Point, float Distance)
{
    /// <summary>Out of the side that was hit.</summary>
    public Vector3 Normal => Before - At;
}

/// <summary>32 by 32 blocks of a world and everything over and under them, for the function that makes the world. It runs on many threads and gets only one column at a time,
/// so what it does may depend on nothing but the place and the seed. Places are in blocks of the whole world; what lies outside of the column is left out.</summary>
public sealed class BlockColumn
{
    internal const int N = 32;
    internal readonly byte[] ids; internal readonly int cx, cz;
    /// <summary>The corner of the column. It reaches 32 blocks from there.</summary>
    public int X => cx * N;
    public int Z => cz * N;
    public int Size => N;
    public int Height { get; }
    public int Seed { get; }
    /// <summary>Blocks below this height that hold nothing are under water.</summary>
    public int Sea { get; }
    internal BlockColumn(int cx, int cz, int height, int seed, int sea, byte[] ids) { this.cx = cx; this.cz = cz; Height = height; Seed = seed; Sea = sea; this.ids = ids; }
    internal int Index(int x, int y, int z) => ((z - Z) * N + x - X) * Height + y;
    bool Holds(int x, int z) => x >= X && z >= Z && x < X + N && z < Z + N;
    /// <summary>Put a block there, or air with null.</summary>
    public void Set(int x, int y, int z, Block? block) { if (Holds(x, z) && y >= 0 && y < Height) ids[Index(x, y, z)] = block?.id ?? 0; }
    /// <summary>Everything from low up to, but without, high.</summary>
    public void Fill(int x, int z, int low, int high, Block? block) { low = Math.Max(0, low); high = Math.Min(Height, high); if (Holds(x, z) && high > low) ids.AsSpan(Index(x, low, z), high - low).Fill(block?.id ?? 0); }
    /// <summary>Is this block there?</summary>
    public bool Is(int x, int y, int z, Block block) => Holds(x, z) && y >= 0 && y < Height && ids[Index(x, y, z)] == block.id;
    /// <summary>True when nothing is there yet.</summary>
    public bool Empty(int x, int y, int z) => !Holds(x, z) || y < 0 || y >= Height || ids[Index(x, y, z)] == 0;
}

/// <summary>A world of blocks that goes on in all directions: hills, caves, trees and water from a seed, or whatever your own function makes. Every block can be broken and placed. The world is made around the
/// camera while one walks, close by in full and coarser far away. One block is one metre.</summary>
[Menu("World", "boxes")]
public sealed class Blocks : Component
{
    const int N = BlockColumn.N, Levels = 4, Ground = 40;
    public int Seed { get; set { field = value; Changed(); } } = 1;
    /// <summary>Blocks from the bottom to the highest place one can build.</summary>
    [Range(32, 256)] public int Height { get; set { field = Math.Clamp(value / 32 * 32, 32, 256); Changed(); } } = 128;
    /// <summary>Height of the water in the usual world.</summary>
    [Range(0, 200)] public int Sea { get; set { field = value; Changed(); } } = 44;
    /// <summary>Metres that one can see.</summary>
    [Range(64, 2000)] public float Reach { get; set; } = 900;
    /// <summary>Metres in which every block is there and solid. Beyond it they are drawn in groups.</summary>
    [Range(48, 256)] public float Full { get; set; } = 96;
    /// <summary>Every kind of block of this world, the usual ones and your own: Kinds = [.. Block.Usual, ruby]. Up to 255.</summary>
    [Hide] public IReadOnlyList<Block> Kinds { get; set; } = Block.Usual;
    /// <summary>Makes one column of the world. When you give none it is Blocks.Hills, which you can also call and add to.</summary>
    [Hide] public Action<BlockColumn>? Make { get; set; }
    /// <summary>More places around which the world has to be there and solid, such as the other players. It is always there around the camera.</summary>
    [Hide] public List<Node> Around { get; } = [];
    /// <summary>Somebody changed a block: where, what was there and what is there now. null is air.</summary>
    public event Action<Vector3, Block?, Block?>? Turned;
    /// <summary>The blocks of this scene. Null when it has none.</summary>
    public static Blocks? Main { get; private set; }
    protected internal override bool InEditor => true;

    readonly ConcurrentDictionary<(int x, int z), Lazy<BlockColumn>> columns = []; internal readonly ConcurrentDictionary<(int x, int z), Dictionary<int, byte>> edits = [];
    Vector3 corner; byte[] form = [], far = []; Material solid = null!, leaf = null!, plant = null!, glass = null!, water = null!; Material?[] own = []; bool begun, again;
    // How the shaders and the mesher see a kind
    const byte Air = 0, Full_ = 1, Clear = 2, Plants = 3, Wet = 4;

    public override void Start() { Main = this; Begin(); }
    public override void Stop() { End(); if (Main == this) Main = World.All<Blocks>().FirstOrDefault(b => b != this); }
    protected override void Apply() { if (begun && Asked != made) again = true; }
    (int, int, int, IReadOnlyList<Block>, Action<BlockColumn>?, Vector3) Asked => (Seed, Height, Sea, Kinds, Make, Position); (int, int, int, IReadOnlyList<Block>, Action<BlockColumn>?, Vector3) made;
    void Begin()
    {
        if (Kinds.Count > 255) throw new InvalidOperationException("A world of blocks has at most 255 kinds");
        using var clock = new App.Timed("Blocks"); made = Asked; corner = Position; form = new byte[256]; own = new Material?[256]; form[255] = Full_;
        for (int i = 0; i < Kinds.Count; ++i)
        {
            var k = Kinds[i]; k.id = (byte)(i + 1); own[i + 1] = k.Material;
            form[i + 1] = k.Form switch { BlockForm.Cube => Full_, BlockForm.Glass or BlockForm.Leaves => Clear, BlockForm.Plant => Plants, _ => Wet };
        }
        far = [.. form.Select(f => f == Clear ? Full_ : f)]; // nobody sees the holes in leaves from there
        if (pictures.kinds != Kinds) pictures = (Kinds, Block.Atlas(Kinds));
        Material Dress(string name) => new Material(Color.White, .9f) { Name = name, Surface = "Blocks", VertexColors = true, Look = Look.Standard }.Bind(0, pictures.made.look).Bind(1, pictures.made.relief);
        // Shadows and rays look for holes in a material's own picture, so what has holes shows it directly, one side at a time
        Material Holes(string name, float kind, float rough) => new Material(Color.White, rough) { Name = name, Surface = "Blocks", Map = pictures.made.look, Cutout = .4f, TwoSided = true, Look = Look.Standard, ScatterAmount = kind == 2 && rough < .5f ? 0 : .35f }.Bind(0, pictures.made.look).Bind(1, pictures.made.relief).With(0, new Vector4(0, 0, kind, 0));
        solid = Dress("blocks"); leaf = Holes("leaves", 2, .7f); plant = Holes("plants", 1, .8f); glass = Holes("glass", 2, .06f);
        water = new Material(Color.White, .05f) { Name = "water", Surface = "Lake", Blend = Blend.Alpha, NoShadow = true, TwoSided = true, Weathering = 0, [0] = new(.55f, .25f, 0, 0), [1] = (Kinds.FirstOrDefault(k => k.Form == BlockForm.Water)?.Color ?? "#2f6f86").Linear * .25f };
        foreach (var m in own.Append(solid).Append(leaf).Append(plant).Append(glass).Append(water)) _ = m?.Ready;
        begun = true; if ((waits ?? (edits.IsEmpty && Data != null && Assets.Exists(Data) ? File.ReadAllBytes(Assets.Full(Data)) : null)) is { } old) Take(old); waits = null; Skylight.Add(hide ??= Hide); Stream(true); Together.Here(this);
    }
    static (IReadOnlyList<Block>? kinds, (Texture look, Texture relief) made) pictures;
    void End()
    {
        if (!begun) return; begun = false; again = false; Skylight.Remove(hide!); while (busy > 0) { Assets.Deliver(5); Thread.Sleep(1); } batch?.work.Wait(); batch = null; urgent.Clear(); flow.Clear();
        foreach (var r in roots.Values) foreach (var t in r.Values) Drop(t); roots.Clear(); columns.Clear(); foreach (var l in lamps) l.Node.Destroy(); lamps.Clear();
    }
    public override void Tick() { Renew(); Step(); Flow(); Say(); }
    void Renew() { if (!again && Position == corner) return; again = false; End(); if (made.Item2 != Height) edits.Clear(); Begin(); }
    public override void Frame()
    {
        Renew(); if (!World.Playing) Step(); Stream(false); Skylight.Frame(); Shine();
    }

    // ---- what is where
    internal Block? Named(byte id) => id == 0 || id > Kinds.Count ? null : Kinds[id - 1];
    static int Down(int v) => v >> 5;
    static (int, int, int) Whole(Vector3 p) => ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
    BlockColumn Column(int cx, int cz) => columns.GetOrAdd((cx, cz), k => new(() => Grown(k.x, k.z))).Value;
    BlockColumn Grown(int cx, int cz)
    {
        if (spare.TryTake(out var ids) && ids.Length == N * N * Height) Array.Clear(ids); else ids = new byte[N * N * Height]; var c = new BlockColumn(cx, cz, Height, Seed, Sea, ids); try { (Make ?? Hills)(c); } catch (Exception e) { Log.Error($"Blocks.Make: {e}"); App.Failures++; }
        if (edits.TryGetValue((cx, cz), out var e2)) lock (e2) foreach (var (i, id) in e2) c.ids[i] = id; return c;
    }
    byte Id(int x, int y, int z) => y < 0 ? (byte)255 : y >= Height ? (byte)0 : Column(Down(x), Down(z)) is var c ? c.ids[c.Index(x, y, z)] : (byte)0;
    /// <summary>The block at a place, null for air.</summary>
    public Block? At(Vector3 at) { var (x, y, z) = Whole(at - corner); return Named(Id(x, y, z)); }
    /// <summary>The solid block that a point on its surface belongs to.</summary>
    public Block? Of(Vector3 at)
    {
        const float e = .06f; ReadOnlySpan<Vector3> ways = [new(0, -e, 0), new(0, e, 0), new(-e, 0, 0), new(e, 0, 0), new(0, 0, -e), new(0, 0, e)];
        if (At(at) is { Solid: true } here) return here; foreach (var way in ways) if (At(at + way) is { Solid: true } b) return b; return null;
    }
    /// <summary>The middle of the block that a place lies in.</summary>
    public Vector3 Middle(Vector3 at) { var (x, y, z) = Whole(at - corner); return corner + new Vector3(x + .5f, y + .5f, z + .5f); }
    /// <summary>World height of the top of the highest solid block over a point on the map.</summary>
    public float Top(float x, float z) { var (a, _, b) = Whole(new Vector3(x, 0, z) - corner); var c = Column(Down(a), Down(b)); int i = c.Index(a, 0, b), y = Height - 1; while (y >= 0 && form[c.ids[i + y]] is not (Full_ or Clear)) --y; return corner.Y + y + 1; }
    /// <summary>Put a block there, or take it away with null. It counts at once, and is seen and solid two ticks later.</summary>
    public void Set(Vector3 at, Block? block) { if (block is { id: 0 } || block != null && Named(block.id) != block) throw new ArgumentException($"{block!.Name} is not one of the Kinds of these blocks"); var (x, y, z) = Whole(at - corner); Put(x, y, z, block?.id ?? 0); }
    internal bool Put(int x, int y, int z, byte id)
    {
        if (y < 0 || y >= Height) return false; int cx = Down(x), cz = Down(z); var c = Column(cx, cz); int i = c.Index(x, y, z); byte was = c.ids[i]; if (was == id) return false;
        if (Net.On && !Net.Echo) said.Add((x, y, z, id)); c.ids[i] = id; var e = edits.GetOrAdd((cx, cz), _ => []); lock (e) e[i] = id;
        // A plant cannot stand on nothing
        if (form[id] is not (Full_ or Clear) && y + 1 < Height && form[c.ids[i + 1]] == Plants) Put(x, y + 1, z, 0);
        Touch(cx, cz); int u = x & 31, w = z & 31; if (u == 0) Touch(cx - 1, cz); if (u == 31) Touch(cx + 1, cz); if (w == 0) Touch(cx, cz - 1); if (w == 31) Touch(cx, cz + 1);
        var at = corner + new Vector3(x + .5f, y + .5f, z + .5f); Skylight.Changed(at - Vector3.One, at + Vector3.One); if (id == 0) Fx.Wipe(at); if (id == 0 || form[id] == Wet) Leak(x, y, z);
        Turned?.Invoke(at, Named(was), Named(id)); return true;
    }
    /// <summary>Take the block away. Returns what it was, null when there was none or it never breaks.</summary>
    public Block? Break(Vector3 at) { if (At(at) is not { } b || b.Hard <= 0) return null; Set(at, null); return b; }
    /// <summary>Put a block in front of the side that was hit. False when somebody stands there, or something else is in the way.</summary>
    public bool Place(BlockHit hit, Block block)
    {
        if (At(hit.Before) is { Form: not (BlockForm.Water or BlockForm.Plant) }) return false; var (_, y, _) = Whole(hit.Before - corner); if (y < 0 || y >= Height) return false;
        if (block.Form == BlockForm.Plant && At(hit.Before - Vector3.UnitY) is not { Solid: true }) return false;
        if (block.Solid && Physics.Overlap(Ara.Shape.Box(new(.94f)), hit.Before, null, Layers.All & ~Layers.Only(Layers.World)).Any(b => b.Node != null)) return false;
        Set(hit.Before, block); return true;
    }
    /// <summary>The first block on a line, exactly: what is under the crosshair. Water is looked through.</summary>
    public bool Pick(Vector3 from, Vector3 way, out BlockHit hit, float reach = 6)
    {
        way = way.Unit(); var p = from - corner; var (x, y, z) = Whole(p); int sx = way.X < 0 ? -1 : 1, sy = way.Y < 0 ? -1 : 1, sz = way.Z < 0 ? -1 : 1; Vector3 step = new(1 / MathF.Max(1e-9f, MathF.Abs(way.X)), 1 / MathF.Max(1e-9f, MathF.Abs(way.Y)), 1 / MathF.Max(1e-9f, MathF.Abs(way.Z)));
        float tx = (sx > 0 ? x + 1 - p.X : p.X - x) * step.X, ty = (sy > 0 ? y + 1 - p.Y : p.Y - y) * step.Y, tz = (sz > 0 ? z + 1 - p.Z : p.Z - z) * step.Z, t = 0; int bx = x, by = y, bz = z;
        for (hit = default; t <= reach;)
        {
            if (y >= 0 && y < Height && Named(Id(x, y, z)) is { Form: not BlockForm.Water } b) { hit = new(b, corner + new Vector3(x + .5f, y + .5f, z + .5f), corner + new Vector3(bx + .5f, by + .5f, bz + .5f), from + way * t, t); return true; }
            (bx, by, bz) = (x, y, z); if (tx < ty && tx < tz) { x += sx; t = tx; tx += step.X; } else if (ty < tz) { y += sy; t = ty; ty += step.Y; } else { z += sz; t = tz; tz += step.Z; }
        }
        return false;
    }
    /// <summary>Fill a box from one block to another, both included. null clears it.</summary>
    public void Fill(Vector3 from, Vector3 to, Block? block) { var (x0, y0, z0) = Whole(Vector3.Min(from, to) - corner); var (x1, y1, z1) = Whole(Vector3.Max(from, to) - corner); for (int z = z0; z <= z1; ++z) for (int x = x0; x <= x1; ++x) for (int y = y0; y <= y1; ++y) Put(x, y, z, block?.id ?? 0); }
    /// <summary>Take away every block with its middle in the shape, except what never breaks. Returns how many that were.</summary>
    public int Dig(Form form) => Each(form, b => b is { Hard: > 0 }, null);
    /// <summary>Put blocks wherever nothing stands in the shape. Plants only go on top of something.</summary>
    public int Fill(Form form, Block block) => Each(form, b => b is null or { Form: BlockForm.Water or BlockForm.Plant }, block);
    /// <summary>Turn every block in the shape into another one.</summary>
    public int Paint(Form form, Block block) => Each(form, b => b is { Hard: > 0 }, block);
    int Each(Form form, Func<Block?, bool> which, Block? to)
    {
        int n = 0; var (x0, y0, z0) = Whole(form.Bounds.Min - corner); var (x1, y1, z1) = Whole(form.Bounds.Max - corner);
        for (int z = z0; z <= z1; ++z) for (int x = x0; x <= x1; ++x) for (int y = Math.Max(0, y0); y <= Math.Min(Height - 1, y1); ++y) if (which(Named(Id(x, y, z))) && (to is not { Form: BlockForm.Plant } || this.form[Id(x, y - 1, z)] is Full_ or Clear) && form.Distance(corner + new Vector3(x + .5f, y + .5f, z + .5f)) < 0) { Put(x, y, z, to?.id ?? 0); ++n; }
        return n;
    }

    // ---- for the editor
    internal Texture? Pictures => pictures.made.look;
    internal Rect? Picture(Block b) => b.Material != null || b.Form == BlockForm.Water ? null : new Rect(b.tiles[0] % Block.Across / (float)Block.Across, b.tiles[0] / Block.Across / (float)Block.Across, 1f / Block.Across, 1f / Block.Across);

    // ---- saves, scenes and other machines
    /// <summary>Every block that was broken or placed since the world was made, in few bytes. Put it into your save, and give it back to a world with the same seed and kinds.</summary>
    [Hide] public byte[] Changes
    {
        get
        {
            if (edits.IsEmpty) return waits ?? []; var w = new Wire(4096); w.Count((ulong)edits.Count);
            foreach (var ((x, z), e) in edits) { w.Short(x); w.Short(z); w.Count((ulong)e.Count); int last = 0; foreach (var (i, id) in e.OrderBy(p => p.Key)) { w.Count((ulong)(i - last)); w.Byte(id); last = i; } }
            return Voxels.Tight(w.Data.AsSpan(0, w.At));
        }
        set
        {
            if (!begun) { waits = value; return; } var old = edits.Keys.ToArray(); Take(value); foreach (var (x, z) in old.Union(edits.Keys)) { columns.TryRemove((x, z), out _); for (int i = -1; i <= 1; ++i) { Touch(x + i, z); Touch(x, z + i); } }
            flow.Clear(); Skylight.Changed(new(float.MinValue), new(float.MaxValue)); Together.Replaced(this); for (int i = 0; i < 2; ++i) Step(true); // whoever stands in what was dug must not fall through
        }
    }
    byte[]? waits;
    void Take(byte[] data)
    {
        edits.Clear(); if (data.Length == 0) return; var loose = Voxels.Loose(data); var w = new Wire(loose, 0, loose.Length);
        for (int n = w.Many(); n > 0; --n)
        {
            int x = (short)w.Short(), z = (short)w.Short(); var e = new Dictionary<int, byte>(); int at = 0;
            for (int k = w.Many(); k > 0; --k) { at += (int)w.Count(); byte id = (byte)w.Byte(); if (at >= N * N * Height || id > Kinds.Count) throw new InvalidDataException("not these blocks"); e[at] = id; } edits[(x, z)] = e;
        }
    }
    internal override object? Keep() => begun ? Changes : null;
    internal override void Return(object state) => Changes = (byte[])state;
    /// <summary>The file in Assets that holds what was built in the editor.</summary>
    [Hide] public string? Data { get; set; }
    internal void Store(string scene) { var changes = Changes; if (changes.Length == 0 && Data == null) return; Data ??= Path.ChangeExtension(scene, $".{Node.Name.ToLowerInvariant()}-{Node.Id}.blocks"); File.WriteAllBytes(Assets.Full(Data), changes); }
    // What was changed in this tick travels together
    readonly List<(int x, int y, int z, byte id)> said = [];
    void Say()
    {
        if (said.Count == 0) return; var w = new Wire(); w.Byte(Together.Blocks); w.Count((ulong)said.Count); int px = 0, pz = 0; static ulong Z(int v) => (ulong)(uint)(v << 1 ^ v >> 31);
        foreach (var (x, y, z, id) in said) { w.Count(Z(x - px)); w.Byte(y); w.Count(Z(z - pz)); w.Byte(id); px = x; pz = z; } said.Clear(); Together.Say(this, w.Taken);
    }
    internal void Hear(Wire w)
    {
        static int Z(ulong v) => (int)(v >> 1) ^ -(int)(v & 1); int x = 0, z = 0; for (int n = w.Many(); n > 0; --n) { x += Z(w.Count()); int y = w.Byte(); z += Z(w.Count()); byte id = (byte)w.Byte(); if (id <= Kinds.Count) Put(x, y, z, id); }
    }

    // ---- water runs into what was opened beside it or under it, a little way
    readonly Queue<(int x, int y, int z, int far, long due)> flow = [];
    void Leak(int x, int y, int z, int far = 7)
    {
        if (Net.On && !Net.Decides) return; // the host says where it runs
        bool Is(int a, int b, int c) => form[Id(a, b, c)] == Wet; if (far > 0 && (Is(x, y + 1, z) || Is(x - 1, y, z) || Is(x + 1, y, z) || Is(x, y, z - 1) || Is(x, y, z + 1) || Is(x, y, z)) && flow.Count < 2000) flow.Enqueue((x, y, z, far, Time.Tick + 12));
    }
    void Flow()
    {
        byte wet = Kinds.FirstOrDefault(k => k.Form == BlockForm.Water)?.id ?? 0;
        for (int i = 0; i < 64 && flow.TryPeek(out var f) && f.due <= Time.Tick; ++i)
        {
            flow.Dequeue(); if (form[Id(f.x, f.y, f.z)] is Full_ or Clear) continue; if (form[Id(f.x, f.y, f.z)] != Wet) Put(f.x, f.y, f.z, wet);
            void Next(int x, int y, int z, int far) { if (far > 0 && form[Id(x, y, z)] is Air or Plants && flow.Count < 2000) flow.Enqueue((x, y, z, far, Time.Tick + 12)); }
            if (form[Id(f.x, f.y - 1, f.z)] is Air or Plants) Next(f.x, f.y - 1, f.z, f.far); else { Next(f.x - 1, f.y, f.z, f.far - 1); Next(f.x + 1, f.y, f.z, f.far - 1); Next(f.x, f.y, f.z - 1, f.far - 1); Next(f.x, f.y, f.z + 1, f.far - 1); }
        }
    }

    // ---- which pieces of the world exist. A root is 128 m wide: one coarse piece, 4 finer ones, or up to 16 with every block, or a mix of them
    sealed class Tile { public int level, x, z; public bool ready, stale, shown; public Mesh? mesh; public Shape? shape; public Node? node; public MeshView? view; public Body? body; public List<(Vector3 at, Block of)> lamps = []; }
    readonly Dictionary<(int, int), Dictionary<(int level, int x, int z), Tile>> roots = []; readonly HashSet<(int level, int x, int z)> wanted = [];
    int busy; Vector3 seen = new(float.MaxValue); readonly List<Vector3> eyes = []; readonly List<(int level, int x, int z, float far)> todo = [];
    static (int, int) Root(int level, int x, int z) => (x >> Levels - 1 - level, z >> Levels - 1 - level);
    float Far(int level, int x, int z) { float side = N << level, best = float.MaxValue; foreach (var e in eyes) { float dx = MathF.Max(0, MathF.Max(x * side - e.X, e.X - (x + 1) * side)), dz = MathF.Max(0, MathF.Max(z * side - e.Z, e.Z - (z + 1) * side)); best = MathF.Min(best, MathF.Sqrt(dx * dx + dz * dz)); } return best; }
    void Stream(bool first)
    {
        eyes.Clear(); if (Camera.Seeing) eyes.Add(Camera.Eye.at - corner); else if (World.All<Camera>().FirstOrDefault(c => c.Enabled) is { } soon) eyes.Add(soon.Position - corner); foreach (var n in Around) if (n is { Alive: true }) eyes.Add(n.Position - corner); if (eyes.Count == 0) { if (!first) return; eyes.Add(Vector3.Zero); }
        if ((eyes[0] - seen).LengthSquared() > 36 || first || Time.Tick % 30 == 0 && eyes.Count > 1)
        {
            seen = eyes[0]; wanted.Clear(); todo.Clear(); float big = N << Levels - 1; int r = (int)MathF.Ceiling(Reach / big) + 1; var tops = new HashSet<(int, int)>();
            foreach (var e in eyes) { int x0 = (int)MathF.Floor(e.X / big), z0 = (int)MathF.Floor(e.Z / big); for (int z = -r; z <= r; ++z) for (int x = -r; x <= r; ++x) if (Far(Levels - 1, x0 + x, z0 + z) < Reach) tops.Add((x0 + x, z0 + z)); }
            void Want(int level, int x, int z) { float far = Far(level, x, z); if (level > 0 && far < Full * MathF.Pow(2.2f, level - 1)) { for (int i = 0; i < 4; ++i) Want(level - 1, x * 2 + (i & 1), z * 2 + (i >> 1)); return; } wanted.Add((level, x, z)); }
            foreach (var (x, z) in tops) Want(Levels - 1, x, z);
            foreach (var key in roots.Keys.ToArray()) if (!tops.Contains(key)) { foreach (var t in roots[key].Values) Drop(t); roots.Remove(key); }
            foreach (var w in wanted) { var root = roots.TryGetValue(Root(w.level, w.x, w.z), out var o) ? o : roots[Root(w.level, w.x, w.z)] = []; if (!root.ContainsKey(w)) { root[w] = new() { level = w.level, x = w.x, z = w.z }; todo.Add((w.level, w.x, w.z, 0)); } else if (!root[w].ready) todo.Add((w.level, w.x, w.z, 0)); }
            for (int i = 0; i < todo.Count; ++i) todo[i] = todo[i] with { far = Far(todo[i].level, todo[i].x, todo[i].z) }; todo.Sort((a, b) => b.far.CompareTo(a.far));
            if (first) { todo.RemoveAll(t => t.level > 0 || t.far > Ground); seen = new(float.MaxValue); } // who looks, and from where, is known a moment later
            foreach (var root in roots.Values) Swap(root);
            float keep = Full + 100; foreach (var key in columns.Keys) if (Far(0, key.x, key.z) > keep) columns.TryRemove(key, out _);
        }
        // The nearest first. While the game loads as many as there are, later only as fast as it goes unnoticed
        int most = App.starting || first ? int.MaxValue : Math.Max(2, Environment.ProcessorCount / 3);
        while (todo.Count > 0 && busy < most)
        {
            var (level, x, z, _) = todo[^1]; todo.RemoveAt(todo.Count - 1); if (!wanted.Contains((level, x, z)) || !roots.TryGetValue(Root(level, x, z), out var root) || !root.TryGetValue((level, x, z), out var tile) || tile.ready || !building.Add(tile)) continue;
            Interlocked.Increment(ref busy); Interlocked.Increment(ref Assets.Loading); tile.stale = false; ThreadPool.QueueUserWorkItem(_ => { Made made = default; try { made = Build(level, x, z); } catch (Exception e) { Log.Error($"Blocks: {e}"); } Assets.Arrivals.Enqueue(() => { Interlocked.Decrement(ref Assets.Loading); Interlocked.Decrement(ref busy); Land(tile, made); }); });
        }
        // What one stands on is there from the first moment, and all that one sees when the game begins
        if (first || App.starting) for (int all = 0; ; ) { int left = first ? roots.Values.Sum(r => r.Values.Count(t => !t.ready && t.level == 0 && Far(0, t.x, t.z) <= Ground)) : busy; all = Math.Max(all, left); if (left == 0) break; App.Busy("Making the world", 1 - left / (float)all); Assets.Deliver(5); Thread.Sleep(1); }
    }
    readonly HashSet<Tile> building = [];
    void Land(Tile tile, Made made)
    {
        building.Remove(tile); if (!roots.TryGetValue(Root(tile.level, tile.x, tile.z), out var root) || !root.TryGetValue((tile.level, tile.x, tile.z), out var now) || now != tile) { made.mesh?.Free(); return; }
        Fit(tile, made); tile.ready = true; if (tile.stale) Hurry(tile); Swap(root);
    }
    // Old pieces stay until everything that takes their place is ready
    void Swap(Dictionary<(int level, int x, int z), Tile> root)
    {
        bool old = false, all = true; foreach (var (key, t) in root) if (!wanted.Contains(key)) old = true; else all &= t.ready;
        if (old && !all) return; if (old) foreach (var key in root.Keys.ToArray()) if (!wanted.Contains(key)) { Drop(root[key]); root.Remove(key); }
        foreach (var t in root.Values) if (t.ready && !t.shown) Show(t);
    }
    void Fit(Tile t, Made made) { if (t.shown && t.level == 0 && World.Playing) Nav.Clear(corner + new Vector3(t.x + .5f, 0, t.z + .5f) * N, N / 2 + 1); var last = t.mesh; t.mesh = made.mesh; t.shape = made.shape; t.lamps = made.lamps ?? []; if (t.shown) Show(t); last?.Free(); }
    void Show(Tile t)
    {
        t.shown = true; if (t.mesh == null) { t.node?.Destroy(); t.node = null; t.view = null; t.body = null; return; }
        if (t.node == null)
        {
            t.node = Node.Spawn($"Blocks {t.level} {t.x} {t.z}", new Vector3(t.x, 0, t.z) * (N << t.level)); t.node.Helper = true; t.view = t.node.Add<MeshView>(v => v.Mesh = t.mesh);
            if (t.shape != null) t.body = t.node.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [t.shape]; b.Friction = .8f; });
        }
        else { t.view!.Mesh = t.mesh; if (t.body != null && t.shape != null) t.body.Shapes = [t.shape]; }
    }
    static void Drop(Tile t) { t.node?.Destroy(); t.mesh?.Free(); t.mesh = null; t.node = null; t.ready = t.shown = false; }

    // ---- changes show at the same tick on every machine
    readonly HashSet<Tile> urgent = []; sealed class Batch { public required Task work; public required (Tile tile, Made made)[] made; public long due; } Batch? batch;
    void Touch(int cx, int cz)
    {
        for (int level = 0; level < Levels; ++level) if (roots.TryGetValue(Root(level, cx >> level, cz >> level), out var root) && root.TryGetValue((level, cx >> level, cz >> level), out var t)) { if (t.ready) Hurry(t); else t.stale = true; }
    }
    void Hurry(Tile t) { t.stale = false; urgent.Add(t); }
    void Step(bool now = false)
    {
        if (batch is { } b && (now || (World.Playing ? Time.Tick >= b.due : b.work.IsCompleted)))
        {
            using (new App.Timed("Waiting for blocks")) b.work.Wait(); batch = null; foreach (var (tile, made) in b.made) if (tile.ready) Fit(tile, made); else made.mesh?.Free();
        }
        if (batch != null || urgent.Count == 0) return; var list = urgent.ToArray(); urgent.Clear(); var result = new (Tile, Made)[list.Length];
        batch = new() { made = result, due = Time.Tick + 2 + list.Length / 6, work = Task.Run(() => Parallel.For(0, list.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount - 2) }, i => result[i] = (list[i], Build(list[i].level, list[i].x, list[i].z)))) };
    }

    // ---- light of the blocks that glow: real lamps go to the nearest ones
    readonly List<Light> lamps = []; double shone; const int Lamps = 14;
    void Shine()
    {
        if (App.Clock < shone || !Camera.Seeing) return; shone = App.Clock + .2; var eye = Camera.Eye.at; var near = new List<(float far, Vector3 at, Block of)>();
        foreach (var r in roots.Values) foreach (var t in r.Values) if (t.shown && t.level == 0 && t.lamps.Count > 0) foreach (var (at, of) in t.lamps) { float far = Vector3.DistanceSquared(at + corner, eye); if (far < 70 * 70) near.Add((far, at + corner, of)); }
        near.Sort((a, b) => a.far.CompareTo(b.far)); int n = Math.Min(Lamps, near.Count);
        // One that shines already stays where it is, so that nothing flickers when the order changes
        var free = new List<Light>(); var open = near.GetRange(0, n); foreach (var l in lamps) { int i = open.FindIndex(o => o.at == l.Node.Position); if (i >= 0) open.RemoveAt(i); else free.Add(l); }
        foreach (var (_, at, of) in open)
        {
            Light l; if (free.Count > 0) { l = free[^1]; free.RemoveAt(free.Count - 1); } else { var node = Node.Spawn("Lamp"); node.Helper = true; lamps.Add(l = node.Add<Light>()); }
            l.Node.Position = at; l.Color = of.Color; l.Power = of.Glow * 9; l.Range = 7 + of.Glow * 1.6f; l.Radius = .15f; l.Shadows = of.Form == BlockForm.Plant; l.Enabled = true;
        }
        foreach (var l in free) l.Enabled = false;
    }

    // ---- the dark under the ground, see Skylight
    Func<Vector3, Action<Skylight.Map>?>? hide;
    Action<Skylight.Map>? Hide(Vector3 from)
    {
        var (x0, y0, z0) = Whole(from - corner); var held = new Dictionary<(int, int), BlockColumn>();
        for (int z = Down(z0); z <= Down(z0 + Skylight.W); ++z) for (int x = Down(x0); x <= Down(x0 + Skylight.W); ++x) if (columns.TryGetValue((x, z), out var c) && c.IsValueCreated) held[(x, z)] = c.Value;
        if (held.Count == 0) return null; int height = Height; var form = this.form; var leaves = Kinds.Select(k => k.Form == BlockForm.Leaves).Prepend(false).ToArray();
        return map => Parallel.For(0, Skylight.W, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, mz =>
        {
            bool any = false; int z = z0 + mz;
            for (int mx = 0; mx < Skylight.W; ++mx)
            {
                int x = x0 + mx; if (!held.TryGetValue((Down(x), Down(z)), out var c)) continue; int at = c.Index(x, 0, z), top = height - 1; while (top >= 0 && form[c.ids[at + top]] is not (Full_ or Clear)) --top;
                for (int my = Math.Min(Skylight.H - 1, top - y0); my >= 0; --my)
                {
                    int y = y0 + my, i = (mz * Skylight.H + my) * Skylight.W + mx; byte id = y < 0 ? (byte)255 : c.ids[at + y]; float free = form[id] switch { Full_ => 0, Clear => leaves[id] ? .6f : .95f, _ => 1 };
                    if (free < map.Free[i]) map.Free[i] = free; map.Inner[i] = true; any |= free > .5f && y < top;
                }
            }
            if (any) map.Any = true;
        });
    }

    // ---- from blocks to triangles, on any thread
    readonly record struct Made(Mesh? mesh, Shape? shape, List<(Vector3, Block)>? lamps);
    sealed class Part { public readonly List<Vector3> points = [], normals = []; public readonly List<Vector2> uvs = []; public readonly List<uint> colors = [], index = []; public readonly List<byte> sway = []; public void Clear() { points.Clear(); normals.Clear(); uvs.Clear(); colors.Clear(); index.Clear(); sway.Clear(); } }
    sealed class Desk { public byte[] ids = []; public readonly Dictionary<int, Part> parts = []; public byte[] mask = []; public int high; }
    static readonly ConcurrentBag<Desk> desks = []; static readonly ConcurrentBag<byte[]> spare = [];
    Made Build(int level, int tx, int tz)
    {
        if (!desks.TryTake(out var desk)) desk = new(); const int W = N + 2; int s = 1 << level, h = Height / s, H = h + 2, low = H, high = 0; if (desk.ids.Length < W * W * H) desk.ids = new byte[W * W * H]; var ids = desk.ids; var form = level == 0 ? this.form : far; foreach (var o in desk.parts.Values) o.Clear();
        if (level == 0)
        {
            for (int z = 0; z < W; ++z) for (int x = 0; x < W; ++x)
            {
                int row = (z * W + x) * H; if (x is 0 or N + 1 && z is 0 or N + 1) { ids.AsSpan(row, H).Clear(); continue; } int wx = tx * N + x - 1, wz = tz * N + z - 1; var c = Column(Down(wx), Down(wz)); c.ids.AsSpan(c.Index(wx, 0, wz), h).CopyTo(ids.AsSpan(row + 1)); ids[row] = 255; ids[row + H - 1] = 0;
            }
        }
        else Coarse(ids, level, tx, tz, h);
        // Only between the lowest air and the highest block is there anything to see
        for (int z = 0; z < W; ++z) for (int x = 0; x < W; ++x) { var row = ids.AsSpan((z * W + x) * H + 1, h); int a = 0; while (a < h && form[row[a]] == Full_) ++a; int b = h - 1; while (b >= 0 && row[b] == 0) --b; low = Math.Min(low, a); high = Math.Max(high, b + 1); }
        low = Math.Max(1, low); high = Math.Min(h, high + 1); desk.high = high; var glow = new List<(Vector3, Block)>(); // in padded cells
        Part Of(int key) => desk.parts.TryGetValue(key, out var o) ? o : desk.parts[key] = new();
        if (desk.mask.Length < Math.Max(W * W, W * H)) desk.mask = new byte[Math.Max(W * W, W * H)]; var mask = desk.mask;
        Span<int> off = stackalloc int[] { H, 1, W * H }; Span<float> p = stackalloc float[3]; Span<int> start = stackalloc int[3], end = stackalloc int[3]; start[0] = start[2] = 1; end[0] = end[2] = N; start[1] = low; end[1] = high;
        for (int axis = 0; axis < 3; ++axis) for (int side = -1; side <= 1; side += 2)
        {
            int u = axis == 0 ? 2 : 0, v = axis == 1 ? 2 : 1, across = end[u] - start[u] + 1, up = end[v] - start[v] + 1, next = off[axis] * side; var n = new Vector3(axis == 0 ? side : 0, axis == 1 ? side : 0, axis == 2 ? side : 0); int face = axis != 1 ? 0 : side > 0 ? 1 : 2;
            for (int k = start[axis]; k <= end[axis]; ++k)
            {
                bool any = false;
                for (int j = 0; j < up; ++j)
                {
                    int i = k * off[axis] + (start[v] + j) * off[v] + start[u] * off[u], m = j * across;
                    for (int a = 0; a < across; ++a, i += off[u])
                    {
                        byte id = ids[i], f = form[id], b = ids[i + next], g = form[b];
                        bool show = f switch { Full_ => id != 255 && g != Full_, Clear => g != Full_ && b != id, Wet => axis == 1 && side > 0 && g is not (Wet or Full_), _ => false };
                        mask[m + a] = show ? id : (byte)0; any |= show;
                    }
                }
                if (!any) continue;
                for (int j = 0; j < up; ++j) for (int a = 0; a < across;)
                {
                    byte id = mask[j * across + a]; if (id == 0) { ++a; continue; }
                    bool holes = form[id] == Clear, dressed = own[id] != null; int wide = 1, tall = 1; // the coordinates of a mesh are only exact when none of them is large, so what needs them ends after 8 metres
                    while (!holes && a + wide < across && mask[j * across + a + wide] == id && !(dressed && (start[u] + a + wide - 1) * s % 8 == 0)) ++wide;
                    for (; !holes && j + tall < up && !(dressed && (start[v] + j + tall - 1) * s % 8 == 0); ++tall) { bool same = true; for (int q = 0; q < wide && same; ++q) same = mask[(j + tall) * across + a + q] == id; if (!same) break; }
                    for (int q = 0; q < tall; ++q) mask.AsSpan((j + q) * across + a, wide).Clear();
                    p[axis] = (k - 1 + (side > 0 ? 1 : 0)) * s; p[u] = (start[u] + a - 1) * s; p[v] = (start[v] + j - 1) * s; if (form[id] == Wet) p[1] -= .12f;
                    var at = new Vector3(p[0], p[1], p[2]); Vector3 du = (u == 0 ? Vector3.UnitX : Vector3.UnitZ) * (wide * s), dv = (v == 1 ? Vector3.UnitY : Vector3.UnitZ) * (tall * s); var kind = Kinds[id - 1];
                    var part = Of(dressed ? 16 + id : form[id] == Wet ? 2 : !holes ? 0 : kind.Form == BlockForm.Glass ? 4 : 1); uint first = (uint)part.points.Count, color = Say(kind, level > 0 && kind.Stuff == Stuff.Grass ? 1 : face); // from afar one sees more of the tops of a slope
                    part.points.Add(at); part.points.Add(at + du); part.points.Add(at + du + dv); part.points.Add(at + dv); for (int q = 0; q < 4; ++q) { part.normals.Add(n); part.colors.Add(color); }
                    if (holes && !dressed) Picture(part, kind.tiles[face]); else if (!dressed) for (int q = 0; q < 4; ++q) part.uvs.Add(default); else { float u0 = p[u] % 8, v0 = p[v] % 8; part.uvs.Add(new(u0, v0)); part.uvs.Add(new(u0 + wide * s, v0)); part.uvs.Add(new(u0 + wide * s, v0 + tall * s)); part.uvs.Add(new(u0, v0 + tall * s)); }
                    bool turn = Vector3.Dot(Vector3.Cross(dv, du), n) > 0; ReadOnlySpan<uint> order = turn ? [0, 1, 2, 0, 2, 3] : [0, 2, 1, 0, 3, 2]; foreach (var q in order) part.index.Add(first + q);
                    a += wide;
                }
            }
        }
        if (level == 0) for (int z = 1; z <= N; ++z) for (int x = 1; x <= N; ++x)
        {
            int row = (z * W + x) * H;
            for (int y = low; y <= high; ++y)
            {
                byte id = ids[row + y]; if (id is 0 or 255) continue; var kind = Kinds[id - 1]; if (form[id] == Plants) Cross(Of(3), new(x - 1, y - 1, z - 1), kind, tx * N + x, tz * N + z);
                if (kind.Glow <= 0) continue; var open = Vector3.Zero; int ways = 0; for (int q = 0; q < 6; ++q) { int j = row + y + off[q / 2] * (q % 2 * 2 - 1); if (form[ids[j]] != Full_) { ++ways; open += new Vector3(q / 2 == 0 ? 1 : 0, q / 2 == 1 ? 1 : 0, q / 2 == 2 ? 1 : 0) * (q % 2 * 2 - 1); } }
                if (ways > 0) glow.Add((new Vector3(tx * N + x - .5f, y - .5f, tz * N + z - .5f) + (form[id] == Plants ? new Vector3(0, .25f, 0) : open.Unit(Vector3.UnitY) * .8f), kind));
            }
        }
        Mesh? mesh = null; Shape? shape = null;
        if (level == 0)
        {
            var points = new List<Vector3>(); var index = new List<uint>(); foreach (var (key, o) in desk.parts) if (key is not (2 or 3) && o.index.Count > 0) { uint first = (uint)points.Count; points.AddRange(o.points); foreach (var i in o.index) index.Add(first + i); }
            for (int i = 0; i < points.Count; ++i) points[i] += new Vector3(points[i].X - N / 2, 0, points[i].Z - N / 2) * 1e-4f; // so that no ray slips through between two pieces, see Voxels
            if (index.Count > 0) shape = Ara.Shape.Exact([.. points], [.. index]).Baked();
            for (int i = 1; i <= N; ++i) { Rim(1, i, 0, -1); Rim(N, i, 0, 1); Rim(i, 1, 2, -1); Rim(i, N, 2, 1); }
        }
        // A wall a few blocks deep around a piece, in the ground and never seen, except where the next piece is a coarser one that lies lower
        void Rim(int x, int z, int axis, int side)
        {
            int row = (z * W + x) * H, y = Math.Min(H - 2, desk.high); while (y > 0 && form[desk.ids[row + y]] != Full_) --y; byte id = desk.ids[row + y]; if (y < 4 || id == 255 || own[id] != null) return;
            var o = Of(0); uint first = (uint)o.points.Count, color = Say(Kinds[id - 1], 0); var n = axis == 0 ? new Vector3(side, 0, 0) : new Vector3(0, 0, side); var along = axis == 0 ? Vector3.UnitZ : Vector3.UnitX; var at = new Vector3(x - 1 + (axis == 0 && side > 0 ? 1 : 0), y - 3, z - 1 + (axis == 2 && side > 0 ? 1 : 0));
            o.points.Add(at); o.points.Add(at + along); o.points.Add(at + along + Vector3.UnitY * 3); o.points.Add(at + Vector3.UnitY * 3); for (int q = 0; q < 4; ++q) { o.normals.Add(n); o.colors.Add(color); o.uvs.Add(default); }
            foreach (var q in Vector3.Dot(Vector3.Cross(Vector3.UnitY, along), n) > 0 ? (ReadOnlySpan<uint>)[0, 1, 2, 0, 2, 3] : [0, 2, 1, 0, 3, 2]) o.index.Add(first + q);
        }
        if (desk.parts.Values.Any(o => o.index.Count > 0))
        {
            var b = new MeshBuilder { Detail = false }; foreach (var (key, o) in desk.parts) if (o.index.Count > 0) { b.Part(key switch { 0 => solid, 1 => leaf, 2 => water, 3 => plant, 4 => glass, _ => own[key - 16]! }); b.Take(o.points, o.normals, o.uvs, o.colors, o.index, o.sway.Count > 0 ? o.sway : null); } mesh = b.Create();
        }
        desks.Add(desk); return new(mesh, shape, glow);
    }
    /// <summary>The four corners of one picture, from the bottom left on.</summary>
    static void Picture(Part p, int tile) { float a = (tile % Block.Across + .008f) / Block.Across, b = (tile % Block.Across + .992f) / Block.Across, top = (tile / Block.Across + .008f) / Block.Across, low = (tile / Block.Across + .992f) / Block.Across; p.uvs.Add(new(a, low)); p.uvs.Add(new(b, low)); p.uvs.Add(new(b, top)); p.uvs.Add(new(a, top)); }
    static uint Say(Block k, int face) { static uint B(float v) => (uint)(Maths.Clamp01(v) * 255 + .5f); return k.tiles[face] | (k.Mixed ? 0xff00u : 0) | B(k.Metal) << 16 | B(k.Roughness) << 24; }
    static void Cross(Part p, Vector3 at, Block kind, int wx, int wz)
    {
        uint hash = (uint)(wx * 374761393 + wz * 668265263); hash = (hash ^ hash >> 13) * 1274126177; bool grows = kind.Glow == 0; float jx = grows ? ((hash >> 4 & 255) / 255f - .5f) * .4f : 0, jz = grows ? ((hash >> 12 & 255) / 255f - .5f) * .4f : 0; uint color = Say(kind, 0); var middle = at + new Vector3(.5f + jx, 0, .5f + jz);
        for (int i = 0; i < 2; ++i)
        {
            var along = i == 0 ? new Vector3(.46f, 0, .46f) : new Vector3(.46f, 0, -.46f); var n = Vector3.Cross(Vector3.UnitY, along).Unit(); uint first = (uint)p.points.Count;
            p.points.Add(middle - along); p.points.Add(middle + along); p.points.Add(middle + along + Vector3.UnitY); p.points.Add(middle - along + Vector3.UnitY);
            for (int q = 0; q < 4; ++q) { p.normals.Add(n); p.colors.Add(color); p.sway.Add(q > 1 && grows ? (byte)255 : (byte)0); } Picture(p, kind.tiles[0]); foreach (var q in (ReadOnlySpan<uint>)[0, 1, 2, 0, 2, 3]) p.index.Add(first + q);
        }
    }
    // Far away 2, 4 or 8 blocks become one: what most of them are, and the highest kind of it. Caves are left out, nobody sees into them from there.
    void Coarse(byte[] ids, int level, int tx, int tz, int h)
    {
        const int W = N + 2; int s = 1 << level, H = h + 2, deep = 12 / s + 1, cells = s * s * s; var near = new BlockColumn[s * s]; var mine = new List<byte[]>();
        for (int z = 0; z < s; ++z) for (int x = 0; x < s; ++x) if (columns.TryGetValue((tx * s + x, tz * s + z), out var c) && c.IsValueCreated) near[z * s + x] = c.Value; else mine.Add((near[z * s + x] = Grown(tx * s + x, tz * s + z)).ids); // made only for this look at it
        for (int z = 1; z <= N; ++z) for (int x = 1; x <= N; ++x)
        {
            int row = (z * W + x) * H, bx = (x - 1) * s, bz = (z - 1) * s, top = -1; byte rock = 255; var c = near[(bz >> 5) * s + (bx >> 5)]; ids[row] = 255; ids[row + H - 1] = 0;
            for (int y = h - 1; y >= 0; --y)
            {
                byte found = 0, wet = 0, leaf = 0; int full = 0, leaves = 0, trunks = 0;
                if (top >= 0 && top - y > deep) { ids[row + 1 + y] = rock; continue; }
                for (int b = s - 1; b >= 0; --b) for (int q = 0; q < s * s; ++q) { byte id = c.ids[(((bz & 31) + q / s) * N + (bx & 31) + q % s) * Height + y * s + b], f = far[id]; if (id == Block.Trunk.id) ++trunks; else if (form[id] == Clear) { ++leaves; leaf = id; } else if (f == Full_) { if (full++ == 0) found = id; } else if (f == Wet) wet = id; }
                // A crown stays a crown, and where there is no room for its trunk any more it reaches down to the ground
                if (full * 5 < cells * 2) found = leaves * (level == 3 ? 10 : 4) >= cells ? leaf : trunks == 0 ? wet : level == 1 && trunks > 1 ? Block.Trunk.id : form[ids[row + 2 + y]] == Clear ? ids[row + 2 + y] : wet; ids[row + 1 + y] = found; if (form[found] == Full_ && found != Block.Trunk.id) { if (top < 0) top = y; rock = found; }
            }
        }
        foreach (var used in mine) spare.Add(used);
        // The neighbours are taken to be as high as this one is, less a little, so that no gap opens where their pieces are finer or coarser
        for (int i = 1; i <= N; ++i) { Skirt(i, 0, i, 1); Skirt(i, N + 1, i, N); Skirt(0, i, 1, i); Skirt(N + 1, i, N, i); } foreach (var (x, z) in ((int, int)[])[(0, 0), (N + 1, 0), (0, N + 1), (N + 1, N + 1)]) ids.AsSpan((z * W + x) * H, H).Clear();
        void Skirt(int x, int z, int ix, int iz)
        {
            int to = (z * W + x) * H, from = (iz * W + ix) * H, y = h; while (y > 0 && (form[ids[from + y]] != Full_ || ids[from + y] == Block.Trunk.id)) --y;
            y = Math.Max(1, y - 3); ids.AsSpan(to, y).Fill(255); ids.AsSpan(to + y, H - y).Clear(); for (; y <= h; ++y) if (form[ids[from + y]] == Wet) ids[to + y] = ids[from + y];
        }
    }

    // ---- the usual world
    /// <summary>Hills, beaches, lakes, snow on the heights, caves, ores and trees. Call it from your own Make when you only want to add to it.</summary>
    public static void Hills(BlockColumn c)
    {
        int seed = c.Seed; const int R = N + 2; Span<int> wide = stackalloc int[R * R], ground = stackalloc int[N * N]; for (int z = 0; z < R; ++z) for (int x = 0; x < R; ++x) wide[z * R + x] = Land(c.X + x - 1, c.Z + z - 1, c);
        for (int z = 0; z < c.Size; ++z) for (int x = 0; x < c.Size; ++x)
        {
            int wx = c.X + x, wz = c.Z + z, at = (z + 1) * R + x + 1, y = ground[z * N + x] = wide[at], steep = Math.Abs(wide[at + 1] - wide[at - 1]) + Math.Abs(wide[at + R] - wide[at - R]); bool beach = y <= c.Sea + 1, snow = y > c.Sea + 40 && y > c.Sea + 44 + (int)(Noise.At(wx / 9f, wz / 9f, seed + 5) * 5); int soil = steep > 5 ? 0 : 3 + (int)(Noise.At(wx / 5f, wz / 5f, seed + 6) * 1.4f);
            c.Fill(wx, wz, 0, 1, Block.Bedrock); c.Fill(wx, wz, 1, y - soil, Block.Stone); c.Fill(wx, wz, y - soil, y, beach ? Block.Sand : Block.Dirt); if (soil > 0) c.Set(wx, y - 1, wz, beach ? Block.Sand : snow ? Block.Snow : Block.Grass); c.Fill(wx, wz, y, c.Sea, Block.Water);
        }
        Caverns(c, ground); Seams(c);
        // Trees stand where a number for every 7 by 7 blocks says so. Those of the neighbours reach into this column.
        for (int b = (int)MathF.Floor((c.Z - 4) / 7f); b * 7 < c.Z + c.Size + 4; ++b) for (int a = (int)MathF.Floor((c.X - 4) / 7f); a * 7 < c.X + c.Size + 4; ++a)
        {
            uint h = Hash(a, b, seed); int x = a * 7 + (int)(h & 3) + 1, z = b * 7 + (int)(h >> 2 & 3) + 1; if ((h >> 8 & 255) / 255f > Maths.Smooth(-.15f, .3f, Noise.Fbm(x / 70f, z / 70f, 2, .5f, seed + 8)) * .85f + .03f) continue;
            int y = Land(x, z, c); if (y <= c.Sea + 1 || y > c.Sea + 46 || MathF.Abs(Land(x + 2, z, c) - Land(x - 2, z, c)) > 4 || Hollow(x, y - 1, z, seed, y)) continue; Tree(c, x, y, z, h);
        }
        for (int z = 0; z < c.Size; ++z) for (int x = 0; x < c.Size; ++x)
        {
            int wx = c.X + x, wz = c.Z + z, y = ground[z * c.Size + x]; if (y <= c.Sea + 1 || y > c.Sea + 42 || y >= c.Height || !c.Empty(wx, y, wz) || c.ids[c.Index(wx, y - 1, wz)] != Block.Grass.id) continue;
            uint h = Hash(wx, wz, seed + 9); float lush = Noise.At(wx / 11f, wz / 11f, seed + 10); if ((h & 255) / 255f < .16f + lush * .3f) c.Set(wx, y, wz, (h >> 8 & 31) == 0 ? Block.Poppy : (h >> 8 & 31) == 1 ? Block.Bluebell : Block.TallGrass);
        }
    }
    static uint Hash(int x, int z, int seed) { uint h = (uint)(x * 374761393 + z * 668265263 + seed * 1274126177); h = (h ^ h >> 13) * 1274126177; return h ^ h >> 16; }
    /// <summary>Height of the ground of the usual world over a point, before caves.</summary>
    static int Land(int x, int z, BlockColumn c)
    {
        int seed = c.Seed; float wide = Noise.Fbm(x / 340f, z / 340f, 3, .5f, seed), hills = Noise.Fbm(x / 85f, z / 85f, 4, .5f, seed + 1), high = Maths.Smooth(.05f, .45f, wide), ridge = Noise.Ridged(x / 190f, z / 190f, 4, seed + 2);
        return Math.Clamp((int)(c.Sea + 5 + wide * 26 + hills * (7 + high * 14) + high * ridge * 34), 4, c.Height - 12);
    }
    static bool Hollow(int x, int y, int z, int seed, int ground)
    {
        var p = new Vector3(x, y * 1.5f, z); float a = Noise.At(p / 27, seed + 20), b = Noise.At(p / 27 + new Vector3(41), seed + 21), hall = Noise.At(p / 48, seed + 22); float roof = Maths.Smooth(ground - 1, ground - 9, y);
        return a * a + b * b < .0085f * (.45f + roof * .8f) || hall > .47f - roof * .06f && roof > .6f;
    }
    static void Caverns(BlockColumn c, Span<int> ground)
    {
        // Asked at every fourth block and blended, which is smooth enough and many times faster
        const int step = 4; int side = c.Size / step + 1, high = c.Height / step + 1; var a = new float[side * side * high]; var hall = new float[side * side * high]; int top = 0; foreach (var g in ground) top = Math.Max(top, g);
        for (int z = 0; z < side; ++z) for (int x = 0; x < side; ++x) for (int y = 0; y < high && y * step < top + step; ++y)
        {
            var p = new Vector3(c.X + x * step, y * step * 1.5f, c.Z + z * step); float u = Noise.At(p / 27, c.Seed + 20), v = Noise.At(p / 27 + new Vector3(41), c.Seed + 21); int i = (z * side + x) * high + y; a[i] = u * u + v * v; hall[i] = Noise.At(p / 48, c.Seed + 22);
        }
        Span<float> tube = stackalloc float[high], room = stackalloc float[high];
        for (int z = 0; z < c.Size; ++z) for (int x = 0; x < c.Size; ++x)
        {
            int g = ground[z * c.Size + x], i = (z / step * side + x / step) * high, j = i + side * high, wx = c.X + x, wz = c.Z + z, end = g <= c.Sea + 1 ? g - 6 : g; float fx = x % step / (float)step, fz = z % step / (float)step;
            for (int k = 0; k < high && k * step < end + step; ++k) { tube[k] = Maths.Lerp(Maths.Lerp(a[i + k], a[i + k + high], fx), Maths.Lerp(a[j + k], a[j + k + high], fx), fz); room[k] = Maths.Lerp(Maths.Lerp(hall[i + k], hall[i + k + high], fx), Maths.Lerp(hall[j + k], hall[j + k + high], fx), fz); }
            for (int y = 3; y < end; ++y)
            {
                int k = y / step; float fy = y % step / (float)step, roof = y < g - 9 ? 1 : Maths.Smooth(g - 1, g - 9, y); if (Maths.Lerp(tube[k], tube[k + 1], fy) < .0085f * (.45f + roof * .8f) || roof > .6f && Maths.Lerp(room[k], room[k + 1], fy) > .47f - roof * .06f) c.Set(wx, y, wz, null);
            }
        }
    }
    static void Seams(BlockColumn c)
    {
        var rng = new Rng(Hash(c.cx, c.cz, c.Seed + 30)); void Lay(Block ore, int times, int low, int high, int size) { for (int i = 0; i < times; ++i) { var p = new Vector3(rng.Range(0, 32), rng.Range(low, high), rng.Range(0, 32)); for (int k = 0; k < size; ++k) { int x = c.X + (int)p.X, y = (int)p.Y, z = c.Z + (int)p.Z; if ((uint)(x - c.X) < 32 && (uint)(z - c.Z) < 32 && y > 1 && y < c.Height && c.ids[c.Index(x, y, z)] == Block.Stone.id) c.Set(x, y, z, ore); p += rng.Direction * 1.1f; } } }
        Lay(Block.Gravel, 5, 5, c.Sea + 20, 40); Lay(Block.Coal, 14, 5, c.Sea + 30, 16); Lay(Block.Iron, 10, 4, c.Sea, 11); Lay(Block.Gold, 4, 3, c.Sea / 2, 9); Lay(Block.Crystal, 3, 3, c.Sea * 2 / 3, 8);
    }
    static void Tree(BlockColumn c, int x, int y, int z, uint h)
    {
        if (x < c.X - 4 || z < c.Z - 4 || x > c.X + c.Size + 4 || z > c.Z + c.Size + 4) return; int tall = 5 + (int)(h >> 16 & 3); bool pine = y > c.Sea + 24; if (pine) tall += 4;
        void Leaf(int a, int b, int d, Block leaf) { if (c.Empty(a, b, d)) c.Set(a, b, d, leaf); }
        if (pine) for (int i = 3; i <= tall + 1; ++i) { float r = (tall + 1.6f - i) * .36f * (i % 2 == 0 ? 1 : .72f); if (i < tall) r = MathF.Max(r, 1); for (int b = -3; b <= 3; ++b) for (int a = -3; a <= 3; ++a) if (a * a + b * b <= r * r + .3f) Leaf(x + a, y + i, z + b, Block.Needles); }
        else for (int d = -3; d <= 3; ++d) for (int b = -3; b <= 3; ++b) for (int a = -3; a <= 3; ++a) { float r = new Vector3(a, d * 1.25f, b).Length() + ((Hash(x + a * 7 + d, z + b * 5, 3) & 255) / 255f - .5f) * .9f; if (r < 2.9f) Leaf(x + a, y + tall + d, z + b, Block.Leaves); }
        c.Fill(x, z, y, y + tall, Block.Trunk);
    }
}

public static partial class World
{
    /// <summary>An endless world of blocks from a seed. make replaces how it looks: it gets one column of 32 by 32 blocks at a time, on many threads.</summary>
    public static Blocks Blocks(int seed = 1, Action<BlockColumn>? make = null, params Block[] more) => Spawn("Blocks").Add<Blocks>(b => { b.Seed = seed; b.Make = make; if (more.Length > 0) b.Kinds = [.. Block.Usual, .. more]; }).Ready();
}
