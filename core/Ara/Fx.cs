namespace Ara;

/// <summary>Ready-made effects with real depth: baked gas that every light shades, sparks, debris and marks. One line each.
/// They bring their own sounds, see Foley.Volume. Use Physics.Blast to push things around.</summary>
public static class Fx
{
    /// <summary>What the first blast would have to make, for games that had one the last time.</summary>
    internal static void Ahead() { _ = (Dot, Star, Ring, Scorch, Hole, Chunks, Rubble.Ready, Streaks); if (Physics.Gravity == default) _ = (Front, Scrap.Ready); if (World.Weather.Ocean || World.All<River>().Any()) _ = Plunge.Ready; }

    // ---- one-shot effects. Emitters are shared, so a hundred impacts cost no more setup than one.

    /// <summary>A fireball of about this radius in metres, with flash, shock wave, sparks, debris, smoke and a scorch mark. Where there is no gravity nothing rises or falls: it bursts to all sides.</summary>
    public static void Explosion(Vector3 at, float radius = 4, bool debris = true)
    {
        if (Physics.Gravity == default) { InSpace(at, radius, debris); return; }
        bool grounded = Physics.Ray(at + Vector3.UnitY * .2f, -Vector3.UnitY, out var floor, radius * 1.2f);
        int c = radius < 2.5f ? 0 : radius < 7 ? 1 : 2; // bigger ones roll more slowly
        float life = c switch { 0 => 1.1f, 1 => 1.8f, _ => 2.8f };
        var fire = Shared($"fireball{c}", p => { Gas(p, "explosion", new(.35f, .33f, .31f), new(1, .52f, .17f), 24); p.Life = life; p.LifeRandom = .25f; p.Size = 1; p.Random = .35f; p.Turn = .12f; p.Grow = 1.12f; p.Spread = .25f; p.FadeIn = 0; p.FadeOut = .72f; });
        fire.Burst(1, at + Vector3.UnitY * radius * .45f, null, null, radius * 1.5f);
        fire.Burst(3, at + Vector3.UnitY * radius * .25f, null, null, radius * .85f);
        var smoke = Shared($"aftermath{c}", p => { Gas(p, "smoke", new(.16f, .15f, .145f)); p.Life = life * 3; p.Size = .8f; p.Grow = 1.9f; p.Random = .7f; p.Spread = .5f; p.Velocity = Vector3.UnitY * .35f; p.Drag = .975f; p.FadeIn = .12f; p.FadeOut = .3f; });
        World.After(life * .22f, () => smoke.Burst(6, at + Vector3.UnitY * radius * .7f, Vector3.UnitZ, new(1, 1, 1, .75f), radius));
        Streaks.Burst(40, at, Vector3.UnitY, new(1, .72f, .38f), MathF.Max(1, radius * .4f));
        Shared("shock", p => { p.Material = new() { NormalMap = Ring, Blend = Blend.Alpha }; p.Look = ParticleLook.Distort; p.Life = .32f; p.LifeRandom = 0; p.Size = .4f; p.Grow = 7; p.Random = 0; p.FadeIn = 0; p.FadeOut = 1; }).Burst(1, at, null, Color.White.Fade(Maths.Clamp01(radius * 1.2f / Vector3.Distance(at, Ara.Camera.Main?.Position ?? at + Vector3.UnitY * 40))), radius * .8f); // bends the picture less from afar
        Flash(at + Vector3.UnitY * radius * .3f, new(1, .72f, .45f), 160 * radius * MathF.Min(radius, 5), radius * 8, .03f, life * .22f, radius * .25f);
        if (grounded)
        {
            Dust(floor.Point, radius * 1.1f, DustOf(floor.Node, floor.Point), .8f);
            if (floor.Body is not { Kind: BodyKind.Dynamic }) Mark(floor, Scorch, radius * 2.2f, new(.02f, .018f, .016f, .94f), 60);
        }
        if (debris) Debris(at, radius, (int)Math.Clamp(radius * 3, 5, 26));
        Ara.Camera.Shake(.9f, at, radius * 9); Foley.Blast(at, radius);
    }

    static void InSpace(Vector3 at, float radius, bool debris)
    {
        int c = radius < 14 ? 0 : radius < 50 ? 1 : 2; float life = c switch { 0 => .9f, 1 => 1.7f, _ => 3.4f };
        // First a white flash, then fire that swells and burns out, a thin shell running ahead of it, and glowing scraps that never slow down
        Shared($"core{c}", p => { p.Material = new() { Map = Dot, Blend = Blend.Add, Glow = Color.White, GlowPower = 11 }; p.Life = life * .12f; p.LifeRandom = 0; p.Size = 1.25f; p.Grow = 1.5f; p.Random = 0; p.FadeIn = 0; p.FadeOut = 0; }).Burst(1, at, null, new(1, .82f, .62f), radius);
        Shared($"spacefire{c}", p => { Gas(p, "explosion", new(.12f, .1f, .1f), new(1, .46f, .15f), 40); p.Life = life * 1.25f; p.LifeRandom = .35f; p.Size = 1; p.Random = .5f; p.Grow = 1.6f; p.Spread = .5f / life; p.Drag = .97f; p.FadeIn = 0; p.FadeOut = .3f; }).Burst(7, at, null, null, radius);
        Shared($"front{c}", p => { p.Material = new() { Map = Front, Blend = Blend.Add, Glow = Color.White, GlowPower = 2.4f }; p.Life = life * .7f; p.LifeRandom = 0; p.Size = .8f; p.Grow = 7; p.Random = 0; p.FadeIn = 0; p.FadeOut = 0; }).Burst(1, at, null, new(1, .7f, .5f), radius);
        Shared($"embers{c}", p => { p.Material = new() { Map = Dot, Blend = Blend.Add, Glow = Color.White, GlowPower = 14 }; p.Max = 6000; p.Life = life * 1.5f; p.LifeRandom = 1; p.Size = c switch { 0 => .026f, 1 => .015f, _ => .0055f }; p.Grow = .3f; p.Random = 1; p.Spread = 2.2f / MathF.Sqrt(life); p.Streak = .03f; p.Turn = 0; p.Drag = 1; p.FadeIn = 0; p.FadeOut = .1f; }).Burst(c switch { 0 => 60, 1 => 110, _ => 150 }, at, null, new(1, .6f, .28f), radius);
        Flash(at, new(1, .72f, .45f), 130 * radius * MathF.Min(radius, 40), radius * 12, .04f, life * .5f, radius * .6f);
        if (debris) Debris(at, radius, (int)Math.Clamp(radius, 6, 22), Scrap, MathF.Min(.5f, radius * .025f));
        Ara.Camera.Shake(.9f, at, radius * 9); Foley.Blast(at, radius);
    }

