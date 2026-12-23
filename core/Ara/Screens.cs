namespace Ara;

/// <summary>
/// A glowing display in the world, drawn with Ui: computer screens, dials, signs, price tags. It shines along its forward axis.
/// Give it a Show function or override Paint. Drawing coordinates are 1080 units high, like the window.
/// </summary>
[Menu("Visual", "monitor")]
public unsafe class Screen : Component
{
    /// <summary>Width and height in metres.</summary>
    public Vector2 Size { get; set { field = value; Changed(); } } = new(1.6f, .9f);
    /// <summary>Height of its picture in pixels.</summary>
    public int Pixels { get; set { field = value; Changed(); } } = 512;
    /// <summary>Height of the drawing area in Ui units.</summary>
    public float Units { get; set; } = 1080;
    /// <summary>Clear makes everything that is not drawn see-through, for holograms and name tags.</summary>
    public Color Background { get; set { field = value; Changed(); } } = Color.Black;
    [Range(0, 20)] public float Glow { get; set { field = value; Changed(); } } = 1.5f;
    /// <summary>Seconds between drawings. 0 draws in every frame.</summary>
    public float Interval { get; set; }
    /// <summary>Metres from which a player can use its controls, by looking at them or with the pointer. 0 for only looking.</summary>
    public float Reach { get; set; }
    /// <summary>What it shows.</summary>
    [Hide] public Action? Show { get; set; }
    /// <summary>The picture, to use on other surfaces too.</summary>
    [Hide] public Texture? Image { get; private set; }
    /// <summary>Where the player points on it in Ui units, when in reach.</summary>
    [Hide] public Vector2? Pointer { get; private set; }
    MeshView? view; float wait;
    protected internal override bool InEditor => true;

    protected override void Apply()
    {
        Image?.Free(); Image = Texture.Canvas((int)MathF.Round(Pixels * Size.X / MathF.Max(.01f, Size.Y)), Pixels);
        view ??= Pane.Make(this, "Screen face"); view.Mesh = Mesh.Panel(Size.X, Size.Y); wait = 0;
        view.Material = Background.A >= 1 ? new Material(Color.Black, .12f) { GlowMap = Image, Glow = Color.White, GlowPower = Glow, Weathering = 0 }
            : new Material(Color.White, 1) { Look = Look.Unlit, Blend = Blend.Alpha, Map = Image, Color = new(Glow, Glow, Glow), Weathering = 0, NoShadow = true, TwoSided = true };
    }
    /// <summary>Draw with Ui.</summary>
    public virtual void Paint() => Show?.Invoke();
    public override void Draw()
    {
        if (Image == null || !Pane.Seen(Node, Size, twoSided: Background.A < 1)) return;
        Pointer = Reach > 0 && World.Playing ? Point() : null;
        if ((wait -= Time.Delta) > 0 && Pointer == null) return;
        wait = Interval; Ui.Canvas(Image, Paint, Background, Units, Pointer);
    }
    Vector2? Point()
    {
        var (from, along) = App.Captured ? (Camera.Eye.at, Vector3.Transform(Vector3.UnitZ, Camera.Eye.turn)) : Camera.Ray(Ui.Mouse);
        float away = Vector3.Dot(along, Node.Forward), t = Vector3.Dot(Position - from, Node.Forward) / (MathF.Abs(away) < 1e-5f ? 1e-5f : away);
        if (t <= 0 || t > Reach || Vector3.Dot(from - Position, Node.Forward) < 0) return null;
        var p = Node.ToLocal(from + along * t); float w = Size.X / 2, h = Size.Y / 2;
        return MathF.Abs(p.X) > w || MathF.Abs(p.Y) > h ? null : new Vector2(w - p.X, h - p.Y) * (Units / Size.Y);
    }
    protected override void Toggled(bool on) { if (view != null) view.Enabled = on; }
    public override void Stop() { Image?.Free(); Image = null; view?.Node.Destroy(); view = null; }
}

