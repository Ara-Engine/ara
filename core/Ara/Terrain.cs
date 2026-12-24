using System.IO.Compression;
using System.Runtime.InteropServices;
namespace Ara;

/// <summary>A landscape from a grid of heights, drawn in tiles that simplify with distance and solid everywhere.
/// Make it with a function, a height image or the editor's brushes, then level roads into it and ask it for heights.</summary>
[Menu("World", "mountain")]
public sealed partial class Terrain : Component
{
    const int Tile = 64;
    /// <summary>Metres along each side.</summary>
    public float Size { get; set { if (value == field) return; var (h, p) = Bare(); field = value; Remake(h, p); } } = 512;
    /// <summary>Squares along each side, a multiple of 64. Size / Cells is the size of the smallest hill it can hold.</summary>
    public int Cells { get; set { int n = Math.Max(Tile, (value + Tile / 2) / Tile * Tile); if (n == field) return; var (h, p) = Bare(); int side = Side; field = n; Remake(Stretched(h, side, Side), p); } } = 256;
    /// <summary>The Terrain surface chooses rock, grass, sand and snow from slope and height.</summary>
    public Material? Material { get; set { field = value; Changed(); } }
    /// <summary>File in Assets that keeps the heights and the paint.</summary>
    public string? Data { get; set; }
    [Hide] public float Cell => Size / Cells;
    /// <summary>The terrain under everything. Null when the scene has none.</summary>
    public static Terrain? Main { get; private set; }
    protected internal override bool InEditor => true;

    int PaintSide => Math.Clamp(Cells, 1024, 2048);
    float[] heights = [];
    uint[]? paint;
    Texture? painted;
    int Side => Cells + 1;
    readonly Dictionary<(int, int), (MeshView view, Body body)> tiles = [];
    readonly HashSet<(int, int)> dirty = [];
    bool paintDirty;

    // Another size or grid keeps the hills and the paint
    void Remake(float[] h, uint[]? p)
    {
        heights = h; paint = p == null ? null : Stretched(p, (int)MathF.Sqrt(p.Length), PaintSide); painted?.Free(); painted = null; paintDirty = paint != null;
        foreach (var t in tiles.Values) t.view.Node.Destroy(); tiles.Clear(); Undig();
        foreach (var c in cuts) Do(c);
        if (started) All();
    }
    static T[] Stretched<T>(T[] old, int side, int wanted)
    {
        if (old.Length == 0 || side == wanted) return old;
        var all = new T[wanted * wanted]; float k = (side - 1f) / (wanted - 1);
        if (old is float[] h && all is float[] to)
            Parallel.For(0, wanted, z => { for (int x = 0; x < wanted; ++x) { float u = x * k, v = z * k; int i = Math.Min((int)u, side - 2), j = Math.Min((int)v, side - 2), n = j * side + i; to[z * wanted + x] = Maths.Lerp(Maths.Lerp(h[n], h[n + 1], u - i), Maths.Lerp(h[n + side], h[n + side + 1], u - i), v - j); } });
        else for (int z = 0; z < wanted; ++z) for (int x = 0; x < wanted; ++x) all[z * wanted + x] = old[(int)(z * k + .5f) * side + (int)(x * k + .5f)];
        return all;
    }
    float[] Heights { get { if (heights.Length != Side * Side) { heights = new float[Side * Side]; } return heights; } }
    void All() { for (int z = 0; z < Cells / Tile; ++z) for (int x = 0; x < Cells / Tile; ++x) dirty.Add((x, z)); }

