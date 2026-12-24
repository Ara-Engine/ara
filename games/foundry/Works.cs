/// <summary>The casting line. A ladle pours iron into a channel, gates let it into moulds, and what has set goes into the water. The iron is a Liquid, so it runs, piles up and spills by itself: the rules here only look at where it is.</summary>
public sealed class Works : Component
{
    public const int Moulds = 4, Order = 6; public const float Line = 2, Front = 1.12f, Fall = .1f, Room = 115; // litres in a mould
    static float Bed(float x) => 1.7f - (x + 4.9f) * Fall;
    /// <summary>One mould and the gate over it.</summary>
    public sealed class Mould { public float X; public Node Gate = null!, Blade = null!, Cast = null!; public Material Skin = null!; public bool Open, Busy; public float Set, Held, Hot; public Vector3 At => new(X, .5f, Front); }
    public readonly Mould[] All = new Mould[Moulds];
    /// <summary>Litres left in the ladle, how hot they are from 1 to 0, castings on the rack, and litres that ran onto the floor.</summary>
    [Hide] public float Iron { get; private set; } = 1900; [Hide] public float Heat { get; private set; } = 1; [Hide] public int Done { get; private set; } [Hide] public float Spilled { get; private set; }
    [Hide] public bool Pouring { get; set; }
    /// <summary>The line works by itself, behind the title and in the tests.</summary>
    [Hide] public bool Alone { get; set; }
    [Hide] public bool Won => Done >= Order;
    [Hide] public bool Lost => !Won && (Heat <= 0 || Spilled > 150 || Iron <= 0 && !Pouring && All.All(m => !m.Busy) && Melt.Litres < 100);
    [Hide] public Liquid Melt { get; private set; } = null!;
    Node ladle = null!, bath = null!; Spout lip = null!; Light glare = null!; Gas steam = null!; float tilt, spray; readonly List<Light> lights = [];
    static readonly Material stone = Surfaces.Concrete(wear: .9f, color: "#5b524a"), iron = Surfaces.Paint("#2b2826", wear: .35f, gloss: .3f, dirt: .8f), yellow = Surfaces.Paint("#d79a1e", wear: .7f, dirt: .6f), sand = Surfaces.Sand(ripples: .001f, color: "#3b3029");

