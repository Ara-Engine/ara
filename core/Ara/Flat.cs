namespace Ara;

/// <summary>What lies in front of what in a 2D game, from far to near. Order sorts within one of these.</summary>
public enum Depth { Sky = -400, Far = -300, Back = -200, Behind = -100, Main = 0, Front = 100, Near = 200, Over = 300 }

/// <summary>Something that a FlatCamera shows. Derive from it to draw your own shapes with Flat.Draw in Show.</summary>
public abstract class FlatPart : Component
{
    internal static readonly List<FlatPart> all = [];
    /// <summary>What it lies in front of.</summary>
    [Section("Order")] public Depth Depth { get; set; } = Depth.Main;
    /// <summary>Higher ones cover lower ones of the same Depth.</summary>
    public int Order { get; set; }
    /// <summary>Lower down on the screen is in front, for games seen from above.</summary>
    public bool ByHeight { get; set; }
    protected internal override bool InEditor => true;
    Parallax? layer; bool known;
    public override void Start() { all.Add(this); if (World.Playing) { layer = Node.Above<Parallax>(); known = true; } }
    public override void Stop() => all.Remove(this);
    Parallax? Layer => known ? layer : Node.Above<Parallax>();
    internal Vector2 Shift => Layer?.Shift ?? default;
    internal Color Haze => Layer?.Haze ?? Color.Clear;
    internal float Near => Layer is { } l ? Math.Clamp(1 - l.Distance, 0, 1) : 1;
    internal Vector2? Endless => Layer is { Repeat: true } ? new(Flat.Corner.X, Flat.Corner.X + Flat.Size.X) : null;
    /// <summary>Space it takes before its node moves it, for the editor.</summary>
    internal virtual Bounds? Box => null;
    /// <summary>Called for every picture. Add shapes here.</summary>
    protected internal abstract void Show();
    internal void Quad(ref AraSprite q, float height) { if (Near < .7f) q.flags |= 512; Flat.Put(q, (int)Depth + Order, ByHeight ? height : 0); }
}

/// <summary>The 2D side of the engine: short ways to put things into a flat world, and shapes that show for one picture. The world is the plane where Z is 0, X to the right and Y up.</summary>
public static unsafe class Flat
{
    /// <summary>Pixels of the art per metre for every sheet that does not say otherwise. Set it before loading, once for a game.</summary>
    public static float PixelsPerMetre { get; set; } = 16;
    /// <summary>Metres that are visible, and where their top left corner is.</summary>
    public static Vector2 Size { get; private set; } = new(20, 11.25f);
    public static Vector2 Corner { get; private set; }
    /// <summary>Middle of the picture.</summary>
    public static Vector2 Eye { get; private set; }
    /// <summary>Metres per pixel of the screen.</summary>
    public static float Pixel { get; private set; } = 1 / 96f;
    static float margin;
    /// <summary>Time for pictures: it also runs between two ticks.</summary>
    internal static float Clock => (float)((Time.Now + Time.Blend * Time.Step) % 3600);
    /// <summary>What a view of some height really shows, once its pixels come out even.</summary>
    internal static Vector2 Shape(float height, float pixelsPerMetre)
    {
        var (w, h) = App.Editing ? Window : (App.Width, App.Height); float pixel = height / h; if (pixelsPerMetre > 0 && Sheet.Crisp(pixelsPerMetre)) pixel = 1 / pixelsPerMetre / MathF.Max(1, MathF.Round(1 / pixelsPerMetre / pixel)); return new(w * pixel, h * pixel);
    }
    /// <summary>Pixels of the part of the window that shows the game, while editing.</summary>
    internal static (int w, int h) Window = (1920, 1080);
    /// <summary>The place under a point of the interface, such as Ui.Mouse.</summary>
    public static Vector2 At(Vector2 screen) { var (from, _) = Ara.Camera.Ray(screen); return new(from.X, from.Y); }
    /// <summary>It is in the picture, or not farther than some metres from its edge.</summary>
    public static bool Sees(Vector2 at, float near = 0) => at.X > Corner.X - near && at.X < Corner.X + Size.X + near && at.Y < Corner.Y + near && at.Y > Corner.Y - Size.Y - near;

