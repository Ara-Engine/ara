namespace Ara;

/// <summary>How a hand holds something: a bar that runs through the closed hand, in the space of the item. At is the middle of the bar where the hand is,
/// Along points out of the hand on the side of the thumb, Palm from the bar to the palm. The fingers close until they touch a bar this thick.</summary>
public readonly record struct Hold(Vector3 At, Vector3 Along, Vector3 Palm, float Radius = .018f)
{
    /// <summary>Where the tip of the index finger rests, such as on a trigger. Without it that finger closes like the others.</summary>
    public Vector3? Finger { get; init; }
    /// <summary>A hold between two others, for a hand that moves from one to the next.</summary>
    public static Hold Mix(in Hold a, in Hold b, float t) => new(Vector3.Lerp(a.At, b.At, t), Vector3.Lerp(a.Along, b.Along, t).Unit(b.Along), Vector3.Lerp(a.Palm, b.Palm, t).Unit(b.Palm), Maths.Lerp(a.Radius, b.Radius, t)) { Finger = t < .5f ? a.Finger : b.Finger };
}

/// <summary>Both hands of a figure on what it holds: a rifle, a tool, a wheel, a rail. Put it next to the Animator, say where the handles are and move the item.
/// Arms, wrists and every finger follow.</summary>
[Menu("Gameplay", "hand")]
public sealed class Grip : Component
{
    [Hide] public Node? Item { get; set; }
    /// <summary>What each hand holds. The ones given here fit a pistol grip at the origin and a handle in front of it. Null leaves a hand to the animation.</summary>
    [Hide] public Hold? Right { get; set; } = new(new(0, -.045f, -.012f), new(0, .97f, .24f), new(1, 0, -.35f), .0185f);
    [Hide] public Hold? Left { get; set; } = new(new(0, -.012f, .30f), new(0, 1, .14f), new(-.9f, 0, -.45f), .0145f);
    /// <summary>0 leaves a hand to the animation.</summary>
    [Range(0, 1)] public float RightWeight { get; set; } = 1;
    [Range(0, 1)] public float LeftWeight { get; set; } = 1;
    /// <summary>Where the elbows go, relative to the figure.</summary>
    public Vector3 RightElbow { get; set; } = new(.75f, .8f, -.1f);
    public Vector3 LeftElbow { get; set; } = new(-.7f, .5f, .1f);
    Hand? right, left; Model? made;
    public override void LateFrame()
    {
        if (Get<Animator>() is not { } a || Get<ModelView>() is not { Model: { } model } view) return;
        if (made != model) { made = model; right = Hand.Of(model, "R"); left = Hand.Of(model, "L"); }
        Take(a, view, right, Right, RightWeight, RightElbow); Take(a, view, left, Left, LeftWeight, LeftElbow);
    }
    void Take(Animator a, ModelView view, Hand? hand, Hold? hold, float weight, Vector3 elbow)
    {
        if (hand == null) return;
        if (Item is not { Alive: true } it || hold is not { } h || weight <= 0) { a.Reach(hand.Bone, default, 0); return; }
        hand.Close(h); var turn = it.Rotation * hand.Turn; a.Place(hand.Bone, it.ToWorld(h.At) - Vector3.Transform(hand.Middle, turn), turn, weight, elbow); hand.Send(view, weight);
    }
    public override void Stop() { if (Get<Animator>() is { } a) foreach (var h in (Hand?[])[right, left]) if (h != null) a.Reach(h.Bone, default, 0); }
}

