namespace Ara;

public sealed partial class Terrain
{
    /// <summary>Metres between the points of dug ground, rounded so that they fit into Cell. Smaller shows finer edges and costs more.</summary>
    [Section("Digging"), Range(.2f, 2)] public float Grain { get; set; } = .5f;
    /// <summary>Metres of soil over the rock. It lies thinner on slopes.</summary>
    [Range(0, 20)] public float SoilDepth { get; set; } = 2;
    /// <summary>What else runs through the ground in veins, for digging: coal, copper, crystal. The first three are seen on the walls.</summary>
    public List<Earth> Ores { get; set; } = [];

    /// <summary>Halls and tunnels that follow from a seed. Give them to the land before you dig in it.</summary>
    [Section("Digging")] public Caves? Caves { get; set { field = value; if (started) Hollow(); } }
    // Caves are how the land was made, so they do not count as changes
    void Hollow()
    {
        if (Caves == null) return; using var clock = new App.Timed("Caves"); var soils = Soils; float half = Size / 2;
        foreach (var (form, fill) in Caves.Plan(this)) soils.Change(fill ? Voxels.Do.Fill : Voxels.Do.Dig, form.Moved(-Position), fill ? 2 : 0);
        foreach (var c in soils.chunks.Values) c.changed = false; soils.natural = soils.Kept; soils.Step(true);
    }

    // The grid of points that were dug or filled, and the points of the heights around which the land is drawn by it instead of by a tile.
    Digs? earth; bool[]? gaps; readonly HashSet<(int, int)> holed = [];
    Digs Soils
    {
        get
        {
            if (earth == null)
            {
                _ = Heights; int fine = Math.Max(1, (int)MathF.Round(Cell / MathF.Max(.05f, Grain)));
                earth = new(this, fine) { Cell = Cell / fine, Origin = new(-Size / 2, 0, -Size / 2), Ores = Ores }; Material ??= new() { Surface = "Terrain", Roughness = 1 }; Material.VertexColors = true;
                for (int i = 0; i < Math.Min(3, Ores.Count); ++i) Material.With(5 + i, Ores[i].Color.Linear with { W = Ores[i].Metal > 0 ? -Ores[i].Metal : Ores[i].Glow });
            }
            return earth;
        }
    }
    void Undig() { earth?.Clear(); earth = null; gaps = null; holed.Clear(); }

    /// <summary>Take a ball of ground away. Returns what came out of it.</summary>
    public Haul Dig(Vector3 at, float radius) => Dig(Form.Ball(at, radius));
    /// <summary>Take ground away: a shaft, a tunnel, a cellar. Overhangs, arches and caves stay up. It counts at once and is seen and solid two ticks later.</summary>
    public Haul Dig(Form form) => Change(Voxels.Do.Dig, form, 0);
    /// <summary>Put a ball of ground there.</summary>
    public Haul Fill(Vector3 at, float radius, Earth? of = null) => Fill(Form.Ball(at, radius), of);
    /// <summary>Put ground there: a dam, a ramp, a bridge. It is soil unless you name one of the Ores or Earth.Rock.</summary>
    public Haul Fill(Form form, Earth? of = null) => Change(Voxels.Do.Fill, form, Soils.Number(of));
    /// <summary>Round off edges and steps in dug ground.</summary>
    public void Soften(Vector3 at, float radius, float strength = .5f) => Change(Voxels.Do.Soften, Form.Ball(at, radius), 0, strength);
    /// <summary>Turn the ground in a shape into another kind.</summary>
    public void Paint(Form form, Earth of) => Change(Voxels.Do.Paint, form, Soils.Number(of));
    Haul Change(Voxels.Do what, Form form, int kind, float strength = 1) { if (what == Voxels.Do.Dig) Fx.Wipe(form); return Soils.Change(what, form.Moved(-Position), kind, strength, this); }
    internal void Hear(int op, Wire w) => Soils.Hear(op, w);
    /// <summary>Everything that was dug, filled and painted in the ground since the land was made, in few bytes. Put it into your save, and give it back to the same land.</summary>
    [Hide] public byte[] Changes { get => earth?.Pack() ?? []; set { if (!started) { waits = value; return; } if (earth == null && value.Length == 0) return; Soils.Unpack(value, true); Soils.Step(true); Together.Replaced(this); } }
    byte[]? waits; object? waiting;