    // ---- one line each
    static T New<T>(string name, Vector2 at, Action<T>? setup) where T : Component, new() { var n = World.Spawn(name, new Vector3(at, 0)); return n.Add<T>(c => setup?.Invoke(c)); }
    /// <summary>A picture: Flat.Sprite("tree.png", new(3, 0)). See Sheet.Load for sheets.</summary>
    public static Sprite Sprite(string sheet, Vector2 at, Depth depth = Depth.Main, Action<Sprite>? setup = null) => New<Sprite>(Path.GetFileNameWithoutExtension(sheet.Split('@')[0]), at, s => { s.Sheet = Sheet.Load(sheet); s.Depth = depth; setup?.Invoke(s); });
    /// <summary>A map of tiles written as text, where every sign is a tile: the Key of a kind in the Tileset. Other signs go to thing with their place, for the hero, enemies and coins.</summary>
    public static Tilemap Map(Tileset tiles, string text, Action<char, Vector2>? thing = null) => New<Tilemap>("Map", default, m => m.Tiles = tiles).Write(text, thing);
    /// <summary>A map from the editor Tiled, a .tmj file. Its objects go to thing.</summary>
    public static Tilemap Map(string path, Action<MapThing>? thing = null) { var m = New<Tilemap>(Path.GetFileNameWithoutExtension(path), default, null); m.Load(path, thing); return m; }
    /// <summary>A lamp that lights what is around it and throws shadows.</summary>
    public static FlatLight Lamp(Vector2 at, Color color, float range = 7, float power = 1, Action<FlatLight>? setup = null) => New<FlatLight>("Lamp", at, l => { l.Color = color; l.Range = range; l.Power = power; setup?.Invoke(l); });
    /// <summary>A camera that follows something. height is what it shows from top to bottom, in metres.</summary>
    public static FlatCamera Camera(Node? follow = null, float height = 11.25f, Action<FlatCamera>? setup = null) => New<FlatCamera>("Camera", follow != null ? new(follow.Position.X, follow.Position.Y) : default, c => { c.Target = follow; c.Height = height; setup?.Invoke(c); });
    /// <summary>A layer far behind or in front that repeats sideways: distance 0 moves with the world, 1 stays on the screen, below 0 is nearer than the world. y is its lower edge while the camera shows the ground at height 0 at the bottom of the picture.</summary>
    public static Parallax Backdrop(string sheet, float distance, float y = 0, float drift = 0, Action<Sprite>? setup = null)
    {
        var p = New<Parallax>(Path.GetFileNameWithoutExtension(sheet), new(0, y), l => { l.Distance = distance; l.Rest = 5.625f; l.Repeat = true; l.Drift = new(drift, 0); });
        p.Node.Add<Sprite>(s => { s.Sheet = Sheet.Load(sheet); s.Pivot = new(.5f, 0); s.Depth = distance > .95f ? Depth.Sky : distance > 0 ? Depth.Far : Depth.Near; s.Order = -(int)(distance * 90); setup?.Invoke(s); }); return p;
    }
    /// <summary>Mist over the whole picture that catches the light of the lamps.</summary>
    public static Mist Mist(Color color, float density = .35f, Depth depth = Depth.Front, Action<Mist>? setup = null) => New<Mist>("Mist", default, m => { m.Color = color; m.Density = density; m.Depth = depth; setup?.Invoke(m); });
    /// <summary>Small things in the air all over the picture: dust, fireflies, embers, snow, rain or leaves.</summary>
    public static Motes Motes(Air kind, float amount = 1, Action<Motes>? setup = null) => New<Motes>(kind.ToString(), default, m => { m.Kind = kind; m.Amount = amount; setup?.Invoke(m); });

