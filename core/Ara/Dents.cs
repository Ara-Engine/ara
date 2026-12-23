namespace Ara;

/// <summary>Metal that bends where it is hit. Meshes of this node and everything under it dent, and parts with a Loose component tear off.</summary>
[Menu("Physics", "hammer")]
public sealed class Dents : Component
{
    /// <summary>1 car bodywork, .2 armour, 2 tin.</summary>
    public float Softness { get; set; } = 1;
    /// <summary>Speed in m/s below which nothing happens.</summary>
    public float Threshold { get; set; } = 2.5f;
    /// <summary>Metres the surface can move in total.</summary>
    public float Deepest { get; set; } = .32f;
    /// <summary>All damage so far. A parking bump adds .1, a wall at 50 km/h about 1.</summary>
    [Hide] public float Damage { get; private set; }
    /// <summary>Raised with the point and the depth in metres.</summary>
    public event Action<Vector3, float>? Hit;
    sealed class Skin { public MeshView view = null!; public Mesh before = null!, own = null!; public Vector3[] rest = [], at = [], normals = []; public uint[] triangles = []; public int[] moved = [], same = []; public int turn; public bool changed; }
    readonly Dictionary<MeshView, Skin> skins = [];
    double last;
    /// <summary>Behind the loading screen there is time to take the copies that will bend. Whatever appears later takes them at its first hit.</summary>
    public override void Start() { if (App.starting) foreach (var v in Node.Below<MeshView>().ToArray()) if (v.Mesh != null && !Rolls(v.Node)) { Of(v); App.Busy(); } }
    /// <summary>Wheels stay round.</summary>
    static bool Rolls(Node n) { if (n.Above<Vehicle>() is not { } car) return false; for (var p = n; p != null && p != car.Node; p = p.Parent) if (car.Wheels.Any(w => w.View == p)) return true; return false; }
    Skin? Of(MeshView v)
    {
        if (skins.TryGetValue(v, out var s)) return s;
        var (p, n, _, x) = v.Mesh!.Read(); if (p.Length == 0) return null;
        // Points in one place with one normal are one point of the surface, so it stays as smooth or as sharp there as it was
        var first = new Dictionary<(Vector3, int, int, int), int>(p.Length); var same = new int[p.Length];
        for (int i = 0; i < p.Length; ++i) { var key = (p[i], (int)MathF.Round(n[i].X * 8), (int)MathF.Round(n[i].Y * 8), (int)MathF.Round(n[i].Z * 8)); same[i] = first.TryGetValue(key, out int k) ? k : first[key] = i; }
        return skins[v] = new() { view = v, before = v.Mesh, own = v.Mesh.Bendable(), at = p, rest = [.. p], normals = n, triangles = x, moved = new int[p.Length], same = same };
    }
    public override void Touch(Contact c)
    {
        if (c.Other is Body { Zone: true } || c.Speed < Threshold) return;
        // One crash makes several contacts; only the first few of a moment count
        if (Time.Now - last < .05) return;
        last = Time.Now;
        float mine = Get<Body>()?.ActualMass ?? 1000, other = c.Other is Body { Kind: BodyKind.Dynamic } b ? b.ActualMass : mine * 4;
        Bend(c.Point, c.Normal, (c.Speed - Threshold) * .022f * MathF.Min(1.2f, MathF.Sqrt(other / mine)));
    }
    /// <summary>Press a dent of some metres into the surface along a direction.</summary>
    public void Bend(Vector3 at, Vector3 direction, float depth)
    {
        depth = MathF.Min(depth * Softness, Deepest); if (depth < .004f) return;
        Damage += depth * 3; float reach = .28f + depth * 2.6f;
        foreach (var v in Node.Below<MeshView>().ToArray())
        {
            if (v.Mesh == null || Rolls(v.Node)) continue;
            var p = v.Node.ToLocal(at); var box = v.Mesh.Bounds; float size = 1 / MathF.Max(1e-4f, Vector3.TransformNormal(Vector3.UnitX, v.Node.Matrix).Length()), r = reach * size;
            if (Vector3.Distance(Vector3.Clamp(p, box.Min, box.Max), p) > r) continue;
            Matrix4x4.Invert(v.Node.Matrix, out var inverse); var push = Vector3.TransformNormal(direction, inverse).Unit() * depth * size;
            if (Press(v, p, push, r, Deepest * size) && v.Node != Node && v.Node.Get<Loose>() is { } part) part.Strain(at, direction, depth);
        }
        foreach (var l in Node.Below<Loose>().Where(l => l.Get<MeshView>() == null && Vector3.Distance(l.Position, at) < reach + .4f).ToArray()) l.Strain(at, direction, depth);
        Hit?.Invoke(at, depth);
    }
    bool Press(MeshView v, Vector3 at, Vector3 push, float reach, float most)
    {
        if (Of(v) is not { } s) return false;
        var (pos, normals, moved) = (s.at, s.normals, s.moved); int turn = ++s.turn; bool any = false;
        for (int i = 0; i < pos.Length; ++i)
        {
            float d = Vector3.DistanceSquared(pos[i], at); if (d >= reach * reach) continue;
            float k = 1 - MathF.Sqrt(d) / reach; k = k * k * (3 - 2 * k);
            // Sheet metal folds, so the dent has creases instead of being a bowl
            float fold = .72f + .45f * Noise.At(s.rest[i] * (2.4f / reach));
            var to = pos[i] + push * (k * fold); var off = to - s.rest[i]; float l = off.Length(); if (l > most) to = s.rest[i] + off * (most / l);
            pos[i] = to; moved[i] = turn; normals[i] = default; any = true;
        }
        if (!any) return false;
        // New normals for what moved
        var x3 = s.triangles; var same = s.same;
        for (int i = 0; i + 2 < x3.Length; i += 3)
        {
            uint a = x3[i], b = x3[i + 1], c = x3[i + 2]; bool ma = moved[a] == turn, mb = moved[b] == turn, mc = moved[c] == turn; if (!ma && !mb && !mc) continue;
            var n = Vector3.Cross(pos[c] - pos[a], pos[b] - pos[a]); if (ma) normals[same[a]] += n; if (mb) normals[same[b]] += n; if (mc) normals[same[c]] += n;
        }
        for (int i = 0; i < pos.Length; ++i) if (moved[i] == turn) normals[i] = same[i] == i ? normals[i].Unit(Vector3.UnitY) : normals[same[i]]; // the first of each comes first
        s.changed = true; return true;
    }
    public override void LateTick()
    {
        foreach (var s in skins.Values)
        {
            if (!s.changed || !s.view.Alive) continue;
            s.changed = false; s.own.Reshape(s.at, s.normals); s.view.Mesh = s.own;
        }
    }
    /// <summary>As good as new. Parts that fell off stay where they are.</summary>
    public void Repair()
    {
        Damage = 0;
        foreach (var s in skins.Values) { if (s.view.Alive) s.view.Mesh = s.before; s.own.Free(); }
        skins.Clear();
    }
    public override void Stop() { foreach (var s in skins.Values) s.own.Free(); skins.Clear(); }
}

