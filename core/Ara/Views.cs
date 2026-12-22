namespace Ara;

/// <summary>Shows a mesh.</summary>
[Menu("Visual", "box")]
public sealed unsafe class MeshView : Component
{
    ulong id;
    public Mesh? Mesh { get; set { field = value; Changed(); } }
    /// <summary>Replaces the material of the mesh.</summary>
    public Material? Material { get; set { field = value; Changed(); } }
    /// <summary>Multiplies the material's colour, for this object only.</summary>
    public Color Tint { get; set { field = value; Changed(); } } = Color.White;
    /// <summary>Multiplies the glow of the material, to switch lamps on and off.</summary>
    public Color Glow { get; set { field = value; Changed(); } } = Color.White;
    /// <summary>Light added over the whole object, for hits and highlights.</summary>
    public Color Flash { get; set { field = value; Changed(); } } = Color.Black;
    [Range(0, 1)] public float Fade { get; set { field = value; Changed(); } }
    public bool Shadows { get; set { field = value; Changed(); } } = true;
    /// <summary>Metres after which it disappears, 0 never.</summary>
    public float DrawDistance { get; set { field = value; Changed(); } }
    /// <summary>Drawn over everything else, for first-person hands and weapons.</summary>
    public bool Foreground { get; set { field = value; Changed(); } }
    /// <summary>Far away and part of the sky, such as a moon: everything reflects it and is lit by it, without a probe.</summary>
    public bool Sky { get; set { field = value; Changed(); } }
    /// <summary>Flash only along the outline.</summary>
    public bool Rim { get; set { field = value; Changed(); } }
    protected internal override bool InEditor => true;
    internal ulong Id => id;

    static readonly Dictionary<ulong, MeshView> byEntity = [];
    internal ulong[] Shown => id == 0 ? [] : [id];
    internal static MeshView? Of(ulong entity) => byEntity.GetValueOrDefault(entity);
    ulong mesh;
    public override void Start() => Make();
    void Make()
    {
        if (Mesh == null) return;
        id = Native.ara_object_create(mesh = Mesh.Id);
        byEntity[id] = this;
        Node.Follow(id);
    }
    protected override void Apply()
    {
        if (Mesh == null) { Free(); return; }
        if (id == 0) Make();
        var want = Mesh.Id;
        if (Material != null) { _ = Material.Ready; want = Mesh.Variant(0, Material.Id); }
        if (mesh != want) Native.ara_object_mesh(id, mesh = want);
        Send();
    }
    void Send()
    {
        if (id == 0) return;
        var o = new AraObject
        {
            color = Tint.Linear, emissive = Glow.Linear with { W = 1 }, rim = Flash.Linear with { W = Rim ? 3 : .01f }, draw_distance = DrawDistance, lod_bias = 0, fade = Fade,
            flags = (running ? 0u : 1u) | (Shadows ? 0 : 2u) | (Foreground ? 4u : 0) | (Sky ? 64u : 0)
        };
        Native.ara_object_set(id, &o);
    }
    protected override void Toggled(bool on) { if (started) Apply(); }
    void Free() { if (id == 0) return; Node.Unfollow(id); byEntity.Remove(id); Native.ara_remove(id); id = 0; mesh = 0; }
    public override void Stop() => Free();
}

/// <summary>Shows a loaded model with its parts, skeleton and materials.</summary>
[Menu("Visual", "component")]
public sealed unsafe class ModelView : Component
{
    ulong root;
    ulong[] objects = [];
    int loaded = -1;
    /// <summary>File in Assets, such as "Models/robot.glb".</summary>
    public Model? Model { get; set { field = value; Changed(); } }
    public Color Tint { get; set { field = value; Changed(); } } = Color.White;
    public Color Glow { get; set { field = value; Changed(); } } = Color.White;
    public Color Flash { get; set { field = value; Changed(); } } = Color.Black;
    public bool Rim { get; set { field = value; Changed(); } }
    [Range(0, 1)] public float Fade { get; set { field = value; Changed(); } }
    public bool Shadows { get; set { field = value; Changed(); } } = true;
    public float DrawDistance { get; set { field = value; Changed(); } }
    public bool Foreground { get; set { field = value; Changed(); } }
    /// <summary>The player does not see it, but shadows and mirrors do: the whole body in a first-person game whose view leaves out its head.</summary>
    public bool OnlyShadow { get; set { field = value; Changed(); } }
    protected internal override bool InEditor => true;
    internal ulong Root => root;
    static readonly Dictionary<ulong, ModelView> byEntity = [];
    internal ulong[] Shown => objects;
    internal static ModelView? Of(ulong entity) => byEntity.GetValueOrDefault(entity);

