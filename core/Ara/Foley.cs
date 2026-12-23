namespace Ara;

/// <summary>What a thing sounds like when it is stepped on, hit or broken.</summary>
public enum Stuff { Auto, Stone, Wood, Metal, Glass, Soft, Dirt, Grass, Gravel, Sand, Snow, Water }

/// <summary>The noises of things that touch: steps, knocks and breaks. Materials know what they are made of, so the right sound comes by itself.</summary>
public static class Foley
{
    /// <summary>Loudness of everything here, 0 for none.</summary>
    public static float Volume { get; set; } = 1;

    static readonly (string word, Stuff stuff)[] words =
    [
        ("mossrock", Stuff.Stone), ("sandstone", Stuff.Stone), ("brick", Stuff.Stone), ("cobble", Stuff.Stone), ("pavement", Stuff.Stone), ("concrete", Stuff.Stone), ("asphalt", Stuff.Stone), ("snow", Stuff.Snow), ("ice", Stuff.Glass), ("glass", Stuff.Glass), ("sand", Stuff.Sand), ("beach", Stuff.Sand), ("gravel", Stuff.Gravel), ("pebbles", Stuff.Gravel), ("grass", Stuff.Grass), ("turf", Stuff.Grass), ("leaves", Stuff.Grass), ("litter", Stuff.Grass),
        ("soil", Stuff.Dirt), ("dirt", Stuff.Dirt), ("mud", Stuff.Dirt), ("clay", Stuff.Dirt), ("ground", Stuff.Dirt), ("wood", Stuff.Wood), ("plank", Stuff.Wood), ("board", Stuff.Wood), ("timber", Stuff.Wood), ("bark", Stuff.Wood), ("pine", Stuff.Wood),
        ("metal", Stuff.Metal), ("steel", Stuff.Metal), ("iron", Stuff.Metal), ("panels", Stuff.Metal), ("paint", Stuff.Metal), ("fabric", Stuff.Soft), ("cloth", Stuff.Soft), ("leather", Stuff.Soft), ("denim", Stuff.Soft), ("skin", Stuff.Soft), ("carpet", Stuff.Soft), ("water", Stuff.Water), ("stream", Stuff.Water)
    ];
    static Stuff Named(string? name) { if (name != null) foreach (var (word, stuff) in words) if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return stuff; return Stuff.Auto; }
    /// <summary>What a material is made of: its own Stuff, or a guess from its surface, scan and name.</summary>
    public static Stuff Of(Material? m)
    {
        if (m == null) return Stuff.Stone;
        if (m.Stuff != Stuff.Auto) return m.Stuff;
        var s = m.Surface is "Ground" or "Scanned" or "Rock" && m.Scans is [var scan, ..] ? Named(scan) : Named(m.Surface);
        if (s == Stuff.Auto) s = Named(m.Name);
        return s != Stuff.Auto ? s : m.Metalness > .5f ? Stuff.Metal : m.Blend is Blend.Alpha or Blend.Premultiplied ? Stuff.Glass : Stuff.Stone;
    }
    /// <summary>What is at this place on a thing. The place matters for landscapes, which are many things at once.</summary>
    public static Stuff Of(Node? n, Vector3 at)
    {
        if (n == null) return Stuff.Stone;
        if (n.Above<Terrain>() is { } land) return land.Stuff(at);
        if (n.Above<Blocks>() is { } blocks) return blocks.Of(at)?.Stuff ?? Stuff.Stone;
        if (n.Above<Volume>() is { } volume) return volume.Stuff(at);
        if (n.Get<Character>() != null || n.Get<Fallen>() != null) return Stuff.Soft;
        if (n.Get<Road>() != null || n.Above<Road>() != null) return Stuff.Stone;
        if (n.Get<MeshView>() is { Mesh: { } mesh } v) return Of(v.Material ?? mesh.MainMaterial);
        if (n.Get<ModelView>()?.Model is { Materials: [var first, ..] }) return Of(first);
        return n.Below<MeshView>().FirstOrDefault(v => v.Mesh != null) is { } below ? Of(below.Material ?? below.Mesh!.MainMaterial) : Stuff.Stone;
    }

