namespace Ara.Editor;

/// <summary>The 3D view: flying around, picking, dropping things, guides and the toolbar over it.</summary>
static unsafe class Stage
{
    public static Vector3 At = new(7, 5, -9); public static float Yaw = -38, Pitch = 22, Fov = 60, Speed = 8, Away = 12; static int alone;
    public static float Flat;          // visible height in metres without perspective, 0 for a normal view
    static Quaternion Turn => Maths.Angles(Pitch, Yaw);
    static Vector3 Ahead => Vector3.Transform(Vector3.UnitZ, Turn);
    public static Rect View;           // in editor units
    static Rect? wanted; static double wantedAt;
    static bool panning, orbiting, cut = true;
    static Vector2? marquee;
    public static bool Hovered { get; private set; }

    // ---- camera
    /// <summary>Runs before the frame's camera is sent.</summary>
    public static void Update()
    {
        float zoom = Studio.Zoom;
        Rect px = new(MathF.Round(View.X * zoom), MathF.Round(View.Y * zoom), MathF.Round(View.W * zoom), MathF.Round(View.H * zoom));
        if (px.W < 32 || px.H < 32) return;
        // Resizing rebuilds every buffer of the renderer, so wait until a drag pauses.
        var now = Ui.Dock ?? default;
        if (Ui.Dock == null || now.W != px.W || now.H != px.H)
        {
            if (wanted is not { } w || w.W != px.W || w.H != px.H) { wanted = px; wantedAt = App.Clock; }
            if (Ui.Dock != null && (App.Clock - wantedAt < .12 || Ui.Active != 0)) px = new(px.X, px.Y, now.W, now.H);
        }
        if (Ui.Dock is not { } d || !d.Equals(px)) { Ui.Dock = px; Native.ara_viewport((int)px.X, (int)px.Y, (int)px.W, (int)px.H); }

        if (Studio.OwnCamera) { World.EditorCamera = Send; Fly(); } else { World.EditorCamera = null; Studio.Flying = false; cut = true; }
        App.Capture(); Shine();
    }
    /// <summary>A lamp that goes with this view, for places that are dark on purpose. The game never has it.</summary>
    static void Shine()
    {
        if (!Studio.State.WorkLight || !Studio.OwnCamera) { lamp?.Node.Destroy(); lamp = null; return; }
        if (lamp is not { Alive: true }) { var n = World.Spawn("Work light"); n.Helper = true; World.Ready(lamp = n.Add<Light>(l => { l.Power = 90; l.Range = 90; l.Color = "#fff4e6"; })); }
        lamp.Node.Position = At + Vector3.UnitY * .4f;
    }
    static Light? lamp;
    static void Send()
    {
        if (Timeline.Lens is { } l) { Plane.Leave(); Camera.Send(l.At, l.Turn, l.Fov, .05f, 20000, 0, l.Focus, l.Aperture, l.Shot != shot); shot = l.Shot; cut = true; return; }
        shot = -1; if (Plane.On) { Plane.Send(); return; }
        Plane.Leave(); Camera.Send(At, Turn, Fov, .05f, 20000, Flat, 10, 0, cut); cut = false;
    }
    static void Fly()
    {
        if (Plane.On) { Plane.Fly(Hovered); return; }
        float dt = App.FrameStep;
        bool alt = Input.Down(Key.LeftAlt) || Input.Down(Key.RightAlt);
        if (Input.Pressed(Key.Mouse2) && Hovered && !Skin.Asking) Studio.Flying = true;
        if (!Input.Down(Key.Mouse2)) Studio.Flying = false;
        panning = Input.Down(Key.Mouse3) && (panning || Input.Pressed(Key.Mouse3) && Hovered);
        orbiting = Input.Down(Key.Mouse1) && (orbiting || Input.Pressed(Key.Mouse1) && Hovered && alt);
        var d = Input.MouseDelta;
        if (Studio.Flying)
        {
            Goal = null;
            if (Flat > 0 && d != default) { Flat = 0; }
            Yaw += d.X * .13f; Pitch = Math.Clamp(Pitch + d.Y * .13f, -89, 89);
            if (Input.Wheel.Y != 0) { Speed = Math.Clamp(Speed * MathF.Pow(1.2f, Input.Wheel.Y), .3f, 400); Skin.Say($"Speed {Speed:0.#} m/s", "gauge", Skin.Dim, 1); }
            var m = new Vector3(Input.Axis(Key.A, Key.D), Input.Axis(Key.Q, Key.E), Input.Axis(Key.S, Key.W));
            float fast = Input.Down(Key.LeftShift) ? 4 : Input.Down(Key.LeftCtrl) ? .25f : 1;
            var target = m == default ? default : Vector3.Transform(Vector3.Normalize(m) with { Y = 0 }, Turn) * Speed * fast + Vector3.UnitY * m.Y * Speed * fast;
            drift = Maths.Damp(drift, target, 14, dt); At += drift * dt;
            return;
        }
        drift = default;
        if (panning) { float k = PerPixel(Away); At += (Vector3.Transform(-Vector3.UnitX, Turn) * d.X + Vector3.Transform(Vector3.UnitY, Turn) * d.Y) * k; Goal = null; Ui.Cursor(5); }
        else if (orbiting) { var about = At + Ahead * Away; Yaw += d.X * .25f; Pitch = Math.Clamp(Pitch + d.Y * .25f, -89.9f, 89.9f); if (d != default) Flat = 0; At = about - Ahead * Away; Goal = null; }
        else if (Hovered && Input.Wheel.Y != 0 && !Input.Down(Key.LeftCtrl) && !Input.Down(Key.LeftShift))
        {
            Goal = null;
            if (Flat > 0) Flat = Math.Clamp(Flat * MathF.Pow(.85f, Input.Wheel.Y), .1f, 20000);
            else { float step = MathF.Max(.3f, Away * .14f) * Input.Wheel.Y; At += Pointer().direction * step; Away = Math.Clamp(Away - step, 1, 5000); }
        }
        if (Goal is { } g)
        {
            float k = 1 - MathF.Exp(-dt * 13);
            At = Vector3.Lerp(At, g.at, k); Yaw += Maths.AngleDelta(Yaw * Maths.Degrees, g.yaw * Maths.Degrees) / Maths.Degrees * k; Pitch = Maths.Lerp(Pitch, g.pitch, k); Away = Maths.Lerp(Away, g.away, k);
            if (Vector3.Distance(At, g.at) < .002f * g.away && MathF.Abs(Pitch - g.pitch) < .02f) Goal = null;
        }
    }
    static Vector3 drift; static int shot = -1;
    static (Vector3 at, float yaw, float pitch, float away)? Goal;
    static float PerPixel(float distance) => (Flat > 0 ? Flat : 2 * distance * MathF.Tan(Fov * .5f * Maths.Degrees)) / MathF.Max(1, View.H * Studio.Zoom);
    /// <summary>World length of some editor units at a point.</summary>
    public static float Length(Vector3 at, float units) => PerPixel(MathF.Max(.05f, Vector3.Dot(at - Camera.Eye.at, Vector3.Transform(Vector3.UnitZ, Camera.Eye.turn)))) * units * Studio.Zoom;
    public static (Vector3 from, Vector3 direction) Pointer() { Vector3 o, d; Native.ara_unproject(Input.Mouse, &o, &d); return (o, d); }
    /// <summary>Where a point appears, in editor units. Z is negative behind the eye.</summary>
    public static Vector3 Spot(Vector3 world) { Vector3 s; Native.ara_project(1, &world, &s); return new(s.X / Studio.Zoom, s.Y / Studio.Zoom, s.Z); }
    public static Vector2 Spot2(Vector3 world) { var s = Spot(world); return new(s.X, s.Y); }
    public static void Frame(IReadOnlyList<Node> nodes)
    {
        if (nodes.Count == 0) return;
        Bounds? all = null;
        foreach (var n in nodes) { var b = Extent(n) ?? new(n.Position - Vector3.One * .5f, n.Position + Vector3.One * .5f); all = all?.With(b) ?? b; }
        if (Plane.On) { Plane.Show(all!.Value); return; }
        Look(all!.Value.Center, Yaw, Pitch, MathF.Max(.6f, all.Value.Radius) / MathF.Tan(Fov * .5f * Maths.Degrees) * 1.25f);
        if (Flat > 0) Flat = MathF.Max(.5f, all.Value.Radius * 2.6f);
    }
    /// <summary>Ground in the middle of the view, where new things go.</summary>
    public static Vector3 Center()
    {
        if (Plane.On) return Plane.Center;
        Vector3 p, n; float t, reach = MathF.Min(60, Away * 3);
        if (Native.ara_pick(At, Ahead, reach, &p, &n, &t) == 0) p = Ahead.Y < -.05f && At.Y > 0 && -At.Y / Ahead.Y < reach ? At + Ahead * (-At.Y / Ahead.Y) : At + Ahead * Away;
        if (Studio.State.Snap) p = Gizmo.Round(p, Studio.State.MoveStep) with { Y = p.Y };
        // In the air: onto what is below, when it is near
        Vector3 q; return Native.ara_pick(p + Vector3.UnitY * .05f, -Vector3.UnitY, MathF.Max(3, Away), &q, &n, &t) != 0 ? q : p;
    }
    public static void Look(Vector3 center, float yaw, float pitch, float away) => Goal = (center - Vector3.Transform(Vector3.UnitZ, Maths.Angles(pitch, yaw)) * away, yaw, pitch, away);
    public static void Face(Vector3 axis)
    {
        if (Plane.On) return;
        var center = At + Ahead * Away; bool level = MathF.Abs(axis.Y) > .5f;
        Look(center, level ? 0 : MathF.Atan2(-axis.X, -axis.Z) / Maths.Degrees, level ? axis.Y * 90 : 0, Away);
        Flat = 2 * Away * MathF.Tan(Fov * .5f * Maths.Degrees);
    }
    /// <summary>World box around everything visible in a node, with its children.</summary>
    public static Bounds? Extent(Node n)
    {
        Bounds? b = null;
        foreach (var c in n.components)
        {
            Bounds? own = c switch { MeshView { Mesh: { } m } => m.Bounds, ModelView { Model: { } m } => m.Bounds, Terrain t => new(new(-t.Size / 2, 0, -t.Size / 2), new(t.Size / 2, 20, t.Size / 2)), FlatPart f => f.Box, _ => null };
            if (own is { } o) { var moved = o.Moved(n.Matrix); b = b?.With(moved) ?? moved; }
        }
        foreach (var k in n.children) if (Extent(k) is { } e) b = b?.With(e) ?? e;
        return b;
    }

