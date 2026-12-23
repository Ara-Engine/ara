using System.IO.Compression;
using System.Runtime.InteropServices;
namespace Ara;

// What was dug and built: packed for saves and scenes, and told to the other machines of a network game.

abstract partial class Voxels
{
    /// <summary>The points that were changed, as they are now. The arrays never change in place, so this only copies references.</summary>
    internal Dictionary<(int x, int y, int z), (short[]? at, byte[]? kind, bool changed)> Kept => chunks.ToDictionary(c => c.Key, c => (c.Value.at, c.Value.kind, c.Value.changed));
    /// <summary>How the ground was before anybody dug, but with its caves.</summary>
    internal Dictionary<(int x, int y, int z), (short[]? at, byte[]? kind, bool changed)> natural = [];
    internal void Return(Dictionary<(int x, int y, int z), (short[]? at, byte[]? kind, bool changed)> state)
    {
        foreach (var key in chunks.Keys.Union(state.Keys).ToArray()) { var to = state.GetValueOrDefault(key); Put(key, to.at, to.kind, to.changed); }
    }
    void Put((int x, int y, int z) key, short[]? at, byte[]? kind, bool changed)
    {
        if (!chunks.TryGetValue(key, out var c)) c = chunks[key] = new(); c.changed = changed; if (c.at == at && c.kind == kind) return; var was = c.at; c.at = at; c.kind = kind;
        int x0 = key.x * N, y0 = key.y * N, z0 = key.z * N; Mark(x0 - 2, x0 + N, y0 - 2, y0 + N, z0 - 2, z0 + N);
        for (int z = 0; z < N; ++z) for (int x = 0; x < N; ++x)
        {
            int low = N, high = -1; for (int y = 0; y < N; ++y) if ((at?[Index(x, y, z)] ?? Same) != Same || (was?[Index(x, y, z)] ?? Same) != Same) { low = Math.Min(low, y); high = y; }
            if (high >= 0) Changed(x0 + x, y0 + low, y0 + high, z0 + z);
        }
        var a = Vector3.Transform(Origin + new Vector3(x0, y0, z0) * Cell, Parent.Matrix); var b = Vector3.Transform(Origin + new Vector3(x0 + N, y0 + N, z0 + N) * Cell, Parent.Matrix); Skylight.Changed(Vector3.Min(a, b), Vector3.Max(a, b));
    }
    /// <summary>What was changed in some chunks, or in all of them, in few bytes.</summary>
    internal byte[] Pack(IEnumerable<(int x, int y, int z)>? only = null)
    {
        var some = (only ?? chunks.Where(c => c.Value.changed).Select(c => c.Key)).ToArray(); if (some.Length == 0 && only == null) return []; var w = new Wire(1 << 16); w.Count((ulong)some.Length); var q = new byte[N * N * N];
        foreach (var key in some)
        {
            var c = chunks[key]; var (cave, veins, _) = natural.GetValueOrDefault(key); w.Short(key.x); w.Short(key.y); w.Short(key.z); w.Byte((c.at != null ? 1 : 0) | (c.kind != null ? 2 : 0));
            // Only what differs from the ground with its caves. One byte for a distance is a few millimetres, and what side of the surface a point is on stays right
            if (c.at is { } at) { for (int i = 0; i < q.Length; ++i) { int v = at[i]; q[i] = v == Same || cave != null && cave[i] == v ? (byte)0 : (byte)Math.Clamp((int)MathF.Round(v / Full * 127) + 128, v < 0 ? 1 : 128, v < 0 ? 127 : 255); } w.Bytes(q); }
            if (c.kind is { } kind) { for (int i = 0; i < q.Length; ++i) q[i] = kind[i] == (veins?[i] ?? 0) ? (byte)255 : kind[i]; w.Bytes(q); }
        }
        return Tight(w.Data.AsSpan(0, w.At));
    }
    /// <summary>Put back what Pack made: as all there is, or on top of what was dug since.</summary>
    internal void Unpack(ReadOnlySpan<byte> data, bool all)
    {
        var state = new Dictionary<(int x, int y, int z), (short[]? at, byte[]? kind, bool changed)>(all ? natural : Kept);
        if (data.Length > 0)
        {
            var loose = Loose(data); var w = new Wire(loose, 0, loose.Length);
            for (int n = w.Many(); n > 0; --n)
            {
                var key = ((int)(short)w.Short(), (int)(short)w.Short(), (int)(short)w.Short()); int has = w.Byte(); var (at, kind, _) = natural.GetValueOrDefault(key);
                if ((has & 1) != 0) { var q = w.Bytes(); if (q.Length != N * N * N) throw new InvalidDataException("not ground"); at = at != null ? (short[])at.Clone() : Empty(); for (int i = 0; i < q.Length; ++i) if (q[i] != 0) at[i] = (short)((q[i] - 128) * Full / 127 is var v && q[i] < 128 ? MathF.Min(v, -1) : v); }
                if ((has & 2) != 0) { var q = w.Bytes(); if (q.Length != N * N * N) throw new InvalidDataException("not ground"); kind = kind != null ? (byte[])kind.Clone() : new byte[q.Length]; for (int i = 0; i < q.Length; ++i) if (q[i] != 255) kind[i] = (byte)Math.Min(q[i], 2 + Ores.Count); }
                state[key] = (at, kind, true);
            }
        }
        Return(state);
    }
    internal static byte[] Tight(ReadOnlySpan<byte> data) { var m = new MemoryStream(); using (var z = new BrotliStream(m, CompressionLevel.Fastest)) z.Write(data); return m.ToArray(); }
    internal static byte[] Loose(ReadOnlySpan<byte> data) { var m = new MemoryStream(); using (var z = new BrotliStream(new MemoryStream(data.ToArray()), CompressionMode.Decompress)) z.CopyTo(m); return m.ToArray(); }

