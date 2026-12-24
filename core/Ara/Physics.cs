namespace Ara;

/// <summary>What a body is made of for collisions. Add several to one Body for compound objects.</summary>
public sealed class Shape
{
    internal int kind;
    internal Vector3 size, offset;
    internal Quaternion rotation = Quaternion.Identity;
    internal Mesh? mesh;
    internal Vector3[]? points;
    internal uint[]? index;
    internal int surface;
    internal Vector3 cell = Vector3.One;
    internal (int, int) grid;
    public static Shape Box(Vector3 size) => new() { kind = 0, size = size };
    public static Shape Ball(float radius) => new() { kind = 1, size = new(radius, 0, 0) };
    /// <summary>Height includes the round ends.</summary>
    public static Shape Capsule(float radius, float height) => new() { kind = 2, size = new(radius, height, 0) };
    public static Shape Cylinder(float radius, float height) => new() { kind = 3, size = new(radius, height, 0) };
    /// <summary>The tight convex wrap of a mesh. Works for moving bodies.</summary>
    public static Shape Hull(Mesh mesh) => new() { kind = 4, mesh = mesh };
    public static Shape Hull(params Vector3[] points) => new() { kind = 4, points = points };
    /// <summary>Exact triangles. For bodies that do not move freely.</summary>
    public static Shape Exact(Mesh mesh) => new() { kind = 5, mesh = mesh };
    public static Shape Exact(Vector3[] points, uint[] index) => new() { kind = 5, points = points, index = index };
    /// <summary>Square grid of heights, row by row towards +Z, centred on the body.</summary>
    internal static Shape Heights(Vector3[] heights, int side, float cell) => new() { kind = 6, points = heights, grid = (side, side), cell = new(cell, 1, cell) };
    /// <summary>Do the slow part now, on any thread, so that a body gets this shape at once.</summary>
    internal unsafe Shape Baked()
    {
        using var list = new Physics.ShapeList([this], Vector3.One); ulong id = Native.ara_shape_bake(list.Data); GC.KeepAlive(this);
        return id == 0 ? this : new() { kind = 7, baked = new(id), offset = offset, rotation = rotation, surface = surface };
    }
    internal sealed class Bake(ulong id) { internal readonly ulong Id = id; ~Bake() => Native.ara_shape_free(Id); }
    internal Bake? baked;
    internal Shape Scaled(float s) => new() { kind = kind, size = size * s, mesh = mesh, points = points, index = index, surface = surface, cell = cell * s, grid = grid };
    /// <summary>Make a shape that comes from a mesh or points larger or smaller.</summary>
    internal Shape Sized(Vector3 scale) { cell = scale; return this; }
    /// <summary>Move the shape inside its body.</summary>
    public Shape At(Vector3 offset, Quaternion? rotation = null) { this.offset = offset; if (rotation is { } r) this.rotation = r; return this; }
    /// <summary>A number returned by hits, for footsteps, tyres and impact effects.</summary>
    public Shape Material(int surface) { this.surface = surface; return this; }

    /// <summary>The shape as text for scene files, such as "box 2 1 2 at 0 0.5 0". Null for shapes made from loose points.</summary>
    public string? Source
    {
        get
        {
            static string N(params float[] v) => string.Join(' ', v.Select(x => x.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture)));
            string? main = kind switch
            {
                0 => "box " + N(size.X, size.Y, size.Z), 1 => "ball " + N(size.X), 2 => "capsule " + N(size.X, size.Y), 3 => "cylinder " + N(size.X, size.Y),
                4 or 5 when mesh?.Source is { } m => (kind == 4 ? "hull " : "exact ") + m, _ => null
            };
            if (main == null) return null;
            if (kind is 4 or 5 && cell != Vector3.One) main += " scale " + N(cell.X, cell.Y, cell.Z);
            if (offset != default) main += " at " + N(offset.X, offset.Y, offset.Z);
            if (rotation != Quaternion.Identity) main += " turn " + N(rotation.X, rotation.Y, rotation.Z, rotation.W);
            return surface != 0 ? main + " surface " + surface : main;
        }
    }
    public static Shape Parse(string text)
    {
        string Cut(string key) { int i = text.LastIndexOf(" " + key + " ", StringComparison.Ordinal); if (i < 0) return ""; var tail = text[(i + key.Length + 2)..]; text = text[..i]; return tail; }
        static float[] F(string s) => [.. s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture))];
        string surface = Cut("surface"), turn = Cut("turn"), at = Cut("at"), scale = Cut("scale");
        int gap = text.IndexOf(' ');
        string head = gap < 0 ? text : text[..gap], rest = gap < 0 ? "" : text[(gap + 1)..];
        var v = head is "hull" or "exact" ? [] : F(rest);
        var s = head switch
        {
            "box" => Box(new(v[0], v[1], v[2])), "ball" => Ball(v[0]), "capsule" => Capsule(v[0], v[1]), "cylinder" => Cylinder(v[0], v[1]),
            "hull" => Hull(Mesh.Named(rest)!), "exact" => Exact(Mesh.Named(rest)!), _ => throw new FormatException($"There is no shape called {head}")
        };
        if (scale != "") { var k = F(scale); s.cell = new(k[0], k[1], k[2]); }
        if (at != "") { var p = F(at); s.offset = new(p[0], p[1], p[2]); }
        if (turn != "") { var q = F(turn); s.rotation = new(q[0], q[1], q[2], q[3]); }
        if (surface != "") s.surface = int.Parse(surface);
        return s;
    }
    public override bool Equals(object? o) => ReferenceEquals(this, o) || o is Shape s && Source is { } a && a == s.Source;
    public override int GetHashCode() => Source?.GetHashCode() ?? 0;
}

