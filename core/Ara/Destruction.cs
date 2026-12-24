namespace Ara;

/// <summary>A mesh split into stones that fit together. Cuts are computed once per mesh and shared.</summary>
public sealed class Fracture
{
    public sealed record Piece(Mesh Mesh, Vector3 Center, Vector3 Size, float Volume, int[] Neighbours);
    public Piece[] Pieces { get; private set; } = [];

    struct Point { public Vector3 at, normal; public Vector2 uv; }
    static Point Mix(in Point a, in Point b, float t) => new() { at = Vector3.Lerp(a.at, b.at, t), normal = Vector3.Lerp(a.normal, b.normal, t).Unit(a.normal), uv = Vector2.Lerp(a.uv, b.uv, t) };
    /// <summary>A flat convex polygon, counter-clockwise from outside.</summary>
    readonly record struct Face(Point[] Points, bool Inner);

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mesh, Dictionary<(ulong, ulong, int, int), Task<Fracture>>> cache = []; // they go with the mesh
    /// <summary>Cut a closed mesh into about this many pieces. Runs in the background; the same request always gives the same pieces.</summary>
    public static Task<Fracture> Of(Mesh mesh, int pieces = 14, Material? outside = null, Material? inside = null, int seed = 1)
    {
        var key = (outside?.Id ?? 0, inside?.Id ?? 0, pieces, seed); var known = cache.GetOrCreateValue(mesh);
        if (known.TryGetValue(key, out var t)) return t;
        var (p, n, u, x) = mesh.Read();
        var own = outside ?? mesh.MainMaterial; var core = inside ?? own;
        _ = own?.Ready; _ = core?.Ready;
        var box = mesh.Bounds; return known[key] = Task.Run(() => Cut(p, n, u, x, box, pieces, own, core, seed));
    }

    static Fracture Cut(Vector3[] p, Vector3[] n, Vector2[] u, uint[] x, Bounds box, int count, Material? outside, Material? inside, int seed)
    {
        var rng = new Rng((ulong)seed * 101 + (ulong)count);
        // Points spread out by best of a few candidates, so pieces vary in size without slivers
        var sites = new List<Vector3>();
        for (int i = 0; i < count; ++i)
        {
            Vector3 best = default; float far = -1;
            for (int k = 0; k < 5; ++k)
            {
                var c = box.Min + box.Size * new Vector3(rng.Value, rng.Value, rng.Value);
                float d = sites.Count == 0 ? 1 : sites.Min(s => Vector3.DistanceSquared(s, c));
                if (d > far) (far, best) = (d, c);
            }
            sites.Add(best);
        }
        var whole = new List<Face>();
        for (int i = 0; i + 2 < x.Length; i += 3)
        {
            Point P(uint k) => new() { at = p[k], normal = n[k], uv = u.Length > k ? u[k] : default };
            whole.Add(new([P(x[i]), P(x[i + 1]), P(x[i + 2])], false));
        }
        var made = new (List<Face> faces, List<int> near)[count];
        Parallel.For(0, count, i =>
        {
            var faces = whole; var near = new List<int>();
            foreach (int j in Enumerable.Range(0, count).Where(j => j != i).OrderBy(j => Vector3.DistanceSquared(sites[i], sites[j])))
            {
                var normal = (sites[j] - sites[i]).Unit(Vector3.UnitY); var middle = (sites[i] + sites[j]) / 2;
                if (Split(faces, normal, Vector3.Dot(normal, middle), out var kept)) { near.Add(j); faces = kept; }
                if (faces.Count == 0) break;
            }
            made[i] = (faces, near);
        });
        var index = new int[count]; int next = 0;
        for (int i = 0; i < count; ++i) index[i] = made[i].faces.Count > 3 ? next++ : -1;
        var result = new List<Piece>();
        for (int i = 0; i < count; ++i)
        {
            var (faces, near) = made[i];
            if (index[i] < 0) continue;
            Vector3 lo = new(1e9f), hi = new(-1e9f);
            foreach (var f in faces) foreach (var q in f.Points) { lo = Vector3.Min(lo, q.at); hi = Vector3.Max(hi, q.at); }
            var center = (lo + hi) / 2; float volume = 0;
            var b = new MeshBuilder { Detail = false };
            for (int side = 0; side < 2; ++side)
            {
                if ((side == 0 ? outside : inside) is { } m) b.Part(m); else if (side == 1) continue;
                foreach (var f in faces)
                {
                    if (f.Inner != (side == 1) && inside != null) continue;
                    int first = b.Positions.Count;
                    foreach (var q in f.Points) b.Vertex(q.at - center, q.normal, q.uv);
                    for (int k = 2; k < f.Points.Length; ++k)
                    {
                        b.Triangle(first, first + k - 1, first + k);
                        volume += Vector3.Dot(f.Points[0].at - center, Vector3.Cross(f.Points[k - 1].at - center, f.Points[k].at - center)) / 6;
                    }
                }
            }
            result.Add(new(b.Create(), center, hi - lo, MathF.Abs(volume), [.. near.Where(k => index[k] >= 0).Select(k => index[k])]));
        }
        return new() { Pieces = [.. result] };
    }

