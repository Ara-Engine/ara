using System.Text.Json;
using System.Text.RegularExpressions;
namespace Ara;

/// <summary>
/// "ara check": plays some seconds, then goes through everything that is there like somebody who looks for mistakes. Each finding says what, where, and how to see it.
/// Faults are certain. The others are what usually is a mistake, such as a crate that hangs in the air, and sometimes is meant.
/// </summary>
static unsafe class Inspection
{
    internal sealed record Finding(bool Fault, string Text, Vector3? At = null, float Size = 1, Vector3 From = default, Node? Node = null) { public string? Eye; }
    static readonly List<Finding> found = [];
    static void Say(bool fault, string text, Vector3? at = null, float size = 1, Vector3 from = default, Node? node = null) => found.Add(new(fault, text, at, size, from, node));

    /// <summary>Something that is drawn: a node with its mesh, or a part of a model.</summary>
    sealed record Piece(Node Node, Mesh Mesh, Matrix4x4 Matrix, ulong Look, string Part, bool Solid) { public Bounds Box = Mesh.Bounds.Moved(Matrix); public bool Moved; }

    internal static int Run(string? picture, float at)
    {
        App.Until(MathF.Max(0, at - 1.5f)); App.Weigh(); App.Until(MathF.Max(0, at - .5f)); var before = Now(); App.Until(at); var cost = App.Weighed(); var texts = Look(before);
        var order = found.OrderByDescending(f => f.Fault).ThenByDescending(f => f.At != null).ToList(); int faults = order.Count(f => f.Fault);
        foreach (var f in order) if (f.At != null) f.Eye = Stand(f);
        Log.Info(order.Count == 0 ? $"{App.Title} at {Time.Now:0.#} s: nothing looks wrong in {count} things" : $"{App.Title} at {Time.Now:0.#} s: {Some(faults, "fault")}, and {Some(order.Count - faults, "more thing")} that may be meant");
        for (int i = 0; i < order.Count; ++i) { if (i == 0 && faults > 0) Log.Info("Faults"); if (i == faults) Log.Info("Look at"); Log.Info($"  {i + 1}  {order[i].Text}{(order[i].Eye is { } eye ? $"   --eye {eye}" : "")}"); }
        var parts = string.Join(", ", cost.Parts.Take(6).Select(p => FormattableString.Invariant($"{p.Name} {p.Ms:0.0#}"))); string all = FormattableString.Invariant($"{cost.Tick:0.0} ms of the processor, the longest {cost.Longest:0.0}{(cost.Longest > 5 && cost.Longest > cost.Tick * 2 ? $" at {cost.At:0.##} s, mostly {cost.Of}" : "")}");
        Log.Info($"Speed: a tick takes {all}, of the 16.7 it has.{(parts != "" ? $" What takes most, frames included: {parts}." : "")} {FormattableString.Invariant($"A picture takes {App.Stats.Gpu:0.0} ms of {App.Adapter}, {App.Width} × {App.Height}, {World.Picture.Quality}")}{(cost.Tick > 8 ? ". The ticks are too slow for smaller computers" : "")}");
        if (picture != null && !Show(order, texts, picture)) return 1; return faults == 0 ? 0 : 1;
    }
    internal static Dictionary<Node, Matrix4x4> Now() => World.Everything().ToDictionary(n => n, n => n.Matrix);
    internal static IEnumerable<(bool fault, string text)> Findings => found.Select(f => (f.Fault, f.Text));
    /// <summary>Go through everything. Whatever moved since before is allowed to be in the air. Returns where on the screen texts are wrong.</summary>
    internal static List<Vector4> Look(Dictionary<Node, Matrix4x4> before)
    {
        found.Clear(); var pieces = Pieces(); count = pieces.Count; foreach (var p in pieces) p.Moved = !before.TryGetValue(p.Node, out var then) || Far(then, p.Node.Matrix) > .004f;
        Seen(); Places(pieces); Twice(pieces); Flicker(pieces); Standing(pieces); Stiff(); Falling(); Solid(pieces); Files(); var texts = Words(); var said = new HashSet<string>(); int k = 0;
        foreach (var l in Log.lines.ToArray()) if (l.Level is "error" or "warning" && said.Add(l.Text) && ++k <= 30) if (l.Text.StartsWith("Missing asset: ") && found.FindIndex(f => f.Text.Contains($" names {l.Text[15..]},")) is >= 0 and var i) found[i] = found[i] with { Fault = true }; else Say(l.Level == "error", l.Text.Split('\n')[0]); // what the game itself complained about, once each
        return texts;
    }
    /// <summary>The same for the editor, which has the interface to itself: only what stands in the scene and in the files.</summary>
    internal static List<Finding> Scene() { found.Clear(); var pieces = Pieces(); Places(pieces); Twice(pieces); Flicker(pieces); Standing(pieces); Stiff(); if (World.Playing) { Falling(); Solid(pieces); } Files(); return [.. found.OrderByDescending(f => f.Fault)]; }
    static int count;
    static string Some(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
    static string At(Vector3 p) => FormattableString.Invariant($"{p.X:0.#},{p.Y:0.#},{p.Z:0.#}");
    static float Far(in Matrix4x4 a, in Matrix4x4 b) => MathF.Max((a.Translation - b.Translation).Length(), new Vector3(a.M11 - b.M11, a.M22 - b.M22, a.M33 - b.M33).Length());
    /// <summary>The name of what somebody placed: things that a component made belong to it.</summary>
    static string Name(Node n) { while (n.Helper && n.Parent != null) n = n.Parent; return n.Path; }

    static List<Piece> Pieces()
    {
        var all = new List<Piece>();
        foreach (var n in World.Everything())
        {
            if (!n.ActiveInWorld) continue;
            if (n.Get<MeshView>() is { Mesh: { } m, Enabled: true, Sky: false, Foreground: false, Fade: < 1 } v) all.Add(new(n, m, n.Matrix, v.Material?.Id ?? m.MainMaterial?.Id ?? m.Id, "", v.Shadows));
            if (n.Get<ModelView>() is { Model: { } model, Enabled: true, Foreground: false, OnlyShadow: false, Fade: < 1 } w) foreach (var p in model.Parts) if (p.Mesh != null) all.Add(new(n, p.Mesh, (p.Skinned ? Matrix4x4.Identity : p.Matrix) * n.Matrix, p.Mesh.Id, p.Name, w.Shadows));
        }
        return all;
    }

    // ---- the picture as a whole
    static void Seen()
    {
        if (Camera.Main == null && World.All<FlatCamera>().FirstOrDefault() == null) Say(true, "There is no Camera, so nobody sees the world. World.Camera(at, lookAt), or a rig such as ThirdPerson");
        App.Still(); var p = App.Pixels(out int w, out int h); if (w == 0) return; var many = new Dictionary<uint, int>(); long dark = 0, burnt = 0, n = 0;
        for (int y = 0; y < h; y += 3) for (int x = 0; x < w; x += 3) { uint c = p[y * w + x]; int r = (int)(c & 255), g = (int)(c >> 8 & 255), b = (int)(c >> 16 & 255); ++n; if (r + g + b < 18) ++dark; if (r > 252 && g > 252 && b > 252) ++burnt; uint key = c & 0xf8f8f8; many[key] = many.GetValueOrDefault(key) + 1; }
        if (dark > n * .97) Say(true, "The picture is black. Is there a light, and does the camera look at something?"); else if (many.Values.Max() > n * .97) Say(true, "The picture has one colour only. The camera may be inside something, or look away");
        else { if (dark > n * .7) Say(false, $"{100 * dark / n} % of the picture is black"); if (burnt > n * .15) Say(false, $"{100 * burnt / n} % of the picture is burnt out to white. Picture.Exposure, the power of lamps, or the sun"); }
        if (App.Flaws(out var where) is > 0 and var bad) Say(true, $"{bad} undefined pixels in the picture, the first at {where.X:0}, {where.Y:0}. A shader divides by zero or takes the root of a negative number");
    }

    // ---- places that cannot be meant
    static void Places(List<Piece> pieces)
    {
        foreach (var n in World.Everything())
        {
            var m = n.Matrix; float sum = m.M11 + m.M12 + m.M13 + m.M21 + m.M22 + m.M23 + m.M31 + m.M32 + m.M33 + m.M41 + m.M42 + m.M43;
            if (!float.IsFinite(sum)) { if (n.Parent == null || float.IsFinite(n.Parent.Matrix.M41)) Say(true, $"{Name(n)} has no place: its position, rotation or scale is not a number"); }
            else if (n.LocalScale.X == 0 || n.LocalScale.Y == 0 || n.LocalScale.Z == 0) { if (pieces.Any(p => p.Node == n)) Say(false, $"{Name(n)} has a scale of zero, so nobody sees it", n.Position, node: n); }
            else if (m.Translation.Length() > 30000 && pieces.Any(p => p.Node == n)) Say(false, $"{Name(n)} is {m.Translation.Length() / 1000:0} km from the origin, where movement gets coarse. Keep what one comes near to within 10 km");
        }
        pieces.RemoveAll(p => !float.IsFinite(p.Box.Min.X + p.Box.Max.X + p.Box.Min.Y + p.Box.Max.Y + p.Box.Min.Z + p.Box.Max.Z));
        if (Terrain.Main is not { } land) return;
        foreach (var group in pieces.Where(p => !p.Moved && p.Node.Above<Terrain>() == null).GroupBy(p => p.Node))
        {
            // What stands in a cave or in a pit is where it belongs
            var box = Around(group); if (!Corners(box).All(c => land.Covers(c.X, c.Z) && box.Max.Y < land.Height(c.X, c.Z) - .02f) || !Corners(box).Append(box.Center).All(land.Solid)) continue;
            Say(false, $"{Name(group.Key)} is wholly under the ground, {land.Height(box.Center.X, box.Center.Z) - box.Max.Y:0.0} m deep. land.Height(x, z) says how high the ground is", box.Center with { Y = land.Height(box.Center.X, box.Center.Z) }, box.Radius, Vector3.UnitY, group.Key);
        }
    }
    static Bounds Around(IEnumerable<Piece> some) => Around(some.Select(p => p.Box));
    static Bounds Around(IEnumerable<Bounds> some) => some.Aggregate((a, b) => a.With(b));
    static Vector3[] Corners(Bounds b) => [b.Center with { Y = b.Min.Y }, b.Min, b.Min with { X = b.Max.X }, b.Min with { Z = b.Max.Z }, b.Max with { Y = b.Min.Y }];

    // ---- the same thing in the same place
    static void Twice(List<Piece> pieces)
    {
        static (int, int, int, int, int, int) Key(Matrix4x4 m) { static int R(float v) => (int)MathF.Round(v * 200); return (R(m.M41), R(m.M42), R(m.M43), R(m.M11 + m.M12 * 3), R(m.M22 + m.M23 * 3), R(m.M33 + m.M31 * 3)); }
        int n = 0; foreach (var g in pieces.Where(p => p.Box.Radius > .01f).GroupBy(p => (p.Mesh.Source ?? p.Mesh.Id.ToString(), p.Part, Key(p.Matrix))).Where(g => g.Select(p => p.Node).Distinct().Count() > 1).GroupBy(g => string.Join('|', g.Select(p => p.Node.Id))).Select(g => g.First()))
            if (++n <= 12) Say(true, $"{string.Join(" and ", g.Select(p => Name(p.Node)).Distinct().Take(3))}: the same thing {g.Count()} times in one place, at {At(g.First().Matrix.Translation)}", g.First().Box.Center, g.First().Box.Radius, node: g.Last().Node);
        if (n > 12) Say(true, $"{n - 12} more things are twice in one place");
    }

    // ---- surfaces that lie in each other, which flickers when the camera moves
    readonly record struct Flat3(Vector3 A, Vector3 B, Vector3 C, int Piece);
    static void Flicker(List<Piece> pieces)
    {
        var planes = new Dictionary<(int, int, int, int), List<Flat3>>(); var read = new Dictionary<ulong, (Vector3[] p, uint[] x)>(); long budget = 3_000_000;
        for (int i = 0; i < pieces.Count; ++i)
        {
            var q = pieces[i]; if (q.Moved || q.Box.Radius is < .1f or > 400) continue;
            if (!read.TryGetValue(q.Mesh.Id, out var t)) { var (p, _, _, x) = q.Mesh.Read(); read[q.Mesh.Id] = t = (p, x); }
            if (t.x.Length > 60000 || (budget -= t.x.Length / 3) < 0) continue; // scans and figures are never flat
            float turned = q.Matrix.GetDeterminant() < 0 ? -1 : 1; // triangles go clockwise as seen from outside
            for (int k = 0; k + 2 < t.x.Length; k += 3)
            {
                var a = Vector3.Transform(t.p[t.x[k]], q.Matrix); var b = Vector3.Transform(t.p[t.x[k + 1]], q.Matrix); var c = Vector3.Transform(t.p[t.x[k + 2]], q.Matrix); var cross = Vector3.Cross(c - a, b - a) * turned; float area = cross.Length() / 2; if (!(area > .01f)) continue;
                var n = cross / (area * 2); float d = Vector3.Dot(n, a); var key = ((int)MathF.Round(n.X * 250), (int)MathF.Round(n.Y * 250), (int)MathF.Round(n.Z * 250), (int)MathF.Round(d / .002f));
                if (!planes.TryGetValue(key, out var l)) planes[key] = l = []; l.Add(new(a, b, c, i));
            }
        }
        var shared = new Dictionary<(int one, int other, (int, int, int, int) plane), (float area, Vector3 middle, Vector3 normal)>();
        foreach (var (key, own) in planes)
        {
            Pair(own, own); if (planes.TryGetValue(key with { Item4 = key.Item4 + 1 }, out var next)) Pair(own, next);
            void Pair(List<Flat3> one, List<Flat3> other)
            {
                if ((long)one.Count * other.Count > 4_000_000) return; var n = Vector3.Normalize(new Vector3(key.Item1, key.Item2, key.Item3)); var u = Vector3.Normalize(Vector3.Cross(n, MathF.Abs(n.Y) < .9f ? Vector3.UnitY : Vector3.UnitX)); var v = Vector3.Cross(n, u);
                Vector2 F(Vector3 p) => new(Vector3.Dot(p, u), Vector3.Dot(p, v));
                for (int i = 0; i < one.Count; ++i) for (int j = one == other ? i + 1 : 0; j < other.Count; ++j)
                {
                    var (s, t) = (one[i], other[j]); if (s.Piece == t.Piece || pieces[s.Piece].Look == pieces[t.Piece].Look || pieces[s.Piece].Node == pieces[t.Piece].Node || !Touch(pieces[s.Piece].Box, pieces[t.Piece].Box, .003f)) continue;
                    if (MathF.Abs(Vector3.Dot(n, s.A - t.A)) > .0012f) continue; var (area, at) = Overlap([F(s.A), F(s.B), F(s.C)], [F(t.A), F(t.B), F(t.C)]); if (area < .004f) continue;
                    var pair = (Math.Min(s.Piece, t.Piece), Math.Max(s.Piece, t.Piece), key); var was = shared.GetValueOrDefault(pair); var where = u * at.X + v * at.Y + n * Vector3.Dot(n, s.A); shared[pair] = (was.area + area, was.area == 0 ? where : Vector3.Lerp(was.middle, where, area / (was.area + area)), n);
                }
            }
        }
        int told = 0; foreach (var g in shared.Where(s => s.Value.area > .03f && Visible(s.Value.middle, s.Value.normal)).OrderByDescending(s => s.Value.area).GroupBy(s => (Name(pieces[s.Key.one].Node), Name(pieces[s.Key.other].Node))))
        {
            var (pair, (area, middle, normal)) = g.First(); if (++told > 12) continue;
            Say(true, $"{g.Key.Item1} and {g.Key.Item2} have surfaces in one plane, {(area < .1f ? $"{area * 10000:0} cm²" : $"{area:0.0} m²")} at {At(middle)}: they will flicker. Move one by a centimetre, or let one end inside the other", middle, Math.Clamp(MathF.Sqrt(area), .4f, 4), normal, pieces[pair.one].Node);
        }
        if (told > 12) Say(true, $"{told - 12} more pairs of things have surfaces in one plane");
    }
    static bool Touch(in Bounds a, in Bounds b, float near) => a.Min.X <= b.Max.X + near && b.Min.X <= a.Max.X + near && a.Min.Y <= b.Max.Y + near && b.Min.Y <= a.Max.Y + near && a.Min.Z <= b.Max.Z + near && b.Min.Z <= a.Max.Z + near;
    /// <summary>Somebody can stand in front of this surface and see it.</summary>
    static bool Visible(Vector3 at, Vector3 normal) { if (Terrain.Main is { } l && l.Covers(at.X, at.Z) && at.Y < l.Height(at.X, at.Z)) return false; Vector3 p, n; float t; return Native.ara_pick(at + normal * .3f, -normal, .32f, &p, &n, &t) != 0 && t > .29f && Native.ara_pick(at + normal * .004f, normal, .25f, &p, &n, &t) == 0; }
    static (float area, Vector2 middle) Overlap(Span<Vector2> a, Span<Vector2> b)
    {
        static float Cross(Vector2 p, Vector2 q) => p.X * q.Y - p.Y * q.X; if (Cross(b[1] - b[0], b[2] - b[0]) < 0) (b[1], b[2]) = (b[2], b[1]);
        Span<Vector2> now = stackalloc Vector2[12], next = stackalloc Vector2[12]; a.CopyTo(now); int n = 3;
        for (int e = 0; e < 3 && n > 0; ++e)
        {
            var from = b[e]; var along = b[(e + 1) % 3] - from; int m = 0;
            for (int i = 0; i < n; ++i) { var p = now[i]; var q = now[(i + 1) % n]; float dp = Cross(along, p - from), dq = Cross(along, q - from); if (dp >= 0) next[m++] = p; if (dp > 0 != dq > 0 && dp != dq) next[m++] = p + (q - p) * (dp / (dp - dq)); }
            next[..m].CopyTo(now); n = m;
        }
        float area = 0; Vector2 middle = default; for (int i = 0; i < n; ++i) { area += Cross(now[i], now[(i + 1) % n]) / 2; middle += now[i]; } return (MathF.Abs(area), n > 0 ? middle / n : default);
    }

    // ---- people as they were modelled
    static void Stiff()
    {
        foreach (var g in World.All<ModelView>().Where(v => v.Enabled && v.Model is { Human: true } && v.Node.ActiveInWorld && !v.Node.Components.Any(c => c is Animator or Ragdoll)).GroupBy(v => v.Model!.Source).Take(6))
            Say(false, $"{Name(g.First().Node)}{(g.Count() > 1 ? $" and {Some(g.Count() - 1, "other")}" : "")} at {At(g.First().Node.Position)} {(g.Count() > 1 ? "stand" : "stands")} with straight arms, the way it was modelled. node.Add<Animator>() makes it stand like a person", g.First().Node.Position, 1.5f, node: g.First().Node);
    }

    // ---- things in the air
    static bool Flies(Node n) => n.Above<Character>() != null || n.Above<Vehicle>() != null || n.Above<Flyer>() != null || n.Above<Floats>() != null || n.Above<Attached>() != null || n.Above<Camera>() != null || n.Above<Joint>() != null || n.Above<Screen>() != null || n.Above<Jet>() != null || n.Above<Spline>() != null || n.Above<Lake>() != null;
    static void Standing(List<Piece> pieces)
    {
        var things = pieces.GroupBy(p => p.Node).Select(g => (node: g.Key, box: Around(g), moved: g.Any(p => p.Moved || !p.Solid))).Where(t => t.box.Radius < 5000).ToList(); int n = things.Count; if (n > 30000) return;
        var top = new int[n]; for (int i = 0; i < n; ++i) top[i] = i; int Top(int i) { while (top[i] != i) i = top[i] = top[top[i]]; return i; }
        var order = Enumerable.Range(0, n).OrderBy(i => things[i].box.Min.X).ToArray(); var live = new List<int>(); // sweep along X, so that not everything is compared with everything
        foreach (int i in order) { live.RemoveAll(k => things[k].box.Max.X < things[i].box.Min.X - .03f); foreach (int k in live) if (Touch(things[i].box, things[k].box, .03f)) top[Top(i)] = Top(k); live.Add(i); }
        int told = 0; var land = Terrain.Main;
        foreach (var group in Enumerable.Range(0, n).GroupBy(Top))
        {
            var low = group.MinBy(i => things[i].box.Min.Y); var t = things[low]; if (group.Any(i => things[i].moved || Flies(things[i].node)) || t.box.Radius < .03f) continue;
            float gap = float.MaxValue; string over = ""; Vector3 p, normal; float d;
            foreach (int i in group) foreach (var c in Corners(things[i].box)) if (land != null && land.Covers(c.X, c.Z) && c.Y - land.Height(c.X, c.Z) < .04f) { gap = 0; break; }
            if (gap > 0) foreach (var c in Corners(t.box)) { var from = Vector3.Lerp(c, t.box.Center with { Y = c.Y }, .15f) - Vector3.UnitY * .001f; var hit = Native.ara_pick(from, -Vector3.UnitY, 6, &p, &normal, &d); if (hit != 0 && d < gap) { gap = d; over = (MeshView.Of(hit)?.Node ?? ModelView.Of(hit)?.Node) is { } under ? Name(under) : land != null ? "the ground" : "what is below"; } }
            if (gap is < .04f or > 6 || Wet(t.box.Center with { Y = t.box.Min.Y })) continue; var roof = Around(group.Select(i => things[i].box)); if (Native.ara_pick(roof.Center with { Y = roof.Max.Y + .001f }, Vector3.UnitY, .4f, &p, &normal, &d) is not 0 and var above && (MeshView.Of(above)?.Node ?? ModelView.Of(above)?.Node) is var u && (u == null || Editor.Stage.Extent(u) is { } wide && wide.Radius > roof.Radius * 2)) continue; // a lamp under a ceiling
            int others = group.Count() - 1;
            if (++told <= 12) Say(false, $"{Name(t.node)}{(others > 0 ? $", with {Some(others, "thing")} on it," : "")} hangs {(gap < .995f ? $"{gap * 100:0} cm" : $"{gap:0.0} m")} above {over}, at {At(t.box.Center)}", t.box.Center, t.box.Radius, node: t.node);
        }
        if (told > 12) Say(false, $"{told - 12} more things hang in the air");
        if (land == null) return; var slopes = new List<(string name, float gap, Vector3 at, float size, Vector3 from, Node node)>();
        foreach (var g in pieces.Where(p => !p.Moved && p.Solid).GroupBy(p => p.Node))
        {
            var box = Around(g); if (box.Size.X < 1 || box.Size.Z < 1 || box.Size.X > 80 || box.Size.Z > 80 || Flies(g.Key) || g.Key.Has<Terrain>(out _) || !Corners(box).All(c => land.Covers(c.X, c.Z))) continue;
            float least = float.MaxValue, most = 0; Vector3 worst = default; // the points it stands on
            foreach (var p in g)
            {
                if (p.Box.Min.Y > box.Min.Y + .1f) continue; var points = p.Mesh.Read().positions; int step = Math.Max(1, points.Length / 400);
                for (int i = 0; i < points.Length; i += step) { var v = Vector3.Transform(points[i], p.Matrix); if (v.Y > box.Min.Y + .06f) continue; float gap = v.Y - land.Height(v.X, v.Z); least = MathF.Min(least, gap); if (gap > most) { most = gap; worst = v; } }
            }
            Vector3 q, m; float d; if (least > .05f || most < .3f || most > 3 || Wet(worst) || Native.ara_pick(worst - Vector3.UnitY * .01f, -Vector3.UnitY, most, &q, &m, &d) != 0 && d < most - .1f) continue;
            slopes.Add((Name(g.Key), most, worst, MathF.Max(1, box.Radius), (worst - box.Center).Flat(), g.Key));
        }
        foreach (var g in slopes.OrderByDescending(s => s.gap).GroupBy(s => s.name).Take(8))
            Say(false, $"One side of {g.Key} stands {g.First().gap:0.0} m above the ground, at {At(g.First().at)}{(g.Count() > 1 ? $", and so do {g.Count() - 1} others of that name" : "")}. Lower it, level the land with Terrain.Flatten, or give it a base", g.First().at, g.First().size, g.First().from, g.First().node);
    }
    /// <summary>Under water nobody sees what a thing stands on.</summary>
    static bool Wet(Vector3 at) => Water.Height(at.X, at.Z) > at.Y + .1f;
    static void Falling()
    {
        float ground = Terrain.Main is { } l ? l.Position.Y - 200 : -500; int n = 0; void Gone(Node node, float speed) { if ((speed < -35 || node.Position.Y < ground) && ++n <= 6) Say(true, $"{Name(node)} fell out of the world: it is at {At(node.Position)} and falls at {-speed:0} m/s. It started inside or beside the ground, or the ground has no Body", node: node); }
        foreach (var b in World.All<Body>()) if (b.Kind == BodyKind.Dynamic && b.Gravity > 0 && b.Node.Above<Flyer>() == null) Gone(b.Node, b.Velocity.Y); foreach (var c in World.All<Character>()) Gone(c.Node, c.Velocity.Y);
    }
    /// <summary>Large things that one walks through.</summary>
    static void Solid(List<Piece> pieces)
    {
        if (World.All<Character>().FirstOrDefault() is not { } who) return; var open = new List<(string name, Bounds box, Node node)>();
        foreach (var g in pieces.Where(p => !p.Moved).GroupBy(p => p.Node))
        {
            var box = Around(g); var s = box.Size; if (s.X < .6f || s.Z < .6f || s.Y < .8f || box.Radius > 60 || Flies(g.Key) || Vector3.Distance(box.Center, who.Position) > 60 || g.Key.Has<Terrain>(out _)) continue;
            float floor = Terrain.Main is { } l && l.Covers(box.Center.X, box.Center.Z) ? l.Height(box.Center.X, box.Center.Z) : who.Position.Y - 1; if (box.Min.Y > floor + 1.5f || box.Max.Y < floor + .5f) continue; // one can get at it
            bool near = false; foreach (var (x, z) in ((float, float)[])[(1, 0), (-1, 0), (0, 1), (0, -1)]) near |= Physics.Ray(new(box.Center.X + x * (s.X / 2 + .5f), floor + 1.2f, box.Center.Z + z * (s.Z / 2 + .5f)), -Vector3.UnitY, out _, 2.5f); if (!near) continue; // there is something to stand on beside it
            if (Physics.Overlap(Shape.Box(s * .96f), box.Center).Length == 0) open.Add((Name(g.Key), box, g.Key));
        }
        if (open.Count > 0) Say(false, $"One walks through {string.Join(", ", open.Select(o => o.name).Distinct().Take(8))}{(open.Count > 8 ? $" and {open.Count - 8} more" : "")}: no Body", open[0].box.Center, open[0].box.Radius, node: open[0].node);
    }

    // ---- files that are named and not there
    static void Files()
    {
        if (App.Shipped) return; var kinds = @"glb|gltf|png|jpg|jpeg|hdr|ogg|wav|mp3|mp4|scene|film|moves|anim|ttf|otf|aseprite|ase|tmx|tmj"; var told = new HashSet<string>();
        void Look(string file, string text, string pattern) { foreach (Match m in Regex.Matches(text, pattern)) { var path = m.Groups[1].Value; if (!Assets.Exists(path) && told.Add(path)) Say(file.EndsWith(".scene"), $"{Path.GetRelativePath(App.Root, file)}:{text.AsSpan(0, m.Index).Count('\n') + 1} names {path}, which is not in Assets"); } }
        foreach (var f in Directory.EnumerateFiles(App.Root, "*.cs", SearchOption.AllDirectories)) if (!f.Contains($"{Path.DirectorySeparatorChar}.") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) Look(f, File.ReadAllText(f), $@"(?<![$@+] ?)""([\w-][\w .-]*/[\w ./-]+\.(?:{kinds}))""(?! ?\+)");
        if (Directory.Exists(App.AssetRoot)) foreach (var f in Directory.EnumerateFiles(App.AssetRoot, "*.scene", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(f); Look(f, text, $@"""([\w-][\w ./-]*\.(?:{kinds}))[""#]"); var name = Path.GetRelativePath(App.AssetRoot, f);
            try { using var json = JsonDocument.Parse(text, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); Kinds(json.RootElement); }
            catch (JsonException e) { Say(true, $"{name}: {e.Message}"); }
            void Kinds(JsonElement e)
            {
                if (e.ValueKind == JsonValueKind.Array) { foreach (var i in e.EnumerateArray()) Kinds(i); return; } if (e.ValueKind != JsonValueKind.Object) return;
                foreach (var p in e.EnumerateObject()) { if (p.Name == "components") foreach (var type in Types(p.Value)) if (!Serial.Components.ContainsKey(type) && told.Add(name + type)) Say(true, $"{name} uses a component {type}, which does not exist"); Kinds(p.Value); }
            }
            static IEnumerable<string> Types(JsonElement e) => e.ValueKind == JsonValueKind.Object ? e.EnumerateObject().Select(p => p.Name) : e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object && i.TryGetProperty("type", out _)).Select(i => i.GetProperty("type").GetString() ?? "") : [];
        }
    }

    // ---- the interface at several shapes of the window
    internal sealed record Word(string Text, Vector4 Box, Vector4 Whole, float Size, int Layer, int From, int Till);
    /// <summary>Set while every text that is drawn is written down.</summary>
    internal static List<Word>? Reading;
    static List<Vector4> Words()
    {
        var marks = new List<Vector4>(); var (w, h) = (App.Width, App.Height); var told = new HashSet<string>();
        foreach (var (x, y) in ((int, int)[])[(w, h), (h * 21 / 9, h), (h * 4 / 3, h)])
        {
            if ((x, y) != (App.Width, App.Height)) { App.Window(x, y); App.Still(); App.Still(); } Reading = []; App.Still(); var all = Reading; Reading = null; string shape = (x, y) == (w, h) ? "" : $" in a window of {x}x{y}"; bool first = shape == "";
            void Bad(string key, bool fault, string text, params Vector4[] where) { if (told.Add(key)) { Say(fault, text + shape); if (first) marks.AddRange(where); } }
            for (int i = 0; i < all.Count; ++i)
            {
                var a = all[i]; var r = a.Box; bool inside = r.X < x && r.Z > 0 && r.Y < y && r.W > 0; if (!inside) continue; float share = (r.Z - r.X) * (r.W - r.Y);
                if (a.Whole.X < -3 || a.Whole.Z > x + 3 || a.Whole.Y < -3 || a.Whole.W > y + 3) Bad("out" + a.Text, false, $"\"{Short(a.Text)}\" leaves the screen", r);
                if (a.Size * 720 / y < 10.5f) Bad("small", false, $"\"{Short(a.Text)}\" is only {a.Size * 720 / y:0.#} pixels high on a screen of 720 lines, hard to read", r);
                for (int k = i + 1; k < all.Count; ++k)
                {
                    var b = all[k]; if (b.Layer != a.Layer || a.Text == b.Text) continue; float across = MathF.Min(r.Z, b.Box.Z) - MathF.Max(r.X, b.Box.X), down = MathF.Min(r.W, b.Box.W) - MathF.Max(r.Y, b.Box.Y); if (across < 4 || down < 4) continue;
                    if (across * down < .22f * MathF.Min(share, (b.Box.Z - b.Box.X) * (b.Box.W - b.Box.Y)) || Ui.Covered(a.Layer, a.Till, b.From, new(MathF.Max(r.X, b.Box.X) + across / 2, MathF.Max(r.Y, b.Box.Y) + down / 2))) continue;
                    Bad("over" + a.Text + b.Text, true, $"\"{Short(a.Text)}\" and \"{Short(b.Text)}\" are written over each other", r, b.Box);
                }
            }
        }
        if ((w, h) != (App.Width, App.Height)) { App.Window(w, h); App.Still(); App.Still(); } return marks;
    }
    static string Short(string t) => t.Length > 40 ? t[..38] + "…" : t;

    // ---- pictures
    /// <summary>A place from which a finding can be seen, in the words of --eye.</summary>
    static string Stand(Finding f)
    {
        var at = f.At!.Value; float away = Math.Clamp(f.Size * 2.6f, .8f, 400); Vector3 best = default; float most = -1; var front = f.From.LengthSquared() > .01f ? Vector3.Normalize(f.From) : Vector3.Zero;
        for (int i = 0; i < 24; ++i)
        {
            var way = Vector3.Transform(Vector3.UnitZ, Maths.Angles(i < 8 ? -20 : i < 16 ? -48 : 10, i * 45 + 20)); if (front != Vector3.Zero) { way = Vector3.Normalize(way + front * 1.4f); if (Vector3.Dot(way, front) < .25f) continue; }
            Vector3 p, n; float t, free = away; var start = at + way * (front == Vector3.Zero ? MathF.Min(f.Size * 1.05f, away * .7f) : front.Y == 0 ? f.Size * .6f : .02f); if (Native.ara_pick(start, way, away, &p, &n, &t) != 0) free = t; var eye = at + way * away; if (Wet(eye) && !Wet(at) || Terrain.Main is { } l && l.Covers(eye.X, eye.Z) && eye.Y < l.Height(eye.X, eye.Z) + .2f) free = MathF.Min(free, away * .2f);
            float score = free - i * away * .004f; if (score > most) { most = score; best = at + way * Math.Clamp(free * .92f, .3f, away); }
        }
        if (most < 0) best = at + new Vector3(0, away * .5f, -away); var look = Vector3.Normalize(at - best); float yaw = MathF.Atan2(look.X, look.Z) / Maths.Degrees, pitch = -MathF.Asin(Math.Clamp(look.Y, -1, 1)) / Maths.Degrees;
        return FormattableString.Invariant($"{best.X:0.##},{best.Y:0.##},{best.Z:0.##},{pitch:0},{yaw:0}");
    }
    /// <summary>The game's own picture, then one of each finding that has a place, with its number.</summary>
    static bool Show(List<Finding> order, List<Vector4> marks, string picture)
    {
        var some = order.Where(f => f.Eye != null).Take(11).ToList(); var sheet = new Contacts(some.Count + 1); Over = () => { using var straight = Ui.AsIs(Ui.Screen); Ui.Layer = 3; foreach (var m in marks) { var a = Ui.FromPixels(new(m.X, m.Y)); var b = Ui.FromPixels(new(m.Z, m.W)); Ui.Outline(new(a.X - 4, a.Y - 2, b.X - a.X + 8, b.Y - a.Y + 4), "#ff5a4a", 2, 4); } Ui.Layer = 0; }; Take(); Alone = true;
        var p = App.Pixels(out _, out _); long bright = 0; for (int i = 0; i < p.Length; i += 97) bright += p[i] >> 8 & 255; bool night = bright < p.Length / 97 * 75L;
        foreach (var f in some)
        {
            Lens.Set(f.Eye, null); var e = f.Eye!.Split(',').Select(w => float.Parse(w, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); float away = Vector3.Distance(new(e[0], e[1], e[2]), f.At!.Value); var torch = night ? World.Lamp(new(e[0], e[1] + away * .2f, e[2]), Color.White, 25 * away * away, away * 4) : null; World.StartPending(); int number = order.IndexOf(f) + 1; Over = () =>
            {
                using var straight = Ui.AsIs(Ui.Screen); Ui.Layer = 3; var c = Camera.ToScreen(f.At!.Value); Ui.Outline(new(c.X - 26, c.Y - 26, 52, 52), "#ff5a4a", 3, 26);
                Ui.Box(new(0, 0, Ui.Width, 46), "#000000c0"); Ui.Text($"{number}   {f.Text}", new Rect(14, 0, Ui.Width - 28, 46), 21, Color.White); Ui.Layer = 0;
            };
            Take(); torch?.Node.Destroy();
        }
        Over = null; Alone = false; Lens.Set(null, null); if (!sheet.Save(picture)) return false; Log.Info($"Saved {picture}: the game, then findings {string.Join(", ", some.Select(f => order.IndexOf(f) + 1))}"); return true;
        void Take() { for (int i = 0; i < 12; ++i) App.Still(); sheet.Add(); }
    }
    /// <summary>What is drawn over everything else for these pictures.</summary>
    internal static Action? Over; internal static bool Alone;
}