/// <summary>Keeps a node in the fist or on the forearm of a figure. ModelView.Hold and Strap make it.</summary>
public sealed class Held : Component
{
    [Hide] public ModelView? View { get; set; }
    public bool Left { get; set; }
    /// <summary>On the forearm like a shield, not in the hand.</summary>
    public bool Strapped { get; set; }
    /// <summary>The other hand closes around it as well. Bringing it there is up to the movement.</summary>
    public bool Both { get; set; }
    /// <summary>How thick the handle is.</summary>
    [Range(.01f, .08f)] public float Thick { get; set; } = .032f;
    /// <summary>Turns the item in the fist, in degrees: positive lifts the point of a sword that hangs down.</summary>
    [Range(-90, 90)] public float Tilt { get; set; }
    protected internal override bool InEditor => true;
    Hand? hand, other; ModelView.Handle? bone; Model? made;
    public override void LateFrame()
    {
        if (View is not { Alive: true, Model: { } model } view) return;
        if (made != model) { made = model; string side = Left ? "L" : "R"; hand = Hand.Of(model, side); other = Both ? Hand.Of(model, Left ? "R" : "L") : null; bone = view.Part(Strapped ? $"Bip01 {side} Forearm" : $"Bip01 {side} Hand"); if (hand == null) Log.Warn($"{model.Source} has no hand to hold {Node.Name} with"); }
        if (hand == null || bone == null || !Matrix4x4.Decompose(bone.World, out var size, out var turn, out var at)) return;
        Node.LocalScale = size;
        if (Strapped)
        {
            Vector3 outward = Vector3.Transform(hand.Back, turn), elbow = Vector3.Transform(hand.Elbow, turn), up = Vector3.Transform(Vector3.UnitY, view.Node.Rotation) + elbow * .35f;
            up = (up - outward * Vector3.Dot(up, outward)).Unit(elbow); Node.Rotation = Maths.Look(outward, up); Node.Position = at + (elbow * hand.Reach * -.62f + outward * .05f * hand.Size) * size.X; return;
        }
        hand.Close(new(default, Vector3.UnitY, new(Left ? -1 : 1, 0, -.12f), Thick / 2)); hand.Send(view, 1); if (other != null) { other.Close(new(default, Vector3.UnitY, new(Left ? 1 : -1, 0, -.12f), Thick / 2)); other.Send(view, 1); }
        var item = turn * Quaternion.Conjugate(hand.Turn); Node.Position = at + Vector3.Transform(hand.Middle, turn) * size; Node.Rotation = Tilt == 0 ? item : item * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -Tilt * Maths.Degrees);
    }
}

/// <summary>The bones of one hand, and how they lie when it holds a bar.</summary>
sealed unsafe class Hand
{
    public readonly string Bone;
    /// <summary>The hand in the space of the item, and the middle of the bar in the space of the hand.</summary>
    public Quaternion Turn; public Vector3 Middle;
    readonly int[] joints = new int[15]; readonly Quaternion[] turns = new Quaternion[15], rest = new Quaternion[5];
    readonly Vector3[] at = new Vector3[5]; readonly float[,] length = new float[5, 3];
    readonly Vector3 bone, bend, ahead, palm, side; readonly float hand; // along every finger bone, its axis; where the fingers point, where the palm faces, where the thumb is
    Hold closed; bool any;
    /// <summary>In the space of the forearm: where the back of the hand faces, and the way to the elbow. Reach is how long the forearm is.</summary>
    public readonly Vector3 Back, Elbow; public readonly float Reach;
    /// <summary>1 for a grown person, more for an ogre.</summary>
    public readonly float Size;
    const float Usual = .095f; readonly float flesh; readonly float[] thick; // from the bones of the palm to its skin, and of each finger
    static readonly float[] most = [92, 105, 72];