    /// <summary>Keep what lies behind the plane and close the cut. False when the plane misses.</summary>
    static bool Split(List<Face> faces, Vector3 normal, float at, out List<Face> kept)
    {
        kept = faces;
        const float eps = 1e-5f;
        bool Beyond(Face f) { foreach (var q in f.Points) if (Vector3.Dot(q.at, normal) > at + eps) return true; return false; }
        if (!faces.Any(Beyond)) return false;
        kept = new(faces.Count);
        var rim = new List<(Vector3 from, Vector3 to)>();
        var poly = new List<Point>(); var cut = new List<bool>();
        foreach (var f in faces)
        {
            if (!Beyond(f)) { kept.Add(f); continue; }
            poly.Clear(); cut.Clear();
            for (int i = 0; i < f.Points.Length; ++i)
            {
                Point p = f.Points[i], q = f.Points[(i + 1) % f.Points.Length];
                float dp = Vector3.Dot(p.at, normal) - at, dq = Vector3.Dot(q.at, normal) - at;
                if (dp <= 0) { poly.Add(p); cut.Add(false); }
                if (dp <= 0 != dq <= 0) { poly.Add(Mix(p, q, dp / (dp - dq))); cut.Add(true); }
            }
            if (poly.Count < 3) continue;
            kept.Add(new([.. poly], f.Inner));
            for (int i = 0, n = poly.Count; i < n; ++i) if (cut[i] && cut[(i + 1) % n]) rim.Add((poly[(i + 1) % n].at, poly[i].at));
        }
        if (rim.Count >= 3) Close(rim, normal, kept);
        return true;
    }
    static void Close(List<(Vector3 from, Vector3 to)> rim, Vector3 normal, List<Face> into)
    {
        static (int, int, int) Key(Vector3 v) => ((int)MathF.Round(v.X * 2000), (int)MathF.Round(v.Y * 2000), (int)MathF.Round(v.Z * 2000));
        var next = new Dictionary<(int, int, int), List<Vector3>>();
        foreach (var (a, b) in rim) { if (Key(a) == Key(b)) continue; if (!next.TryGetValue(Key(a), out var l)) next[Key(a)] = l = []; l.Add(b); }
        var right = Vector3.Cross(normal, MathF.Abs(normal.Y) > .9f ? Vector3.UnitX : Vector3.UnitY).Unit(); var up = Vector3.Cross(right, normal);
        while (next.Count > 0)
        {
            var loop = new List<Vector3>(); var key = next.Keys.First();
            while (next.TryGetValue(key, out var l))
            {
                var to = l[^1]; l.RemoveAt(l.Count - 1); if (l.Count == 0) next.Remove(key);
                loop.Add(to); key = Key(to);
                if (loop.Count > 4000) break;
            }
            if (loop.Count < 3) continue;
            var flat = loop.Select(v => new Vector2(Vector3.Dot(v, right), Vector3.Dot(v, up))).ToList();
            float area = 0; for (int i = 0; i < flat.Count; ++i) { var (p, q) = (flat[i], flat[(i + 1) % flat.Count]); area += p.X * q.Y - q.X * p.Y; }
            if (area < 0) { flat.Reverse(); loop.Reverse(); }
            // Points along a straight edge add nothing
            for (int i = flat.Count - 1; i >= 0 && flat.Count > 3; --i)
            {
                var before = flat[(i + flat.Count - 1) % flat.Count]; var after = flat[(i + 1) % flat.Count];
                if (MathF.Abs(Turn(before, flat[i], after)) < 1e-6f) { flat.RemoveAt(i); loop.RemoveAt(i); }
            }
            bool convex = true; for (int i = 0; i < flat.Count; ++i) convex &= Turn(flat[i], flat[(i + 1) % flat.Count], flat[(i + 2) % flat.Count]) > 0;
            var order = convex ? [.. Enumerable.Range(0, flat.Count)] : MeshBuilder.Triangulate(flat);
            for (int i = 0, step = convex ? order.Count : 3; i + step <= order.Count; i += step)
            {
                var f = order.Skip(i).Take(step).Select(k => new Point { at = loop[k], normal = normal, uv = flat[k] }).ToArray();
                // Counter-clockwise seen from outside, which is where the normal points
                if (Vector3.Dot(Vector3.Cross(f[2].at - f[0].at, f[1].at - f[0].at), normal) < 0) Array.Reverse(f);
                into.Add(new(f, true));
            }
        }
        static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
    }
}

