namespace Ara;

/// <summary>How one kind of thing swings, see Springs.</summary>
public sealed class Spring
{
    /// <summary>The bones it is for: words in their names with commas between them, such as "tail, braid". Every bone below them swings too.</summary>
    public string Bones = "";
    /// <summary>How often it swings to and fro in a second. A cape does so once in two seconds, a tail once a second, an ear four times.</summary>
    [Range(.1f, 10)] public float Stiffness = 1.3f;
    /// <summary>How soon it comes to rest: 0 swings on for long, 1 does not swing at all.</summary>
    [Range(0, 1)] public float Damping = .35f;
    /// <summary>How much its own weight pulls it down from the pose it was made in.</summary>
    [Range(0, 2)] public float Gravity = .3f;
    /// <summary>How much air it catches, from its own speed and from the wind.</summary>
    [Range(0, 5)] public float Air = .6f;
    /// <summary>Half as thick as it is, in metres. It keeps so far away from the body.</summary>
    [Range(0, .3f)] public float Radius = .03f;
    /// <summary>The furthest it bends at each joint, in degrees.</summary>
    [Range(0, 180)] public float Limit = 60;
    /// <summary>Hangs in several strands side by side that stay together, as capes and skirts do.</summary>
    public bool Sheet;
}

/// <summary>
/// Lets everything swing that hangs on a figure: tails, ears, hair, capes, skirts, straps and antennae. It finds them by the names of their bones and knows how each kind behaves.
/// Gait adds it by itself to a figure that has such bones. Springs in the list come before what it knows by itself.
/// </summary>
[Menu("Visual", "wind")]
public sealed unsafe class Springs : Component
{
    /// <summary>For bones with other names, or to swing in another way.</summary>
    public List<Spring> List = [];
    /// <summary>Everything stiffer or looser at once.</summary>
    [Range(.2f, 4)] public float Stiffness { get; set; } = 1;
    [Range(0, 3)] public float Wind { get; set; } = 1;
    /// <summary>Stays outside of the arms, legs and body.</summary>
    public bool Collide { get; set; } = true;
    /// <summary>Further away from the camera it moves only with the figure, and costs nothing.</summary>
    public float Distance { get; set; } = 40;