    public override void Start()
    {
        // The channel falls by half a metre over its length. Its near side has a gap at every mould, where a blade can stop what runs by
        const float a = -4.9f, b = 2.75f; float X(int i) => -3.35f + i * 1.75f;
        void Piece(float x0, float x1, float z, float up, float deep, float high) { float m = (x0 + x1) / 2; World.Box(new(m, Bed(m) + up, z), new(x1 - x0, high, deep), stone).Angles = new(0, 0, -MathF.Atan(Fall) / Maths.Degrees); }
        Piece(a, b, Line, -.09f, .62f, .18f); Piece(a, b, Line + .23f, .11f, .16f, .24f); float from = a; for (int i = 0; i <= Moulds; ++i) { float to = i < Moulds ? X(i) - .22f : b; Piece(from, to, Line - .23f, .11f, .16f, .24f); from = to + .44f; }
        World.Box(new(b + .06f, Bed(b) + .02f, Line), new(.14f, .42f, .62f), stone);
        // It begins in a basin deep enough to calm what falls from the ladle
        foreach (var (at, size) in new[] { (new Vector3(-5.6f, 1.62f, Line), new Vector3(1.6f, .2f, 1.3f)), (new(-5.6f, 2.04f, Line + .57f), new(1.6f, .84f, .16f)), (new(-5.6f, 2.04f, Line - .57f), new(1.6f, .84f, .16f)), (new(-6.32f, 2.04f, Line), new(.16f, .84f, 1)), (new(-4.88f, 2.04f, Line + .32f), new(.16f, .84f, .34f)), (new(-4.88f, 2.04f, Line - .32f), new(.16f, .84f, .34f)) }) World.Box(at, size, stone);
        for (int i = 0; i < 5; ++i) { float x = -5.6f + i * 1.97f, h = Bed(x) - .18f; World.Show(Mesh.Build(m => { m.Part(iron); m.Box(new(0, h / 2, .25f), new(.09f, h, .09f)); m.Box(new(0, h / 2, -.25f), new(.09f, h, .09f)); m.Box(new(0, h * .45f, 0), new(.06f, .06f, .5f)); }), at: new(x, 0, Line), body: BodyKind.Static, name: "Trestle"); }
        for (int i = 0; i < Moulds; ++i)
        {
            var m = All[i] = new() { X = X(i) }; float lip_ = Bed(m.X);
            // A steel box full of sand, with the hollow that gives the iron its shape
            foreach (var (at, size) in new[] { (new Vector3(0, -.21f, 0), new Vector3(1.24f, .16f, .94f)), (new(-.53f, .08f, 0), new(.18f, .42f, .94f)), (new(.53f, .08f, 0), new(.18f, .42f, .94f)), (new(0, .08f, -.38f), new(.88f, .42f, .18f)), (new(0, .08f, .38f), new(.88f, .42f, .18f)) }) World.Box(m.At + at, size, sand);
            World.Show(Mesh.Build(b => { b.Part(iron); foreach (float s in new[] { -1f, 1 }) { b.Box(new(s * .635f, 0, 0), new(.03f, .6f, 1)); b.Box(new(0, 0, s * .485f), new(1.3f, .6f, .03f)); b.Box(new(s * .635f, .2f, 0), new(.07f, .05f, 1.06f)); b.Box(new(s * .635f, -.2f, 0), new(.07f, .05f, 1.06f)); b.Box(new(0, .2f, s * .485f), new(1.3f, .05f, .07f)); b.Box(new(0, -.2f, s * .485f), new(1.3f, .05f, .07f)); } }), at: m.At, name: "Flask");
            World.Box(new(m.X, lip_ - .09f, Line - .4f), new(.6f, .1f, .34f), stone).Angles = new(-14, 0, 0); foreach (float s in new[] { -1f, 1 }) World.Box(new(m.X + s * .26f, lip_ + .02f, Line - .4f), new(.09f, .2f, .34f), stone).Angles = new(-14, 0, 0);
            m.Gate = World.Box(new(m.X, lip_ + .13f, Line - .23f), new(.5f, .3f, .08f), iron, BodyKind.Kinematic); m.Gate.Name = "Gate"; m.Blade = World.Box(new(m.X + .27f, lip_ + .6f, Line), new(.03f, .5f, .4f), iron, BodyKind.Kinematic); m.Blade.Name = "Blade"; m.Gate.Spawn("Handle").Add<MeshView>(v => v.Mesh = Mesh.Build(b => { b.Part(yellow); b.Tube([new(0, .15f, 0), new(0, .62f, 0)], _ => .02f, 8); b.Torus(new(0, .62f, 0), .1f, .018f, 20); }));
            m.Gate.Add<Usable>(u => { u.Reach = 3; u.Text = "Open the gate"; u.Used += _ => Gate(m); }); foreach (float s in new[] { -1f, 1 }) World.Show(Mesh.Build(b => { b.Part(iron); b.Box(default, new(.05f, .95f, .14f)); }), at: new(m.X + s * .285f, lip_ + .42f, Line - .23f), name: "Guide");
            m.Skin = new Material(new Color(.12f, .115f, .11f), .6f, .8f) { Surface = "Casting" }.With(0, Vector4.UnitX); m.Cast = World.Show(Mesh.Build(b => { b.Part(m.Skin); b.RoundBox(default, new(.86f, .38f, .56f), .05f); b.Torus(new(0, .2f, 0), .1f, .025f, 20); }), at: m.At + Vector3.UnitY * .06f, name: "Casting"); m.Cast.Spawn("Hook").Add<MeshView>(v => v.Mesh = Mesh.Build(b => { b.Part(iron); foreach (float s in new[] { -1f, 1 }) { b.Tube([new(s * .05f, .85f, 0), new(s * .5f, .42f, 0), new(s * .47f, .05f, 0), new(s * .4f, 0, 0)], _ => .022f, 8); } b.Ball(new(0, .9f, 0), .075f, 14); b.Tube([new(0, .95f, 0), new(0, 6, 0)], _ => .014f, 8); })); m.Cast.Active = false;
        }
        Melt = World.Spawn("Iron", new(-1.75f, 0, 1.75f)).Add<Liquid>(l => { l.Lava(); l.Size = new(9.5f, 3.24f, 2.4f); l.Cell = .06f; l.Thick = 0; l.Crust = .12f; l.Glow = 4.5f; });
        // The ladle hangs from the crane and tips over its lip
        ladle = World.Spawn("Ladle", new(-6.3f, 3.36f, Line)); ladle.Add<MeshView>(v => v.Mesh = Mesh.Build(b => { b.Part(iron); b.Lathe(new(-.62f, -.95f, 0), [new(0, 0), new(.55f, 0), new(.66f, .1f), new(.78f, 1.35f), new(.82f, 1.35f), new(.82f, 1.42f), new(.68f, 1.42f)], 40); b.Part(fireclay); b.Lathe(new(-.62f, -.95f, 0), [new(.68f, 1.42f), new(.58f, .2f), new(0, .2f)], 40); b.Part(iron); b.Box(new(.16f, .4f, 0), new(.3f, .06f, .34f)); b.Torus(new(-.62f, -.2f, 0), .77f, .04f, 40); }));
        lip = World.Spawn("Lip", new(-5.7f, 2.98f, Line), Maths.Angles(80, 90)).Add<Spout>(s => { s.Speed = 1; s.Radius = .11f; s.Litres = 0; });
        World.Show(Mesh.Build(b => { b.Part(iron); foreach (float s in new[] { -1f, 1 }) b.Tube([new(-6.92f, 3.11f, Line + s * .88f), new(-6.92f, 4.75f, Line + s * .88f)], _ => .04f, 8); b.Box(new(-6.92f, 4.77f, Line), new(.16f, .14f, 1.95f)); b.Tube([new(-6.92f, 4.75f, Line), new(-6.92f, 5.9f, Line)], _ => .05f, 8); b.Part(yellow); b.Box(new(-6.92f, 6.45f, Line), new(1.1f, .5f, .9f)); }), name: "Crane");
        World.Show(Mesh.Build(b => { b.Part(yellow); b.Box(new(0, .55f, 0), new(.34f, 1.1f, .3f)); b.Part(iron); b.Tube([new(0, 1.05f, -.05f), new(0, 1.5f, -.22f)], _ => .02f, 8); b.Part(new(new Color(.6f, .05f, .03f), .3f)); b.Ball(new(0, 1.53f, -.23f), .05f, 14); }), at: new(-4.7f, 0, .4f), body: BodyKind.Static, name: "Lever").Add<Usable>(u => { u.Text = "Tip the ladle"; u.Used += _ => { Pouring = !Pouring; u.Text = Pouring ? "Stop pouring" : "Tip the ladle"; }; });
        glare = World.Lamp(lip.Position - Vector3.UnitY * .5f, "#ff8a2c", 0, 11, true); for (int i = 0; i < Moulds; ++i) lights.Add(World.Lamp(new(X(i), 1.5f, 1.2f), "#ff7a22", 0, 6));
        // The bath
        bath = World.Spawn("Bath", new(5.4f, 0, .9f)); foreach (var (at, size) in new[] { (new Vector3(0, .06f, 0), new Vector3(2.2f, .1f, 1.75f)), (new(-1.15f, .49f, 0), new(.1f, .98f, 1.75f)), (new(1.15f, .49f, 0), new(.1f, .98f, 1.75f)), (new(0, .5f, -.9f), new(2.4f, 1, .1f)), (new(0, .5f, .9f), new(2.4f, 1, .1f)) }) World.Box(bath.Position + at, size, Surfaces.Paint("#3a4a4c", wear: .45f, dirt: .8f));
        World.Spawn("Water", bath.Position + Vector3.UnitY * .1f).Add<Liquid>(l => { l.Size = new(2.2f, 1.5f, 1.7f); l.Cell = .08f; l.Level = .68f; });
        steam = World.Spawn("Steam", bath.Position + Vector3.UnitY * .75f).Add<Gas>(g => { g.Steam(); g.Size = new(3.6f, 6, 3.4f); g.Cell = .09f; g.Curl = 11; });
    }
    static readonly Material cold = new Material(new Color(.12f, .115f, .11f), .6f, .8f) { Surface = "Casting" }, fireclay = Surfaces.Concrete(wear: .9f, color: "#2d2522");