/// <summary>Breaks into pieces when it is hit hard enough, shot or caught in a blast. Static things break bit by bit:
/// only what was hit comes loose, and whatever no longer rests on anything falls.</summary>
[Menu("Physics", "bomb")]
public sealed class Breakable : Component
{
    /// <summary>Speed in metres per second at which another body breaks it, for a body of its own weight. Lighter ones have to be faster.</summary>
    public float Strength { get; set; } = 5;
    [Range(2, 80)] public int Pieces { get; set; } = 14;
    /// <summary>What it looks like inside. Same as outside when not set.</summary>
    public Material? Inside { get; set; }
    /// <summary>Metres around a hit in which a static object comes apart.</summary>
    public float Reach { get; set; } = .9f;
    /// <summary>Seconds until loose pieces vanish, 0 keeps them.</summary>
    public float Life { get; set; } = 12;
    public Color Dust { get; set; } = new(.62f, .58f, .52f);
    public event Action<Vector3>? Broke;
    Task<Fracture>? cut;
    MeshView? view;
    public override void Start()
    {
        view = Get<MeshView>();
        if (view?.Mesh == null) { Log.Warn($"{Node.Path}: Breakable needs a MeshView on the same node"); return; }
        cut = Fracture.Of(view.Mesh, Pieces, view.Material, Inside, 1);
    }
    public override void Touch(Contact c)
    {
        if (c.Other is Body { Zone: true } || !Mine) return;
        float mine = Get<Body>() is { Kind: BodyKind.Dynamic } b ? b.ActualMass : 60, weight = c.Other is Body { Kind: BodyKind.Dynamic } o ? o.ActualMass : mine;
        if (c.Speed * MathF.Min(2, MathF.Sqrt(weight / MathF.Max(mine, .01f))) <= Strength) return;
        var hit = c.Other as Body;
        Break(c.Point, hit != null ? hit.VelocityBefore * .5f : default);
        Pierce(hit, mine);
    }
    /// <summary>Whatever broke it carries on, only slower: the wall gave way instead of stopping it.</summary>
    internal static void Pierce(Body? hit, float resistance)
    {
        if (hit is not { Kind: BodyKind.Dynamic }) return;
        float keep = hit.ActualMass / (hit.ActualMass + resistance * .5f);
        hit.Velocity = Vector3.Lerp(hit.Velocity, hit.VelocityBefore, keep * .85f);
    }
    /// <summary>Break it at a point. push is the speed the pieces get, on top of their own. reach replaces Reach for this hit.</summary>
    public void Break(Vector3 at, Vector3 push = default, float reach = 0)
    {
        if (cut == null || !Alive) return;
        if (Net.On && Node.Above<Shared>() is { } shared)
        {
            if (Net.Echo) return; // its owner will tell
            var crack = new Combat.Crack(this, at, push, reach); if (!shared.Mine) { Net.Send(crack, shared.Owner); return; }
            Net.Others(crack);
        }
        Shatter(at, push, reach);
    }
    internal void Shatter(Vector3 at, Vector3 push, float reach)
    {
        if (cut == null || !Alive) return;
        var body = Get<Body>(); bool still = body is not { Kind: BodyKind.Dynamic }, rests = Get<Supported>() != null;
        var chunks = cut.Result.Pieces; cut = null;
        var made = new Chunk[chunks.Length];
        float whole = chunks.Sum(p => p.Volume), mass = body is { Kind: BodyKind.Dynamic } ? body.ActualMass : MathF.Max(1, whole * 900);
        var scale = Body.WorldScale(Node); var place = Node.Matrix; float low = chunks.Min(p => Vector3.Transform(p.Center, place).Y - p.Size.Y * scale.Y * .5f);
        for (int i = 0; i < chunks.Length; ++i)
        {
            var piece = chunks[i]; var center = Vector3.Transform(piece.Center, place);
            var n = World.Spawn(Node.Name + " piece", center, Node.Rotation); n.LocalScale = scale; n.Helper = Node.Helper;
            n.Add<MeshView>(v => { v.Mesh = piece.Mesh; v.Tint = view!.Tint; });
            n.Add<Body>(b =>
            {
                b.Shapes = [Shape.Hull(piece.Mesh).Scaled(.94f)]; // a little slack, so loose pieces slip out
                b.Kind = still ? BodyKind.Static : BodyKind.Dynamic; b.Mass = MathF.Max(.05f, mass * piece.Volume / whole); b.Layer = Layers.Debris; b.Friction = .75f; b.Reports = still;
                b.Mask = Layers.Except(Layers.Characters);
            });
            made[i] = n.Add<Chunk>(c => { c.Life = Life; c.Strength = Strength * .5f; c.Reach = Reach; c.Dust = Dust; c.Family = made; c.Rests = rests; c.Grounded = still && center.Y - piece.Size.Y * scale.Y * .5f < low + .06f; });
            if (!still) { var b = n.Need<Body>(); b.Velocity = body!.VelocityAt(center) + push + (center - at).Unit() * 1.2f; b.Spin = body.Spin + Rng.Game.Direction * 2; made[i].Fall(false); }
        }
        for (int i = 0; i < made.Length; ++i) made[i].Near = [.. chunks[i].Neighbours.Select(k => made[k])];
        if (still) Chunk.Loosen(made, at, reach > 0 ? reach : Reach, push);
        ++Supported.Changes; if (still) Nav.Clear(Position, 3); Broke?.Invoke(at); Foley.Break(at, Foley.Of(Node, at), MathF.Cbrt(whole));
        Fx.Dust(at - Vector3.UnitY * .3f, MathF.Min(1.6f, .35f + MathF.Cbrt(whole) * .5f), Dust, .7f);
        Node.Destroy();
    }
}

