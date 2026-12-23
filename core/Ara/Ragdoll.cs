namespace Ara;

/// <summary>A bone big enough to matter: an arm, the head, the chest. Smaller ones, such as fingers, count as part of it.</summary>
public sealed class Limb
{
    public required Model.Part Part { get; init; }
    public string Name => Part.Name;
    /// <summary>What it hangs on. Null for the first.</summary>
    public Limb? Above { get; internal set; }
    /// <summary>Middle and full size in metres, in the axes of the bone.</summary>
    public required Vector3 Center { get; init; }
    public required Vector3 Size { get; init; }
    internal int index; internal Vector3 at; internal Quaternion turn; // rest pose, relative to the model
    internal Shape Shape(float scale)
    {
        var s = Size * scale; var c = Center * scale; float x = s.X, y = s.Y, z = s.Z, length = MathF.Max(x, MathF.Max(y, z)), thin = MathF.Min(x, MathF.Min(y, z)), middle = x + y + z - length - thin;
        // Round where it is round, flat where it is flat
        if (middle > thin * 1.5f || length < middle * 1.15f && length > .3f * scale) return Ara.Shape.Box(s * .86f).At(c);
        var turn = length == y ? Quaternion.Identity : Maths.Arc(Vector3.UnitY, length == x ? Vector3.UnitX : Vector3.UnitZ);
        return Ara.Shape.Capsule((middle + thin) * .235f, length).At(c, turn);
    }

    static readonly Dictionary<Model, Limb[]> cache = [];
    /// <summary>The limbs of a model with a skeleton, from its body outwards. Empty for one without.</summary>
    public static unsafe IReadOnlyList<Limb> Of(Model model)
    {
        if (cache.TryGetValue(model, out var ready)) return ready;
        var parts = model.Parts; var bones = new AraBone[parts.Count];
        fixed (AraBone* b = bones) Native.ara_model_bones(model.Id, b, bones.Length);
        var size = model.Bounds.Size; float whole = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        var found = new Limb?[parts.Count];
        for (int i = parts.Count - 1; i >= 0; --i)
        {
            var o = bones[i]; if (o.points == 0) continue;
            var p = parts[i]; Matrix4x4.Decompose(p.Matrix, out var scale, out var turn, out var at);
            var box = new Bounds(o.min, o.max); var s = box.Size * scale;
            bool small = MathF.Max(s.X, MathF.Max(s.Y, s.Z)) < whole * .075f || Has(p.Name, "clavicle", "shoulder", "collar", "neck");
            bool more = false; for (int k = p.Parent; k >= 0; k = parts[k].Parent) more |= bones[k].points > 0;
            if (small && more)
            {
                var local = Matrix4x4.CreateScale(p.Scale) * Matrix4x4.CreateFromQuaternion(p.Rotation) * Matrix4x4.CreateTranslation(p.Position);
                var moved = box.Moved(local); ref var q = ref bones[p.Parent]; bool any = q.points > 0;
                q.min = any ? Vector3.Min(q.min, moved.Min) : moved.Min; q.max = any ? Vector3.Max(q.max, moved.Max) : moved.Max; q.points += o.points;
                continue;
            }
            found[i] = new() { Part = p, Center = box.Center * scale, Size = s, at = at, turn = turn };
        }
        var list = found.OfType<Limb>().ToArray();
        for (int i = 0; i < list.Length; ++i) { list[i].index = i; for (int k = list[i].Part.Parent; k >= 0 && list[i].Above == null; k = parts[k].Parent) list[i].Above = found[k]; }
        return cache[model] = list;
    }
    static bool Has(string name, params ReadOnlySpan<string> words) { foreach (var w in words) if (name.Contains(w, StringComparison.OrdinalIgnoreCase)) return true; return false; }

