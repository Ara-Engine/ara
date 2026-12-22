namespace Ara;

/// <summary>Brings a face to life: it blinks, its eyes wander, its brows show a mood and its mouth follows what is said. A Speaker adds one by itself. Needs a head with bones for jaw, lids and lips, as the engine's people have.</summary>
[Menu("Animation", "smile")]
public sealed unsafe class Face : Component
{
    /// <summary>How far the mouth is open, 0 to 1. Speaker moves it.</summary>
    [Range(0, 1)] public float Mouth;
    /// <summary>-1 lips pushed forward as in "oo", 1 drawn apart as in "ee".</summary>
    [Range(-1, 1)] public float Wide;
    /// <summary>calm, happy, sad, angry, afraid or surprised.</summary>
    public string Mood = "calm";
    /// <summary>What the eyes rest on, in the world. Null lets them wander.</summary>
    [Hide] public Vector3? Eyes { get; set; }

    enum Bone { Jaw, LipUp, LipUpL, LipUpR, CornerL, CornerR, LidL, LidR, LowL, LowR, InnerL, InnerR, Middle, OuterL, OuterR, CheekL, CheekR, EyeL, EyeR }
    static readonly string[] names = ["MJaw", "MUpperLip", "LUpperlip", "RUpperlip", "LMouthCorner", "RMouthCorner", "LEyeBlinkTop", "REyeBlinkTop", "LEyeBlinkBottom", "REyeBlinkBottom", "LInnerEyebrow", "RInnerEyebrow", "MMiddleEyebrow", "LOuterEyebrow", "ROuterEyebrow", "LCheek", "RCheek", "LEye", "REye"];
    readonly int[] bones = new int[names.Length]; ModelView? view; Animator? figure; Rng rng = null!;
    float open, wide, lid, blinkAt = 1, blink = 1, smile, brow, slant, stare, clock; Vector2 gaze, glance; float glanceAt;

    public override void Start()
    {
        view = Node.Below<ModelView>().FirstOrDefault(); figure = view?.Get<Animator>(); rng = new((uint)Node.Id.GetHashCode());
        for (int i = 0; i < names.Length; ++i) bones[i] = view?.Model?.Parts.FirstOrDefault(p => p.Name.EndsWith(" " + names[i], StringComparison.OrdinalIgnoreCase))?.Index ?? -1;
    }
    public override void LateFrame()
    {
        if (view is not { Root: not 0 } || figure == null || bones[0] < 0 || (Camera.Eye.at - Position).LengthSquared() > 900) return; // nobody sees a mouth from thirty metres
        float dt = Time.Delta; clock += dt;
        // Blinking takes a sixth of a second and comes at odd times.
        if (clock > blinkAt) { blink = 0; blinkAt = clock + rng.Range(1.4f, 5.5f); }
        blink = MathF.Min(1, blink + dt / .17f); lid = MathF.Sin(blink * MathF.PI);
        if (clock > glanceAt) { glanceAt = clock + rng.Range(.6f, 2.4f); glance = new(rng.Range(-1f, 1) * (Eyes != null ? .03f : .12f), rng.Range(-1f, 1) * .03f); }
        gaze = new(Maths.Damp(gaze.X, glance.X, 30, dt), Maths.Damp(gaze.Y, glance.Y, 30, dt));
        var (s, b, l, w) = Mood.ToLowerInvariant() switch { "happy" or "glad" or "amused" => (1f, .25f, .1f, 0f), "sad" or "tired" => (-.55f, .2f, -.8f, .25f), "angry" or "stern" => (-.4f, -.8f, .9f, -.1f), "afraid" or "worried" => (-.3f, .7f, -.7f, -.35f), "surprised" => (.05f, 1, -.05f, -.45f), _ => (.08f, 0f, 0f, 0f) };
        smile = Maths.Damp(smile, s, 6, dt); brow = Maths.Damp(brow, b, 6, dt); slant = Maths.Damp(slant, l, 6, dt); stare = Maths.Damp(stare, w, 6, dt);
        open = Maths.Damp(open, Mouth, 26, dt); wide = Maths.Damp(wide, Wide, 18, dt);

        // Up, forward and to the left of the head, in centimetres. Models are mirrored when they are read, so up is against the X of the bone.
        void Move(Bone bone, float up, float forward, float left, float turn = 0) { int i = bones[(int)bone]; if (i >= 0) Native.ara_instance_nudge(view.Root, i, new Vector3(-up, forward, left) * .01f, turn == 0 ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -turn * Maths.Degrees)); }
        float shut = Maths.Clamp01(lid + MathF.Max(0, stare) * .35f), agape = MathF.Max(0, -stare);
        Move(Bone.Jaw, 0, 0, 0, open * 8.5f + (Mood == "surprised" ? 3 : 0)); Move(Bone.LipUp, open * .12f, -wide * .1f, 0); Move(Bone.LipUpL, open * .1f, -wide * .08f, 0); Move(Bone.LipUpR, open * .1f, -wide * .08f, 0);
        float corner = smile * .52f - open * .25f, apart = wide * .28f + smile * .22f;
        Move(Bone.CornerL, corner, -MathF.Max(0, apart) * .4f, apart); Move(Bone.CornerR, corner, -MathF.Max(0, apart) * .4f, -apart);
        Move(Bone.CheekL, MathF.Max(0, smile) * .3f, 0, 0); Move(Bone.CheekR, MathF.Max(0, smile) * .3f, 0, 0);
        Move(Bone.LidL, -shut * .95f + agape * .16f, shut * .12f, 0); Move(Bone.LidR, -shut * .95f + agape * .16f, shut * .12f, 0); float squint = MathF.Max(0, smile) * .14f + lid * .12f; Move(Bone.LowL, squint, 0, 0); Move(Bone.LowR, squint, 0, 0);
        float inner = brow * .45f - slant * .42f, outer = brow * .4f + slant * .22f; Move(Bone.InnerL, inner, 0, -MathF.Max(0, slant) * .12f); Move(Bone.InnerR, inner, 0, MathF.Max(0, slant) * .12f); Move(Bone.Middle, inner * .8f, 0, 0); Move(Bone.OuterL, outer, 0, 0); Move(Bone.OuterR, outer, 0, 0);
        foreach (var eye in (ReadOnlySpan<Bone>)[Bone.EyeL, Bone.EyeR]) if (bones[(int)eye] is >= 0 and var i)
        {
            if (Eyes is { } to) Native.ara_instance_look(view.Root, i, to, .9f, 24 * Maths.Degrees); else Native.ara_instance_look(view.Root, i, to = default, 0, 0);
            Native.ara_instance_nudge(view.Root, i, default, Quaternion.CreateFromAxisAngle(Vector3.UnitX, gaze.X) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, gaze.Y));
        }
    }
}