public enum BodyKind { Static, Kinematic, Dynamic }
/// <summary>How a Body gets its collision shape when none are given in code.</summary>
public enum Fit { Auto, Box, Ball, Capsule, Cylinder, Hull, Exact }

/// <summary>Groups of things that can ignore each other. 0 to 7 are used by the engine, 8 to 31 are free for games.</summary>
public static class Layers
{
    public const int World = 0, Props = 1, Characters = 2, Vehicles = 3, Zones = 4, Debris = 5, Projectiles = 6, Doors = 7, Ledges = 8;
    public const uint All = ~0u;
    /// <summary>Everything that stops a bullet or a footstep.</summary>
    public const uint Solid = ~(1u << Zones);
    public static uint Only(params int[] layers) { uint m = 0; foreach (var l in layers) m |= 1u << l; return m; }
    public static uint Except(params int[] layers) => ~Only(layers);
}

/// <summary>Where a ray or a moving shape met something.</summary>
public readonly struct Hit
{
    /// <summary>The Body or Character that was hit.</summary>
    public Component? Other { get; init; }
    public Node? Node => Other?.node;
    public Body? Body => Other as Body;
    public Vector3 Point { get; init; }
    public Vector3 Normal { get; init; }
    public float Distance { get; init; }
    /// <summary>The number given to Shape.Material.</summary>
    public int Surface { get; init; }
}
/// <summary>Two things that met, seen from the component that receives it.</summary>
public readonly struct Contact
{
    public Component? Other { get; init; }
    public Node? Node => Other?.node;
    public Vector3 Point { get; init; }
    /// <summary>Away from the other thing.</summary>
    public Vector3 Normal { get; init; }
    /// <summary>How fast they closed in, in m/s.</summary>
    public float Speed { get; init; }
    public float Impulse { get; init; }
    /// <summary>True when one side is a zone rather than a solid.</summary>
    public bool Zone { get; init; }
}

public static unsafe class Physics
{
    static readonly List<Component?> owners = [null];
    static readonly Stack<int> free = [];
    static readonly List<Body> pushed = [];
    static readonly Dictionary<uint, Joint> joints = [];
    static readonly AraHit[] hits = new AraHit[256];
    public static Vector3 Gravity { get; set { field = value; World_(); } } = new(0, -9.81f, 0);
    /// <summary>More steps make fast and stacked things steadier.</summary>
    public static int Substeps { get; set { field = value; World_(); } } = 1;
    static void World_() => Native.ara_physics_world(Gravity, Substeps);

    internal static ulong Own(Component c)
    {
        if (free.TryPop(out int i)) owners[i] = c; else { i = owners.Count; owners.Add(c); }
        return (ulong)i;
    }
    internal static void Disown(ulong id) { if (id == 0) return; owners[(int)id] = null; free.Push((int)id); }
    static Component? Owner(ulong id) => id < (ulong)owners.Count ? owners[(int)id] : null;
    internal static void Push(Body b) => pushed.Add(b);
    internal static void Track(uint id, Joint j) => joints[id] = j;
    internal static void Untrack(uint id) => joints.Remove(id);
    internal static Joint[] Holding(Body b) => joints.Count == 0 ? [] : [.. joints.Values.Where(j => j.To == b || j.node?.body == b)];

    internal static void Step()
    {
        for (int i = 0; i < pushed.Count; ++i) pushed[i].SendPose();
        pushed.Clear();
        Native.ara_physics_step(Time.Step);
        AraBodyState* moved;
        int n = Native.ara_bodies_moved(&moved);
        for (int i = 0; i < n; ++i) if (Owner(moved[i].user) is Body b) b.Receive(moved[i]);
        AraContact* contacts;
        n = Native.ara_contacts(&contacts);
        for (int i = 0; i < n; ++i)
        {
            var c = contacts[i];
            var (a, b) = (Owner(c.user_a), Owner(c.user_b));
            if (c.phase == 1) continue;
            Tell(a, b, c, -c.normal);
            Tell(b, a, c, c.normal);
        }
        var broken = stackalloc uint[64];
        n = Native.ara_joints_broken(broken, 64);
        for (int i = 0; i < n; ++i) if (joints.TryGetValue(broken[i], out var j)) j.Snap();
    }
    static void Tell(Component? to, Component? other, in AraContact c, Vector3 normal)
    {
        if (to?.node is not { Alive: true } node) return;
        var contact = new Contact { Other = other, Point = c.point, Normal = normal, Speed = c.speed, Impulse = c.impulse, Zone = c.sensor != 0 };
        foreach (var x in node.components.ToArray())
        {
            if (!x.running || !x.started) continue;
            try { using var turn = Seats.As(x.node?.seat ?? 0); using (new App.Timed(x)) if (c.phase == 0) x.Touch(contact); else x.Leave(contact); } catch (Exception e) { World.Failed(x, e); }
        }
    }