    public override void Start()
    {
        Main = this;
        Material ??= new() { Surface = "Terrain", Roughness = 1 };
        if (Data != null && heights.Length == 0 && Assets.Exists(Data)) Load(Assets.Full(Data));
        All();
        Rebuild(); Hollow(); if (waiting != null) { Soils.Return(((Dictionary<(int, int, int), (short[]?, byte[]?, bool)>)waiting)); waiting = null; } else if (waits is { Length: > 0 }) Soils.Unpack(waits, true); waits = null; earth?.Step(true); Together.Here(this);
    }
    public override void Tick() => earth?.Step();
    protected override void Apply() { foreach (var t in tiles.Values) t.view.Material = Material; earth?.Dress(); if (painted != null) Material?.Bind(0, painted); }
    double replant; // when grass and trees grow again on what was shaped in the editor
    public override void Frame()
    {
        // In the editor a lake or road that was moved is made again where it comes to rest.
        if (App.Editing && !World.Playing && (dirty.Count > 0 || paintDirty)) replant = App.Clock + .4;
        if (replant > 0 && App.Clock > replant) { replant = 0; foreach (var s in World.All<Scatter>().ToArray()) if (s.running) s.Regrow(); }
        foreach (var c in cuts) { var at = c.Owner.Node.Matrix; if (at == c.Last && at != c.Place) { c.Place = at; c.Owner.Touched(); } c.Last = at; }
        Rebuild(); if (earth != null) { if (!World.Playing) earth.Step(); Skylight.Frame(); }
    }
    public override void Stop() { earth?.Clear(); if (Main == this) Main = World.All<Terrain>().FirstOrDefault(t => t != this); foreach (var t in tiles.Values) t.view.Node.Destroy(); tiles.Clear(); painted?.Free(); painted = null; paintDirty = paint != null; }

    // ---- ask
    /// <summary>World height of the ground at a point on the map.</summary>
    public float Height(float x, float z) => gaps != null && Dug(x, z) ? Top(x, z) : Untouched(x, z);
    internal float Untouched(float x, float z)
    {
        var h = Heights; var p = Position;
        float u = Math.Clamp((x - p.X) / Cell + Cells * .5f, 0, Cells - .001f), v = Math.Clamp((z - p.Z) / Cell + Cells * .5f, 0, Cells - .001f);
        int i = (int)u, j = (int)v; float a = u - i, b = v - j;
        int k = j * Side + i;
        // The same two triangles that are drawn and collided with
        float r = a > b ? h[k] + (h[k + 1] - h[k]) * a + (h[k + Side + 1] - h[k + 1]) * b : h[k] + (h[k + Side + 1] - h[k + Side]) * a + (h[k + Side] - h[k]) * b;
        return p.Y + r;
    }
    public Vector3 On(float x, float z, float above = 0) => new(x, Height(x, z) + above, z);
    /// <summary>The land under a point of the interface, such as Ui.Mouse: where to build, where to send units. Whatever stands on the land does not matter.</summary>
    public bool Pick(Vector2 screen, out Vector3 point) { var (from, way) = Camera.Ray(screen); return Pick(from, way, out point); }
    /// <summary>Where a ray meets the land.</summary>
    public bool Pick(Vector3 from, Vector3 way, out Vector3 point, float far = 5000)
    {
        way = way.Unit(-Vector3.UnitY); float step = Cell * .75f, before = 0; bool above = false;
        for (float t = 0; t < far; t += step)
        {
            var p = from + way * t; if (!Covers(p.X, p.Z)) { above = false; before = t; continue; }
            float over = p.Y - Height(p.X, p.Z);
            if (over > 0) { above = true; before = t; step = MathF.Max(Cell * .75f, over * .25f); continue; }
            if (!above) { before = t; continue; } // comes from below
            float a = before, b = t; for (int i = 0; i < 18; ++i) { float m = (a + b) / 2; p = from + way * m; if (p.Y > Height(p.X, p.Z)) a = m; else b = m; }
            p = from + way * b; point = On(p.X, p.Z); return true;
        }
        point = default; return false;
    }
    public Vector3 Normal(float x, float z)
    {
        float e = Cell;
        return Vector3.Normalize(new(Height(x - e, z) - Height(x + e, z), 2 * e, Height(x, z - e) - Height(x, z + e)));
    }
    public bool Covers(float x, float z) { var p = Position; return MathF.Abs(x - p.X) <= Size / 2 && MathF.Abs(z - p.Z) <= Size / 2; }