    /// <summary>A puff of smoke or steam.</summary>
    public static void Smoke(Vector3 at, float size = 1, Color? color = null, int count = 3)
        => Shared("smoke", p => { Gas(p, "smoke", Color.White); p.Life = 2.6f; p.Size = .6f; p.Grow = 1.8f; p.Random = .6f; p.Spread = .5f; p.Velocity = Vector3.UnitY * .5f; p.Drag = .97f; p.FadeIn = .06f; p.FadeOut = .3f; }).Burst(count, at, Vector3.UnitZ, color ?? new(.75f, .75f, .76f, .8f), size);

    /// <summary>Earth thrown up by an impact, a landing or a skid.</summary>
    public static void Dust(Vector3 at, float size = 1, Color? color = null, float strength = 1)
    {
        var tint = (color ?? new(.62f, .54f, .44f)).Fade(strength);
        Shared("dust", p => { Gas(p, "dust", Color.White); p.Life = 2.4f; p.Size = 1; p.Grow = 1.35f; p.Random = .5f; p.Turn = .06f; p.Spread = .8f; p.Velocity = Vector3.UnitY * .2f; p.Drag = .94f; p.FadeIn = .02f; p.FadeOut = .25f; }).Burst(3, at + Vector3.UnitY * size * .55f, Vector3.UnitZ, tint, size);
        Shared("dustring", p => { Gas(p, "smoke", Color.White); p.Life = 2; p.Size = .5f; p.Grow = 2.1f; p.Random = .9f; p.Spread = 5; p.Drag = .9f; p.FadeIn = .04f; p.FadeOut = .2f; }).Burst(7, at + Vector3.UnitY * size * .22f, Vector3.UnitZ, tint.Fade(.55f), size);
    }

    /// <summary>Hot metal flying off in a direction. Bounces on what the camera sees.</summary>
    public static void Sparks(Vector3 at, Vector3 direction, int count = 24, Color? color = null, float speed = 1)
        => Shared("sparks", p =>
        {
            p.Material = new() { Map = Dot, Blend = Blend.Add, Glow = new(1, 1, 1), GlowPower = 14 }; p.Max = 6000; p.Life = .7f; p.LifeRandom = .9f; p.Size = .014f; p.Grow = .3f; p.Random = 1; p.Spread = 7; p.Velocity = Vector3.UnitZ * 5;
            p.Gravity = Physics.Gravity; p.Streak = .05f; p.Turn = 0; p.Collide = true; p.Bounce = .45f; p.Drag = .992f; p.FadeIn = 0; p.FadeOut = .6f;
        }).Burst(count, at, direction, color ?? new(1, .66f, .28f), speed);
    static Particles Streaks => Shared("streaks", p =>
    {
        p.Material = new() { Map = Dot, Blend = Blend.Add, Glow = new(1, 1, 1), GlowPower = 34 }; p.Max = 4000; p.Life = 1.5f; p.LifeRandom = 1; p.Size = .022f; p.Grow = .2f; p.Random = 1; p.Spread = 13; p.Velocity = Vector3.UnitZ * 3.5f;
        p.Gravity = Physics.Gravity * .8f; p.Streak = .045f; p.Turn = 0; p.Collide = true; p.Bounce = .35f; p.Drag = .985f; p.FadeIn = 0; p.FadeOut = .55f;
    });

    /// <summary>Flash and smoke of a gun at the end of its barrel.</summary>
    public static void Muzzle(Vector3 at, Vector3 direction, float size = 1, Color? color = null)
    {
        var tint = color ?? new(1, .7f, .36f);
        Shared("muzzle", p => { p.Material = new() { Map = Star, Blend = Blend.Add, Glow = new(1, 1, 1), GlowPower = 30 }; p.Life = .05f; p.LifeRandom = .4f; p.Size = .16f; p.Grow = 1.5f; p.Random = .7f; p.FadeIn = 0; p.FadeOut = .2f; }).Burst(2, at + direction * .08f * size, null, tint, size);
        Shared("muzzlesmoke", p => { Gas(p, "smoke", Color.White); p.Life = .9f; p.Size = .1f; p.Grow = 4; p.Random = .6f; p.Spread = .4f; p.Velocity = Vector3.UnitZ * 3; p.Drag = .92f; p.FadeIn = .25f; p.FadeOut = .1f; }).Burst(1, at + direction * .15f * size, direction, new(.6f, .6f, .6f, .07f), size); // thin, or a burst hides what it is aimed at
        Flash(at + direction * .35f, tint, 12 * size, 9 * size, 0, .05f);
    }

