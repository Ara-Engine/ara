namespace Ara.Editor;

enum Tool { Select, Move, Turn, Scale, Points }

/// <summary>Handles that move, turn and scale the selection, drawn flat over the picture so they are always crisp and reachable.</summary>
static class Gizmo
{
    enum Part { None, X, Y, Z, YZ, ZX, XY, All }
    static Part hot, held;
    static History.Place[] before = []; static (Node node, Vector3 at, Quaternion turn, Vector3 scale)[] start = [];
    static Vector3 pivot, grab; static float grabAngle, turned; static Quaternion frame; static float amount; static Vector2 mouse;
    const float Reach = 88;
    static readonly Color[] colors = [Skin.X, Skin.Y, Skin.Z];

    public static Vector3 Round(Vector3 v, float step) => step <= 0 ? v : new(MathF.Round(v.X / step) * step, MathF.Round(v.Y / step) * step, MathF.Round(v.Z / step) * step);
    static List<Node> Tops => [.. Studio.Selected.Where(n => n.Alive && !Studio.Selected.Any(p => p != n && Under(n, p)))];
    static bool Under(Node n, Node p) { for (var x = n.Parent; x != null; x = x.Parent) if (x == p) return true; return false; }
    public static Spline? Line => Studio.Selected.Count == 1 ? Studio.Selected[0].Get<Spline>() : null;

    public static void Show() { if (held == Part.None) { hot = Part.None; Go(false); } }
    /// <summary>Draw the handles and follow the mouse. True while they use it.</summary>
    public static bool Work() => Go(true);
    static bool Go(bool active)
    {
        if (Studio.Tool == Tool.Points && Line != null) return Points(active);
        var tops = Tops;
        if (tops.Count == 0 || Studio.Tool is Tool.Select or Tool.Points) { held = hot = Part.None; return false; }
        var main = tops[^1];
        if (held == Part.None)
        {
            pivot = main.Position;
            frame = Studio.State.Local || Studio.Tool == Tool.Scale ? main.Rotation : Quaternion.Identity;
        }
        var at = held == Part.None || Studio.Tool != Tool.Move ? main.Position : start[^1].at + grabDelta;
        var spot = Stage.Spot(at);
        if (spot.Z < .02f) return false;
        if (active && held == Part.None) hot = Ui.Over(Stage.View) ? Hit(at) : Part.None;
        if (active && hot != Part.None && held == Part.None && Input.Pressed(Key.Mouse1)) Grab(tops, at);
        if (held != Part.None) { Drag(); if (Input.Released(Key.Mouse1) || !Input.Down(Key.Mouse1)) Finish(); else if (Input.Pressed(Key.Escape)) { foreach (var b in before) b.Put(); held = Part.None; } }
        Draw(held == Part.None ? at : main.Position);
        return hot != Part.None || held != Part.None;
    }
    static Vector3 grabDelta;
    static Vector3 Axis(int i) => Vector3.Transform(i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ, frame);
    static Color Tint(Part p) { bool lit = held == p || held == Part.None && hot == p; return lit ? "#ffd27a" : p switch { Part.X or Part.YZ => Skin.X, Part.Y or Part.ZX => Skin.Y, Part.Z or Part.XY => Skin.Z, _ => Skin.Text }; }

