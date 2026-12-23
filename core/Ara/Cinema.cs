namespace Ara;

/// <summary>
/// Plays a Film. Film.Play makes one for a cutscene; put it on a node yourself for something that belongs to a place, such as a lift, a crane or a gate:
/// the film then finds the parts by their names below that node, and places in it are counted from there.
/// </summary>
[Menu("Gameplay", "clapperboard")]
public sealed unsafe class Cinema : Component
{
    public Film? Film { get; set { field = value; reels = null; } }
    /// <summary>Plays as soon as it starts.</summary>
    public bool Auto { get; set; } = true;
    public bool Loop { get; set; }
    public float Speed { get; set; } = 1;
    /// <summary>Where it is, in seconds.</summary>
    [Hide] public float Now { get; private set; }
    [Hide] public bool Playing { get; private set; }
    /// <summary>How black the picture is, from 0 to 1. Films fade with it: "Film.Black".</summary>
    [Hide] public float Black { get; set; }
    /// <summary>It has ended, was skipped, or was taken away.</summary>
    public event Action? Done;
    /// <summary>The one that has the picture now.</summary>
    internal static Cinema? Main { get; private set; }
    internal bool once;

    readonly List<(string name, Action act)> calls = [];
    /// <summary>Do something when an event of the film comes. If it is skipped, all that are left come at once.</summary>
    public Cinema On(string name, Action act) { calls.Add((name, act)); return this; }

    // ---- what is on
    /// <summary>One track at work.</summary>
    internal sealed class Reel
    {
        public required Track Of; public Node? Who; public Knob? Knob; public bool Begun, Missing; public Vector3 At; public Quaternion Turn; public Vector4 Value; public Animator? Figure; public Face? Face; public bool Person; public Voice? Voice; public int Shot = -1, Clip = -1; public string Name = "";
    }
    internal List<Reel>? reels; readonly List<Component> asleep = []; readonly List<Body> held = [];
    Camera? eye; float bars, hold, hint, leaving, away; bool jumping;
    internal List<Reel> Reels => reels ??= Film == null ? [] : [.. Film.Tracks.Where(t => !t.Off && t.Cues.Count > 0).OrderBy(t => t.Kind is TrackKind.Move or TrackKind.Value ? 0 : 1).Select(t => { t.Sort(); return new Reel { Of = t }; })];
    bool Pictured => Reels.Exists(r => r.Of.Kind == TrackKind.Camera);

    public override void Start() { if (Auto) Play(); }
    /// <summary>Play from the start, or from a time in seconds.</summary>
    public void Play(float from = 0)
    {
        Quiet(); reels = null; Now = from; Playing = true; jumping = false; leaving = hold = hint = away = Black = 0; bars = 0;
        if (Pictured)
        {
            Main = this; var (at, turn) = Camera.Main is { Alive: true } c ? (c.Node.Position, c.Node.Rotation) : Camera.Eye;
            foreach (var r in Reels) if (r.Of.Kind == TrackKind.Camera) { (r.At, r.Turn, r.Begun) = (at, turn, true); if (r.Of.Cues[0] is { Cut: true, At: < .1f }) bars = 1; }
        }
        Set(Now); Tell(from <= 0 ? -1 : from, Now);
    }
    /// <summary>End it where it is. Nothing else in it happens.</summary>
    public void End() { if (Playing) Finish(); }
    /// <summary>Go to the end: everything is where the film would leave it, and all events that are left have come.</summary>
    public void Skip()
    {
        if (!Playing) return; float from = Now; Now = Film!.Length; foreach (var r in Reels) r.Voice?.Stop(.2f); jumping = true; Set(Now); Tell(from, Now, false); jumping = false; Black = 0; if (Playing) Finish();
    }
    void Finish()
    {
        Playing = false; bool mine = Main == this; if (mine) Main = null; foreach (var r in Reels) { if (r.Of.Kind != TrackKind.Sound || r.Of.Cues.Exists(c => c.Length > 0)) r.Voice?.Stop(.3f); r.Face?.Hush(); r.Figure?.Ease(.3f); r.Figure?.Shown.Clear(); }
        Wake(); if (mine && Film?.Return > 0 && eye != null && !Black.Equals(1)) leaving = Film.Return; else Close(); var done = Done; Done = null; done?.Invoke();
    }
    void Close() { leaving = 0; if (eye is { Alive: true }) eye.Node.Destroy(); eye = null; if (once && Node.Alive && !Playing) Node.Destroy(); }
    void Quiet() { if (reels != null) foreach (var r in reels) r.Voice?.Stop(); Wake(); }
    public override void Stop() { if (Main == this) Main = null; Quiet(); if (eye is { Alive: true }) eye.Node.Destroy(); eye = null; Playing = false; }