    /// <summary>A part you can move by code: wheels, doors, turrets, heads.</summary>
    public sealed class Handle
    {
        internal ModelView view = null!; internal Model.Part part = null!;
        internal Vector3 position; internal Quaternion rotation; internal Vector3 scale;
        void Send() => Native.ara_instance_local(view.root, part.Index, position, rotation, scale);
        public Vector3 Position { get => position; set { position = value; Send(); } }
        public Quaternion Rotation { get => rotation; set { rotation = value; Send(); } }
        public Vector3 Scale { get => scale; set { scale = value; Send(); } }
        public Model.Part Rest => part;
        /// <summary>Current place in the world, animation included.</summary>
        public Matrix4x4 World { get { Matrix4x4 m; Native.ara_instance_node(view.root, part.Index, &m); return m * view.Node.Matrix; } }
    }
    /// <summary>Get a part by name.</summary>
    public Handle? Part(string name)
    {
        Ensure();
        return Model?.Find(name) is { } p ? new() { view = this, part = p, position = p.Position, rotation = p.Rotation, scale = p.Scale } : null;
    }
    readonly Dictionary<string, Material> dressed = [];
    /// <summary>Use another material wherever this copy has the named one: team colours, car paint, a worn coat. Geometry stays shared.</summary>
    public ModelView Dress(string name, Material material)
    {
        if (Model?.Material(name) == null) { if (missed.Add((Model, name))) Log.Warn($"{Model?.Source}: no material named {name}. It has: {string.Join(", ", Model?.Materials.Select(m => m.Name) ?? [])}"); return this; }
        _ = material.Ready; dressed[name] = material; Wear(); return this;
    }
    static readonly HashSet<(Model?, string)> missed = [];
    void Wear()
    {
        if (root == 0 || dressed.Count == 0) return;
        var swaps = dressed.SelectMany(d => (ulong[])[Model!.Material(d.Key)!.Id, d.Value.Id]).ToArray();
        fixed (ulong* s = swaps) Native.ara_instance_dress(root, s, dressed.Count);
    }
    /// <summary>A node that stays on a bone or part, for held items and effects.</summary>
    public Node Attach(string part)
    {
        var n = Node.Spawn(part);
        n.Add<Attached>(a => { a.View = this; a.Part = part; });
        return n;
    }
    /// <summary>Put something into the closed fist of a person, by its handle at the origin: +Y comes out on the side of the thumb, +Z points where the knuckles do. Arms has weapons made this way.
    /// It follows every movement. Remove the node to let go. For a rifle, or a wheel that both hands hold, use Grip.</summary>
    public Node Hold(Mesh mesh, bool left = false, float thick = .032f) => Held(mesh, new() { View = this, Left = left, Thick = thick });
    /// <summary>Put a shield on the forearm: its face is +Z and its top +Y. It stays upright as the arm moves.</summary>
    public Node Strap(Mesh mesh, bool left = true) => Held(mesh, new() { View = this, Left = left, Strapped = true });
    Node Held(Mesh mesh, Held how) { var n = Node.Spawn(how.Strapped ? "shield" : "held"); n.Add<MeshView>(v => v.Mesh = mesh); n.Add(how); return n; }
    /// <summary>Turn the model into nodes with a mesh each, named like its parts, so every part can move, break and fall off on its own. Not for skeletons.</summary>
    public Node Split()
    {
        if (Model == null) return Node;
        var made = new Node[Model.Parts.Count];
        foreach (var p in Model.Parts)
        {
            var n = made[p.Index] = (p.Parent >= 0 ? made[p.Parent] : Node).Spawn(p.Name, p.Position); n.LocalRotation = p.Rotation; n.LocalScale = p.Scale;
            if (p.Mesh is { } mesh) { mesh = mesh.With([.. dressed.Select(d => (Model.Material(d.Key)!, d.Value))]); n.Add<MeshView>(v => { v.Mesh = mesh; v.Tint = Tint; }); }
        }
        var node = Node; Remove(); return node;
    }
    /// <summary>Leave out a bone and everything that hangs on it: the head of a first-person body, a limb that came off.</summary>
    public ModelView Hide(string part, bool hidden = true) { Ensure(); if (Model?.Find(part) is { } p) Native.ara_instance_hide(root, p.Index, hidden ? 1 : 0); return this; }
    public void Morph(string name, float weight) { Ensure(); Native.ara_instance_morph(root, name, weight); }

    void Ensure() { if (Model != null && loaded != Model.Id) Make(); }
    void Make()
    {
        Free();
        if (Model == null) return;
        loaded = Model.Id;
        root = Native.ara_instance_create(Model.Id);
        Node.Follow(root);
        var list = new ulong[4096];
        int n; fixed (ulong* l = list) n = Native.ara_instance_objects(root, l, list.Length);
        objects = list[..Math.Min(n, list.Length)];
        foreach (var o in objects) byEntity[o] = this;
        Wear();
    }
    public override void Start() => Ensure();
    protected override void Apply()
    {
        Ensure();
        if (Model == null) { Free(); return; }
        var o = new AraObject
        {
            color = Tint.Linear, emissive = Glow.Linear with { W = 1 }, rim = Flash.Linear with { W = Rim ? 3 : .01f }, draw_distance = DrawDistance, fade = Fade,
            flags = (running ? 0u : 1u) | (Shadows ? 0 : 2u) | (Foreground ? 4u : 0) | (OnlyShadow ? 32u : 0)
        };
        foreach (var id in objects) Native.ara_object_set(id, &o);
    }
    protected override void Toggled(bool on) => Apply();
    void Free()
    {
        if (root == 0) return;
        foreach (var o in objects) byEntity.Remove(o);
        Node.Unfollow(root); Native.ara_remove(root); root = 0; loaded = -1; objects = [];
    }
    public override void Stop() => Free();
}

/// <summary>Keeps a node on a bone.</summary>
public sealed unsafe class Attached : Component
{
    [Hide] public ModelView? View { get; set; }
    public string Part { get; set; } = "";
    ModelView.Handle? handle;
    public override void LateFrame()
    {
        handle ??= View?.Part(Part);
        if (handle != null && Matrix4x4.Decompose(handle.World, out _, out var r, out var t)) { Node.Position = t; Node.Rotation = r; }
    }
}

