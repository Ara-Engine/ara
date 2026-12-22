/// <summary>A supercar made of the parts in Car.fbx: paint, wheels, a wing that works as an airbrake, lights, sounds and damage.</summary>
[Menu("Coast", "car")]
public sealed class Car : Component
{
    /// <summary>Body colours with the share of metal flakes in each.</summary>
    public static readonly (string name, Color color, float flakes)[] Paints =
    [
        ("Storm grey", new(.22f, .228f, .24f), .8f), ("Papaya", new(.85f, .20f, .004f), .15f), ("Silica white", new(.62f, .63f, .62f), .05f), ("Amaranth red", new(.42f, .008f, .016f), .55f),
        ("Ludus blue", new(.012f, .12f, .42f), .6f), ("Lantana purple", new(.13f, .016f, .22f), .65f), ("Aztec gold", new(.55f, .30f, .035f), .75f), ("Racing green", new(.012f, .16f, .085f), .6f)
    ];
    public const float Axle = 2.67f / 2; // the model's origin lies under the front axle

    [Range(0, 7)] public int Paint { get; set; }
    /// <summary>Driven with keyboard or gamepad, and heard from inside.</summary>
    public bool Player { get; set; }
    [Hide] public string Name { get; set; } = "";
    [Hide] public Vehicle Vehicle { get; private set; } = null!;
    /// <summary>0 lies flat, 1 stands up as an airbrake.</summary>
    [Hide] public float Wing { get; private set; }
    /// <summary>Night, rain or fog: the lamps are on.</summary>
    [Hide] public bool Lamps { get; set; } = true;
    protected override bool InEditor => true;

    static Model? parts;
    static Material Fitting(string name, Color c, float roughness, float metal = 0) => new(c, roughness, metal) { Name = name };
    static Material Lamp(string name, Color c, float power) => new(new Color(c.R * .3f, c.G * .3f, c.B * .3f), .2f) { Name = name, Glow = c, GlowPower = power };
    /// <summary>Dipped beam: brightest just under a soft edge, and so much less towards the bumper that the road is lit evenly.</summary>
    static Texture Pattern => pattern ??= Texture.Paint(256, 256, (u, v) =>
    {
        float x = (u - .5f) * 2, y = v - .5f, down = MathF.Pow(.035f / MathF.Max(y, .035f), 1.9f), l = Maths.Smooth(-.012f, .03f, y) * down * MathF.Exp(-x * x * 5) * Maths.Smooth(1, .8f, new Vector2(x, y * 2).Length()); return new(l, l, l);
    }, false);
    static Texture? pattern;
    static readonly Color Red = new(1, .06f, .03f);

    /// <summary>The file names its materials but leaves them white. They get their looks here, once for all cars.</summary>
    public static Model Body => Parts();
    static Model Parts()
    {
        if (parts != null) return parts;
        var m = Model.Load("Car/Car.fbx")!; Color G(float v) => new(v, v, v * 1.03f);
        Material Image(string file, float roughness, float cutout = 0) => new(Color.White, roughness) { Map = Texture.Load($"Car/{file}.png"), Cutout = cutout, Name = file };
        var grille = Image("Hex", .4f, .5f); grille.Color = G(.32f); grille.Tiling = new(46, 26.6f); grille.TwoSided = true;
        Material Pane(string name, Color c, float alpha) => new(c.Fade(alpha), .02f) { Blend = Blend.Alpha, Reflectance = .06f, NoShadow = true, Name = name };
        (string, Material)[] looks =
        [
            ("BadgeCar", new Material(Color.White, .4f) { Surface = "Badge", Cutout = .5f, Name = "Badge" }.Bind(0, Texture.Load("Car/Badge.png"))), ("Black", Fitting("Gloss black", G(.03f), .1f)), ("Matte", Fitting("Matte black", G(.07f), .68f)), ("Grille", grille), ("GrilleFine", Fitting("Fine grille", G(.05f), .6f)),
            ("Carbon", new(G(.11f), .32f, .2f) { Look = Look.Clearcoat, Clearcoat = 1, ClearcoatRoughness = .05f, Name = "Carbon" }), ("Chrome", Fitting("Exhaust", new(.75f, .72f, .69f), .16f, 1)),
            ("Rubber", Surfaces.Rubber()), ("Rim", Fitting("Rim", G(.25f), .32f, .85f)), ("Disc", Fitting("Disc", G(.4f), .4f, .8f)), ("Caliper", new(new Color(1, .40f, .01f), .25f) { Look = Look.Clearcoat, Clearcoat = 1, Name = "Caliper" }),
            ("Interior", new(G(.08f), .65f) { Weathering = 0 }), ("Alcantara", new(G(.1f), .9f) { Weathering = 0 }), ("Accent", new(new Color(.70f, .13f, .015f), .6f) { Weathering = 0 }), ("Display", new(G(.02f), .2f) { Weathering = 0, Glow = new(.35f, .6f, .9f), GlowPower = 0 }),
            ("MirrorGlass", Fitting("Mirror", G(.92f), .03f, 1)), ("Reflector", Fitting("Reflector", G(.86f), .14f, 1)), ("HeadLED", Lamp("Headlight", new(1, .97f, .92f), 40)), ("DRL", Lamp("Running light", new(1, .97f, .92f), 10)),
            ("Glass", Pane("Side glass", G(.05f), .72f)), ("Windscreen", Pane("Windscreen", G(.05f), .34f)), ("LampGlass", Pane("Lamp glass", G(.1f), .12f)), ("TailLens", Pane("Tail lens", new(.3f, 0, 0), .4f))
        ];
        foreach (var (name, material) in looks) m.Dress(name, material);
        return parts = m;
    }