    // ---- who is in it
    Node? Find(string path) => path is "" or "." ? Node : Node.Find(path) ?? World.Find(path);
    bool Ready(Reel r)
    {
        if (r.Begun && (r.Who is { Alive: true } || r.Of.Target == "" && r.Of.Kind == TrackKind.Value)) return true; if (r.Missing) return false;
        r.Who = Find(r.Of.Target);
        if (r.Who == null || r.Of.Kind == TrackKind.Value && (r.Knob = Knob.Find(r.Of.Target == "" && r.Of.Field.Split('.')[0] is "Weather" or "Picture" or "Time" or "Film" ? null : r.Who, r.Of.Field, this)) == null)
        { r.Missing = true; Log.Error(r.Who == null ? $"Film {Film?.Source}: there is nothing called {r.Of.Target}" : $"Film {Film?.Source}: {r.Of.Target} has no {r.Of.Field}"); return false; }
        r.Begun = true; r.At = r.Who.Position; r.Turn = r.Who.Rotation; r.Value = r.Knob?.Value ?? default; r.Figure = r.Who.Below<Animator>().FirstOrDefault(); r.Person = r.Figure != null; r.Name = r.Of.Name != "" ? r.Of.Name : r.Of.Target == "" ? "" : r.Who.Name;
        if (World.Playing && (r.Of.Kind == TrackKind.Move || r.Of.Kind == TrackKind.Act && r.Of.Cues.TrueForAll(c => c.Part == ""))) Sleep(r.Who);
        return true;
    }
    /// <summary>What would move it by itself waits until the film is over: its own code, walking, falling. How it looks goes on.</summary>
    void Sleep(Node n)
    {
        foreach (var c in n.Components) if (c.Enabled && c.hooks.Tick && c is not (Animator or Gait or Feet or Steps or Springs or Face or Speaker or Health or Cinema or ModelView or Light or Particles)) { c.Enabled = false; asleep.Add(c); }
        if (n.Get<Body>() is { Kind: BodyKind.Dynamic } b) { b.Kind = BodyKind.Kinematic; held.Add(b); }
    }
    void Wake()
    {
        foreach (var c in asleep) if (c.Alive) { if (c is ThirdPerson t) t.Heading = t.Yaw = t.Node.Angles.Y; else if (c is FirstPerson f) f.Yaw = f.Node.Angles.Y; c.Enabled = true; }
        foreach (var b in held) if (b.Alive) b.Kind = BodyKind.Dynamic; asleep.Clear(); held.Clear();
    }