    /// <summary>A thin glowing rod, a metre long, that points along +Z.</summary>
    public static Mesh Beam => field ??= Mesh.Build(b => { b.Detail = false; b.Part(new(Color.Black, 1) { Glow = Color.White, GlowPower = 60 }); b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2); b.Cylinder(default, .011f, .004f, 1, 6); });
    /// <summary>The streak of a bullet. Only for show: it takes a moment to arrive.</summary>
    public static void Tracer(Vector3 from, Vector3 to, Color? color = null, float speed = 420)
    {
        float far = Vector3.Distance(from, to), length = MathF.Min(far * .6f, 5); if (far < 2) return;
        var way = (to - from) / far; var n = World.Spawn("Tracer", from + way * length * .5f, Maths.Look(way)); n.Helper = true; n.LocalScale = new(1, 1, length);
        var tint = color ?? new(1, .72f, .36f); n.Add<MeshView>(v => { v.Mesh = Beam; v.Glow = tint; v.Shadows = false; });
        World.Tween(MathF.Max(.03f, (far - length) / speed), k =>
        {
            if (!n.Alive) return; var at = from + way * (length * .5f + (far - length) * k); n.Position = at;
            // One that passes the eye would look like a beam, so it is thinner the closer it comes
            if (Camera.Main is { } eye) { var to = eye.Position - at; float near = (to - way * Math.Clamp(Vector3.Dot(to, way), -length / 2, length / 2)).Length(), wide = Math.Clamp(near / 9, .1f, 1); n.LocalScale = new(wide, wide, length); }
        }, Ease.Linear, n.Destroy);
    }
    /// <summary>A small burst of dust or cloth where something soft was hit.</summary>
    public static void Puff(Vector3 at, Vector3 way, Color color, float size = 1)
        => Shared("puff", p => { Gas(p, "dust", Color.White); p.Life = .55f; p.Size = .2f; p.Grow = 2; p.Random = .6f; p.Turn = .1f; p.Spread = .35f; p.Velocity = Vector3.UnitZ * .8f; p.Drag = .93f; p.FadeIn = 0; p.FadeOut = .2f; }).Burst(3, at, way, color, size);

    /// <summary>Ground or a block that comes away: crumbs that fall and bounce, a little dust in its colour, and its sound. For digging: Fx.Crumbs(hit.Point, hit.Normal, land.Dig(hit.Point, 1.5f).Most.Color).</summary>
    public static void Crumbs(Vector3 at, Vector3 way, Color color, float size = 1, Stuff of = Stuff.Dirt)
    {
        // Sunlit dust is brighter than the ground it comes from
        Shared("cloud", p => { Gas(p, "dust", Color.White); p.Life = 1.1f; p.LifeRandom = .6f; p.Size = .32f; p.Grow = 3; p.Random = .7f; p.Turn = .15f; p.Spread = 1.5f; p.Velocity = Vector3.UnitZ * .7f; p.Drag = .92f; p.FadeIn = 0; p.FadeOut = .05f; }).Burst(4, at, way, (color * .5f).Fade(Loose(of) ? .22f : .16f), size);
        Shared("crumbs", p => { p.Material = new(Color.White, .95f) { Map = Clod, Blend = Blend.Alpha }; p.Look = ParticleLook.Lit; p.Max = 3000; p.Life = 1.7f; p.LifeRandom = .6f; p.Size = .042f; p.Random = 1.1f; p.Spread = 2.2f; p.Velocity = Vector3.UnitZ * 2.6f; p.Gravity = Physics.Gravity; p.Turn = .6f; p.Drag = .99f; p.Collide = true; p.Bounce = .25f; p.FadeIn = 0; p.FadeOut = .9f; }).Burst((int)(48 * MathF.Min(3, size)), at, way, color * .5f, size);
        Foley.Break(at, of, size * .5f);
    }

    // A chip of ground: a few flat sides, the upper ones lighter
    static Texture Clod => field ??= Texture.Paint(64, 64, (u, v) =>
    {
        float x = u * 2 - 1, y = v * 2 - 1, turn = MathF.Atan2(y, x), edge = .8f + .07f * MathF.Sin(turn * 3 + 1) + .05f * MathF.Sin(turn * 4 + 4), far = MathF.Sqrt(x * x + y * y) / edge, near = 9; int side = 0;
        for (int i = 0; i < 6; ++i) { float a = i * 1.18f + .4f, r = i == 5 ? 0 : .62f; float d = new Vector2(x - MathF.Cos(a) * r, y - MathF.Sin(a) * r).Length(); if (d < near) (near, side) = (d, i); }
        float light = side == 5 ? .66f : .60f - .30f * MathF.Sin(side * 1.18f + .4f); light += (Noise.At(u * 16, v * 16, 3) - .5f) * .16f; return new Color(light, light, light, Maths.Smooth(1, .9f, far));
    });

    /// <summary>Colour of the dust a thing gives off when it is hit there. Landscapes give the colour of their soil.</summary>
    public static Color DustOf(Node? node, Vector3 at) => node?.Above<Blocks>()?.Of(at)?.Color ?? (node?.Above<Volume>() is { } v ? v.KindAt(at).Color : node?.Above<Terrain>() is { } land && land.KindBelow(at) is { } earth ? earth.Color : Dust(node, at));
    static Color Dust(Node? node, Vector3 at) => Foley.Of(node, at) switch
    {
        Stuff.Wood => new(.55f, .42f, .28f), Stuff.Snow => new(.92f, .94f, .97f), Stuff.Glass => new(.8f, .86f, .88f), Stuff.Stone or Stuff.Metal or Stuff.Soft => new(.56f, .53f, .49f),
        var s => node?.Above<Terrain>()?.Material is { } m && m[s == Stuff.Sand ? 4 : 2] is { X: > 0 } c ? Color.FromLinear(c with { W = 1 }) : s == Stuff.Sand ? new Color(.68f, .58f, .43f) : new(.42f, .34f, .26f)
    };

    /// <summary>What a bullet or a hard knock does to a surface: sparks from metal, splinters from wood, earth from the ground, a splash from water. A mark stays.</summary>
    public static void Impact(Hit hit, float size = 1)
    {
        var stuff = Foley.Of(hit.Node, hit.Point); var at = hit.Point + hit.Normal * .02f;
        if (stuff == Stuff.Water) { Splash(hit.Point, .35f * size); return; }
        Foley.Hit(hit.Point, stuff, 5 * size, 2);
        if (stuff == Stuff.Metal) { Sparks(at, hit.Normal, 14, null, .6f * size); Flash(at + hit.Normal * .06f, new(1, .7f, .35f), 3 * size, 2.5f, 0, .07f); }
        else
        {
            var tint = DustOf(hit.Node, hit.Point); bool soft = Loose(stuff);
            Shared("chips", p => { Gas(p, "dust", Color.White); p.Life = .8f; p.Size = .16f; p.Grow = 2.2f; p.Random = .6f; p.Turn = .1f; p.Spread = .4f; p.Velocity = Vector3.UnitZ * 1.6f; p.Drag = .92f; p.FadeIn = 0; p.FadeOut = .12f; })
                .Burst(2, at + hit.Normal * .06f * size, hit.Normal, tint.Fade(stuff == Stuff.Glass ? .12f : soft ? .5f : .38f), size * (soft ? 1.25f : 1));
            Shared("grit", p => { p.Material = new(Color.White, .9f) { Map = Dot, Blend = Blend.Alpha }; p.Look = ParticleLook.Lit; p.Max = 3000; p.Life = .8f; p.LifeRandom = .8f; p.Size = .016f; p.Random = 1; p.Spread = 2.2f; p.Velocity = Vector3.UnitZ * 3; p.Gravity = Physics.Gravity; p.Streak = .012f; p.Turn = 0; p.Drag = .985f; p.Collide = true; p.Bounce = .2f; p.FadeIn = 0; p.FadeOut = .8f; })
                .Burst(soft ? 22 : 14, at, hit.Normal, tint * .8f, size);
        }
        if (hit.Body is not { Kind: BodyKind.Dynamic }) Mark(hit, Hole, (Loose(stuff) ? .2f : .13f) * size, new(.03f, .03f, .03f, Loose(stuff) ? .5f : .95f), 40);
    }
    static bool Loose(Stuff s) => s is Stuff.Dirt or Stuff.Grass or Stuff.Gravel or Stuff.Sand or Stuff.Snow;

    /// <summary>Water thrown up by something falling in: a crown, a column that follows it, drops and foam that spreads. size 1 is a person.</summary>
    public static void Splash(Vector3 at, float size = 1)
    {
        World.Spawn("Splash", at, Rng.Game.Turn).Add<Plunge>(p => p.Size = size).Node.Helper = true;
        Shared("drops", p => { p.Material = new(new Color(.88f, .95f, 1, .9f), .1f) { Map = Dot, Blend = Blend.Alpha }; p.Look = ParticleLook.Lit; p.Max = 4000; p.Life = 1.1f; p.Size = .03f; p.Random = .9f; p.Spread = 2.6f; p.Velocity = Vector3.UnitY * 4.2f; p.Gravity = Physics.Gravity; p.Streak = .05f; p.Turn = 0; p.FadeIn = 0; p.FadeOut = .8f; }).Burst((int)(26 + 50 * MathF.Min(size, 3)), at + Vector3.UnitY * .1f, Vector3.UnitZ, null, MathF.Sqrt(size));
        if (Foley.Volume > 0) Sound.Pick("engine/sounds/splash")?.Play(at, Foley.Volume * Math.Clamp(size * .7f, .2f, 1.2f), Math.Clamp(1.1f - size * .1f, .6f, 1.4f), 70);
    }
    /// <summary>The sheets of water of a splash. They fly like anything thrown, thin out towards the top and tear as they fall.</summary>
    sealed class Plunge : Component
    {
        internal static bool Ready => flat != null; [Hide] public float Size = 1; float age; MeshView? crown, column; MeshView foam = null!;
        static Material Water(Texture map) => new(new Color(.93f, .97f, 1), .35f) { Map = map, Blend = Blend.Alpha, TwoSided = true, NoShadow = true, Weathering = 0 };
        static readonly Material sheet = Water(Texture.Paint(512, 256, (u, v) =>
        {
            float c = MathF.Cos(u * MathF.Tau), s = MathF.Sin(u * MathF.Tau), up = 1 - v, streak = Grain(c * 9 + 20, s * 9 + v * .7f) * .6f + Grain(c * 26 + 50, s * 26 + v * 1.6f) * .4f, fleck = Grain(c * 40, s * 40 + v * 34);
            return new(1, 1, 1, Maths.Smooth(up * .72f, up * .72f + .3f, streak * .8f + fleck * .28f + .1f) * Maths.Smooth(0, .14f, up) * (.95f - up * .3f));
        }));
        static readonly Material lather = Water(Texture.Paint(256, 256, (u, v) =>
        {
            var p = new Vector2(u - .5f, v - .5f) * 2; float d = p.Length() * (.72f + .5f * Grain(u * 4 + 2, v * 4) + .1f * Grain(u * 9, v * 9)), n = Grain(u * 11 + 4, v * 11) * .55f + Grain(u * 27, v * 27 + 9) * .45f, ring = MathF.Exp(-MathF.Pow((d - .62f) / .15f, 2)) + .5f * MathF.Exp(-d * d * 8);
            return new(1, 1, 1, Maths.Smooth(.5f, .85f, n * .7f + ring * .45f) * Maths.Smooth(.95f, .75f, d) * .8f);
        }));
        static Mesh Shell(float low, float high, float bow, Material m) => Mesh.Build(b => { b.Detail = false; b.Part(m); b.Grid(36, 7, (x, y) => { float a = x * MathF.Tau / 36, k = y / 7f, r = Maths.Lerp(low, high, MathF.Pow(k, bow)); return new(MathF.Cos(a) * r, k, MathF.Sin(a) * r); }, (x, y) => new(x / 36f, 1 - y / 7f)); });
        static readonly Mesh wide = Shell(.62f, 1, 2.2f, sheet), thin = Shell(1, .3f, .45f, sheet), flat = Mesh.Build(b => { b.Detail = false; b.Part(lather); b.Grid(1, 1, (x, y) => new(x * 2 - 1, 0, y * 2 - 1), (x, y) => new(x, y)); });
        public override void Start()
        {
            MeshView Part(string name, Mesh mesh) => Node.Spawn(name).Add<MeshView>(v => { v.Mesh = mesh; v.Shadows = false; });
            foam = Part("Foam", flat); if (Size >= .5f) (crown, column) = (Part("Crown", wide), Part("Column", thin)); Frame();
        }
        public override void Frame()
        {
            age += Time.Delta; float g = 9.81f, root = MathF.Sqrt(Size), life = 1.6f + 1.4f * MathF.Min(Size, 2); if (age > life) { Node.Destroy(); return; }
            var at = Position; float t = age / life, reach = MathF.Max(.3f, Size * .8f); Span<float> water = stackalloc float[5];
            Ara.Water.Heights([at, at + new Vector3(reach, 0, 0), at - new Vector3(reach, 0, 0), at + new Vector3(0, 0, reach), at - new Vector3(0, 0, reach)], water); if (water[0] < at.Y - 3) water.Fill(at.Y);
            float high = water[0]; Node.Rotation = Maths.Arc(Vector3.UnitY, new Vector3((water[2] - water[1]) / (2 * reach), 1, (water[4] - water[3]) / (2 * reach)).Unit());
            foam.Node.Position = at with { Y = high + .05f }; foam.Node.LocalScale = new Vector3(1, 1, 1) * Size * (.5f + 1.25f * MathF.Sqrt(t)); foam.Fade = MathF.Max(1 - age * 6, t * t);
            // Up and down again like a ball, wider all the time
            void Throw(MeshView? v, float from, float speed, float radius, float spread)
            {
                if (v == null) return; float s = age - from, end = 2 * speed / g; if (s <= 0 || s >= end) { v.Enabled = false; return; }
                v.Enabled = true; v.Node.Position = at with { Y = high - .05f }; v.Node.LocalScale = new(radius + spread * s, MathF.Max(.02f, speed * s - g * s * s / 2), radius + spread * s); v.Fade = Maths.Smooth(.4f, .95f, s / end);
            }
            Throw(crown, 0, 4.4f * root, .42f * Size, 1.1f * root); Throw(column, .1f * root, 5 * root, .24f * Size, .3f * root);
        }
    }

    /// <summary>Light that is gone in a moment.</summary>
    public static void Flash(Vector3 at, Color color, float power, float range, float hold = 0, float fade = .15f, float size = .3f)
    {
        var n = World.Spawn("Flash", at);
        var l = n.Add<Light>(l => { l.Color = color; l.Power = power; l.Range = range; l.Radius = size; });
        World.After(hold, () => World.Tween(fade, k => { if (l.Alive) l.Power = power * (1 - k) * (1 - k); }, Ease.Linear, n.Destroy), n);
    }

    /// <summary>Chunks that fly out, bounce and vanish.</summary>
    public static void Debris(Vector3 at, float reach = 3, int count = 10, Material? material = null, float size = .16f)
    {
        material ??= Rubble;
        for (int i = 0; i < count; ++i)
        {
            var way = Rng.Game.Direction; if (Physics.Gravity != default) way.Y = MathF.Abs(way.Y) + .35f;
            var n = World.Show(Rng.Game.Pick(Chunks), material, at + way * reach * .2f, Rng.Game.Rotation);
            n.LocalScale = new(size * Rng.Game.Range(.35f, 1.5f) * MathF.Sqrt(MathF.Max(1, reach * .4f)));
            var b = n.Add<Body>(b => { b.Fit = Fit.Box; b.Layer = Layers.Debris; b.Mask = Layers.Only(Layers.World, Layers.Props, Layers.Vehicles); b.Reports = false; b.Bounce = .3f; b.Mass = 1; });
            b.Velocity = way * reach * Rng.Game.Range(1.4f, 3.4f); b.Spin = Rng.Game.Direction * 14;
            float end = Rng.Game.Range(3f, 6f);
            var full = n.LocalScale;
            World.After(end, () => World.Tween(.4f, k => { if (n.Alive) n.LocalScale = full * (1 - k * .98f); }, Ease.In, n.Destroy), n);
        }
    }

    /// <summary>A mark on a surface that fades away after a while. Old ones go first when there are many.</summary>
    public static Decal Mark(Hit hit, Texture map, float size, Color? color = null, float seconds = 30)
    {
        var d = Decal.Mark(hit, map, size, color);
        marks.RemoveAll(m => !m.Alive);
        marks.Add(d);
        if (marks.Count > MaxMarks) { marks[0].Node.Destroy(); marks.RemoveAt(0); }
        var full = d.Color;
        World.After(seconds, () => World.Tween(2, k => { if (d.Alive) d.Color = full.Fade(1 - k); }, Ease.Linear, d.Node.Destroy), d.Node);
        return d;
    }
    // Marks go with the ground they are on
    internal static void Wipe(Form form) { if (marks.Count > 0) foreach (var m in marks) if (m.Alive && form.Distance(m.Position) < .15f) m.Node.Destroy(); }
    internal static void Wipe(Vector3 block) { if (marks.Count > 0) foreach (var m in marks) if (m.Alive && Vector3.Abs(m.Position - block) is var d && MathF.Max(d.X, MathF.Max(d.Y, d.Z)) < .6f) m.Node.Destroy(); }
    public static int MaxMarks { get; set; } = 200;
    static readonly List<Decal> marks = [];

    // ---- lasting effects. Keep the node to move, stop or remove them.

    /// <summary>A fire of about this height in metres, with embers, smoke and flickering light.</summary>
    public static Node Fire(Vector3 at, float height = 1.5f, bool smoke = true, bool light = true, Node? parent = null)
    {
        var n = Make("Fire", at, parent);
        n.Spawn("Flames", new(0, height * .47f, 0)).Add<Particles>(p =>
        {
            Gas(p, "fire", new(.2f, .19f, .18f), new(1, .5f, .16f), 8); p.Max = 24; p.Rate = 2.4f; p.Life = 1.5f; p.Size = height * .56f; p.Random = .3f; p.Turn = 0; p.Spread = height * .1f; p.Fps = 32; p.FadeIn = .35f; p.FadeOut = .55f;
            p.Material!.NoShadow = true; // they stand around their own light, whose shadows would have to be drawn anew for every picture
        });
        n.Spawn("Embers", new(0, height * .2f, 0)).Add<Particles>(p =>
        {
            p.Material = new() { Map = Dot, Blend = Blend.Add, Glow = new(1, .5f, .16f), GlowPower = 26 }; p.Max = 300; p.Rate = 14 + height * 6; p.Life = 2; p.Size = .008f + height * .002f; p.Grow = .2f; p.Random = 1; p.Spread = height * .6f; p.Velocity = Vector3.UnitY * (1 + height * .5f); p.Gravity = Vector3.UnitY * .8f; p.Streak = .03f; p.Turn = 0; p.FadeOut = .5f;
        });
        if (smoke) Column(n, new(0, height * 1.05f, 0), height * .5f, new(.2f, .19f, .18f, .5f));
        Foley.Loop(n, "fire", MathF.Min(1.6f, .5f + height * .35f) * Foley.Volume, 14 + height * 9, .8f + height * .4f, Math.Clamp(1.15f - height * .08f, .7f, 1.2f));
        if (light) n.Spawn("Glow", new(0, height * .55f, 0)).Add<Flicker>(f => { f.Color = new(1, .6f, .3f); f.Power = 24 * height * MathF.Min(height, 2.5f); f.Range = 6 + height * 4; f.Size = height * .3f; });
        return n;
    }

    /// <summary>Smoke or steam that keeps rising: chimneys, wrecks, vents.</summary>
    public static Node SmokeColumn(Vector3 at, float width = 1, Color? color = null, Node? parent = null)
    {
        var n = Make("Smoke", at, parent);
        Column(n, default, width, color ?? new(.5f, .5f, .52f, .7f));
        return n;
    }
    static void Column(Node n, Vector3 local, float width, Color color) => n.Spawn("Smoke", local).Add<Particles>(p =>
    {
        Gas(p, "smoke", color); p.Max = 120; p.Rate = 3.2f; p.Life = 6; p.Size = width * .75f; p.Grow = 4.2f; p.Random = .5f; p.Spread = width * .35f; p.Velocity = Vector3.UnitY * (.9f + width * .55f); p.Gravity = World.Weather.Wind * .12f; p.Spin = .3f; p.FadeIn = .1f; p.FadeOut = .2f; p.Sorted = true;
    });

    /// <summary>A fire that really burns: its flames lick around what stands in them, its smoke gathers under a ceiling and drifts with the wind. One of 1.6 m costs about 2 ms at 1080p on an integrated chip, so take it for those that someone stands before, and Fire for the rest.
    /// Change it through its Gas, and with the Vent in it.</summary>
    public static Gas Blaze(Vector3 at, float height = 1.5f, Node? parent = null)
    {
        var n = Make("Blaze", at, parent); var gas = n.Add<Gas>(g => { g.Fire(); g.Size = new(height * 1.6f, height * 3, height * 1.6f); g.Cell = height / 26; g.Rise = 9 + height * 3; });
        n.Spawn("Vent", new(0, height * .06f, 0)).Add<Vent>(v => { v.Radius = height * .17f; v.Speed = height * .5f; }).Node.Angles = new(-90, 0, 0);
        Foley.Loop(n, "fire", MathF.Min(1.6f, .5f + height * .35f) * Foley.Volume, 14 + height * 9, .8f + height * .4f, Math.Clamp(1.15f - height * .08f, .7f, 1.2f)); return gas;
    }
    /// <summary>Smoke that really rises, whirls and runs around things. color white makes it steam. Change it through its Gas, and with the Vent in it.</summary>
    public static Gas Plume(Vector3 at, float width = .5f, Color? color = null, Node? parent = null)
    {
        var n = Make("Plume", at, parent); var gas = n.Add<Gas>(g => { g.Smoke(); if (color is { } c) g.Color = c; g.Size = new(width * 7, width * 12, width * 7); g.Cell = width / 9; });
        n.Spawn("Vent", new(0, width * .4f, 0)).Add<Vent>(v => { v.Radius = width / 2; v.Fuel = 0; v.Smoke = .8f; v.Heat = .5f; v.Speed = width * 2; }).Node.Angles = new(-90, 0, 0); return gas;
    }

    /// <summary>A ball of fire that swells, rolls up into the sky and turns to smoke, all of it simulated: it goes around walls and lights the whole place. It is gone after some ten seconds. It neither hurts nor throws anything: that is up to Explosive.Blast.</summary>
    public static Gas Fireball(Vector3 at, float radius = 1)
    {
        var gas = World.Spawn("Fireball", at - Vector3.UnitY * radius * 1.2f).Add<Gas>(g => { g.Fireball(); g.Size = new(radius * 8, radius * 13, radius * 8); g.Cell = radius / 8; }); gas.Burst(at, radius);
        World.After(11, () => gas.Node.Destroy(), gas.Node); return gas;
    }

    /// <summary>A jet of flame along the node's forward direction: rockets, thrusters, exhausts. Change Power while it burns.</summary>
    public static Jet Jet(Node parent, Vector3 local, float length = 2, float radius = .15f, Color? color = null, float brightness = 22)
        => parent.Spawn("Jet", local).Add<Jet>(j => { j.Length = length; j.Radius = radius; if (color is { } c) j.Color = c; j.Brightness = brightness; });

    // ---- parts
    static Node Make(string name, Vector3 at, Node? parent) => parent?.Spawn(name, at) ?? World.Spawn(name, at);

    /// <summary>Set particles up for one of the baked sheets: explosion, smoke, dust or fire. glow is the colour of the hottest gas.</summary>
    public static void Gas(Particles p, string sheet, Color color, Color? glow = null, float power = 0)
    {
        var m = new Material(color) { Map = Texture.Load($"engine/effects/{sheet}A.png", false), NormalMap = Texture.Load($"engine/effects/{sheet}B.png", false), Blend = Blend.Premultiplied };
        if (glow is { } g) { m.Glow = g; m.GlowPower = power; }
        (p.Material, p.Look, p.Sheet) = (m, ParticleLook.Gas, new(8, 8));
    }

    static readonly Dictionary<string, Particles> shared = [];
    /// <summary>An emitter that lives as long as the scene and only emits with Burst.</summary>
    public static Particles Shared(string name, Action<Particles> setup)
    {
        if (shared.TryGetValue(name, out var p) && p.Alive) return p;
        var n = World.Spawn("Fx " + name);
        n.Helper = true;
        return shared[name] = n.Add<Particles>(p => { setup(p); p.Rate = 0; });
    }

    /// <summary>Soft round dot.</summary>
    public static Texture Dot => field ??= Texture.Paint(64, 64, (u, v) => new(1, 1, 1, MathF.Pow(Maths.Clamp01(1 - new Vector2(u - .5f, v - .5f).Length() * 2), 2)));
    /// <summary>A soft dot torn by noise, for mist, breath, steam and dust. Many faint ones look best.</summary>
    public static Texture Wisp => field ??= Texture.Paint(128, 128, (u, v) =>
    {
        float d = new Vector2(u - .5f, v - .5f).Length() * 2, g = Grain(u * 3 + 7, v * 3) * .55f + Grain(u * 7, v * 7 + 3) * .3f + Grain(u * 15 + 2, v * 15) * .15f;
        return new(1, 1, 1, MathF.Pow(Maths.Clamp01(1 - d), 1.4f) * Maths.Clamp01(.15f + 1.5f * Maths.Smooth(.25f, .8f, g)));
    });
    static Texture Star => field ??= Texture.Paint(256, 256, (u, v) =>
    {
        var p = new Vector2(u - .5f, v - .5f) * 2; float d = p.Length(), a = MathF.Atan2(p.Y, p.X);
        float ray = MathF.Pow(MathF.Abs(MathF.Cos(a * 2.5f + .4f)), 7) * .8f + MathF.Pow(MathF.Abs(MathF.Cos(a * 3.5f + 1.9f)), 14) * .5f;
        float k = MathF.Exp(-d * d * 22) + ray * MathF.Exp(-d * 5.2f) * .9f;
        return new(1, 1, 1, Maths.Clamp01(k * Maths.Smooth(1, .75f, d)));
    });
    static Texture Ring => field ??= Texture.Paint(256, 256, (u, v) =>
    {
        var p = new Vector2(u - .5f, v - .5f) * 2; float d = p.Length(), k = MathF.Exp(-MathF.Pow((d - .78f) / .1f, 2));
        var n = d > 0 ? p / d : default;
        return new(.5f + n.X * .06f * k, .5f + n.Y * .06f * k, 1, k);
    }, false);
    static Texture Front => field ??= Texture.Paint(512, 512, (u, v) => // a shell of light seen from outside: its rim is thickest
    {
        float d = new Vector2(u - .5f, v - .5f).Length() * 2, a = MathF.Atan2(v - .5f, u - .5f), n = Grain(MathF.Cos(a) * 5 + 9, MathF.Sin(a) * 5);
        return new(1, 1, 1, Maths.Smooth(.98f, .92f, d) * Maths.Clamp01(MathF.Pow(d / .95f, 14) * (.35f + .9f * n) + MathF.Pow(d / .95f, 4) * .05f));
    });
    static Texture Scorch => field ??= Texture.Paint(512, 512, (u, v) =>
    {
        var p = new Vector2(u - .5f, v - .5f) * 2; float d = p.Length(), a = MathF.Atan2(p.Y, p.X);
        float rays = Grain(MathF.Cos(a) * 7 + 3, MathF.Sin(a) * 7) * .5f + Grain(MathF.Cos(a) * 21, MathF.Sin(a) * 21 + 5) * .28f, spots = Grain(u * 30, v * 30);
        return new(1, 1, 1, Maths.Clamp01(Maths.Smooth(.95f, .1f, d + rays * .55f - .12f) * (.75f + .4f * spots)));
    });
    static Texture Hole => field ??= Texture.Paint(128, 128, (u, v) =>
    {
        var p = new Vector2(u - .5f, v - .5f) * 2; float d = p.Length() + (Grain(u * 9, v * 9) - .5f) * .35f;
        return new(1, 1, 1, Maths.Clamp01(Maths.Smooth(.4f, .22f, d) + Maths.Smooth(.95f, .3f, d) * .3f));
    });
    internal static float Grain(float x, float y) => Noise.At(x, y) * .5f + .5f;
    static Material Rubble => field ??= new(new Color(.42f, .39f, .35f), .9f) { Surface = "Rock" };
    static Material Scrap => field ??= new(new Color(.22f, .21f, .2f), .5f, .8f) { Glow = new(1, .35f, .1f), GlowPower = .5f };
    static Mesh[] Chunks => field ??= [.. Enumerable.Range(0, 5).Select(i => Mesh.Rock(1, 40 + i, .5f))];
}