    // ---- shape
    /// <summary>Set every height with a function of world x and z, in metres.</summary>
    public Terrain Shape(Func<float, float, float> height)
    {
        var h = Heights; var p = node?.Position ?? default; int side = Side; float cell = Cell, half = Size / 2;
        Parallel.For(0, side, z => { for (int x = 0; x < side; ++x) h[z * side + x] = height(p.X - half + x * cell, p.Z - half + z * cell); });
        All();
        return this;
    }
    /// <summary>Change heights inside a circle: edit gets the current height, the distance from the centre in 0..1 and the point.</summary>
    public void Edit(Vector3 at, float radius, Func<float, float, Vector2, float> edit)
    {
        var h = Heights; var p = Position; float cell = Cell, half = Size / 2;
        int x0 = Math.Max(0, (int)((at.X - radius - p.X + half) / cell)), x1 = Math.Min(Cells, (int)((at.X + radius - p.X + half) / cell) + 1);
        int z0 = Math.Max(0, (int)((at.Z - radius - p.Z + half) / cell)), z1 = Math.Min(Cells, (int)((at.Z + radius - p.Z + half) / cell) + 1);
        if (x1 < x0 || z1 < z0) return;
        for (int z = z0; z <= z1; ++z) for (int x = x0; x <= x1; ++x)
        {
            var w = new Vector2(p.X - half + x * cell, p.Z - half + z * cell);
            float d = Vector2.Distance(w, at.XZ()) / radius;
            if (d < 1) h[z * Side + x] = edit(h[z * Side + x], d, w);
        }
        Touch(x0, x1, z0, z1);
    }
    void Touch(int x0, int x1, int z0, int z1)
    {
        edited = true; if (gaps != null) Moved(x0, x1, z0, z1);
        for (int z = Math.Max(0, (z0 - 1) / Tile); z <= Math.Min(Cells / Tile - 1, (z1 + 1) / Tile); ++z)
            for (int x = Math.Max(0, (x0 - 1) / Tile); x <= Math.Min(Cells / Tile - 1, (x1 + 1) / Tile); ++x) dirty.Add((x, z));
    }
    public void Raise(Vector3 at, float radius, float metres) => Edit(at, radius, (h, d, _) => h + metres * Maths.Smooth(1, 0, d));
    public void Flatten(Vector3 at, float radius, float strength = 1) { float y = at.Y - Position.Y; Edit(at, radius, (h, d, _) => Maths.Lerp(h, y, strength * Maths.Smooth(1, .55f, d))); }
    public void Smooth(Vector3 at, float radius, float strength = .5f)
    {
        var old = (float[])Heights.Clone(); float half = Size / 2; var p = Position;
        Edit(at, radius, (h, d, w) =>
        {
            int x = Math.Clamp((int)MathF.Round((w.X - p.X + half) / Cell), 1, Cells - 1), z = Math.Clamp((int)MathF.Round((w.Y - p.Z + half) / Cell), 1, Cells - 1), k = z * Side + x;
            return Maths.Lerp(h, (old[k - 1] + old[k + 1] + old[k - Side] + old[k + Side]) / 4, strength * Maths.Smooth(1, 0, d));
        });
    }
    // The grid points within reach of a path: how far from it, and which piece of it is nearest.
    Dictionary<int, (float distance, int piece, float along, Vector2 at)> Near(IReadOnlyList<Vector3> path, float reach)
    {
        var p = Position; float cell = Cell, half = Size / 2; var near = new Dictionary<int, (float distance, int, float, Vector2)>();
        for (int i = 0; i + 1 < path.Count; ++i)
        {
            Vector2 a = path[i].XZ(), b = path[i + 1].XZ(), ab = b - a;
            int x0 = Math.Max(0, (int)((MathF.Min(a.X, b.X) - reach - p.X + half) / cell)), x1 = Math.Min(Cells, (int)((MathF.Max(a.X, b.X) + reach - p.X + half) / cell) + 1);
            int z0 = Math.Max(0, (int)((MathF.Min(a.Y, b.Y) - reach - p.Z + half) / cell)), z1 = Math.Min(Cells, (int)((MathF.Max(a.Y, b.Y) + reach - p.Z + half) / cell) + 1);
            if (x1 < x0 || z1 < z0) continue;
            for (int z = z0; z <= z1; ++z) for (int x = x0; x <= x1; ++x)
            {
                var w = new Vector2(p.X - half + x * cell, p.Z - half + z * cell);
                float t = Maths.Clamp01(Vector2.Dot(w - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f)), d = Vector2.Distance(w, a + ab * t);
                if (d <= reach && (!near.TryGetValue(z * Side + x, out var old) || d < old.distance)) near[z * Side + x] = (d, i, t, w);
            }
            Touch(x0, x1, z0, z1);
        }
        return near;
    }
    /// <summary>Raise or lower the land along a path. Your function gets a point of the ground and its distance from the path, and returns metres to add.</summary>
    public void Shape(IReadOnlyList<Vector3> path, float reach, Func<Vector3, float, float> change)
    {
        var h = Heights; float y = Position.Y;
        foreach (var (k, (d, _, _, w)) in Near(path, reach)) h[k] += change(new(w.X, y + h[k], w.Y), d);
    }
    /// <summary>Cut and fill along a path so a road or river lies level across, blending into the hills beside it. For a road that leans into
    /// its bends, fall says for each point how much the ground drops per metre to the right.</summary>
    public void Level(IReadOnlyList<Vector3> path, float width, float blend = 8, float depth = 0, IReadOnlyList<float>? fall = null)
    {
        var h = Heights; float reach = width / 2 + blend;
        foreach (var (k, (d, i, t, w)) in Near(path, reach))
        {
            float y = Maths.Lerp(path[i].Y, path[i + 1].Y, t);
            if (fall != null) { Vector2 a = path[i].XZ(), ab = path[i + 1].XZ() - a; y -= Math.Clamp(Vector2.Dot(w - a, new Vector2(ab.Y, -ab.X)) / MathF.Max(ab.Length(), 1e-4f), -width / 2, width / 2) * Maths.Lerp(fall[i], fall[i + 1], t); }
            h[k] = Maths.Lerp(y - Position.Y - depth, h[k], Maths.Smooth(width / 2, reach, d));
        }
    }