    // ---- time
    public override void Tick()
    {
        if (!Playing || Film == null) { if (leaving > 0 && (leaving -= Time.Step) <= 0) Close(); return; }
        if (away > 0 && (away += Time.Step) > .3f) { Skip(); return; }
        float before = Now, length = Film.Length; Now += Time.Step * Speed;
        if (Now >= length && Loop && length > 0) { Tell(before, length); Now -= length; foreach (var r in Reels) r.Shot = r.Clip = -1; Set(Now); Tell(-1, Now); return; }
        Now = MathF.Min(Now, length); Set(Now); Tell(before, Now); if (Playing && Now >= length) Finish();
    }
    /// <summary>Everything that has a place or a value at this time.</summary>
    void Set(float time)
    {
        Settle(); foreach (var r in Reels)
        {
            int i = r.Of.Before(time); if (r.Of.Kind is TrackKind.Value && i < 0 && r.Of.Cues[0].At > time || i < 0) continue;
            if (r.Of.Kind == TrackKind.Value && Ready(r)) r.Knob!.Value = r.Of.Now(time);
            else if (r.Of.Kind == TrackKind.Move && Ready(r))
            {
                var (at, turn) = Stand(r, i, time); var n = r.Who!; bool jump = jumping || !World.Playing || r.Shot < 0 && Vector3.Distance(n.Position, at) > .4f || Vector3.Distance(n.Position, at) > MathF.Max(1, 90 * Time.Step * Speed); r.Shot = i;
                if (jump) n.Teleport(at, turn); else { n.Position = at; n.Rotation = turn; } if (n == Node) left = n.LocalPosition;
            }
        }
    }
    /// <summary>Everything that begins between two times.</summary>
    void Tell(float from, float to, bool heard = true)
    {
        foreach (var r in Reels)
        {
            if (r.Of.Kind is not (TrackKind.Event or TrackKind.Sound or TrackKind.Say)) continue;
            for (int i = 0; i < r.Of.Cues.Count; ++i)
            {
                var c = r.Of.Cues[i]; if (c.At <= from || c.At > to) continue;
                if (r.Of.Kind == TrackKind.Event) { foreach (var (name, act) in calls.ToArray()) if (name == c.Text) act(); if (!Playing) return; continue; }
                if (!heard || !Ready(r)) continue; var s = c.Sound != "" ? Sound.Pick(c.Sound) : null; bool somewhere = r.Of.Target != "";
                if (r.Of.Kind == TrackKind.Sound) { r.Voice = somewhere ? s?.Play(r.Who!.Position, c.Gain, c.Speed, 80) : s?.Play(c.Gain, c.Speed, Bus.Effects); continue; }
                if (somewhere && r.Who!.Below<Speaker>().FirstOrDefault() is { } speaker) { r.Voice = null; speaker.Speak(Language.Quiet(c.Text).ToString(), s, speaker.Mood); continue; }
                r.Voice = somewhere ? s?.Play(Head(r.Who!), c.Gain, c.Speed, 40, Bus.Voices) : s?.Play(c.Gain, c.Speed, Bus.Voices);
                if (somewhere) { r.Face ??= r.Who!.Below<Face>().FirstOrDefault() ?? (r.Figure?.Model is { } m && Face.Any(m) ? r.Figure.Node.Add<Face>() : null); r.Face?.Follow(c.Text, s, Time.Now, s?.Seconds ?? (c.Length > 0 ? MathF.Min(c.Length, Face.Length(c.Text)) : Face.Length(c.Text))); }
            }
        }
    }
    public override void Frame()
    {
        if (!Playing) return; float time = Now - (1 - Time.Blend) * Time.Step * Speed;
        foreach (var r in Reels)
        {
            if (r.Of.Kind == TrackKind.Act && r.Of.Before(time) >= 0 && Ready(r) && r.Figure != null) Act(r, time);
            else if (r.Voice != null && r.Of.Before(time) is >= 0 and var i && r.Of.Cues[i] is { Length: > 0 } c && r.Of.Kind == TrackKind.Sound) { float left = c.At + c.Length - time; r.Voice.Gain = c.Gain * Maths.Clamp01(left / MathF.Max(.01f, c.Fade)); if (left <= 0) { r.Voice.Stop(); r.Voice = null; } }
            if (r.Voice != null && r.Of.Target != "" && r.Who is { Alive: true } w) r.Voice.Position = r.Of.Kind == TrackKind.Say ? Head(w) : w.Position;
        }
        if (Main == this) Hands();
    }
    /// <summary>Hold a key to skip.</summary>
    void Hands()
    {
        hint = MathF.Max(0, hint - Time.Delta); if (Film is not { Skippable: true } || PauseMenu.Showing || away > 0) return;
        if (Input.AnyPressed() != null || Input.Pressed(Pad.A) || Input.Pressed(Pad.B)) hint = 2.5f;
        bool down = Input.Down(Key.Space) || Input.Down(Key.Enter) || Input.Down(Pad.A); hold = down ? hold + Time.Delta / .7f : MathF.Max(0, hold - Time.Delta * 4); if (hold >= 1) away = .001f;
    }

