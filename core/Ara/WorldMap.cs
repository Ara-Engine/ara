namespace Ara;

/// <summary>A place on the screen for something small.</summary>
public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>
/// The world from above: a small map in a corner, and the whole of it with M or Back. It photographs the land by itself when the game starts, by day and in clear weather,
/// without whatever moves. A MapMark puts something on it. With a MapCamera a click goes there.
/// </summary>
[Menu("Gameplay", "map")]
public sealed class WorldMap : Component
{
    /// <summary>In the middle, where the node is: metres from west to east and from south to north. Zero takes in the terrain, or everything there is.</summary>
    public Vector2 Size { get; set; }
    /// <summary>Metres the small map shows from edge to edge. 0 shows the whole area.</summary>
    public float Shown { get; set; } = 160;
    /// <summary>In the middle of the small map, with an arrow. Without one it is whoever looks through the camera.</summary>
    public Node? Target { get; set; }
    /// <summary>The way one looks is up. Otherwise north is, towards +Z.</summary>
    public bool Turns { get; set; }
    public bool Round { get; set; }
    public Corner Corner { get; set; } = Corner.BottomLeft;
    /// <summary>Width of the small map on the screen, which is 1080 high, and its distance from the edges.</summary>
    public float Wide { get; set; } = 250;
    public float Margin { get; set; } = 28;
    /// <summary>Nothing above this height is on it, for the plan of a house or a cave: just below the ceiling. 0 leaves everything.</summary>
    public float Cut { get; set; }
    /// <summary>Pixels of the photograph along the longer side.</summary>
    public int Detail { get; set; } = 2048;
    /// <summary>M on the keyboard and Back on a gamepad open the whole map. The control is called "Map" in the settings.</summary>
    public bool Opens { get; set; } = true;
    /// <summary>The whole map lies over the screen.</summary>
    [Hide] public bool Open { get; set; }
    /// <summary>Drawn at all. An own interface can draw Image instead, and find places with At and Under.</summary>
    public bool Visible { get; set; } = true;
    /// <summary>The photograph. North is at the top.</summary>
    [Hide] public Texture? Image { get; private set; }
    /// <summary>Somebody clicked a place on the map, with the left or the right button.</summary>
    public event Action<Vector3, Key>? Clicked;

    Vector2 middle, area; Rect at; Vector2 centre; float turn, unit = 1; bool wanted = true;
    /// <summary>Photograph the land again, after it changed. It takes a moment.</summary>
    public void Take() => wanted = true;
    /// <summary>Where a place is on the map that shows now, in interface units.</summary>
    public Vector2 At(Vector3 world)
    {
        var d = (new Vector2(world.X, world.Z) - centre) / unit; float s = MathF.Sin(turn), c = MathF.Cos(turn); return at.Center + new Vector2(d.X * c - d.Y * s, -(d.X * s + d.Y * c));
    }
    /// <summary>The place of the world under a point of the screen, such as Ui.Mouse. False beside the map.</summary>
    public bool Under(Vector2 point, out Vector3 world)
    {
        var p = (point - at.Center) * unit; float s = MathF.Sin(turn), c = MathF.Cos(turn); var w = centre + new Vector2(p.X * c - p.Y * s, -p.X * s - p.Y * c);
        world = new(w.X, 0, w.Y); if (Terrain.Main is { } land && land.Covers(w.X, w.Y)) world.Y = land.Height(w.X, w.Y); return Inside(point, 0);
    }
    bool Inside(Vector2 p, float rim) => Round && !Open ? (p - at.Center).Length() <= at.W / 2 - rim : at.Shrink(rim).Contains(p);