    /// <summary>Let rain carve the land: gullies, sharp ridges and soft valley floors. About a second for a thousand squares a side; Save the result when a world is large.</summary>
    public Terrain Erode(float amount = 1, int seed = 1) { Erosion.Run(Heights, Side, Cell, amount, (ulong)seed); edited = true; All(); return this; }

    /// <summary>What a foot meets at a point, also in a cave and on ground that was dug.</summary>
    public Stuff Stuff(Vector3 at)
    {
        if (earth == null) return Stuff(at.X, at.Z); float depth = Depth(at) + .12f; if (depth < .3f && (depth > -.2f || !Dug(at.X, at.Z)) && earth.Touched(at - Position) == 0) return Stuff(at.X, at.Z);
        return KindAt(at - Vector3.UnitY * .12f).Stuff;
    }
    /// <summary>What a foot meets there, by the same rules as the Terrain surface.</summary>
    public Stuff Stuff(float x, float z)
    {
        var m = Material; var rule = m?[0] ?? default; float y = Height(x, z), slope = 1 - Normal(x, z).Y; var c = Cover(x, z);
        if (slope > (rule.X > 0 ? rule.X : .22f) + .06f || c.B > .5f) return Ara.Stuff.Stone;
        if (rule.Z != 0 && y > rule.Z + slope * 170 || World.Weather.Snow > .35f) return Ara.Stuff.Snow; // high up, or fallen everywhere
        if (rule.Y != 0 && y < rule.Y) return Ara.Stuff.Sand;
        return c.R > .5f && c.G < .5f ? Ara.Stuff.Gravel : Ara.Stuff.Grass;
    }