    // ---- shapes for one picture
    static AraSprite[] quads = new AraSprite[1024]; static int used, spans;
    struct Span { public AraSprite[]? from; public int first, count; public Vector2 shift; }
    static Span[] list = new Span[512]; static ulong[] keys = new ulong[512];
    static AraSprite[] sorted = new AraSprite[1024];
    static ulong Key(int depth, float height) => (ulong)(uint)(Math.Clamp(depth, -32000, 32000) + 32768) << 48 | (ulong)(uint)Math.Clamp((int)(8388608 - height * 256), 0, 0xffffff) << 24 | (uint)spans & 0xffffff;
    static void Add(in Span s, int depth, float height) { if (spans == list.Length) { Array.Resize(ref list, spans * 2); Array.Resize(ref keys, spans * 2); } keys[spans] = Key(depth, height); list[spans++] = s; }
    static bool Shows(in AraSprite q)
    {
        float w = MathF.Abs(q.right.X) + MathF.Abs(q.up.X), h = MathF.Abs(q.right.Y) + MathF.Abs(q.up.Y), more = (q.flags & 192) != 0 || q.glow > 0 ? margin : .1f;
        return q.position.X + w > Corner.X - more && q.position.X - w < Corner.X + Size.X + more && q.position.Y - h < Corner.Y + more && q.position.Y + h > Corner.Y - Size.Y - more;
    }
    internal static void Put(in AraSprite q, int depth, float height)
    {
        if (!Shows(q)) return; if (used == quads.Length) Array.Resize(ref quads, used * 2);
        quads[used] = q; Add(new() { first = used++, count = 1 }, depth, height);
    }
    /// <summary>Many shapes that lie together and stay as they are, such as a piece of a map.</summary>
    internal static void Put(AraSprite[] from, int first, int count, Vector2 shift, int depth, float height) { if (count > 0) Add(new() { from = from, first = first, count = count, shift = shift }, depth, height); }

    /// <summary>Draw a frame of a sheet in this picture only. For many small things, call it in Frame. at is where the middle goes, turn is in degrees.</summary>
    public static void Draw(Sheet sheet, int frame, Vector2 at, Depth depth = Depth.Main, int order = 0, float turn = 0, float scale = 1, Color? tint = null, float glow = 0, float lit = 1, bool flip = false)
    {
        var f = sheet.Frames[Math.Clamp(frame, 0, sheet.Frames.Count - 1)]; float k = scale / sheet.PixelsPerMetre, s = MathF.Sin(turn * Maths.Degrees), c = MathF.Cos(turn * Maths.Degrees); var image = sheet.Image;
        Vector2 x = turn == 0 ? new(flip ? -1 : 1, 0) : new Vector2(c, s) * (flip ? -1 : 1), y = turn == 0 ? Vector2.UnitY : new(-s, c), o = new Vector2(f.Left + f.Width / 2f - sheet.Width / 2f, sheet.Height / 2f - f.Top - f.Height / 2f) * k;
        Put(new()
        {
            uv = new((float)f.X / image.Width, (float)f.Y / image.Height, (float)(f.X + f.Width) / image.Width, (float)(f.Y + f.Height) / image.Height), repeat = Vector2.One, position = at + x * o.X + y * o.Y, right = x * (f.Width * k / 2), up = y * (f.Height * k / 2),
            color = (tint ?? Color.White).Bytes, image = image.Id, normal = sheet.normals?.Id ?? 0, glowmap = sheet.glows?.Id ?? 0, glow = glow, lit = lit, flags = Sheet.Crisp(sheet.PixelsPerMetre) ? 16u : 0
        }, (int)depth + order, 0);
    }
    /// <summary>A plain rectangle in this picture only, with a second colour at its bottom if you like.</summary>
    public static void Box(Vector2 at, Vector2 size, Color color, Depth depth = Depth.Main, int order = 0, float glow = 0, float lit = 1, Color? bottom = null, float turn = 0)
    {
        float s = MathF.Sin(turn * Maths.Degrees), c = MathF.Cos(turn * Maths.Degrees);
        Put(new() { position = at, right = new Vector2(c, s) * (size.X / 2), up = new Vector2(turn == 0 ? 0 : -s, c) * (size.Y / 2), repeat = Vector2.One, color = color.Bytes, mix = (bottom ?? color).Bytes, glow = glow, lit = lit, flags = 4 | (turn == 0 ? 16u : 0) }, (int)depth + order, 0);
    }
    /// <summary>Bits that fly off and fall: Flat.Burst(at, "#ffd27a", glow: 3) for sparks. way and spread, in degrees, aim them.</summary>
    public static void Burst(Vector2 at, Color color, int count = 12, float speed = 5, float life = .5f, float glow = 0, float size = 1.5f, Vector2 way = default, float spread = 40, float gravity = 14, Depth depth = Depth.Front, Color? end = null) => Flecks.Spray(at, color, count, speed, life, glow, size, way, spread, gravity, 1.2f, depth, false, end);
    /// <summary>Soft clouds of dust or smoke that spread and fade. size is in pixels of the art.</summary>
    public static void Puff(Vector2 at, Color color, int count = 6, float speed = 1.5f, float life = .5f, float size = 5, Vector2 way = default, float spread = 40, Depth depth = Depth.Front, float glow = 0) => Flecks.Spray(at, color, count, speed, life, glow, size, way, spread, -.4f, 4, depth, true, null);
    /// <summary>A soft round glow in this picture only. sharp makes it smaller and more pointed.</summary>
    public static void Disc(Vector2 at, float radius, Color color, Depth depth = Depth.Front, int order = 0, float glow = 1, float sharp = 2, bool add = true) => Disc(at, new Vector2(radius), color, depth, order, glow, sharp, add);
    public static void Disc(Vector2 at, Vector2 radius, Color color, Depth depth = Depth.Front, int order = 0, float glow = 1, float sharp = 2, bool add = true) =>
        Put(new() { position = at, right = new(radius.X, 0), up = new(0, radius.Y), repeat = Vector2.One, color = color.Bytes, extra = sharp, lit = 0, glow = glow, flags = 1 | (crisp ? 16u : 0) | (add ? 32u : 0) }, (int)depth + order, 0);