    public override void Start() { if (Opens) Input.Bind("Map", Pad.Back, Key.M); }
    public override void Stop() { Image?.Free(); Image = null; }
    public override void LateFrame()
    {
        if (Opens && Input.Pressed("Map")) Open = !Open;
        if (!App.starting) Photograph();
    }
    /// <summary>While the loading screen is up, when it is there from the start.</summary>
    internal void Photograph()
    {
        if (!wanted || !World.Playing || !running) return; wanted = false;
        for (var clock = System.Diagnostics.Stopwatch.StartNew(); Assets.Busy && clock.Elapsed.TotalSeconds < 15; Thread.Sleep(1)) { App.Busy(); Assets.Deliver(20); } // trees and models on their way
        Extent(out float low, out float high); Image?.Free(); Image = Aerial.Take(middle, area, low, high, Cut, Math.Clamp(Detail, 128, 4096));
    }
    void Extent(out float low, out float high)
    {
        Bounds? all = null; var land = Terrain.Main;
        foreach (var v in World.All<MeshView>()) if (v is { Mesh: { } m, Sky: false, Foreground: false } && v.Node.Get<Body>() is not { Kind: BodyKind.Dynamic } && m.Bounds.Moved(v.Node.Matrix) is { Radius: < 4000 } b) all = all?.With(b) ?? b;
        if (land != null) { var p = land.Position; float top = p.Y; for (int i = 0; i < 128 * 128; ++i) top = MathF.Max(top, land.Height(p.X + (i % 128 / 127f - .5f) * land.Size, p.Z + (i / 128 / 127f - .5f) * land.Size)); var b = new Bounds(new(p.X - land.Size / 2, p.Y, p.Z - land.Size / 2), new(p.X + land.Size / 2, top, p.Z + land.Size / 2)); all = Size == default ? b with { Max = b.Max.WithY(MathF.Max(top, all?.Max.Y ?? top)) } : all?.With(b) ?? b; }
        var box = all ?? new(-Vector3.One * 50, Vector3.One * 50); low = box.Min.Y; high = box.Max.Y;
        (middle, area) = Size != default ? (new Vector2(Position.X, Position.Z), Size) : (new Vector2(box.Center.X, box.Center.Z), new Vector2(MathF.Max(1, box.Size.X), MathF.Max(1, box.Size.Z)));
    }