    // ---- paint
    uint[] Pixels { get { if (paint == null) { paint = new uint[PaintSide * PaintSide]; Array.Fill(paint, 0xff000000); } return paint; } } // alpha is how dry it is
    /// <summary>Cover for a circle: red is path, green is grass, blue is rock. Black gives the choice back to the surface.</summary>
    public void Paint(Vector3 at, float radius, Color cover, float strength = 1) => PaintPath([at, at], radius * 2, cover, strength);
    /// <summary>Cover inside a circle, chosen point by point: your function gets world x and z and returns the cover and how strongly it goes on.</summary>
    public void Paint(Vector3 at, float radius, Func<Vector2, (Color cover, float strength)> choose)
    {
        var px = Pixels; var p = Position; float cell = Size / PaintSide, half = Size / 2; int last = PaintSide - 1;
        int x0 = Math.Max(0, (int)((at.X - radius - p.X + half) / cell)), x1 = Math.Min(last, (int)((at.X + radius - p.X + half) / cell)), z0 = Math.Max(0, (int)((at.Z - radius - p.Z + half) / cell)), z1 = Math.Min(last, (int)((at.Z + radius - p.Z + half) / cell));
        for (int z = z0; z <= z1; ++z) for (int x = x0; x <= x1; ++x)
        {
            var w = new Vector2(p.X - half + (x + .5f) * cell, p.Z - half + (z + .5f) * cell); if (Vector2.DistanceSquared(w, at.XZ()) > radius * radius) continue;
            var (cover, strength) = choose(w); if (strength <= 0) continue;
            ref uint c = ref px[z * PaintSide + x]; c = Color.Mix(new((c & 255) / 255f, (c >> 8 & 255) / 255f, (c >> 16 & 255) / 255f, (c >> 24) / 255f), cover, MathF.Min(1, strength)).Bytes;
        }
        if (x1 >= x0 && z1 >= z0) paintDirty = edited = true;
    }
    /// <summary>Cover along a path. Its edge is soft over a quarter of the width.</summary>
    public void PaintPath(IReadOnlyList<Vector3> path, float width, Color cover, float strength = 1)
    {
        var px = Pixels; var p = Position; float scale = PaintSide / Size, half = Size / 2, r = MathF.Max(.7f, width / 2 * scale), soft = MathF.Max(1, r * .5f), reach = r + soft / 2;
        // Every point once, by its distance from the whole path: overlapping strokes would eat the soft edge.
        var near = new Dictionary<int, float>(); int last = PaintSide - 1;
        for (int i = 0; i + 1 < path.Count; ++i)
        {
            Vector2 a = (path[i].XZ() - p.XZ() + new Vector2(half)) * scale, ab = (path[i + 1].XZ() - p.XZ() + new Vector2(half)) * scale - a, b = a + ab; float length = MathF.Max(ab.LengthSquared(), 1e-6f);
            for (int z = Math.Max(0, (int)(MathF.Min(a.Y, b.Y) - reach)); z <= Math.Min(last, (int)(MathF.Max(a.Y, b.Y) + reach)); ++z) for (int x = Math.Max(0, (int)(MathF.Min(a.X, b.X) - reach)); x <= Math.Min(last, (int)(MathF.Max(a.X, b.X) + reach)); ++x)
            {
                var w = new Vector2(x + .5f, z + .5f); float d = Vector2.Distance(w, a + ab * Maths.Clamp01(Vector2.Dot(w - a, ab) / length));
                if (d < reach && (!near.TryGetValue(z * PaintSide + x, out float old) || d < old)) near[z * PaintSide + x] = d;
            }
        }
        foreach (var (at, d) in near)
        {
            ref uint c = ref px[at]; var now = new Color((c & 255) / 255f, (c >> 8 & 255) / 255f, (c >> 16 & 255) / 255f, (c >> 24) / 255f);
            c = Color.Mix(now, cover, strength * Maths.Clamp01((reach - d) / soft)).Bytes;
        }
        if (near.Count > 0) paintDirty = edited = true;
    }
    /// <summary>What was painted at a point: red path, green grass, blue rock.</summary>
    public Color Cover(float x, float z)
    {
        if (paint == null) return Color.Clear;
        var p = Position; int i = (int)((x - p.X + Size / 2) / Size * PaintSide), j = (int)((z - p.Z + Size / 2) / Size * PaintSide);
        if (i < 0 || j < 0 || i >= PaintSide || j >= PaintSide) return Color.Clear;
        uint c = paint[j * PaintSide + i];
        return new((c & 255) / 255f, (c >> 8 & 255) / 255f, (c >> 16 & 255) / 255f);
    }