    /// <summary>Open or close the way into a mould.</summary>
    public void Gate(Mould m) { m.Open = !m.Open; Sound.Play("engine/sounds/hit_metal", m.At, .5f); if (!m.Open) m.Gate.Get<Usable>()!.Text = "Open the gate"; }

    public override void Tick()
    {
        float dt = Time.Step; tilt = Maths.Damp(tilt, Pouring && Iron > 0 ? 1 : 0, 2.2f, dt); ladle.Angles = new(0, 0, -tilt * 34);
        float flow = 42 * Maths.Smooth(.55f, 1, tilt) * (Iron > 0 ? 1 : 0); lip.Litres = flow; Iron = MathF.Max(0, Iron - flow * dt); Heat = MathF.Max(0, Heat - dt / 210); glare.Power = flow * 2.2f;
        // It thickens and darkens while it waits
        if (Time.Tick % 30 == 0) { Melt.Thick = Maths.Lerp(.85f, 0, Maths.Smooth(0, .75f, Heat)); Melt.Crust = Maths.Lerp(1, .12f, Heat); Melt.Glow = Maths.Lerp(1.5f, 4.5f, Heat); }
        if (flow > 5 && (spray += dt * 14) > 1) { spray = 0; Fx.Sparks(new(-5.6f, 2.0f, Line), new Vector3(.3f, 1, 0), 5, "#ffb050", .55f); }
        for (int i = 0; i < Moulds; ++i)
        {
            var m = All[i]; var rest = m.Gate.LocalPosition; float up = Bed(m.X) + (m.Open ? .56f : .13f); if (MathF.Abs(rest.Y - up) > .001f) m.Gate.LocalPosition = rest with { Y = Maths.Damp(rest.Y, up, 9, dt) };
            var blade = m.Blade.LocalPosition; float down = Bed(m.X) + (m.Open ? .1f : .62f); if (MathF.Abs(blade.Y - down) > .001f) m.Blade.LocalPosition = blade with { Y = Maths.Damp(blade.Y, down, 9, dt) };
            m.Held = Melt.LitresIn(Bounds.Around(m.At + Vector3.UnitY * .08f, new(.88f, .42f, .58f))) / Room; lights[i].Power = Maths.Damp(lights[i].Power, m.Cast.Active && m.Hot > .02f ? m.Hot * 26 : MathF.Min(1, m.Held) * 14, 4, dt);
            if (m.Open && Time.Tick % 6 == 0) m.Gate.Get<Usable>()!.Text = $"Close the gate. The mould is {MathF.Min(1, m.Held):0%} full";
            if (m.Busy) continue; if (m.Held < .85f || m.Open) { m.Set = 0; continue; }
            if ((m.Set += dt) > 1.5f) World.Begin(Finish(m), Node);
        }
        if (Alone)
        {
            var next = All.FirstOrDefault(m => m.Open) ?? All.FirstOrDefault(m => !m.Busy && m.Held < .5f); Pouring = next != null && !Won && Melt.LitresIn(Bounds.Around(new(-5.6f, 2.1f, Line), new(1.5f, 1, 1))) < (Pouring ? 135 : 100);
            if (next is { Open: false } && !Won) Gate(next); else if (next is { Open: true, Held: > .97f }) Gate(next);
        }
        // What lies on the floor and in no mould is lost
        if (Time.Tick % 20 == 0) { float lost = 0; for (float x = -6; x < 2.9f; x += .35f) for (float z = .65f; z < 2.9f; z += .35f) if (Melt.At(x, z) is { } p && p.height < .3f) lost += (p.height - .07f) * .35f * .35f * 1000; Spilled = MathF.Max(Spilled, lost); }
    }