    // ---- how it is held
    internal bool Bends => Has(Name, "calf", "shin", "knee", "lowerleg", "forearm", "elbow", "lowerarm");
    /// <summary>Which way a joint like a knee or an elbow folds, and the axis it does so around.</summary>
    internal Vector3 Hinge => Vector3.Cross(Way, Has(Name, "arm", "elbow") ? Vector3.UnitZ : -Vector3.UnitZ).Unit(Vector3.UnitX);
    /// <summary>Where it points at rest.</summary>
    internal Vector3 Way => Vector3.Transform(Center, turn).Unit(Vector3.UnitY);
    internal Vector2 Cone => Has(Name, "upperarm", "arm") ? new(62, 40) : Has(Name, "thigh", "upperleg", "hip") ? new(40, 20) : Has(Name, "head") ? new(38, 35) : Trunk ? new(11, 9) : new(30, 15);
    bool Trunk => Has(Name, "spine", "chest", "pelvis");
    /// <summary>Newton metres per kilogram of the whole body. The trunk holds together longest, or everyone would fold up on their knees.</summary>
    internal float Grip => Size.Length() * (Trunk ? .3f : .08f);
    /// <summary>Modelled poses hold arms out and legs straight. Joints allow the same to both sides of a more restful pose.</summary>
    internal Quaternion Ease_ => !Bends && Has(Name, "upperarm", "arm") && MathF.Abs(Way.Y) < .95f ? Maths.Arc(Way, new Vector3(Way.X * .9f, -.75f, .3f).Unit())
        : Has(Name, "thigh", "upperleg") ? Maths.Arc(Way, new Vector3(Way.X, Way.Y, .3f).Unit()) : Quaternion.Identity;
}

/// <summary>Lets a model with a skeleton go limp: it falls, tumbles, hangs and can get up again. Works for people, animals and
/// monsters, because it measures their bones. A Health on the same node uses it when life runs out.</summary>
[Menu("Physics", "person-standing")]
public sealed unsafe class Ragdoll : Component
{
    /// <summary>Kilograms, shared out over the limbs by their size.</summary>
    public float Mass { get; set; } = 78;
    /// <summary>How much joints resist, from 0 like a rag to about 4 for something half awake.</summary>
    [Range(0, 5)] public float Stiffness { get; set; } = 1;
    [Hide] public bool Limp { get; private set; }
    /// <summary>True when it fell and lies still.</summary>
    [Hide] public bool Settled => Limp && bodies.Length > 0 && bodies.All(b => b.Sleeping);
    /// <summary>The bodies that carry it while it is limp, in the order of Limbs.</summary>
    [Hide] public IReadOnlyList<Body> Bodies => bodies;
    [Hide] public IReadOnlyList<Limb> Limbs => View?.Model is { } m ? Limb.Of(m) : [];
    Body[] bodies = []; ModelView? View => field ??= Get<ModelView>() ?? Node.Below<ModelView>().FirstOrDefault();
    float risen, rise; (Vector3 at, Quaternion turn)[] from = []; bool still;

