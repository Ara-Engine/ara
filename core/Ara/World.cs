namespace Ara;

/// <summary>Everything that exists right now, and the clock that runs it.</summary>
public static partial class World
{
    internal static readonly List<Node> roots = [];
    internal static readonly List<Node> moved = [];
    internal static readonly List<Component> touched = [];
    static readonly List<Component> starting = [];
    static readonly Roster tick = new(), lateTick = new(), frame = new(), lateFrame = new(), draw = new();
    static readonly Dictionary<Type, List<Component>> byType = [];
    internal enum Phase { Frame, Tick }
    internal static Phase phase;
    /// <summary>False while the editor shows a scene that is not playing.</summary>
    public static bool Playing { get; internal set; } = true;

    public static IReadOnlyList<Node> Roots => roots;
    /// <summary>Everyone who throws in a callback. Shown in the log and the editor console.</summary>
    public static event Action<Component, Exception>? Error;

    public static Node Spawn(string name = "Node", Vector3 position = default, Quaternion? rotation = null)
    {
        App.Busy(); var n = new Node(name);
        n.Pose(position, rotation ?? Quaternion.Identity);
        roots.Add(n);
        return n;
    }
    /// <summary>Spawn a node that carries one component, set up in place.</summary>
    public static T Spawn<T>(Vector3 position = default, Action<T>? setup = null) where T : Component, new()
        => Spawn(typeof(T).Name, position).Add(setup ?? (_ => { }));
    /// <summary>Find by name, or by path such as "Player/Camera".</summary>
    public static Node? Find(string path)
    {
        int slash = path.IndexOf('/');
        if (slash > 0) return Find(path[..slash])?.Find(path[(slash + 1)..]);
        foreach (var n in roots) if (n.Name == path) return n;
        foreach (var n in roots) if (n.Find(path) is { } found) return found;
        return null;
    }
    /// <summary>The first living component of a type.</summary>
    public static T? Find<T>() where T : class { foreach (var c in All<T>()) return c; return null; }
    /// <summary>Every living component of a type, including derived types and interfaces, in creation order.</summary>
    public static IEnumerable<T> All<T>() where T : class
    {
        if (byType.TryGetValue(typeof(T), out var exact) && typeof(T).IsSealed) { foreach (var c in exact.ToArray()) if (c.Alive) yield return (T)(object)c; yield break; }
        foreach (var (type, list) in byType.ToArray())
            if (typeof(T).IsAssignableFrom(type)) foreach (var c in list.ToArray()) if (c.Alive) yield return (T)(object)c;
    }
    public static IEnumerable<Node> Tagged(string tag) => Everything().Where(n => n.Tags.Contains(tag));
    public static IEnumerable<Node> Everything()
    {
        var stack = new Stack<Node>(Enumerable.Reverse(roots));
        while (stack.TryPop(out var n))
        {
            yield return n;
            for (int i = n.children.Count - 1; i >= 0; --i) stack.Push(n.children[i]);
        }
    }
    /// <summary>Remove everything. Weather and picture settings stay.</summary>
    public static void Clear()
    {
        foreach (var n in roots.ToArray()) n.Destroy();
        timers.Clear(); foreach (var s in sequences.ToArray()) s.Stop(); sequences.Clear(); tweens.Clear(); movers.Clear(); touched.Clear(); Flecks.Clear(); Net.Cleared(); Nav.Clear();
        Native.ara_physics_reset(); Mesh.Tidy(); Native.ara_settle(); // the light of this world says nothing about the next one
    }
    public static void ResetClock() { Time.Tick = 0; Time.Now = 0; Time.Scale = 1; }
    /// <summary>As it is before a program puts anything into it.</summary>
    internal static void Fresh() { Clear(); ResetClock(); Seats.Fresh(); Usable.Fresh(); App.MouseLook = false; Weather = Weather.Clear; to = null; }