    // ---- what lakes, rivers and roads do to it
    sealed class Cut { public required Component Owner; public Matrix4x4 Place, Last; public Action Work = () => { }; public (int at, float old, float now)[] Land = []; public (int at, uint old, uint now)[] Cover = []; }
    readonly List<Cut> cuts = [];
    /// <summary>A lake, river or road shapes the land with this. The editor remembers what each one did, so that one that moves or goes takes it back,
    /// except where somebody worked on the land since. Null takes it back for good.</summary>
    internal void Carve(Component owner, Action? work)
    {
        if (!App.Editing || World.Playing) { work?.Invoke(); return; }
        int from = cuts.FindIndex(c => c.Owner == owner); if (from < 0) { if (work == null) return; from = cuts.Count; cuts.Add(new() { Owner = owner }); }
        bool was = edited; var h = Heights; var p = Pixels;
        for (int i = cuts.Count - 1; i >= from; --i)
        {
            foreach (var (at, _, now) in cuts[i].Land) if (at < h.Length && h[at] == now) Touch(at % Side, at % Side, at / Side, at / Side);
            Undo(cuts[i].Land, h); Undo(cuts[i].Cover, p); paintDirty = true;
        }
        if (work == null) cuts.RemoveAt(from); else { cuts[from].Work = work; cuts[from].Place = cuts[from].Last = owner.Node.Matrix; }
        for (int i = from; i < cuts.Count; ++i) Do(cuts[i]);
        edited = was;
    }
    void Do(Cut c)
    {
        var h = (float[])Heights.Clone(); var p = (uint[])Pixels.Clone(); c.Work();
        c.Land = Differ(h, Heights); c.Cover = Differ(p, Pixels);
    }
    static (int, T, T)[] Differ<T>(T[] before, T[] after) where T : IEquatable<T>
    {
        var all = new List<(int, T, T)>(); for (int i = 0; i < before.Length; ++i) if (!before[i].Equals(after[i])) all.Add((i, before[i], after[i]));
        return [.. all];
    }
    static void Undo<T>((int at, T old, T now)[] changes, T[] all) where T : IEquatable<T> { foreach (var (at, old, now) in changes) if (at < all.Length && all[at].Equals(now)) all[at] = old; }
    // A copy without the work of lakes, rivers and roads: they do it again when the scene starts.
    (float[] heights, uint[]? paint) Bare()
    {
        var h = (float[])heights.Clone(); var p = (uint[]?)paint?.Clone();
        for (int i = cuts.Count - 1; i >= 0; --i) { Undo(cuts[i].Land, h); if (p != null) Undo(cuts[i].Cover, p); }
        return (h, p);
    }

