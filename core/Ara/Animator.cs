namespace Ara;

/// <summary>
/// Plays the animations of a ModelView with soft changes between them, and points hands, feet or the head at things in the world.
/// Play and Blend are for a figure with a few movements, Moves for one with many, and Gait does all of it for whoever walks around.
/// </summary>
[Menu("Visual", "film")]
public sealed unsafe class Animator : Component
{
    struct Playing { public int clip; public string name; public double time; public float speed, fade; public bool on, loop, additive, hold; public float[]? bones; public Action? done; }
    Playing main, over; Medley? mix; int[] mixed = []; float value;
    readonly Dictionary<int, (Vector3 target, Vector3 pole, Quaternion turn, bool exact, float weight)> reach = [];
    readonly Dictionary<int, (Vector3 target, float weight, float limit)> looks = [];
    /// <summary>Plays this when it starts. A person who is not told anything stands idle.</summary>
    public string Clip { get; set; } = "";
    public float Speed { get; set; } = 1;
    /// <summary>Animations played with Play and Overlay move the figure over the ground, instead of code. In Moves, each state decides for itself.</summary>
    public bool RootMotion { get; set; }
    /// <summary>States and what leads from one to another. Play and Overlay still work on top.</summary>
    public Moves? Moves { get; set { field = value; player = null; } }
    /// <summary>Name of the animation or state that has the most influence now.</summary>
    [Hide] public string Current => main.on ? main.name : mix != null ? "" : player is { Parts.Length: > 0 } p && p.Parts[0].Now >= 0 ? p.Parts[0].States[p.Parts[0].Now].Name : "";
    /// <summary>A moment of a movement has come, see Moves.On.</summary>
    public event Action<string>? Moment;
    ModelView? view; internal Player? player; internal Feet? feet;
    internal Model? Model => (view ??= Get<ModelView>())?.Model;
    internal ulong Root => view?.Root ?? 0;
    internal int Index(string name)
    {
        int i = Model?.ClipIndex(name) ?? -1; if (i < 0 && Model is { } m && (m.Borrow() && (i = m.ClipIndex(name)) >= 0 || m.Fights())) i = m.ClipIndex(name);
        if (i < 0) Log.Error($"{Node.Path}: no animation named {name}. It has: {string.Join(", ", Model?.Clips.Select(c => c.Name) ?? [])}"); return i;
    }
    /// <summary>Whether the model has an animation with this name.</summary>
    public bool Has(string name) => Model?.ClipIndex(name) >= 0;
    public override void Start() { Run(); if (Clip != "" && !main.on && mix == null) Play(Clip, 0); }

    // ---- by name
    /// <summary>Change to an animation. Playing the current one again does nothing unless restart is set. Over Moves it plays until Go, or until it ends when it does not loop.</summary>
    public void Play(string name, float fade = .2f, bool loop = true, float speed = 1, bool restart = false, Action? done = null)
    {
        if (!restart && mix == null && main.on && main.name == name) { main.speed = speed; return; }
        int i = Index(name); if (i < 0) return;
        Ease(fade); mix = null; main = new() { on = true, clip = i, name = name, speed = speed, loop = loop, done = done, fade = fade };
    }
    /// <summary>Mix movements by speed in m/s: each comes with the speed at which it looks right, 0 for standing. Steps stay in time with each other and with the ground.</summary>
    public void Blend(float value, params (string name, float at)[] points)
    {
        this.value = value; if (mix != null && mixed.Length == points.Length) return;
        var parts = points.Select(p => new Medley.Part(Index(p.name), new(p.at, 0), 1)).Where(p => p.Clip >= 0).OrderBy(p => p.At.X).ToArray(); if (parts.Length == 0 || Model is not { } model) return;
        Ease(.2f); main = default; mixed = new int[points.Length]; mix = new(model, parts, true, false, true); mix.Tick(new(value, 0), 0);
    }
    /// <summary>Play once on top of everything else, on the whole body or from one bone outwards; "upper body" and "arms" work too. A new one takes the place of the last.
    /// Done is called when it begins to fade out, so that another one can take over directly, but not when something else took its place.</summary>
    public void Overlay(string name, string? fromBone = null, float fade = .15f, float speed = 1, bool additive = false, bool hold = false, Action? done = null)
    {
        int i = Index(name); if (i < 0) return;
        var bones = fromBone == null ? null : Model!.Mask(fromBone); if (over.on) Ease(fade, over.bones);
        Ease(fade, bones); over = new() { on = true, clip = i, name = name, speed = speed, fade = fade, additive = additive, hold = hold, bones = bones, done = done };
    }
    public void StopOverlay(float fade = .2f) { if (!over.on) return; Ease(fade, over.bones); var done = over.done; over = default; done?.Invoke(); }
    /// <summary>Whatever changes the pose from here on is eased into, from the pose and the speed the bones have now.</summary>
    internal void Ease(float seconds, float[]? bones = null) { if ((view ??= Get<ModelView>()) is { Root: not 0 and var root }) fixed (float* b = bones) Native.ara_instance_ease(root, seconds, b); }