    static readonly Spring[] known =
    [
        new() { Bones = "cape, cloak, coat, scarf, mantle", Stiffness = .5f, Damping = .6f, Gravity = 1, Air = 1.6f, Radius = .03f, Limit = 50, Sheet = true },
        new() { Bones = "skirt, dress, robe, kilt, tabard, loin", Stiffness = .6f, Damping = 1, Gravity = 1.2f, Air = 3, Radius = .015f, Limit = 60, Sheet = true },
        new() { Bones = "hair, pony, braid, bang, beard, mane", Stiffness = 1.5f, Damping = .35f, Gravity = .5f, Air = 1, Radius = .02f, Limit = 70 },
        new() { Bones = "antenna, feeler, aerial", Stiffness = 3.2f, Damping = .1f, Gravity = 0, Air = .3f, Radius = -1, Limit = 45 },
        new() { Bones = "ear, ears", Stiffness = 4, Damping = .22f, Gravity = .1f, Air = .4f, Radius = -1, Limit = 40 },
        new() { Bones = "tail", Damping = .75f, Gravity = .5f, Air = 1.2f, Limit = 32 },
        new() { Bones = "strap, string, rope, chain, tassel, pouch, pendant", Stiffness = .8f, Damping = .2f, Gravity = 1, Air = .5f, Radius = .02f, Limit = 90 },
    ];
    static readonly System.Text.RegularExpressions.Regex words = new("[A-Z]?[a-z]+|[A-Z]+");
    static bool Named(string bone, string any)
    {
        // "Tail01_end" has the word tail, "Bip01 Pearl" does not have ear
        foreach (var w in any.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)) foreach (System.Text.RegularExpressions.Match m in words.Matches(bone)) if (m.Value.Equals(w, StringComparison.OrdinalIgnoreCase) || bone.Equals(w, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    /// <summary>Whether a model has bones that swing by themselves.</summary>
    internal static bool Any(Model model) => model.Parts.Any(p => p.Parent >= 0 && known.Any(k => Named(p.Name, k.Bones)) && !p.Name.Contains("end", StringComparison.OrdinalIgnoreCase));

    ModelView? view; ulong root; Model? of; bool on; float gust;
    protected override void Apply() => of = null;
    protected override void Toggled(bool now) { if (!now) Rest(); }
    public override void Stop() => Rest();
    void Rest() { if (on && view?.Root == root && root != 0) Native.ara_instance_springs(root, null, 0, null, 0); on = false; }
    bool lee; double ask; // out of the wind, and when to look again
    public override void Frame()
    {
        view ??= Get<ModelView>(); if (view is not { Root: not 0, Model: { } model }) return;
        if (of != model || root != view.Root) { Rest(); of = model; root = view.Root; }
        float size = MathF.Max(1, model.Bounds.Size.Y), far = MathF.Sqrt(Camera.Away(Node.Position)) / size * 1.8f; bool near = far < Distance * (on ? 1.1f : 1); // no switching to and fro at the edge
        if (!near) { Rest(); return; }
        if (!on) { Hang(model); on = true; }
        var w = World.Weather; if (Time.Now >= ask) { ask = Time.Now + .8 + MathF.Abs(Node.Position.X * 7 % 1) * .4f; lee = w.Lee(Node.Position + Vector3.UnitY * size * .6f); }
        gust = lee || w.Wind == default || Wind <= 0 ? 0 : Wind * (1 + w.Gusts * .6f * Noise.At(new Vector3((float)Time.Now * .9f, Node.Position.X * .1f, Node.Position.Z * .1f)));
        Native.ara_instance_sway(root, Time.Delta, w.Wind * gust);
    }
    void Hang(Model model)
    {
        var parts = model.Parts; var kind = new Spring?[parts.Count]; var tails = new Vector3[parts.Count]; var chosen = new List<int>();
        for (int i = 0; i < parts.Count; ++i)
        {
            var p = parts[i]; if (p.Parent < 0) continue;
            kind[i] = List.Find(s => Named(p.Name, s.Bones)) ?? kind[p.Parent] ?? Array.Find(known, s => Named(p.Name, s.Bones)); if (kind[i] == null) continue;
            // To the bone after it. The last one is as long as the one before it
            Vector3 at = p.Matrix.Translation, to = default; int below = 0; for (int k = i + 1; k < parts.Count; ++k) if (parts[k].Parent == i) { to += parts[k].Matrix.Translation; ++below; }
            var way = below > 0 ? to / below - at : default; if (way.LengthSquared() < 1e-8f) way = kind[p.Parent] != null ? (at - parts[p.Parent].Matrix.Translation) * .9f : (model.Bounds.Size.Y * .05f) * Vector3.Normalize(at - parts[p.Parent].Matrix.Translation + Vector3.UnitY * 1e-4f);
            Matrix4x4.Decompose(p.Matrix, out _, out var turn, out _); tails[i] = Vector3.Transform(way, Quaternion.Conjugate(turn)); chosen.Add(i);
        }
        if (chosen.Count == 0) return;
        var bones = new AraSpring[chosen.Count]; var depth = new int[parts.Count];
        for (int b = 0; b < bones.Length; ++b)
        {
            int i = chosen[b]; var s = kind[i]!; float w = s.Stiffness * Stiffness * MathF.Tau; depth[i] = kind[parts[i].Parent] != null ? depth[parts[i].Parent] + 1 : 0;
            bones[b] = new() { node = i, side = -1, tail = tails[i], stiffness = w * w, damping = 2 * s.Damping * w, drag = s.Air, gravity = s.Gravity, radius = Collide ? s.Radius : -1, limit = s.Limit * Maths.Degrees };
        }
        // Strands of a sheet: each is tied to the next one around the body
        foreach (var row in Enumerable.Range(0, bones.Length).Where(b => kind[chosen[b]]!.Sheet).GroupBy(b => (kind[chosen[b]], depth[chosen[b]])))
        {
            var middle = model.PartOf(Bone.Hips)?.Matrix.Translation ?? model.Bounds.Center; float Angle(int b) { var d = parts[chosen[b]].Matrix.Translation - middle; return MathF.Atan2(d.X, d.Z); }
            var round = row.OrderBy(Angle).ToArray(); if (round.Length < 2) continue;
            for (int k = 0; k < round.Length; ++k) { int next = round[(k + 1) % round.Length]; if (next != round[k] && MathF.Abs(Maths.AngleDelta(Angle(round[k]), Angle(next))) < 1.4f) bones[round[k]].side = next; }
        }
        var solid = new List<AraCapsule>();
        if (Collide && bones.Any(b => b.radius >= 0)) foreach (var l in Limb.Of(model))
        {
            if (kind[l.Part.Index] != null) continue; var s = l.Size; float length = MathF.Max(s.X, MathF.Max(s.Y, s.Z)), thick = (s.X + s.Y + s.Z - length) * .235f; var axis = length == s.X ? Vector3.UnitX : length == s.Y ? Vector3.UnitY : Vector3.UnitZ;
            var half = axis * MathF.Max(0, length / 2 - thick); float made = MathF.Max(1e-6f, new Vector3(l.Part.Matrix.M21, l.Part.Matrix.M22, l.Part.Matrix.M23).Length()); solid.Add(new() { node = l.Part.Index, a = (l.Center - half) / made, b = (l.Center + half) / made, radius = thick });
        }
        fixed (AraSpring* b = bones) fixed (AraCapsule* c = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(solid)) Native.ara_instance_springs(root, b, bones.Length, c, solid.Count);
    }
}