    public override void Draw()
    {
        if (!Visible || Image == null) return; var t = Ui.Theme; var eye = Camera.Main;
        if (Open)
        {
            float k = MathF.Min(Ui.Width * .86f / area.X, Ui.Height * .84f / area.Y); at = Rect.Around(new(Ui.Width / 2, Ui.Height / 2), area.X * k, area.Y * k); (centre, unit, turn) = (middle, 1 / k, 0);
            Ui.Box(new(0, 0, Ui.Width, Ui.Height), "#000000a0"); Paint(at, 8);
        }
        else
        {
            float x = Corner is Corner.TopLeft or Corner.BottomLeft ? Margin : Ui.Width - Margin - Wide, y = Corner is Corner.TopLeft or Corner.TopRight ? Margin : Ui.Height - Margin - Wide; at = new(x, y, Wide, Wide);
            float whole = MathF.Max(area.X, area.Y), shown = Shown > 0 ? MathF.Min(Shown, whole) : whole; unit = shown / Wide; var ahead = eye?.Node.Forward ?? Vector3.UnitZ;
            turn = Turns ? MathF.Atan2(ahead.X, ahead.Z) : 0; var p = Target is { Alive: true } o ? o.Position : eye?.Get<MapCamera>()?.Focus ?? eye?.Position ?? default; centre = new(p.X, p.Z);
            if (!Turns) for (int i = 0; i < 2; ++i) { float free = MathF.Max(0, (area[i] - shown) / 2); centre[i] = Math.Clamp(centre[i], middle[i] - free, middle[i] + free); }
            float round = Round ? Wide / 2 : 8; Ui.Box(at.Shrink(-5), t.Panel, round + 5); Paint(at, round);
        }
        foreach (var m in World.All<MapMark>()) if (m.Shown && (m.Node.Get<Sight>() is not { } s || !s.Hidden)) Mark(m);
        var you = Target is { Alive: true } one ? one : eye?.Get<MapCamera>() == null ? eye?.Node : null; if (you != null && you.Get<MapMark>() == null) Arrow(At(you.Position), Heading(you) - turn, 24, t.Accent);
        if (eye?.Get<MapCamera>() != null) Frame(eye);
        if (Round && !Open) Ui.Arc(at.Center, Wide / 2 + 3, 3, 0, 360, t.Line); else Ui.Outline(at.Shrink(-2), t.Line, 2, 9);
        var act = Ui.Press(Ui.Id($"map {Node.Id}"), at, false); if (!(act.Held || act.RightClicked) || !Under(Ui.Mouse, out var spot)) return;
        if (act.Held && eye?.Get<MapCamera>() is { Target: null, Control: true } rig) rig.Focus = spot; if (act.Pressed || act.RightClicked) Clicked?.Invoke(spot, act.Pressed ? Key.Mouse1 : Key.Mouse2);
    }
    // A part of the photograph, turned about its middle: a circle stays one, and a square is cut out of a larger one.
    void Paint(Rect r, float round)
    {
        float grow = turn != 0 && !(Round && !Open) ? 1.45f : 1; var big = Rect.Around(r.Center, r.W * grow, r.H * grow); Ui.Box(r, "#16191c", round);
        using var _ = Ui.Clip(r); void Lay(Texture what, Vector2 around, Vector2 wide)
        {
            var half = new Vector2(big.W, big.H) * unit / 2; var a = (centre - half - around + wide / 2) / wide; var b = half * 2 / wide; Ui.Image(big, what, uv: new(a.X, 1 - a.Y - b.Y, b.X, b.Y), radius: grow > 1 ? 0 : round, angle: -turn / Maths.Degrees);
        }
        Lay(Image!, middle, area); if (Shroud.Main is { Lifted: false, Image: { } dark } s) Lay(dark, new(s.Position.X, s.Position.Z), s.Size);
    }
    static float Heading(Node n) { var f = n.Forward; return MathF.Atan2(f.X, f.Z); }
    void Mark(MapMark m)
    {
        var p = At(m.Position); float size = m.Size * (Open ? 1.4f : 1), rim = size * .5f;
        if (!Inside(p, rim)) { if (!m.Always) return; var d = p - at.Center; p = Round && !Open ? at.Center + d.Unit(Vector2.UnitY) * (at.W / 2 - rim) : at.Center + d * MathF.Min((at.W / 2 - rim) / MathF.Max(1e-3f, MathF.Abs(d.X)), (at.H / 2 - rim) / MathF.Max(1e-3f, MathF.Abs(d.Y))); }
        if (m.Turns) Arrow(p, Heading(m.Node) - turn, size * 1.7f, m.Color);
        else if (m.Icon != "") { Ui.Circle(p, size * .72f, "#000000a0"); Ui.Icon(m.Icon, Rect.Around(p, size, size), size, m.Color); }
        else { Ui.Circle(p, rim + 1.5f, "#000000a0"); Ui.Circle(p, rim, m.Color); }
        if (Open && m.Text != "") Ui.Text(m.Text, p.X, p.Y + size * .8f, 20, align: Align.Center);
    }
    static Texture Pointer => field ??= Texture.Paint(64, 64, (u, v) =>
    {
        // Two straight sides and a notch at the back, with a dark edge
        float x = MathF.Abs(u - .5f), d = MathF.Min((v - .06f) * .42f - x, .92f - v - (.5f - x) * .34f); float inner = Maths.Clamp01(d * 30 - 1.2f), outer = Maths.Clamp01(d * 30); return new(inner, inner, inner, outer);
    });
    static void Arrow(Vector2 p, float way, float size, Color color) => Ui.Image(Rect.Around(p, size, size), Pointer, color, angle: way / Maths.Degrees);
    // What the camera sees of the ground
    void Frame(Camera eye)
    {
        var focus = eye.Get<MapCamera>()!.Focus; Span<Vector2> p = stackalloc Vector2[4]; for (int i = 0; i < 4; ++i)
        {
            var (from, way) = Camera.Ray(new(i is 1 or 2 ? Ui.Width : 0, i < 2 ? 0 : Ui.Height)); float far = way.Y < -.02f ? (focus.Y - from.Y) / way.Y : 1e4f; p[i] = At(from + way * MathF.Min(far, eye.Far));
        }
        using var _ = Ui.Clip(at.Shrink(1)); for (int i = 0; i < 4; ++i) Ui.Line(p[i], p[(i + 1) % 4], "#ffffffd0", 2);
    }
}