    (Vector3 at, Quaternion turn) Now(Limb l)
    {
        Matrix4x4 m, root = View!.Node.Matrix; Native.ara_instance_node(View.Root, l.Part.Index, &root, &m);
        return Matrix4x4.Decompose(m * View.Node.Matrix, out _, out var r, out var t) ? (t, r) : (View.Position, View.Node.Rotation);
    }
    /// <summary>Go limp in the pose it has now, moving at this speed. Topple is a speed at the head that tips it over instead of
    /// letting it sink to its knees; without one it picks a direction.</summary>
    public void Fall(Vector3 velocity = default, Vector3? topple = null)
    {
        if (Limp || View is not { Model: { } model, Root: not 0 }) return;
        var limbs = Limb.Of(model); if (limbs.Count == 0) { Log.Warn($"{Node.Path}: {model.Source} has no skeleton that could go limp"); return; }
        Limp = true; still = false; rise = 0;
        if (Get<Character>() is { } c) { velocity += c.Velocity; c.Wish = default; c.Enabled = false; }
        var root = View.Node; float scale = Body.WorldScale(root).X, volume = limbs.Sum(l => l.Size.X * l.Size.Y * l.Size.Z);
        var pose = limbs.Select(Now).ToArray(); var tip = topple ?? (velocity.Flat().Length() > 1 ? velocity.Flat() * .4f : Vector3.Transform(model.Bounds.Size.Z > model.Bounds.Size.Y * .9f ? Vector3.UnitX * Rng.Game.Pick([-2.2f, 2.2f]) : Maths.Around(180 + Rng.Game.Range(-110f, 110f)) * 1.6f, root.Rotation));
        // Built in a restful pose, so that joints know how far they may turn, then moved to the pose it is in
        var rest = new (Vector3 at, Quaternion turn)[limbs.Count]; bodies = new Body[limbs.Count];
        foreach (var l in limbs)
        {
            var (at, turn) = (l.at, l.turn);
            if (l.Above is { } up) { var by = rest[up.index].turn * Quaternion.Conjugate(up.turn); at = rest[up.index].at + Vector3.Transform(l.at - up.at, by); turn = by * l.turn; }
            rest[l.index] = (at, Quaternion.Normalize(l.Above == null ? turn : turn * (Quaternion.Conjugate(l.turn) * l.Ease_ * l.turn)));
        }
        foreach (var l in limbs)
        {
            var (at, turn) = rest[l.index]; var n = World.Spawn(l.Name, root.Position + Vector3.Transform(at * scale, root.Rotation), root.Rotation * turn); n.Helper = true;
            n.Add<Fallen>(f => { f.Of = this; f.Limb = l; });
            var b = bodies[l.index] = n.Add<Body>(b =>
            {
                b.Shapes = [l.Shape(scale)]; b.Layer = Layers.Debris; b.Mask = Layers.Except(Layers.Characters); b.Mass = MathF.Max(Mass * .012f, Mass * l.Size.X * l.Size.Y * l.Size.Z / volume);
                b.Friction = .8f; b.Bounce = .02f; b.SpinDrag = .35f; b.Reports = l.Above == null; b.Fast = true;
            }).Ready();
            if (l.Above is not { } up) continue;
            var back = Quaternion.Conjugate(l.turn); // model space to the space of the bone
            n.Add<Joint>(j =>
            {
                j.To = bodies[up.index]; j.Kind = l.Bends ? JointKind.Hinge : JointKind.Cone; j.Axis = Vector3.Transform(l.Bends ? l.Hinge : l.Way, back); j.Cone = l.Cone; j.Limits = new(-125, 3);
                j.Friction = Mass * Stiffness * l.Grip;
            }).Rebuild();
        }
        Physics.Together(bodies);
        for (int i = 0; i < bodies.Length; ++i) 
        {
            float high = Maths.Clamp01((pose[i].at.Y - root.Position.Y) / MathF.Max(.1f, model.Bounds.Max.Y * scale));
            bodies[i].Node.Teleport(pose[i].at, pose[i].turn); bodies[i].Velocity = velocity + tip * high; bodies[i].Spin = Vector3.Cross(Vector3.UnitY, tip) / MathF.Max(.5f, model.Bounds.Max.Y * scale);
        }
        Hold(1);
    }
    /// <summary>Kick the limb nearest to a point, in newton seconds.</summary>
    public void Kick(Vector3 at, Vector3 impulse) { if (Limp && bodies.Length > 0) { still = false; bodies.MinBy(b => Vector3.DistanceSquared(b.Center, at))!.Kick(impulse, at); } }
    /// <summary>Take control again and blend from where it lies to the animation.</summary>
    public void Rise(float seconds = .8f)
    {
        if (!Limp) return;
        var limbs = Limbs; from = [.. bodies.Select(b => (b.Position, b.Node.Rotation))];
        // Face the way the chest faces, or for someone lying down, the way they would sit up
        var trunk = limbs[0]; var by = from[0].turn * Quaternion.Conjugate(trunk.turn); var face = Vector3.Transform(Vector3.UnitZ, by); var up = Vector3.Transform(Vector3.UnitY, by);
        var way = MathF.Abs(face.Y) < .7f ? face : face.Y > 0 ? -up : up;
        var foot = from[0].at; if (Physics.Ray(foot + Vector3.UnitY * .4f, -Vector3.UnitY, out var ground, 3, Layers.Only(Layers.World, Layers.Props, Layers.Vehicles))) foot = ground.Point;
        Release(); Node.Teleport(foot, Maths.Look(way.Flat().Unit(Node.Forward)));
        if (Get<Character>() is { } c) { c.Enabled = true; c.Velocity = default; }
        rise = MathF.Max(.01f, seconds); risen = 0;
    }
    void Release() { foreach (var b in bodies) b.Node.Destroy(); bodies = []; Limp = false; }
    void Hold(float weight)
    {
        if (View is not { Root: not 0 } view || !Matrix4x4.Invert(view.Node.Matrix, out var inverse)) return;
        var limbs = Limbs; var list = stackalloc AraHeld[limbs.Count]; var back = Quaternion.Conjugate(view.Node.Rotation);
        for (int i = 0; i < limbs.Count; ++i)
        {
            var (at, turn) = Limp ? (bodies[i].Position, bodies[i].Node.Rotation) : from[i];
            list[i] = new() { node = limbs[i].Part.Index, position = Vector3.Transform(at, inverse), rotation = back * turn };
        }
        Native.ara_instance_hold(view.Root, list, weight > 0 ? limbs.Count : 0, weight);
    }
    public override void LateTick()
    {
        if (!Limp || bodies.Length == 0) return;
        // The node stays with it, for whoever looks for it, loots it or carries it
        Node.Position = bodies[0].Position - Vector3.UnitY * MathF.Min(.1f, Limbs[0].Size.Y / 2);
    }
    public override void Frame()
    {
        if (Limp) { bool quiet = Settled; if (!quiet || !still) Hold(1); still = quiet; }
        else if (rise > 0) { risen += Time.Delta; float k = Maths.Smooth(0, 1, risen / rise); Hold(1 - k); if (k >= 1) rise = 0; }
    }
    public override void Stop() => Release();