    static float ToSegment(Vector2 p, Vector2 a, Vector2 b) { var d = b - a; float t = Maths.Clamp01(Vector2.Dot(p - a, d) / MathF.Max(1e-4f, d.LengthSquared())); return (p - a - d * t).Length(); }
    static bool Ray(Vector3 origin, Vector3 normal, out Vector3 at)
    {
        var (o, d) = Stage.Pointer(); float k = Vector3.Dot(d, normal); at = default;
        if (MathF.Abs(k) < 1e-4f) return false;
        float t = Vector3.Dot(origin - o, normal) / k; at = o + d * t;
        return t > 0 && t < 1e5f;
    }
    /// <summary>Where along an axis the pointer is.</summary>
    static float Along(Vector3 origin, Vector3 axis)
    {
        var (o, d) = Stage.Pointer(); var w = o - origin; float b = Vector3.Dot(d, axis), e = Vector3.Dot(d, w), f = Vector3.Dot(axis, w), k = 1 - b * b;
        return k < 1e-5f ? 0 : (f - b * e) / k;
    }
    static Part Hit(Vector3 at)
    {
        var m = Ui.Mouse; float k = Stage.Length(at, Reach); var c = Stage.Spot2(at);
        if (Studio.Tool == Tool.Turn)
        {
            Part best = Part.None; float least = 7; var eye = Camera.Eye.at;
            for (int i = 0; i < 3; ++i)
            {
                var (u, v) = (Axis((i + 1) % 3), Axis((i + 2) % 3)); Vector2? last = null;
                for (int s = 0; s <= 48; ++s)
                {
                    float a = s * MathF.Tau / 48; var p = at + (u * MathF.Cos(a) + v * MathF.Sin(a)) * k;
                    if (Vector3.Dot(p - at, eye - at) < -k * k * .02f) { last = null; continue; }
                    var q = Stage.Spot2(p); if (last is { } l) { float d = ToSegment(m, l, q); if (d < least) { least = d; best = Part.X + i; } } last = q;
                }
            }
            if (best == Part.None && MathF.Abs((m - c).Length() - Reach * 1.18f) < 6) best = Part.All;
            return best;
        }
        if ((m - c).Length() < 9) return Part.All;
        if (Studio.Tool == Tool.Move)
            for (int i = 0; i < 3; ++i)
            {
                var (u, v) = (Axis((i + 1) % 3), Axis((i + 2) % 3));
                if (MathF.Abs(Vector3.Dot(Axis(i), (Camera.Eye.at - at).Unit())) < .12f || !Ray(at, Axis(i), out var p)) continue;
                float a = Vector3.Dot(p - at, u) / k, b = Vector3.Dot(p - at, v) / k;
                if (a is > .22f and < .46f && b is > .22f and < .46f) return Part.YZ + i;
            }
        float near = 8; var part = Part.None;
        for (int i = 0; i < 3; ++i) { float d = ToSegment(m, Vector2.Lerp(c, Stage.Spot2(at + Axis(i) * k), .14f), Stage.Spot2(at + Axis(i) * k * 1.12f)); if (d < near) { near = d; part = Part.X + i; } }
        return part;
    }
    static Vector3 Normal => held switch { Part.X or Part.YZ => Axis(0), Part.Y or Part.ZX => Axis(1), Part.Z or Part.XY => Axis(2), _ => Vector3.Transform(Vector3.UnitZ, Camera.Eye.turn) };
    static void Grab(List<Node> tops, Vector3 at)
    {
        held = hot; pivot = at; mouse = Ui.Mouse; turned = amount = 0; grabDelta = default;
        before = [.. tops.Select(History.Place.Of)];
        start = [.. tops.Select(n => (n, n.Position, n.Rotation, n.LocalScale))];
        if (Studio.Tool == Tool.Turn) grabAngle = Angle();
        else if (held is Part.X or Part.Y or Part.Z) grab = Axis(held - Part.X) * Along(at, Axis(held - Part.X));
        else if (Ray(at, Normal, out var p)) grab = p - at;
    }
    static float Angle()
    {
        if (held != Part.All && MathF.Abs(Vector3.Dot(Normal, (Camera.Eye.at - pivot).Unit())) > .15f && Ray(pivot, Normal, out var p))
        {
            int i = held - Part.X; var v = p - pivot;
            return MathF.Atan2(Vector3.Dot(v, Axis((i + 2) % 3)), Vector3.Dot(v, Axis((i + 1) % 3)));
        }
        // Seen from the side: turn with the motion across the ring instead
        var c = Stage.Spot2(pivot); var d = Ui.Mouse - c;
        if (held == Part.All) return -MathF.Atan2(d.Y, d.X);
        var axis = (Stage.Spot2(pivot + Normal * Stage.Length(pivot, 50)) - c); axis = axis.Length() > 1 ? Vector2.Normalize(axis) : Vector2.UnitY;
        return Vector2.Dot(Ui.Mouse - mouse, new Vector2(-axis.Y, axis.X)) / Reach;
    }
    static void Drag()
    {
        bool snap = Studio.Snapping; var s = Studio.State;
        switch (Studio.Tool)
        {
            case Tool.Move:
                Vector3 delta;
                if (held is Part.X or Part.Y or Part.Z) { var axis = Axis(held - Part.X); delta = axis * Along(pivot, axis) - grab; }
                else if (Ray(pivot, Normal, out var p)) delta = p - pivot - grab; else return;
                if (snap)
                {
                    // World axes land on the grid itself, local ones move in steps.
                    if (s.Local) { var local = Vector3.Transform(delta, Quaternion.Conjugate(frame)); delta = Vector3.Transform(Round(local, s.MoveStep), frame); }
                    else
                    {
                        var to = pivot + delta; var r = Round(to, s.MoveStep);
                        bool X = held is Part.X or Part.XY or Part.ZX or Part.All, Y = held is Part.Y or Part.XY or Part.YZ or Part.All, Z = held is Part.Z or Part.YZ or Part.ZX or Part.All;
                        delta = new((X ? r.X : pivot.X) - pivot.X, (Y ? r.Y : pivot.Y) - pivot.Y, (Z ? r.Z : pivot.Z) - pivot.Z);
                    }
                }
                grabDelta = delta;
                foreach (var (n, at, _, _) in start) n.Position = at + delta;
                break;
            case Tool.Turn:
                float a = Angle(); turned += Maths.AngleDelta(grabAngle, a); grabAngle = a;
                amount = snap ? MathF.Round(turned / Maths.Degrees / s.TurnStep) * s.TurnStep * Maths.Degrees : turned;
                var about = Quaternion.CreateFromAxisAngle(held == Part.All ? -Normal : Normal, amount);
                foreach (var (n, at, turn, _) in start) { n.Position = pivot + Vector3.Transform(at - pivot, about); n.Rotation = Quaternion.Normalize(about * turn); }
                break;
            case Tool.Scale:
                float k = held == Part.All ? 1 + (Ui.Mouse.X - mouse.X - Ui.Mouse.Y + mouse.Y) / 160 : 1 + (Along(pivot, Axis(held - Part.X)) - Vector3.Dot(grab, Axis(held - Part.X))) / Stage.Length(pivot, Reach);
                amount = MathF.Max(.01f, snap ? MathF.Max(s.ScaleStep, MathF.Round(k / s.ScaleStep) * s.ScaleStep) : k);
                var by = held switch { Part.X => new Vector3(amount, 1, 1), Part.Y => new(1, amount, 1), Part.Z => new(1, 1, amount), _ => new(amount) };
                foreach (var (n, at, _, scale) in start) { n.LocalScale = scale * by; if (start.Length > 1 && held == Part.All) n.Position = pivot + (at - pivot) * amount; }
                break;
        }
    }
    static void Finish()
    {
        held = Part.None;
        History.Moved((Studio.Tool switch { Tool.Move => "move ", Tool.Turn => "rotate ", _ => "scale " }) + (start.Length == 1 ? start[0].node.Name : $"{start.Length} nodes"), before);
        History.EndGesture();
    }
    static void Draw(Vector3 at)
    {
        using var _ = Ui.Clip(Stage.View);
        float k = Stage.Length(at, Reach); var c = Stage.Spot2(at); var eye = (Camera.Eye.at - at).Unit();
        if (Studio.Tool == Tool.Turn)
        {
            if (held is Part.None or Part.All) Ui.Arc(c, Reach * 1.18f, 1.6f, 0, 360, Tint(Part.All).Fade(held == Part.All || hot == Part.All ? 1 : .45f));
            for (int i = 0; i < 3; ++i)
            {
                var part = Part.X + i; if (held != Part.None && held != part) continue;
                var (u, v) = (Axis((i + 1) % 3), Axis((i + 2) % 3)); Vector2? last = null; float lastFront = 0;
                for (int s = 0; s <= 64; ++s)
                {
                    float a = s * MathF.Tau / 64; var d = u * MathF.Cos(a) + v * MathF.Sin(a); float front = Vector3.Dot(d, eye);
                    var p = Stage.Spot2(at + d * k);
                    if (last is { } l) { bool near = MathF.Max(front, lastFront) > -.02f; if (near || held == part) Ui.Line(l, p, Tint(part).Fade(near ? 1 : .35f), hot == part || held == part ? 3 : 2.2f); }
                    last = p; lastFront = front;
                }
            }
            if (held != Part.None) Tag($"{amount / Maths.Degrees:0.#}°");
            return;
        }
        if (Studio.Tool == Tool.Move)
            for (int i = 0; i < 3; ++i)
            {
                var part = Part.YZ + i; if (held != Part.None && held != part || MathF.Abs(Vector3.Dot(Axis(i), eye)) < .12f) continue;
                var (u, v) = (Axis((i + 1) % 3) * k, Axis((i + 2) % 3) * k); var color = Tint(part);
                Vector2 P(float a, float b) => Stage.Spot2(at + u * a + v * b);
                var (p, q, r, s) = (P(.24f, .24f), P(.44f, .24f), P(.44f, .44f), P(.24f, .44f));
                for (int n = 1; n < 12; ++n) Ui.Line(Vector2.Lerp(p, s, n / 12f), Vector2.Lerp(q, r, n / 12f), color.Fade(hot == part || held == part ? .5f : .22f), 2.4f);
                Ui.Line(p, q, color, 1.4f); Ui.Line(q, r, color, 1.4f); Ui.Line(r, s, color, 1.4f); Ui.Line(s, p, color, 1.4f);
            }
        foreach (int i in Enumerable.Range(0, 3).OrderByDescending(i => Vector3.Dot(Axis(i), -eye)))
        {
            var part = Part.X + i; if (held != Part.None && held != part && held != Part.All) continue;
            var color = Tint(part); var tip = Stage.Spot2(at + Axis(i) * k * (Studio.Tool == Tool.Scale && held == part ? amount : 1)); var d = tip - c; float l = d.Length();
            float edge = Maths.Clamp01((l - 10) / 18); if (edge <= 0) continue; // pointing at the eye
            d /= l; color = color.Fade(edge);
            Ui.Line(c + d * 12, tip, color, hot == part || held == part ? 3.4f : 2.6f);
            if (Studio.Tool == Tool.Move) for (int n = 0; n < 14; ++n) Ui.Line(tip + d * n - new Vector2(-d.Y, d.X) * (6 - n * .43f), tip + d * n + new Vector2(-d.Y, d.X) * (6 - n * .43f), color, 1.6f);
            else Ui.Box(Rect.Around(tip, 11, 11), color, 2);
        }
        var ring = Tint(Part.All);
        if (Studio.Tool == Tool.Scale) Ui.Box(Rect.Around(c, 13, 13), ring, 3); else { Ui.Circle(c, 5, ring.Fade(.9f)); Ui.Arc(c, 9, 1.4f, 0, 360, ring.Fade(.7f)); }
        if (held == Part.None) return;
        if (Studio.Tool == Tool.Scale) Tag($"{amount:0.##}×");
        else
        {
            var g = held is Part.X or Part.Y or Part.Z ? $"{Vector3.Dot(grabDelta, Axis(held - Part.X)):0.##} m" : $"{grabDelta.X:0.##}, {grabDelta.Y:0.##}, {grabDelta.Z:0.##}";
            Ui.Line(Stage.Spot2(pivot), c, Color.White.Fade(.35f), 1); Tag(g);
        }
    }
    static void Tag(string text)
    {
        var at = Ui.Mouse + new Vector2(18, 14); float w = Ui.Measure(text, 13, Font.Medium) + 16; var r = new Rect(at.X, at.Y, w, 24);
        Ui.Layer = 1; Ui.Box(r, "#0b0c0ee6", 5); Ui.Text(text, r, 13, "#ffd27a", Align.Center, Font.Medium); Ui.Layer = 0;
    }