    /// <summary>The iron has set: it is lifted out, still glowing, goes hissing into the water and ends on the rack.</summary>
    IEnumerable<Wait> Finish(Mould m)
    {
        m.Busy = true; var home = m.Cast.Position; Heat(1); m.Cast.Active = true; for (int i = 0; i < 12; ++i) { for (int k = -1; k <= 1; ++k) Melt.Drain(new(m.X + k * .3f, .5f, Front), .34f); yield return .05f; }
        void Heat(float k) { m.Hot = k; m.Skin.With(0, Vector4.UnitX * k); }
        Wait Move(Vector3 to, float seconds) { var from = m.Cast.Position; return Wait.Tween(seconds, k => m.Cast.Position = Vector3.Lerp(from, to, k)); }
        yield return Move(home + Vector3.UnitY * 1.9f + Vector3.UnitZ * -.9f, 1.6f); Heat(.8f); yield return Move(bath.Position + Vector3.UnitY * 2.2f, 2.4f); Heat(.7f);
        yield return Move(bath.Position + Vector3.UnitY * .55f, .8f); Sound.Play("engine/sounds/spray", bath.Position, 1); Fx.Splash(bath.Position + Vector3.UnitY * .8f, .8f);
        for (float t = 0; t < 3.2f; t += .1f) { float k = 1 - t / 3.2f; Heat(.7f * k); for (int i = 0; i < 2; ++i) steam.Puff(bath.Position + new Vector3(Rng.Game.Range(-.7f, .7f), .95f, Rng.Game.Range(-.45f, .45f)), Rng.Game.Range(.12f, .3f), .9f * k + .1f, Rng.Game.Range(.3f, 1) * k, 0, new(Rng.Game.Range(-1f, 1), Rng.Game.Range(1.5f, 4), Rng.Game.Range(-1f, 1))); yield return .1f; }
        yield return Move(bath.Position + Vector3.UnitY * 2, 1); yield return Move(new(5 + Done / 3 * 1.3f, .28f, 3.2f + Done % 3 * .9f), 1.8f);
        var kept = World.Show(m.Cast.Get<MeshView>()!.Mesh!, cold, m.Cast.Position, name: "Finished"); ++Done; m.Cast.Active = false; m.Cast.Position = home; m.Set = 0; m.Busy = false;
    }
}
