namespace Ara;

/// <summary>
/// Water that moves by itself: it pours, splashes, runs downhill, fills what it runs into and carries things away. It lives in a box, whose floor has its middle at the node, and sees everything solid in there:
/// what stands still, what moves and who walks through. Level fills the box at the start, Pour adds more, a Spout pours all the time and Drain lets it out.
/// Other liquids are a matter of Color, Loss, Thick and Glow: see Liquid.Lava and its neighbours. The card does the work, so 100,000 drops cost little. For a sea, a lake or a river that only has to look like one, use those.
/// </summary>
[Menu("World", "droplet")]
public sealed unsafe class Liquid : Component
{
    /// <summary>Metres of the box it lives in: across, up and along.</summary>
    public Vector3 Size { get; set; } = new(8, 3, 8);
    /// <summary>Metres of one cell of its grid. Half the cell gives finer splashes and eight times the drops for the same water.</summary>
    [Range(.03f, .5f)] public float Cell { get; set; } = .12f;
    /// <summary>How many drops there are at most. A cell holds eight, and when there would be more, the oldest vanish. 0 for as many as the box holds, up to 400,000.</summary>
    public int Drops { get; set; }
    /// <summary>Metres of liquid in the box at the start.</summary>
    public float Level { get; set; }
    /// <summary>Runs out at the sides of the box and is gone. Otherwise the box has walls of glass.</summary>
    public bool Open { get; set; }
    /// <summary>What comes back out of deep liquid, as seen on a grey day.</summary>
    public Color Color { get; set { field = value; Changed(); } } = new(.02f, .055f, .06f);
    /// <summary>How fast red, green and blue get lost in it, per metre. Clear water takes red first.</summary>
    public Vector3 Loss { get; set { field = value; Changed(); } } = new(.55f, .16f, .13f);
    /// <summary>0 runs like water, .5 like oil, 1 like honey.</summary>
    [Range(0, 1)] public float Thick { get; set { field = value; Changed(); } }
    /// <summary>Shines by itself, for lava and slime.</summary>
    public float Glow { get; set { field = value; Changed(); } }
    /// <summary>How white it gets where it is torn and thrown.</summary>
    [Range(0, 2)] public float Foam { get; set { field = value; Changed(); } } = 1;
    /// <summary>How dark a skin it gets where it lies still in the open, as lava does.</summary>
    [Range(0, 1)] public float Crust { get; set { field = value; Changed(); } }
    /// <summary>Lifts and carries whatever dynamic body lies in it. Those with a Floats see to it themselves.</summary>
    public bool Lifts { get; set; } = true;

    internal static readonly List<Liquid> All = [];
    uint id; Vector3 origin; int nx, ny, nz, key; Vector4[] columns = []; ushort[] away = []; bool known; float owed; Rng rng = new(5); int age, room; bool told;
    readonly List<Vector4> drains = []; readonly List<AraDrop> coming = []; readonly List<AraBlocker> blasts = [];
    const int MostSolids = 64;

    /// <summary>Make it slow and glowing, with a skin that cracks.</summary>
    public Liquid Lava() { Color = new(1, .52f, .13f); Loss = new(150, 200, 260); Thick = .75f; Glow = 7; Foam = 0; Crust = 1; return this; }
    /// <summary>Make it black and lazy.</summary>
    public Liquid Oil() { Color = new(.004f, .003f, .002f); Loss = new(90, 110, 150); Thick = .35f; Foam = 0; return this; }
    /// <summary>Make it green and thick, with a glow.</summary>
    public Liquid Slime() { Color = new(.12f, .75f, .06f); Loss = new(9, 1.2f, 12); Thick = .6f; Glow = .5f; Foam = .1f; return this; }
    /// <summary>Make it red.</summary>
    public Liquid Blood() { Color = new(.16f, .004f, .004f); Loss = new(24, 260, 260); Thick = .3f; Foam = .1f; return this; }
    /// <summary>Make it brown and heavy.</summary>
    public Liquid Mud() { Color = new(.09f, .055f, .03f); Loss = new(160, 200, 260); Thick = .55f; Foam = .15f; return this; }