/// <summary>A real mirror. It faces its forward axis. Everything visible in it is drawn a second time, so switch off what nobody can see.</summary>
[Menu("Visual", "square-split-horizontal")]
public sealed class Mirror : Component
{
    public Vector2 Size { get; set { field = value; Changed(); } } = new(1, 2);
    /// <summary>Height of its picture in pixels.</summary>
    public int Pixels { get; set { field = value; Changed(); } } = 512;
    public Color Tint { get; set { field = value; Changed(); } } = new(.94f, .95f, .95f);
    /// <summary>1 is flat. More shows a wider view, like the curved mirrors of cars and shops.</summary>
    [Range(1, 6)] public float Wide { get; set; } = 1;
    /// <summary>Metres it can see.</summary>
    public float Far { get; set; } = 1500;
    /// <summary>Seconds between pictures. 0 draws one in every frame.</summary>
    public float Interval { get; set; }
    /// <summary>The picture of what it reflects, for a surface with its own shape. Left to right is as a camera behind the glass sees it.</summary>
    [Hide] public Texture? Image { get; private set; }
    /// <summary>Show no flat glass of its own, only make Image.</summary>
    public bool Hidden { get; set { field = value; Changed(); } }
    /// <summary>A material that shows such a picture as light, exactly as bright as the camera saw it.</summary>
    public static Material Glass(Texture image, Color? tint = null) => new(Color.Black, 1) { Reflectance = 0, GlowMap = image, Glow = tint ?? Color.White, GlowPower = 1, Weathering = 0, NoShadow = true };
    readonly Window window = new(); MeshView? view;
    protected internal override bool InEditor => true;

    protected override void Apply()
    {
        Image?.Free(); Image = Texture.Canvas((int)MathF.Round(Pixels * Size.X / MathF.Max(.01f, Size.Y)), Pixels, true);
        view ??= Pane.Make(this, "Glass"); view.Mesh = Mesh.Panel(Size.X, Size.Y, true); view.Enabled = !Hidden && running; view.Material = Glass(Image, Tint);
    }
    internal void Send()
    {
        if (Image == null || !running) { window.Close(); return; }
        var eye = Node.ToLocal(Camera.Eye.at);
        if (eye.Z <= 0 || !Pane.Seen(Node, Size)) { window.Close(); return; }
        window.Open(Image, Node, new(eye.X, eye.Y), eye.Z, Size * Wide, Far, Interval);
    }
    protected override void Toggled(bool on) { if (view != null) view.Enabled = on && !Hidden; if (!on) window.Close(); }
    public override void Stop() { window.Free(); Image?.Free(); Image = null; view?.Node.Destroy(); view = null; }
}

/// <summary>A hole to another place. Whatever goes in at the front of one comes out at the front of the other, with its speed. Link both ways with Exit.</summary>
[Menu("Gameplay", "door-open")]
public sealed class Portal : Component
{
    public Vector2 Size { get; set { field = value; Changed(); } } = new(1.4f, 2.4f);
    public Node? Exit { get; set; }
    public int Pixels { get; set { field = value; Changed(); } } = 900;
    public float Far { get; set; } = 1500;
    public Color Tint { get; set { field = value; Changed(); } } = Color.White;
    /// <summary>Called for everything that went through.</summary>
    public event Action<Node>? Through;
    Texture? image; readonly Window window = new(); MeshView? view; readonly Dictionary<Node, float> near = [];
    protected internal override bool InEditor => true;

    protected override void Apply()
    {
        image?.Free(); image = Texture.Canvas((int)MathF.Round(Pixels * Size.X / MathF.Max(.01f, Size.Y)), Pixels, true);
        view ??= Pane.Make(this, "Portal"); view.Mesh = Mesh.Panel(Size.X, Size.Y); view.Material = Mirror.Glass(image, Tint);
    }
    internal void Send()
    {
        var eye = Node.ToLocal(Camera.Eye.at);
        if (image == null || !running || Exit == null || eye.Z <= 0 || !Pane.Seen(Node, Size)) { window.Close(); return; }
        window.Open(image, Exit, new(-eye.X, eye.Y), eye.Z, Size, Far, 0);
    }
    static readonly Quaternion half = Maths.Yaw(180);
    /// <summary>Where a place in front of this portal is when seen from the exit.</summary>
    public Vector3 Map(Vector3 world) { var p = Node.ToLocal(world); return Exit!.ToWorld(new(-p.X, p.Y, -p.Z)); }
    public Quaternion Map(Quaternion turn) => Exit!.Rotation * half * Quaternion.Conjugate(Node.Rotation) * turn;
    Vector3 Turn(Vector3 v) => Vector3.Transform(v, Map(Quaternion.Identity));

