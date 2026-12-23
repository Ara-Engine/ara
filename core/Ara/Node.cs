using System.Diagnostics.CodeAnalysis;
using System.Reflection;
namespace Ara;

/// <summary>Anything in the world: a name, a place, children and the components that give it behaviour.</summary>
public sealed class Node
{
    internal readonly List<Component> components = [];
    internal readonly List<Node> children = [];
    internal List<ulong>? entities;             // renderer objects that follow this node
    Vector3 position, scale = Vector3.One;
    Quaternion rotation = Quaternion.Identity;
    Matrix4x4 world = Matrix4x4.Identity;
    bool worldStale, queued;
    internal int moverIndex = -1;
    /// <summary>The tick that made it, or -1. During that tick it is placed, not moved, so it does not slide in from where it was born.</summary>
    internal readonly long born = World.phase == World.Phase.Tick ? Time.Tick : -1;
    static int nextId = 1;

    internal Node(string name) { Name = name; Id = nextId++; seat = (byte)Seats.Now; }

    public int Id { get; internal set; }
    public string Name { get; set; }
    /// <summary>Free-form labels for finding groups of nodes, such as "enemy".</summary>
    public HashSet<string> Tags { get; } = [];
    /// <summary>The node it moves with, or null at the top level. Setting it keeps the place in the world.</summary>
    public Node? Parent { get => parent; set => SetParent(value); }
    Node? parent;
    public IReadOnlyList<Node> Children => children;
    public IReadOnlyList<Component> Components => components;
    /// <summary>False once destroyed. Keep references, but check this before using them later.</summary>
    public bool Alive { get; private set; } = true;
    /// <summary>Path of the scene or prefab this node was made from.</summary>
    public string? Prefab { get; set; }
    /// <summary>In a copy of a scene: its name in that file, which stays when it is renamed. See World.From.</summary>
    internal string? Origin;
    /// <summary>Made by a component while running. Left out of scene files and of the editor's tree.</summary>
    public bool Helper { get; set; }

    internal byte seat; bool seated;
    /// <summary>It was given a seat itself, and has it not just from the node above.</summary>
    internal bool Seated => seated && seat > 0;
    /// <summary>Whose it is when several people play at one screen, see Seats: 1 to 4, 0 for nobody's. Everything below it belongs to the same player, unless it says otherwise.</summary>
    public int Seat { get => seat; set { seated = true; Sit((byte)Math.Clamp(value, 0, Seats.Most)); } }
    void Sit(byte to)
    {
        if (seat == to) return; seat = to; foreach (var c in components) if (c is MeshView or ModelView) c.Touched();
        foreach (var n in children) if (!n.seated) n.Sit(to);
    }

    bool active = true;
    /// <summary>Inactive nodes neither run nor render, and neither do their children.</summary>
    public bool Active
    {
        get => active;
        set { if (active == value) return; active = value; RefreshActive(); }
    }
    /// <summary>In a network game: it belongs to you, so your machine moves it and decides about it. True for everything without a Shared, and when you play alone.</summary>
    public bool Mine => !Net.On || Above<Shared>() is not { Mine: false };
    public bool ActiveInWorld => active && (Parent?.ActiveInWorld ?? true);
    void RefreshActive()
    {
        foreach (var c in components.ToArray()) c.RefreshEnabled();
        foreach (var n in children.ToArray()) n.RefreshActive();
    }