    // ---- with others
    /// <summary>A change that this machine made, for the others. local is the shape in the space of the ground.</summary>
    internal void Tell(Component ground, Do what, Form local, int kind, float strength, List<(int x, int y, int z)> touched)
    {
        if (!Net.On || Net.Echo || touched.Count == 0) return; var w = new Wire();
        if (local.kind == Form.Is.Own) { w.Byte(Together.Pieces); w.Bytes(Pack(touched)); } else { w.Byte(Together.Shape); w.Byte((int)what); w.Byte(kind); w.Float(strength); local.Write(w); }
        Together.Say(ground, w.Taken);
    }
    internal void Hear(int op, Wire w)
    {
        if (op == Together.Pieces) { Unpack(w.Bytes(), false); return; }
        var what = (Do)w.Byte(); int kind = Math.Min(w.Byte(), 2 + Ores.Count); float strength = w.Float(); Change(what, Form.Read(w), kind, strength);
    }
}

public sealed partial class Form
{
    internal void Write(Wire w)
    {
        w.Byte((int)kind); w.Count((ulong)points.Length); foreach (var p in points) w.Point(p); w.Float(radius); w.Point(size); w.Float(turn.X); w.Float(turn.Y); w.Float(turn.Z); w.Float(turn.W);
        w.Float(rough); if (rough > 0) { w.Float(grain); w.Count((uint)seed); w.Point(shift); }
    }
    internal static Form Read(Wire w)
    {
        var f = new Form { kind = (Is)w.Byte() }; if (f.kind >= Is.Own) throw new InvalidDataException("not a shape"); f.points = new Vector3[w.Many()]; if (f.points.Length < (f.kind is Is.Ball or Is.Box or Is.Tunnel ? 1 : 2)) throw new InvalidDataException("not a shape");
        for (int i = 0; i < f.points.Length; ++i) f.points[i] = w.Point(); f.radius = w.Float(); f.size = w.Point(); f.turn = Quaternion.Normalize(new(w.Float(), w.Float(), w.Float(), w.Float()));
        f.rough = w.Float(); if (f.rough > 0) { f.grain = MathF.Max(.01f, w.Float()); f.seed = (int)w.Count(); f.shift = w.Point(); }
        f.Measured(); if (f.Bounds.Size is var s && MathF.Max(s.X, MathF.Max(s.Y, s.Z)) > 2000) throw new InvalidDataException("too large a shape"); return f;
    }
}