/// <summary>Plays and blends the animations of a ModelView.</summary>
[Menu("Visual", "film")]
public sealed unsafe class Animator : Component
{
    struct Playing { public int clip; public float time, speed, weight, fadeIn, fadeOut; public bool loop, leaving, additive; public int mask; public string name; public Action? done; public float hold; }
    readonly List<Playing> main = [], over = [];
    (int clip, float at)[] blend = [];
    float blendValue, blendPhase, blendWeight, blendRest;
    readonly Dictionary<int, (Vector3 target, Vector3 pole, Quaternion turn, bool exact, float weight)> reach = [];
    readonly Dictionary<int, (Vector3 target, float weight, float limit)> looks = [];
    /// <summary>Plays this when it starts.</summary>
    public string Clip { get; set; } = "";
    public float Speed { get; set; } = 1;
    /// <summary>Move the node with the animation instead of code.</summary>
    public bool RootMotion { get; set; }
    /// <summary>Name of the animation that has the most influence now.</summary>
    [Hide] public string Current => main.Count > 0 ? main[^1].name : "";
    ModelView? view;
    Model? Model => (view ??= Get<ModelView>())?.Model;
    int Index(string name) { int i = Model?.ClipIndex(name) ?? -1; if (i < 0) Log.Error($"{Node.Path}: no animation named {name}. It has: {string.Join(", ", Model?.Clips.Select(c => c.Name) ?? [])}"); return i; }
    /// <summary>Whether the model has an animation with this name.</summary>
    public bool Has(string name) => Model?.ClipIndex(name) >= 0;
    public override void Start() { if (Clip != "" && main.Count == 0 && blend.Length == 0) Play(Clip, 0); }

    /// <summary>Fade to an animation. Playing the current one again does nothing unless restart is set.</summary>
    public void Play(string name, float fade = .2f, bool loop = true, float speed = 1, bool restart = false, Action? done = null)
    {
        if (!restart && blend.Length == 0 && main.Count > 0 && main[^1].name == name) return;
        int i = Index(name);
        if (i < 0) return;
        blend = [];
        main.Add(new() { clip = i, name = name, speed = speed, loop = loop, fadeIn = fade, weight = fade <= 0 ? 1 : 0, done = done, mask = -1 });
    }
    /// <summary>Mix movements by speed in m/s: each comes with the speed at which it looks right, 0 for standing. Steps stay in time with each other and with the ground.</summary>
    public void Blend(float value, params (string name, float at)[] points)
    {
        if (blend.Length != points.Length) { blend = [.. points.Select(p => (Index(p.name), p.at)).Where(p => p.Item1 >= 0)]; blendWeight = main.Count > 0 ? 0 : 1; }
        blendValue = value;
    }
    /// <summary>Play once on top of everything else, on the whole body or from one bone outwards.</summary>
    public void Overlay(string name, string? fromBone = null, float fade = .15f, float speed = 1, bool additive = false, bool hold = false, Action? done = null)
    {
        int i = Index(name);
        if (i < 0) return;
        for (int k = 0; k < over.Count; ++k) { var o = over[k]; o.leaving = true; o.fadeOut = fade; over[k] = o; }
        over.Add(new() { clip = i, name = name, speed = speed, fadeIn = fade, fadeOut = fade, additive = additive, mask = fromBone != null ? Model?.Find(fromBone)?.Index ?? -1 : -1, done = done, hold = hold ? 1 : 0 });
    }
    public void StopOverlay(float fade = .2f) { for (int k = 0; k < over.Count; ++k) { var o = over[k]; o.leaving = true; o.fadeOut = fade; over[k] = o; } }
    /// <summary>Put a hand or foot on a point in the world. Weight 0 releases it. The knee or elbow bends towards the pole, a point relative to the node.
    /// Turn adds a rotation, seen from the node, to what the animation does with the hand: how far the thing it holds is turned from where it would be.</summary>
    public void Reach(string bone, Vector3 target, float weight = 1, Vector3? pole = null, Quaternion turn = default) { if (Model?.Find(bone) is not { } b) return; reach[b.Index] = (target, pole ?? default, turn, false, weight); Send(b.Index, reach[b.Index]); }
    /// <summary>The same with the rotation the bone shall have in the world.</summary>
    public void Place(string bone, Vector3 target, Quaternion rotation, float weight = 1, Vector3? pole = null) { if (Model?.Find(bone) is not { } b) return; reach[b.Index] = (target, pole ?? default, rotation, true, weight); Send(b.Index, reach[b.Index]); }
    void Send(int bone, (Vector3 target, Vector3 pole, Quaternion turn, bool exact, float weight) r) { if (view!.Root != 0) Native.ara_instance_ik(view.Root, bone, r.target, r.pole == default ? default : Node.ToWorld(r.pole), new(r.turn.X, r.turn.Y, r.turn.Z, r.turn.W), r.exact ? 1 : 0, r.weight); }
    /// <summary>Turn a bone towards a point in the world, within a limit in degrees.</summary>
    public void LookAt(string bone, Vector3 target, float weight = 1, float limit = 70) { if (Model?.Find(bone) is { } b) looks[b.Index] = (target, weight, limit); }