    // ---- picking
    /// <summary>What is under the pointer: the node, and the point on its surface.</summary>
    public static (Node? node, Vector3 at, Vector3 normal, float distance) Under()
    {
        if (Plane.On) { var at = Plane.Pointer; return (Whole(Plane.Under(at)), new(at, 0), -Vector3.UnitZ, 10); }
        var (o, d) = Pointer(); Vector3 p, n; float t;
        ulong e = Native.ara_pick(o, d, 20000, &p, &n, &t);
        if (e == 0)
        {
            // Nothing there: the ground plane, or a point ahead.
            float g = MathF.Abs(d.Y) > 1e-4f ? -o.Y / d.Y : -1;
            return g > 0 && g < 2000 ? (null, o + d * g, Vector3.UnitY, g) : (null, o + d * Away, Vector3.UnitY, Away);
        }
        var node = MeshView.Of(e)?.Node ?? ModelView.Of(e)?.Node;
        while (node is { Helper: true }) node = node.Parent;
        return (node, p, n, t);
    }
    /// <summary>A click on part of a placed scene means the whole of it.</summary>
    static Node? Whole(Node? n) { Node? top = n; for (var p = n; p != null; p = p.Parent) if (p.Prefab != null) top = p; return top; }

    // ---- the view's panel
    static readonly (string name, string icon, string keys, Tool tool)[] tools = [("Select", "mouse-pointer-2", "Q", Tool.Select), ("Move", "move-3d", "W", Tool.Move), ("Rotate", "rotate-3d", "E", Tool.Turn), ("Scale", "scale-3d", "R", Tool.Scale)];
    public static void Draw(Rect r)
    {
        View = r;
        Hovered = Ui.Over(r) && !Skin.Asking || Studio.Flying;
        bool own = Studio.OwnCamera;
        if (own)
        {
            if (Studio.State.Grid) Grid();
            Guides();
            Ui.Highlight(r, Skin.Warm, 1.6f);
            Labels(r); Timeline.Guide(r);
        }
        bool busy = own && Toolbar(r);
        if (!own) { PlayFrame(r); return; }
        if (!Plane.On) busy |= Compass(r);
        if (Painter.Active) { busy |= Painter.Panel(r); if (!busy && Hovered) Painter.Work(); return; }
        if (Brush.Active) { busy |= Brush.Panel(r); if (!busy && Hovered && !Studio.Flying) Brush.Work(); return; }
        if (!busy && !Studio.Flying && !orbiting) busy = Gizmo.Work();
        else if (!busy) Gizmo.Show();
        var id = Ui.Id("stage");
        var a = busy ? default : Ui.Press(id, r, false);
        if (!Plane.Drop(r)) Drop(r);
        if (a.Pressed && !orbiting && !Input.Down(Key.LeftAlt)) marquee = Ui.Mouse;
        if (marquee is { } from)
        {
            if (Ui.Dragging(id)) Marquee(from, r, false);
            if (Input.Released(Key.Mouse1)) { if ((Ui.Mouse - from).Length() > 5) Marquee(from, r, true); else if (a.Clicked) Click(a.Double); marquee = null; }
        }
        if (a.RightClicked) rightAt = Ui.Mouse;
        if (rightAt is { } was && Input.Released(Key.Mouse2)) { if ((Ui.Mouse - was).Length() < 3 && turned < 4) { Click(false); Tree.Context(); } rightAt = null; turned = 0; }
        if (rightAt != null) turned += Input.MouseDelta.Length();
    }
    static Vector2? rightAt; static float turned;
    static bool Many => Input.Down(Key.LeftCtrl) || Input.Down(Key.LeftShift);
    static void Click(bool twice)
    {
        var n = Whole(IconUnder() ?? Under().node);
        if (n == null) { if (!Many) Studio.Select(); return; }
        if (Many) Studio.Toggle(n); else Studio.Select(n);
        if (twice) Frame([n]);
    }
    static void Marquee(Vector2 from, Rect r, bool finish)
    {
        var to = Ui.Mouse; var box = new Rect(MathF.Min(from.X, to.X), MathF.Min(from.Y, to.Y), MathF.Abs(to.X - from.X), MathF.Abs(to.Y - from.Y));
        if (!finish) { using var _ = Ui.Clip(r); Ui.Box(box, Skin.Warm.Fade(.08f)); Ui.Outline(box, Skin.Warm.Fade(.8f)); return; }
        // Not the ground you stand on or the room you are in, nor the camera you look through.
        bool Around(Node n) => Extent(n) is { } e ? e.Size.Length() > 2 * (e.Center - At).Length() : (n.Position - At).Length() < .5f;
        var found = World.Everything().Where(n => !n.Helper && n.components.Count > 0 && n.ActiveInWorld && Spot(Extent(n)?.Center ?? n.Position) is { Z: > 0 } s && box.Contains(new(s.X, s.Y)) && !Around(n)).Select(n => Whole(n)!).Distinct().ToList();
        Studio.Select(Many ? [.. Studio.Selected.Union(found)] : found);
    }