/// <summary>Puts its node on the WorldMap: people, enemies, shops, goals.</summary>
[Menu("Gameplay", "map-pin")]
public sealed class MapMark : Component
{
    public Color Color { get; set; } = "#ffb13d";
    /// <summary>An icon by name, as in Ui.Icon: "store", "flag", "skull". Without one a dot.</summary>
    public string Icon { get; set; } = "";
    /// <summary>Said under it on the whole map.</summary>
    public string Text { get; set; } = "";
    public float Size { get; set; } = 13;
    /// <summary>An arrow that points where it looks.</summary>
    public bool Turns { get; set; }
    /// <summary>Stays at the edge of the small map when it is farther away, for goals.</summary>
    public bool Always { get; set; }
    public bool Shown { get; set; } = true;
}

/// <summary>
/// Fog of war: land nobody of the own team has been to is dark, land out of sight is dim and hides whoever is there. Give everybody a Sight.
/// It lies over the world and over the WorldMap.
/// </summary>
[Menu("Gameplay", "cloud-fog")]
public sealed class Shroud : Component
{
    public static Shroud? Main { get; private set; }
    /// <summary>Metres it covers around its node. Zero takes the size of the terrain.</summary>
    public Vector2 Size { get; set; }
    /// <summary>Metres of one square of it.</summary>
    [Range(.5f, 10)] public float Cell { get; set; } = 2;
    /// <summary>Whose eyes count: the team of a Health or Sight.</summary>
    public int Team { get; set; }
    /// <summary>How dark it is where somebody has been but nobody is now, 0 to 1, and where nobody has been.</summary>
    [Range(0, 1)] public float Dim { get; set; } = .45f;
    [Range(0, 1)] public float Dark { get; set; } = .97f;
    public Color Color { get; set; } = "#05070a";
    /// <summary>Gone for now, everything is seen.</summary>
    public bool Lifted { get; set; }
    [Hide] public Texture? Image { get; private set; }

    int wide, deep, beat; float[] now = [], known = [], shown = []; uint[] pixels = []; // now and known: 0 to 1 at the edge of what is seen, and of what ever was
    int Index(Vector3 at) { int x = (int)MathF.Floor((at.X - Position.X + Size.X / 2) / Cell), z = (int)MathF.Floor((at.Z - Position.Z + Size.Y / 2) / Cell); return x < 0 || z < 0 || x >= wide || z >= deep ? -1 : z * wide + x; }
    /// <summary>Somebody of the team sees this place now.</summary>
    public bool Sees(Vector3 at) => Lifted || Index(at) is >= 0 and var i && now[i] > .4f;
    /// <summary>Somebody of the team has been near it.</summary>
    public bool Knows(Vector3 at) => Lifted || Index(at) is >= 0 and var i && known[i] > .4f;
    /// <summary>Uncover a circle for good, for the start of a game or a spell.</summary>
    public void Reveal(Vector3 at, float radius) => See(known, at, radius);

    /// <summary>What is known of the land, for a saved game: write it to a file, and set it when the game goes on.</summary>
    [Hide] public byte[] Memory { get => [.. known.Select(k => (byte)(k * 255))]; set { for (int i = 0; i < Math.Min(value.Length, known.Length); ++i) known[i] = value[i] / 255f; } }