    // ---- questions
    static uint Id(Component? c) => c switch { Body b => b.id, _ => 0 };
    internal static Hit Make(in AraHit h) => new() { Other = Owner(h.user), Point = h.point, Normal = h.normal, Distance = h.distance, Surface = h.material };
    /// <summary>The first thing along a ray.</summary>
    public static bool Ray(Vector3 from, Vector3 direction, out Hit hit, float distance = 1000, uint mask = Layers.Solid, Body? ignore = null)
    {
        AraHit h;
        bool any = Native.ara_ray(from, direction.Unit(), distance, mask, Id(ignore), &h) != 0;
        hit = any ? Make(h) : default;
        return any;
    }
    /// <summary>True when nothing stands between two points.</summary>
    public static bool Clear(Vector3 from, Vector3 to, uint mask = Layers.Solid, Body? ignore = null) => !Ray(from, to - from, out _, (to - from).Length(), mask, ignore);
    /// <summary>Everything along a ray, nearest first.</summary>
    public static Hit[] RayAll(Vector3 from, Vector3 direction, float distance = 1000, uint mask = Layers.Solid)
    {
        fixed (AraHit* h = hits) { int n = Native.ara_ray_all(from, direction.Unit(), distance, mask, h, hits.Length); return Collect(n); }
    }
    static Hit[] Collect(int n) { var r = new Hit[n]; for (int i = 0; i < n; ++i) r[i] = Make(hits[i]); return r; }
    /// <summary>Move a shape through the world and report the first thing it meets.</summary>
    public static bool Sweep(Shape shape, Vector3 from, Vector3 travel, out Hit hit, Quaternion? rotation = null, uint mask = Layers.Solid, Body? ignore = null)
    {
        AraHit h = default;
        using var s = new ShapeList([shape], Vector3.One);
        bool any = Native.ara_sweep(s.Data, from, rotation ?? Quaternion.Identity, travel, mask, Id(ignore), &h) != 0;
        hit = any ? Make(h) : default;
        return any;
    }
    public static bool BallSweep(Vector3 from, float radius, Vector3 travel, out Hit hit, uint mask = Layers.Solid, Body? ignore = null) => Sweep(Shape.Ball(radius), from, travel, out hit, null, mask, ignore);
    /// <summary>Everything that touches a shape.</summary>
    public static Hit[] Overlap(Shape shape, Vector3 at, Quaternion? rotation = null, uint mask = Layers.Solid, Body? ignore = null)
    {
        using var s = new ShapeList([shape], Vector3.One);
        fixed (AraHit* h = hits) return Collect(Native.ara_overlap(s.Data, at, rotation ?? Quaternion.Identity, mask, Id(ignore), h, hits.Length));
    }
    /// <summary>True when a shape would touch anything. Works from any thread, between ticks.</summary>
    public static bool Touches(Shape shape, Vector3 at, uint mask = Layers.Solid, Quaternion? rotation = null)
    {
        AraHit one;
        using var s = new ShapeList([shape], Vector3.One);
        return Native.ara_overlap(s.Data, at, rotation ?? Quaternion.Identity, mask, 0, &one, 1) > 0;
    }
    /// <summary>What a bullet, a blade or a hammer does: breaks what cannot stand a hit at this speed, and pushes what can move with an impulse in newton seconds.</summary>
    public static void Strike(Hit hit, Vector3 way, float speed, float impulse, float reach = .35f)
    {
        if (hit.Body is not { } b) return; way = way.Unit(Vector3.UnitY);
        if (b.Get<Breakable>() is { } whole && speed > whole.Strength) whole.Break(hit.Point, way * MathF.Min(6, speed * .5f), MathF.Min(whole.Reach, MathF.Max(reach, .2f)));
        else if (b.Get<Chunk>() is { } chunk && speed > chunk.Strength) Chunk.Loosen([chunk], hit.Point, reach, way * MathF.Min(6, speed * .5f));
        else if (b.Kind == BodyKind.Dynamic) b.Kick(way * impulse, hit.Point);
    }
    /// <summary>Push everything away from a point, less with distance, and break what is breakable. Returns what it reached.</summary>
    public static Hit[] Blast(Vector3 at, float radius, float speed, float lift = .4f)
    {
        var found = Overlap(Shape.Ball(radius), at);
        foreach (var h in found)
        {
            if (h.Body is not { } near) continue;
            float power = speed * (1 - Maths.Clamp01((h.Point - at).Length() / radius));
            if (near.Get<Breakable>() is { } whole && power > whole.Strength) whole.Break(at, default, radius * .5f);
            else if (near.Get<Chunk>() is { } chunk && power > chunk.Strength) Chunk.Loosen([chunk], at, radius * .5f, default);
        }
        // Again, because what broke has become many smaller things
        foreach (var h in found = Overlap(Shape.Ball(radius), at))
            if (h.Body is { Kind: BodyKind.Dynamic } b)
            {
                var away = b.Center - at;
                float k = 1 - Maths.Clamp01(away.Length() / radius);
                b.Velocity += (away.Unit(Vector3.UnitY) + Vector3.UnitY * lift) * speed * k;
                b.Spin += Rng.Game.Direction * speed * k * .4f;
            }
        return found;
    }

    /// <summary>Say that bodies are parts of one thing. Those that are joined, and those that touch now, will not collide with each other. The rest still do.</summary>
    public static void Together(params ReadOnlySpan<Body> parts)
    {
        var ids = stackalloc uint[parts.Length]; int n = 0;
        foreach (var b in parts) if (b.id != 0) ids[n++] = b.id;
        if (n > 1) Native.ara_bodies_group(ids, n);
    }