    public override void Start()
    {
        All.Add(this); origin = Position - new Vector3(Size.X / 2, 0, Size.Z / 2); float cell = Cell; int Cells(float metres) => Math.Max(8, (int)MathF.Ceiling(metres / cell - .01f));
        for (; Cells(Size.X) > 256 || Cells(Size.Y) > 256 || Cells(Size.Z) > 256 || (long)Cells(Size.X) * Cells(Size.Y) * Cells(Size.Z) > 6_000_000; cell *= 1.1f) { }
        if (cell > Cell * 1.05f) Log.Warn($"{Node.Path}: a box of {Size.X:0.#} x {Size.Y:0.#} x {Size.Z:0.#} m is too large for cells of {Cell:0.##} m, so they are {cell:0.##} m. Make the box smaller, or Cell larger");
        Cell = cell; var set = Set(); set.nx = Cells(Size.X); set.ny = Cells(Size.Y); set.nz = Cells(Size.Z);
        room = set.room = Drops > 0 ? Math.Clamp(Drops, 1000, 2_000_000) : (int)Math.Min(400_000, 8L * set.nx * set.ny * set.nz); id = Native.ara_pool_create(&set); int x, y, z; Native.ara_pool_size(id, &x, &y, &z); (nx, ny, nz) = (x, y, z); columns = new Vector4[nx * nz];
    }
    public override void Stop() { All.Remove(this); Native.ara_pool_remove(id); id = 0; }
    protected override void Apply() { if (id == 0) return; var set = Set(); Native.ara_pool_set(id, &set); }
    public override void Guide() => Sketch.Box(new(0, Size.Y / 2, 0), Size, System.Numerics.Matrix4x4.CreateTranslation(Position), new(.3f, .8f, 1));
    AraPool Set() => new() { origin = origin, cell = Cell, room = room, gravity = Physics.Gravity, thick = Thick, color = Color.Linear, loss = Loss, glow = Glow, foam = Foam, crust = Crust, flags = Open ? 1u : 0 };

    /// <summary>The top and the bottom of the liquid over a place, and which way it runs there in m/s. Nothing where it is dry.</summary>
    public (float height, float bottom, Vector3 flow)? At(float x, float z)
    {
        if (!known) return null;
        int i = (int)MathF.Floor((x - origin.X) / Cell), k = (int)MathF.Floor((z - origin.Z) / Cell); if (i < 0 || k < 0 || i >= nx || k >= nz) return null;
        // The mean of the wet ones around it, for one cell alone jumps about. Under something that floats, those beside it tell
        var sum = Vector4.Zero; int n = 0, dry = 0; float own = columns[k * nx + i].X;
        for (int r = 1; r <= (own < 0 ? 16 : 1) && n + dry < 4; ++r)
        {
            sum = Vector4.Zero; n = dry = 0;
            for (int b = Math.Max(0, k - r); b <= Math.Min(nz - 1, k + r); ++b) for (int a = Math.Max(0, i - r); a <= Math.Min(nx - 1, i + r); ++a) if (columns[b * nx + a] is { X: >= 0 } c) if (c.X > 0) { sum += c; ++n; } else ++dry;
        }
        if (n == 0 || own <= 0 && n < dry + 1) return null;
        sum *= Cell / n; return (origin.Y + sum.X, origin.Y + sum.Y, new(sum.Z, 0, sum.W));
    }
    internal bool Holds(Vector3 p) => new Bounds(origin, origin + new Vector3(nx, ny, nz) * Cell).Contains(p);
    /// <summary>Litres in the box.</summary>
    public float Litres => LitresIn(new(origin, origin + new Vector3(nx, ny, nz) * Cell));
    /// <summary>Litres in a part of the box, in world space: whether a bucket is full, how much ran into the cellar. What only falls through counts for as long as it is there.</summary>
    public float LitresIn(Bounds part) => known ? Native.ara_pool_litres(id, part.Min, part.Max) : 0;

