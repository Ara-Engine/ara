/// <summary>Surfaces that grow from a photo.</summary>
static class GrownTests
{
    /// <summary>A wall as a photo shows it: bricks of 70 by 35 pixels in dark mortar, each of another shade, with grain, and lighter towards the left.</summary>
    static Synthesis.Plane Wall()
    {
        var p = new Synthesis.Plane(500, 420); var r = new Random(4); var shade = Enumerable.Range(0, 400).Select(_ => .45f + .2f * r.NextSingle()).ToArray();
        for (int y = 0; y < p.H; ++y) for (int x = 0; x < p.W; ++x)
            {
                int row = y / 35, side = x + row % 2 * 35; bool mortar = y % 35 < 5 || side % 70 < 5; float light = 1.15f - .3f * x / p.W, grain = .05f * r.NextSingle();
                p[x, y] = (mortar ? new Vector3(.18f) : new Vector3(1, .55f, .4f) * shade[row * 20 + side / 70]) * light + new Vector3(grain);
            }
        return p;
    }
    static float Grey(Vector3 c) => (c.X + c.Y + c.Z) / 3;

    [Test] static void AGrownWallHasNoSeamsAndKeepsItsRows()
    {
        const int size = 512; var a = Synthesis.Grow(Wall(), size, 1, .8f, out var scale); Check.That(a.W == size && a.H == size, "It has the size asked for");
        float Step(int dx, int dy, Func<int, int, bool> at) { double sum = 0; int n = 0; for (int y = 0; y < size; ++y) for (int x = 0; x < size; ++x) if (at(x, y)) { sum += (a[x, y] - a[(x + dx) % size, (y + dy) % size]).Length(); ++n; } return (float)(sum / n); }
        Check.That(Step(1, 0, (x, _) => x == size - 1) < 1.6f * Step(1, 0, (x, _) => x < size - 1), "Its left and right edges meet"); Check.That(Step(0, 1, (_, y) => y == size - 1) < 1.6f * Step(0, 1, (_, y) => y > size - 60 && y % 35 is > 8 and < 26), "and so do its upper and lower ones");

        var rows = Enumerable.Range(0, size).Select(y => Enumerable.Range(0, size).Average(x => Grey(a[x, y]))).ToArray(); float mid = (rows.Min() + rows.Max()) / 2; int[] starts = [.. Enumerable.Range(0, size).Where(y => rows[y] < mid && rows[(y + size - 1) % size] >= mid)];
        float tall = 35 * scale.Y; Check.That(starts.Length == (int)MathF.Round(size / tall) && MathF.Abs(size / tall - starts.Length) < .02f, $"A whole number of rows fits: {starts.Length} of {tall:0.0} pixels");
        Check.That(starts.Zip(starts.Skip(1), (s, t) => MathF.Abs(t - s - tall)).All(d => d <= 3), "and all are equally high");

        var height = Synthesis.Relief(a); double low = 0, high = 0; int lows = 0, highs = 0; for (int i = 0; i < height.Length; ++i) if (rows[i / size] < mid) { low += height[i]; ++lows; } else { high += height[i]; ++highs; }
        Check.That(low / lows < high / highs - .2, "The mortar lies deeper than the bricks");
    }
    [Test] static void TheSameSeedGrowsTheSameSurface()
    {
        var a = Synthesis.Grow(Wall(), 256, 3, 0, out _); Check.That(a.At.SequenceEqual(Synthesis.Grow(Wall(), 256, 3, 0, out _).At), "Twice the same"); Check.That(!a.At.SequenceEqual(Synthesis.Grow(Wall(), 256, 4, 0, out _).At), "and another seed gives another one");
    }
}