    public override void Start()
    {
        Main = this; if (Size == default) Size = Terrain.Main is { } land ? new(land.Size) : new(200);
        (wide, deep) = (Math.Clamp((int)MathF.Ceiling(Size.X / Cell), 4, 2048), Math.Clamp((int)MathF.Ceiling(Size.Y / Cell), 4, 2048)); now = new float[wide * deep]; known = new float[wide * deep]; shown = new float[wide * deep]; pixels = new uint[wide * deep]; Array.Fill(shown, Dark);
        Image = Texture.Create(wide, deep, pixels, mips: false); Look();
    }
    public override void Stop() { if (Main == this) { Main = null; Native.ara_shroud(0, default, default, 0); } foreach (var s in World.All<Sight>()) s.Show(true, 1); Image?.Free(); }
    void See(float[] map, Vector3 at, float far)
    {
        float cx = (at.X - Position.X + Size.X / 2) / Cell - .5f, cz = (at.Z - Position.Z + Size.Y / 2) / Cell - .5f, r = far / Cell + .5f;
        for (int z = Math.Max(0, (int)(cz - r)); z <= Math.Min(deep - 1, (int)(cz + r) + 1); ++z)
        {
            float dz = z - cz, w = r * r - dz * dz; if (w < 0) continue; w = MathF.Sqrt(w); int to = Math.Min(wide - 1, (int)MathF.Floor(cx + w)); for (int x = Math.Max(0, (int)MathF.Ceiling(cx - w)); x <= to; ++x) { ref float m = ref map[z * wide + x]; m = MathF.Max(m, MathF.Min(1, r - MathF.Sqrt((x - cx) * (x - cx) + dz * dz))); }
        }
    }
    void Look()
    {
        Array.Clear(now);
        foreach (var s in World.All<Sight>()) if (s.Side == Team && s.Enabled) See(now, s.Position, s.Range);
        for (int i = 0; i < now.Length; ++i) known[i] = MathF.Max(known[i], now[i]);
    }
    public override void LateTick()
    {
        if (++beat % 6 == 0) Look();
        foreach (var s in World.All<Sight>()) s.Show(s.Side == Team || (s.Stays && s.Met ? Knows(s.Position) : Sees(s.Position)), Time.Step * 5);
    }
    public override void Frame()
    {
        if (Image != null) Native.ara_shroud(Lifted ? 0 : Image.Id, new(Position.X, Position.Z), Size, Color.Bytes);
        if (Image == null || Lifted || Time.Frame % 2 != 0) return; float step = 1 - MathF.Exp(-Time.Delta * 2 * 7);
        for (int z = 0; z < deep; ++z) for (int x = 0, i = z * wide; x < wide; ++x, ++i) { float want = Maths.Lerp(Maths.Lerp(Dark, Dim, known[i]), 0, now[i]); shown[i] += (want - shown[i]) * step; pixels[(deep - 1 - z) * wide + x] = (uint)(shown[i] * 255 + .5f) << 24; }
        Image.Update(pixels);
    }
}

/// <summary>Sees for its team under a Shroud. Whoever belongs to another team is only shown while somebody of the own team sees them.</summary>
[Menu("Gameplay", "eye")]
public sealed class Sight : Component
{
    /// <summary>Metres it sees.</summary>
    public float Range { get; set; } = 14;
    /// <summary>Whose it is. A Health on the node knows it too.</summary>
    public int Team { get; set; }
    /// <summary>Once seen it stays in the picture, for buildings.</summary>
    public bool Stays { get; set; }
    /// <summary>Out of sight for the player's team now.</summary>
    [Hide] public bool Hidden => amount > .5f;
    internal int Side => Get<Health>()?.Team is { } t and not 0 ? t : Team; internal bool Met; float amount = -1;
    internal void Show(bool seen, float step)
    {
        Met |= seen; float want = seen ? 0 : 1; if (amount == want) return; amount = amount < 0 ? want : Math.Clamp(amount + (want > amount ? step : -step), 0, 1);
        foreach (var v in Node.Below<ModelView>()) v.Fade = amount; foreach (var v in Node.Below<MeshView>()) v.Fade = amount;
    }
}