    // ---- things without a body get an icon
    static readonly List<(Node node, Rect at)> icons = [];
    static Node? IconUnder() { for (int i = icons.Count - 1; i >= 0; --i) if (icons[i].at.Contains(Ui.Mouse)) return icons[i].node; return null; }
    static void Labels(Rect r)
    {
        icons.Clear();
        if (!Studio.State.Icons) return;
        using var _ = Ui.Clip(r);
        foreach (var n in World.Everything())
        {
            if (n.Helper || !n.ActiveInWorld || icons.Count > 400) continue;
            Component? shown = null;
            foreach (var c in n.components) { if (c is MeshView or ModelView or Terrain or Scatter or Sprite or Tilemap) { shown = null; break; } if (shown == null && c is Light or Camera or SoundSource or Zone or Probe or Decal or Particles or Jet or Flicker or Vehicle or Character or Spline or FlatLight or Mist or Motes or Room or Parallax) shown = c; }
            if (shown == null) continue;
            var s = Spot(n.Position);
            if (s.Z < .3f || s.Z > 400) continue;
            float k = Maths.Clamp01(1.4f - s.Z / 300), side = 24; bool on = Studio.Selected.Contains(n);
            var box = Rect.Around(new(MathF.Round(s.X), MathF.Round(s.Y)), side, side);
            if (!r.Contains(box.Center)) continue;
            icons.Add((n, box));
            using var fade = Ui.Fade(k);
            Ui.Box(box, Color.Black.Fade(on ? .8f : .5f), side / 2); if (on) Ui.Outline(box, Skin.Warm, 1.5f, side / 2);
            var tint = shown is Light l ? Color.Mix(l.Color, Color.White, .3f) : Skin.Text;
            Ui.Icon(Tree.IconOf(shown), box, 14, tint);
        }
    }
    static void Grid()
    {
        // Lines every metre near the eye, every ten further away. On the ground, or upright when looking along an axis without perspective.
        var eye = Camera.Eye.at; bool upright = Flat > 0 && MathF.Abs(Ahead.Y) < .1f, alongX = MathF.Abs(Ahead.X) > MathF.Abs(Ahead.Z); float high = MathF.Max(2, Flat > 0 ? Flat : MathF.Abs(eye.Y));
        float step = MathF.Max(1, MathF.Pow(10, MathF.Floor(MathF.Log10(high * .6f)))); const int n = 40; float reach = n * step;
        var (across, up) = (upright && alongX ? Vector3.UnitZ : Vector3.UnitX, upright ? Vector3.UnitY : Vector3.UnitZ); var (first, second) = (upright && alongX ? Skin.Z : Skin.X, upright ? Skin.Y : Skin.Z);
        float cx = MathF.Round(Vector3.Dot(eye, across) / step) * step, cz = MathF.Round(Vector3.Dot(eye, up) / step) * step; var line = upright ? Color.Black : Color.White;
        for (int i = -n; i <= n; ++i)
        {
            for (int side = 0; side < 2; ++side)
            {
                float v = (side == 0 ? cx : cz) + i * step; bool major = MathF.Abs(v / step % 10) < .01f, axis = MathF.Abs(v) < step * .01f;
                var c = axis ? side == 0 ? second : first : line;
                float a = (axis ? .5f : (major ? .16f : .06f) * (upright ? 2.4f : 1)) * (1 - MathF.Abs(i) / (float)n);
                if (a < .008f) continue;
                Vector3 P(float t) => side == 0 ? across * v + up * (cz + t * reach) : across * (cx + t * reach) + up * v;
                Native.ara_line(P(-1), P(0), c.Fade(a).Linear, 1); Native.ara_line(P(0), P(1), c.Fade(a).Linear, 1);
            }
        }
    }
    static void Guides()
    {
        var c = Skin.Warm.Fade(.85f);
        if (Studio.State.Colliders) foreach (var b in World.All<Body>()) if (!b.Node.Helper) Solids(b, "#58e08a99");
        foreach (var n in Studio.Selected)
        {
            foreach (var part in n.components)
            {
                var m = n.Matrix;
                switch (part)
                {
                    case Light { Kind: LightKind.Point } l: Sketch.Ball(n.Position, l.Range, c.Fade(.45f), 1); break;
                    case Light { Kind: LightKind.Spot } l:
                        float r = MathF.Tan(l.Angle * .5f * Maths.Degrees) * l.Range; var end = n.Position + n.Forward * l.Range;
                        Sketch.Ring(end, n.Forward, r, c.Fade(.7f), 1);
                        foreach (var side in new[] { n.Right, -n.Right, n.Up, -n.Up }) Sketch.Line(n.Position, end + side * r, c.Fade(.5f), 1);
                        break;
                    case Light { Kind: LightKind.Area } l: Sketch.Box(default, new(l.Panel.X, l.Panel.Y, 0), m, c, 1); Sketch.Arrow(n.Position, n.Position + n.Forward, c, 1); break;
                    case Light { Kind: LightKind.Sun }: Sketch.Arrow(n.Position, n.Position + n.Forward * Length(n.Position, 90), c); break;
                    case Camera k: Frustum(k, c); break;
                    case Zone z: if (z.Round) Sketch.Ball(n.Position, z.Size.X / 2, c.Fade(.7f), 1); else Sketch.Box(default, z.Size, m, c.Fade(.8f), 1); break;
                    case Probe p: Sketch.Box(new Bounds(n.Position - p.Size / 2, n.Position + p.Size / 2), c.Fade(.6f), 1); break;
                    case SoundSource s: Sketch.Ring(n.Position, Vector3.UnitY, s.Range, c.Fade(.5f), 1); break;
                    case FlatPart { Box: { } own }: Sketch.Box(own.Center, own.Size, m, c, 1); break;
                    case Body b: Solids(b, "#58e08acc"); break;
                    case Decal: Sketch.Box(default, Vector3.One, m, c, 1); Sketch.Arrow(n.Position, n.Position + n.Forward * n.LocalScale.Z * .5f, c, 1); break;
                    case Character p: Sketch.Solid(Shape.Capsule(p.Radius, p.Height).At(new(0, p.Height / 2, 0)), m, "#58e08acc", 1); break;
                    case Cloth { Mesh: null } f: Sketch.Box(default, new(f.Size.X, f.Size.Y, 0), m, c, 1); break;
                    case Spline s when s.Points.Count > 1: Sketch.Path(s.Line, c, false, 2); break;
                }
                World.Guard(part, part.Guide);
            }
        }
    }
    internal static void Solids(Body b, Color c)
    {
        var place = b.Node.Matrix;
        if (b.Shapes.Count > 0) { foreach (var s in b.Shapes) Sketch.Solid(s, place, c, 1); return; }
        if (b.Size != default || b.Fit is Fit.Box or Fit.Ball or Fit.Capsule)
        {
            var size = b.Size; var center = b.Offset;
            if (size == default) { var own = Own(b.Node); if (own is not { } o) return; size = o.Size; center += o.Center; }
            var shape = b.Fit switch { Fit.Ball => Shape.Ball(MathF.Max(size.X, MathF.Max(size.Y, size.Z)) / 2), Fit.Capsule => Shape.Capsule(MathF.Max(size.X, size.Z) / 2, size.Y), _ => Shape.Box(size) };
            Sketch.Solid(shape.At(center), place, c, 1);
        }
        else if (Own(b.Node) is { } box) Sketch.Box(box.Center + b.Offset, box.Size, place, c, 1);
    }
    static Bounds? Own(Node n) => n.Get<MeshView>()?.Mesh?.Bounds ?? n.Get<ModelView>()?.Model?.Bounds;
    static void Frustum(Camera k, Color c)
    {
        var m = Matrix4x4.CreateFromQuaternion(k.Node.Rotation) * Matrix4x4.CreateTranslation(k.Node.Position);
        float far = MathF.Min(k.Far, MathF.Max(2, k.Ortho * 2)), h = k.Ortho > 0 ? k.Ortho / 2 : MathF.Tan(k.Fov * .5f * Maths.Degrees) * far, w = h * 16 / 9, near = k.Ortho > 0 ? 1 : 0;
        Vector3 P(float x, float y, float t) => Vector3.Transform(new Vector3(x * w * (near == 1 ? 1 : t), y * h * (near == 1 ? 1 : t), far * t), m);
        var q = new (float, float)[] { (-1, -1), (1, -1), (1, 1), (-1, 1) };
        for (int i = 0; i < 4; ++i) { var (x, y) = q[i]; var (u, v) = q[(i + 1) % 4]; Sketch.Line(P(x, y, 1), P(u, v, 1), c, 1); Sketch.Line(P(x, y, 0), P(x, y, 1), c.Fade(.6f), 1); }
    }

