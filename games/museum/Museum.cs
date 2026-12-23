/// <summary>The house and what stands in it: six rooms in two circles, so that there is always a second way around.</summary>
static class Museum
{
    public static Building House = null!; public static Door Exit = null!;
    /// <summary>The rooms with a clock.</summary>
    public static readonly string[] Clocks = ["armoury", "paintings", "clocks", "animals", "store"];
    static readonly Material brass = new("#b08a4a", .28f, 1), dark = Surfaces.Marble("#2b2a2c", slab: 4, polish: .7f, vein: "#6d6a66"), wood = Surfaces.Wood(plank: .4f, varnish: .8f, color: "#4b2f1e"), gilt = new("#a47b32", .34f, .9f), rope = Surfaces.Fabric("#5e1218", fuzz: .5f), crate = Surfaces.Wood(plank: .14f, weather: .4f, color: "#8b7048");
    static Camera? eye;

    public static void Build()
    {
        House = World.Building(default, b =>
        {
            b.Height = 3.6f; b.Cornice = .12f; b.Rail = 1; b.Skirting = .14f; b.Lower = Surfaces.Wood(plank: .16f, length: -2, varnish: .5f, color: "#3d291c"); b.Outside = Surfaces.Brick("#5b3a30"); b.Trim = Surfaces.Paint("#2e2119", wear: .001f, gloss: .5f, dirt: .001f);
            b.Floor = Surfaces.Marble("#c9c2b4", slab: .6f, polish: .6f, second: "#34322f"); b.Ceiling = Surfaces.Plaster("#8f897c");
            b.Room("hall", 0, 0, 10, 9, 4.6f, Surfaces.Wallpaper("#4a2a2a", "#5d3936")); b.Room("paintings", 10, 0, 9, 9, wall: Surfaces.Wallpaper("#24453c", "#31564b"), floor: Surfaces.Wood(plank: .12f, varnish: .7f, color: "#7a5232"));
            b.Room("armoury", -9, 0, 9, 9, wall: Surfaces.Plaster("#5b4a40")); b.Room("animals", 0, 9, 10, 9, 4.6f, Surfaces.Wallpaper("#5a5136", "#6b6145")); b.Room("clocks", 10, 9, 9, 9, wall: Surfaces.Wallpaper("#27324a", "#354360"), floor: Surfaces.Wood(plank: .12f, varnish: .7f, color: "#6a4a30"));
            b.Room("store", -9, 9, 9, 9, wall: Surfaces.Brick("#77675c"), floor: Surfaces.Concrete(color: "#77746e"));
            b.Door("hall", Side.South, 1.9f, 2.6f, kind: DoorKind.Double).Locked = true; b.Gap("hall", "paintings", 2.6f, 2.9f); b.Door("hall", "armoury", 1.7f, 2.4f, kind: DoorKind.Double); b.Door("hall", "animals", 1.7f, 2.4f, kind: DoorKind.Double);
            b.Door("paintings", "clocks"); b.Door("clocks", "animals"); b.Door("animals", "store"); b.Door("armoury", "store"); Exit = null!; exit = b.Door("store", Side.West, 1.1f);
            foreach (float at in (float[])[2, 8]) { b.Window("hall", Side.South, 1.4f, 2.4f, .7f, at); b.Window("animals", Side.North, 1.4f, 2.4f, .7f, at); }
            b.Window("armoury", Side.South, 1.4f, 1.9f, .8f, 2.2f); b.Window("armoury", Side.South, 1.4f, 1.9f, .8f, 6.8f); b.Window("paintings", Side.South, 1.4f, 1.9f, .8f); b.Window("clocks", Side.East, 1.4f, 1.9f, .8f); b.Window("store", Side.North, 1.2f, .7f, 2.2f);
            foreach (var (room, kind, bright) in new[] { ("hall", FixtureKind.Pendant, .3f), ("paintings", FixtureKind.Spot, .6f), ("armoury", FixtureKind.Spot, .25f), ("animals", FixtureKind.Pendant, .2f), ("clocks", FixtureKind.Pendant, .25f), ("store", FixtureKind.Bulb, .14f) }) b.Light(room, room == "store" ? 1 : 2, 1, kind, "#ffd6a0", bright);
        });
        Exit = exit.Door; Exit.Locked = true; Exit.Tried += _ => Screens.Say("Bolted. It opens when all the clocks run.", 4);
        foreach (var f in House.Fixtures()) f.Flicker = .12f;
        Hall(); Armoury(); Paintings(); Animals(); Store(); ClockRoom();
        Street(); World.Spawn("Noises").Add<StraySounds>(s => { s.Names = ["engine/sounds/hit_wood", "engine/sounds/drip", "engine/sounds/slide"]; s.Gap = 14; s.Near = 6; s.Far = 16; s.Gain = .45f; });
    }
    static Opening exit = null!;

