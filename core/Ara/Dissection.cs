using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
namespace Ara;

/// <summary>The frame debugger: one picture taken apart into its passes, with what each cost, drew and wrote, and what it did to one pixel. "ara frame" prints it, and the editor shows it in the Frame tab. The native half is frame.cpp.</summary>
static unsafe class Dissection
{
    /// <summary>Something a pass wrote, as it was right after it. Kept: there is a copy.</summary>
    internal sealed record Output(int Id, string Name, int Wide, int High, string Format, bool Kept);
    internal sealed record Pass(int Id, int Parent, bool Beside, int Draws, int Dispatches, int Unknown, long Triangles, long Pixels, string Name, string[] Shaders, Output[] Outputs)
    {
        public int Depth; public bool Leaf = true; public double Ms;
        /// <summary>How often the average pixel was drawn over.</summary>
        public double Over => Outputs.FirstOrDefault() is { } o ? Pixels / (double)(o.Wide * o.High) : 0;
    }
    internal static List<Pass> Passes { get; private set; } = [];

    /// <summary>How many pictures Take draws before the one it keeps.</summary>
    internal static readonly int Before = 4 * (int.TryParse(Environment.GetEnvironmentVariable("ARA_ROUNDS"), out int n) ? Math.Max(1, n) : 5);
    /// <summary>Times some pictures and takes the one after them apart: draw one whenever it asks for it. What it wrote stays in memory until Drop. Copies hold the card up, so the times are those of the pictures before.</summary>
    internal static IEnumerable<bool> Taking()
    {
        var times = new Dictionary<string, List<double>>();
        for (int i = 0; i < Before; ++i)
        {
            if (i % 4 == 0) Native.ara_frame_take(0); yield return true; if (i % 4 == 3) foreach (var (way, p) in Ways(Read())) (times.TryGetValue(way, out var l) ? l : times[way] = []).Add(p.Ms);
        }
        Native.ara_frame_take(1); yield return true; foreach (var (way, p) in Ways(Read())) if (times.TryGetValue(way, out var l)) { l.Sort(); p.Ms = l[l.Count > 9 ? l.Count / 40 : l.Count / 2]; } // of many the quick ones: on a card that others use too, only those were alone
    }
    /// <summary>The passes with the names of all they are in, which says which ones are the same in two pictures.</summary>
    static IEnumerable<(string way, Pass pass)> Ways(List<Pass> all)
    {
        var way = new string[all.Count]; var seen = new Dictionary<string, int>();
        foreach (var p in all) { var name = (p.Parent < 0 ? "" : way[p.Parent] + "/") + p.Name; seen[name] = seen.GetValueOrDefault(name) + 1; way[p.Id] = $"{name}#{seen[name]}"; yield return (way[p.Id], p); }
    }
    static List<Pass> Read()
    {
        var all = new List<Pass>(); long Whole(string s) => long.Parse(s, CultureInfo.InvariantCulture);
        foreach (var line in (Marshal.PtrToStringUTF8((nint)Native.ara_frame_text()) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = line.Split('\t'); if (w.Length < 13) continue; string[] Parts(string s) => s.Split(';', StringSplitOptions.RemoveEmptyEntries);
            var p = new Pass(int.Parse(w[0]), int.Parse(w[1]), w[3] == "1", int.Parse(w[5]), int.Parse(w[6]), int.Parse(w[7]), Whole(w[8]), Whole(w[9]), w[10], [.. Parts(w[11]).Select(Shader).Distinct()],
                [.. Parts(w[12]).Select(o => o.Split('|')).Where(o => o.Length == 6).Select(o => new Output(int.Parse(o[0]), Plain(o[1]), int.Parse(o[2]), int.Parse(o[3]), o[4], o[5] == "1"))]) { Ms = double.Parse(w[4], CultureInfo.InvariantCulture) };
            if (p.Parent >= 0 && all.Find(q => q.Id == p.Parent) is { } up) { p.Depth = up.Depth + 1; up.Leaf = false; }
            all.Add(p);
        }
        return Passes = all;
    }
    internal static void Drop() { Native.ara_frame_drop(); Passes = []; }
    /// <summary>"renderpath3D.rtMain" is Main.</summary>
    static string Plain(string name)
    {
        int k = name.IndexOf("TEXTYPE_2D_"); if (k >= 0) return name[(k + 11)..].Replace("]", "").ToLowerInvariant(); name = name.Replace("texture_", ""); return name.StartsWith("renderpath3D.") ? name[(name.StartsWith("renderpath3D.rt") ? 15 : 13)..] : name;
    }
    static string Shader(string file) => Path.GetFileNameWithoutExtension(file.Replace('\\', '/'));

    internal static string Many(double n) => n >= 1e6 ? FormattableString.Invariant($"{n / 1e6:0.0} M") : n >= 1e4 ? FormattableString.Invariant($"{n / 1e3:0} k") : n > 0 ? FormattableString.Invariant($"{n:0}") : "";
    /// <summary>A table with a line for each pass that counts.</summary>
    internal static string Table(List<Pass> all, double least = .03)
    {
        var b = new StringBuilder(); b.AppendLine("  no.     ms  draws  triangles  over  pass, and what it wrote"); int small = 0; double rest = 0;
        foreach (var p in all)
        {
            if (p.Ms < least && p.Leaf) { ++small; rest += p.Ms; continue; } if (p.Ms < least / 2) continue;
            b.Append(CultureInfo.InvariantCulture, $"{p.Id,5} {p.Ms,6:0.00} {(p.Draws > 0 ? p.Draws.ToString() : ""),6} {Many(p.Triangles),10} {(p.Pixels > 0 && p.Over > 0 ? p.Over.ToString("0.0", CultureInfo.InvariantCulture) : ""),5}  {new string(' ', p.Depth * 2)}{p.Name}");
            if (p.Beside) b.Append("  (beside the others)"); if (p.Outputs.Length > 0) b.Append("  > ").Append(string.Join(", ", p.Outputs.Take(3).Select(Describe))).Append(p.Outputs.Length > 3 ? $" and {p.Outputs.Length - 3} more" : "");
            b.AppendLine();
        }
        if (small > 0) b.AppendLine(CultureInfo.InvariantCulture, $"      {rest,6:0.00}                           {small} smaller ones");
        return b.ToString();
    }
    internal static string Describe(Output o) => $"{(o.Name == "" ? "a picture without a name" : o.Name)} {o.Wide}x{o.High} {o.Format}";

    // ---- what a pass wrote, as a picture for people
    /// <summary>Colours as they are; light, depths and numbers are spread over what an eye can tell apart.</summary>
    internal static uint[] Look(Output o, int wide, int high)
    {
        var v = new Vector4[wide * high]; var c = new uint[v.Length]; if (!o.Kept) { Array.Fill(c, 0xff303030); return c; }
        fixed (Vector4* p = v) Native.ara_frame_picture(o.Id, wide, high, p);
        static uint Pack(float r, float g, float b) { static uint B(float x) => (uint)(Math.Clamp(float.IsFinite(x) ? x : 1, 0, 1) * 255 + .5f); return 0xff000000 | B(b) << 16 | B(g) << 8 | B(r); }
        bool whole = o.Format.EndsWith("UINT"), one = !whole && v.All(x => x.X == x.Y && x.Y == x.Z), two = Numbers(o.Format) == 2, light = o.Format.Contains("FLOAT") || o.Format.Contains("SHAREDEXP");
        if (whole) { for (int i = 0; i < v.Length; ++i) { uint h = (uint)HashCode.Combine(v[i].X, v[i].Y); c[i] = v[i].X == 0 && v[i].Y == 0 ? 0xff000000 : 0xff404040 | h & 0xffffff; } return c; }
        if (two && !one)
        {
            var size = v.Select(x => MathF.Max(MathF.Abs(x.X), MathF.Abs(x.Y))).Where(float.IsFinite).Order().ToArray(); float most = MathF.Max(1e-6f, size.Length > 0 ? size[(int)(size.Length * .98f)] : 1);
            for (int i = 0; i < v.Length; ++i) c[i] = Pack(.5f + v[i].X / most * .5f, .5f + v[i].Y / most * .5f, .5f); return c;
        }
        if (one || light)
        {
            var sorted = v.Select(x => MathF.Max(x.X, MathF.Max(x.Y, x.Z))).Where(x => float.IsFinite(x) && x != 0).Order().ToArray(); if (sorted.Length == 0) { Array.Fill(c, 0xff000000); return c; }
            float low = sorted[(int)(sorted.Length * .01f)], middle = sorted[sorted.Length / 2], top = MathF.Max(sorted[(int)(sorted.Length * .98f)], 1e-9f);
            if (one)
            {
                bool wide_ = low > 0 && top > 40 * MathF.Max(middle, low); float a = wide_ ? MathF.Log(low) : MathF.Min(low, 0), z = wide_ ? MathF.Log(top) : top; if (!light && top <= 1 && middle > .05f) { a = 0; z = 1; }
                for (int i = 0; i < v.Length; ++i) { float x = wide_ ? MathF.Log(MathF.Max(v[i].X, low)) : v[i].X, g = (x - a) / MathF.Max(1e-9f, z - a); c[i] = v[i].X == 0 && wide_ ? 0xff000000 : Pack(g, g, g); }
                return c;
            }
            float k = 1.2f / MathF.Max(1e-9f, MathF.Min(top, middle * 8)); for (int i = 0; i < v.Length; ++i) { float S(float x) { x *= k; return MathF.Pow(MathF.Max(0, x) * (1 + x * .12f) / (1 + x), 1 / 2.2f); } c[i] = Pack(S(v[i].X), S(v[i].Y), S(v[i].Z)); }
            return c;
        }
        for (int i = 0; i < v.Length; ++i) c[i] = Pack(v[i].X, v[i].Y, v[i].Z); return c;
    }
    /// <summary>Everything that was written on one sheet, or on several, each with the number of its pass.</summary>
    static bool Sheet(List<Pass> all, string path)
    {
        static bool Counts(Output o) => o.Kept && o.Wide >= 16 && !o.Name.Contains(" mip "); var some = all.Where(p => p.Outputs.Any(Counts)).ToList(); const int columns = 6, rows = 5; int pages = (some.Count + columns * rows - 1) / (columns * rows);
        for (int page = 0; page < pages; ++page)
        {
            var file = page == 0 ? path : Path.ChangeExtension(path, null) + $"-{page + 1}" + Path.GetExtension(path); var part = some.Skip(page * columns * rows).Take(columns * rows).ToList();
            var seen = part.Select(p => { var o = p.Outputs.FirstOrDefault(o => Counts(o) && !Even(o)) ?? p.Outputs.First(Counts); int w = Math.Min(o.Wide, 480), h = Math.Max(1, (int)((long)w * o.High / o.Wide)); if (h > 480) (w, h) = (Math.Max(1, 480 * w / h), 480); return (p, o, image: Texture.Create(w, h, Look(o, w, h), mips: false), shape: w / (float)h); }).ToList();
            Page(() =>
            {
                float w = Ui.Width / columns, h = Ui.Height / rows;
                for (int i = 0; i < seen.Count; ++i)
                {
                    var (p, o, image, shape) = seen[i]; var cell = new Rect(i % columns * w + 4, i / columns * h + 4, w - 8, h - 8); float high = cell.H - 40, wide = MathF.Min(cell.W, high * shape); high = wide / shape; Ui.Image(new(cell.X, cell.Y, wide, high), image);
                    Ui.Text($"{p.Id}  {p.Name}", new Rect(cell.X, cell.Y + cell.H - 38, cell.W, 19), 15, Color.White); Ui.Text(FormattableString.Invariant($"{p.Ms:0.00} ms   {(o.Name == "" ? o.Format : o.Name)}{(p.Outputs.Length > 1 ? $" +{p.Outputs.Length - 1}" : "")}"), new Rect(cell.X, cell.Y + cell.H - 19, cell.W, 18), 13, "#a8b0b8");
                }
            });
            bool ok = App.Save(file); foreach (var s in seen) s.image.Free(); if (!ok) return false; Log.Info($"Saved {file}: passes {part[0].Id} to {part[^1].Id}");
        }
        return true;
    }
    /// <summary>Everywhere the same, such as a depth that nothing was drawn into yet.</summary>
    internal static bool Even(Output o) { var v = new Vector4[32 * 32]; fixed (Vector4* p = v) Native.ara_frame_picture(o.Id, 32, 32, p); return v.All(x => x == v[0]); }
    /// <summary>One screen full of something else than the game.</summary>
    static void Page(Action draw) { Inspection.Over = () => { using var straight = Ui.AsIs(Ui.Screen); Ui.Layer = 3; Ui.Box(Ui.Screen, "#14171a"); draw(); Ui.Layer = 0; }; App.Still(); Inspection.Over = null; }

    /// <summary>For the command line: the table, and by wish one pass in full, one pixel's story, or all of it on a sheet.</summary>
    internal static bool Run(string? path, int? only, Vector2? pixel, Action draw)
    {
        foreach (var _ in Taking()) draw(); var all = Passes; if (all.Count == 0) { Log.Error("This graphics card or its driver cannot tell what it did, so there is nothing to show"); return false; }
        var tops = all.Where(p => p.Parent < 0).ToList();
        if (pixel is { } at) { Log.Info(FormattableString.Invariant($"Pixel {at.X:0},{at.Y:0} of {App.Width}x{App.Height}\n") + string.Join('\n', Who(at, Depth(all, at / new Vector2(App.Width, App.Height)))) + "\nWhat the passes wrote there:\n" + string.Join('\n', Story(all, at / new Vector2(App.Width, App.Height), App.Width / (float)App.Height))); if (path == null) return true; }
        else if (only is not { } n)
        {
            Log.Info(FormattableString.Invariant($"One picture at {Time.Now:0.00} s, {App.Width}x{App.Height} on {App.Adapter}: {tops.Sum(p => p.Ms):0.0} ms in {all.Count} passes, {all.Sum(p => p.Draws)} draws, {Many(all.Sum(p => p.Triangles))} triangles. Over: how often a pixel was drawn on average") + "\n" + Table(all).TrimEnd());
        }
        if (only is { } id)
        {
            if (all.Find(p => p.Id == id) is not { } p) { Log.Error($"There is no pass {id}, only 0 to {all.Count - 1}"); return false; }
            Log.Info(FormattableString.Invariant($"Pass {p.Id}, {p.Name}: {p.Ms:0.000} ms, {p.Draws} draws{(p.Unknown > 0 ? $" ({p.Unknown} of them count for themselves)" : "")}, {p.Dispatches} compute, {Many(p.Triangles)} triangles, {Many(p.Pixels)} pixels") + $"\n  shaders: {(p.Shaders.Length > 0 ? string.Join(", ", p.Shaders) : "none")}\n  wrote: {(p.Outputs.Length > 0 ? string.Join(", ", p.Outputs.Select(Describe)) : "nothing that can be shown")}");
            if (path == null) return true; int k = 0;
            foreach (var o in p.Outputs.Where(o => o.Kept))
            {
                var file = k++ == 0 ? path : Path.ChangeExtension(path, null) + $"-{k}" + Path.GetExtension(path); var look = Look(o, o.Wide, o.High); int done; fixed (uint* c = look) done = Native.ara_image_save(file, (byte*)c, o.Wide, o.High);
                if (done == 0) { Log.Error($"Cannot write {file}"); return false; } Log.Info($"Saved {file}: {Describe(o)}"); App.Seen(file);
            }
            if (k == 0) Log.Warn("It wrote nothing that can be shown as a picture"); return true;
        }
        return path == null || Sheet(all, path);
    }

    /// <summary>How the value at one place went from pass to pass, in everything that has the shape of the picture. The place goes from 0 to 1 across.</summary>
    internal static List<string> Story(List<Pass> all, Vector2 at, float shape, bool narrow = false)
    {
        var lines = new List<string>(); var last = new Dictionary<string, Vector4>(); Vector4 v;
        foreach (var p in all) foreach (var o in p.Outputs)
            {
                if (!o.Kept || o.Name.Contains(" mip ") || MathF.Abs(o.Wide / (float)o.High - shape) > .06f || Native.ara_frame_value(o.Id, at, &v) == 0) continue; var key = o.Name + o.Wide; if (last.GetValueOrDefault(key) == v) continue; last[key] = v; // only what changed it
                int n = Numbers(o.Format); string One(float x) => x.ToString(MathF.Abs(x) is >= 1000 or (< .001f and > 0) ? "0.00e+0" : "0.0000", CultureInfo.InvariantCulture);
                var where = o.Name == "" ? o.Format : o.Name; lines.Add($"{(narrow ? $"{p.Name}  > {where}\n   " : $"{p.Id,5}  {p.Name,-34} {where,-30}")} {string.Join("  ", new[] { v.X, v.Y, v.Z, v.W }.Take(n).Select(One))}{(float.IsFinite(v.X + v.Y + v.Z + v.W) ? "" : "   NOT A NUMBER")}");
            }
        return lines;
    }
    /// <summary>R16G16_FLOAT has two.</summary>
    static int Numbers(string format) => format.Split('_')[0].Count(char.IsLetter);
    /// <summary>How deep the picture is at a place, from 0 to 1 across, as the last pass left it.</summary>
    internal static float Depth(List<Pass> all, Vector2 at)
    {
        Vector4 v = default; foreach (var p in all) foreach (var o in p.Outputs) if (o.Kept && o.Name == "depthBuffer_Main") { Vector4 d; if (Native.ara_frame_value(o.Id, at, &d) != 0 && d.X > 0) v = d; }
        return v.X;
    }
    /// <summary>The thing at a pixel of the window, its materials, and the lamps that light it.</summary>
    internal static List<string> Who(Vector2 pixel, float depth = 0)
    {
        var lines = new List<string>(); if (Flat.Active) return lines; Vector3 from, way; Native.ara_seat(0); Native.ara_unproject(pixel, &from, &way); Vector3 at, up; float t; ulong e = Native.ara_pick(from, way, 20000, &at, &up, &t); Vector3 p = at, n = up; if (e != 0) t = Vector3.Distance(p, Camera.Eye.at); string N(float x) => x.ToString("0.##", CultureInfo.InvariantCulture); string V(Vector3 x) => $"{N(x.X)},{N(x.Y)},{N(x.Z)}";
        float seen = depth > 0 && Camera.Main is { Ortho: 0 } eye ? eye.Near * eye.Far / (depth * (eye.Far - eye.Near) + eye.Near) / MathF.Max(.01f, Vector3.Dot(way, eye.Node.Forward)) : t; // things that nothing can touch, such as grass, are only in the picture
        if (depth > 0 && (e == 0 || seen < t * .97f - .05f)) lines.Add($"The picture shows something {N(seen)} m away that no ray finds, such as a scattered plant, the flat picture of a far tree, water or hair. Behind it:");
        if (e == 0) { lines.Add("Nothing solid is there: sky, water, particles or the interface"); return lines; }
        Component? view = MeshView.Of(e) as Component ?? ModelView.Of(e); lines.Add($"{view?.Node.Path ?? "Something without a node"} ({view?.GetType().Name ?? "?"}), {N(t)} m away at {V(p)}, facing {V(n)}");
        if (view is MeshView { Mesh: { } mesh } m) foreach (var x in m.Material != null ? [m.Material] : mesh.Materials.Take(4)) lines.Add($"material {(x.Name == "" ? "without a name" : x.Name)}: colour {x.Color}, roughness {N(x.Roughness)}, metal {N(x.Metalness)}{(x.Surface is { } f ? $", surface function {f}" : "")}{(x.Map != null ? ", with a map" : "")}");
        var lamps = World.All<Light>().Where(l => l.Node.ActiveInWorld && l.Power > 0).Select(l =>
        {
            bool sun = l.Kind == LightKind.Sun; var to = sun ? -l.Node.Forward : l.Position - p; float far = sun ? 1000 : to.Length(); var dir = to.Unit(); float falls = MathF.Max(0, Vector3.Dot(n, dir)); if (!sun && far > l.Range) return default;
            if (l.Kind == LightKind.Spot && Vector3.Dot(-dir, l.Node.Forward) < MathF.Cos(l.Angle * .5f * Maths.Degrees)) return default; float power = l.Power * falls / (sun ? 1 : MathF.Max(.05f, far * far)); var blocked = l.Shadows && falls > 0 && Physics.Ray(p + n * .03f, dir, out var h, far - .1f) ? h.Node?.Path ?? "something" : null; return (l, power, falls, blocked, far);
        }).Where(x => x.l != null).OrderByDescending(x => x.power).ToList();
        foreach (var (l, power, falls, blocked, far) in lamps.Take(6)) lines.Add($"lit by {l.Node.Path} ({l.Kind}) with about {N(power)}{(l.Kind == LightKind.Sun ? "" : $" from {N(far)} m")}{(falls <= 0 ? ", but from behind" : blocked != null ? $", but {blocked} is in the way" : "")}");
        if (lamps.Count == 0) lines.Add("no lamp reaches it, only light from all around"); return lines;
    }
}