    static string Family(Stuff s) => s switch { Stuff.Wood => "wood", Stuff.Metal => "metal", Stuff.Soft or Stuff.Grass or Stuff.Dirt or Stuff.Sand or Stuff.Snow => "soft", _ => "stone" };
    /// <summary>One footstep. speed is that of the walker in m/s, weight 1 for a person.</summary>
    public static void Step(Vector3 at, Stuff on, float speed = 2, float weight = 1)
    {
        var name = on switch { Stuff.Auto or Stuff.Glass => "stone", Stuff.Soft => "dirt", _ => on.ToString().ToLowerInvariant() };
        Play("step_" + name, at, Maths.Lerp(.3f, .85f, Maths.Clamp01(speed / 6)) * MathF.Min(1.3f, weight), Rng.Game.Range(.93f, 1.07f) / MathF.Pow(MathF.Max(.05f, weight), .12f), 26);
    }
    /// <summary>Two things knocking together at a speed in m/s. Heavier ones sound deeper.</summary>
    public static void Hit(Vector3 at, Stuff of, float speed = 4, float kilos = 20)
        => Play("hit_" + Family(of), at, Maths.Clamp01(speed / 9) * Math.Clamp(MathF.Pow(kilos / 20, .25f), .35f, 1.3f), (of == Stuff.Glass ? 1.9f : 1) * Math.Clamp(MathF.Pow(MathF.Max(.05f, kilos) / 20, -.13f), .6f, 1.9f) * Rng.Game.Range(.94f, 1.06f), 45);
    /// <summary>Something coming apart. size in metres.</summary>
    public static void Break(Vector3 at, Stuff of, float size = 1)
        => Play(of switch { Stuff.Glass => "break_glass", Stuff.Wood => "break_wood", Stuff.Metal => "hit_metal", Stuff.Soft => "hit_soft", _ => "break_stone" }, at, Math.Clamp(.45f + size * .3f, .4f, 1.4f), Math.Clamp(MathF.Pow(MathF.Max(.1f, size), -.2f), .6f, 1.5f) * Rng.Game.Range(.93f, 1.07f), 50 + size * 30);
    /// <summary>A blast of about this radius in metres. Far away only its rumble arrives, and late.</summary>
    public static void Blast(Vector3 at, float radius = 4)
    {
        float far = Audio.Far(at), size = Math.Clamp(radius / 4, .4f, 3);
        World.After(Physics.Gravity == default ? 0 : MathF.Min(3, far / 343), () => // space battles in films are heard at once
        {
            float near = 1 - Maths.Smooth(40, 220, far);
            if (near > 0) Play(radius < 2.5f ? "boom_small" : "boom", at, near * 1.5f * MathF.Sqrt(size), MathF.Pow(size, -.25f) * Rng.Game.Range(.92f, 1.08f), 260 * size, 6);
            if (near < 1) Play("boom_far", at, (1 - near) * 1.3f * MathF.Sqrt(size), MathF.Pow(size, -.2f) * Rng.Game.Range(.9f, 1.1f), 1600 * size, 40);
        });
    }
    static void Play(string family, Vector3 at, float gain, float pitch, float range, float near = 1.5f)
    {
        gain *= Volume; if (gain < .015f || Audio.Far(at) > range) return;
        Sound.Pick("engine/sounds/" + family)?.Play(at, gain, pitch, range, Bus.Effects, near);
    }
    internal static SoundSource Loop(Node n, string name, float gain, float range, float near, float pitch = 1)
        => n.Add<SoundSource>(s => { s.Sound = Sound.Load($"engine/sounds/{name}.ogg"); s.Gain = gain; s.Range = range; s.Near = near; s.Pitch = pitch; s.Bus = Bus.Ambience; });
}