    static float Wrap(float t, float length, bool loop) => length <= 0 ? 0 : loop ? t % length : MathF.Min(t, length);
    public override void Frame()
    {
        if (view == null || Model is not { } model || view.Root == 0) return;
        float dt = Time.Delta * Speed;
        var states = stackalloc AraClipState[16];
        int n = 0;
        // Older animations stay underneath until the newest covers them.
        for (int i = 0; i < main.Count; ++i)
        {
            var p = main[i];
            float length = model.Clips[p.clip].Seconds;
            p.time += dt * p.speed; p.weight = p.fadeIn <= 0 ? 1 : MathF.Min(1, p.weight + Time.Delta / p.fadeIn);
            if (!p.loop && p.done != null && p.time >= length) { var d = p.done; p.done = null; main[i] = p; d(); if (i >= main.Count) break; p = main[i]; }
            main[i] = p;
            if (n < 8) states[n++] = new() { clip = p.clip, time = Wrap(p.time, length, p.loop), weight = p.weight, mask = -1 };
            if (p.weight >= 1 && i > 0) { main.RemoveRange(0, i); n = 1; states[0] = new() { clip = p.clip, time = Wrap(p.time, length, p.loop), weight = 1, mask = -1 }; i = 0; }
        }
        if (blend.Length > 0)
        {
            blendWeight = MathF.Min(1, blendWeight + Time.Delta / .2f);
            int hi = 0;
            while (hi < blend.Length - 1 && blend[hi].at < blendValue) ++hi;
            int lo = Math.Max(0, hi - 1);
            float t = Maths.Unlerp(blend[lo].at, blend[hi].at, blendValue), slow = blend[lo].at, fast = blend[hi].at;
            float a = model.Clips[blend[lo].clip].Seconds, b = model.Clips[blend[hi].clip].Seconds, length = Maths.Lerp(a, b, t);
            bool stands = slow <= 0; blendRest += dt;
            // From standing, the first steps are slow ones, not half ones. Between two gaits the length of the steps changes too.
            if (stands && hi > lo) { t = Maths.Smooth(0, .3f, blendValue / MathF.Max(.01f, fast)); length = b * MathF.Max(.01f, fast) / Math.Clamp(blendValue, fast * .45f, MathF.Max(fast, blendValue)); }
            else if (!stands && blendValue > 0) length *= Maths.Lerp(slow * a, fast * b, t) / MathF.Max(.05f, Maths.Lerp(a, b, t)) / blendValue;
            blendPhase = (blendPhase + dt / MathF.Max(.05f, length)) % 1;
            states[n++] = new() { clip = blend[lo].clip, time = stands ? blendRest % MathF.Max(.05f, a) : blendPhase * a, weight = blendWeight, mask = -1 };
            if (t > 0) states[n++] = new() { clip = blend[hi].clip, time = blendPhase * b, weight = t * (blendWeight >= 1 ? 1 : blendWeight), mask = -1 };
            if (blendWeight >= 1) main.Clear();
        }
        for (int i = 0; i < over.Count; ++i)
        {
            var p = over[i];
            float length = model.Clips[p.clip].Seconds;
            p.time += dt * p.speed;
            if (p.time >= length - p.fadeOut && p.hold == 0) p.leaving = true;
            p.weight = p.leaving ? p.weight - Time.Delta / MathF.Max(.01f, p.fadeOut) : MathF.Min(1, p.weight + Time.Delta / MathF.Max(.01f, p.fadeIn));
            if (p.weight <= 0 && p.leaving) { over.RemoveAt(i--); p.done?.Invoke(); continue; }
            over[i] = p;
            if (n < 16) states[n++] = new() { clip = p.clip, time = MathF.Min(p.time, length), weight = p.weight, additive = p.additive ? 1 : 0, mask = p.mask };
        }
        Vector3 motion;
        Native.ara_instance_pose(view.Root, states, n, &motion);
        if (RootMotion && World.Playing) Node.Position += Vector3.Transform(motion, Node.Rotation);
        foreach (var (bone, r) in reach) Send(bone, r);
        foreach (var (bone, l) in looks) Native.ara_instance_look(view.Root, bone, l.target, l.weight, l.limit * Maths.Degrees);
    }
}

public enum LightKind { Sun, Point, Spot, Area }
/// <summary>A lamp, spotlight, glowing panel or the sun.</summary>
[Menu("Light", "lightbulb")]
public sealed unsafe class Light : Component
{
    ulong id;
    public LightKind Kind { get; set { field = value; Changed(); } } = LightKind.Point;
    public Color Color { get; set { field = value; Changed(); } } = Color.White;
    /// <summary>About 8 for the sun, 20 to 500 for lamps.</summary>
    public float Power { get; set { field = value; Changed(); } } = 40;
    public float Range { get; set { field = value; Changed(); } } = 12;
    /// <summary>Full opening of a spotlight in degrees.</summary>
    [Range(1, 170)] public float Angle { get; set { field = value; Changed(); } } = 60;
    /// <summary>0 fades from the centre, 1 has a hard edge.</summary>
    [Range(0, 1)] public float Edge { get; set { field = value; Changed(); } } = .4f;
    /// <summary>Size of the lamp itself. Larger is softer.</summary>
    public float Radius { get; set { field = value; Changed(); } } = .05f;
    public Vector2 Panel { get; set { field = value; Changed(); } } = new(1, 1);
    public bool Shadows { get; set { field = value; Changed(); } }
    /// <summary>Visible beam in fog. Adds this much on top of the normal amount.</summary>
    public float Beam { get; set { field = value; Changed(); } }
    /// <summary>Image projected by a spotlight.</summary>
    public Texture? Mask { get; set { field = value; Changed(); } }
    protected internal override bool InEditor => true;

