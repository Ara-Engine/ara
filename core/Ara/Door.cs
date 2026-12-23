namespace Ara;

public enum DoorKind { /// <summary>One leaf that swings away from whoever opens it.</summary>
    Hinged, /// <summary>Two leaves that swing.</summary>
    Double, /// <summary>One leaf that slides into the wall.</summary>
    Sliding, /// <summary>Two leaves that slide apart.</summary>
    Lift }

/// <summary>A door that people can open, walkers open for themselves, and that keeps out sight, sound and shots while it is shut. Its node stands on the floor in the middle of the opening and faces through it.
/// Building puts them where you ask for one.</summary>
[Menu("Gameplay", "door-open")]
public sealed class Door : Component
{
    public DoorKind Kind { get; set { field = value; Changed(); } }
    /// <summary>Width and height of the opening.</summary>
    public Vector2 Size { get; set { field = value; Changed(); } } = new(.95f, 2.1f);
    public Material? Material { get; set { field = value; Changed(); } }
    /// <summary>Open or shut. Changing it moves the leaves.</summary>
    public bool Open { get; set { if (field == value) return; field = value; if (stands) { Swung(); } } }
    /// <summary>Nobody can open it, walkers look for another way, and trying raises Tried. A door that is open stays open.</summary>
    public bool Locked { get; set { if (field == value) return; field = value; if (stands) Nav.Clear(Position, 2); } }
    /// <summary>Unlocks it for whoever has what it takes: door.Key = who => who.Get&lt;Player&gt;()!.HasCard.</summary>
    [Hide] public Func<Node, bool>? Key { get; set; }
    /// <summary>Opens for everybody who comes near, and shuts behind them.</summary>
    public bool Automatic { get; set; }
    /// <summary>Seconds after which it shuts by itself, 0 for never. Doors that a walker opened always do.</summary>
    public float Shuts { get; set; }
    /// <summary>Degrees it swings open.</summary>
    [Range(30, 170)] public float Swing { get; set; } = 98;
    /// <summary>Seconds it takes.</summary>
    [Range(.1f, 5)] public float Seconds { get; set; } = .75f;
    /// <summary>Sounds for opening, shutting and a lock that holds. Empty is silent.</summary>
    public string Sound { get; set; } = "engine/sounds/door";
    public string Rattle { get; set; } = "engine/sounds/hit_metal";
    /// <summary>It was locked when somebody tried.</summary>
    public event Action<Node>? Tried;
    /// <summary>It began to open or to shut, see Open.</summary>
    public event Action? Moved;
    /// <summary>0 shut, 1 open.</summary>
    [Hide] public float Ajar { get; private set; }
    protected internal override bool InEditor => true;
    readonly List<(Node node, float side)> leaves = []; Usable? use; bool stands; float way = 1, wait, look;