    // ---- transform. Local values are stored, world values are derived.
    public Vector3 LocalPosition { get => position; set { if (position == value) return; World.Moving(this, false); position = value; Stale(); } }
    public Quaternion LocalRotation { get => rotation; set { if (rotation == value) return; World.Moving(this, true); rotation = Quaternion.Normalize(value); Stale(); } }
    public Vector3 LocalScale { get => scale; set { if (scale == value) return; scale = value; Stale(); } }
    public Vector3 Position
    {
        get => Parent == null ? position : Matrix.Translation;
        set
        {
            if (Parent == null) LocalPosition = value;
            else if (Matrix4x4.Invert(Parent.Matrix, out var inverse)) LocalPosition = Vector3.Transform(value, inverse);
        }
    }
    public Quaternion Rotation
    {
        get => Parent == null ? rotation : Quaternion.Normalize(Parent.Rotation * rotation);
        set => LocalRotation = Parent == null ? value : Quaternion.Conjugate(Parent.Rotation) * value;
    }
    /// <summary>Pitch, yaw and roll in degrees, relative to the parent.</summary>
    public Vector3 Angles { get => rotation.ToAngles(); set => LocalRotation = Maths.Angles(value); }
    public Matrix4x4 Matrix
    {
        get
        {
            if (worldStale)
            {
                worldStale = false;
                world = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation);
                world.Translation = position;
                if (Parent != null) world *= Parent.Matrix;
            }
            return world;
        }
    }
    public Vector3 Forward => Vector3.Transform(Vector3.UnitZ, Rotation);
    public Vector3 Right => Vector3.Transform(Vector3.UnitX, Rotation);
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation);

    public Vector3 ToWorld(Vector3 local) => Vector3.Transform(local, Matrix);
    public Vector3 ToLocal(Vector3 world) => Matrix4x4.Invert(Matrix, out var i) ? Vector3.Transform(world, i) : world;
    public Node LookAt(Vector3 point) { var d = point - Position; if (d.LengthSquared() > 1e-8f) Rotation = Maths.Look(d); return this; }
    /// <summary>Move without the in-between frames that smooth normal motion.</summary>
    public void Teleport(Vector3 to, Quaternion? turn = null)
    {
        Position = to;
        if (turn is { } t) Rotation = t;
        World.Settle(this);
        foreach (var c in components.ToArray()) c.Teleported();
    }
    internal void Pose(Vector3 p, Quaternion r) { position = p; rotation = r; Stale(); }
    internal (Vector3, Quaternion) Pose() => (position, rotation);

    internal Body? body;
    internal void Stale()
    {
        if (body != null && !World.blending) body.Pushed();
        if (!queued && entities != null) { queued = true; World.moved.Add(this); }
        if (worldStale && children.Count == 0) return;
        worldStale = true;
        foreach (var c in children) c.Stale();
    }
    internal void Synced() => queued = false;
    internal void Follow(ulong entity)
    {
        if (entity == 0) return;
        (entities ??= []).Add(entity);
        if (!queued) { queued = true; World.moved.Add(this); }
    }
    internal void Unfollow(ulong entity) { entities?.Remove(entity); if (entities?.Count == 0) entities = null; }

    // ---- hierarchy
    /// <summary>Move under another node, or to the top level with null.</summary>
    public Node SetParent(Node? to, bool keepWorld = true)
    {
        for (var p = to; p != null; p = p.Parent) if (p == this) throw new InvalidOperationException($"{Name} cannot be its own ancestor");
        var (at, turn) = (Position, Rotation); if (to != parent) Origin = null;
        (Parent?.children ?? World.roots).Remove(this);
        parent = to;
        (Parent?.children ?? World.roots).Add(this); if (!seated && to != null) Sit(to.seat);
        if (keepWorld) { Position = at; Rotation = turn; }
        Stale();
        RefreshActive();
        return this;
    }
    /// <summary>Place among its siblings.</summary>
    internal int Order
    {
        get => (Parent?.children ?? World.roots).IndexOf(this);
        set { var list = Parent?.children ?? World.roots; list.Remove(this); list.Insert(Math.Clamp(value, 0, list.Count), this); }
    }
    /// <summary>A new node under this one, placed relative to it.</summary>
    public Node Spawn(string name = "Node", Vector3 local = default, Quaternion? turn = null)
    {
        var n = new Node(name) { parent = this, position = local, rotation = turn ?? Quaternion.Identity, worldStale = true, seat = seat };
        children.Add(n);
        return n;
    }
    /// <summary>Find a descendant by name.</summary>
    public Node? Find(string name)
    {
        foreach (var c in children) if (c.Name == name) return c;
        foreach (var c in children) if (c.Find(name) is { } found) return found;
        return null;
    }
    public string Path => Parent == null ? Name : Parent.Path + "/" + Name;

    // ---- components
    /// <summary>Attach a component. It starts before the next tick, after you had a chance to set it up.</summary>
    public T Add<T>() where T : Component, new() => (T)Add(new T());
    /// <summary>Add a component and set it up before it starts. Its Node can be used inside setup.</summary>
    public T Add<T>(Action<T> setup) where T : Component, new() { var c = new T { node = this }; setup(c); c.node = null; return (T)Add(c); }
    public Component Add(Component c)
    {
        if (c.node != null) throw new InvalidOperationException($"{c.GetType().Name} already belongs to {c.node.Name}");
        c.node = this;
        components.Add(c);
        World.Register(c);
        return c;
    }
    public T? Get<T>() where T : class { foreach (var c in components) if (c is T t) return t; return null; }
    public bool Has<T>([NotNullWhen(true)] out T? found) where T : class => (found = Get<T>()) != null;
    public T Need<T>() where T : Component, new() => Get<T>() ?? Add<T>();
    /// <summary>The nearest component of this type on this node or above it.</summary>
    public T? Above<T>() where T : class { for (var n = this; n != null; n = n.Parent) if (n.Get<T>() is { } c) return c; return null; }
    public IEnumerable<T> Below<T>() where T : class
    {
        foreach (var c in components.ToArray()) if (c is T t) yield return t;
        foreach (var n in children.ToArray()) foreach (var t in n.Below<T>()) yield return t;
    }
    public Node Tag(params string[] tags) { foreach (var t in tags) Tags.Add(t); return this; }

    /// <summary>Remove this node and everything under it.</summary>
    public void Destroy()
    {
        if (!Alive) return;
        Alive = false;
        foreach (var c in children.ToArray()) c.Destroy();
        foreach (var c in components.ToArray()) c.Drop();
        components.Clear();
        World.Settle(this);
        (Parent?.children ?? World.roots).Remove(this);
    }
    /// <summary>Destroy after some seconds.</summary>
    public void Destroy(float seconds) => World.After(seconds, () => Destroy(), this);
    public override string ToString() => Path;
}