    public override void Start() { id = Native.ara_light_create(); Node.Follow(id); turn = 12; }
    bool casts; static int turn;
    /// <summary>Hand out shadow maps, a few times a second: to the sun, and to the lamps that matter most from where the camera is.</summary>
    internal static void Share()
    {
        if (++turn < 12 || !Camera.Seeing) return;
        turn = 0; bool any = World.Picture.Shadows != Ara.Shadows.Off; int left = any ? World.Picture.LampShadows : 0;
        // A lamp that has a map already keeps it a little longer, or two of the same strength would take turns
        foreach (var l in World.All<Light>().Where(l => l.Kind != LightKind.Sun && l.Shadows).OrderByDescending(l => l.Power / MathF.Max(9, Vector3.DistanceSquared(l.Position, Camera.Eye.at)) * (l.casts ? 1.3f : 1)).ToList()) l.Give(l.running && left-- > 0);
        foreach (var l in World.All<Light>()) if (l.Kind == LightKind.Sun) l.Give(any); else if (!l.Shadows) l.Give(false);
    }
    void Give(bool map) { if (casts != map) { casts = map; Changed(); } }
    protected override void Apply()
    {
        float outer = Angle * .5f * Maths.Degrees;
        var l = new AraLight
        {
            type = (int)Kind, color = Color.Linear3, intensity = running ? Power : 0, range = Range, outer = outer, inner = outer * Edge, radius = Radius, width = Panel.X, height = Panel.Y,
            volumetric = Beam, flags = (casts ? 1u : 0) | (Beam > 0 || Kind == LightKind.Sun ? 2u : 0) | (Kind == LightKind.Sun ? 8u : 0), mask = Mask?.Id ?? 0
        };
        Native.ara_light_set(id, &l);
    }
    protected override void Toggled(bool on) => Apply();
    public override void Stop() { Node.Unfollow(id); Native.ara_remove(id); id = 0; }
}

/// <summary>Morning, noon, dusk and night: a sun that crosses the sky and a moon that takes over. World.Day makes one, instead of World.Sun.</summary>
[Menu("Light", "sunrise")]
public sealed class Daylight : Component
{
    /// <summary>Time of day: the sun rises at 6, stands highest at 12 and sets at 18.</summary>
    [Range(0, 24)] public float Hour { get; set; } = 10;
    /// <summary>Minutes of play from one noon to the next. 0 keeps the hour.</summary>
    public float Minutes { get; set; }
    /// <summary>Degrees above the horizon at noon.</summary>
    [Range(5, 90)] public float Noon { get; set; } = 50;
    /// <summary>Where the sun stands at noon, in degrees from +Z. It rises 90 degrees before.</summary>
    public float South { get; set; } = 180;
    public float Power { get; set; } = 9;
    /// <summary>Brightness of the full moon. 0 leaves only the stars.</summary>
    public float Moon { get; set; } = .3f;
    public Color MoonColor { get; set; } = new(.62f, .76f, 1);
    /// <summary>How dark the picture may stay at night, 1 as bright as the day.</summary>
    [Range(.05f, 1)] public float NightExposure { get; set; } = .55f;
    /// <summary>Days since the start, with the hour as the fraction.</summary>
    [Hide] public double Days { get; private set; }
    /// <summary>1 by day, 0 at night, between them around sunrise and sunset.</summary>
    [Hide] public float Day { get; private set; } = 1;
    internal float Dusk;
    internal static Daylight? Now; internal float Height = 1;
    protected internal override bool InEditor => true;
    Light? light;
    /// <summary>Unit vector towards the sun at an hour.</summary>
    public Vector3 Sun(float hour)
    {
        float a = (hour - 6) / 12 * MathF.PI; var south = Maths.Around(South);
        return Vector3.Cross(Vector3.UnitY, south) * -MathF.Cos(a) + (Vector3.UnitY * MathF.Sin(Noon * Maths.Degrees) + south * MathF.Cos(Noon * Maths.Degrees)) * MathF.Sin(a);
    }
    public override void Start()
    {
        var n = Node.Spawn("Light"); n.Helper = true;
        light = n.Add<Light>(l => l.Kind = LightKind.Sun); Now = this; Place();
    }
    public override void Tick() { if (Minutes > 0) { float step = Time.Step / 60 / Minutes; Days += step; Hour = (Hour + step * 24) % 24; } }
    public override void Frame() => Place();
    void Place()
    {
        if (light == null) return;
        var sun = Sun(Hour); float up = Height = sun.Y; Day = Maths.Smooth(-.24f, 0, up);
        // One light is enough, because the moon is full: it takes over at dusk, when both are equally bright, and already stands above the hills then.
        bool night = up < -.12f; Dusk = Maths.Smooth(.02f, -.06f, up) * Maths.Smooth(-.42f, -.12f, up);
        // Below the horizon the sun sinks at half its speed, so the glow of dusk lasts
        var from = (night ? new Vector3(-sun.X, MathF.Max(.5f, -sun.Y), -sun.Z) : up < 0 ? sun with { Y = up * .5f } : sun).Unit();
        light.Node.Rotation = Maths.Look(-from, MathF.Abs(from.Y) > .98f ? Vector3.UnitZ : Vector3.UnitY);
        float late = Maths.Smooth(-.12f, -.26f, up), power = night ? Moon * Maths.Lerp(.8f, 1, late) : Power * Maths.Lerp(1.5f, 1, Maths.Smooth(-.12f, -.03f, up)); var color = night ? Color.Mix(new(1, .72f, .82f), MoonColor, late) : Color.White;
        if (light.Power != power) light.Power = power; if (light.Color != color) light.Color = color;
    }
    public override void Stop() { if (Now == this) Now = null; }
}