    public override void Start()
    {
        stands = true; Ajar = Open ? 1 : 0; Make();
        if (App.Editing && !World.Playing) return;
        use = Node.Need<Usable>(); use.Used += Try; use.Ready = () => !Automatic || Locked; use.Text = Verb;
    }
    public override void Stop() { stands = false; Clear(); }
    protected override void Apply() { if (stands && !First) { Clear(); Make(); } }
    void Clear() { foreach (var (n, _) in leaves) n.Destroy(); leaves.Clear(); }
    string Verb => Language.Say(Open ? "Close door" : "Open door");
    bool Slides => Kind is DoorKind.Sliding or DoorKind.Lift;
    void Make()
    {
        bool pair = Kind is DoorKind.Double or DoorKind.Lift; float wide = pair ? Size.X / 2 : Size.X;
        for (int i = 0; i < (pair ? 2 : 1); ++i)
        {
            float side = i == 0 ? 1 : -1; var n = Node.Spawn("Leaf"); n.Helper = true; leaves.Add((n, side));
            var leaf = new Vector3(wide - .008f, Size.Y - .012f, .042f); var middle = new Vector3(side * wide / 2, Size.Y / 2 + .002f, 0); // the hinge is at the origin of the leaf
            n.Add<MeshView>(v => v.Mesh = Mesh.Build(b => Leaf(b, leaf, middle, side, pair)));
            n.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Layer = Layers.Doors; b.Shapes = [Shape.Box(leaf).At(middle)]; });
        }
        Pose();
    }
    void Leaf(MeshBuilder b, Vector3 size, Vector3 at, float side, bool pair)
    {
        float w = size.X, h = size.Y, thick = size.Z, foot = at.Y - h / 2;
        if (Slides)
        {
            b.Part(Material ?? Surfaces.Metal(rust: .001f, brushed: .6f, polish: .4f)).RoundBox(at, size, .003f, 2);
            b.Part(new Material("#23262a", .5f, .6f)); foreach (int f in (int[])[-1, 1]) b.Box(at + new Vector3(-side * (w / 2 - .09f), -h / 2 + 1.05f, f * (thick / 2 + .001f)), new(.035f, .32f, .006f)); return;
        }
        // Framed like a joiner does it: posts that run through, rails between them, and panels that sit loose in the frame. The grain follows each piece
        Material up = Material ?? Surfaces.Wood(plank: -1, length: -2, varnish: .5f, color: "#a98a70"), across = Material ?? Surfaces.Wood(plank: -1, length: 2, varnish: .5f, color: "#a98a70");
        float post = MathF.Min(.105f, w * .2f), lockAt = .96f; bool halves = w > .72f; float inner = w - post * 2;
        b.Part(up); foreach (int s in (int[])[-1, 1]) b.RoundBox(at + new Vector3(s * (w - post) / 2, 0, 0), new(post, h, thick), .003f, 2);
        (float low, float high)[] rails = [(0, .2f), (lockAt - .075f, lockAt + .075f), (h - .11f, h)];
        b.Part(across); foreach (var (low, high) in rails) b.RoundBox(new(at.X, foot + (low + high) / 2, 0), new(inner + .002f, high - low, thick - .001f), .003f, 2);
        for (int i = 0; i < 2; ++i)
        {
            float low = foot + rails[i].high, tall = rails[i + 1].low - rails[i].high, y = low + tall / 2;
            if (halves) b.Part(up).RoundBox(new(at.X, y, 0), new(.09f, tall + .002f, thick - .001f), .003f, 2);
            foreach (float x in halves ? (float[])[-1, 1] : [0])
            {
                float wide = halves ? (inner - .09f) / 2 : inner, mid = at.X + x * (.09f + wide) / 2;
                b.Part(up).Box(new(mid, y, 0), new(wide + .01f, tall + .01f, .026f)); b.RoundBox(new(mid, y, 0), new(wide - .07f, tall - .07f, .037f), .0055f, 2); // thin panels would let lamps through
                foreach (int f in (int[])[-1, 1]) foreach (int s in (int[])[-1, 1])
                { b.RoundBox(new(mid + s * (wide / 2 - .005f), y, f * .014f), new(.012f, tall, .012f), .005f, 2); b.RoundBox(new(mid, y + s * (tall / 2 - .005f), f * .014f), new(wide, .012f, .012f), .005f, 2); }
            }
        }
        if (pair) b.Part(up).RoundBox(new(at.X + side * w / 2, at.Y, side * (thick / 2 + .003f)), new(.04f, h, .012f), .004f, 2); // covers the gap to the other leaf
        b.Part(new Material("#d2ae66", .24f, 1) { Name = "Handle" }); float hold = at.X + side * (w / 2 - post / 2), grip = foot + 1.02f;
        foreach (int f in (int[])[-1, 1])
        {
            float z = f * thick / 2; b.RoundBox(new(hold, grip - .03f, z), new(.042f, .21f, .010f), .004f, 2);
            b.Tube([new(hold, grip, z), new(hold, grip, z + f * .046f), new(hold - side * .012f, grip, z + f * .056f), new(hold - side * .03f, grip, z + f * .058f), new(hold - side * .115f, grip - .003f, z + f * .054f)], i => i < 2 ? .0095f : .0085f, 12);
            b.Ball(new(hold, grip - .095f, z + f * .004f), .008f, 10);
        }
        foreach (float y in (float[])[.18f, h * .5f, h - .18f]) foreach (int f in (int[])[-1, 1]) b.Cylinder(new(at.X - side * (w / 2 + .001f), foot + y, f * (thick / 2 + .003f)), .006f, .006f, .09f, 10); // hinges
    }
    void Pose()
    {
        float k = Maths.Smooth(0, 1, Ajar);
        foreach (var (n, side) in leaves)
        {
            float wide = Kind is DoorKind.Double or DoorKind.Lift ? Size.X / 2 : Size.X; var hinge = new Vector3(-side * Size.X / 2, 0, 0);
            if (Slides) n.LocalPosition = hinge - new Vector3(side * (wide - .06f) * k, 0, 0); else { n.LocalPosition = hinge; n.LocalRotation = Maths.Yaw(side * way * Swing * k); }
        }
    }
    void Swung() { if (Sound != "") Ara.Sound.Play(Sound, Middle, .7f, Rng.Game.Range(.94f, 1.06f), 24); wait = Shuts; if (use != null) use.Text = Verb; Moved?.Invoke(); }
    Vector3 Middle => Position + Vector3.UnitY * (Size.Y / 2);
    /// <summary>Somebody wants through, or wants it shut. Opens away from them. False when it is locked for them.</summary>
    public bool Push(Node who)
    {
        if (Locked && !Open) { if (Key?.Invoke(who) == true) Locked = false; else { if (Rattle != "") Ara.Sound.Play(Rattle, Middle, .35f, 1.5f, 14); Tried?.Invoke(who); return false; } }
        if (!Open && Ajar < .02f) way = Vector3.Dot(who.Position - Position, Node.Forward) > 0 ? 1 : -1; // forward is +Z, and a positive turn takes the leaf to the back
        Open = !Open; return true;
    }
    void Try(Node who) => Push(who);
    public override void Tick()
    {
        if (!World.Playing) return;
        if ((look -= Time.Step) <= 0)
        {
            // Walkers do not know what a door is. It opens before they would run into it
            look = .15f; Node? comes = null;
            if (!Locked) foreach (var c in World.All<Character>())
            {
                var p = c.Position - Position; if (MathF.Abs(p.Y) > 1.5f || p.Flat().Length() > Size.X / 2 + 1.3f) continue;
                if (Automatic || c.Node.Get<Walker>() is { Goal: not null } && Vector3.Dot(c.Velocity.Flat(), -p.Flat()) > -.1f) { comes = c.Node; break; }
            }
            if (comes != null) { if (!Open) Push(comes); wait = MathF.Max(Shuts, 1.6f); }
        }
        if (Open && wait > 0 && (wait -= Time.Step) <= 0) { if (Blocked) wait = .5f; else Open = false; }
        float to = Open ? 1 : 0; if (Ajar == to) return;
        Ajar = Ajar < to ? MathF.Min(to, Ajar + Time.Step / Seconds) : MathF.Max(to, Ajar - Time.Step / Seconds); Pose();
    }
    /// <summary>Somebody stands in the way of the leaves.</summary>
    bool Blocked => World.All<Character>().Any(c => Vector3.Distance(c.Position.Flat(), Position.Flat()) < Size.X / 2 + .35f && MathF.Abs(c.Position.Y - Position.Y) < 1.5f);

    /// <summary>Whoever looks for a way goes through every door that opens for them.</summary>
    internal static void Aside(bool aside) { foreach (var d in World.All<Door>()) if (!d.Locked) foreach (var (n, _) in d.leaves) if (n.Get<Body>() is { Handle: not 0 } b) Native.ara_body_motion(b.Handle, 1, aside ? Layers.Zones : Layers.Doors, Layers.All, 1); }
    public override void Guide() => Sketch.Box(new(0, Size.Y / 2, 0), new(Size.X, Size.Y, .1f), Node.Matrix, new(.5f, .85f, 1), 1);
}