    // ---- by states
    Player? Run()
    {
        if (Moves == null) return null; if (player != null && player.Of == Moves && player.Version == Moves.Version) return player;
        return Model is { } m && (view!.Root != 0) ? player = new(Moves, this, m) : null;
    }
    /// <summary>A value that Moves look at: figure["low"] = true, figure["aim"] = .5f.</summary>
    [Hide] public Value this[string name] { get => Run() is { } p ? p.Values[p.Place(name)] : default; set { if (Run() is { } p) p.Values[p.Place(name)] = value; } }
    /// <summary>Something happened just now, such as a hit. The first way in Moves that asks for it uses it up; after a moment it is forgotten.</summary>
    public void Fire(string name) => Run()?.Fire(name);
    /// <summary>Change to a state no matter what leads there.</summary>
    public void Go(string state, float fade = .2f) { if (Run()?.Enter(state, fade) == true && (main.on || mix != null)) { Ease(fade); main = default; mix = null; } }
    /// <summary>Whether any layer is in this state.</summary>
    public bool In(string state) => Run()?.Is(state) == true;
    internal void Tell(Moment m) { if (m.Sound != "") Sound.Play(m.Sound, Node.Position + Vector3.UnitY); if (m.Name != "") Moment?.Invoke(m.Name); }

    // ---- bones in the world
    /// <summary>Put a hand or foot on a point in the world. Weight 0 releases it. The knee or elbow bends towards the pole, a point relative to the node.
    /// Turn adds a rotation, seen from the node, to what the animation does with the hand: how far the thing it holds is turned from where it would be.</summary>
    public void Reach(string bone, Vector3 target, float weight = 1, Vector3? pole = null, Quaternion turn = default) { if (Model?.Find(bone) is not { } b) return; reach[b.Index] = (target, pole ?? default, turn, false, weight); Send(b.Index, reach[b.Index]); }
    /// <summary>The same with the rotation the bone shall have in the world.</summary>
    public void Place(string bone, Vector3 target, Quaternion rotation, float weight = 1, Vector3? pole = null) { if (Model?.Find(bone) is not { } b) return; reach[b.Index] = (target, pole ?? default, rotation, true, weight); Send(b.Index, reach[b.Index]); }
    void Send(int bone, (Vector3 target, Vector3 pole, Quaternion turn, bool exact, float weight) r) { if (view!.Root != 0) Native.ara_instance_ik(view.Root, bone, r.target, r.pole == default ? default : Node.ToWorld(r.pole), new(r.turn.X, r.turn.Y, r.turn.Z, r.turn.W), r.exact ? 1 : 0, r.weight); }
    /// <summary>Turn a bone towards a point in the world, within a limit in degrees.</summary>
    public void LookAt(string bone, Vector3 target, float weight = 1, float limit = 70) { if (Model?.Find(bone) is { } b) looks[b.Index] = (target, weight, limit); }
    internal bool Reaches(int bone) => reach.TryGetValue(bone, out var r) && r.weight > 0;