/// <summary>The eye. With several, the enabled one with the highest Priority shows. Those of a player, such as ThirdPerson, have 1.</summary>
[Menu("Visual", "camera")]
public sealed unsafe class Camera : Component
{
    /// <summary>Vertical field of view in degrees.</summary>
    [Range(10, 130)] public float Fov { get; set; } = 60;
    public float Near { get; set; } = .1f;
    public float Far { get; set; } = 5000;
    /// <summary>Visible height in metres for a camera without perspective, 0 for a normal one.</summary>
    public float Ortho { get; set; }
    /// <summary>Metres to the sharp plane. Aperture sets how blurred the rest is, 0 keeps everything sharp.</summary>
    public float Focus { get; set; } = 10;
    [Range(0, 20)] public float Aperture { get; set; }
    public int Priority { get; set; }
    /// <summary>Where the player hears from when that is not the eye, such as the place a high camera looks at. MapCamera sets it.</summary>
    [Hide] public Vector3? Ears { get; set; }
    /// <summary>Draw into this image instead of the window, made with Texture.Canvas(w, h, true): monitors, maps, cameras of a robot. Use it as the GlowMap of a material or in Ui.Image.</summary>
    [Hide] public Texture? Into { get; set; }
    /// <summary>Seconds between pictures of a camera that draws into an image.</summary>
    public float Interval { get; set; }
    ulong eye;
    internal void SendImage()
    {
        if (eye == 0 && Into == null) return;
        if (eye == 0) eye = Native.ara_eye_create();
        Matrix4x4.Decompose(Node.Matrix, out _, out var r, out var p);
        var v = new AraEye { canvas = running && Into is { } i ? i.Id : 0, position = p, rotation = r, fov = Fov * Maths.Degrees, near_plane = Near, far_plane = Far, ortho = Ortho, every = Interval };
        Native.ara_eye_set(eye, &v);
    }
    public override void Stop() { if (eye != 0) Native.ara_remove(eye); eye = 0; }
    /// <summary>The camera that shows now.</summary>
    public static Camera? Main { get; private set; }
    float shake;
    bool cut = true;
    /// <summary>Shake with the strength of an event: .2 footstep, .5 shot, 1 explosion.</summary>
    public static void Shake(float strength) { if (Main is { } c) c.shake = MathF.Min(1.5f, c.shake + strength); }
    /// <summary>Shake that fades with distance from the event.</summary>
    public static void Shake(float strength, Vector3 at, float reach) { if (Main is { } c) Shake(strength * (1 - Maths.Clamp01(Vector3.Distance(at, c.Position) / reach))); }
    /// <summary>Call after jumping somewhere else, so nothing smears across the cut.</summary>
    public void Cut() => cut = true;
    internal override void Teleported() => cut = true;

    internal static Camera? last;
    /// <summary>Place of the eye in this frame.</summary>
    internal static (Vector3 at, Quaternion turn) Eye { get; private set; } = (default, Quaternion.Identity);
    /// <summary>There was a frame, so Eye says something. The editor has one without any camera in the scene.</summary>
    internal static bool Seeing { get; private set; }
    internal static float Reach { get; private set; } = 1000;
    internal static void Send(float dt)
    {
        Camera? best = null;
        foreach (var c in World.All<Camera>()) if (c.running && c.started && c.Into == null && (best == null || c.Priority > best.Priority)) best = c;
        Main = best;
        if (best?.Get<FlatCamera>() is { } flat) { best.shake = MathF.Max(0, best.shake - dt * 1.6f); flat.Send(best.shake, dt, best.cut || last != best); best.cut = false; last = best; return; }
        Flat.Off();
        if (best == null) { Send(new(0, 2, -8), Quaternion.Identity, 57, .1f, 1000, 0, 10, 0, false); return; }
        var node = best.Node;
        Matrix4x4.Decompose(node.Matrix, out _, out var r, out var p);
        if (best.shake > .001f)
        {
            float t = (float)Time.Now * 24, k = best.shake * best.shake;
            r *= Maths.Angles(Noise.At(t, 0, 1) * 3 * k, Noise.At(t, 0, 2) * 3 * k, Noise.At(t, 0, 3) * 4 * k);
            p += Vector3.Transform(new(Noise.At(t, 0, 4) * .12f * k, Noise.At(t, 0, 5) * .12f * k, 0), r);
            best.shake = MathF.Max(0, best.shake - dt * 1.6f);
        }
        Send(p, r, best.Fov, best.Near, best.Far, best.Ortho, best.Focus, best.Aperture, best.cut || last != best);
        if (best.Ears is { } ears) Audio.Listener(ears, r);
        best.cut = false; last = best;
    }
    internal static void Send(Vector3 p, Quaternion r, float fov, float near, float far, float ortho, float focus, float aperture, bool cut)
    {
        var v = new AraCamera { position = p, rotation = r, fov = fov * Maths.Degrees, near_plane = near, far_plane = far, ortho = ortho, focus = focus, aperture = aperture, cut = cut ? 1 : 0 };
        Native.ara_camera(&v);
        Eye = (p, r); Reach = far; Seeing = true;
        Audio.Listener(p, r);
    }
    /// <summary>Where a world point appears, in interface units. Z is the distance ahead, negative behind the camera.</summary>
    public static Vector3 ToScreen(Vector3 world) { Vector3 s; Native.ara_project(1, &world, &s); var u = Ui.FromPixels(new(s.X, s.Y)); return new(u.X, u.Y, s.Z); }
    /// <summary>The ray under a point of the interface, such as Ui.Mouse.</summary>
    public static (Vector3 from, Vector3 direction) Ray(Vector2 at) { Vector3 o, d; Native.ara_unproject(Ui.ToPixels(at), &o, &d); return (o, d); }
}