    /// <summary>Shapes converted for one native call.</summary>
    internal readonly ref struct ShapeList : IDisposable
    {
        readonly nint memory;
        readonly List<System.Runtime.InteropServices.GCHandle> pins = [];
        public readonly int Count;
        public AraShape* Data => (AraShape*)memory;
        public ShapeList(IReadOnlyList<Shape> shapes, Vector3 scale)
        {
            Count = shapes.Count;
            var held = pins;
            memory = System.Runtime.InteropServices.Marshal.AllocHGlobal(sizeof(AraShape) * Math.Max(1, Count));
            for (int i = 0; i < Count; ++i)
            {
                var s = shapes[i];
                nint Pin(Array? a) { if (a == null) return 0; var h = System.Runtime.InteropServices.GCHandle.Alloc(a, System.Runtime.InteropServices.GCHandleType.Pinned); held.Add(h); return h.AddrOfPinnedObject(); }
                float round = MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Z));
                Data[i] = new()
                {
                    kind = s.kind, rotation = s.rotation, offset = s.offset * scale, mesh = s.baked?.Id ?? s.mesh?.Id ?? 0, material = s.surface,
                    size = s.kind switch { 0 => Vector3.Abs(s.size * scale), 1 => new(s.size.X * MathF.Max(round, MathF.Abs(scale.Y)), 0, 0), _ => new(s.size.X * round, s.size.Y * MathF.Abs(scale.Y), 0) },
                    points = (Vector3*)Pin(s.points), count = s.points?.Length ?? 0, index = (uint*)Pin(s.index), index_count = s.index?.Length ?? 0,
                    scale = s.kind == 6 ? s.cell : s.cell * scale
                };
            }
        }
        public void Dispose() { foreach (var p in pins) p.Free(); System.Runtime.InteropServices.Marshal.FreeHGlobal(memory); }
    }
}

/// <summary>Makes a node solid. Dynamic bodies fall and collide, kinematic ones are moved by code, static ones stay put.</summary>
[Menu("Physics", "box")]
public sealed unsafe class Body : Component
{
    internal uint id;
    ulong owner;
    bool pushing;
    /// <summary>Exact shapes. Leave empty to fit one to what the node looks like.</summary>
    public List<Shape> Shapes { get; set { field = value; Changed(); } } = [];
    public Fit Fit { get; set { field = value; Changed(); } }
    /// <summary>Full size for a fitted shape. Zero measures the visible mesh.</summary>
    public Vector3 Size { get; set { field = value; Changed(); } }
    public Vector3 Offset { get; set { field = value; Changed(); } }
    public BodyKind Kind { get; set { if (field == value) return; field = value; Changed(); } } = BodyKind.Dynamic;
    /// <summary>Kilograms. 0 works it out from the volume.</summary>
    public float Mass { get; set { field = value; Changed(); } }
    [Range(0, 2)] public float Friction { get; set { field = value; Tune(); } } = .6f;
    [Range(0, 1)] public float Bounce { get; set { field = value; Tune(); } } = .1f;
    public float Drag { get; set { field = value; Tune(); } } = .02f;
    public float SpinDrag { get; set { field = value; Tune(); } } = .05f;
    /// <summary>Multiplies world gravity. 0 floats.</summary>
    public float Gravity { get; set { field = value; Tune(); } } = 1;
    public int Layer { get; set { field = value; Changed(); } } = -1;
    public uint Mask { get; set { field = value; Changed(); } } = Layers.All;
    /// <summary>Reports what enters and leaves instead of blocking it.</summary>
    public bool Zone { get; set { field = value; Changed(); } }
    /// <summary>Precise collisions for small or fast things such as bullets.</summary>
    public bool Fast { get; set { field = value; Changed(); } }
    public bool Upright { get; set { field = value; Changed(); } }
    /// <summary>Stays in the XY plane, for side-view games.</summary>
    public bool Flat { get; set { field = value; Changed(); } }
    /// <summary>Holds only what lands on it from above, like the platforms of a side-view game.</summary>
    public bool Ledge { get; set { field = value; Changed(); } }
    /// <summary>Starts resting until something touches it.</summary>
    public bool Asleep { get; set; }
    /// <summary>Lower makes vehicles and boats harder to tip over.</summary>
    public Vector3 CenterOffset { get; set { field = value; Changed(); } }
    /// <summary>Report contacts to Touch and Leave. Costs a little, so debris can switch it off.</summary>
    public bool Reports { get; set { field = value; Changed(); } } = true;

    Vector3 velocity, spin;
    /// <summary>Velocity before the last step, so before whatever it just ran into slowed it down.</summary>
    [Hide] public Vector3 VelocityBefore { get; private set; }
    [Hide] public Vector3 Velocity { get => velocity; set { velocity = value; if (id != 0) Native.ara_body_velocity(id, velocity, spin); } }
    /// <summary>Turning speed in radians per second around each axis.</summary>
    [Hide] public Vector3 Spin { get => spin; set { spin = value; if (id != 0) Native.ara_body_velocity(id, velocity, spin); } }
    internal uint Handle => id;
    [Hide] public bool Sleeping { get; private set; }
    /// <summary>Centre of mass in the world. The middle, for static things.</summary>
    [Hide] public Vector3 Center { get { if (id == 0) return Position; Vector3 c, i; Native.ara_body_mass(id, &c, &i); return c; } }
    [Hide] public float ActualMass { get { if (id == 0) return Mass; Vector3 c, i; return Native.ara_body_mass(id, &c, &i); } }
    public Vector3 VelocityAt(Vector3 point) => velocity + Vector3.Cross(spin, point - Center);

    /// <summary>Newtons for this tick.</summary>
    public void Force(Vector3 force) => Native.ara_body_push(id, 0, force, default);
    public void Force(Vector3 force, Vector3 at) => Native.ara_body_push(id, 1, force, at);
    public void Torque(Vector3 torque) => Native.ara_body_push(id, 4, torque, default);
    /// <summary>An instant kick in newton seconds.</summary>
    public void Kick(Vector3 impulse) => Native.ara_body_push(id, 2, impulse, default);
    public void Kick(Vector3 impulse, Vector3 at) => Native.ara_body_push(id, 3, impulse, at);