    // ---- toolbar over the picture
    static bool Toolbar(Rect r)
    {
        bool over = false;
        Rect Bar(float x, float w) { var b = new Rect(x, r.Y + 10, w, 34); Skin.Glass(b); over |= Ui.Over(b); return b.Shrink(4); }
        var left = Bar(r.X + 10, 4 * 30 + 8 + (Studio.HasGround ? 30 : 0) + (Painter.Map != null ? 30 : 0) + (Gizmo.Line != null ? 30 : 0));
        foreach (var (name, icon, keys, tool) in tools) if (Skin.Tool(left.CutLeft(28, 2), icon, name, !Brush.Active && !Painter.Active && Studio.Tool == tool, keys)) { Studio.Tool = tool; Brush.Active = Painter.Active = false; }
        if (Gizmo.Line != null && Skin.Tool(left.CutLeft(28, 2), "spline-pointer", "Edit the points of this line", !Brush.Active && Studio.Tool == Tool.Points, "T")) { Studio.Tool = Tool.Points; Brush.Active = false; }
        if (Painter.Map != null && Skin.Tool(left.CutLeft(28, 2), "grid-3x3", "Paint tiles", Painter.Active, "B")) Painter.Active = !Painter.Active;
        if (Studio.HasGround && Skin.Tool(left.CutLeft(28, 2), "mountain", "Shape, dig and paint the ground", Brush.Active, "B")) Brush.Active = !Brush.Active;
        var s = Studio.State;
        var middle = Bar(left.X + left.W + 14, 30 * 2 + 8 + 66);
        if (Skin.Tool(middle.CutLeft(28, 2), s.Local ? "box" : "globe", s.Local ? "Handles follow the object" : "Handles follow the world", false, "X")) s.Local = !s.Local;
        if (Skin.Tool(middle.CutLeft(28, 2), "magnet", "Snap to steps. Hold Ctrl to do the opposite", s.Snap, "G")) s.Snap = !s.Snap;
        if (Skin.Flat(middle.CutLeft(62), Studio.Tool == Tool.Turn ? $"{s.TurnStep:0.#}°" : Studio.Tool == Tool.Scale ? $"{s.ScaleStep:0.##}×" : $"{s.MoveStep:0.##} m", null, "Size of a step", filled: false))
            Skin.Menu(Studio.Tool == Tool.Turn ? new[] { 5f, 10, 15, 30, 45, 90 }.Select(v => new Skin.Item($"{v:0.#}°", On: s.TurnStep == v, Do: () => s.TurnStep = v))
                : Studio.Tool == Tool.Scale ? new[] { .05f, .1f, .25f, .5f, 1 }.Select(v => new Skin.Item($"{v:0.##}×", On: s.ScaleStep == v, Do: () => s.ScaleStep = v))
                : new[] { .05f, .1f, .25f, .5f, 1, 2, 4, 10 }.Select(v => new Skin.Item($"{v:0.##} m", On: s.MoveStep == v, Do: () => s.MoveStep = v)));
        float w = 30 * 2 + 8;
        var right = Bar(r.Right - 10 - w - 100, w);
        if (Skin.Tool(right.CutLeft(28, 2), "eye", "What to show")) Skin.Menu([
            new("Grid", On: s.Grid, Do: () => s.Grid = !s.Grid), new("Icons", On: s.Icons, Do: () => s.Icons = !s.Icons), new("Work light", Keys: "L", On: s.WorkLight, Do: () => s.WorkLight = !s.WorkLight),
            new("Collision shapes", On: s.Colliders, Do: () => s.Colliders = !s.Colliders), new("Triangles", On: s.Wires, Do: () => { s.Wires = !s.Wires; Native.ara_wireframe(s.Wires ? 1 : 0); }),
            Skin.Item.Break, new("Weather effects", On: !Studio.PlainWeather, Do: () => Studio.PlainWeather = !Studio.PlainWeather), Skin.Item.Break,
            .. App.Alone.Select((name, i) => new Skin.Item(i == 0 ? "The picture" : "Only " + name, On: alone == i, Do: () => Native.ara_look(alone = i)))]);
        if (Skin.Tool(right.CutLeft(28, 2), "video", "Camera of this view")) Skin.Menu([
            new("Perspective", Keys: "Num 5", On: Flat == 0, Do: () => Flat = 0), new("From above", Keys: "Num 7", Do: () => Face(Vector3.UnitY)), new("From the front", Keys: "Num 1", Do: () => Face(-Vector3.UnitZ)), new("From the right", Keys: "Num 3", Do: () => Face(Vector3.UnitX)),
            Skin.Item.Break, new("Show the selection", "focus", "F", () => Frame(Studio.Selected)), new("Move the game camera here", "camera", "Ctrl Shift F", CameraHere),
            Skin.Item.Break, .. new[] { 35f, 50, 60, 75, 90 }.Select(v => new Skin.Item($"{v:0}° lens", On: Fov == v, Do: () => Fov = v))]);
        return over;
    }
    public static void CameraHere()
    {
        var n = Studio.Selected.FirstOrDefault(n => n.Get<Camera>() != null) ?? World.Find<Camera>()?.Node;
        if (n == null) { Skin.Say("The scene has no camera", "triangle-alert", Skin.Warm); return; }
        var before = History.Place.Of(n);
        n.Position = At; n.Rotation = Turn;
        History.Moved("place the camera", [before]);
    }
    /// <summary>Six round ends of the axes, to look along one of them.</summary>
    static bool Compass(Rect r)
    {
        var c = new Vector2(r.Right - 52, r.Y + 52); var back = Quaternion.Conjugate(Turn); bool over = false;
        var ends = new (Vector3 axis, Color color, string name)[] { (Vector3.UnitX, Skin.X, "X"), (-Vector3.UnitX, Skin.X, ""), (Vector3.UnitY, Skin.Y, "Y"), (-Vector3.UnitY, Skin.Y, ""), (Vector3.UnitZ, Skin.Z, "Z"), (-Vector3.UnitZ, Skin.Z, "") }
            .Select(e => (e.axis, e.color, e.name, at: Vector3.Transform(e.axis, back))).OrderByDescending(e => e.at.Z).ToArray();
        if (Ui.Over(Rect.Around(c, 84, 84))) Ui.Circle(c, 42, Color.White.Fade(.07f));
        foreach (var e in ends)
        {
            var p = c + new Vector2(e.at.X, -e.at.Y) * 30; bool front = e.name != ""; float light = Maths.Remap(e.at.Z, 1, -1, .55f, 1);
            var box = Rect.Around(p, 17, 17); var a = Ui.Press(Ui.Id("axis" + e.axis), box, false); over |= Ui.Over(box) || a.Held;
            var color = Color.Mix(Skin.Ground, e.color, light);
            if (front) { Ui.Line(c, p, color, 2); Ui.Circle(p, 8.5f, a.Hover ? Color.White : color); Ui.Text(e.name, box, 11, "#0b0c0e", Align.Center, Font.Bold); }
            else { Ui.Circle(p, 6.5f, Color.Mix(Skin.Ground, e.color, a.Hover ? .9f : .3f).Fade(.8f)); }
            if (a.Clicked) Face(e.axis);
        }
        return over;
    }
    static void PlayFrame(Rect r)
    {
        // The game runs here. A click gives it the pointer.
        Ui.Outline(r, Skin.Green.Fade(Studio.GameFocused ? .9f : .35f), 2);
        if (!Studio.GameFocused && Hovered && Input.Pressed(Key.Mouse1) && !Ui.AnyOpen) { Studio.GameFocused = true; App.Capture(); }
    }