    MeshView body = null!, wing = null!; Node steering = null!; readonly Node[] calipers = new Node[4]; readonly List<Light> beams = [], stops = [];
    Material tail = null!, brake = null!; Vector3 wingAt; float turned;

    public override void Start()
    {
        var m = Parts(); tail = Lamp("Tail light", Red, 3); brake = Lamp("Stop light", Red, 0);
        var look = Paints[Math.Clamp(Paint, 0, Paints.Length - 1)]; var plate = new Material(Color.White, .35f) { Map = Texture.Load($"Car/Plate{Math.Clamp(Paint, 0, 7)}.png") };
        (Material, Material)[] own = [(m.Material("Paint")!, Surfaces.CarPaint(look.color, look.flakes)), (m.Material("Plate")!, plate), (m.Material("TailLED")!, tail), (m.Material("StopLED")!, brake)];
        Node At(string name, Node parent, Vector3 at) { var n = parent.Spawn(name, at); n.Helper = true; return n; }
        MeshView Show(Node on, string part) => on.Add<MeshView>(v => v.Mesh = m.Find(part)!.Mesh!.With(own));

        body = Show(At("Body", Node, new(0, 0, Axle)), "Body");
        wingAt = new(0, .945f, Axle - 3.06f); wing = Show(At("Wing", Node, wingAt), "Wing");
        steering = At("Steering wheel", Node, new(-.38f, .70f, Axle - .80f)); Show(steering, "Steering");

        Node.Add<Body>(b =>
        {
            b.Kind = BodyKind.Dynamic; b.Layer = Layers.Vehicles; b.Fast = true; b.Friction = .22f; b.Bounce = .08f;
            b.Shapes = [Shape.Box(new(1.92f, .44f, 4.42f)).At(new(0, .47f, .15f)), Shape.Box(new(1.34f, .50f, 1.9f)).At(new(0, .90f, -.35f))];
        });
        Vehicle = Node.Add<Vehicle>(v =>
        {
            v.Axles(1.64f, 2.67f); v.Mass = 1469; v.Power = 552; v.TopSpeed = 334; v.Gears = 7; v.MaxRpm = 8500; v.ShiftTime = .07f; v.CenterHeight = .43f; v.Balance = .43f; v.Drag = .98f; v.Downforce = .58f; v.SteerLock = 30;
            for (int i = 0; i < 4; ++i)
            {
                bool front = i < 2; int side = i % 2 == 0 ? -1 : 1; var w = v.Wheels[i]; (w.Radius, w.Width, w.Grip, w.WetGrip, w.Spring) = (front ? .327f : .3455f, front ? .245f : .305f, 1.54f, 1.02f, 2.2f); w.Mount.Y = w.Radius;
                w.View = At("Wheel " + (front ? "front " : "rear ") + (side < 0 ? "left" : "right"), Node, w.Mount); var hub = new Vector3((front ? .955f : .951f) * side - w.Mount.X, 0, 0);
                foreach (bool turns in (bool[])[true, false])
                {
                    var on = turns ? w.View : calipers[i] = At("Caliper", Node, w.Mount); var n = At(turns ? "Rim and tyre" : "Caliper", on, hub); n.LocalScale = new(side, 1, 1);
                    Show(n, (turns ? "Wheel" : "Caliper") + (front ? "F" : "R"));
                }
            }
        });
        foreach (float x in (float[])[-.62f, .62f])
        {
            var n = At("Headlight", Node, new(x, .60f, Axle + .72f)); n.LocalRotation = Maths.Angles(1.5f, x * 3);
            beams.Add(n.Add<Light>(l => { l.Kind = LightKind.Spot; l.Color = new(1, .95f, .88f); l.Power = 300; l.Range = 140; l.Angle = 64; l.Edge = .9f; l.Mask = Pattern; l.Beam = .004f; }));
        }
        foreach (float x in (float[])[-.64f, .64f])
        {
            var n = At("Stop light", Node, new(x, .74f, -2.2f)); n.LocalRotation = Maths.Yaw(180);
            stops.Add(n.Add<Light>(l => { l.Kind = LightKind.Spot; l.Angle = 165; l.Edge = 0; l.Color = Red; l.Power = 0; l.Range = 7; l.Radius = .12f; }));
        }
        if (!World.Playing) return;
        Node.Add<WheelFx>(); Node.Add<EngineSound>(s => s.Player = Player); Node.Add<Dents>(d => d.Softness = .8f);
        if (Player) Node.Add<Driver>();
    }

    public override void Frame()
    {
        if (steering == null) return;
        var v = Vehicle; float dt = Time.Delta; bool braking = v.Brake > .02f && v.Gear > 0 || v.Handbrake;
        for (int i = 0; i < 4; ++i) { var w = v.Wheels[i]; calipers[i].LocalPosition = w.View!.LocalPosition; calipers[i].LocalRotation = Maths.Yaw(w.SteerAngle / Maths.Degrees); }
        turned = Maths.Damp(turned, v.Steer, 14, dt); steering.LocalRotation = Maths.Angles(22, 0, 0) * Maths.Angles(0, 0, -turned * 170);
        // The wing rises with speed and stands up when braking hard.
        float raise = v.Brake > .5f && v.Kph > 95 ? 1 : Maths.Smooth(60, 160, v.Kph) * .13f; Wing = Maths.Damp(Wing, raise, 12, dt);
        wing.Node.LocalRotation = Maths.Angles(-46 * Wing, 0, 0); wing.Node.LocalPosition = wingAt + Vector3.UnitY * (.075f * Wing);
        tail.GlowPower = braking ? 22 : Lamps ? 5 : 1; brake.GlowPower = braking ? 30 : 0; foreach (var l in stops) l.Power = braking ? 1.6f : 0;
        foreach (var b in beams) b.Enabled = Lamps;
    }
}