    /// <summary>Pour some litres at once. They leave the place with this speed in m/s, from a ball of this radius.</summary>
    public void Pour(Vector3 at, float litres, Vector3 speed = default, float radius = .1f)
    {
        float each = Cell * Cell * Cell / 8 * 1000; owed += litres; int n = (int)(owed / each); owed -= n * each;
        for (int i = 0; i < n; ++i) coming.Add(new() { at = at + rng.InSphere * radius - speed * (rng.Value * Time.Step), speed = speed + rng.InSphere * (speed.Length() * .04f), life = .5f });
    }
    /// <summary>Fill a part of the box, wherever nothing stands.</summary>
    public void Fill(Bounds part)
    {
        Look(); float half = Cell / 2;
        for (int z = 0; z < nz * 2; ++z) for (int y = 0; y < ny * 2; ++y) for (int x = 0; x < nx * 2; ++x)
                {
                    var p = origin + new Vector3(x + .5f, y + .5f, z + .5f) * half; if (!part.Contains(p) || (away[(z / 2 * ny + y / 2) * nx + x / 2] & 255) < 134) continue;
                    if (!Open || x > 1 && z > 1 && x < nx * 2 - 2 && z < nz * 2 - 2) coming.Add(new() { at = p + new Vector3(rng.Range(-.4f, .4f), rng.Range(-.4f, .4f), rng.Range(-.4f, .4f)) * half, life = 1 });
                }
        if (coming.Count > room) { Log.Warn($"{Node.Path}: {coming.Count:#,0} drops are more than its {room:#,0}, so a part of it stays empty. Make Cell larger or Drops higher"); told = true; }
    }
    /// <summary>Whatever comes this close to the place is gone. Call it in every tick for as long as the plug is out.</summary>
    public void Drain(Vector3 at, float radius) { if (drains.Count < 16) drains.Add(new(at, radius)); }
    /// <summary>Throw everything within a radius away from a place, at up to this speed in m/s. Explosive.Blast does it to every Liquid by itself.</summary>
    public void Push(Vector3 at, float radius, float speed) => blasts.Add(new() { at = at, radius = radius, push = speed, kind = 3 });
    internal static void Blast(Vector3 at, float radius) { foreach (var l in All) l.Push(at, radius, 5 + radius * 1.5f); }

    /// <summary>Look again at what stands in the box. It does that by itself about once a second when something came or went.</summary>
    public void Look()
    {
        fixed (ushort* a = away = Walls(origin, Cell, nx, ny, nz)) Native.ara_pool_walls(id, a); key = Key();
    }
    /// <summary>How far from each cell of a grid the next solid thing is: 128 on its skin, 32 more for every cell away from it. And above that, whether something thin stands before the next one, see ara_solid_field.</summary>
    internal static ushort[] Walls(Vector3 origin, float cell, int nx, int ny, int nz)
    {
        var away = new ushort[nx * ny * nz]; fixed (ushort* a = away) Native.ara_solid_field(origin, cell, nx, ny, nz, Layers.Solid, a);
        if (Terrain.Main is { } land) for (int z = 0; z < nz; ++z) for (int x = 0; x < nx; ++x)
                {
                    float wx = origin.X + (x + .5f) * cell, wz = origin.Z + (z + .5f) * cell; if (!land.Covers(wx, wz)) continue; float h = (land.Height(wx, wz) - origin.Y) / cell; // a landscape is only a skin for the physics
                    for (int y = 0; y < ny && y + .5f < h; ++y) { ref var v = ref away[(z * ny + y) * nx + x]; v = (ushort)Math.Clamp(Math.Min((v & 255) < 128 ? v & 255 : 128, 128 - (h - y - .5f) * 32), 0, 255); }
                }
        return away;
    }
    int Key() => Native.ara_solid_key(origin, origin + new Vector3(nx, ny, nz) * Cell, Layers.Solid);