    public override void Start() => Create();
    protected override void Apply()
    {
        if (First || id == 0) return;
        var held = Physics.Holding(this);
        Delete(); Create();
        foreach (var j in held) j.Rebuild();
    }
    protected override void Toggled(bool on) { if (on && id == 0) Create(); else if (!on) Delete(); }
    public override void Stop() => Delete();
    void Tune() { if (id != 0) Native.ara_body_tune(id, Friction, Bounce, Drag, SpinDrag, Gravity, 0); }

    // ---- falling in the editor, where nothing else moves
    BodyKind? held; BodyKind As => held ?? Kind;
    /// <summary>Let things fall until they lie still, with what is near them as it stands. For the editor: the game's code does not run.</summary>
    internal static void Settle(IReadOnlyList<Node> falling, Func<Node, Bounds?> extent)
    {
        bool Inside(Node n) { for (Node? p = n; p != null; p = p.Parent) if (falling.Contains(p)) return true; return false; }
        var loose = new List<Body>(); var lent = new List<Body>(); Bounds all = default; bool any = false;
        foreach (var n in falling)
        {
            if (extent(n) is not { } e) continue; all = any ? all.With(e) : e; any = true;
            if (n.Get<Body>() is { } own) loose.Add(own); else { var b = n.Add<Body>(); loose.Add(b); lent.Add(b); }
        }
        if (!any) return; var from = loose.Select(b => (b.Node.Position, b.Node.Rotation)).ToArray(); all = new(all.Min - new Vector3(6, 200, 6), all.Max + new Vector3(6, 1, 6));
        var still = World.All<Body>().Where(b => b.Enabled && b.Node.ActiveInWorld && !b.Zone && !Inside(b.Node) && extent(b.Node) is { } e && e.Min.X < all.Max.X && e.Max.X > all.Min.X && e.Min.Y < all.Max.Y && e.Max.Y > all.Min.Y && e.Min.Z < all.Max.Z && e.Max.Z > all.Min.Z).ToList();
        foreach (var b in still) { b.held = BodyKind.Static; b.Create(); } foreach (var b in loose) { b.held = BodyKind.Dynamic; b.Create(); }
        for (int i = 0, rest = 0; i < 600 && rest < 20; ++i) { Physics.Step(); rest = loose.TrueForAll(b => b.id == 0 || b.velocity.LengthSquared() < 1e-4f && b.spin.LengthSquared() < 1e-3f) && i > 10 ? rest + 1 : 0; }
        for (int i = 0; i < loose.Count; ++i) if (loose[i].Position.Y < all.Min.Y) loose[i].Node.Pose(from[i].Position, from[i].Rotation); // nothing was there to land on
        foreach (var b in still.Concat(loose)) { b.Delete(); b.held = null; b.velocity = b.spin = default; } foreach (var b in lent) b.Remove();
    }

    void Create()
    {
        if (id != 0 || !running) return;
        var node = Node;
        Vector3 scale = WorldScale(node);
        var shapes = Shapes.Count > 0 ? Shapes : FitTo(node, scale);
        if (shapes.Count == 0) { Log.Warn($"{node.Path} has a Body but nothing to fit its shape to. Set Fit and Size, or add Shapes"); return; }
        owner = Physics.Own(this);
        int layer = Layer >= 0 ? Layer : Zone ? Layers.Zones : Ledge ? Layers.Ledges : As == BodyKind.Static ? Layers.World : Layers.Props;
        var b = new AraBody
        {
            position = node.Position, rotation = node.Rotation, velocity = velocity, spin = spin, mass = Mass, friction = Friction, bounce = Bounce, drag = Drag, spin_drag = SpinDrag,
            gravity = Gravity, motion = (int)As, layer = layer, mask = Mask, center = CenterOffset, user = owner,
            flags = (Zone ? 1u : 0) | (Fast ? 2u : 0) | (Upright ? 4u : 0) | (Asleep ? 16u : 0) | (Flat ? 32u : 0) | (Reports ? 64u : 0) | (Ledge ? 128u : 0)
        };
        using var list = new Physics.ShapeList(shapes, scale);
        id = Native.ara_body_create(&b, list.Data, list.Count);
        if (id == 0) { Physics.Disown(owner); owner = 0; Log.Warn($"{node.Path}: could not build a collision shape"); return; }
        node.body = this;
    }
    void Delete()
    {
        if (id == 0) return;
        Native.ara_body_remove(id);
        Physics.Disown(owner);
        id = 0; owner = 0;
        if (node!.body == this) node.body = null;
    }
    internal static Vector3 WorldScale(Node n) { var s = Vector3.One; for (Node? p = n; p != null; p = p.Parent) s *= p.LocalScale; return s; }