/// <summary>A light that flickers like fire.</summary>
[Menu("Effects", "flame")]
public sealed class Flicker : Component
{
    public Color Color { get; set; } = new(1, .5f, .2f);
    public float Power { get; set; } = 60;
    public float Range { get; set; } = 12;
    /// <summary>Metres from the middle to the edge of what glows.</summary>
    public float Size { get; set; } = .15f;
    public bool Shadows { get; set; } = true;
    [Range(0, 1)] public float Amount { get; set; } = .45f;
    Light? light;
    Vector3 rest;
    public override void Start() { rest = Node.LocalPosition; light = Node.Add<Light>(l => { l.Color = Color; l.Power = Power; l.Range = Range; l.Shadows = Shadows; l.Radius = Size; }); }
    public override void Frame()
    {
        if (light == null) return;
        float t = (float)Time.Now * 7 + Node.Id * 13;
        light.Color = Color; light.Range = Range;
        light.Power = Power * (1 - Amount * Fx.Grain(t, 1) * 1.4f + Amount * .4f);
        Node.LocalPosition = rest + new Vector3(Fx.Grain(t * .8f, 4) - .5f, Fx.Grain(t, 7) - .5f, Fx.Grain(t * .8f, 9) - .5f) * .1f;
    }
}

/// <summary>A jet of flame with real depth along the node's forward axis, with light and heat haze.</summary>
[Menu("Effects", "rocket")]
public sealed class Jet : Component
{
    public float Length { get; set { field = value; Changed(); } } = 2;
    public float Radius { get; set { field = value; Changed(); } } = .15f;
    /// <summary>Colour of the hottest part. The rest shifts towards red, or deeper blue.</summary>
    public Color Color { get; set { field = value; Changed(); } } = new(1, .55f, .2f);
    public float Brightness { get; set { field = value; Changed(); } } = 22;
    [Range(0, 1)] public float Turbulence { get; set { field = value; Changed(); } } = .5f;
    /// <summary>Bright knots behind a rocket nozzle.</summary>
    [Range(0, 1)] public float Diamonds { get; set { field = value; Changed(); } }
    /// <summary>Speed of the flame in metres per second.</summary>
    public float Speed { get; set { field = value; Changed(); } } = 14;
    public bool Light { get; set; } = true;
    /// <summary>0 off, 1 full thrust.</summary>
    [Range(0, 1)] public float Power { get; set { if (field == value) return; field = value; Changed(); } } = 1;
    protected internal override bool InEditor => true;
    Material? flame;
    MeshView? view;
    Light? light;
    float shown = 1;
    public override void Start()
    {
        flame = new() { Surface = "Flame", Look = Look.Unlit, Blend = Blend.Add, NoShadow = true };
        view = Node.Spawn("Flame").Add<MeshView>(m => { m.Material = flame; m.Shadows = false; });
        view.Node.Helper = true;
        if (Light) { light = Node.Spawn("Glow").Add<Light>(l => { l.Radius = Radius; }); light.Node.Helper = true; }
    }
    protected override void Apply()
    {
        if (flame == null || view == null) return;
        float far = Length * (.25f + .75f * Power), wide = Radius * 1.6f;
        shown = Power;
        view.Enabled = Power > .01f;
        view.Mesh = Tube;
        view.Node.LocalScale = new(wide, wide, far);
        flame[0] = new(far, Radius, Radius * .18f, Turbulence);
        flame[1] = Color.Linear with { W = Brightness * (.35f + .65f * Power) };
        flame[2] = new(Speed, Diamonds, .3f, 0);
        if (light != null) { light.Color = Color; light.Power = Brightness * Radius * far * Power * (.5f + 22 / (1 + 10 * Radius)); light.Range = 3 + far * 3; light.Node.LocalPosition = Vector3.UnitZ * far * .4f; }
    }
    static Mesh Tube => field ??= Mesh.Build(b => b.Add(Mesh.Cylinder(1, 1, 24), Matrix4x4.CreateTranslation(0, 0, 0) * Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 0, .5f)));
}