/// <summary>Keeps ground the same on all machines of a network game. Whoever digs sees it at once and tells the host, who puts everything in order and tells everybody. What the host has not
/// confirmed yet is done again on top of what the others did, so that all end up with the same. Whoever joins later asks for all that was changed.</summary>
static class Together
{
    internal const int All = 0, Shape = 1, Pieces = 2, Blocks = 3;
    /// <summary>What happened to a piece of ground, and which player did it.</summary>
    public readonly record struct Dug(uint Ground, byte[] What, int By);
    public readonly record struct Ask(uint Ground);
    static readonly Dictionary<uint, Queue<byte[]>> mine = [];

    internal static void Listen()
    {
        Net.Own<Dug>((m, by) =>
        {
            if (Net.Decides)
            {
                if (Find(m.Ground) is not { } g || m.What is not [not All, ..]) return; Do(g, m.What); Net.Others(m with { By = by });
            }
            else if (m.By == Net.Me && m.What is [not All, ..]) { if (mine.TryGetValue(m.Ground, out var q)) q.TryDequeue(out _); }
            else if (Find(m.Ground) is { } g) { Do(g, m.What); if (mine.TryGetValue(m.Ground, out var q)) foreach (var again in q) if (again is not [Shape, (byte)Voxels.Do.Soften, ..]) Do(g, again); }
        });
        Net.Own<Ask>((m, by) => { if (Net.Decides && Find(m.Ground) is { } g) Net.Only(new Dug(m.Ground, [All, .. Changes(g)], 0), by); });
    }
    /// <summary>This machine changed something.</summary>
    internal static void Say(Component ground, byte[] what)
    {
        uint id = Id(ground); if (Net.Decides) { Net.Others(new Dug(id, what, 0)); return; }
        if (!mine.TryGetValue(id, out var q)) mine[id] = q = []; q.Enqueue(what); Net.Only(new Dug(id, what, Net.Me), 0);
    }
    /// <summary>All of it was replaced, by a save that was loaded.</summary>
    internal static void Replaced(Component ground) { if (Net.On && Net.Decides && !Net.Echo) Net.Others(new Dug(Id(ground), [All, .. Changes(ground)], 0)); }
    /// <summary>Ground is there now. A guest wants to know what happened to it before.</summary>
    internal static void Here(Component ground) { if (Net.On && !Net.Decides) { mine.Remove(Id(ground)); Net.Only(new Ask(Id(ground)), 0); } }
    internal static void Joined() { mine.Clear(); foreach (var g in World.All<Terrain>().Concat<Component>(World.All<Volume>()).Concat(World.All<Blocks>()).ToArray()) Here(g); }

    // Known by its Shared, or by the order in which every machine makes them
    static uint Id(Component g) => g.Get<Shared>() is { } s ? s.id : 0x4000_0000u + (g switch { Terrain t => (uint)At(World.All<Terrain>(), t), Volume v => 0x1_0000u + (uint)At(World.All<Volume>(), v), Blocks b => 0x2_0000u + (uint)At(World.All<Blocks>(), b), _ => 0 });
    static int At<T>(IEnumerable<T> all, T one) where T : class { int i = 0; foreach (var x in all) { if (x == one) return i; ++i; } return 0xffff; }
    static Component? Find(uint id)
    {
        if (id >> 28 != 4) return Net.Find(id)?.Node is { } n ? (Component?)n.Get<Terrain>() ?? (Component?)n.Get<Volume>() ?? n.Get<Blocks>() : null;
        int i = (int)(id & 0xffff); return (id >> 16 & 0xff) switch { 0 => World.All<Terrain>().ElementAtOrDefault(i), 1 => World.All<Volume>().ElementAtOrDefault(i), _ => World.All<Blocks>().ElementAtOrDefault(i) };
    }
    static byte[] Changes(Component g) => g switch { Terrain t => t.Changes, Volume v => v.Changes, _ => ((Blocks)g).Changes };
    static void Do(Component g, byte[] what)
    {
        if (what.Length == 0) return; var w = new Wire(what, 1, what.Length - 1);
        try
        {
            if (what[0] == All) { var data = what[1..]; if (g is Terrain t) t.Changes = data; else if (g is Volume v) v.Changes = data; else ((Blocks)g).Changes = data; }
            else if (g is Blocks b) b.Hear(w); else if (g is Terrain t) t.Hear(what[0], w); else ((Volume)g).Hear(what[0], w);
        }
        catch (Exception e) when (e is InvalidDataException or IOException) { Log.Warn($"Ground from another machine cannot be read: {e.Message}"); }
    }
}