    List<Shape> FitTo(Node node, Vector3 scale)
    {
        var fit = Fit;
        var views = node.Below<MeshView>().Where(v => v.Mesh != null && (v.Node == node || v.Node.body == null)).ToList();
        if (fit == Fit.Auto && Size == default)
        {
            // The simple shapes roll and stack best, so use them when the mesh is one.
            if (views.Count == 1 && views[0].Node == node && views[0].Mesh!.Simple is { } simple) return [simple().At(Offset)];
            var model = node.Get<ModelView>();
            if (model?.Model != null) return [.. model.Model.Shapes(As == BodyKind.Static || As == BodyKind.Kinematic)];
            if (views.Count == 0) return [];
            var list = new List<Shape>();
            foreach (var v in views)
            {
                var place = v.Node == node ? Matrix4x4.Identity : Local(node, v.Node);
                Matrix4x4.Decompose(place, out var s, out var r, out var t);
                list.Add((As == BodyKind.Static ? Shape.Exact(v.Mesh!) : Shape.Hull(v.Mesh!)).Sized(s).At(t, r));
            }
            return list;
        }
        var size = Size;
        var center = Offset;
        if (size == default)
        {
            Bounds box = default;
            bool any = false;
            foreach (var v in views) { var x = v.Mesh!.Bounds.Moved(v.Node == node ? Matrix4x4.Identity : Local(node, v.Node)); box = any ? box.With(x) : x; any = true; }
            if (node.Get<ModelView>()?.Model is { } m) { box = any ? box.With(m.Bounds) : m.Bounds; any = true; }
            if (!any) return [];
            size = box.Size; center += box.Center;
        }
        float round = MathF.Max(size.X, size.Z) / 2;
        return fit switch
        {
            Fit.Ball => [Shape.Ball(MathF.Max(round, size.Y / 2)).At(center)],
            Fit.Capsule => [Shape.Capsule(round, size.Y).At(center)],
            Fit.Cylinder => [Shape.Cylinder(round, size.Y).At(center)],
            Fit.Hull when views.Count > 0 => [.. views.Select(v => Shape.Hull(v.Mesh!).At(v.Node == node ? default : Local(node, v.Node).Translation))],
            Fit.Exact when views.Count > 0 => [.. views.Select(v => Shape.Exact(v.Mesh!).At(v.Node == node ? default : Local(node, v.Node).Translation))],
            _ => [Shape.Box(size).At(center)]
        };
    }
    static Matrix4x4 Local(Node root, Node n) => Matrix4x4.Invert(root.Matrix, out var i) ? n.Matrix * i : Matrix4x4.Identity;

    // ---- poses, both ways
    internal static bool receiving;
    internal void Pushed() { if (receiving || pushing || id == 0) return; pushing = true; Physics.Push(this); }
    internal void SendPose()
    {
        pushing = false;
        if (id == 0) return;
        if (Kind == BodyKind.Kinematic && !teleported) Native.ara_body_follow(id, Node.Position, Node.Rotation, Time.Step);
        else Native.ara_body_pose(id, Node.Position, Node.Rotation, 1);
        teleported = false;
    }
    bool teleported;
    internal override void Teleported() { teleported = true; Pushed(); }
    internal void Receive(in AraBodyState s)
    {
        VelocityBefore = velocity; velocity = s.velocity; spin = s.spin; Sleeping = s.asleep != 0;
        if (As != BodyKind.Dynamic) return;
        receiving = true;
        Node.Position = s.position; Node.Rotation = s.rotation;
        receiving = false;
    }
}

public enum JointKind { Fixed, Ball, Hinge, Slider, Rope, Cone }
/// <summary>Holds a body to another one, or to the world: doors, ropes, suspension, ragdolls.</summary>
[Menu("Physics", "link")]
public sealed unsafe class Joint : Component
{
    uint id;
    public JointKind Kind { get; set { field = value; Changed(); } }
    /// <summary>The body on the other side. Empty means the world.</summary>
    [Hide] public Body? To { get; set { field = value; Changed(); } }
    /// <summary>Where it is held, relative to this node.</summary>
    public Vector3 Anchor { get; set { field = value; Changed(); } }
    /// <summary>For ropes: the far end, relative to the other body or the world.</summary>
    public Vector3 FarAnchor { get; set { field = value; Changed(); } }
    /// <summary>Hinge or slide axis, relative to this node.</summary>
    public Vector3 Axis { get; set { field = value; Changed(); } } = Vector3.UnitY;
    /// <summary>Limits in degrees for hinges, metres for sliders and ropes. Equal values mean free.</summary>
    public Vector2 Limits { get; set { field = value; Changed(); } }
    /// <summary>Degrees a cone may swing and twist.</summary>
    public Vector2 Cone { get; set { field = value; Changed(); } } = new(45, 30);
    /// <summary>Softness: bounces per second at the limit, 0 is stiff.</summary>
    public float Spring { get; set { field = value; Changed(); } }
    public float Damping { get; set { field = value; Changed(); } } = .5f;
    public float MotorForce { get; set { field = value; Changed(); } } = 1000;
    /// <summary>Newtons it survives, 0 never breaks.</summary>
    public float BreakForce { get; set { field = value; Changed(); } }
    /// <summary>Newton metres that resist turning: a stiff door, a limb that is limp but not loose.</summary>
    public float Friction { get; set { field = value; Changed(); } }
    public event Action? Broken;
    /// <summary>Current angle in degrees, or distance in metres.</summary>
    [Hide] public float Value => id == 0 ? 0 : Native.ara_joint_value(id) * (Kind == JointKind.Hinge ? 1 / Maths.Degrees : 1);