    // ---- for every picture
    static bool on, crisp; internal static bool Active => on; internal static FlatCamera Defaults => plain ??= new();
    static FlatCamera? plain;
    internal static void Off() { if (!on) return; on = false; Native.ara_flat(null); }
    /// <summary>Draw the flat world around a point. Returns the point as it was rounded to pixels.</summary>
    internal static void Send(Vector2 eye, float height, FlatCamera look, bool whole, bool cut)
    {
        on = true; var p = World.Picture; bool lamps = FlatLight.all.Count > 0; crisp = look.PixelsPerMetre > 0 && Sheet.Crisp(look.PixelsPerMetre);
        var light = look.Ambient ?? (lamps ? new Color(.30f, .34f, .5f) : Color.White);
        var v = new AraFlat
        {
            eye = eye, height = height, art = crisp ? 1 / look.PixelsPerMetre : 0, whole = whole ? 1 : 0, retro = look.Retro && whole ? 1 : 0, light = lamps || look.Bounce > 0 && look.Ambient != null ? p.Quality <= Quality.Low || look.Bounce <= 0 ? 1 : 2 : 0, time = Clock, ambient = new(light.Linear3, .85f),
            skin = look.Skin, bounce = look.Bounce, bands = look.Bands, relief = look.Relief, bloom = p.Bloom, exposure = p.Exposure, contrast = p.Contrast, saturation = p.Saturation, brightness = p.Brightness, vignette = look.Vignette
        };
        Native.ara_flat(&v); Eye = v.eye; Size = v.size; Corner = new(v.corner.X, v.corner.Y); Pixel = v.pixel; margin = v.margin;
        Ara.Camera.Send(new(Eye, -10), Quaternion.Identity, 57, .1f, 1000, Size.Y, 10, 0, cut);
        if (!App.Headless) Sheet.Watch();
        if (look.Top.A > 0) Put(new() { position = Corner + new Vector2(Size.X, -Size.Y) / 2, right = new(Size.X / 2 + 1, 0), up = new(0, Size.Y / 2 + .01f), repeat = Vector2.One, color = look.Top.Bytes, mix = look.Bottom.Bytes, flags = 4 }, -32000, 0);
        for (int i = 0; i < FlatPart.all.Count; ++i) if (FlatPart.all[i] is { running: true } part) try { part.Show(); } catch (Exception e) { World.Failed(part, e); }
        Flecks.Show();
        Array.Sort(keys, list, 0, spans); int total = 0;
        for (int i = 0; i < spans; ++i) total += list[i].count;
        if (sorted.Length < total) sorted = new AraSprite[total * 3 / 2]; int n = 0;
        for (int i = 0; i < spans; ++i)
        {
            ref var s = ref list[i]; if (s.from == null) { sorted[n++] = quads[s.first]; continue; }
            Array.Copy(s.from, s.first, sorted, n, s.count); if (s.shift != default) for (int k = n; k < n + s.count; ++k) sorted[k].position += s.shift; n += s.count;
        }
        int lights = 0; var row = stackalloc AraFlatLight[FlatLight.Most]; for (int i = 0; i < FlatLight.all.Count && lights < FlatLight.Most; ++i) if (FlatLight.all[i] is { running: true } l && l.Fill(ref row[lights])) ++lights;
        fixed (AraSprite* q = sorted) Native.ara_sprites(q, n, row, lights);
        Shown = n; used = spans = 0;
    }
    /// <summary>Pieces in the last picture.</summary>
    internal static int Shown { get; private set; }
}