/// <summary>A part that tears off after enough damage: bumpers, doors, mirrors, wheels, antennas.</summary>
[Menu("Physics", "unplug")]
public sealed class Loose : Component
{
    /// <summary>Metres of dents nearby that it survives.</summary>
    public float Strength { get; set; } = .12f;
    public float Mass { get; set; } = 12;
    /// <summary>Seconds until it disappears after it fell, 0 keeps it.</summary>
    public float Life { get; set; } = 20;
    [Hide] public float Strained { get; private set; }
    [Hide] public bool Off { get; private set; }
    public event Action? Fell;
    internal void Strain(Vector3 at, Vector3 direction, float depth)
    {
        if (Off) return;
        Strained += depth; if (Strained >= Strength) Tear(direction * MathF.Min(6, depth * 18));
    }
    /// <summary>Let it fall now, with an extra push in m/s.</summary>
    public void Tear(Vector3 push = default)
    {
        if (Off) return;
        Off = true; var from = Node.Above<Body>(); var v = from?.VelocityAt(Position) ?? default; var spin = from?.Spin ?? default;
        Node.SetParent(null);
        Node.Need<Body>().Kind = BodyKind.Dynamic; var b = Node.Need<Body>(); b.Mass = Mass; b.Layer = Layers.Debris; b.Mask = Layers.Except(Layers.Vehicles, Layers.Characters); b.Velocity = v + push + Vector3.UnitY * 1.5f; b.Spin = spin + Rng.Game.Direction * 5;
        World.After(.5f, () => { if (b.Alive) b.Mask = Layers.All; }, Node);
        if (Life > 0) Node.Destroy(Life);
        Fell?.Invoke();
    }
}