/// <summary>Photographs the land from straight above, in tiles, by day and without weather. The window goes on showing what it showed.</summary>
static class Aerial
{
    public static Texture Take(Vector2 middle, Vector2 area, float low, float high, float cut, int detail)
    {
        var (shown, eye, picture) = (World.Shown, World.EditorCamera, World.Picture); var clock = System.Diagnostics.Stopwatch.StartNew();
        float k = detail / MathF.Max(area.X, area.Y); int w = Math.Max(16, (int)(area.X * k)), h = Math.Max(16, (int)(area.Y * k)); var all = new uint[w * h];
        // Whatever moves is not land. It has marks instead.
        var gone = World.Everything().Where(n => n.ActiveInWorld && (n.Get<MapMark>() != null || n.Get<Character>() != null || n.Get<Vehicle>() != null || n.Get<Animator>() != null || n.Get<Sight>() is { Stays: false } || n.Get<Body>()?.Kind == BodyKind.Dynamic)).ToList();
        var models = gone.SelectMany(n => n.Below<ModelView>()).Distinct().Select(v => (v, v.Fade)).ToList(); var meshes = gone.SelectMany(n => n.Below<MeshView>()).Distinct().Select(v => (v, v.Fade)).ToList();
        foreach (var (v, _) in models) v.Fade = 1; foreach (var (v, _) in meshes) v.Fade = 1;
        var sun = World.All<Light>().Where(l => l.Kind == LightKind.Sun && l.Enabled).MaxBy(l => l.Power); bool own = sun == null; sun ??= World.Spawn("Noon").Add<Light>(l => l.Kind = LightKind.Sun);
        var before = (sun.Node.Rotation, sun.Power, sun.Color, sun.Shadows); sun.Node.Rotation = Maths.Angles(52, 135); (sun.Power, sun.Color, sun.Shadows) = (9, Color.White, cut == 0);
        var clear = World.Weather.Copy(); clear.Haze = .4f; clear.Fog = clear.Clouds = clear.Rain = clear.Wetness = clear.Puddles = clear.Snowfall = clear.Lightning = clear.Gusts = 0; if (clear.Sky != Sky.Atmosphere || cut != 0) clear.Ambient = new(.5f, .5f, .5f);
        World.Shown = clear; World.Picture = new() { AutoExposure = false, Bounce = Bounce.Sky, Reflections = Reflections.Probes, Bloom = 0, LightShafts = false, Volumetric = false, LensFlare = false, LampShadows = 0 };
        float top = cut != 0 ? cut : high + 400; Vector3 stand = default; float tall = 1; bool first = true; World.EditorCamera = () => { Camera.Send(stand, Maths.Angles(90, 0), 30, .05f, top - low + 60, tall, 10, 0, first); first = false; };
        Native.ara_veil(1); World.StartPending(); World.ApplyTouched();
        try
        {
            App.Pixels(out int pw, out int ph); int nx = (w + pw - 1) / pw, ny = (h + ph - 1) / ph; float metre = 1 / k; tall = ph * metre;
            for (int ty = 0; ty < ny; ++ty) for (int tx = 0; tx < nx; ++tx)
            {
                int x0 = tx * pw, y0 = ty * ph; stand = new(middle.X - area.X / 2 + (x0 + pw / 2f) * metre, top, middle.Y + area.Y / 2 - (y0 + ph / 2f) * metre); first = true;
                for (int round = 0; round < 3; ++round) { World.Hold(Time.Step); if (Native.ara_pending() == 0) break; while (Native.ara_pending() > 0) Thread.Sleep(1); }
                for (int i = 0; i < 7; ++i) World.Hold(0);
                var seen = App.Pixels(out _, out _); for (int y = 0; y < ph && y0 + y < h; ++y) seen.Slice(y * pw, Math.Min(pw, w - x0)).CopyTo(all.AsSpan((y0 + y) * w + x0));
                            }
        }
        finally
        {
            foreach (var (v, f) in models) v.Fade = f; foreach (var (v, f) in meshes) v.Fade = f;
            if (own) sun.Node.Destroy(); else { sun.Node.Rotation = before.Rotation; (sun.Power, sun.Color, sun.Shadows) = (before.Power, before.Color, before.Shadows); }
            (World.Shown, World.EditorCamera, World.Picture) = (shown, eye, picture); World.ApplyTouched(); if (eye != null) eye(); else Camera.Send(0); // or trees would leave the player for the last corner of the map
            Native.ara_veil(0); Native.ara_settle();
        }
        for (int i = 0; i < all.Length; ++i) all[i] |= 0xff000000;
        if (App.ShowStats) Log.Info($"The map took {clock.ElapsedMilliseconds} ms"); return Texture.Create(w, h, all);
    }
}
