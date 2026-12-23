namespace Ara;

/// <summary>
/// Puts the feet of a figure on the ground under them: on slopes and stairs, still while they stand, and with small steps when it turns on the spot.
/// The body sinks where a leg would be too short, leans into curves, and the legs turn towards the way it goes while the chest looks ahead.
/// Gait adds it by itself. It works for two legs and for four.
/// </summary>
[Menu("Visual", "footprints")]
public sealed unsafe class Feet : Component
{
    /// <summary>How far up or down a foot may go to find the ground, in metres.</summary>
    [Range(0, 1)] public float Height { get; set; } = .4f;
    /// <summary>How much it leans into curves and against its own speed. 0 stays upright.</summary>
    [Range(0, 2)] public float Lean { get; set; } = 1;
    /// <summary>Turns the legs towards the way it goes when that is not where it looks. Off for a figure with movements of its own to the sides.</summary>
    public bool Sideways { get; set; } = true;
    /// <summary>Further away from the camera nobody sees it, and it costs nothing.</summary>
    public float Distance { get; set; } = 40;

    struct Foot
    {
        public Vector3 off, held; public float up, turn, heldTurn, lift, step; public Vector3 normal, from; public float fromTurn; public bool planted, toe, known;
    }
    readonly Foot[] feet = new Foot[4]; Model? of; int hips = -1, legs; int[] back = []; float leg, on, sink, lag, way, roll, pitch, wait; Vector3 before, went; bool active, reversed;
    static readonly uint ground = Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris);

    public override void Start() { if (Get<Animator>() is { } a) a.feet = this; }
    protected override void Toggled(bool on) { if (Get<Animator>() is { } a) a.feet = this; }
    public override void Stop() { if (Get<Animator>() is { } a && a.feet == this) { a.feet = null; if (a.Root != 0) Release(a.Root); } }
    /// <summary>Something else has the legs now, such as sitting or swimming.</summary>
    internal bool Off;
    /// <summary>The way it goes is behind it, so that it walks backwards.</summary>
    internal bool Backwards(Vector3 going) { if (new Vector2(going.X, going.Z).Length() < .2f) return reversed; float a = MathF.Abs(MathF.Atan2(going.X, going.Z)) / Maths.Degrees; return reversed = Sideways && (reversed ? a > 80 : a > 105); }

    void Learn(Model model)
    {
        of = model; legs = model.Legs.Length; hips = -1; back = []; if (legs == 0) return; var parts = model.Parts;
        List<int> Up(int n) { var l = new List<int>(); for (; n >= 0; n = parts[n].Parent) l.Add(n); return l; }
        hips = model.PartOf(Bone.Hips)?.Index ?? Up(model.Legs[0].Hip).Skip(1).LastOrDefault(n => parts[n].Matrix.Translation.Y > .01f); // the whole body of an animal, with its rump
        if (model.Human) { var list = Up((model.PartOf(Bone.UpperChest) ?? model.PartOf(Bone.Neck) ?? model.PartOf(Bone.Head)!).Index); var thighs = Up(model.Legs[0].Hip); back = [.. list.TakeWhile(n => n != hips && !thighs.Contains(n))]; }
        Vector3 At(int n) => parts[n].Matrix.Translation; var a = model.Legs[0]; leg = Vector3.Distance(At(a.Hip), At(a.Knee)) + Vector3.Distance(At(a.Knee), At(a.Foot));
        Array.Clear(feet);
    }
    void Release(ulong root)
    {
        if (!active || of == null) return; active = false; on = 0; Array.Clear(feet); sink = lag = way = roll = pitch = 0;
        foreach (var l in of.Legs) Native.ara_instance_ik(root, l.Foot, default, default, default, 0, 0);
        Native.ara_instance_nudge(root, hips, default, Quaternion.Identity); foreach (int b in back) Native.ara_instance_nudge(root, b, default, Quaternion.Identity);
    }

    /// <summary>Between the pose of the clips and everything that reaches for something.</summary>
    internal void Solve(Animator figure, ModelView view, Model model)
    {
        if (of != model) Learn(model); if (legs == 0) return;
        var root = view.Root; float dt = Time.Delta, size = MathF.Max(.01f, new Vector3(Node.Matrix.M21, Node.Matrix.M22, Node.Matrix.M23).Length());
        bool near = Vector3.DistanceSquared(Camera.Eye.at, Node.Position) < Distance * Distance * MathF.Max(1, size * size);
        bool stands = Enabled && !Off && figure.Grounded && near && Get<Ragdoll>()?.Limp != true; if (!stands && (on <= .01f || !near)) { Release(root); return; }
        if (dt <= 0 && active) return;
        var here = Node.Position; var body = Node.Above<Character>(); float reach = leg * size;
        if (!active || Vector3.Distance(here, before) > 2 + 60 * dt) { active = true; Array.Clear(feet); before = here; lag = 0; went = default; }
        on = Maths.Toward(on, stands ? 1 : 0, dt * 6); var going = figure.Going; float speed = new Vector2(going.X, going.Z).Length(); bool still = speed < .25f; Matrix4x4.Invert(Node.Matrix, out var inverse);

        // Steps of a stair lift the body all at once. It follows softly, while the feet stand where they are
        var moved = here - before; before = here;
        if (body != null && stands) { var n = body.GroundNormal; float slope = n.Y > .3f ? -(n.X * moved.X + n.Z * moved.Z) / n.Y : 0, jump = moved.Y - slope; if (MathF.Abs(jump) > .012f * size && MathF.Abs(jump) < .6f * size) lag -= jump; }
        lag = Math.Clamp(Maths.Damp(lag, 0, 9, dt), -.45f * reach, .45f * reach);

        // Legs towards the way it goes
        float want = 0; if (Sideways && !still && model.Human) { want = MathF.Atan2(going.X, going.Z) / Maths.Degrees; if (reversed) want = want > 0 ? want - 180 : want + 180; want = Math.Clamp(want, -72, 72) * Maths.Smooth(.25f, .9f, speed); }
        way = Maths.Damp(way, want, 9, dt);
        // Into the curve, and against the change of speed
        var pace = new Vector3(going.X, 0, going.Z); var push = dt > 0 ? (pace - went) / dt : default; went = pace; float turning = Math.Clamp(figure.Turning, -240, 240) * Maths.Degrees, up = 0;
        if (body != null && !still) { var n = Vector3.TransformNormal(body.GroundNormal, inverse); up = n.Y > .3f ? -n.Z / n.Y : 0; }
        bool two = model.Human; float bend = two ? 1 : .4f;
        roll = Maths.Damp(roll, Math.Clamp(MathF.Atan(going.Z * turning / 9.8f) / Maths.Degrees * .55f, -13, 13) * Lean * bend, 6, dt);
        pitch = Maths.Damp(pitch, two ? Math.Clamp(Math.Clamp(push.Z * .5f, -5, 6) + up * 16 * Maths.Clamp01(speed / 2), -9, 11) * Lean : 0, 5, dt);

        var list = model.Legs; Span<int> nodes = stackalloc int[12]; Span<Matrix4x4> pose = stackalloc Matrix4x4[13];
        for (int i = 0; i < legs; ++i) (nodes[i * 3], nodes[i * 3 + 1], nodes[i * 3 + 2]) = (list[i].Hip, list[i].Foot, list[i].Toe >= 0 ? list[i].Toe : list[i].Foot);
        fixed (int* n = nodes) fixed (Matrix4x4* p = pose) { Native.ara_instance_bare(root, n, legs * 3, p); int h = hips; Native.ara_instance_bare(root, &h, 1, p + 12); }
        var middle = pose[12].Translation; var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, way * Maths.Degrees); Vector3 Turned(Vector3 p) => way == 0 ? p : middle + Vector3.Transform(p - middle, turn);
        float yaw = MathF.Atan2(Node.Forward.X, Node.Forward.Z) / Maths.Degrees, lowest = 0; Vector3 pulled = default; bool stepping = false; for (int i = 0; i < legs; ++i) stepping |= feet[i].step > 0; wait -= dt;
        Span<Vector3> goal = stackalloc Vector3[4];
        for (int i = 0; i < legs; ++i)
        {
            ref var f = ref feet[i]; var l = list[i]; Vector3 ankle = Turned(pose[i * 3 + 1].Translation), toe = Turned(pose[i * 3 + 2].Translation);
            float high = ankle.Y - model.Parts[l.Foot].Matrix.Translation.Y, tip = l.Toe >= 0 ? toe.Y - model.Parts[l.Toe].Matrix.Translation.Y : high; f.lift = MathF.Max(0, MathF.Min(high, tip)) * size;
            var clip = Vector3.Transform(ankle, Node.Matrix); bool onToe = l.Toe >= 0 && tip < high; var touch = onToe ? Vector3.Transform(toe, Node.Matrix) : clip;
            bool down = stands && f.lift < (f.planted ? .05f : .03f) * reach;
            if (!f.known) { f.known = true; f.normal = Vector3.UnitY; f.planted = false; f.off = default; }
            if (f.step > 0)
            {
                // A step on the spot: up, over and down where the clip has the foot now
                f.step = MathF.Min(1, f.step + dt / .3f); float k = Maths.Smooth(0, 1, f.step); f.off = f.from * (1 - k); f.turn = f.fromTurn * (1 - k); f.lift += MathF.Sin(f.step * MathF.PI) * .11f * reach;
                if (f.step >= 1 || !still) { f.step = 0; f.planted = false; wait = .05f; }
            }
            else if (down)
            {
                if (!f.planted || f.toe != onToe) { f.held = touch + f.off; if (!f.planted) f.heldTurn = yaw + f.turn; f.planted = true; f.toe = onToe; }
                f.off = (f.held - touch).Flat(); f.turn = Maths.AngleDelta(yaw * Maths.Degrees, f.heldTurn * Maths.Degrees) / Maths.Degrees; float far = f.off.Length();
                if (still && two && !stepping && wait <= 0 && (far > .16f * reach || MathF.Abs(f.turn) > 32)) { f.step = .001f; f.from = f.off; f.fromTurn = f.turn; stepping = true; }
                float most = (still ? .45f : .3f) * reach; if (far > most) { f.off *= most / far; f.held = touch + f.off; } if (MathF.Abs(f.turn) > 60) { f.turn = MathF.CopySign(60, f.turn); f.heldTurn = yaw + f.turn; }
            }
            else { f.planted = false; f.off = Maths.Damp(f.off, default, 11, dt); f.turn = Maths.Damp(f.turn, 0, 11, dt); }

            // The ground under the middle of the foot, against the level its node stands on
            var spot = clip + f.off; var flat = Vector3.Transform(ankle with { Y = 0 }, Node.Matrix); var ahead = (Vector3.Transform(toe, Node.Matrix) - clip).Flat() * .5f; float level = 0; var normal = Vector3.UnitY; bool found = false;
            void Feel(Vector3 at) { if (Physics.Ray(new(at.X, flat.Y + Height * 1.3f * size, at.Z), -Vector3.UnitY, out var hit, Height * 2.5f * size, ground) && hit.Normal.Y > .45f) { float g = hit.Point.Y - flat.Y; if (!found || g > level) { level = g; normal = hit.Normal; } found = true; } }
            Feel(spot + ahead); if (!f.planted && !still) Feel(spot + ahead + Vector3.TransformNormal(pace, Node.Matrix) * .09f);
            if (!found) { level = 0; normal = Vector3.Normalize(new Vector3(Node.Matrix.M21, Node.Matrix.M22, Node.Matrix.M23)); }
            level = Math.Clamp(level, -Height * size, Height * size); f.up = Maths.Damp(f.up, level, f.planted ? 22 : 16, dt); f.normal = Vector3.Normalize(Maths.Damp(f.normal, normal, 14, dt));
            float flatness = Maths.Smooth(.2f * reach, .04f * reach, f.lift), extra = f.step > 0 ? MathF.Sin(f.step * MathF.PI) * .11f * reach : 0;
            goal[i] = Vector3.Lerp(clip, spot + Vector3.UnitY * (f.up + extra), on); if (f.planted || f.step > 0) pulled += f.off / legs;
            // How far the body has to come down for this leg
            var hip = Vector3.Transform(Turned(pose[i * 3].Translation), Node.Matrix) + Vector3.UnitY * lag; float full = MathF.Max(leg * .985f, MathF.Min(leg * .9995f, Vector3.Distance(pose[i * 3].Translation, pose[i * 3 + 1].Translation))) * size, side = (goal[i] - hip).Flat().Length();
            if (i < 2 || !two) lowest = MathF.Max(lowest, hip.Y - goal[i].Y - MathF.Sqrt(MathF.Max(0, full * full - side * side)));
        }
        sink = Maths.Damp(sink, Math.Clamp(lowest, 0, .4f * reach), lowest > sink ? 18 : 8, dt);
        if (!two && legs == 4) { float front = (feet[2].up + feet[3].up) / 2, rear = (feet[0].up + feet[1].up) / 2, length = MathF.Abs(model.Parts[list[2].Hip].Matrix.Translation.Z - model.Parts[list[0].Hip].Matrix.Translation.Z) * size; pitch = -MathF.Atan2(front - rear, MathF.Max(.1f, length)) / Maths.Degrees; }

        // The body: down, over the feet, and leaning from the ground up
        float tall = middle.Y; var shift = still ? Vector3.TransformNormal(pulled, inverse) * .4f : default;
        var lean = Quaternion.CreateFromYawPitchRoll(0, pitch * on * Maths.Degrees, -roll * on * Maths.Degrees); var hang = Vector3.Transform(Vector3.UnitY * tall, lean) - Vector3.UnitY * tall; if (!two) hang = default;
        var whole = Quaternion.Normalize(lean * Quaternion.CreateFromAxisAngle(Vector3.UnitY, way * on * Maths.Degrees)); // first the turn, then the lean
        Native.ara_instance_nudge(root, hips, (shift + hang) * on + Vector3.UnitY * ((lag - sink) * on / size), whole);
        if (back.Length > 0) { var against = Quaternion.CreateFromYawPitchRoll(-way * on / back.Length * Maths.Degrees, 0, roll * on * .5f / back.Length * Maths.Degrees); foreach (int b in back) Native.ara_instance_nudge(root, b, default, against); }
        var undo = Quaternion.Conjugate(whole); var facing = Node.Rotation;
        for (int i = 0; i < legs; ++i)
        {
            ref var f = ref feet[i]; if (figure.Reaches(list[i].Foot)) continue;
            float lying = Maths.Smooth(.2f * reach, .04f * reach, f.lift) * on; var tilt = Maths.Arc(Vector3.UnitY, Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, f.normal, lying)));
            var inWorld = tilt * Quaternion.CreateFromAxisAngle(Vector3.UnitY, f.turn * on * Maths.Degrees); var inModel = Quaternion.Conjugate(facing) * inWorld * facing;
            var by = Quaternion.Normalize(inModel * Quaternion.CreateFromAxisAngle(Vector3.UnitY, way * on * Maths.Degrees) * undo);
            Native.ara_instance_ik(root, list[i].Foot, goal[i], default, new(by.X, by.Y, by.Z, by.W), 0, 1);
        }
    }
}