/// <summary>Rests on what is below it: roofs, upper floors, towers, bridges. When enough of that is gone it falls, and what stood on it comes down too.
/// Put it on static things that a Breakable holds up. With a Breakable of its own it shatters when it lands.</summary>
[Menu("Physics", "layers")]
public sealed class Supported : Component
{
    /// <summary>It falls when less than this share of what held it is left.</summary>
    [Range(0, 1)] public float Share { get; set; } = .5f;
    /// <summary>Kilograms once it falls. 0 works it out as concrete.</summary>
    public float Mass { get; set; }
    public event Action? Fell;
    /// <summary>Counts everything that broke, so that nothing has to look around while nothing happens.</summary>
    internal static int Changes;
    static int spread; int seen, turn; float first = -1; Vector3 half;
    public override void Start() { turn = ++spread % 10; seen = Changes; }
    /// <summary>Square metres of static things right below it.</summary>
    /// <summary>What it consists of. A ladder or a lamp that hangs on it carries nothing.</summary>
    static IEnumerable<MeshView> Parts(Node n) => n.Get<MeshView>() is { Mesh: not null } own ? [own] : n.Below<MeshView>();
    float Held()
    {
        static Bounds? Around(Node n) { Bounds? all = null; foreach (var v in Parts(n)) if (v.Mesh != null) { var b = v.Mesh.Bounds.Moved(v.Node.Matrix); all = all?.With(b) ?? b; } return all; }
        if (Around(Node) is not { } mine) return 0;
        float area = 0; var met = new HashSet<Node>(); var plate = Shape.Box(new(MathF.Max(.02f, half.X * 2 - .06f), .12f, MathF.Max(.02f, half.Z * 2 - .06f)));
        foreach (var h in Physics.Overlap(plate, Node.ToWorld(middle - Vector3.UnitY * half.Y), Node.Rotation, Layers.Only(Layers.World, Layers.Debris)))
        {
            if (h.Body is not { Kind: BodyKind.Static } b || b.Node == Node || !met.Add(b.Node)) continue;
            var it = Around(b.Node) ?? mine; float x = MathF.Min(it.Max.X, mine.Max.X) - MathF.Max(it.Min.X, mine.Min.X), z = MathF.Min(it.Max.Z, mine.Max.Z) - MathF.Max(it.Min.Z, mine.Min.Z); if (x > 0 && z > 0) area += x * z;
        }
        return area;
    }
    Vector3 middle;
    public override void Tick()
    {
        if (first < 0)
        {
            if (Get<Body>() is not { Handle: not 0 } || Time.Tick < 2) return;
            Bounds box = default; bool any = false; foreach (var v in Parts(Node)) if (v.Mesh != null) { var b = v.Node == Node ? v.Mesh.Bounds : v.Mesh.Bounds.Moved(Matrix4x4.CreateFromQuaternion(v.Node.LocalRotation) * Matrix4x4.CreateTranslation(v.Node.LocalPosition)); box = any ? box.With(b) : b; any = true; }
            half = box.Size / 2; middle = box.Center; first = Held(); seen = Changes; if (first == 0) Log.Warn($"{Node.Path} is Supported, but nothing is below it"); return;
        }
        if (seen == Changes || (Time.Tick + turn) % 10 != 0 || first == 0) return;
        seen = Changes; if (Held() < first * Share) Fall();
    }
    /// <summary>Let it go now.</summary>
    public void Fall()
    {
        if (Get<Body>() is not { Kind: BodyKind.Static } b) return;
        ++Changes; b.Mass = Mass > 0 ? Mass : MathF.Max(20, half.X * half.Y * half.Z * 8 * 1800); b.Kind = BodyKind.Dynamic; b.Spin = Rng.Game.Direction.Flat() * .25f; Nav.Clear(Position, MathF.Max(half.X, half.Z) + 2); Fell?.Invoke(); Remove();
    }
}