    public static Hand? Of(Model model, string which) { try { return new(model, which); } catch (KeyNotFoundException) { return null; } }
    Hand(Model model, string which)
    {
        Bone = $"Bip01 {which} Hand"; Model.Part Part(string n) => model.Find(n) ?? throw new KeyNotFoundException(n); var wrist = Part(Bone);
        for (int f = 0; f < 5; ++f)
        {
            var p = new Model.Part[3]; for (int j = 0; j < 3; ++j) { p[j] = Part($"Bip01 {which} Finger{f}{(j > 0 ? j : "")}"); joints[f * 3 + j] = p[j].Index; if (j > 0 && f > 0) bend += new Vector3(p[j].Rotation.X, p[j].Rotation.Y, p[j].Rotation.Z) * MathF.Sign(p[j].Rotation.W); }
            at[f] = p[0].Position; rest[f] = p[0].Rotation; bone += p[1].Position; for (int j = 0; j < 2; ++j) length[f, j] = p[j + 1].Position.Length(); length[f, 2] = length[f, 1] * .86f;
        }
        bone = bone.Unit(); bend = (bend - bone * Vector3.Dot(bend, bone)).Unit();
        side = (at[1] - at[4]).Unit(); ahead = (at[1] + at[2] + at[3] + at[4]) / 4; ahead = (ahead - side * Vector3.Dot(ahead, side)).Unit();
        var axis = Vector3.Zero; for (int f = 1; f < 5; ++f) axis += Vector3.Transform(bend, rest[f]); // fingers turn around this
        palm = Vector3.Cross(axis, ahead); palm = (palm - side * Vector3.Dot(palm, side)).Unit(); hand = Vector3.Dot(Vector3.Cross(ahead, palm), side) > 0 ? 1 : -1;
        Size = Math.Clamp(at[2].Length() / Usual, .5f, 3); flesh = .021f * Size; thick = [.0098f * Size, .009f * Size, .008f * Size]; Reach = wrist.Position.Length(); Elbow = -wrist.Position.Unit(); Back = Vector3.Transform(-palm, wrist.Rotation); Back = (Back - Elbow * Vector3.Dot(Back, Elbow)).Unit();
    }
    static Quaternion Basis(Vector3 a, Vector3 b, Vector3 toA, Vector3 toB) // both pairs stand at right angles
    {
        Vector3 c = Vector3.Cross(a, b), toC = Vector3.Cross(toA, toB);
        Matrix4x4 from = new(a.X, a.Y, a.Z, 0, b.X, b.Y, b.Z, 0, c.X, c.Y, c.Z, 0, 0, 0, 0, 1), to = new(toA.X, toA.Y, toA.Z, 0, toB.X, toB.Y, toB.Z, 0, toC.X, toC.Y, toC.Z, 0, 0, 0, 0, 1);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(Matrix4x4.Transpose(from) * to));
    }
    static Quaternion Arc(Vector3 a, Vector3 b) { var c = Vector3.Cross(a, b); return Quaternion.Normalize(new(c, 1 + Vector3.Dot(a, b))); }

    public void Close(in Hold h)
    {
        if (any && h == closed) return;
        (closed, any) = (h, true);
        Vector3 along = h.Along.Unit(Vector3.UnitY), facing = -(h.Palm - along * Vector3.Dot(h.Palm, along)).Unit(Vector3.UnitX), forward = Vector3.Cross(facing, along) * hand;
        Turn = Basis(ahead, palm, forward, facing);
        float x = 0, z = 0; for (int f = 1; f < 5; ++f) x += Vector3.Dot(at[f], ahead) / 4; z = (Vector3.Dot(at[2], side) + Vector3.Dot(at[3], side)) / 2;
        var bar = new Vector2(x - .021f * Size, flesh + h.Radius); Middle = ahead * bar.X + palm * bar.Y + side * z; var axis = Vector3.Cross(ahead, palm);
        for (int f = 1; f < 5; ++f)
        {
            if (f == 1 && h.Finger is { } tip) { Chain(1, Middle + Vector3.Transform(tip - h.At, Quaternion.Conjugate(Turn)), -palm); continue; }
            // Bone by bone: turn until it lies against the bar
            var p = new Vector2(Vector3.Dot(at[f], ahead), Vector3.Dot(at[f], palm)); float angle = 0;
            for (int j = 0; j < 3; ++j)
            {
                var d = bar - p; float r = h.Radius + thick[j], far = d.Length(), wish = far > r ? MathF.Atan2(d.Y, d.X) - MathF.Asin(r / far) : angle + 2; if (wish < angle - 1.5f) wish += MathF.Tau;
                float turn = Math.Clamp(wish - angle, -.12f, most[j] * Maths.Degrees); angle += turn; p += new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * length[f, j];
                turns[f * 3 + j] = j > 0 ? Quaternion.CreateFromAxisAngle(bend, turn) : Quaternion.CreateFromAxisAngle(axis, turn) * Arc(Vector3.Transform(bone, rest[f]), ahead) * rest[f];
            }
        }
        // The thumb comes round the other side and lies over the fingers
        float around = 128 * Maths.Degrees, out1 = h.Radius + thick[2]; var over = ahead * (bar.X + MathF.Cos(around) * out1) + palm * (bar.Y + MathF.Sin(around) * out1) + side * (Vector3.Dot(at[0], side) * .45f);
        Chain(0, over, (at[0] + over) / 2 - (ahead * bar.X + palm * bar.Y + side * Vector3.Dot(over, side)));
    }
    /// <summary>Three bones from their root to a point, both joints bent the same, bulging outward.</summary>
    void Chain(int f, Vector3 to, Vector3 outward)
    {
        var d = to - at[f]; float far = d.Length(), low = 0, high = 1.75f; var line = d.Unit(ahead); outward = (outward - line * Vector3.Dot(outward, line)).Unit(-palm);
        Vector2 End(float k) => new(length[f, 0] + length[f, 1] * MathF.Cos(k) + length[f, 2] * MathF.Cos(2 * k), length[f, 1] * MathF.Sin(k) + length[f, 2] * MathF.Sin(2 * k));
        for (int i = 0; i < 18; ++i) { float k = (low + high) / 2; if (End(k).Length() > far) low = k; else high = k; }
        float bent = (low + high) / 2; var e = End(bent); float lift = MathF.Atan2(e.Y, e.X); var first = line * MathF.Cos(lift) + outward * MathF.Sin(lift); var inward = line * MathF.Sin(lift) - outward * MathF.Cos(lift);
        turns[f * 3] = Basis(bone, bend, first, Vector3.Cross(first, inward)); for (int j = 1; j < 3; ++j) turns[f * 3 + j] = Quaternion.CreateFromAxisAngle(bend, bent);
    }
    public void Send(ModelView view, float weight) { fixed (int* n = joints) fixed (Quaternion* q = turns) Native.ara_instance_turn(view.Root, n, q, 15, weight); }
}