    // ---- points of a line
    static int point = -1; static bool dragging; static List<Vector3>? was;
    static readonly Property points = Property.Of(typeof(Spline)).First(p => p.Name == "Points");
    static bool Points(bool active)
    {
        var line = Line!; var node = line.Node; int over = -1;
        using var _ = Ui.Clip(Stage.View);
        if (point >= line.Points.Count) point = -1;
        for (int i = 0; i < line.Points.Count; ++i)
        {
            var s = Stage.Spot(node.ToWorld(line.Points[i])); if (s.Z < .05f) continue;
            var p = new Vector2(s.X, s.Y); bool here = active && !dragging && Ui.Over(Rect.Around(p, 20, 20)); if (here) over = i;
            Ui.Circle(p, i == point ? 7 : 5.5f, i == point ? "#ffd27a" : here ? Color.White : Skin.Warm); Ui.Circle(p, 3, Skin.Ground);
            Ui.Text(i.ToString(), p.X + 9, p.Y - 16, 11, Skin.Text);
        }
        void Commit(string what, List<Vector3> to) { History.Set(what, points, [History.Find(line)], to); line.Refresh(); }
        if (active && over >= 0 && Input.Pressed(Key.Mouse1)) { point = over; dragging = true; was = [.. line.Points]; }
        if (dragging)
        {
            bool up = Input.Down(Key.LeftShift); var now = node.ToWorld(line.Points[point]); var to = now;
            if (up) to = now + Vector3.UnitY * Along(now, Vector3.UnitY);
            else { var hit = Stage.Under(); if (hit.node != null && hit.node != node) to = hit.at; else if (Ray(now, Vector3.UnitY, out var flat)) to = flat; }
            if (Studio.Snapping) to = Round(to, Studio.State.MoveStep);
            if (Input.MouseDelta != default) { line.Points[point] = node.ToLocal(to); line.Refresh(); }
            if (!Input.Down(Key.Mouse1)) { dragging = false; var end = new List<Vector3>(line.Points); line.Points = was!; Commit("move a point", end); }
            return true;
        }
        if (active && over < 0 && Input.Down(Key.LeftCtrl) && Ui.Over(Stage.View) && Input.Pressed(Key.Mouse1))
        {
            // Between two points when close to the line, otherwise at the end
            var hit = Stage.Under(); var list = new List<Vector3>(line.Points); int at = list.Count; float least = 14;
            for (int i = 0; i + 1 < list.Count; ++i) { float d = ToSegment(Ui.Mouse, Stage.Spot2(node.ToWorld(list[i])), Stage.Spot2(node.ToWorld(list[i + 1]))); if (d < least) { least = d; at = i + 1; } }
            list.Insert(at, node.ToLocal(hit.at)); point = at; Commit("add a point", list);
            return true;
        }
        if (point >= 0 && !Ui.Editing && Input.Pressed(Key.Delete)) { var list = new List<Vector3>(line.Points); list.RemoveAt(point); point = -1; Commit("remove a point", list); return true; }
        return over >= 0;
    }
    public static bool HasPoint => Studio.Tool == Tool.Points && Line != null && point >= 0;
}