/// <summary>Moves everything below its node as if it were far away or close to the eye. Put it on a node and hang sprites or a Tilemap below, or see Flat.Backdrop.</summary>
[Menu("2D", "layers")]
public sealed class Parallax : Component
{
    /// <summary>0 moves with the world, 1 stays on the screen like the sky, below 0 is nearer than the world. Where you put it is what you see when the camera is right there.</summary>
    [Range(-1, 1)] public float Distance { get; set; } = .5f;
    /// <summary>The height of the camera at which it is as high as you put it. Null: when the camera is as high as itself.</summary>
    public float? Rest { get; set; }
    /// <summary>Repeats sideways without end.</summary>
    public bool Repeat { get; set; }
    /// <summary>Metres per second that it moves by itself, for clouds.</summary>
    public Vector2 Drift { get; set; }
    /// <summary>What the air does to it: its colour, and as opacity how much of it.</summary>
    public Color Haze { get; set; } = Color.Clear;
    protected internal override bool InEditor => true;
    internal Vector2 Shift { get { var home = new Vector2(Position.X, Rest ?? Position.Y); return (Flat.Eye - home) * Distance + Drift * (float)Time.Now; } }
}

public enum Shine { Point, Cone, Everywhere }

/// <summary>A lamp in a 2D game. Solid tiles and sprites with Shadow throw soft shadows, and pictures get their light from the right side.</summary>
[Menu("2D", "lamp")]
public sealed class FlatLight : FlatPart
{
    internal const int Most = 128;
    internal static new readonly List<FlatLight> all = [];
    public Shine Kind { get; set; } = Shine.Point;
    public Color Color { get; set; } = "#ffc98a";
    /// <summary>1 shows colours as they were painted right at the lamp.</summary>
    [Range(0, 8)] public float Power { get; set; } = 1.4f;
    /// <summary>Metres it reaches. For Everywhere: how far a shadow is looked for.</summary>
    [Range(.5f, 40)] public float Range { get; set; } = 7;
    /// <summary>Where a cone or the light from everywhere points, in degrees: 0 right, 90 up, -90 down. The turn of the node adds to it.</summary>
    [Section("Cone")] public float Aim { get; set; } = -90;
    /// <summary>Degrees from one side of the cone to the other.</summary>
    [Range(5, 350)] public float Angle { get; set; } = 60;
    /// <summary>How softly the cone ends, 0 to 1.</summary>
    [Range(0, 1)] public float Edge { get; set; } = .4f;
    /// <summary>Radius of the lamp itself in metres. Larger ones have softer shadows.</summary>
    [Section("Shape")] [Range(.02f, 3)] public float Radius { get; set; } = .3f;
    /// <summary>Metres that it hangs in front of the plane. Low ones bring out the relief of pictures.</summary>
    [Range(.1f, 6)] public float Height { get; set; } = 1;
    public bool Shadows { get; set; } = true;
    /// <summary>Unrest of a flame, 0 to 1.</summary>
    [Range(0, 1)] public float Flicker { get; set; }
    /// <summary>Glow around the lamp that one sees, 0 for none.</summary>
    [Range(0, 2)] public float Halo { get; set; } = .5f;
    public FlatLight() => Depth = Depth.Front;
    float seed;
    public override void Start() { base.Start(); all.Add(this); seed = Node.Id * 7.31f % 100; }
    public override void Stop() { base.Stop(); all.Remove(this); }
    float Now { get { if (Flicker <= 0) return Power; float t = (float)Time.Now; return Power * (1 + Flicker * (Noise.At(t * 7, seed, 1) * .28f + Noise.At(t * 17, seed, 2) * .14f)); } }
    float Way => Kind == Shine.Point ? 0 : (Aim + Node.Angles.Z) * Maths.Degrees;
    internal override Bounds? Box => new(new(-.4f, -.4f, 0), new(.4f, .4f, 0));
    internal bool Fill(ref AraFlatLight l)
    {
        var at = new Vector2(Position.X, Position.Y) + Shift; if (Kind != Shine.Everywhere && !Flat.Sees(at, Range) || Power <= 0) return false;
        var (s, c) = MathF.SinCos(Way); l = new() { position = at, way = new(c, s), color = new(Color.Linear3 * Now, 1), range = Range, size = Radius, height = Height, angle = Angle * .5f * Maths.Degrees, edge = MathF.Max(.02f, Edge), kind = (int)Kind, shadows = Shadows ? 1 : 0 }; return true;
    }
    protected internal override void Show()
    {
        if (Halo <= 0 || Kind == Shine.Everywhere) return; float power = Now;
        Flat.Disc(new Vector2(Position.X, Position.Y) + Shift, (.6f + Radius * 1.25f + Range * .2f) * (Kind == Shine.Cone ? .4f : 1), Color.Fade(Math.Clamp(Halo * power * .28f, 0, 1)), Depth, Order, .0001f, 4);
    }
    public override void Guide()
    {
        var at = Position; if (Kind == Shine.Point) { Sketch.Ring(at, Vector3.UnitZ, Range, Color); return; }
        for (int i = -1; i <= 1; i += 2) { var (s, c) = MathF.SinCos(Way + i * Angle * .5f * Maths.Degrees * (Kind == Shine.Cone ? 1 : 0)); Sketch.Line(at, at + new Vector3(c, s, 0) * (Kind == Shine.Cone ? Range : 2), Color); }
    }
}