    // ---- dropping assets
    static Node? ghost;
    static void Drop(Rect r)
    {
        if (Studio.Carried is not { } c || !(c.What is string or Node or Material or Library.Offer)) { if (ghost is { Alive: true }) ghost.Destroy(); ghost = null; return; }
        if (!Ui.Over(r)) { if (ghost is { Alive: true }) ghost.Destroy(); ghost = null; return; }
        if (c.What is string path && Files.Kind(path) is Kind.Model or Kind.Scene)
        {
            ghost ??= Files.Kind(path) == Kind.Model ? World.Model(path).Node : path == World.ScenePath ? null : World.Place(path);
            if (ghost == null) return;
            ghost.Helper = true;
            foreach (var v in ghost.Below<MeshView>().ToArray()) v.Shadows = v.Shadows;
            ghost.Active = false; World.Sync(); var hit = Under(); ghost.Active = true; // do not land on itself
            var at = hit.at; if (Studio.Snapping) at = Gizmo.Round(at, Studio.State.MoveStep);
            ghost.Position = at;
            if (Studio.Dropped)
            {
                var n = ghost; ghost = null; n.Helper = false; n.Name = Studio.FreeName(Path.GetFileNameWithoutExtension(path), n);
                World.Settle(n);
                History.Made($"add {n.Name}", [n]); Studio.Carried = null;
            }
        }
        else if (Studio.Dropped)
        {
            var hit = Under(); Studio.Carried = null; if (c.What is Library.Offer offer) { Library.Take(offer, hit.at, hit.node); return; }
            var m = c.What as Material ?? (c.What is string p && Files.Kind(p) == Kind.Material ? Material.Load(p) : null);
            if (m == null && c.What is string image && Files.Kind(image) == Kind.Texture) m = new Material { Map = Texture.Load(image), Name = Path.GetFileNameWithoutExtension(image) };
            if (m != null && hit.node?.Get<MeshView>() is { } view) History.Set($"material of {hit.node.Name}", Property.Of(typeof(MeshView)).First(q => q.Name == "Material"), [History.Find(view)], m);
            else if (c.What is string sound && Files.Kind(sound) == Kind.Sound) { var n = World.Spawn(Studio.FreeName(Path.GetFileNameWithoutExtension(sound)), hit.at); n.Add<SoundSource>(s => s.Sound = Sound.Load(sound)); History.Made($"add {n.Name}", [n]); }
        }
    }
}