    public override void Tick()
    {
        if (Exit == null) return;
        foreach (var body in World.All<Body>()) if (body.Kind == BodyKind.Dynamic) Watch(body.Node, body.Center, body, null);
        foreach (var c in World.All<Character>()) Watch(c.Node, c.Position + Vector3.UnitY * (c.Height * .5f), null, c);
        foreach (var n in near.Keys.Where(n => !n.Alive).ToList()) near.Remove(n);
    }
    void Watch(Node n, Vector3 at, Body? body, Character? walker)
    {
        var p = Node.ToLocal(at); bool inside = MathF.Abs(p.X) < Size.X / 2 && MathF.Abs(p.Y) < Size.Y / 2 && MathF.Abs(p.Z) < 3;
        if (!inside) { near.Remove(n); return; }
        if (near.TryGetValue(n, out float before) && before > 0 && p.Z <= 0)
        {
            near.Remove(n); var speed = Turn(body?.Velocity ?? walker!.Velocity); var spin = Turn(body?.Spin ?? default); var turn = Map(n.Rotation);
            if (walker != null) { var f = Vector3.Transform(Vector3.UnitZ, turn); turn = Maths.Yaw(MathF.Atan2(f.X, f.Z) / Maths.Degrees); } // people stay upright
            n.Teleport(Map(n.Position), turn);
            if (body != null) { body.Velocity = speed; body.Spin = spin; } else walker!.Velocity = speed;
            Through?.Invoke(n);
            return;
        }
        near[n] = p.Z;
    }
    protected override void Toggled(bool on) { if (view != null) view.Enabled = on; if (!on) window.Close(); }
    public override void Stop() { window.Free(); image?.Free(); image = null; view?.Node.Destroy(); view = null; }
}

/// <summary>A second camera whose view passes exactly through a rectangle.</summary>
sealed unsafe class Window
{
    ulong id; bool open;
    public void Open(Texture into, Node at, Vector2 eye, float behind, Vector2 size, float far, float every)
    {
        if (id == 0) id = Native.ara_eye_create();
        behind = MathF.Max(.02f, behind); var turn = at.Rotation; open = true;
        var v = new AraEye
        {
            canvas = into.Id, position = at.Position + Vector3.Transform(new(eye.X, eye.Y, -behind), turn), rotation = turn, near_plane = behind, far_plane = behind + far, fov = 1, every = every,
            window = new(-size.X / 2 - eye.X, size.X / 2 - eye.X, -size.Y / 2 - eye.Y, size.Y / 2 - eye.Y)
        };
        Native.ara_eye_set(id, &v);
    }
    public void Close() { if (!open) return; open = false; var v = new AraEye(); Native.ara_eye_set(id, &v); }
    public void Free() { if (id != 0) Native.ara_remove(id); id = 0; open = false; }
    internal static void SendAll()
    {
        foreach (var m in World.All<Mirror>()) m.Send();
        foreach (var p in World.All<Portal>()) p.Send();
        foreach (var c in World.All<Camera>()) c.SendImage();
    }
}

static class Pane
{
    public static MeshView Make(Component on, string name) { var n = on.Node.Spawn(name); n.Helper = true; return n.Add<MeshView>(v => v.Shadows = false); }
    /// <summary>In front of the camera, turned to it and not tiny.</summary>
    public static bool Seen(Node n, Vector2 size, bool twoSided = false)
    {
        var to = n.Position - Camera.Eye.at; float reach = size.Length() / 2, away = to.Length();
        return Vector3.Dot(to, Vector3.Transform(Vector3.UnitZ, Camera.Eye.turn)) > -reach && away < reach * 400 && (twoSided || Vector3.Dot(to, n.Forward) < reach);
    }
}