/// <summary>Footsteps for anything that walks. It watches the feet of an animated model, two or four of them, or listens to a FirstPerson, and hears what they land on.</summary>
[Menu("Sound", "footprints")]
public sealed class Steps : Component
{
    [Range(0, 2)] public float Gain { get; set; } = 1;
    /// <summary>1 for a person. Horses are 2 or so, a mouse .1.</summary>
    public float Weight { get; set; } = 1;
    /// <summary>Use these sounds instead of those of the ground, such as "engine/sounds/hoof". One of name_0, name_1 and so on is picked each time.</summary>
    public string Sounds { get; set; } = "";
    /// <summary>Leave prints in snow, sand and bare earth: boots on two feet, round hooves or paws on four. The oldest vanish first.</summary>
    public bool Prints { get; set; } = true;
    /// <summary>Raised at every step with the place, what is there and the speed.</summary>
    public event Action<Vector3, Stuff, float>? Stepped;
    sealed class Foot { public required ModelView.Handle at; public float low = 9, high = -9; public bool up; }
    Foot[] feet = []; Model? of; Vector3 last; float speed; double stroke;
    Character? Body => Node.Above<Character>();
    public override void Start()
    {
        last = Position;
        if (Get<FirstPerson>() is { } eyes) eyes.Stepped += s => Land(Position, s);
        if (Body is { } b) b.Landed += s => { if (s > 2) { Land(Position, 3 + s); Land(Position, 2 + s); } };
    }
    static readonly string[] feetNames = ["foot", "hoof", "paw", "hand", "toe", "finger"];
    public override void LateFrame()
    {
        float dt = Time.Delta; if (dt < 1e-4f) return;
        var v = (Position - last) / dt; last = Position; if (v.Length() < 60) speed = Maths.Damp(speed, v.Flat().Length(), 8, dt);
        if (Body is { Swimming: true } b) { if (speed > .6f && b.Deep < b.Height && Time.Now > stroke) { stroke = Time.Now + 1.6 / MathF.Max(1.2f, speed); Foley.Step(Position + Vector3.UnitY * b.Deep, Stuff.Water, 3, Weight * Gain); } return; }
        if (Get<ModelView>() is not { Model: { } model } view) return;
        if (of != model)
        {
            // One bone for each foot. Hands count when they stand on the ground, and toes when the ankle is high up, as those of a horse are.
            of = model; float tall = model.Bounds.Size.Y; var found = new List<(ModelView.Handle at, Vector3 rest)>(); Matrix4x4.Invert(Node.Matrix, out var local);
            foreach (var word in feetNames) foreach (var p in model.Parts) if (p.Name.Contains(word, StringComparison.OrdinalIgnoreCase) && view.Part(p.Name) is { } h)
            {
                var rest = Vector3.Transform(h.World.Translation, local);
                if (rest.Y < tall * .13f && rest.Y > -tall * .05f && MathF.Abs(rest.X) > .01f && !found.Any(f => f.rest.X * rest.X > 0 && Vector3.Distance(f.rest, rest) < tall * .28f)) found.Add((h, rest));
            }
            feet = [.. found.Select(f => new Foot { at = f.at })];
        }
        if (Audio.Far(Position) > 40) return;
        bool grounded = Body?.Grounded ?? true;
        foreach (var f in feet)
        {
            float h = Height(f.at); f.low = MathF.Min(f.low + dt * .04f, h); f.high = MathF.Max(f.high - dt * .12f, h);
            float lift = f.high - f.low;
            if (h > f.low + lift * .5f) f.up = true;
            else if (f.up && h < f.low + lift * .2f) { f.up = false; if (grounded && lift > .035f && speed > .25f) Land(f.at.World.Translation, speed); }
        }
    }
    float Height(ModelView.Handle h) => h.World.Translation.Y - Position.Y;
    void Land(Vector3 at, float speed)
    {
        at.Y = Position.Y; var on = Stuff.Auto; float deep = Water.Height(at.X, at.Z) - at.Y;
        if (deep > .9f) return; // swimming
        if (deep > .03f) on = Stuff.Water;
        else if (Physics.Ray(at + Vector3.UnitY * .5f, -Vector3.UnitY, out var hit, 1.2f, Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris))) { on = Foley.Of(hit.Node, hit.Point); Print(hit, on); }
        else if (Terrain.Main is { } land) on = land.Stuff(at);
        Stepped?.Invoke(at, on, speed);
        if (Gain <= 0) return;
        if (Sounds != "" && on != Stuff.Water) Sound.Pick(Sounds)?.Play(at, Gain * Foley.Volume * Maths.Lerp(.35f, 1, Maths.Clamp01(speed / 8)), Rng.Game.Range(.92f, 1.08f), 45);
        else Foley.Step(at, on, speed, Weight * Gain);
    }

    // ---- prints
    static Texture? boot, bootBumps, paw, pawBumps; static readonly Queue<Node> prints = []; bool left;
    void Print(Hit hit, Stuff on)
    {
        if (!Prints || hit.Body is { Kind: not BodyKind.Static }) return;
        Color? tint = on switch { Stuff.Snow => new(.50f, .57f, .68f, .75f), Stuff.Sand => new(.30f, .23f, .15f, .6f), Stuff.Dirt => new(.07f, .055f, .04f, .4f), _ => null };
        if (tint is not { } c) return;
        bool two = feet.Length < 3; float size = MathF.Cbrt(MathF.Max(.02f, Weight)); left = !left; float side = left ? -1 : 1;
        boot ??= Pressed(Boot, false); bootBumps ??= Pressed(Boot, true); paw ??= Pressed(Paw, false); pawBumps ??= Pressed(Paw, true);
        // A FirstPerson has no feet to watch, so left and right come from here.
        var ahead = Vector3.Transform(Node.Forward, Maths.Yaw(side * 6)); var n = World.Spawn("Print", hit.Point + (feet.Length == 0 ? Node.Right * (side * .11f) : default), Maths.Look(-hit.Normal, ahead)); n.Helper = true;
        n.LocalScale = new((two ? .125f : .12f) * size, (two ? .32f : .14f) * size, .25f); n.Add<Decal>(d => { d.Map = two ? boot : paw; d.NormalMap = two ? bootBumps : pawBumps; d.Color = c; d.Slope = 0; });
        prints.Enqueue(n); while (prints.Count > 90) if (prints.Dequeue() is { Alive: true } old) old.Destroy();
    }
    // How deep each spot of a print is, 0 to 1, from x across and y from heel to toe, both -1 to 1
    static float Boot(float x, float y)
    {
        static float Oval(float x, float y, float w, float h) => MathF.Sqrt(x * x / (w * w) + y * y / (h * h)) - 1;
        float d = MathF.Min(MathF.Min(Oval(x - .04f, y - .36f, .78f, .56f), Oval(x, y + .60f, .60f, .33f)), MathF.Max(MathF.Abs(x) - .46f, MathF.Abs(y + .2f) - .36f));
        return Maths.Smooth(.16f, -.14f, d) * (.86f + .14f * MathF.Sin(y * 34) * Maths.Smooth(-.1f, -.3f, d));
    }
    static float Paw(float x, float y) { float r = MathF.Sqrt(x * x + y * y); return Maths.Smooth(.86f, .6f, r) * (1 - .45f * Maths.Smooth(.3f, .1f, MathF.Abs(x)) * Maths.Smooth(.35f, -.5f, y)); }
    static Texture Pressed(Func<float, float, float> deep, bool bumps) => Texture.Paint(64, 128, (u, v) =>
    {
        float x = (u - .5f) * 2.2f, y = (.5f - v) * 2.2f; if (!bumps) return new(1, 1, 1, Maths.Clamp01(deep(x, y)));
        const float e = .035f; var n = Vector3.Normalize(new((deep(x + e, y) - deep(x - e, y)) * 4, (deep(x, y - e) - deep(x, y + e)) * 4, 1)); return new(n.X * .5f + .5f, n.Y * .5f + .5f, n.Z * .5f + .5f);
    }, !bumps);
}

/// <summary>Sounds when the Body on this node hits something, by what it is made of and how heavy it is.</summary>
[Menu("Sound", "drum")]
public sealed class Knocks : Component
{
    /// <summary>What it is made of. Auto asks the material.</summary>
    public Stuff Stuff { get; set; }
    /// <summary>Slower touches in m/s stay silent.</summary>
    public float Softest { get; set; } = 1.2f;
    double quiet;
    public override void Touch(Contact c)
    {
        if (c.Zone || c.Speed < Softest || Time.Now < quiet) return;
        quiet = Time.Now + .09;
        var body = Get<Body>();
        Foley.Hit(c.Point, Stuff != Stuff.Auto ? Stuff : Foley.Of(Node, c.Point), c.Speed - Softest * .7f, body is { Kind: BodyKind.Dynamic } ? body.ActualMass : 60);
    }
}