/// <summary>Drifting mist over the whole picture. Lamps shine into it, so it shows their beams and the shadows in them.</summary>
[Menu("2D", "cloud-fog")]
public sealed class Mist : FlatPart
{
    public Color Color { get; set; } = "#8fa6c8";
    [Range(0, 1)] public float Density { get; set; } = .35f;
    /// <summary>Metres across one bank of it.</summary>
    public float Scale { get; set; } = 7;
    /// <summary>Metres per second.</summary>
    public Vector2 Drift { get; set; } = new(-.35f, .02f);
    /// <summary>0 an even veil, 1 torn banks.</summary>
    [Range(0, 1)] public float Torn { get; set; } = .8f;
    /// <summary>How much brighter it gets in the light.</summary>
    [Range(0, 4)] public float Catch { get; set; } = 1;
    /// <summary>How much of it there is at the bottom and at the top of the picture.</summary>
    [Range(0, 1)] public float Bottom { get; set; } = 1;
    [Range(0, 1)] public float Top { get; set; } = .5f;
    [Range(0, 1)] public float Lit { get; set; } = 1;
    protected internal override void Show()
    {
        var q = new AraSprite { position = Flat.Corner + new Vector2(Flat.Size.X, -Flat.Size.Y) / 2, right = new(Flat.Size.X / 2 + .1f, 0), up = new(0, Flat.Size.Y / 2 + .1f), uv = new(Scale, -Drift.X, -Drift.Y, Torn), repeat = new(Bottom, Top), color = Color.Fade(Density).Bytes, lit = Lit, extra = Catch, flags = 2 };
        Quad(ref q, 0);
    }
}

/// <summary>Water that mirrors what is above it. Its node is the middle of the surface.</summary>
[Menu("2D", "waves")]
public sealed class Pool : FlatPart
{
    public Vector2 Size { get; set; } = new(10, 3);
    /// <summary>Its opacity is how murky it is.</summary>
    public Color Color { get; set; } = "#123c4fb0";
    public Color Foam { get; set; } = "#cfeeffcc";
    [Range(0, 3)] public float Waves { get; set; } = 1;
    [Range(0, 1)] public float Mirror { get; set; } = .8f;
    public Pool() => Depth = Depth.Front;
    internal override Bounds? Box => new(new(-Size.X / 2, -Size.Y, 0), new(Size.X / 2, 0, 0));
    /// <summary>The point is under water.</summary>
    public bool Covers(Vector2 at) => MathF.Abs(at.X - Position.X) < Size.X / 2 && at.Y < Position.Y && at.Y > Position.Y - Size.Y;
    protected internal override void Show()
    {
        var q = new AraSprite { position = new Vector2(Position.X, Position.Y - Size.Y / 2 + .1f) + Shift, right = new(Size.X / 2, 0), up = new(0, Size.Y / 2 + .1f), repeat = Vector2.One, color = Color.Bytes, mix = Foam.Bytes, glow = Mirror, lit = 1, extra = Waves, flags = 3 };
        Quad(ref q, 0);
    }
}
