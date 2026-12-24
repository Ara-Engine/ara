namespace Ara;

/// <summary>What <c>--truth</c> adds to a capture: the same moment lit by a path tracer, how far the game's picture is from it, and where. The light on every surface is followed
/// ray by ray there, so nothing about it is guessed. It takes a minute instead of milliseconds. The moment stands still meanwhile, and the exposure stays as it was.</summary>
static class Truth
{
    /// <summary>How far a picture is from the truth. Flip: 0 is the same and 1 another picture. Dark, Middle, Bright: how much of the light there should be the game has there, 1 is right.</summary>
    internal record struct Score(float Flip, float Dark, float Middle, float Bright);

    /// <summary>Beside out.png come out-truth.png, and out-wrong.png which is brighter the more the two differ to the eye.</summary>
    internal static unsafe Score? Compare(string path, int paths)
    {
        if (Flat.Active) { Log.Error("--truth follows light through a world in 3D, and this moment is flat"); return null; }
        var watch = System.Diagnostics.Stopwatch.StartNew(); string Beside(string what) => Path.ChangeExtension(path, null) + "-" + what + ".png";
        Native.ara_keep_light(1); App.Still(); var game = App.Pixels(out int w, out int h).ToArray(); var had = Light(path + ".dds", false);
        if (Native.ara_truth(2) < 0) { Log.Error("--truth needs a graphics card with ray tracing"); return null; }
        Log.Info($"Following {paths} paths of light for each pixel. The first time on a computer its shader is prepared too, which can take a minute");
        for (int i = 0; i < paths && !App.Ended; ++i) App.Still();
        string light = Path.ChangeExtension(path, null) + "-truth-hdr.dds"; var should = Light(light, false); // before the filter, which leaves some light out where there is much noise
        if (Native.ara_truth(3) == 0) { Log.Error("The path tracer does not run, see .ara/renderer.txt"); return null; }
        for (int i = 0; i < 24; ++i) App.Still(); // smooth edges
        if (App.KeepsLight) Light(light, true); if (!App.Save(Beside("truth"))) return null;
        var truth = App.Pixels(out _, out _).ToArray(); Native.ara_truth(0); Native.ara_keep_light(0);
        var wrong = Flip(truth, game, w, h); var map = Array.ConvertAll(wrong, Heat); fixed (uint* p = map) if (Native.ara_image_save(Beside("wrong"), (byte*)p, w, h) == 0) { Log.Error($"Cannot write {Beside("wrong")}"); return null; }
        // Light in blocks of 16 pixels, where noise does not count. Sky and whatever else is the same in both says nothing.
        List<(float should, float share)> blocks = [];
        for (int i = 0; i < Math.Min(had.Length, should.Length); ++i) if (should[i] > 1e-6f && had[i] / should[i] is var r && MathF.Abs(r - 1) > .0005f) blocks.Add((should[i], MathF.Log(MathF.Max(r, .001f))));
        blocks.Sort((a, b) => a.should.CompareTo(b.should)); int third = Math.Max(1, blocks.Count / 3);
        float Part(int n) => blocks.Count < 3 ? 1 : MathF.Exp(blocks.Skip(n * third).Take(third).Average(b => b.share));
        var score = new Score(wrong.Average(), Part(0), Part(1), Part(2));
        Log.Info($"Beside the truth ({paths} paths for each pixel, {watch.Elapsed.TotalSeconds:0} s): FLIP {score.Flip:0.000}, where 0 is the same picture and 1 another one. The game has {score.Dark:0.00} of the light there should be in dark places, {score.Middle:0.00} in the middle, {score.Bright:0.00} in bright ones. See {Beside("truth")} and, for where it differs, {Beside("wrong")}");
        App.Still(); return score;
    }