    // ---- registration
    internal static void Register(Component c)
    {
        if (!byType.TryGetValue(c.GetType(), out var list)) byType[c.GetType()] = list = [];
        list.Add(c);
        starting.Add(c);
        c.RefreshEnabled();
        var h = c.hooks;
        if (h.Tick) tick.Add(c);
        if (h.LateTick) lateTick.Add(c);
        if (h.Frame) frame.Add(c);
        if (h.LateFrame) lateFrame.Add(c);
        if (h.Draw) draw.Add(c);
    }
    internal static void Unregister(Component c)
    {
        byType[c.GetType()].Remove(c);
        var h = c.hooks;
        if (h.Tick) tick.Remove(c);
        if (h.LateTick) lateTick.Remove(c);
        if (h.Frame) frame.Remove(c);
        if (h.LateFrame) lateFrame.Remove(c);
        if (h.Draw) draw.Remove(c);
    }
    internal static void StartPending()
    {
        for (int i = 0; i < starting.Count; ++i)
        {
            var c = starting[i];
            StartNow(c); App.Busy();
        }
        starting.RemoveAll(c => c.stopped || c.started);
    }
    static void StartNow(Component c)
    {
        if (c.stopped || c.started || !Playing && !c.InEditor || !c.Node.ActiveInWorld || c.hooks.OwnerOnly && !c.running) return;
        c.started = true;
        using (new App.Timed(c.GetType().Name))
        {
            Overrides.Apply(c); Guard(c, c.Start); Overrides.Apply(c);
            c.First = true; Guard(c, c.ApplyNow); c.First = false;
        }
        Guard(c, () => c.InvokeToggled(c.running));
    }
    /// <summary>Start a component right here instead of at the next step, when the lines after this one already build on it.</summary>
    public static T Ready<T>(this T component) where T : Component { StartNow(component); return component; }
    internal static void ApplyTouched()
    {
        for (int i = 0; i < touched.Count; ++i) if (touched[i].touched) Guard(touched[i], touched[i].ApplyNow);
        touched.Clear();
    }
    internal static void Guard(Component c, Action action) { using var turn = Seats.As(c.node?.seat ?? Seats.Now); try { action(); } catch (Exception e) { Failed(c, e); } }
    internal static void Failed(Component c, Exception e)
    {
        c.failures++;
        var what = $"{c.GetType().Name} on {c.node?.Path}: {e.GetType().Name}: {e.Message}\n"; var where = what + e.StackTrace?.Split('\n')[0];
        if (where != c.complaint) { c.complaint = where; Log.Error(what + e.StackTrace); } // the same again says nothing new
        if (c.failures > 3 && c.Enabled) { c.Enabled = false; Log.Error($"{c.GetType().Name} on {c.node?.Path} was switched off after {c.failures} errors"); }
        App.Failures++;
        Error?.Invoke(c, e);
    }

    // ---- motion smoothing. Whatever moves during a tick is drawn between its last two places.
    struct Mover { public Node node; public Vector3 fromPosition, toPosition; public Quaternion fromRotation, toRotation; public bool slides, turns; }
    static readonly List<Mover> movers = [];
    /// <summary>True while poses are written for drawing only, which must not reach physics.</summary>
    internal static bool blending;
    internal static void Moving(Node n, bool turning)
    {
        if (n.moverIndex >= 0)
        {
            var m = movers[n.moverIndex];
            // A change made for a drawn frame, such as mouse look, wins over the smoothing.
            if (phase == Phase.Tick == (turning ? m.turns : m.slides)) return;
            if (turning) m.turns = phase == Phase.Tick; else m.slides = phase == Phase.Tick;
            movers[n.moverIndex] = m;
            return;
        }
        if (phase != Phase.Tick || n.born == Time.Tick) return;
        var (p, r) = n.Pose();
        n.moverIndex = movers.Count;
        movers.Add(new() { node = n, fromPosition = p, fromRotation = r, slides = !turning, turns = turning });
    }
    internal static void Settle(Node n)
    {
        if (n.moverIndex < 0) return;
        int last = movers.Count - 1;
        if (n.moverIndex != last) { movers[n.moverIndex] = movers[last]; movers[last].node.moverIndex = n.moverIndex; }
        movers.RemoveAt(last);
        n.moverIndex = -1;
    }
    static void FinishMovers()
    {
        for (int i = 0; i < movers.Count; ++i) { var m = movers[i]; (m.toPosition, m.toRotation) = m.node.Pose(); movers[i] = m; }
    }
    static void RestoreMovers()
    {
        blending = true;
        foreach (var m in movers)
        {
            var (p, r) = m.node.Pose();
            m.node.Pose(m.slides ? m.toPosition : p, m.turns ? m.toRotation : r);
            m.node.moverIndex = -1;
        }
        movers.Clear();
        blending = false;
    }
    static void BlendMovers(float alpha)
    {
        blending = true;
        foreach (var m in movers)
        {
            var (p, r) = m.node.Pose();
            m.node.Pose(m.slides ? Vector3.Lerp(m.fromPosition, m.toPosition, alpha) : p, m.turns ? Quaternion.Slerp(m.fromRotation, m.toRotation, alpha) : r);
        }
        blending = false;
    }