    // ---- time
    /// <summary>How it moves over the ground, seen from itself and as a figure of normal size, for Moves and for the feet.</summary>
    internal Vector3 Going; internal float Turning; internal bool Grounded = true, Walks;
    Vector3? last; float facing;
    /// <summary>Whoever pushes against a wall gets nowhere, whatever speed it wishes for.</summary>
    void Slow(ref Vector3 v, Vector3 here, Vector3 ground) { if (last is not { } l) return; var real = (here - l) / Time.Step - ground; if (real.Flat().LengthSquared() < v.Flat().LengthSquared()) v = new(real.X, v.Y, real.Z); }
    void Sense()
    {
        float size = MathF.Max(.01f, new Vector3(Node.Matrix.M31, Node.Matrix.M32, Node.Matrix.M33).Length()), dt = Time.Step; Vector3 v; var here = Node.Position; var body = Node.Above<Character>();
        if (body is { Enabled: true }) { v = body.Velocity - (body.Ground is Body g ? g.Velocity : default); Grounded = body.Grounded; Slow(ref v, here, body.Ground is Body on ? on.Velocity : default); } else { v = last is { } l ? (here - l) / dt : default; Grounded = true; if (v.LengthSquared() > 60 * 60) v = Vector3.Zero; }
        last = here; var forward = Node.Forward; float now = MathF.Atan2(forward.X, forward.Z);
        Going = Maths.Damp(Going, new Vector3(Vector3.Dot(v, Node.Right), v.Y, Vector3.Dot(v, forward)) / size, 12, dt); Turning = Maths.Damp(Turning, Maths.AngleDelta(facing, now) / Maths.Degrees / dt, 14, dt); facing = now;
        if (player != null) player.Know(new Vector2(Going.X, Going.Z).Length(), Going.Z, Going.X, v.Y / size, Turning, Grounded, body?.Swimming == true);
    }
    /// <summary>Metres per second that somebody adds to what a movement travels: a step towards an enemy, a push.</summary>
    internal Vector3 Lunge;
    void Carry((Vector3 move, float turn) by)
    {
        var body = Node.Above<Character>(); var world = Vector3.Transform(by.move, Node.Matrix) - Node.Matrix.Translation;
        if (body is { Enabled: true }) { body.Carried = world / Time.Step + Lunge * Speed; if (by.turn != 0) body.Node.Rotation = Quaternion.Normalize(body.Node.Rotation * Maths.Yaw(by.turn / Maths.Degrees)); }
        else { Node.Position += world; if (by.turn != 0) Node.Rotation = Quaternion.Normalize(Node.Rotation * Maths.Yaw(by.turn / Maths.Degrees)); }
    }
    public override void Tick()
    {
        if (Model is not { } model || Root == 0) return; Run();
        float dt = Time.Step * Speed; (Vector3, float)? travel = null; if (player != null || feet != null || Walks) Sense();
        if (main.on)
        {
            float length = model.Clips[main.clip].Seconds; double before = main.time; main.time += dt * main.speed; if (RootMotion) travel = Way(main, before, main.loop);
            player?.Pass(main.clip, Wrap(before, length, main.loop), Wrap(main.time, length, main.loop), main.loop);
            if (!main.loop && main.time >= length - (player != null ? main.fade : 0)) { var done = main.done; main.done = null; if (player != null) { Ease(main.fade); main = default; } done?.Invoke(); }
        }
        else if (mix != null) { mix.Tick(new(value, 0), dt); if (RootMotion) travel = mix.Travel(dt); }
        if (player?.Tick(dt) is { } t && !main.on && mix == null) travel = t;
        if (over.on)
        {
            float length = model.Clips[over.clip].Seconds; double before = over.time; over.time += dt * over.speed; if (RootMotion && over.bones == null) travel = Way(over, before, false);
            player?.Pass(over.clip, (float)Math.Min(before, length), (float)Math.Min(over.time, length), false);
            if (!over.hold && over.time >= length - over.fade) StopOverlay(over.fade);
        }
        if (travel is { } go) Carry(go);
    }
    (Vector3, float) Way(in Playing p, double before, bool loop) { Vector3 m; float length = Model!.Clips[p.clip].Seconds; float turn = Native.ara_model_travel(Model!.Id, p.clip, loop ? 1 : 0, loop ? (float)before : (float)Math.Min(before, length), loop ? (float)p.time : (float)Math.Min(p.time, length), &m); return (m, turn); }
    static float Wrap(double t, float length, bool loop) => length <= 0 ? 0 : loop ? (float)(t >= 0 ? t % length : length + t % length) : (float)Math.Clamp(t, 0, length);

