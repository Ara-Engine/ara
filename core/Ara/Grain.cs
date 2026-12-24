using System.Diagnostics;
namespace Ara;

/// <summary>What <c>--noise</c> adds to a capture: how much of the picture is chance. Light is found with random rays, and what they leave uncertain shows as grain, spots or flicker, most
/// of all while something moves. So the same moment is played twice, with other random numbers the second time, and everything in which the two differ is noise.</summary>
static class Grain
{
    /// <summary>Pictures in a row, so that it also tells what changes from one to the next.</summary>
    internal const int Frames = 4;
    /// <summary>In steps of 255. Still: how far a pixel is from what it should be. Crawl: how much of that changes from one picture to the next. Worst: Still in the noisiest part of the picture, 32 pixels wide, around At.</summary>
    internal record struct Score(float Still, float Crawl, float Worst, Vector2 At);

    /// <summary>Play it a second time and compare. mine: the pictures of this run. Writes the last ones, their difference four times as strong, beside out.png as out-noise.png.</summary>
    internal static unsafe Score? Compare(string path, List<uint[]> mine, int w, int h, double until, float dt)
    {
        var folder = Directory.CreateTempSubdirectory("ara-noise-").FullName;
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in Again(Path.Combine(folder, "b.png"), string.Join(',', Enumerable.Range(0, Frames).Select(i => (until - (Frames - 1 - i) * dt).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture))))) start.ArgumentList.Add(a);
            using var other = Process.Start(start)!; var errors = other.StandardError.ReadToEndAsync(); var said = other.StandardOutput.ReadToEnd(); other.WaitForExit();
            var others = new List<uint[]>();
            for (int i = 1; i <= Frames; ++i) { int x = 0, y = 0; var p = Native.ara_image_read(Path.Combine(folder, $"b-{i:00}.png"), &x, &y); if (p == null || x != w || y != h) { Log.Error($"--noise could not play the moment again, it ended with code {other.ExitCode} (137 is a system without memory left): {said}{errors.Result}"); return null; } others.Add(new Span<uint>(p, w * h).ToArray()); }
            var score = Rate(mine, others, w, h); var map = new uint[w * h];
            for (int i = 0; i < map.Length; ++i) { uint C(int s) => (uint)Math.Min(255, 4 * Math.Abs((int)(mine[^1][i] >> s & 255) - (int)(others[^1][i] >> s & 255))); map[i] = C(0) | C(8) << 8 | C(16) << 16 | 0xff000000; }
            var file = Path.ChangeExtension(path, null) + "-noise.png"; fixed (uint* p = map) if (Native.ara_image_save(file, (byte*)p, w, h) == 0) { Log.Error($"Cannot write {file}"); return null; }
            Log.Info($"Noise, in steps of 255: {score.Still:0.00}, of which {score.Crawl:0.00} changes with every picture. Most of it around {score.At.X:0}, {score.At.Y:0}, where it is {score.Worst:0.0}. Below 1 nobody sees it, above 3 everybody does. {file} shows where, four times as strong");
            return score;
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>Two rows of pictures of the same moments. Both are as far from the right one, so each has the difference divided by the root of two.</summary>
    internal static Score Rate(List<uint[]> a, List<uint[]> b, int w, int h)
    {
        const int side = 32; int across = Math.Max(1, w / side), down = Math.Max(1, h / side); var blocks = new double[across * down]; double still = 0, crawl = 0;
        for (int f = 0; f < a.Count; ++f)
            for (int i = 0; i < w * h; ++i)
            {
                double here = 0;
                for (int s = 0; s < 24; s += 8)
                {
                    int d = (int)(a[f][i] >> s & 255) - (int)(b[f][i] >> s & 255); here += d * d;
                    if (f > 0) { int c = d - ((int)(a[f - 1][i] >> s & 255) - (int)(b[f - 1][i] >> s & 255)); crawl += c * c; }
                }
                still += here; if (i % w / side is var x && x < across && i / w / side is var y && y < down) blocks[y * across + x] += here;
            }
        float Root(double sum, double n) => (float)Math.Sqrt(sum / Math.Max(1, n) / 2); double all = 3.0 * w * h; int worst = Array.IndexOf(blocks, blocks.Max());
        return new(Root(still, all * a.Count), Root(crawl / 2, all * (a.Count - 1)), // a change has the noise of two pictures in it
             Root(blocks[worst], 3.0 * side * side * a.Count), new((worst % across + .5f) * side, (worst / across + .5f) * side));
    }

    // The arguments this program was started with, for the second time
    static IEnumerable<string> Again(string file, string moments)
    {
        var all = Environment.GetCommandLineArgs()[1..]; int end = Array.IndexOf(all, "--"); if (end < 0) end = all.Length;
        for (int i = 0; i < end; ++i)
            switch (all[i].Split('=')[0])
            {
                case "--noise" or "--stats" or "--sheet": break;
                case "--truth": if (i + 1 < end && int.TryParse(all[i + 1], out _)) ++i; break;
                case "--shot" or "--at" or "--seed" or "--buffer": if (!all[i].Contains('=')) ++i; break;
                default: yield return all[i]; break;
            }
        foreach (var a in (string[])["--shot", file, "--at", moments, "--seed", (App.Seed + 5).ToString()]) yield return a;
        for (int i = end; i < all.Length; ++i) yield return all[i];
    }
}