/// <summary>Reflections and ambient light for a room or area.</summary>
[Menu("Light", "globe")]
public sealed unsafe class Probe : Component
{
    ulong id;
    /// <summary>Area it is responsible for.</summary>
    public Vector3 Size { get; set { field = value; Changed(); } } = new(10, 5, 10);
    public int Resolution { get; set { field = value; Changed(); } } = 128;
    /// <summary>Redraw all the time, for moving light. Costs a lot.</summary>
    public bool Live { get; set { field = value; Changed(); } }
    protected internal override bool InEditor => true;
    protected override void Apply() { Free(); id = Native.ara_probe_create(Position, Size / 2, Resolution, Live ? 1 : 0); }
    public void Refresh() { if (id != 0) Native.ara_probe_refresh(id); }
    void Free() { if (id != 0) Native.ara_remove(id); id = 0; }
    public override void Stop() => Free();
}

/// <summary>An image projected onto whatever is inside its box: posters, stains, bullet holes, road markings.</summary>
[Menu("Visual", "image")]
public sealed unsafe class Decal : Component
{
    ulong id;
    public Texture? Map { get; set { field = value; Changed(); } }
    public Texture? NormalMap { get; set { field = value; Changed(); } }
    public Texture? SurfaceMap { get; set { field = value; Changed(); } }
    public Color Color { get; set { field = value; Changed(); } } = Color.White;
    public float Glow { get; set { field = value; Changed(); } }
    /// <summary>Fades it out on surfaces that turn away.</summary>
    [Range(0, 8)] public float Slope { get; set { field = value; Changed(); } } = 1;
    protected internal override bool InEditor => true;
    public override void Start() { id = Native.ara_decal_create(); Node.Follow(id); }
    protected override void Apply()
    {
        var d = new AraDecal { color = running ? Color.Linear : default, emissive = Glow, normal = 1, slope = Slope, uv = new(1, 1, 0, 0) };
        d.maps[0] = Map?.Id ?? 0; d.maps[1] = NormalMap?.Id ?? 0; d.maps[2] = SurfaceMap?.Id ?? 0;
        Native.ara_decal_set(id, &d);
    }
    protected override void Toggled(bool on) => Apply();
    public override void Stop() { Node.Unfollow(id); Native.ara_remove(id); id = 0; }
    /// <summary>Put a mark on a surface. The oldest marks disappear when there are many.</summary>
    public static Decal Mark(Hit hit, Texture map, float size, Color? color = null)
    {
        var n = World.Spawn("Mark", hit.Point);
        n.LocalScale = new(size, size, MathF.Max(.3f, size * .5f));
        n.Rotation = Maths.Look(-hit.Normal, MathF.Abs(hit.Normal.Y) > .9f ? Vector3.UnitZ : null) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Rng.Game.Range(0, MathF.Tau));
        if (hit.Node is { } on && hit.Body?.Kind != BodyKind.Static) n.SetParent(on);
        var d = n.Add<Decal>(x => { x.Map = map; x.Color = color ?? Color.White; });
        marks.Enqueue(n);
        while (marks.Count > 300) marks.Dequeue().Destroy();
        return d;
    }
    static readonly Queue<Node> marks = [];
}

/// <summary>A circle drawn on the ground: how far a tower shoots, what is selected, where something will land. It follows the land and moves with its node.</summary>
[Menu("Visual", "circle-dashed")]
public sealed class Ring : Component
{
    public float Radius { get; set { field = value; Changed(); } } = 3;
    /// <summary>Width of the line in metres.</summary>
    public float Line { get; set { field = value; Changed(); } } = .15f;
    public Color Color { get; set { field = value; Changed(); } } = Color.White;
    /// <summary>How strongly the inside is tinted, more towards the line.</summary>
    [Range(0, 1)] public float Fill { get; set { field = value; Changed(); } } = .15f;
    /// <summary>Gaps in the line, 0 for none.</summary>
    [Range(0, 64)] public int Dashes { get; set { field = value; Changed(); } }
    /// <summary>Shines by itself, so it shows at night.</summary>
    public float Glow { get; set { field = value; Changed(); } } = .4f;
    /// <summary>Metres above and below the node that it can lie on.</summary>
    public float Reach { get; set { field = value; Changed(); } } = 4;
    Decal? disc; static readonly Dictionary<(int, int, int, bool), Texture> drawn = [];
    protected internal override bool InEditor => true;
    protected override void Apply()
    {
        if (disc == null) { var n = Node.Spawn("Ring"); n.Helper = true; n.LocalRotation = Maths.Angles(90, 0, 0); disc = n.Add<Decal>(); }
        // Few images serve all sizes: what counts is how wide the line is compared to the circle.
        float r = MathF.Max(.05f, Radius); int line = (int)MathF.Round(MathF.Log2(Math.Clamp(Line / r, .002f, .9f)) * 4), fill = (int)MathF.Round(Fill * 20); bool large = r > 6;
        if (!drawn.TryGetValue((line, fill, Dashes, large), out var map))
        {
            float w = MathF.Pow(2, line / 4f); int gaps = Dashes, size = large ? 1024 : 256; float soft = 3f / size;
            drawn[(line, fill, Dashes, large)] = map = Texture.Paint(size, size, (u, v) =>
            {
                float x = u * 2 - 1, y = v * 2 - 1, d = MathF.Sqrt(x * x + y * y), edge = 1 - soft; if (d > 1) return Color.White.Fade(0);
                float on = Maths.Smooth(edge - w - soft, edge - w, d) * Maths.Smooth(1, edge, d);
                if (gaps > 0) on *= Maths.Smooth(.30f, .27f, MathF.Abs((MathF.Atan2(y, x) / MathF.Tau * gaps % 1 + 1) % 1 - .5f));
                return Color.White.Fade(MathF.Max(on, d < edge ? fill / 20f * (.25f + .75f * d * d * d) : 0));
            });
        }
        disc.Node.LocalScale = new(r * 2, r * 2, MathF.Max(.1f, Reach)); disc.Map = map; disc.Color = Color; disc.Glow = Glow; disc.Slope = 0; disc.Node.Active = running;
    }
    protected override void Toggled(bool on) => Apply();
    public override void Stop() { disc?.Node.Destroy(); disc = null; }
}

