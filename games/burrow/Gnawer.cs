/// <summary>It lives in the deep and digs its own ways. It comes to who stays long in the dark, and turns back from a lamp.</summary>
sealed class Gnawer : Component
{
    public enum Way { Asleep, Hunt, Lunge, Flee }
    public static Gnawer? One { get; private set; }
    /// <summary>Metres below the snow from where on it hears you.</summary>
    public const float Depth = 9;
    public Way Now { get; private set; }
    /// <summary>0 far or asleep, 1 right here.</summary>
    public float Close { get; private set; }
    const int Rings = 15; const float Gap = .43f;
    readonly List<Vector3> path = []; readonly Node[] rings = new Node[Rings], jaws = new Node[4]; Vector3 head, way = Vector3.UnitZ, goal; float dark, since, chew, mouth, wave; double calm; Voice? grind; Body body = null!; Health life = null!; bool bitten, back;

    static readonly Material Skin = new(new Color(.52f, .32f, .28f), .5f), Plate = new(new Color(.085f, .06f, .055f), .38f), Gum = new(new Color(.34f, .05f, .05f), .22f), Tooth = new(new Color(.80f, .74f, .60f), .3f);
    static Gnawer() { foreach (var m in (Material[])[Skin, Plate, Gum, Tooth]) m.Weathering = 0; }
    static Matrix4x4 Ahead => Matrix4x4.CreateRotationX(MathF.PI / 2);
    static readonly Lazy<Mesh> Ring = new(() => Mesh.Build(b =>
    {
        b.Place = Ahead; b.Part(Skin).Lathe(default, Home.Up(new(.30f, -.30f), new(.47f, -.24f), new(.53f, -.10f), new(.54f, .06f), new(.49f, .20f), new(.34f, .28f)), 26); b.Part(Plate).Lathe(default, Home.Up(new(.525f, -.13f), new(.575f, -.09f), new(.575f, .02f), new(.535f, .07f)), 26);
        b.Place = Matrix4x4.Identity; for (int i = 0; i < 12; ++i) { var o = Vector3.Transform(Vector3.UnitY, Matrix4x4.CreateRotationZ(i * MathF.PI / 6)); b.Tube([o * .55f, o * .66f - Vector3.UnitZ * .10f, o * .69f - Vector3.UnitZ * .22f], k => .022f - k * .009f, 5); }
    }));
    static readonly Lazy<Mesh> Neck = new(() => Mesh.Build(b => { b.Place = Ahead; b.Part(Skin).Lathe(default, Home.Up(new(.34f, -.30f), new(.52f, -.2f), new(.57f, 0), new(.55f, .16f), new(.47f, .24f)), 28); b.Part(Gum).Lathe(default, Home.Up(new(.47f, .24f), new(.40f, .22f), new(.30f, -.05f), new(.02f, -.30f)), 28); b.Place = Matrix4x4.Identity; Teeth(b, .37f, .16f, 14, .13f); Teeth(b, .29f, -.02f, 11, .11f); }));
    static void Teeth(MeshBuilder b, float r, float z, int count, float size) { b.Part(Tooth); for (int i = 0; i < count; ++i) { var o = Vector3.Transform(Vector3.UnitY, Matrix4x4.CreateRotationZ(i * MathF.Tau / count)); b.Tube([o * r + Vector3.UnitZ * z, o * (r - size * .55f) + Vector3.UnitZ * (z + size * .7f), o * (r - size) + Vector3.UnitZ * (z + size * .8f)], k => .026f - k * .012f, 6); } }
    /// <summary>One of the four flaps that close the mouth to a point. Its hinge is at the origin and it reaches ahead.</summary>
    static readonly Lazy<Mesh> Jaw = new(() => Mesh.Build(b =>
    {
        // A quarter of a cone, hollow, with teeth along both edges
        Vector3 P(float u, float v, float thick) { float a = (u - .5f) * MathF.PI / 2 * (1 - v * .15f), r = (.56f + thick) * MathF.Sqrt(MathF.Max(0, 1 - v * v * .97f)); return new(MathF.Sin(a) * r, MathF.Cos(a) * r - .5f, v * .62f); }
        b.Part(Skin).Grid(8, 10, (x, y) => P(x / 8f, y / 10f, .03f)); b.Part(Gum).Grid(8, 10, (x, y) => P(1 - x / 8f, y / 10f, -.03f)); b.Part(Tooth); for (int s = 0; s < 2; ++s) for (int i = 1; i < 9; ++i) { var p = P(s, i / 9f, 0); var to = new Vector3(0, -.5f, p.Z + .02f); var d = (to - p).Unit(); b.Tube([p, p + d * .07f + Vector3.UnitZ * .02f, p + d * .12f + Vector3.UnitZ * .05f], k => .02f - k * .009f, 5); }
    }));

