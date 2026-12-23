using System.Globalization;
namespace Ara;

/// <summary>
/// The camera of pictures and films that do not look through the game's own: --eye puts it somewhere, --look turns it to a thing.
/// With --look alone it stands in front of the thing, as far away as shows all of it, where nothing is in between, and goes along when the thing moves.
/// </summary>
sealed class Lens : Component
{
    static Lens? now;
    float[]? eye; bool above; string? subject; Camera camera = null!; float? side; int seen;

    /// <summary>Look from somewhere, at something, or with neither through the game's camera again.</summary>
    public static void Set(string? eye, string? subject)
    {
        if (eye == null && subject == null) { now?.Node.Destroy(); now = null; return; }
        var words = eye?.Split(','); var e = words?.Select(w => float.Parse(w, CultureInfo.InvariantCulture)).ToArray();
        if (e != null && !(e.Length is 5 or 6 || subject != null && e.Length is 3 or 4)) throw new FormatException("--eye is x,y,z,pitch,yaw or x,y,z,pitch,yaw,fov, or with --look x,y,z or x,y,z,fov");
        if (now is not { Alive: true }) { var n = World.Spawn("Lens"); n.Helper = true; now = n.Add<Lens>(l => l.camera = n.Add<Camera>(c => c.Priority = int.MinValue)); }
        now.eye = e; now.above = words != null && words[1].StartsWith('+'); now.subject = subject; now.side = null; now.seen = 0;
        World.StartPending(); now.Aim();
    }
    /// <summary>What is wrong with the thing to look at, if it is not there.</summary>
    public static string? Problem => now is { subject: { } name } l && l.Target() == null ? $"There is no {name} to look at now. A name, a component or x,y,z works. These are there: {string.Join(", ", World.Everything().Where(n => !n.Helper).Select(n => n.Name).Distinct().Take(40))}" : null;

    public override void LateFrame() => Aim();
    /// <summary>Aim while time stands still.</summary>
    public static void Again() => now?.Aim();

    (Vector3 center, float radius, Node? node)? Target()
    {
        if (subject!.Split(',') is { Length: 3 } p && p.All(w => float.TryParse(w, CultureInfo.InvariantCulture, out _)))
        {
            var v = p.Select(w => float.Parse(w, CultureInfo.InvariantCulture)).ToArray();
            return (new(v[0], v[1] + (p[1].StartsWith('+') ? Ground(v[0], v[2]) : 0), v[2]), 1.5f, null);
        }
        if (Remote.Named(subject) is not { } n) return null;
        var box = Editor.Stage.Extent(n) ?? new(n.Position - Vector3.One * .5f, n.Position + Vector3.One * .5f);
        return (box.Center, MathF.Max(.15f, box.Radius), n);
    }
    static float Ground(float x, float z) => Terrain.Main?.Height(x, z) ?? 0;

    unsafe void Aim()
    {
        var target = subject != null ? Target() : null; if (eye != null) ++seen;
        if (subject != null && target == null) { camera.Priority = int.MinValue; return; }
        camera.Priority = int.MaxValue; Vector3 at; Quaternion turn;
        if (eye != null)
        {
            at = new(eye[0], eye[1] + (above ? Ground(eye[0], eye[2]) : 0), eye[2]);
            turn = target is { } t ? Maths.Look(t.center - at) : Maths.Angles(eye[3], eye[4]);
            camera.Fov = eye.Length is 6 ? eye[5] : eye.Length is 4 ? eye[3] : 57;
        }
        else
        {
            var (center, radius, node) = target!.Value; camera.Fov = 40; float away = radius / MathF.Sin(20 * Maths.Degrees) * 1.02f;
            var front = (node != null ? Vector3.Transform(Vector3.UnitZ, node.Rotation) : -Vector3.UnitZ).Flat(); front = front.Length() > .1f ? Vector3.Normalize(front) : -Vector3.UnitZ;
            Vector3 Stand(float yaw) { var p = center + Vector3.Normalize(Vector3.Transform(front, Maths.Angles(0, yaw)) + Vector3.UnitY * .32f) * away; return p with { Y = MathF.Max(p.Y, Terrain.Main != null ? Ground(p.X, p.Z) + .4f : float.MinValue) }; }
            // Three quarters from the front, unless something stands in the way. What is in the picture is only known after a frame or two.
            float Free(float yaw) { var from = Stand(yaw); Vector3 p, n; float t; return Native.ara_pick(from, Vector3.Normalize(center - from), away, &p, &n, &t) == 0 ? away : t; }
            ++seen; if (side == null && seen > 2) side = ((float[])[32, -32, 0, 75, -75, 120, -120, 180]).OrderByDescending(y => Free(y) >= away - radius * 1.1f).First();
            at = Stand(side ?? 32); turn = Maths.Look(center - at);
        }
        if (seen < 4 && (Node.Position - at).Length() > 1) Node.Teleport(at, turn); else { Node.Position = at; Node.Rotation = turn; } // a cut at first, then a camera that goes along
    }
}

/// <summary>Several moments on one picture, row by row, no wider than an agent or a chat can show.</summary>
sealed class Contacts(int count)
{
    uint[] all = []; int columns, w, h, shrink, next;
    /// <summary>Put the picture that was drawn last on the sheet.</summary>
    public void Add()
    {
        var p = App.Pixels(out int width, out int height);
        if (next == 0)
        {
            columns = count <= 3 && width > height ? count == 3 ? 2 : count : (int)MathF.Ceiling(MathF.Sqrt(count)); shrink = Math.Max(1, (int)MathF.Ceiling(columns * width / 2000f));
            w = width / shrink; h = height / shrink; all = new uint[w * columns * h * ((count + columns - 1) / columns)]; Array.Fill(all, 0xff000000);
        }
        int left = next % columns * w, top = next / columns * h; ++next;
        for (int y = 0; y < h; ++y)
            for (int x = 0; x < w; ++x)
            {
                uint r = 0, g = 0, b = 0;
                for (int j = 0; j < shrink; ++j) for (int i = 0; i < shrink; ++i) { uint c = p[(y * shrink + j) * width + x * shrink + i]; r += c & 255; g += c >> 8 & 255; b += c >> 16 & 255; }
                uint n = (uint)(shrink * shrink); all[(top + y) * w * columns + left + x] = 0xff000000 | b / n << 16 | g / n << 8 | r / n;
            }
    }
    public unsafe bool Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        fixed (uint* p = all) if (Native.ara_image_save(path, (byte*)p, w * columns, all.Length / (w * columns)) != 0) { App.Seen(path); return true; }
        Log.Error($"Cannot write {path}"); return false;
    }
}