    /// <summary>The limb a ray meets, for aimed shots at a body that still stands. The collision shape of a Character is only a rough capsule.</summary>
    public Limb? Struck(Vector3 origin, Vector3 direction, out Vector3 point, float slack = .02f)
    {
        point = default; if (View is not { Root: not 0 }) return null;
        Limb? best = null; float near = float.MaxValue; direction = direction.Unit(); float scale = Body.WorldScale(View.Node).X;
        foreach (var l in Limbs)
        {
            var (at, turn) = Now(l); var back = Quaternion.Conjugate(turn);
            Vector3 o = Vector3.Transform(origin - at, back) - l.Center * scale, d = Vector3.Transform(direction, back), half = l.Size * scale / 2 + new Vector3(slack);
            Vector3 one = (-half - o) / d, two = (half - o) / d, lo = Vector3.Min(one, two), hi = Vector3.Max(one, two);
            float enter = MathF.Max(lo.X, MathF.Max(lo.Y, lo.Z)), leave = MathF.Min(hi.X, MathF.Min(hi.Y, hi.Z));
            if (leave < MathF.Max(0, enter) || enter >= near) continue;
            near = enter; best = l; point = origin + direction * MathF.Max(0, enter);
        }
        return best;
    }
}

/// <summary>On the body of a limb: whose it is.</summary>
public sealed class Fallen : Component
{
    [Hide] public Ragdoll Of { get; internal set; } = null!;
    [Hide] public Limb Limb { get; internal set; } = null!;
    public override void Touch(Contact c) { if (c.Speed > 2 && c.Other is not Body { Zone: true }) Foley.Hit(c.Point, Stuff.Soft, c.Speed, 40); }
}