    // ---- build
    void Rebuild()
    {
        if (paintDirty)
        {
            paintDirty = false;
            if (painted == null) { painted = Texture.Create(PaintSide, PaintSide, Pixels, false); Material?.Bind(0, painted); } else painted.Update(Pixels);
        }
        if (dirty.Count == 0) return;
        var work = dirty.ToArray(); dirty.Clear();
        var made = new Mesh[work.Length]; var shapes = new Shape[work.Length];
        _ = Heights;
        for (int from = 0; from < work.Length; from += 64) // in parts, so that a loading screen keeps moving
        {
            App.Busy("Shaping the land", from / (float)work.Length);
            Parallel.For(from, Math.Min(work.Length, from + 64), i => { made[i] = MeshOf(work[i].Item1, work[i].Item2); shapes[i] = ShapeOf(work[i].Item1, work[i].Item2); });
        }
        for (int i = 0; i < work.Length; ++i)
        {
            var (x, z) = work[i];
            if (tiles.ContainsKey(work[i])) { Put(work[i], made[i], shapes[i]); continue; }
            var n = Node.Spawn($"Tile {x} {z}", new((x + .5f) * Tile * Cell - Size / 2, 0, (z + .5f) * Tile * Cell - Size / 2));
            n.Helper = true;
            int k = i;
            tiles[work[i]] = (n.Add<MeshView>(v => { v.Mesh = made[k]; v.Material = Material; }), n.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [shapes[k]]; b.Friction = .8f; }));
        }
    }
    void Put((int, int) tile, Mesh made, Shape shape) { if (!tiles.TryGetValue(tile, out var t)) return; t.view.Mesh?.Free(); t.view.Mesh = made; t.body.Shapes = [shape]; }
    float Sample(int x, int z) => heights[Math.Clamp(z, 0, Cells) * Side + Math.Clamp(x, 0, Cells)];
    // Over nine points, or sharp ridges across the grid look like a saw
    Vector3 Slant(int gx, int gz)
    {
        float a = Sample(gx - 1, gz - 1), c = Sample(gx + 1, gz - 1), g = Sample(gx - 1, gz + 1), i = Sample(gx + 1, gz + 1);
        return Vector3.Normalize(new(a + 2 * Sample(gx - 1, gz) + g - c - 2 * Sample(gx + 1, gz) - i, 8 * Cell, a + 2 * Sample(gx, gz - 1) + c - g - 2 * Sample(gx, gz + 1) - i));
    }
    Mesh MeshOf(int tx, int tz)
    {
        var b = new MeshBuilder { Borders = true };
        float cell = Cell, half = Tile * cell / 2;
        for (int z = 0; z <= Tile; ++z) for (int x = 0; x <= Tile; ++x)
        {
            int gx = tx * Tile + x, gz = tz * Tile + z;
            b.Vertex(new(x * cell - half, Sample(gx, gz), z * cell - half), Slant(gx, gz), new(gx / (float)Cells, gz / (float)Cells));
        }
        for (int z = 0; z < Tile; ++z) for (int x = 0; x < Tile; ++x)
        {
            if (gaps != null && Gone(tx * Tile + x, tz * Tile + z)) continue;
            int k = z * (Tile + 1) + x;
            b.Triangle(k, k + 1, k + Tile + 2).Triangle(k, k + Tile + 2, k + Tile + 1);
        }
        return b.Create();
    }
    Shape ShapeOf(int tx, int tz)
    {
        const int side = Tile + 4; // the physics library wants a multiple of four, so the last rows are holes
        var p = new Vector3[side * side];
        for (int z = 0; z < side; ++z) for (int x = 0; x < side; ++x) p[z * side + x].Y = x <= Tile && z <= Tile && !(gaps != null && gaps[Math.Min(Cells, tz * Tile + z) * Side + Math.Min(Cells, tx * Tile + x)]) ? Sample(tx * Tile + x, tz * Tile + z) : -1e9f;
        float half = Tile * Cell / 2;
        return Ara.Shape.Heights(p, side, Cell).At(new(-half, 0, -half));
    }

    // ---- files
    bool edited;
    internal override object Keep() { _ = Heights; var (h, p) = Bare(); return (h, p, edited, earth?.Kept); }
    internal override void Return(object state)
    {
        (heights, paint, edited, var dug) = ((float[], uint[]?, bool, Dictionary<(int, int, int), (short[]?, byte[]?, bool)>?))state;
        heights = (float[])heights.Clone(); paint = (uint[]?)paint?.Clone(); paintDirty = paint != null || painted != null;
        bool was = edited; foreach (var c in cuts) Do(c); edited = was;
        if (!started) waiting = dug; else { if (dug != null || earth != null) Soils.Return(dug ?? Soils.natural); All(); Rebuild(); }
    }
    /// <summary>Save edits beside the scene file.</summary>
    internal void Store(string scene) { if (edited || Data == null || earth != null) Save(Data ?? Path.ChangeExtension(scene, $".{Node.Name.ToLowerInvariant()}.land")); }
    /// <summary>Shape and erode, or read what an earlier start made of the same function.</summary>
    internal void Carved(Func<float, float, float> height, float amount)
    {
        // The 1 counts up when erosion itself changes.
        ulong key = 14695981039346656037; void Mix(float v) => key = (key ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211;
        Mix(1); Mix(Size); Mix(Cells); Mix(amount); for (int i = 0; i < 4096; ++i) Mix(height((i % 64 / 63f - .5f) * Size, (i / 64 / 63f - .5f) * Size));
        var file = App.Kept($"land-{key:x16}.land");
        if (File.Exists(file)) try { Load(file); return; } catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or IndexOutOfRangeException or ArgumentException) { Log.Warn($"{file} is damaged and will be made again"); }
        Shape(height); Erode(amount);
        Save(file); Load(file); Data = ""; // read back, because it is rounded in the file and every start should have the same land
    }
    /// <summary>Write heights and paint to a file in Assets and remember it.</summary>
    public void Save(string path)
    {
        Data = path; edited = false; _ = Heights; var (h, cover) = cuts.Count == 0 ? (heights, paint) : Bare();
        Directory.CreateDirectory(Path.GetDirectoryName(Assets.Full(path))!);
        using var z = new BrotliStream(File.Create(Assets.Full(path)), CompressionLevel.Fastest);
        using var w = new BinaryWriter(z);
        w.Write(Cells);
        // Differences along each row compress to a fraction of the raw heights.
        for (int j = 0; j < Side; ++j) { int last = 0; for (int i = 0; i < Side; ++i) { int v = (int)MathF.Round(h[j * Side + i] * 256); w.Write7BitEncodedInt((v - last) << 1 ^ (v - last) >> 31); last = v; } }
        w.Write(cover != null);
        if (cover != null) w.Write(MemoryMarshal.AsBytes(cover.AsSpan()));
        w.Write(Changes);
    }
    void Load(string full)
    {
        var all = new MemoryStream(); using (var z = new BrotliStream(File.OpenRead(full), CompressionMode.Decompress)) z.CopyTo(all, 1 << 20);
        var data = all.GetBuffer().AsSpan(0, (int)all.Length); int at = 4; // read from memory: there are millions of heights
        int cells = BitConverter.ToInt32(data);
        if (cells != Cells) Cells = cells;
        var h = Heights;
        for (int j = 0; j < Side; ++j)
        {
            int last = 0;
            for (int i = 0; i < Side; ++i)
            {
                int v = 0, shift = 0; byte part;
                do { part = data[at++]; v |= (part & 127) << shift; shift += 7; } while (part > 127);
                last += v >>> 1 ^ -(v & 1); h[j * Side + i] = last / 256f;
            }
        }
        if (data[at++] != 0) { var paint = MemoryMarshal.AsBytes(Pixels.AsSpan()); data.Slice(at, paint.Length).CopyTo(paint); at += paint.Length; paintDirty = true; }
        if (at < data.Length) waits = data[at..].ToArray();
    }
}