/// <summary>Shapes and paints the terrain with the mouse. Tools that dig into the depth are in Digger.</summary>
static class Brush
{
    public static bool Active { get => on && Studio.HasGround; set => on = value; }
    static bool on, working;
    static int mode; static float tall = 128, size = 12, strength = .5f; static object? was; static float level;
    static readonly (string name, string icon)[] modes = [("Raise", "chevrons-up"), ("Lower", "chevrons-down"), ("Smooth", "waves"), ("Flatten", "minus"), ("Path", "footprints"), ("Rock", "mountain"), ("Clean", "eraser")];
    public static bool Panel(Rect r)
    {
        // The first row shapes the heights of a landscape, the second one goes into the depth of any ground
        bool land = Terrain.Main != null; if (!land && mode < modes.Length) mode = modes.Length;
        var b = new Rect(r.X + 10, r.Y + 52, 198, tall + 16);
        Skin.Glass(b);
        bool over = Ui.Over(b); var i = b.Shrink(8); float top = i.Y;
        if (land) { var row = i.CutTop(26, 2); for (int m = 0; m < modes.Length; ++m) if (Skin.Tool(row.CutLeft(25, .8f), modes[m].icon, modes[m].name, mode == m)) mode = m; }
        var deep = i.CutTop(26, 6); for (int m = 0; m < Digger.Modes.Length; ++m) if (Skin.Tool(deep.CutLeft(25, .8f), Digger.Modes[m].icon, Digger.Modes[m].name, mode == modes.Length + m)) mode = modes.Length + m;
        if (mode >= modes.Length) { Ui.Slider(i.CutTop(40, 2), "Strength", ref strength, .02f, 1, "0%"); tall = i.Y - top + Digger.Panel(i, mode - modes.Length); return over; }
        tall = i.Y - top + 82;
        Ui.Slider(i.CutTop(40, 2), "Size", ref size, 1, 80, "0.# m"); Ui.Slider(i.CutTop(40), "Strength", ref strength, .02f, 1, "0%");
        return over;
    }
    public static void Work()
    {
        if (mode >= modes.Length) { Digger.Work(mode - modes.Length, strength); return; }
        var land = Terrain.Main!; var hit = Stage.Under();
        if (Input.Down(Key.LeftCtrl) && Input.Wheel.Y != 0) size = Math.Clamp(size * MathF.Pow(1.12f, Input.Wheel.Y), 1, 80);
        if (!land.Covers(hit.at.X, hit.at.Z)) return;
        var ring = new Vector3[49]; for (int i = 0; i < 49; ++i) { float a = i * MathF.Tau / 48; ring[i] = land.On(hit.at.X + MathF.Cos(a) * size, hit.at.Z + MathF.Sin(a) * size, .1f); }
        Sketch.Path(ring, Skin.Warm, false, 2);
        if (Input.Pressed(Key.Mouse1) && !Input.Down(Key.LeftAlt)) { working = true; was = land.Keep(); level = hit.at.Y; }
        if (!working) return;
        float k = strength * App.FrameStep;
        switch (mode)
        {
            case 0: land.Raise(hit.at, size, k * (2 + size * .3f)); break;
            case 1: land.Raise(hit.at, size, -k * (2 + size * .3f)); break;
            case 2: land.Smooth(hit.at, size, Maths.Clamp01(k * 12)); break;
            case 3: land.Flatten(hit.at with { Y = level }, size, Maths.Clamp01(k * 10)); break;
            case 4: land.Paint(hit.at, size, new(1, 0, 0), Maths.Clamp01(k * 8)); break;
            case 5: land.Paint(hit.at, size, new(0, 0, 1), Maths.Clamp01(k * 8)); break;
            case 6: land.Paint(hit.at, size, new(0, 0, 0), Maths.Clamp01(k * 8)); break;
        }
        if (Input.Down(Key.Mouse1)) return;
        working = false;
        var (before, after) = (was!, land.Keep()); var find = History.Find(land);
        History.Add(modes[mode].name.ToLowerInvariant() + " the terrain", () => (find() as Terrain)?.Return(before), () => (find() as Terrain)?.Return(after));
    }
}