/// <summary>Behaviour for a node. Override what you need, public fields and properties appear in the editor and in scene files.</summary>
public abstract class Component
{
    internal Node? node;
    internal bool started, stopped, running, touched;
    internal int failures; internal string? complaint;
    internal readonly Hooks hooks;
    protected Component() => hooks = Hooks.Of(GetType());

    [Hide] public Node Node => node ?? throw new InvalidOperationException($"{GetType().Name} is not attached to a node yet");
    [Hide] public bool Alive => node is { Alive: true } && !stopped;
    bool enabled = true;
    public bool Enabled { get => enabled; set { if (enabled == value) return; enabled = value; RefreshEnabled(); } }

    /// <summary>Once, before the first Tick or Frame.</summary>
    public virtual void Start() { }
    /// <summary>Game logic, exactly 60 times per second. Time.Delta is 1/60.</summary>
    public virtual void Tick() { }
    /// <summary>After physics moved everything in this tick.</summary>
    public virtual void LateTick() { }
    /// <summary>Every drawn frame. For cameras, effects and anything purely visual.</summary>
    public virtual void Frame() { }
    /// <summary>After every Frame. Cameras that follow something belong here.</summary>
    public virtual void LateFrame() { }
    /// <summary>Draw the interface with the Hud class.</summary>
    public virtual void Draw() { }
    /// <summary>Lines from Sketch that help while editing. Drawn when the node is selected.</summary>
    public virtual void Guide() { }
    /// <summary>When the component or its node goes away.</summary>
    public virtual void Stop() { }
    /// <summary>A solid hit something, or a zone was entered.</summary>
    public virtual void Touch(Contact contact) { }
    /// <summary>A contact ended.</summary>
    public virtual void Leave(Contact contact) { }
    /// <summary>A property changed. Runs once per frame at most, and right after Start.</summary>
    protected virtual void Apply() { }
    protected virtual void Toggled(bool on) { }
    internal virtual void Teleported() { }
    /// <summary>Also start while editing. For components that build something visible, such as a fence along a line.</summary>
    protected internal virtual bool InEditor => false;
    /// <summary>Large data beside the properties that a snapshot has to carry, such as the heights of a terrain.</summary>
    internal virtual object? Keep() => null;
    internal virtual void Return(object state) { }
    internal void InvokeToggled(bool on) => Toggled(on);
    /// <summary>True in the Apply that follows Start, for components whose Start already used every property.</summary>
    internal bool First;
    internal void ApplyNow() { touched = false; if (started && !stopped) Apply(); }

    internal void Touched() => Changed();
    protected void Changed() { if (!touched && node != null) { touched = true; World.touched.Add(this); } }

    internal void RefreshEnabled()
    {
        bool on = enabled && node is { Alive: true } && node.ActiveInWorld && !stopped && (!hooks.OwnerOnly || node.Mine);
        if (on == running) return;
        running = on;
        if (started) Toggled(on);
    }
    internal void Drop()
    {
        if (stopped) return;
        bool wasStarted = started;
        stopped = true; running = false;
        World.Unregister(this);
        if (wasStarted) World.Guard(this, Stop);
    }
    /// <summary>Take this component off its node.</summary>
    public void Remove() { node?.components.Remove(this); Drop(); }