    /// <summary>What one sees through the windows: a wet street, its lamps, and the wall of a garden.</summary>
    static void Street()
    {
        var iron = new Material("#15171a", .5f, .6f); var post = Mesh.Build(b => { b.Part(iron); b.Cylinder(new(0, .2f, 0), .14f, .1f, .4f); b.Cylinder(new(0, 2.2f, 0), .05f, .04f, 3.8f); b.Box(new(0, 4.62f, 0), new(.4f, .04f, .4f)); b.Part(Material.Light("#ffc27a", 9)); b.Box(new(0, 4.35f, 0), new(.24f, .42f, .24f)); });
        foreach (var at in (Vector3[])[new(-5.5f, 0, -4.4f), new(3.6f, 0, -4.4f), new(14.5f, 0, -4.4f), new(23.5f, 0, 14), new(5.5f, 0, 22.4f)])
        {
            World.Show(post, null, at, null, BodyKind.Static, "Street lamp").Get<MeshView>()!.Shadows = false; World.Spawn<Light>(at + Vector3.UnitY * 4.35f, l => { l.Color = "#ffb469"; l.Power = 240; l.Range = 22; l.Shadows = true; l.Radius = .12f; });
        }
        var wall = new Material("#0d110d", 1); foreach (var (x, z, w, d) in new[] { (5f, -11f, 60f, .4f), (5f, 29f, 60f, .4f), (-20f, 9f, .4f, 40f), (30f, 9f, .4f, 40f) }) World.Box(new(x, 1.5f, z), new(w, 3, d), wall);
    }
    static void Hall()
    {
        World.Show(Mesh.Box(new(1.8f, .014f, 8.2f)), rope, House.Place("hall") + Vector3.UnitY * .012f, name: "Carpet"); Sign("hall", Side.West, 0, "ARMOURY"); Sign("hall", Side.North, 0, "ANIMALS"); Sign("hall", Side.East, 0, "PAINTINGS", 3.1f);
        var desk = House.Place("hall", .62f, -.3f); World.Show(Mesh.Build(b => { b.Part(wood); b.Box(new(0, .5f, 0), new(1.9f, 1, .7f)); b.Box(new(0, 1.03f, 0), new(2.06f, .06f, .82f)); for (int i = -1; i <= 1; ++i) b.Box(new(i * .6f, .52f, .355f), new(.5f, .74f, .03f)); }), null, desk, Maths.Yaw(-90), BodyKind.Static, "Desk");
        World.Show(Mesh.Build(b => { b.Part(brass); b.Cylinder(new(0, .015f, 0), .09f, .07f, .03f); b.Cylinder(new(0, .19f, 0), .011f, .011f, .33f); b.Part(new Material("#1d5a3c", .25f)); b.Lathe(new(0, .36f, 0), [new(.05f, .09f), new(.17f, 0), new(.16f, 0), new(.045f, .08f)]); }), null, desk + new Vector3(0, 1.06f, .62f), name: "Desk lamp"); World.Spawn<Light>(desk + new Vector3(0, 1.38f, .62f), l => { l.Color = "#ffc98a"; l.Power = 9; l.Range = 5; l.Shadows = true; l.Radius = .03f; });
        Paper(desk + new Vector3(-.05f, 1.065f, .1f), "Read the night log", "Night log", "Wind all five clocks, every night, before six.\n\nIf they stop, he thinks it is his watch again. Harold let two of them stop in March.\n\nThere are four suits in the armoury. Count them. If you count three, do not go looking for him. Look AT him, and walk backwards.");
        Bench(House.Place("hall", -.75f, -.55f), 90); foreach (int s in (int[])[-1, 1]) Rope(House.Place("hall", s * .24f, -.72f), House.Place("hall", s * .24f, -.28f));
        World.Model("engine/models/horse.glb", House.Place("hall", -.62f, .5f, .4f), 1, Maths.Yaw(140)).Node.Add<Animator>(a => { a.Clip = "idle"; a.Speed = 0; }); Plinth(House.Place("hall", -.62f, .5f), new(1.3f, .4f, 2.7f), 140, "BUCEPHALUS");
    }
    static void Armoury()
    {
        for (int i = 0; i < 4; ++i) { var at = House.Place("armoury", -.72f + i * .48f, .74f); Plinth(at, new(.95f, .3f, .95f), 180); Suit.Stand(at + Vector3.UnitY * .3f, 180, i == 2 ? "#14161c" : (Color[])["#5a1a1a", "#1d3350", default, "#2d4a2a"] is var c ? c[i] : default, walks: i == 2); }
        (Mesh what, string name)[] arms = [(Arms.Sword(1.15f), "GREATSWORD"), (Arms.Axe(twin: true), "WAR AXE"), (Arms.Hammer(), "WAR HAMMER")]; for (int i = 0; i < 3; ++i) Case(House.Place("armoury", -.6f + i * .6f, -.35f), arms[i].what, arms[i].name);
        foreach (int s in (int[])[-1, 1]) { var (at, turn) = Wall("armoury", Side.West, s * .55f, 1.9f); World.Show(Arms.Shield(s < 0 ? "#7a1f1f" : "#1f3d7a", round: s > 0, cross: "#b9ad8a", size: 1.2f), null, at + new Vector3(.08f, 0, 0), turn); } Clock.Stand("armoury", Side.West, 0);
    }
    static void Paintings()
    {
        Hang("elder", Side.North, -.72f, .85f, "THE FOUNDER"); Hang("woman", Side.North, .72f, .85f, "HIS DAUGHTER"); Hang("ogre", Side.East, .6f, .85f, "THE FIRST DIRECTOR"); Hang("horse", Side.East, -.6f, .85f, "BUCEPHALUS"); Hang("valley", Side.South, -.62f, 1.5f, "THE VALLEY"); Hang("winter", Side.South, .62f, 1.5f, "A HOUSE IN WINTER"); Hang("harbour", Side.West, -.72f, 1.2f, "THE RUIN"); Hang("desert", Side.West, .74f, 1.2f, "THE DESERT POST");
        Clock.Stand("paintings", Side.East, 0); Bench(House.Place("paintings", 0, .1f), 0); Bench(House.Place("paintings", 0, -.35f), 0);
        static void Hang(string file, Side side, float along, float wide, string name)
        {
            var (at, turn) = Wall("paintings", side, along, 1.85f); var picture = Texture.Load($"Paintings/{file}.jpg")!; float tall = wide * picture.Height / picture.Width, w = wide / 2, h = tall / 2; const float f = .09f; var away = Vector3.Transform(Vector3.UnitZ, turn);
            Vector2[] Rim(float out_) => [new(-w - out_, -h - out_), new(w + out_, -h - out_), new(w + out_, h + out_), new(-w - out_, h + out_)];
            World.Show(Mesh.Build(b => { b.Part(gilt); b.Extrude(Rim(f), .05f, Rim(0)); b.Extrude(Rim(f * .7f), .075f, Rim(f * .3f)); }), null, at, turn, name: "Frame");
            var canvas = World.Show(Mesh.Build(b => b.Quad(new(w, -h, 0), new(-wide, 0, 0), new(0, tall, 0))), new Material(Color.White, .55f) { Map = picture }, at + away * .02f, turn, name: name); if (tall > wide) canvas.Add<Portrait>(); Label(at + away * .01f - Vector3.UnitY * (h + .24f), turn, name);
        }
    }
    static void Animals()
    {
        (string file, float x, float z, float yaw, Vector2 size, string name)[] all = [("deer", -.55f, .2f, 120, new(1, 1.9f), "DEER"), ("goat", .1f, .45f, 200, new(.8f, 1.4f), "MOUNTAIN GOAT"), ("sheep", .62f, .5f, 230, new(.8f, 1.4f), "SHEEP"), ("dog", .6f, -.4f, 300, new(.6f, 1.2f), "HAROLD'S DOG")];
        foreach (var (file, x, z, yaw, size, name) in all)
        {
            var at = House.Place("animals", x, z); Plinth(at, new(size.X, .35f, size.Y), yaw, name); var beast = World.Model($"engine/models/{file}.glb", at + Vector3.UnitY * .35f, 1, Maths.Yaw(yaw)); beast.Node.Add<Animator>(a => { a.Clip = "idle"; a.Speed = 0; }); beast.Node.Add<Stares>();
        }
        Clock.Stand("animals", Side.East, -.25f); Rope(House.Place("animals", -.86f, -.1f), House.Place("animals", -.25f, -.1f)); Bench(House.Place("animals", -.7f, -.72f), 0);
    }
    static void ClockRoom()
    {
        Sign("paintings", Side.North, 0, "TIME", 2.45f); foreach (float x in (float[])[-.7f, -.25f, .25f, .7f]) Clock.Stand("clocks", Side.North, x, broken: x != .25f); var at = House.Place("clocks"); Plinth(at, new(1.2f, .9f, 1.2f), 0, "THE HOUR");
        World.Show(Mesh.Build(b => { b.Part(brass); b.Cylinder(new(0, .05f, 0), .3f, .24f, .1f); b.Cylinder(new(0, .2f, 0), .06f, .06f, .24f); b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, .62f, 0); b.Torus(default, .32f, .03f); b.Torus(default, .25f, .012f); for (int i = 0; i < 12; ++i) { float a = i * MathF.Tau / 12; b.Ball(new(MathF.Sin(a) * .32f, 0, MathF.Cos(a) * .32f), .035f, 10); } }), null, at + Vector3.UnitY * .9f, name: "Astrolabe");
    }
    static void Store()
    {
        (float x, float z, float size, float yaw)[] boxes = [(.72f, .74f, .9f, 4), (.45f, .8f, .7f, -8), (.72f, .76f, .6f, 20), (-.78f, .75f, .8f, 12), (.75f, .25f, .7f, 3), (-.35f, .8f, .6f, -5)]; int n = 0;
        foreach (var (x, z, size, yaw) in boxes) World.Show(Crate(size), null, House.Place("store", x, z, n++ == 2 ? .9f : 0), Maths.Yaw(yaw), BodyKind.Static, "Crate"); Clock.Stand("store", Side.North, .1f);
        World.Show(Mesh.Build(b => { b.Part(crate); foreach (float y in (float[])[.4f, 1, 1.6f]) b.Box(new(0, y, 0), new(2.6f, .05f, .5f)); foreach (int s in (int[])[-1, 1]) foreach (int d in (int[])[-1, 1]) b.Box(new(s * 1.27f, .95f, d * .22f), new(.06f, 1.9f, .06f)); }), null, House.Place("store", .3f, -.93f), null, BodyKind.Static, "Shelf"); Sign("store", Side.West, 0, "STAFF", 2.35f);
        static Mesh Crate(float s) => Mesh.Build(b => { b.Part(crate); b.Box(new(0, s / 2, 0), new(s * .94f, s * .94f, s * .94f)); foreach (int x in (int[])[-1, 1]) foreach (int z in (int[])[-1, 1]) b.Box(new(x * s * .45f, s / 2, z * s * .45f), new(s * .1f, s, s * .1f)); foreach (float y in (float[])[.05f, .95f]) foreach (int d in (int[])[-1, 1]) { b.Box(new(0, y * s, d * s * .45f), new(s * .8f, s * .1f, s * .1f)); b.Box(new(d * s * .45f, y * s, 0), new(s * .1f, s * .1f, s * .8f)); } });
    }

    // ---- what is needed more than once
    /// <summary>A place on a wall and the turn of what hangs there. along goes from -1 to 1, west to east or south to north.</summary>
    public static (Vector3 At, Quaternion Turn) Wall(string room, Side side, float along, float up = 0) => side switch
    {
        Side.South => (House.Place(room, along, -1, up), Quaternion.Identity), Side.North => (House.Place(room, along, 1, up), Maths.Yaw(180)), Side.West => (House.Place(room, -1, along, up), Maths.Yaw(90)), _ => (House.Place(room, 1, along, up), Maths.Yaw(-90))
    };
    static void Plinth(Vector3 at, Vector3 size, float yaw, string? name = null)
    {
        World.Show(Mesh.Build(b => { b.Part(dark); b.RoundBox(new(0, size.Y / 2, 0), size, .015f); b.Box(new(0, .04f, 0), new(size.X + .08f, .08f, size.Z + .08f)); }), null, at, Maths.Yaw(yaw), BodyKind.Static, "Plinth"); if (name != null) Label(at + Vector3.Transform(new(0, size.Y * .55f, size.Z / 2 + .008f), Maths.Yaw(yaw)), Maths.Yaw(yaw), name);
    }
    static void Label(Vector3 at, Quaternion turn, string name) => World.Show(Mesh.Build(b => { float wide = MathF.Max(.2f, name.Length * .021f + .05f); b.Part(brass); b.Box(default, new(wide, .06f, .008f)); b.Part(new Material("#1a1510", .8f)); b.Place = Matrix4x4.CreateTranslation(0, -.013f, .004f); b.Letters(name, .026f, .002f); }), null, at, turn, name: "Label");
    static void Sign(string room, Side side, float along, string text, float up = 2.72f) { var (at, turn) = Wall(room, side, along, up); World.Show(Mesh.Build(b => { b.Part(brass); b.Letters(text, .17f, .04f); }), null, at + Vector3.Transform(Vector3.UnitZ, turn) * .02f, turn, name: "Sign"); }
    static void Case(Vector3 at, Mesh what, string name)
    {
        Plinth(at, new(1.3f, .85f, .6f), 180, name); World.Show(what, null, at + new Vector3(-.3f, .93f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2), name: "Arms"); World.Show(Mesh.Box(new(1.26f, .42f, .56f)), Material.Glass("#dfeee8"), at + Vector3.UnitY * 1.06f, null, BodyKind.Static, "Glass").Get<Body>()!.Layer = Layers.Debris;
    }
    static void Rope(Vector3 a, Vector3 b) => World.Show(Mesh.Build(m =>
    {
        var d = b - a; m.Part(brass); foreach (var p in (Vector3[])[default, d]) { m.Cylinder(p + Vector3.UnitY * .015f, .16f, .14f, .03f); m.Cylinder(p + Vector3.UnitY * .48f, .02f, .02f, .92f); m.Ball(p + Vector3.UnitY * .97f, .035f, 12); }
        m.Part(rope); m.Tube([.. Enumerable.Range(0, 17).Select(i => d * (i / 16f) + Vector3.UnitY * (.9f - .28f * (1 - MathF.Pow(i / 8f - 1, 2))))], _ => .018f, 8);
    }), null, a, null, BodyKind.Static, "Rope");
    static void Bench(Vector3 at, float yaw) => World.Show(Mesh.Build(b => { b.Part(rope); b.RoundBox(new(0, .43f, 0), new(1.5f, .1f, .46f), .03f); b.Part(wood); b.Box(new(0, .36f, 0), new(1.46f, .06f, .42f)); foreach (int x in (int[])[-1, 1]) foreach (int z in (int[])[-1, 1]) b.Box(new(x * .66f, .17f, z * .16f), new(.07f, .34f, .07f)); }), null, at, Maths.Yaw(yaw), BodyKind.Static, "Bench");
    static void Paper(Vector3 at, string use, string title, string text) => World.Show(Mesh.Box(new(.24f, .02f, .32f)), new Material("#cfc4a4", .9f), at, Maths.Yaw(8), name: title).Add<Usable>(u => { u.Text = use; u.Used += _ => { Screens.Page = (title, text); Sound.Play("engine/sounds/slide", .5f, 1.6f); }; });

    // ---- the title
    /// <summary>The camera drifts past the armour while nobody plays.</summary>
    public static void Overture() { eye = World.Camera(default, default, 46); eye.Node.Add<Drift>(); var at = House.Place("armoury", -.1f, .1f, 2.6f); eye.Node.Add<Light>(l => { l.Kind = LightKind.Spot; l.Angle = 70; l.Edge = .1f; l.Power = 60; l.Range = 14; l.Shadows = true; l.Color = "#ffe2b8"; }); }
    public static void Curtain() { eye?.Node.Destroy(); eye = null; }
    sealed class Drift : Component { public override void Frame() { float t = (float)Time.Now * .11f; Node.Position = House.Place("armoury", MathF.Sin(t) * .35f - .25f, -.12f, 1.35f); Node.LookAt(House.Place("armoury", MathF.Sin(t * .8f) * .3f + .1f, .74f, 1.5f)); } }
}

/// <summary>A portrait that becomes somebody else's when nobody looks, once three clocks run.</summary>
sealed class Portrait : Component
{
    public bool Other { get; private set; }
    public override void Tick()
    {
        if (Other || Game.Wound < 3 || !Game.Playing || Guard.Sees(Position)) return; Other = true; Node.Get<MeshView>()!.Material = new Material(Color.White, .55f) { Map = Texture.Load("Paintings/knight.jpg") };
    }
}