public enum FixtureKind { /// <summary>A flat glowing panel in the ceiling, for offices and hospitals.</summary>
    Panel, /// <summary>A long tube under the ceiling, for cellars, garages and factories.</summary>
    Tube, /// <summary>A lamp with a shade that hangs from the ceiling.</summary>
    Pendant, /// <summary>A small spotlight in the ceiling.</summary>
    Spot, /// <summary>A naked bulb on a wire.</summary>
    Bulb }

/// <summary>A lamp that one can see, with the light it gives. Its node is where it is fixed to the ceiling.</summary>
[Menu("Light", "lamp-ceiling")]
public sealed class Fixture : Component
{
    public FixtureKind Kind { get; set { field = value; Changed(); } }
    public Color Color { get; set { field = value; Changed(); } } = "#ffe2bd";
    /// <summary>1 lights the floor below it like a room in the evening.</summary>
    [Range(0, 5)] public float Bright { get; set { field = value; Changed(); } } = 1;
    /// <summary>Metres down to the floor. It decides how strong the light is.</summary>
    public float Height { get; set { field = value; Changed(); } } = 2.7f;
    /// <summary>Metres that its light goes.</summary>
    public float Range { get; set { field = value; Changed(); } } = 7;
    /// <summary>Metres that a Pendant or Bulb hangs down.</summary>
    public float Hang { get; set { field = value; Changed(); } } = .7f;
    public bool On { get; set { field = value; Glow(); } } = true;
    /// <summary>How badly the contact is: 0 burns steadily, 1 is mostly dark.</summary>
    [Range(0, 1)] public float Flicker { get; set { field = value; Glow(); } }
    /// <summary>The light itself, for settings of its own.</summary>
    [Hide] public Light? Light { get; private set; }
    protected internal override bool InEditor => true;
    Node? body; Material? glass; float full, now = 1, next; Rng dice = new(1);