/// <summary>Shortcuts that make a node with its parts in one call.</summary>
public static partial class World
{
    /// <summary>A mesh in the world. Add a body to make it solid. Without a name it is called after the mesh, so Kit.Barrel makes a Barrel.</summary>
    public static Node Show(Mesh mesh, Material? material = null, Vector3 at = default, Quaternion? rotation = null, BodyKind? body = null, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(mesh))] string? name = null)
    {
        var kind = mesh.Source?.Split(' ', '/')[0] ?? name?.Split('(', '[', ' ')[0].Split('.').LastOrDefault(w => w is not ("" or "Value" or "Mesh" or "Build" or "Pick" or "Get")) ?? "mesh";
        var n = Spawn(char.ToUpperInvariant(kind[0]) + kind[1..], at, rotation);
        n.Add<MeshView>(v => { v.Mesh = mesh; v.Material = material; });
        if (body is { } k) n.Add<Body>(b => b.Kind = k);
        return n;
    }
    public static Node Box(Vector3 at, Vector3 size, Material? material = null, BodyKind? body = BodyKind.Static) => Show(Mesh.Box(size), material, at, null, body);
    public static Node Ball(Vector3 at, float radius, Material? material = null, BodyKind? body = BodyKind.Dynamic) => Show(Mesh.Ball(radius), material, at, null, body);
    /// <summary>Level ground around the origin.</summary>
    public static Node Ground(float size = 200, Material? material = null)
    {
        var n = Show(Mesh.Plane(size, size, 1), material);
        n.Name = "Ground";
        n.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes.Add(Shape.Box(new(size, 1, size)).At(new(0, -.5f, 0))); });
        return n;
    }
    public static ModelView Model(string path, Vector3 at = default, float scale = 1, Quaternion? rotation = null)
    {
        var n = Spawn(System.IO.Path.GetFileNameWithoutExtension(path), at, rotation);
        return n.Add<ModelView>(v => v.Model = Ara.Model.Load(path, scale));
    }
    public static Light Lamp(Vector3 at, Color color, float power = 40, float range = 12, bool shadows = false)
        => Spawn("Lamp", at).Add<Light>(l => { l.Color = color; l.Power = power; l.Range = range; l.Shadows = shadows; });
    /// <summary>The sun. Heading and height in degrees say where it stands in the sky.</summary>
    public static Light Sun(float heading = 130, float height = 45, float power = 9, Color? color = null)
    {
        var n = Spawn("Sun");
        n.Rotation = Maths.Angles(height, heading + 180);
        return n.Add<Light>(l => { l.Kind = LightKind.Sun; l.Power = power; l.Color = color ?? Color.White; });
    }
    /// <summary>A world far below or beyond, with its air. A camera has to see that far: Far is 5000 m unless you raise it.</summary>
    public static Node Planet(Vector3 at, float radius, Material? surface = null, Color? air = null, float airHeight = .035f)
    {
        var n = Show(Mesh.Ball(1, 192), surface ?? Surfaces.Planet(), at); n.Name = "Planet"; n.LocalScale = new(radius); var v = n.Get<MeshView>()!; v.Shadows = false; v.Sky = true;
        if (airHeight > 0) { var a = n.Spawn("Air"); a.LocalScale = new(1 + airHeight); a.Add<MeshView>(v => { v.Mesh = Mesh.Ball(1, 192); v.Material = Surfaces.Air(1 / (1 + airHeight), air); v.Shadows = false; v.Sky = true; }); }
        return n;
    }
    /// <summary>A sun that moves. minutes is how long a day lasts in play, 0 stands still at the hour.</summary>
    public static Daylight Day(float hour = 10, float minutes = 24) => Spawn("Daylight").Add<Daylight>(d => { d.Hour = hour; d.Minutes = minutes; });
    /// <summary>How high the sun stands: 1 overhead, 0 on the horizon, below 0 at night.</summary>
    public static float SunHeight => Daylight.Now?.Height ?? (All<Light>().FirstOrDefault(l => l.Kind == LightKind.Sun) is { } l ? -l.Node.Forward.Y : 1);
    /// <summary>Starlight and the glow of the night sky, 0 by day.</summary>
    internal static float Dark => Daylight.Now is { } d ? 1 - d.Day : 0;
    internal static float DayExposure => Daylight.Now is { } d ? Maths.Lerp(d.NightExposure, 1, d.Day) * (1 + d.Dusk) : 1;
    public static Camera Camera(Vector3 at, Vector3 lookAt, float fov = 60)
    {
        var n = Spawn("Camera", at);
        n.LookAt(lookAt);
        return n.Add<Camera>(c => c.Fov = fov);
    }
}