/// <summary>One piece of a broken static object. It stays in place until hit, or until nothing holds it any more.</summary>
sealed class Chunk : Component
{
    [Hide] public Chunk[] Near = [], Family = [];
    /// <summary>Grounded pieces carry the others. When the whole thing rested on something, they only do so while that is there.</summary>
    public bool Grounded, Rests; public float Life, Strength, Reach; public Color Dust;
    static int spread; bool loose; int seen = -1, turn;
    public override void Start() => turn = ++spread % 10;
    public override void Tick()
    {
        if (!Rests || !Grounded || loose || seen == Supported.Changes || (Time.Tick + turn) % 10 != 0) return;
        seen = Supported.Changes; var box = Get<MeshView>()!.Mesh!.Bounds.Moved(Node.Matrix); var size = box.Size;
        var plate = Shape.Box(new(MathF.Max(.02f, size.X - .06f), .16f, MathF.Max(.02f, size.Z - .06f)));
        foreach (var h in Physics.Overlap(plate, new(box.Center.X, box.Min.Y, box.Center.Z), null, Layers.Only(Layers.World, Layers.Debris)))
            if (h.Body is { Kind: BodyKind.Static } b && b.Node.Get<Chunk>()?.Family != Family) return;
        Grounded = false; Settle(Family);
    }
    public override void Touch(Contact c)
    {
        if (loose || c.Other is not Body { Kind: BodyKind.Dynamic, Zone: false } o || o.Get<Chunk>() is { loose: true } && c.Speed < Strength * 2) return;
        if (c.Speed * MathF.Min(2, MathF.Sqrt(o.ActualMass / 20)) <= Strength) return;
        Foley.Break(c.Point, Foley.Of(Node, c.Point), .6f); Loosen(Family, c.Point, Reach, o.VelocityBefore * .5f);
        Breakable.Pierce(o, 15);
    }
    internal void Fall(bool wake = true)
    {
        if (loose) return;
        loose = true; ++Supported.Changes;
        if (wake)
        {
            // It slips past its neighbours first, or the hole would jam
            var b = Need<Body>(); b.Kind = BodyKind.Dynamic; b.Mask = Layers.Except(Layers.Characters, Layers.Debris);
            World.After(.35f, () => b.Mask = Layers.Except(Layers.Characters), Node);
        }
        if (Life <= 0) return;
        World.After(Life * Rng.Game.Range(.7f, 1.3f), () => { var full = Node.LocalScale; World.Tween(.5f, k => { if (Alive) Node.LocalScale = full * (1 - .98f * k); }, Ease.In, Node.Destroy); }, Node);
    }
    /// <summary>Free the pieces around a point, then everything that lost its hold on the ground.</summary>
    internal static void Loosen(Chunk[] family, Vector3 at, float reach, Vector3 push)
    {
        var all = family.Where(c => c.Alive && !c.loose).ToList(); if (all.Count == 0) return;
        var nearest = all.MinBy(c => Vector3.DistanceSquared(c.Position, at))!;
        var freed = all.Where(c => c == nearest || Vector3.Distance(c.Position, at) < reach).ToList();
        foreach (var c in freed) c.Fall();
        Settle(family);
        foreach (var c in freed) { var b = c.Need<Body>(); var away = c.Position - at; b.Velocity = push * Rng.Game.Range(.6f, 1.1f) + away.Unit() * MathF.Min(3, push.Length() * .3f + .5f); b.Spin = Rng.Game.Direction * 3; }
    }
    /// <summary>Drop every piece that no longer hangs together with one on the ground.</summary>
    static void Settle(Chunk[] family)
    {
        var held = new HashSet<Chunk>(); var queue = new Queue<Chunk>(family.Where(c => c.Alive && c.Grounded));
        while (queue.TryDequeue(out var c)) if (c.Alive && !c.loose && held.Add(c)) foreach (var n in c.Near) queue.Enqueue(n);
        foreach (var c in family) if (c.Alive && !c.loose && !held.Contains(c)) c.Fall();
    }
}