    /// <summary>True in the ground, false in the air and in what was dug.</summary>
    public bool Solid(Vector3 at) => earth == null ? at.Y < Untouched(at.X, at.Z) : earth.At(at - Position) < 0;
    /// <summary>How deep a point lies below the land as it was before anybody dug, in metres.</summary>
    public float Depth(Vector3 at) => Untouched(at.X, at.Z) - at.Y;
    /// <summary>What the ground is made of at a point.</summary>
    public Earth KindAt(Vector3 at) => Soils.Named(Soils.Kind(at - Position));
    /// <summary>What was laid bare or put there, null where the land is as it was.</summary>
    internal Earth? KindBelow(Vector3 at) => earth == null || Depth(at) < .2f && earth.Touched(at - Position) == 0 ? null : KindAt(at - Vector3.UnitY * .1f);
    internal bool Reaches(Bounds b) { var p = Position; float h = Size / 2; if (b.Max.X < p.X - h || b.Min.X > p.X + h || b.Max.Z < p.Z - h || b.Min.Z > p.Z + h) return false; var c = b.Center; return b.Min.Y < MathF.Max(Untouched(c.X, c.Z), Height(c.X, c.Z)) + b.Radius * 2; }
    /// <summary>True where the surface was opened by digging or filling.</summary>
    public bool Dug(float x, float z)
    {
        if (gaps == null) return false; var p = Position; int i = (int)MathF.Floor((x - p.X) / Cell + Cells * .5f), j = (int)MathF.Floor((z - p.Z) / Cell + Cells * .5f);
        return i >= 0 && j >= 0 && i < Cells && j < Cells && Gone(i, j);
    }

    /// <summary>True when what grew there has lost its ground, or some of the ground as far around as its roots reach.</summary>
    internal bool Uprooted(float x, float z, float roots)
    {
        if (gaps == null) return false;
        bool Moved(float x, float z) => Dug(x, z) && MathF.Abs(Top(x, z) - Untouched(x, z)) > .12f;
        if (Moved(x, z)) return true; if (roots == 0) return false;
        for (int i = 0; i < 6; ++i) { var (s, c) = MathF.SinCos(i * MathF.PI / 3); if (Moved(x + c * roots, z + s * roots)) return true; }
        return false;
    }

    bool Gone(int x, int z) { var g = gaps!; int k = z * Side + x; return g[k] || g[k + 1] || g[k + Side] || g[k + Side + 1]; }
    // The highest ground over a point where the surface was opened
    float Top(float x, float z)
    {
        var e = earth!; var p = Position; float start = Untouched(x, z) - p.Y, cell = e.Cell; int cx = (int)MathF.Floor((x - p.X + Size / 2) / (cell * Voxels.N)), cz = (int)MathF.Floor((z - p.Z + Size / 2) / (cell * Voxels.N));
        float y = start + cell; int high = (int)MathF.Floor(y / (cell * Voxels.N)); while (e.chunks.TryGetValue((cx, high, cz), out var c) && c.at != null) y = ++high * cell * Voxels.N;
        float before = e.At(new Vector3(x - p.X, y, z - p.Z));
        for (int i = 0; i < 2000; ++i)
        {
            float next = y - cell, d = e.At(new Vector3(x - p.X, next, z - p.Z)); if (d < 0) return p.Y + (before <= 0 ? y : y - cell * before / (before - d));
            before = d; y = next;
        }
        return p.Y + y;
    }
    // Somebody changed the heights under ground that is drawn from the points
    void Moved(int x0, int x1, int z0, int z1)
    {
        for (int z = Math.Max(0, z0 - 1); z <= Math.Min(Cells, z1 + 1); ++z) for (int x = Math.Max(0, x0 - 1); x <= Math.Min(Cells, x1 + 1); ++x) if (gaps![z * Side + x]) earth!.Around(x, z);
    }