public enum Pin { None, Top, TopCorners, Left, Corners }
/// <summary>Flags, curtains, capes, sails and nets that hang, blow in the wind and wrap around things.</summary>
[Menu("Physics", "flag")]
public sealed unsafe class Cloth : Component
{
    /// <summary>Metres, for a plain sheet in the XY plane. Ignored when Mesh is set.</summary>
    public Vector2 Size { get; set; } = new(2, 1.4f);
    /// <summary>Metres between threads that move on their own. Smaller is finer and slower.</summary>
    public float Detail { get; set; } = .08f;
    public Mesh? Mesh { get; set; }
    public Material? Material { get; set; }
    public Pin Pinned { get; set; } = Pin.Top;
    /// <summary>Kilograms in all.</summary>
    public float Mass { get; set; } = .6f;
    /// <summary>0 hangs like silk, .5 like cotton, 1 like stiff canvas.</summary>
    [Range(0, 1)] public float Stiffness { get; set; } = .35f;
    /// <summary>0 not at all, 1 like rubber.</summary>
    [Range(0, 1)] public float Stretch { get; set; }
    public float Damping { get; set; } = .25f;
    /// <summary>How much of the wind it catches.</summary>
    [Range(0, 3)] public float Wind { get; set; } = 1;
    /// <summary>Chooses pinned points by their place in the mesh, instead of Pinned.</summary>
    [Hide] public Func<Vector3, bool>? Hold { get; set; }
    uint id; ulong mesh, view; (int index, Vector3 at)[] pins = []; Matrix4x4 last;
    protected internal override bool InEditor => true;
    public override void Start()
    {
        var m = Mesh; var look = Material ?? new() { Surface = "Fabric", TwoSided = true }; look.TwoSided = true; _ = look.Ready;
        int nx = Math.Clamp((int)(Size.X / Detail), 2, 80), ny = Math.Clamp((int)(Size.Y / Detail), 2, 80);
        m ??= new MeshBuilder { Detail = false }.Part(look).Grid(nx, ny, (x, y) => new((x / (float)nx - .5f) * Size.X, (y / (float)ny - .5f) * Size.Y, 0), (x, y) => new(x / (float)nx * Size.X, (1 - y / (float)ny) * Size.Y)).Create();
        var (p, _, _, _) = m.Read(); var box = m.Bounds; var hold = new byte[p.Length]; var list = new List<(int, Vector3)>();
        float e = MathF.Max(box.Size.X, box.Size.Y) * .01f; bool Top(Vector3 v) => v.Y > box.Max.Y - e; bool Bottom(Vector3 v) => v.Y < box.Min.Y + e; bool Left(Vector3 v) => v.X < box.Min.X + e; bool Right(Vector3 v) => v.X > box.Max.X - e;
        for (int i = 0; i < p.Length; ++i)
        {
            var v = p[i];
            bool on = Hold?.Invoke(v) ?? Pinned switch { Pin.Top => Top(v), Pin.TopCorners => Top(v) && (Left(v) || Right(v)), Pin.Left => Left(v), Pin.Corners => (Top(v) || Bottom(v)) && (Left(v) || Right(v)), _ => false };
            if (on) { hold[i] = 1; list.Add((i, v)); }
        }
        pins = [.. list]; last = Node.Matrix;
        fixed (byte* h = hold)
        {
            ulong made; var c = new AraCloth { mesh = m.Id, world = Node.Matrix, pinned = h, mass = Mass, compliance = 2e-6f + Stretch * Stretch * .05f, bend = MathF.Pow(10, Maths.Lerp(1.5f, -3.5f, Stiffness)), damping = Damping, gravity = 1, layer = Layers.Debris, mask = Layers.Except(Layers.Zones, Layers.Debris), user = 0 };
            id = Native.ara_cloth_create(&c, &made); mesh = made;
        }
        if (id == 0) { Log.Warn($"{Node.Path}: this mesh cannot become cloth"); return; }
        view = Native.ara_object_create(mesh); Look(true); var none = Matrix4x4.Identity; ulong v0 = view; Native.ara_transforms(1, &v0, &none);
    }
    public override void Tick()
    {
        if (id == 0) return;
        if (Node.Matrix != last) { last = Node.Matrix; foreach (var (i, at) in pins) Native.ara_cloth_pin(id, i, Vector3.Transform(at, last)); }
        if (Time.Now >= ask) { ask = Time.Now + 1; lee = World.Weather.Lee(Position); }
        if (Wind > 0) { var w = lee ? default : World.Weather.Wind * Wind; float gust = 1 + World.Weather.Gusts * .6f * Noise.At(new Vector3((float)Time.Now * .9f, Position.X * .1f, Position.Z * .1f)); Native.ara_cloth_wind(id, w * gust); }
    }
    bool lee; double ask; // out of the wind, and when to look again
    void Look(bool on) { var o = new AraObject { color = Vector4.One, emissive = Vector4.One, flags = 16 | (on ? 0u : 1) }; Native.ara_object_set(view, &o); }
    protected override void Toggled(bool on) { if (view != 0) Look(on); }
    /// <summary>While editing nothing moves it, so it is made again where its node went.</summary>
    public override void Frame() { if (!World.Playing && id != 0 && Node.Matrix != last) { Stop(); Start(); } }
    public override void Stop() { if (view != 0) Native.ara_remove(view); if (mesh != 0) Native.ara_remove(mesh); id = 0; view = mesh = 0; }
}