    public override void Start() => World.After(0, Create, Node);
    protected override void Apply() { if (id != 0 && !First) Rebuild(); }
    internal void Rebuild() { Delete(); Create(); }
    void Create()
    {
        if (id != 0 || !Alive) return;
        if (Get<Body>() is not { id: not 0 } body) { Log.Warn($"{Node.Path} has a Joint without a Body"); return; }
        bool hinge = Kind == JointKind.Hinge, free = Limits.X == Limits.Y && Kind is JointKind.Hinge or JointKind.Slider;
        var axis = Vector3.Transform(Axis.Unit(Vector3.UnitY), Node.Rotation);
        var normal = Vector3.Cross(axis, MathF.Abs(axis.Y) < .9f ? Vector3.UnitY : Vector3.UnitX).Unit();
        float unit = hinge ? Maths.Degrees : 1;
        var j = new AraJoint
        {
            kind = (int)Kind, a = body.id, b = To?.id ?? 0, anchor = Node.ToWorld(Anchor), anchor_b = To != null ? To.Node.ToWorld(FarAnchor) : FarAnchor, axis = axis, normal = normal,
            min = free ? hinge ? -MathF.PI : -1e6f : Limits.X * unit, max = free ? hinge ? MathF.PI : 1e6f : Limits.Y * unit, swing = Cone.X * Maths.Degrees, twist = Cone.Y * Maths.Degrees,
            frequency = Spring, damping = Damping, motor_force = MotorForce, break_force = BreakForce, friction = Friction
        };
        id = Native.ara_joint_create(&j);
        if (id != 0) Physics.Track(id, this);
    }
    void Delete() { if (id == 0) return; Physics.Untrack(id); Native.ara_joint_remove(id); id = 0; }
    public override void Stop() => Delete();
    internal void Snap() { Physics.Untrack(id); id = 0; Broken?.Invoke(); Remove(); }
    /// <summary>Drive at a speed: degrees or metres per second.</summary>
    public void Drive(float speed) => Native.ara_joint_motor(id, 1, speed * (Kind == JointKind.Hinge ? Maths.Degrees : 1));
    /// <summary>Drive towards an angle or distance.</summary>
    public void DriveTo(float target) => Native.ara_joint_motor(id, 2, target * (Kind == JointKind.Hinge ? Maths.Degrees : 1));
    public void Release() => Native.ara_joint_motor(id, 0, 0);
}

/// <summary>
/// A person-shaped mover: walks, climbs steps, slides down steep slopes, rides platforms and pushes things.
/// Set Wish and call Jump, or drive Velocity yourself from Tick with Auto off.
/// </summary>
[Menu("Gameplay", "user")]
public sealed unsafe class Character : Component
{
    uint id; ulong owner;
    AraCharacterState state;
    float coyote, buffered;
    public float Height { get; set { field = value; Changed(); } } = 1.8f;
    public float Radius { get; set { field = value; Changed(); } } = .32f;
    public float Speed { get; set; } = 5;
    /// <summary>How quickly it reaches the wished speed, in m/s².</summary>
    public float Grip { get; set; } = 45;
    [Range(0, 1)] public float AirControl { get; set; } = .3f;
    public float JumpHeight { get; set; } = 1.2f;
    public float Gravity { get; set; } = 20;
    public float StepHeight { get; set { field = value; Changed(); } } = .35f;
    [Range(0, 89)] public float MaxSlope { get; set { field = value; Changed(); } } = 48;
    public float Mass { get; set { field = value; Changed(); } } = 75;
    /// <summary>Newtons available for pushing things.</summary>
    public float Push { get; set { field = value; Changed(); } } = 400;
    public uint Mask { get; set { field = value; Changed(); } } = Layers.All;
    /// <summary>Applies gravity, Wish and jumps. Off leaves Velocity to you.</summary>
    public bool Auto { get; set; } = true;

    /// <summary>Where it wants to go: direction times 0 to 1, in the world.</summary>
    [Hide] public Vector3 Wish { get; set; }
    [Hide] public Vector3 Velocity { get; set; }
    /// <summary>Swims where the water is too deep to stand, and climbs out over low edges by itself. Off walks on the bed.</summary>
    public bool Swims { get; set; } = true;
    /// <summary>Metres per second in the water at a walking Speed; about half as much again when Speed is that of a runner.</summary>
    public float SwimSpeed { get; set; } = 2.3f;
    /// <summary>In water too deep to stand in. Point Wish down to dive.</summary>
    [Hide] public bool Swimming { get; private set; }
    /// <summary>Metres of water above its feet, 0 when dry.</summary>
    [Hide] public float Deep { get; private set; }
    [Hide] public bool Grounded => state.ground == 1;
    [Hide] public Vector3 GroundNormal => state.ground_normal;
    [Hide] public Component? Ground { get; private set; }
    /// <summary>The Shape.Material number it stands on.</summary>
    [Hide] public int Surface => state.material;
    /// <summary>Speed of the last landing, for effects and falling damage. Raised once per landing.</summary>
    public event Action<float>? Landed;

    /// <summary>Jump now, or as soon as it lands within a moment.</summary>
    public void Jump() => buffered = .12f;
    /// <summary>Change height for crouching. False when there is no room to stand up.</summary>
    public bool Resize(float height) { if (id == 0) return false; if (Native.ara_character_resize(id, height) == 0) return false; return true; }

    public override void Start() => Create();
    protected override void Apply()
    {
        if (First || id == 0) return;
        Delete(); Create();
    }
    protected override void Toggled(bool on) { if (on && id == 0) Create(); else if (!on) Delete(); }
    void Create()
    {
        if (id != 0) return;
        owner = Physics.Own(this);
        var c = new AraCharacter { radius = Radius, height = Height, slope = MaxSlope * Maths.Degrees, step = StepHeight, mass = Mass, push = Push, layer = Layers.Characters, mask = Mask, user = owner };
        id = Native.ara_character_create(&c, Node.Position);
        placed = Node.Position;
    }
    void Delete() { if (id == 0) return; Native.ara_character_remove(id); Physics.Disown(owner); id = 0; }
    public override void Stop() => Delete();
    internal override void Teleported() { if (id != 0) { Native.ara_character_place(id, Node.Position); placed = Node.Position; Velocity = default; } }