    public override void Start()
    {
        One = this; Node.Name = "Gnawer"; body = Node.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Shapes = [Shape.Ball(.6f)]; b.Layer = Layers.Props; }); life = Node.Add<Health>(h => { h.Max = 1e5f; h.Hurt += d => { if (d.Whole) Beaten(true); }; });
        for (int i = 0; i < Rings; ++i) { var n = rings[i] = Node.Spawn("Ring"); n.Add<MeshView>(v => v.Mesh = i == 0 ? Neck.Value : Ring.Value); n.LocalScale = new(i == 0 ? 1 : MathF.Min(1, 1.02f - MathF.Pow(i / (float)Rings, 3) * .8f)); }
        for (int i = 0; i < 4; ++i) { jaws[i] = rings[0].Spawn("Jaw"); jaws[i].Add<MeshView>(v => v.Mesh = Jaw.Value); } Show(false); dark = -12;
    }
    public override void Stop() { grind?.Stop(); if (One == this) One = null; }
    void Show(bool on) { foreach (var n in rings) n.Active = on; body.Enabled = on; life.Enabled = on; }

    static bool Safe(Vector3 at) => Land.Below(at) < Depth || Vector3.Distance(at, Land.Furnace) < 17 || Lamp.Near(at);
    /// <summary>Struck with a pick it backs off for a while. A blast drives it away until the next morning.</summary>
    public void Beaten(bool blast = false) { if (Now == Way.Asleep) return; Sound.Pick("engine/sounds/hit_soft")?.Play(head, 1, .5f, 40); if (Now != Way.Flee) Flee(true); calm = Time.Now + (blast ? 170 : 25); if (blast) Hud.Tip("It will not come back today"); }
    /// <summary>Back the way it came, or on and down when it has already passed.</summary>
    void Flee(bool withdraw) { Now = Way.Flee; since = 0; back = withdraw; goal = head + (way.Flat() - Vector3.UnitY * .9f).Unit() * 40; Growl(.8f); }
    void Growl(float pitch) => Sound.Load("engine/sounds/slide.ogg")?.Play(head, 1, .35f * pitch, 60, Bus.Effects, 4);

    public override void Tick()
    {
        if (Digger.Me is not { } me) return; float dt = Time.Step; since += dt; life.Life = life.Max; var prey = me.Position + Vector3.UnitY * .9f; bool safe = Safe(prey) || Game.Busy;
        if (Now == Way.Asleep) { Close = 0; if (Time.Now < calm) return; dark = safe ? MathF.Max(-12, dark - dt * 2) : dark + dt; if (dark > 26 - Game.Now.Day * 2) Come(prey); return; }
        float far = Vector3.Distance(head, prey), speed = 4.4f, turn = 95; var land = Land.Ground; bool inside = land.Solid(head); Close = Maths.Smooth(26, 5, far) * (Now == Way.Flee ? MathF.Max(0, 1 - since * .4f) : 1);
        switch (Now)
        {
            case Way.Hunt:
                if (safe) { Flee(true); calm = Time.Now + 4; break; } goal = prey; if (!inside && far > 7) goal.Y -= 5; // In a hall it stays in the floor until it is near
                if (far < 6 && Vector3.Dot(way, (prey - head).Unit()) > .85f) { Now = Way.Lunge; since = 0; bitten = false; goal = prey; // where one stands now, so a jump aside helps
                    Growl(1.3f); }
                break;
            case Way.Lunge:
                speed = 10; turn = 110; if (Vector3.Distance(head, goal) < 1) goal = head + way * 30 - Vector3.UnitY * 12; if (!bitten && far < 1.45f) { bitten = true; me.Get<Health>()!.Take(new(34, prey, way * 200, Node)); } if (bitten || since > 1.15f) { Flee(bitten); calm = Time.Now + 9; dark = 6; }
                break;
            case Way.Flee: speed = 6.5f; if (since > 4.5f) { Now = Way.Asleep; Show(false); grind?.Stop(.6f); grind = null; return; } break;
        }
        wave += dt; if (Now == Way.Flee && back) { for (float go = speed * dt; go > 0 && path.Count > 120; path.RemoveAt(0)) go -= Vector3.Distance(path[0], path[1]); head = path[0]; way = (head - path[4]).Unit(way); Node.Position = head; return; }
        // It cannot turn on the spot
        var want = (goal - head).Unit(way) + new Vector3(MathF.Sin(wave * 2.6f), MathF.Cos(wave * 2.1f) * .6f, MathF.Sin(wave * 1.9f + 2)) * (Now == Way.Lunge ? 0 : .28f); want = want.Unit(way); float angle = MathF.Acos(Math.Clamp(Vector3.Dot(way, want), -1, 1)); way = (angle < .001f ? want : Vector3.Lerp(way, want, MathF.Min(1, turn * Maths.Degrees * dt / angle))).Unit(way);
        var next = head + way * speed * dt; if (Digger.Hard(next) || Land.Below(next) < 3) { way = (way - Vector3.UnitY * .3f).Unit(); next = head + way * speed * dt; if (Digger.Hard(next)) { Now = Way.Flee; since = 9; return; } } head = next; path.Insert(0, head); if (path.Count > 900) path.RemoveRange(900, path.Count - 900);
        Node.Position = head; chew -= dt; if (chew <= 0 && (inside || land.Solid(head + way * .8f)) && !Digger.Hard(head)) { chew = .17f; var haul = land.Dig(Form.Ball(head + way * .3f, 1.02f).Rough(.16f, 1.3f, (int)(Time.Tick & 255))); if (far < 14 && !land.Solid(prey)) Fx.Crumbs(head + way * .9f, way, haul.Most.Color, 1.2f, Stuff.Stone); }
        if (Now == Way.Hunt && Time.Tick % 22 == 0 && far < 22 && Physics.Ray(prey + Rng.Game.Direction.Flat() * 1.6f, Vector3.UnitY, out var roof, 7, Layers.Only(Layers.World))) Fx.Crumbs(roof.Point, -Vector3.UnitY, Earth.Rock.Color, .5f + Close * .6f, Stuff.Dirt);
    }
    void Come(Vector3 prey)
    {
        // From below and from the side, out of solid ground
        for (int i = 0; i < 40; ++i) { var from = prey + Maths.Around(Rng.Game.Range(0, 360f)) * 25 - Vector3.UnitY * Rng.Game.Range(2f, 13f); if (i < 39 && (!Land.Ground.Solid(from) || Land.Below(from) < 6 || Digger.Hard(from) || Vector3.Distance(from, Land.Furnace) < 12)) continue; head = from; break; }
        Now = Way.Hunt; since = 0; dark = 0; way = (prey - head).Unit(); path.Clear(); for (int i = 0; i < 200; ++i) path.Add(head - way * i * .08f); Node.Teleport(head); Show(true); mouth = 0;
        grind = Sound.Load("engine/sounds/gravel.ogg")?.Play(head, 1, .5f, 70, Bus.Effects, 7); Hud.Tip(Game.Now.Bitten++ < 2 ? "Something digs towards you. Set a lamp" : "It is coming"); 
    }
    public override void Frame()
    {
        if (Now == Way.Asleep) return; float dt = Time.Delta; if (grind != null) { if (!grind.Playing) grind = Sound.Load("engine/sounds/gravel.ogg")?.Play(head, 1, .5f, 70, Bus.Effects, 7); if (grind != null) { grind.Position = head; grind.Gain = Now == Way.Flee ? .6f : 1.1f; } }
        if (Now == Way.Hunt) Camera.Shake(Close * .05f); mouth = Maths.Damp(mouth, Now == Way.Lunge && !bitten ? 1 : Now == Way.Hunt ? .22f + .16f * MathF.Sin(wave * 9) : 0, Now == Way.Lunge ? 14 : 6, dt);
        // Every ring follows the way of the one before
        float gone = 0; int at = 0; var last = head;
        for (int i = 0; i < Rings; ++i)
        {
            float need = i * Gap; while (at + 1 < path.Count && gone < need) { gone += Vector3.Distance(path[at], path[at + 1]); ++at; } var p = path.Count > 0 ? path[Math.Min(at, path.Count - 1)] : head; var d = i == 0 ? way : (last - p).Unit(way); float pulse = 1 + .05f * MathF.Sin(wave * 7 - i * .8f);
            rings[i].Position = p; rings[i].Rotation = Maths.Look(d, MathF.Abs(d.Y) > .95f ? Vector3.UnitX : Vector3.UnitY); float s = i == 0 ? 1 : MathF.Min(1, 1.02f - MathF.Pow(i / (float)Rings, 3) * .8f); rings[i].LocalScale = new(s * pulse, s * pulse, 1); last = p;
        }
        for (int i = 0; i < 4; ++i) { var roll = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, i * MathF.PI / 2); jaws[i].LocalPosition = Vector3.Transform(new(0, .5f, .14f), roll); jaws[i].LocalRotation = roll * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -mouth * 1.25f); }
    }
}
