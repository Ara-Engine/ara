namespace Ara;

/// <summary>Many copies of one mesh that your code moves: bullets, birds, crowds of ships, a thousand soldiers. Far cheaper than a node each.
/// Set Count, then give every copy its place in Tick, with swarm[i] = matrix. The movement between ticks is smoothed, as for nodes.</summary>
public sealed unsafe class Swarm : Component
{
    static readonly List<Swarm> all = [];
    public Mesh? Mesh { get; set { field = value; Changed(); } }
    /// <summary>Replaces the material of the mesh.</summary>
    public Material? Material { get; set { field = value; Changed(); } }
    public bool Shadows { get; set { field = value; Changed(); } } = true;
    /// <summary>Metres after which copies disappear, 0 never.</summary>
    public float DrawDistance { get; set { field = value; Changed(); } }
    /// <summary>How many are shown. A copy keeps its number: hide one with a scale of 0, or move the last one into its place with Take.</summary>
    [Hide] public int Count
    {
        get; set
        {
            if (value > now.Length) { int room = Math.Max(value, now.Length * 2); Array.Resize(ref now, room); Array.Resize(ref before, room); Array.Resize(ref at, room); Array.Resize(ref tint, room); Array.Resize(ref glow, room); }
            for (int i = field; i < value; ++i) { now[i] = default; at[i] = -1; tint[i] = glow[i] = Vector4.One; painted = false; }
            field = value;
        }
    }
    Matrix4x4[] now = new Matrix4x4[16], before = new Matrix4x4[16], shown = []; long[] at = new long[16]; Vector4[] tint = new Vector4[16], glow = new Vector4[16]; ulong[] ids = []; ulong mesh; int live; bool painted;
    /// <summary>Place of a copy in the world.</summary>
    public Matrix4x4 this[int i]
    {
        get => now[i];
        set
        {
            long tick = World.phase == World.Phase.Tick ? Time.Tick : -1; // places given for a frame are exact
            if (at[i] != tick || tick < 0) { before[i] = at[i] < 0 || tick < 0 ? value : now[i]; at[i] = tick; }
            now[i] = value;
        }
    }
    public void Set(int i, Vector3 position, Quaternion rotation, float scale = 1) => this[i] = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
    /// <summary>Its place, and the one it had a tick ago. For lists whose order changes, where a number is another copy in every tick.</summary>
    public void Move(int i, Matrix4x4 from, Matrix4x4 to) { before[i] = from; now[i] = to; at[i] = Time.Tick; }
    /// <summary>Put a copy somewhere else at once, without smoothing the way there.</summary>
    public void Jump(int i, Matrix4x4 place) { at[i] = -1; this[i] = place; }
    /// <summary>Multiplies the colour and the glow of one copy.</summary>
    public void Paint(int i, Color color, Color? shine = null) { tint[i] = color.Linear; glow[i] = (shine ?? Color.White).Linear with { W = 1 }; painted = false; }
    /// <summary>Add one at the end and return its number.</summary>
    public int Add(Matrix4x4 place) { Count++; this[Count - 1] = place; return Count - 1; }
    /// <summary>Take one away. The last one gets its number.</summary>
    public void Take(int i) { int last = Count - 1; (now[i], before[i], at[i], tint[i], glow[i]) = (now[last], before[last], at[last], tint[last], glow[last]); painted = false; Count = last; }

    protected internal override bool InEditor => true;
    public override void Start() => all.Add(this);
    protected override void Apply() { if (Material != null) _ = Material.Ready; painted = false; }
    protected override void Toggled(bool on) => painted = false;
    public override void Stop() { all.Remove(this); if (ids.Length > 0) fixed (ulong* p = ids) Native.ara_remove_many(ids.Length, p); ids = []; live = 0; mesh = 0; }

    AraObject Look(int i, bool on) => new() { color = tint[i], emissive = glow[i], rim = new(0, 0, 0, .01f), draw_distance = DrawDistance, flags = (on ? 0u : 1u) | (Shadows ? 0 : 2u) };
    internal static void SendAll() { foreach (var s in all) s.Send(); }
    void Send()
    {
        if (Mesh is not { } m) return;
        ulong want = Material != null ? m.Variant(0, Material.Id) : m.Id; int count = running ? Count : 0;
        if (want != mesh) { if (ids.Length > 0) fixed (ulong* p = ids) Native.ara_remove_many(ids.Length, p); ids = []; live = 0; mesh = want; }
        if (count > ids.Length)
        {
            // Room for more than needed now, so that growing one by one stays cheap
            int first = ids.Length, room = Math.Max(count, first + Math.Max(16, first / 2)); Array.Resize(ref ids, room); Array.Resize(ref shown, room); var none = new Matrix4x4[room - first]; var hidden = new AraObject { color = Vector4.One, emissive = Vector4.One, flags = 1 };
            fixed (Matrix4x4* p = none) fixed (ulong* o = ids) Native.ara_scatter(mesh, room - first, p, &hidden, o + first);
        }
        if (!painted) for (int i = 0; i < count; ++i) { var o = Look(i, true); Native.ara_object_set(ids[i], &o); }
        else for (int i = live; i < count; ++i) { var o = Look(i, true); Native.ara_object_set(ids[i], &o); }
        for (int i = count; i < live; ++i) { var o = new AraObject { flags = 1 }; Native.ara_object_set(ids[i], &o); }
        painted = true; live = count; if (count == 0) return;
        float k = Time.Blend; long tick = Time.Tick - 1;
        for (int i = 0; i < count; ++i) shown[i] = at[i] == tick && k < 1 ? Matrix4x4.Lerp(before[i], now[i], k) : now[i];
        fixed (ulong* o = ids) fixed (Matrix4x4* p = shown) Native.ara_transforms(count, o, p);
    }
}