    public override void LateTick()
    {
        if (id == 0) return;
        if (away.Length == 0) { Look(); if (Level > 0) Fill(new(origin, origin + new Vector3(Size.X, Level, Size.Z))); }
        else if (++age % 45 == 0)
        {
            if (Key() != key) Look();
            if (!told && Litres / (Cell * Cell * Cell * 125) > room * .97f && (told = true)) Log.Warn($"{Node.Path}: it has no more than {room:#,0} drops, so the oldest vanish while new ones come. Make Cell larger or Drops higher");
        }
        fixed (Vector4* c = columns) known |= Native.ara_pool_look(id, c) != 0;
        if (coming.Count > 0) { fixed (AraDrop* d = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(coming)) Native.ara_pool_pour(id, d, coming.Count); coming.Clear(); }
        var solids = stackalloc AraBlocker[MostSolids]; int n = 0; foreach (var b in blasts) if (n < 8) solids[n++] = b; blasts.Clear();
        var top = origin + new Vector3(nx, ny, nz) * Cell; n += Native.ara_blockers(origin, top, Layers.Solid, solids + n, MostSolids - n);
        fixed (Vector4* d = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(drains)) Native.ara_pool_step(id, solids, n, d, drains.Count); drains.Clear();
        if (Lifts && known) Lift(top);
    }
    void Lift(Vector3 top)
    {
        foreach (var hit in Physics.Overlap(Shape.Box(top - origin), (origin + top) / 2))
        {
            if (hit.Body is not { Kind: BodyKind.Dynamic } b || b.Get<Floats>() != null) continue;
            Vector3 low, high; float volume = Native.ara_body_volume(b.id, &low, &high); var box = new Bounds(low, high); var size = box.Size; float under = 0, room = 0; Vector3 flow = default, middle = default; const int side = 3;
            for (int i = 0; i < side * side; ++i)
            {
                float x = box.Min.X + size.X * (i % side + .5f) / side, z = box.Min.Z + size.Z * (i / side + .5f) / side; ++room;
                if (At(x, z) is not { } w || w.height < box.Min.Y || w.bottom > box.Max.Y) continue;
                float deep = Maths.Clamp01((w.height - box.Min.Y) / MathF.Max(.02f, size.Y)); under += deep; flow += w.flow * deep; middle += new Vector3(x, box.Min.Y + size.Y * deep / 2, z) * deep;
            }
            if (under <= 0) continue;
            flow /= under; middle /= under; under /= room; float mass = b.ActualMass, wet = volume * 1000 * under;
            b.Force(-Physics.Gravity * wet, middle); var v = b.VelocityAt(middle) - flow; float grip = MathF.Min(mass, wet) * under;
            b.Force(-v * (grip * (5 + 2 * v.Length())), middle); b.Torque(-b.Spin * (grip * size.LengthSquared() * .25f));
        }
    }
    internal static void Ahead(float alpha) { if (All.Count > 0) Native.ara_pool_ahead((alpha - 1) * Time.Step); }
}

/// <summary>Pours into the Liquid around it all the time, along the blue axis of its node: a tap, a burst pipe, a spring, a waterfall.</summary>
[Menu("World", "droplets")]
public sealed class Spout : Component
{
    /// <summary>Litres per second. A garden hose has half a litre, a fire hose 15, a small waterfall 500.</summary>
    public float Litres { get; set; } = 20;
    /// <summary>Metres per second at which it comes out.</summary>
    public float Speed { get; set; } = 3;
    /// <summary>Metres of the opening.</summary>
    public float Radius { get; set; } = .1f;
    public override void Tick() { foreach (var l in Liquid.All) if (l.Holds(Position)) { l.Pour(Position, Litres * Time.Step, Node.Forward * Speed, Radius); return; } }
    public override void Guide() => Sketch.Line(Position, Position + Node.Forward * (Speed * .3f), new(.3f, .8f, 1));
}