    public override void Start() => Make();
    public override void Stop() { body?.Destroy(); body = null; Light = null; }
    protected override void Apply() { if (!First) { body?.Destroy(); Make(); } }
    void Make()
    {
        dice = new((ulong)(int)(Position.X * 71 + Position.Z * 131 + Position.Y * 17)); body = Node.Spawn("Lamp"); body.Helper = true; bool hangs = Kind is FixtureKind.Pendant or FixtureKind.Bulb;
        float low = hangs ? Hang : Kind == FixtureKind.Tube ? .12f : .03f, down = MathF.Max(.8f, Height - low); full = 5.5f * down * down * Bright * (Kind switch { FixtureKind.Spot => 1.6f, FixtureKind.Panel => 1.1f, FixtureKind.Tube => 1, _ => 1 });
        glass = new Material("#f4f1ea", .4f) { Name = "Lamp glass", Weathering = 0, NoShadow = true }; // no shadow, so that bounced light does not count it on top of the Light
        var steel = new Material(Kind == FixtureKind.Pendant ? "#1f2326" : "#d6d8d8", .45f, Kind == FixtureKind.Pendant ? .3f : 0) { Name = "Lamp" };
        var mesh = Mesh.Build(b =>
        {
            b.Detail = false;
            switch (Kind)
            {
                case FixtureKind.Panel: b.Part(steel).RoundBox(new(0, -.012f, 0), new(1.24f, .05f, .34f), .006f, 2); b.Part(glass).Box(new(0, -.036f, 0), new(1.18f, .006f, .28f)); break;
                case FixtureKind.Tube: b.Part(steel).RoundBox(new(0, -.03f, 0), new(1.3f, .06f, .09f), .01f, 2); foreach (int i in (int[])[-1, 1]) b.RoundBox(new(i * .62f, -.085f, 0), new(.03f, .07f, .05f), .006f, 2); b.Part(glass).Tube([new(-.605f, -.1f, 0), new(.605f, -.1f, 0)], _ => .016f, 14); break;
                case FixtureKind.Spot: b.Part(steel).Lathe(default, [new(.075f, 0), new(.075f, -.012f), new(.055f, -.014f), new(.045f, .02f)], 28); b.Part(glass).Cylinder(new(0, -.002f, 0), .045f, .045f, .006f, 24); break;
                case FixtureKind.Pendant:
                    b.Part(steel).Cylinder(new(0, -.012f, 0), .05f, .05f, .024f, 20); b.Tube([new(0, 0, 0), new(0, -Hang + .16f, 0)], _ => .004f, 6);
                    b.Lathe(default, [new(.028f, -Hang + .17f), new(.034f, -Hang + .10f), new(.10f, -Hang + .06f), new(.19f, -Hang - .06f), new(.185f, -Hang - .062f), new(.095f, -Hang + .052f), new(.0f, -Hang + .07f)], 36); b.Part(glass).Ball(new(0, -Hang, 0), .045f, 20); break;
                case FixtureKind.Bulb: b.Part(new Material("#1b1b1c", .6f) { Name = "Wire" }).Tube([new(0, 0, 0), new(0, -Hang + .08f, 0)], _ => .0035f, 6); b.Cylinder(new(0, -Hang + .06f, 0), .017f, .017f, .05f, 14); b.Part(glass).Ball(new(0, -Hang, 0), .034f, 20); break;
            }
        });
        body.Add<MeshView>(v => { v.Mesh = mesh; v.Shadows = Kind == FixtureKind.Pendant; });
        var lamp = body.Spawn("Light", new(0, -low - (Kind is FixtureKind.Pendant ? .05f : .02f), 0)); lamp.LocalRotation = Maths.Angles(90, 0); // they shine along their forward axis
        Light = lamp.Add<Light>(l =>
        {
            l.Kind = Kind switch { FixtureKind.Panel or FixtureKind.Tube => LightKind.Area, FixtureKind.Bulb => LightKind.Point, _ => LightKind.Spot }; l.Range = Range + Height * .5f; l.Color = Color; l.Shadows = true;
            l.Angle = Kind == FixtureKind.Spot ? 70 : 150; l.Edge = Kind == FixtureKind.Spot ? .35f : .2f; l.Radius = Kind == FixtureKind.Spot ? .04f : .05f; l.Panel = Kind == FixtureKind.Tube ? new(1.2f, .05f) : new(1.18f, .28f);
        });
        Glow();
    }
    void Glow()
    {
        if (Light == null || glass == null) return; float k = On ? now : 0; Light.Power = full * k; Light.Enabled = k > .01f;
        glass.Glow = Color; glass.GlowPower = k * MathF.Sqrt(Bright) * (Kind is FixtureKind.Panel ? 5 : 12);
    }
    public override void Tick()
    {
        if (Flicker <= 0 || !On || (next -= Time.Step) > 0) { if (Flicker <= 0 && now != 1) { now = 1; Glow(); } return; }
        // Long steady stretches, then a burst of short breaks
        bool dark = dice.Chance(.25f + Flicker * .6f); now = dark ? dice.Range(0, .25f) : dice.Range(.75f, 1); next = dice.Chance(.55f) ? dice.Range(.02f, .12f) : dice.Range(.2f, 2.2f) * (dark ? Flicker : 1.2f - Flicker); Glow();
    }
}