    Vector3 placed;
    /// <summary>The speed an animation moves it with in this tick, instead of Wish.</summary>
    internal Vector3? Carried;
    public override void Tick()
    {
        if (id == 0) return;
        if ((Node.Position - placed).LengthSquared() > 1e-6f) Native.ara_character_place(id, Node.Position); // moved by game code
        float dt = Time.Step;
        bool was = Grounded;
        Deep = Water.Over(Node.Position); bool swim = Swims && Deep > Height * (Swimming ? Grounded ? .68f : .5f : .72f) || climbing > 0;
        if (swim && !Swimming && Velocity.Y < -2) Fx.Splash(Node.Position + Vector3.UnitY * Deep, Maths.Clamp01(-Velocity.Y / 14) * .8f + .2f);
        Swimming = swim;
        if (Auto && swim) Swim(dt);
        else if (Auto)
        {
            var v = Velocity;
            coyote = Grounded ? .1f : coyote - dt;
            buffered -= dt;
            var ground = Grounded ? state.ground_velocity : default;
            var wish = Wish.Flat().ClampLength(1) * Speed + ground.Flat();
            var flat = Carried is { } way ? way.Flat() + ground.Flat() : Maths.Toward(v.Flat(), wish, Grip * (Grounded ? 1 : AirControl) * dt); Carried = null;
            float y = Grounded && v.Y <= ground.Y + .1f ? ground.Y : v.Y - Gravity * dt;
            if (buffered > 0 && coyote > 0) { y = MathF.Sqrt(2 * Gravity * JumpHeight) + MathF.Max(0, ground.Y); buffered = coyote = 0; }
            Velocity = new(flat.X, y, flat.Z);
        }
        float falling = -Velocity.Y;
        fixed (AraCharacterState* s = &state) Native.ara_character_move(id, Velocity, dt, s);
        Velocity = state.velocity;
        Ground = state.ground_user != 0 ? Physics.Make(new AraHit { user = state.ground_user }).Other : null;
        placed = state.position;
        Node.Position = placed;
        if (!was && Grounded && falling > 1 && !swim) Landed?.Invoke(falling);
    }

    float stretched, climbing, ledge; Vector3 over;
    void Swim(float dt)
    {
        buffered = coyote = 0;
        if (climbing > 0) // up the edge, then onto it
        {
            climbing -= dt; bool high = Node.Position.Y > ledge + .02f; if (high && Grounded) climbing = 0;
            Velocity = high ? over * 2.6f : over * .4f + Vector3.UnitY * 2.6f; return;
        }
        float speed = SwimSpeed * Math.Clamp(Speed / 4, .8f, 1.4f); var wish = Wish.ClampLength(1); var flow = Water.Flow(Node.Position.X, Node.Position.Z) * .7f;
        // Upright while treading water, stretched out and higher in it while moving
        stretched = Maths.Damp(stretched, wish.Flat().Length() > .2f ? 1 : 0, 4, dt); float rest = Height * Maths.Lerp(.8f, .58f, stretched), below = Deep - rest;
        float rise = below > .3f || wish.Y < -.05f ? MathF.Min(wish.Y == 0 ? .9f : wish.Y * speed, below * 4) : Math.Clamp(below * 5, -3, 3);
        var v = Velocity - flow; float drag = 2.5f + v.Length() * .25f; var flat = Maths.Damp(v.Flat(), wish.Flat() * speed, drag, dt);
        Velocity = new Vector3(flat.X, Maths.Damp(v.Y, rise, drag * 2, dt), flat.Z) + flow;
        if (below > .3f || wish.Flat().Length() < .5f) return;
        over = wish.Flat().Unit(); float top = Node.Position.Y + Deep;
        if (Physics.Ray(Node.Position.WithY(top + 1.1f) + over * (Radius + .3f), -Vector3.UnitY, out var edge, 1.4f, Mask & Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris)) && edge.Normal.Y > .7f && edge.Point.Y < top + .85f) { ledge = edge.Point.Y; climbing = 1.4f; }
    }
}

/// <summary>Raises events when something enters or leaves a volume: pickups, checkpoints, doors, damage.</summary>
[Menu("Gameplay", "frame")]
public sealed class Zone : Component
{
    public Vector3 Size { get; set { field = value; Changed(); } } = Vector3.One * 2;
    public bool Round { get; set { field = value; Changed(); } }
    public event Action<Node>? Entered, Left;
    readonly Dictionary<Node, int> inside = [];
    /// <summary>Everyone in the volume right now.</summary>
    [Hide] public IEnumerable<Node> Inside => inside.Keys.Where(n => n.Alive);
    Body? body;
    public override void Start() { body = Node.Add<Body>(b => { b.Zone = true; b.Kind = BodyKind.Kinematic; }); Shape_(); }
    void Shape_() { if (body == null) return; body.Fit = Round ? Fit.Ball : Fit.Box; body.Size = Size; }
    protected override void Apply() => Shape_();
    public override void Touch(Contact c) { if (c.Node is not { } n || c.Other is Body { Kind: BodyKind.Static }) return; if (inside.TryGetValue(n, out int k)) { inside[n] = k + 1; return; } inside[n] = 1; Entered?.Invoke(n); }
    public override void Leave(Contact c) { if (c.Node is not { } n || !inside.TryGetValue(n, out int k)) return; if (k > 1) { inside[n] = k - 1; return; } inside.Remove(n); Left?.Invoke(n); }
}