    sealed class Digs(Terrain land, int fine) : Voxels
    {
        protected override Node Parent => land.Node;
        protected override Material? Look => land.Material;
        // Where the surface was opened: since the last batch began, and in the batch that is being made
        (float x0, float z0, float x1, float z1)? opened, landing;
        protected override void Began() { land.holed.Clear(); landing = opened; opened = null; }
        protected override void Landed()
        {
            if (landing is not { } a) return; landing = null; var p = land.Position; float cell = Cell; var low = new Vector2(p.X + Origin.X + a.x0 * cell, p.Z + Origin.Z + a.z0 * cell); var high = new Vector2(p.X + Origin.X + a.x1 * cell, p.Z + Origin.Z + a.z1 * cell);
            if (App.Editing && !World.Playing) land.replant = App.Clock + .4; // undo closes holes as well
            else foreach (var s in World.All<Scatter>()) s.Thin(land, low, high);
        }
        internal void Dress() { foreach (var c in chunks.Values) if (c.view != null) c.view.Material = land.Material; }
        // The same two triangles that a tile draws
        float Height(int x, int z)
        {
            x = Math.Clamp(x, 0, land.Cells * fine); z = Math.Clamp(z, 0, land.Cells * fine); int i = Math.Min(x / fine, land.Cells - 1), j = Math.Min(z / fine, land.Cells - 1), side = land.Side, k = j * side + i; float a = x / (float)fine - i, b = z / (float)fine - j; var h = land.heights;
            return a > b ? h[k] + (h[k + 1] - h[k]) * a + (h[k + side + 1] - h[k + 1]) * b : h[k] + (h[k + side + 1] - h[k + side]) * a + (h[k + side] - h[k]) * b;
        }
        protected override void Column(int x, int y, int z, Span<float> into) { float h = Height(x, z); for (int i = 0; i < into.Length; ++i) into[i] = (y + i) * Cell - h; }
        protected override bool Inside(int x, int z) => x >= fine && z >= fine && x <= (land.Cells - 1) * fine && z <= (land.Cells - 1) * fine;
        protected override bool Open(int x, int z) { if (land.gaps == null || x < 0 || z < 0) return false; int i = x / fine, j = z / fine; return i < land.Cells && j < land.Cells && land.Gone(i, j); }
        protected override Vector3 Smooth(int x, int z)
        {
            x = Math.Clamp(x, 0, land.Cells * fine); z = Math.Clamp(z, 0, land.Cells * fine); int i = Math.Min(x / fine, land.Cells - 1), j = Math.Min(z / fine, land.Cells - 1); float a = x / (float)fine - i, b = z / (float)fine - j;
            var n = land.Slant(i, j); if (a == 0 && b == 0) return n; var c = land.Slant(i + 1, j + 1);
            return (a > b ? n * (1 - a) + land.Slant(i + 1, j) * (a - b) + c * b : n * (1 - b) + land.Slant(i, j + 1) * (b - a) + c * a).Unit(Vector3.UnitY);
        }
        protected override Vector2 Uv(Vector3 at) => new(at.X / land.Size + .5f, at.Z / land.Size + .5f);
        protected override float SoilAt(Vector3 at, Vector3 up)
        {
            float e = land.Cell, x = at.X, z = at.Z; var p = land.Position; float slope = new Vector2(land.Untouched(p.X + x - e, p.Z + z) - land.Untouched(p.X + x + e, p.Z + z), land.Untouched(p.X + x, p.Z + z - e) - land.Untouched(p.X + x, p.Z + z + e)).Length() / (2 * e);
            return land.SoilDepth * (1 + Noise.At(x / 9, z / 9, 5) * .5f) * Maths.Smooth(.9f, .4f, slope);
        }
        protected override void Changed(int x, int low, int high, int z)
        {
            float min = float.MaxValue, max = float.MinValue; for (int b = -2; b <= 2; ++b) for (int a = -2; a <= 2; ++a) { float h = Height(x + a, z + b); min = MathF.Min(min, h); max = MathF.Max(max, h); }
            if (high * Cell < min - Cell * 2.5f || low * Cell > max + Cell * 2.5f) return;
            opened = opened is { } o ? (MathF.Min(o.x0, x), MathF.Min(o.z0, z), MathF.Max(o.x1, x), MathF.Max(o.z1, z)) : (x, z, x, z);
            var gaps = land.gaps ??= new bool[land.Side * land.Side];
            for (int j = Down(z - 1); j <= -Down(-z - 1); ++j) for (int i = Down(x - 1); i <= -Down(-x - 1); ++i) { ref bool g = ref gaps[j * land.Side + i]; if (!g) { g = true; Around(i, j); } }
        }
        int Down(int v) => (int)MathF.Floor(v / (float)fine);
        /// <summary>The four squares around a point of the heights are drawn here from now on.</summary>
        internal void Around(int x, int z)
        {
            float min = float.MaxValue, max = float.MinValue;
            for (int b = -1; b <= 1; ++b) for (int a = -1; a <= 1; ++a) { float h = land.Sample(x + a, z + b); min = MathF.Min(min, h); max = MathF.Max(max, h); }
            Mark((x - 1) * fine, (x + 1) * fine - 1, (int)MathF.Floor(min / Cell) - 1, (int)MathF.Ceiling(max / Cell) + 1, (z - 1) * fine, (z + 1) * fine - 1);
            for (int j = (z - 1) / Tile; j <= z / Tile; ++j) for (int i = (x - 1) / Tile; i <= x / Tile; ++i) if (i < land.Cells / Tile && j < land.Cells / Tile && land.holed.Add((i, j))) Tiles(i, j);
        }
        void Tiles(int x, int z) => also.Add(() => { var made = land.MeshOf(x, z); var shape = land.ShapeOf(x, z).Baked(); return () => land.Put((x, z), made, shape); });
    }
}