    // ---- phases, called by App
    internal static void RunTick()
    {
        RestoreMovers();
        phase = Phase.Tick;
        Time.Delta = Time.Step;
        StartPending();
        Net.Tick(); StartPending();
        RunTimers(); RunSequences();
        tick.Run(static c => c.Tick());
        ApplyTouched();
        using (new App.Timed("Physics")) Physics.Step();
        lateTick.Run(static c => c.LateTick());
        FinishMovers();
        phase = Phase.Frame;
        Time.Tick++;
        Time.Now = Time.Tick * (double)Time.Step;
    }
    internal static void RunFrame(float dt, float alpha)
    {
        Time.Delta = dt;
        Time.Blend = alpha;
        Main.Run(); Assets.Arrive();
        StartPending();
        BlendMovers(alpha); Liquid.Ahead(alpha);
        RunTweens(dt);
        frame.Run(static c => c.Frame());
        lateFrame.Run(static c => c.LateFrame());
        StartPending();
        ApplyTouched();
        if (++swept % 60 == 0) Native.ara_mesh_tidy();
    }
    static int swept;
    /// <summary>Let the world live for a few ticks without anybody's hand on it, then hold it there. For the editor.</summary>
    internal static void Glance(int ticks)
    {
        bool muted = Input.Muted; Playing = Input.Muted = true;
        try { for (int i = 0; i < ticks; ++i) { RunTick(); RunFrame(Time.Step, 1); } } finally { Playing = false; Input.Muted = muted; }
        RestoreMovers(); timers.Clear(); foreach (var s in sequences.ToArray()) s.Stop(); sequences.Clear(); tweens.Clear();
    }
    internal static void RunDraw() { Seats.Lines(); if (Film.Showing) draw.Run(static c => { if (c is Cinema or PauseMenu or Video) c.Draw(); }); else draw.Run(static c => c.Draw()); }

    static ulong[] ids = new ulong[1024];
    static Matrix4x4[] matrices = new Matrix4x4[1024];
    internal static unsafe void Sync()
    {
        int n = 0;
        foreach (var node in moved)
        {
            node.Synced();
            if (node.entities == null) continue;
            var m = node.Matrix;
            foreach (var e in node.entities)
            {
                if (n == ids.Length) { Array.Resize(ref ids, n * 2); Array.Resize(ref matrices, n * 2); }
                ids[n] = e; matrices[n++] = m;
            }
        }
        moved.Clear();
        if (n > 0) fixed (ulong* i = ids) fixed (Matrix4x4* m = matrices) Native.ara_transforms(n, i, m);
    }

    // ---- timers and tweens
    struct Timer { public double at; public Action action; public Node? node; public Component? owner; public int seat; }
    static readonly List<Timer> timers = [];
    /// <summary>Run something after some seconds of game time.</summary>
    public static void After(float seconds, Action action, Node? node = null) => After(seconds, action, node, null);
    internal static void After(float seconds, Action action, Node? node, Component? owner) =>
        timers.Add(new() { at = Time.Now + seconds, action = action, node = node, owner = owner, seat = Seats.Now });
    static void RunTimers()
    {
        for (int i = 0; i < timers.Count; ++i)
        {
            var t = timers[i];
            if (t.at > Time.Now) continue;
            timers.RemoveAt(i--);
            if (t.node is { Alive: false } || t.owner is { Alive: false }) continue;
            using var turn = Seats.As(t.seat); try { using (new App.Timed("World.After")) t.action(); } catch (Exception e) { Log.Error($"Timer: {e}"); App.Failures++; }
        }
    }
    static readonly List<Sequence> sequences = [];
    /// <summary>
    /// Let something happen step by step: a method that returns IEnumerable&lt;Wait&gt; and waits with "yield return". It begins at once, goes by game time and ends with the node.
    /// In a component call Begin, which also stands still while the component is off.
    /// </summary>
    public static Sequence Begin(IEnumerable<Wait> steps, Node? node = null) => Begin(steps, null, node);
    internal static Sequence Begin(IEnumerable<Wait> steps, Component? owner, Node? node) { var s = new Sequence(steps, owner, node); if (s.Step()) sequences.Add(s); return s; }
    static void RunSequences() { int n = sequences.Count; for (int i = 0; i < n && i < sequences.Count; ++i) if (!sequences[i].Step()) { sequences.RemoveAt(i--); --n; } }
    struct Tweening { public int seat; public float time, seconds; public Action<float> step; public Ease ease; public Action? done; public Component? owner; }
    static readonly List<Tweening> tweens = [];
    /// <summary>Drive a value from 0 to 1 over some seconds.</summary>
    public static void Tween(float seconds, Action<float> step, Ease ease = Ease.InOut, Action? done = null) => Tween(seconds, step, ease, done, null);
    internal static void Tween(float seconds, Action<float> step, Ease ease, Action? done, Component? owner) =>
        tweens.Add(new() { seat = Seats.Now, seconds = MathF.Max(1e-4f, seconds), step = step, ease = ease, done = done, owner = owner });
    static void RunTweens(float dt)
    {
        for (int i = 0; i < tweens.Count; ++i)
        {
            var t = tweens[i];
            if (t.owner is { Alive: false }) { tweens.RemoveAt(i--); continue; }
            t.time += dt; using var turn = Seats.As(t.seat);
            float k = MathF.Min(1, t.time / t.seconds);
            using (new App.Timed("World.Tween")) t.step(t.ease.At(k));
            if (k >= 1) { tweens.RemoveAt(i--); t.done?.Invoke(); }
            else tweens[i] = t;
        }
    }
}