    // ---- places
    /// <summary>What places and turns of a cue are measured from.</summary>
    (Vector3 at, Quaternion turn) Space(Reel r, Cue c)
    {
        var (from, how) = c.On != "" && Find(c.On) is { } on && on != Node ? (on.Matrix, on.Rotation) : Here; return (c.Place is { } p ? Vector3.Transform(p, from) : r.At, c.Turn is { } t ? how * t : r.Turn);
    }
    /// <summary>Where its node stood before the film moved it, in its parent. A door that opens by its own film is measured from the closed door.</summary>
    (Vector3 at, Quaternion turn, Vector3 scale)? home; Vector3 left;
    (Matrix4x4 from, Quaternion how) Here => home is { } h ? (Matrix4x4.CreateScale(h.scale) * Matrix4x4.CreateFromQuaternion(h.turn) * Matrix4x4.CreateTranslation(h.at) * (Node.Parent?.Matrix ?? Matrix4x4.Identity), (Node.Parent?.Rotation ?? Quaternion.Identity) * h.turn) : (Node.Matrix, Node.Rotation);
    internal Vector3 In(Vector3 world) => Matrix4x4.Invert(Here.from, out var back) ? Vector3.Transform(world, back) : world;
    internal Quaternion In(Quaternion world) => Quaternion.Conjugate(Here.how) * world;
    void Settle()
    {
        bool own = false; foreach (var r in Reels) own |= r.Of.Kind == TrackKind.Move && (r.Who ?? Find(r.Of.Target)) == Node;
        if (!own) home = null; else if (home == null || Vector3.Distance(left, Node.LocalPosition) > .001f) home = (Node.LocalPosition, Node.LocalRotation, Node.LocalScale);
        left = Node.LocalPosition;
    }
    Vector3 Spot(Reel r, int i) => Space(r, r.Of.Cues[Math.Clamp(i, 0, r.Of.Cues.Count - 1)]).at;
    Vector3 Way(Reel r, int i, float time, float rest) => r.Of.Curve(i, time, rest, new(Spot(r, i - 1), 0), new(Spot(r, i), 0), new(Spot(r, i + 1), 0), new(Spot(r, i + 2), 0)).XYZ();
    static readonly uint floor = Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris);
    (Vector3, Quaternion) Stand(Reel r, int i, float time)
    {
        const float rest = .7f; var track = r.Of; var c = track.Cues[i]; var at = Way(r, i, time, rest); bool faces = track.Along || r.Person; Quaternion turn;
        if (!faces)
        {
            // Keeps how it was turned, or turns from one cue to the next
            var q = Space(r, c).turn; turn = q;
            if (track.Runs(i)) turn = Turned(r, i, time, rest);
        }
        else
        {
            turn = Heading(r, i); if (track.Runs(i))
            {
                float begin = c.At, end = track.Cues[i + 1].At, d = end - begin, soft = MathF.Min(.45f, d / 3); var next = track.Cues[i + 1].Turn != null ? Space(r, track.Cues[i + 1]).turn : (Quaternion?)null;
                if (Vector3.Distance(Spot(r, i), Spot(r, i + 1)) > .05f)
                {
                    float a = Math.Clamp(time - .05f, begin + .02f, end - .12f); var go = Way(r, i, a + .1f, rest) - Way(r, i, a, rest); if (r.Person) go = go.Flat();
                    if (go.LengthSquared() > 1e-8f) turn = Quaternion.Slerp(turn, Maths.Look(go), Maths.Smooth(0, soft, time - begin)); if (next is { } n) turn = Quaternion.Slerp(turn, n, Maths.Smooth(end - soft, end, time));
                }
                else if (next is { } n) turn = Quaternion.Slerp(turn, n, Maths.Smooth(begin, begin + MathF.Min(d, 1.2f), time));
            }
        }
        if (track.Ground && Physics.Ray(at + Vector3.UnitY * 1.2f, -Vector3.UnitY, out var hit, 12, floor, r.Who!.Get<Body>())) at.Y = hit.Point.Y;
        return (at, turn);
    }
    /// <summary>How somebody stands when a cue comes: as it says, or the way they came.</summary>
    Quaternion Heading(Reel r, int i)
    {
        var track = r.Of; if (track.Cues[i].Turn != null) return Space(r, track.Cues[i]).turn; const float rest = .7f; Vector3 go = default;
        if (track.Runs(i - 1)) { float end = track.Cues[i].At; go = Way(r, i - 1, end - .02f, rest) - Way(r, i - 1, end - .12f, rest); if (r.Person) go = go.Flat(); if (go.LengthSquared() < 1e-6f) return Heading(r, i - 1); return Maths.Look(go); }
        if (track.Runs(i)) { go = Way(r, i, track.Cues[i].At + .12f, rest) - Spot(r, i); if (r.Person) go = go.Flat(); if (go.LengthSquared() > 1e-6f) return Maths.Look(go); }
        return i > 0 ? Heading(r, i - 1) : r.Turn;
    }
    /// <summary>Turns through its neighbours as smoothly as places do.</summary>
    Quaternion Turned(Reel r, int i, float time, float rest) { Quaternion Q(int k) => Space(r, r.Of.Cues[Math.Clamp(k, 0, r.Of.Cues.Count - 1)]).turn; return Between(r.Of, i, time, rest, Q(i - 1), Q(i), Q(i + 1), Q(i + 2)); }
    static Quaternion Between(Track t, int i, float time, float rest, Quaternion before, Quaternion a, Quaternion b, Quaternion after)
    {
        static Vector4 Log(Quaternion from, Quaternion to) { var q = Quaternion.Conjugate(from) * to; if (q.W < 0) q = -q; var v = new Vector3(q.X, q.Y, q.Z); float s = v.Length(); return new(s < 1e-6f ? v * 2 : v * (2 * MathF.Atan2(s, q.W) / s), 0); }
        var way = Log(a, b); var v = t.Curve(i, time, rest, Log(a, before), default, way, way + Log(b, after)).XYZ(); float angle = v.Length(); return angle < 1e-6f ? a : Quaternion.Normalize(a * Quaternion.CreateFromAxisAngle(v / angle, angle));
    }

    // ---- figures
    void Act(Reel r, float time)
    {
        var figure = r.Figure!; if (figure.Model is not { } model) return; int i = r.Of.Before(time); float share = 1;
        // The one before is still there while this one comes in
        void One(Cue c, float share)
        {
            if (c.Text == "" || share <= 0) return; int clip = model.ClipIndex(c.Text); if (clip < 0 && model.Borrow()) clip = model.ClipIndex(c.Text); if (clip < 0) { if (!r.Missing) Log.Error($"Film {Film?.Source}: {r.Who?.Name} has no movement {c.Text}"); r.Missing = true; return; }
            float length = model.Clips[clip].Seconds, t = c.From + (time - c.At) * c.Speed; t = c.Loop ? (t % length + length) % length : Math.Clamp(t, 0, length); figure.Shown.Add((clip, t, share, c.Part == "" ? null : model.Mask(c.Part), c.Loop ? 1 : model.Clips[clip].Travel > model.Bounds.Size.Y * .35f ? 2 : 0));
        }
        var now = r.Of.Cues[i]; if (now.Fade > 0) share = Maths.Smooth(0, now.Fade, time - now.At); if (now.Length > 0) share *= 1 - Maths.Smooth(now.At + now.Length - now.Fade, now.At + now.Length, time);
        if (i > 0 && time - now.At < now.Fade && r.Of.Cues[i - 1] is var last && (last.Length <= 0 || last.At + last.Length >= now.At - .01f)) One(last, now.Text == "" ? 1 - share : 1);
        One(now, share);
    }

    // ---- the camera
    readonly Dictionary<Node, Vector3> heads = [];
    /// <summary>What a camera looks at: the head of a figure, the middle of everything else. The nodding of the head is left out.</summary>
    Vector3 Head(Node n, bool now = true)
    {
        var m = n.Matrix; Vector3 local; var view = n.Below<ModelView>().FirstOrDefault(v => v.Model != null);
        if (view == null) { if (n.Get<MeshView>()?.Mesh is not { } mesh) return n.Position; return n.ToWorld(mesh.Bounds.Center); }
        if (view.Model!.PartOf(Bone.Head) is not { } head) return view.Node.ToWorld(view.Model.Bounds.Center with { Y = view.Model.Bounds.Min.Y + view.Model.Bounds.Size.Y * .6f });
        if (view.Root == 0) return view.Node.ToWorld(head.Matrix.Translation); Matrix4x4 pose, root = view.Node.Matrix; Native.ara_instance_node(view.Root, head.Index, &root, &pose); local = pose.Translation + new Vector3(0, .07f, 0) * (view.Model.Bounds.Size.Y / 1.8f);
        if (!now && heads.TryGetValue(n, out var was)) local = Maths.Damp(was, local, 3.5f, Time.Delta); if (!now) heads[n] = local; return view.Node.ToWorld(local);
    }
    internal struct Lens { public Vector3 At; public Quaternion Turn; public float Fov, Focus, Aperture, Shake; public int Shot; }
    /// <summary>What the camera sees at a time. Null while the picture is still that of the game.</summary>
    internal Lens? Shoot(float time)
    {
        Reel? r = null; foreach (var x in Reels) if (x.Of.Kind == TrackKind.Camera) { r = x; break; }
        if (r == null) return null; const float rest = 1.1f; int i = r.Of.Before(time); if (i < 0) return null; var cues = r.Of.Cues; Cue C(int k) => cues[Math.Clamp(k, 0, cues.Count - 1)];
        Vector4 Glass(int k) { var c = C(k); return new(c.Fov, c.Focus, c.Aperture, c.Shake); } Vector4 Frame(int k) { var c = C(k); return new(c.Frame, c.Roll, 0); }
        var at = Way(r, i, time, rest); var glass = r.Of.Curve(i, time, rest, Glass(i - 1), Glass(i), Glass(i + 1), Glass(i + 2)); var frame = r.Of.Curve(i, time, rest, Frame(i - 1), Frame(i), Frame(i + 1), Frame(i + 2));
        int shot = i; while (shot > 0 && !cues[shot].Cut) --shot; if (shot != r.Shot) { heads.Clear(); r.Shot = shot; }
        float tan = MathF.Tan(glass.X * .5f * Maths.Degrees), focus = glass.Y, wide = (float)App.Width / Math.Max(1, App.Height);
        Quaternion Aim(int k)
        {
            var c = C(k); if (c.Look == "") return c.Turn == null && c.Place != null && k > 0 && !c.Cut ? Aim(k - 1) : Space(r, c).turn; if (Find(c.Look) is not { } who) return Space(r, c).turn;
            var d = Head(who, !World.Playing) - at; if (d.LengthSquared() < 1e-6f) return Quaternion.Identity; if (k == i && glass.Y <= .01f) focus = d.Length();
            // Look past it, so that it stands where it should in the picture
            float yaw = MathF.Atan2(d.X, d.Z), pitch = -MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()); yaw -= MathF.Atan(frame.X * tan * wide); pitch += MathF.Atan(frame.Y * tan); return Quaternion.CreateFromYawPitchRoll(yaw, pitch, 0);
        }
        var a = Aim(i); var turn = !r.Of.Runs(i) || C(i).Look != "" && C(i).Look == C(i + 1).Look ? a : Between(r.Of, i, time, rest, Aim(i - 1), a, Aim(i + 1), Aim(i + 2));
        if (frame.Z != 0) turn *= Maths.Angles(0, 0, frame.Z);
        if (glass.W > 0)
        {
            // A person holds it: slow drifting, breath, and a little trembling
            float s = glass.W; float N(int k, float f) => Noise.At(new Vector3(time * f, k * 7.3f + shot * 3.1f, f)); turn *= Maths.Angles((N(1, .35f) * .8f + N(2, 1.3f) * .35f + N(3, 4.1f) * .07f) * s, (N(4, .3f) * .9f + N(5, 1.1f) * .35f + N(6, 3.7f) * .07f) * s, N(7, .4f) * .6f * s);
            at += Vector3.Transform(new(N(8, .4f) * .03f * s, N(9, .5f) * .025f * s, 0), turn);
        }
        return new() { At = at, Turn = turn, Fov = glass.X, Focus = focus > 0 ? focus : 10, Aperture = glass.Z, Shake = glass.W, Shot = shot };
    }
    int shot = -1;
    public override void LateFrame()
    {
        if (!Playing && leaving <= 0 || Film == null || !Pictured) return;
        if (Shoot(MathF.Max(0, Now - (1 - Time.Blend) * Time.Step * Speed)) is not { } lens) { if (eye != null) eye.Enabled = false; return; }
        if (eye == null) { var n = World.Spawn("Film camera"); n.Helper = true; eye = n.Add<Camera>(c => c.Priority = 1000).Ready(); shot = -1; }
        eye.Enabled = true; if (lens.Shot != shot && Playing) { if (shot >= 0 || Reels.Find(r => r.Of.Kind == TrackKind.Camera)!.Of.Cues[lens.Shot].Cut) eye.Cut(); shot = lens.Shot; }
        if (leaving > 0)
        {
            // Back to the player's own view
            Camera? game = null; foreach (var c in World.All<Camera>()) if (c != eye && c is { running: true, started: true, Into: null } && (game == null || c.Priority >= game.Priority)) game = c;
            if (game != null) { float k = Maths.Smooth(0, 1, 1 - (leaving - Time.Blend * Time.Step) / Film.Return); lens.At = Vector3.Lerp(lens.At, game.Node.Position, k); lens.Turn = Quaternion.Slerp(lens.Turn, game.Node.Rotation, k); lens.Fov = Maths.Lerp(lens.Fov, game.Fov, k); lens.Aperture *= 1 - k; }
        }
        eye.Node.Position = lens.At; eye.Node.Rotation = lens.Turn; eye.Fov = lens.Fov; eye.Focus = lens.Focus; eye.Aperture = lens.Aperture;
    }

    // ---- on the screen
    internal string? Line(float time, out string who, out float shown)
    {
        who = ""; shown = 0; string? words = null; float newest = -1; foreach (var r in Reels)
        {
            if (r.Of.Kind != TrackKind.Say || r.Of.Before(time) is not (>= 0 and var i)) continue; var c = r.Of.Cues[i]; float t = time - c.At, length = Film.Lasts(r.Of, c); if (t > length || c.Text == "" || c.At <= newest) continue;
            newest = c.At; words = Language.Quiet(c.Text).ToString(); shown = MathF.Min(Maths.Smooth(0, .12f, t), Maths.Smooth(length, length - .2f, t)); who = r.Name != "" ? r.Name : r.Of.Name != "" ? r.Of.Name : r.Of.Target.Split('/')[^1]; who = Language.Quiet(who).ToString();
        }
        return words;
    }
    public override void Draw()
    {
        if (Main != this) return; float dt = App.FrameStep; int layer = Ui.Layer; Ui.Layer = 2; float w = Ui.Width, h = Ui.Height, high = MathF.Max(0, (h - w / 2.39f) / 2);
        bars = Maths.Toward(bars, Film!.Bars ? 1 : 0, dt / .6f); float bar = high * Maths.Smooth(0, 1, bars); if (bar > 0) { Ui.Box(new(0, 0, w, bar), Color.Black); Ui.Box(new(0, h - bar, w, bar), Color.Black); }
        float black = MathF.Max(Black, Maths.Clamp01(away / .25f)); if (black > 0) Ui.Box(Ui.Screen, Color.Black.Fade(black));
        if (Line(Now, out var who, out float shown) is { } words && away <= 0) Subtitle(words, who, shown, h - MathF.Max(high, 70) - 24);
        if (Film.Skippable && MathF.Max(hint, hold) > 0)
        {
            float k = MathF.Max(Maths.Clamp01(hint * 3), Maths.Clamp01(hold * 4)); var ink = Ui.Theme.Text.Fade(k); var at = new Vector2(w - 78, h - MathF.Max(high, 70) / 2); Ui.Circle(at, 15, Color.Black.Fade(.5f * k)); Ui.Arc(at, 15, 3, 0, 360, ink.Fade(.25f)); if (hold > 0) Ui.Arc(at, 15, 3.5f, 0, 360 * Maths.Clamp01(hold), ink);
            Ui.Icon("skip-forward", Rect.Around(at, 16, 16), 14, ink); Ui.Text(Input.UsingPad ? Language.Say("Hold A to skip") : Language.Say("Hold Space to skip"), at.X - 30, at.Y - 11, 20, ink, Align.Right);
        }
        Ui.Layer = layer;
    }
    /// <summary>Words at the bottom of the picture, with the name of who says them.</summary>
    internal static void Subtitle(string words, string who, float shown, float bottom)
    {
        Subtitles.Used = true; if (Subtitles.Size == 0) return; float size = 33 * Subtitles.Size, small = 22 * Subtitles.Size, wide = MathF.Min(1080, Ui.Width - 160), high = Ui.ParagraphHeight(words, wide, size, Font.Medium, 1.3f); var r = new Rect((Ui.Width - wide) / 2, bottom - high, wide, high);
        foreach (var (x, y, a) in ((float, float, float)[])[(0, 2, .85f), (1.5f, 1, .5f), (-1.5f, 1, .5f)]) Ui.Paragraph(words, r.Shift(x, y), size, Color.Black.Fade(a * shown), Align.Center, Font.Medium, 1.3f);
        Ui.Paragraph(words, r, size, Color.White.Fade(shown), Align.Center, Font.Medium, 1.3f); if (who == "") return;
        Ui.Text(who, Ui.Width / 2, r.Y - small * 1.4f + 1.5f, small, Color.Black.Fade(.8f * shown), Align.Center, Font.Strong); Ui.Text(who, Ui.Width / 2, r.Y - small * 1.4f, small, Ui.Theme.Accent.Fade(shown), Align.Center, Font.Strong);
    }

    // ---- in the editor
    /// <summary>Put everything where it is at this time, without playing. Back undoes it.</summary>
    internal void Preview(float time)
    {
        Now = time; Black = 0; foreach (var r in Reels) if (r.Begun && r.Of.Before(time) < 0) Restore(r); Set(time);
        foreach (var all in Reels.Where(r => r.Of.Kind is TrackKind.Act or TrackKind.Move or TrackKind.Say && Ready(r) && r.Figure?.Model != null).GroupBy(r => r.Figure!))
        {
            var f = all.Key; f.Shown.Clear(); if (all.FirstOrDefault(r => r.Of.Kind == TrackKind.Move && r.Of.Before(time) >= 0) is { } way) Walk(way, time); else Stand(f, time);
            foreach (var r in all) if (r.Of.Kind == TrackKind.Act && r.Of.Before(time) >= 0) Act(r, time); f.Show();
        }
    }
    static int Stand(Animator f, float time) { var m = f.Model!; if (m.ClipIndex("idle") < 0) m.Borrow(); int stand = m.ClipIndex("idle"); if (stand >= 0) f.Shown.Add((stand, time % m.Clips[stand].Seconds, 1, null, 1)); return stand; }
    /// <summary>Whoever is moved walks or runs, as it does by itself while the game runs.</summary>
    void Walk(Reel r, float time)
    {
        if (r.Figure!.Model is not { } m || r.Of.Before(time) < 0) return; int stand = Stand(r.Figure, time), walk = m.ClipIndex("walk"), run = m.ClipIndex("run"); if (stand < 0 || walk < 0) return;
        float gone = 0, speed = Vector3.Distance(Path(r.Of, time + .05f), Path(r.Of, time - .05f)) / .1f, start = r.Of.Cues[0].At; var last = Path(r.Of, start); int n = Math.Clamp((int)((time - start) * 12), 1, 400); for (int i = 1; i <= n; ++i) { var p = Path(r.Of, start + (time - start) * i / n); gone += (p - last).Flat().Length(); last = p; }
        void Add(int clip, float share) { if (clip < 0 || share <= 0) return; var c = m.Clips[clip]; r.Figure.Shown.Add((clip, gone / MathF.Max(.3f, c.Stride) % c.Seconds, share, null, 1)); }
        Add(walk, Maths.Smooth(.1f, 1, speed)); Add(run, Maths.Smooth(m.Clips[walk].Stride * 1.3f, run < 0 ? 99 : m.Clips[run].Stride, speed));
    }
    /// <summary>Where a track has something at a time, in the world.</summary>
    internal Vector3 Path(Track t, float time) { if (Reels.Find(r => r.Of == t) is not { } r) return Node.Position; if (!r.Begun && t.Kind == TrackKind.Move) Ready(r); int i = Math.Max(0, t.Before(time)); return Way(r, i, MathF.Max(time, t.Cues[0].At), t.Kind == TrackKind.Camera ? 1.1f : .7f); }
    void Restore(Reel r)
    {
        if (r.Who is not { Alive: true } n) return; if (r.Of.Kind == TrackKind.Move) n.Teleport(r.At, r.Turn); if (r.Knob != null) { r.Knob.Again(); r.Knob.Value = r.Value; } if (r.Of.Kind is TrackKind.Act or TrackKind.Move or TrackKind.Say && r.Figure is { } f) { f.Shown.Clear(); f.Show(); }
    }
    internal void Back() { if (reels == null) return; foreach (var r in reels) if (r.Begun) Restore(r); reels = null; home = null; heads.Clear(); }
}
