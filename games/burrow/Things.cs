/// <summary>What a digger carries, sets down and looks for.</summary>
static class Kit
{
    static readonly Material Ash = Surfaces.Wood(.3f, 2, .15f, .25f, new(.52f, .38f, .24f)), Leather = Surfaces.Fabric(new(.16f, .09f, .05f)), Rust = Surfaces.Metal(rust: .42f, brushed: .3f, color: "#8b8680"), Copper = Surfaces.Metal(rust: .04f, brushed: .4f, color: "#c4713f"), Steel = Surfaces.Metal(rust: .02f, brushed: .5f, polish: .5f, color: "#a9b1b8"), Paper = Surfaces.Paint(new(.52f, .10f, .07f), .3f, 0, .5f);
    static Kit() { foreach (var m in (Material[])[Ash, Leather, Rust, Copper, Steel, Paper]) m.Weathering = .15f; } // what is in the hands is not snowed in
    static readonly Dictionary<int, Mesh> picks = [];
    /// <summary>A pick with its shaft along Y and the point ahead. The better hands of the smith show in the metal: rusty iron, copper, steel.</summary>
    public static Mesh Pick(int level) => picks.TryGetValue(level, out var m) ? m : picks[level] = Mesh.Build(b =>
    {
        b.Detail = false; b.Part(Ash).Tube([.. Enumerable.Range(0, 13).Select(i => new Vector3(0, -.36f + i * .066f, MathF.Sin(i * .5f) * .004f))], i => .0165f + (i > 9 ? (i - 9) * .0018f : 0) + (i == 0 ? .003f : 0), 12);
        b.Part(Leather).Tube([.. Enumerable.Range(0, 7).Select(i => new Vector3(0, -.32f + i * .028f, 0))], i => .0186f + (i % 2) * .0008f, 12);
        // From the chisel behind over the eye to the point ahead
        b.Part(level switch { 0 => Rust, 1 => Copper, _ => Steel }); float size = 1 + level * .09f;
        Vector3[] Cut(float z, float h, float w) { float y = .395f - z * z * 1.15f; z *= size; return [new(w, y - h, z), new(w, y + h, z), new(-w, y + h, z), new(-w, y - h, z)]; }
        b.Loft(Cut(-.235f, .003f, .027f), Cut(-.2f, .008f, .023f), Cut(-.1f, .014f, .017f), Cut(-.035f, .021f, .024f), Cut(.035f, .021f, .024f), Cut(.1f, .015f, .016f), Cut(.2f, .010f, .010f), Cut(.262f, .006f, .006f), Cut(.285f, .0015f, .0015f));
        b.Box(new(0, .395f, 0), new(.052f, .062f, .06f));
    });
    public static readonly Lazy<Mesh> Charge = new(() => Mesh.Build(b =>
    {
        b.Detail = false; b.Part(Paper); for (int i = 0; i < 3; ++i) b.Capsule(Maths.Around(i * 120) * .021f, .019f, .19f, 12); b.Part(Leather); foreach (float y in (float[])[-.05f, .05f]) b.Torus(new(0, y, 0), .04f, .004f, 20);
        b.Part(Ash).Tube([new(0, .09f, 0), new(.01f, .13f, .01f), new(.03f, .16f, 0)], _ => .003f, 6);
    }));
    /// <summary>A stake with a hook. The lantern hangs at the origin.</summary>
    public static readonly Lazy<Mesh> Stake = new(() => Mesh.Build(b => { b.Part(Ash).Tube([new(-.16f, -1.15f, 0), new(-.165f, -.4f, .005f), new(-.155f, .28f, 0)], i => .026f - i * .004f, 9); b.Part(Rust).Tube([new(-.155f, .22f, 0), new(-.1f, .25f, 0), new(-.03f, .25f, 0), new(0, .21f, 0)], _ => .007f, 7); }));
    static readonly Material Hot = new(new Color(.035f, .03f, .03f), .8f) { Glow = new(1, .36f, .05f), GlowPower = 7, GlowMap = Texture.Paint(256, 256, (u, v) => { float n = Noise.Fbm(u * 7, v * 7, 4) * .5f + .5f, seam = 1 - MathF.Abs(Noise.Fbm(u * 5 + 9, v * 5, 3)) * 5; float heat = Maths.Clamp01(MathF.Max(seam, n * 1.6f - .7f)); return new Color(1, .55f + .45f * heat, .4f) * (.12f + .88f * heat * heat); }) };
    public static readonly Lazy<Mesh> Ember = new(() => Mesh.Build(b => { b.Part(Hot).Rock(default, .27f, 5, .75f, 12); b.Rock(new(.16f, -.08f, .05f), .12f, 8, .8f, 8).Rock(new(-.13f, -.1f, -.1f), .1f, 9, .8f, 8); }));
    /// <summary>A crust of ice for the edges of the view.</summary>
    public static Texture Frost => field ??= Texture.Paint(960, 540, (u, v) =>
    {
        float x = u * 2 - 1, y = v * 2 - 1, edge = MathF.Pow(MathF.Pow(MathF.Abs(x), 3.2f) + MathF.Pow(MathF.Abs(y), 3.2f), 1 / 3.2f), needles = 1 - MathF.Abs(Noise.Fbm(u * 22 + Noise.At(v * 9, u * 9) * 2.4f, v * 13, 4)) * 2.6f, fine = 1 - MathF.Abs(Noise.Fbm(u * 60 + Noise.At(v * 30, u * 30) * 1.6f, v * 34, 3, .5f, 4)) * 2.8f;
        float k = Maths.Smooth(.90f, 1.22f, edge + needles * .15f + fine * .05f); return new(.80f + fine * .12f, .89f + fine * .09f, 1, k * (.45f + .5f * Maths.Clamp01(needles * .7f + fine * .5f)));
    });
}