    // ---- conveniences
    [Hide] public Vector3 Position { get => Node.Position; set => Node.Position = value; }
    [Hide] public Quaternion Rotation { get => Node.Rotation; set => Node.Rotation = value; }
    public T? Get<T>() where T : class => Node.Get<T>();
    public T Need<T>() where T : Component, new() => Node.Need<T>();
    /// <summary>Attach another component to the same node: World.Model("engine/models/man.glb", at).Add&lt;Animator&gt;().</summary>
    public T Add<T>() where T : Component, new() => Node.Add<T>();
    /// <summary>Attach another component to the same node and set it up before it starts.</summary>
    public T Add<T>(Action<T> setup) where T : Component, new() => Node.Add(setup);
    /// <summary>In a network game: its node belongs to you.</summary>
    [Hide] public bool Mine => Node.Mine;
    /// <summary>Do something whenever a message of this type arrives, with the number of the player who sent it. See Net.Send.</summary>
    protected void Hear<T>(Action<T, int> act) where T : notnull => Net.Hear(act, this);
    /// <summary>Run something later. Cancelled when the component goes away.</summary>
    protected void After(float seconds, Action action) => World.After(seconds, action, node, this);
    /// <summary>Run something repeatedly until it returns false.</summary>
    protected void Every(float seconds, Func<bool> action) => World.After(seconds, () => { if (action()) Every(seconds, action); }, node, this);
    /// <summary>
    /// Let something happen step by step: a method that returns IEnumerable&lt;Wait&gt; and waits with "yield return 2f", Wait.Until(() => …) or Wait.For(another).
    /// It begins at once, stands still while the component is off and ends with it.
    /// </summary>
    protected Sequence Begin(IEnumerable<Wait> steps) => World.Begin(steps, this, node);
    /// <summary>Drive a value from 0 to 1 over some seconds, once per frame.</summary>
    protected void Tween(float seconds, Action<float> step, Ease ease = Ease.InOut, Action? done = null) => World.Tween(seconds, step, ease, done, this);
}

/// <summary>Keep a member out of the editor and scene files.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)] public sealed class HideAttribute : Attribute;
/// <summary>Show a slider in the editor.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)] public sealed class RangeAttribute(float min, float max) : Attribute { public float Min => min; public float Max => max; }
/// <summary>Start a new heading in the editor with this property.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)] public sealed class SectionAttribute(string name) : Attribute { public string Name => name; }
/// <summary>Place a component under a heading in the editor's Add menu.</summary>
[AttributeUsage(AttributeTargets.Class)] public sealed class MenuAttribute(string group, string icon = "") : Attribute { public string Group => group; public string Icon => icon; }

/// <summary>Which callbacks a component type overrides, so idle ones cost nothing.</summary>
internal sealed class Hooks
{
    static readonly Dictionary<Type, Hooks> cache = [];
    public readonly bool Tick, LateTick, Frame, LateFrame, Draw, OwnerOnly;
    Hooks(Type type)
    {
        bool Overrides(string name) => type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance, [])!.DeclaringType != typeof(Component);
        Tick = Overrides(nameof(Component.Tick)); LateTick = Overrides(nameof(Component.LateTick));
        Frame = Overrides(nameof(Component.Frame)); LateFrame = Overrides(nameof(Component.LateFrame));
        Draw = Overrides(nameof(Component.Draw)); OwnerOnly = type.IsDefined(typeof(OwnerOnlyAttribute), true);
    }
    public static Hooks Of(Type t) { lock (cache) return cache.TryGetValue(t, out var h) ? h : cache[t] = new(t); }
}

/// <summary>A list that can change while it is being walked.</summary>
internal sealed class Roster
{
    readonly List<Component?> items = [];
    int holes;
    public void Add(Component c) => items.Add(c);
    public void Remove(Component c) { int i = items.IndexOf(c); if (i >= 0) { items[i] = null; ++holes; } }
    public void Run(Action<Component> action)
    {
        for (int i = 0, n = items.Count; i < n; ++i)
            if (items[i] is { running: true, started: true } c && (World.Playing || c.InEditor))
                try { Seats.Act(c.node!.seat); using (new App.Timed(c)) action(c); } catch (Exception e) { World.Failed(c, e); }
        Seats.Act(0);
        if (holes > 16 && holes * 4 > items.Count) { items.RemoveAll(c => c == null); holes = 0; }
    }
    public int Count => items.Count - holes;
}