    /// <summary>Set by a film: it shows these clips in the next frame, over its own as far as they leave room.</summary>
    internal readonly List<(int clip, float time, float weight, float[]? bones, int path)> Shown = [];
    /// <summary>Show them now, while nothing plays. The pose of the model itself when there are none.</summary>
    internal void Show() { if (Model == null || Root == 0) return; shown = App.Clock; posed = default; var f = new Frames(stackalloc AraClipState[16]); foreach (var (clip, time, weight, bones, path) in Shown) f.Add(clip, time, weight, bones, path: path); Shown.Clear(); fixed (AraClipState* s = f.List) Native.ara_instance_pose(Root, s, f.Count, 0); }
    protected internal override bool InEditor => true;
    double shown = -1; (ulong, string) posed; bool lived; // it has played, and stays as it was
    (Model? of, int clip) rest;
    /// <summary>What it does while nobody tells it anything: stand like a person, not like a model with its arms out.</summary>
    int Rest(Model model) { if (rest.of == model) return rest.clip; if (model.Human && !Has("idle")) model.Borrow(); rest = (model, model.Human ? model.ClipIndex("idle") : -1); return rest.clip; }
    /// <summary>While editing it stands as its animation begins, or idle.</summary>
    void Stand(Model model)
    {
        var name = Clip != "" ? Clip : Get<Gait>()?.Idle ?? (model.Human ? "idle" : ""); if (name == "" || posed == (Root, name) || App.Clock - shown < .25) return; posed = (Root, name); if (!Has(name)) model.Borrow(); if (!Has(name)) return;
        var f = new Frames(stackalloc AraClipState[16]); f.Add(model.ClipIndex(name), 0, 1); fixed (AraClipState* s = f.List) Native.ara_instance_pose(Root, s, f.Count, 0);
    }
    public override void Frame()
    {
        if (Model is not { } model || view!.Root == 0) return; if (!World.Playing) { if (!lived) Stand(model); return; } lived = true;
        var f = new Frames(stackalloc AraClipState[16]); float back = (1 - Time.Blend) * Time.Step * Speed;
        int Path(in Playing p) => p.loop ? 1 : RootMotion || model.Clips[p.clip].Travel > model.Bounds.Size.Y * .35f ? 2 : 0;
        if (!Shown.Exists(s => s.bones == null && s.weight >= 1))
        {
            if (main.on) f.Add(main.clip, Wrap(Math.Max(0, main.time - back * main.speed), model.Clips[main.clip].Seconds, main.loop), 1, path: Path(main));
            else if (mix != null) mix.Fill(ref f, 1, null, false, false, RootMotion, back);
            else if (player != null) player.Fill(ref f, back, 0, 1);
            else if (Rest(model) is >= 0 and var rest) f.Add(rest, Wrap(Time.Now * Speed + Root * .37, model.Clips[rest].Seconds, true), 1);
            player?.Fill(ref f, back, 1, 99);
            if (over.on) f.Add(over.clip, Wrap(Math.Max(0, over.time - back * over.speed), model.Clips[over.clip].Seconds, false), 1, over.bones, over.additive, path: Path(over));
        }
        foreach (var (clip, time, weight, bones, path) in Shown) f.Add(clip, time, weight, bones, path: path); Shown.Clear();
        fixed (AraClipState* s = f.List) Native.ara_instance_pose(view.Root, s, f.Count, Time.Delta);
        feet?.Solve(this, view, model);
        foreach (var (bone, r) in reach) Send(bone, r);
        foreach (var (bone, l) in looks) Native.ara_instance_look(view.Root, bone, l.target, l.weight, l.limit * Maths.Degrees);
    }
}