/// <summary>A lamp that stays where it was set. The cold and the gnawer keep away from it.</summary>
sealed class Lamp : Component
{
    public static readonly List<Lamp> All = []; public const float Reach = 7.5f;
    Light light = null!; float shown; readonly float phase = Rng.Game.Range(0, 100f);
    public static Lamp Set(Vector3 at) => World.Spawn<Lamp>(at);
    public override void Start()
    {
        All.Add(this); Node.Name = "Lamp"; Node.Add<MeshView>(v => { v.Mesh = Home.Lantern.Value; v.Shadows = false; }); light = Node.Add<Light>(l => { l.Color = new(1, .8f, .57f); l.Power = 0; l.Range = 13; l.Radius = .5f; });
        // It stands on the ground if there is any close below, and otherwise hangs
        if (Physics.Ray(Position, -Vector3.UnitY, out var floor, 1.6f, Layers.Only(Layers.World)) && floor.Distance > .5f) Node.Spawn("Stake", new(0, 1.15f - floor.Distance, 0), Maths.Yaw(phase * 3.6f)).Add<MeshView>(v => v.Mesh = Kit.Stake.Value);
    }
    public override void Stop() => All.Remove(this);
    public override void Frame()
    {
        shown = Maths.Damp(shown, 1, 5, Time.Delta); float t = (float)Time.Now + phase; light.Power = shown * 9 * (1 + .07f * MathF.Sin(t * 9) * MathF.Sin(t * 5.3f));
        // Shadows only for the two that matter most
        if (Time.Frame % 20 == 0 && Camera.Main is { } eye) { float far = Vector3.DistanceSquared(Position, eye.Position); int nearer = 0; foreach (var l in All) if (l != this && Vector3.DistanceSquared(l.Position, eye.Position) < far) ++nearer; bool on = nearer < 2 && far < 30 * 30; if (light.Shadows != on) light.Shadows = on; }
    }
    public static bool Near(Vector3 at, float within = Reach) { foreach (var l in All) if (Vector3.DistanceSquared(l.Position, at) < within * within) return true; return false; }
}

/// <summary>One of the five. It hums and glows in the rock until somebody takes it.</summary>
sealed class Ember : Component
{
    public static readonly List<Ember> All = []; public int Number; Light light = null!; MeshView view = null!;
    public override void Start()
    {
        All.Add(this); Node.Name = "Ember"; view = Node.Spawn("Coal").Add<MeshView>(v => v.Mesh = Kit.Ember.Value); light = Node.Spawn("Glow", new(0, 1.3f, 0)).Add<Light>(l => { l.Color = new(1, .56f, .3f); l.Power = 14; l.Range = 9; l.Radius = .2f; l.Shadows = true; });
        Node.Add<SoundSource>(s => { s.Sound = Sound.Load("engine/sounds/hum.ogg"); s.Gain = .5f; s.Pitch = .8f + Number * .09f; s.Range = 26; s.Near = 1.5f; });
    }
    public override void Stop() => All.Remove(this);
    public override void Frame() { float beat = .5f + .5f * MathF.Sin((float)Time.Now * 2.1f + Number); light.Power = 7 + 6 * beat; view.Glow = Color.White * (.7f + .5f * beat); view.Node.LocalRotation = Maths.Yaw((float)Time.Now * 9); }
}