    /// <summary>How bright the picture is before it goes through the camera, a number for every 16 x 16 pixels. With --buffer hdr the file stays.</summary>
    static float[] Light(string file, bool keep)
    {
        if (Native.ara_capture_buffer("hdr", file) == 0) return [];
        var d = File.ReadAllBytes(file); if (!keep) File.Delete(file); int h = BitConverter.ToInt32(d, 12), w = BitConverter.ToInt32(d, 16); var p = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Half>(d.AsSpan(d.Length - w * h * 8)); var sums = new float[(w / 16) * (h / 16)];
        for (int y = 0; y < h / 16 * 16; ++y) for (int x = 0; x < w / 16 * 16; ++x) { int i = (y * w + x) * 4; sums[y / 16 * (w / 16) + x / 16] += (.2126f * (float)p[i] + .7152f * (float)p[i + 1] + .0722f * (float)p[i + 2]) / 256; }
        return sums;
    }

    // ---- FLIP, a difference between pictures as people see it when they switch between them: Andersson et al. 2020, for a screen of 0.7 m width at 0.7 m distance
    const float Degree = 67.0206f; // pixels
    internal static float[] Flip(uint[] a, uint[] b, int w, int h)
    {
        var (colours, details) = (new float[w * h], new float[w * h]);
        var (x, y) = (Seen(a), Seen(b)); var (p, q) = (Lab(x), Lab(y));
        float worst = MathF.Pow(Apart(Hunt(new(0, 1, 0)), Hunt(new(0, 0, 1))), .7f), knee = .4f * worst;
        for (int i = 0; i < colours.Length; ++i) { float e = MathF.Pow(Apart(p[i], q[i]), .7f); colours[i] = e < knee ? .95f / knee * e : .95f + (e - knee) / (worst - knee) * .05f; }
        // Edges and points that only one of them has
        float sd = .5f * .082f * Degree; int r = (int)MathF.Ceiling(3 * sd); float G(int i) => MathF.Exp(-i * i / (2 * sd * sd));
        float[] flat = Even(r, G), edge = Halves(r, i => -i * G(i)), point = Halves(r, i => (i * i / (sd * sd) - 1) * G(i));
        var (grey, other) = (Grey(a), Grey(b)); float[] Of(float[] g, float[] across, float[] down) => Blur(Blur(g, w, h, across, true), w, h, down, false);
        void Add(float[] kernel) { var (ax, ay, bx, by) = (Of(grey, kernel, flat), Of(grey, flat, kernel), Of(other, kernel, flat), Of(other, flat, kernel)); for (int i = 0; i < details.Length; ++i) details[i] = MathF.Max(details[i], MathF.Abs(MathF.Sqrt(ax[i] * ax[i] + ay[i] * ay[i]) - MathF.Sqrt(bx[i] * bx[i] + by[i] * by[i]))); }
        Add(edge); Add(point);
        for (int i = 0; i < colours.Length; ++i) colours[i] = MathF.Pow(colours[i], 1 - MathF.Sqrt(details[i] / MathF.Sqrt(2)));
        return colours;

        float[] Grey(uint[] c) => Array.ConvertAll(c, v => (116 * Vector3.Dot(Linear(v), new(.2126729f, .7151522f, .0721750f)) - 16 + 16) / 116);
        // As an eye sees it that cannot tell the finest detail, least of all in colour
        Vector3[] Seen(uint[] c)
        {
            float[][] o = [new float[c.Length], new float[c.Length], new float[c.Length]];
            for (int i = 0; i < c.Length; ++i) { var v = Opponent(Linear(c[i])); (o[0][i], o[1][i], o[2][i]) = (v.X, v.Y, v.Z); }
            float[] K(float k) => Raw(10, i => MathF.Exp(-MathF.PI * MathF.PI * i * i / (Degree * Degree) / k)); float[] Fold(float[] g, float[] k) => Blur(Blur(g, w, h, k, true), w, h, k, false);
            float[] One(float k) { var n = K(k); float s = n.Sum(); return Array.ConvertAll(n, v => v / s); }
            o[0] = Fold(o[0], One(.0047f)); o[1] = Fold(o[1], One(.0053f));
            float wide = 34.1f * MathF.Sqrt(MathF.PI / .04f), slim = 13.5f * MathF.Sqrt(MathF.PI / .025f), sw = K(.04f).Sum(), ss = K(.025f).Sum(), all = wide * sw * sw + slim * ss * ss; var (m, n) = (Fold(o[2], K(.04f)), Fold(o[2], K(.025f)));
            var seen = new Vector3[c.Length]; for (int i = 0; i < seen.Length; ++i) seen[i] = Vector3.Clamp(FromOpponent(new(o[0][i], o[1][i], (wide * m[i] + slim * n[i]) / all)), Vector3.Zero, Vector3.One);
            return seen;
        }
        Vector3[] Lab(Vector3[] c) => Array.ConvertAll(c, Hunt);
    }
    static readonly float[] linear = [.. Enumerable.Range(0, 256).Select(i => i / 255f is var c && c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f))];
    static Vector3 Linear(uint c) => new(linear[c & 255], linear[c >> 8 & 255], linear[c >> 16 & 255]);
    static readonly Vector3 white = Xyz(Vector3.One);
    static Vector3 Xyz(Vector3 c) => new(Vector3.Dot(c, new(.4124564f, .3575761f, .1804375f)), Vector3.Dot(c, new(.2126729f, .7151522f, .0721750f)), Vector3.Dot(c, new(.0193339f, .1191920f, .9503041f)));
    static Vector3 Rgb(Vector3 c) => new(Vector3.Dot(c, new(3.2404542f, -1.5371385f, -.4985314f)), Vector3.Dot(c, new(-.9692660f, 1.8760108f, .0415560f)), Vector3.Dot(c, new(.0556434f, -.2040259f, 1.0572252f)));
    static Vector3 Opponent(Vector3 c) { var v = Xyz(c) / white; return new(116 * v.Y - 16, 500 * (v.X - v.Y), 200 * (v.Y - v.Z)); }
    static Vector3 FromOpponent(Vector3 c) { float y = (c.X + 16) / 116; return Rgb(new Vector3(y + c.Y / 500, y, y - c.Z / 200) * white); }
    static Vector3 Hunt(Vector3 c) { var v = Xyz(c) / white; static float F(float t) => t > .008856452f ? MathF.Cbrt(t) : t / .12841855f + .13793103f; float l = 116 * F(v.Y) - 16; return new(l, .01f * l * 500 * (F(v.X) - F(v.Y)), .01f * l * 200 * (F(v.Y) - F(v.Z))); }
    static float Apart(Vector3 a, Vector3 b) => MathF.Abs(a.X - b.X) + new Vector2(a.Y - b.Y, a.Z - b.Z).Length();
    static float[] Raw(int r, Func<int, float> f) => [.. Enumerable.Range(-r, 2 * r + 1).Select(f)];
    static float[] Even(int r, Func<int, float> f) { var k = Raw(r, f); float s = k.Sum(); return Array.ConvertAll(k, v => v / s); }
    static float[] Halves(int r, Func<int, float> f) { var k = Raw(r, f); float up = k.Where(v => v > 0).Sum(), down = -k.Where(v => v < 0).Sum(); return Array.ConvertAll(k, v => v > 0 ? v / up : v / down); }
    static float[] Blur(float[] from, int w, int h, float[] k, bool across)
    {
        var to = new float[from.Length]; int r = k.Length / 2;
        System.Threading.Tasks.Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; ++x) { float s = 0; for (int i = -r; i <= r; ++i) s += k[i + r] * (across ? from[y * w + Math.Clamp(x + i, 0, w - 1)] : from[Math.Clamp(y + i, 0, h - 1) * w + x]); to[y * w + x] = s; }
        });
        return to;
    }
    /// <summary>Black through purple and orange to a pale yellow.</summary>
    static uint Heat(float t)
    {
        ReadOnlySpan<Vector3> steps = [new(0, 0, 4), new(60, 15, 112), new(140, 41, 129), new(222, 73, 104), new(254, 159, 109), new(252, 253, 191)];
        float at = Math.Clamp(t, 0, 1) * 5; int i = Math.Min(4, (int)at); var c = Vector3.Lerp(steps[i], steps[i + 1], at - i); return 0xff000000 | (uint)c.Z << 16 | (uint)c.Y << 8 | (uint)c.X;
    }
}
