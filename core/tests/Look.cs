using System.Numerics;
using Ara;

static class LookTests
{
    static Vector3 Seen() { App.Simulate(.7f, true); var p = App.Pixels(out int w, out int h); double r = 0, g = 0, b = 0; foreach (var c in p) { r += c & 255; g += c >> 8 & 255; b += c >> 16 & 255; } return new Vector3((float)r, (float)g, (float)b) / p.Length; }
    [Test] static void AZoneBlendsInAndTheHigherOneWins()
    {
        World.Picture.AutoExposure = false; World.Sun(150, 40); World.Ground(100, Surfaces.Concrete()); var eye = World.Camera(new(0, 2, 0), new(0, 1, 5)).Node; void Go(float x) { eye.Position = new(x, 2, 0); }
        Seen(); var plain = Seen(); var red = World.Spawn<LookZone>(new(30, 0, 0), z => { z.Size = new(10, 10, 10); z.Blend = 10; z.Tint = new(1, .2f, .2f); z.Exposure = .5f; });
        var outside = Seen(); Go(20); var edge = Seen(); float half = red.Share; Go(30); var inside = Seen();
        World.Spawn<LookZone>(new(30, 0, 0), z => { z.Size = new(4, 10, 4); z.Round = true; z.Priority = 1; z.Exposure = 1; z.Tint = Color.White; }); var over = Seen();
        Check.That((plain - outside).Length() < 1.5f, $"Far from the zone nothing may change: {plain} and {outside}"); Check.That(half is > .4f and < .6f && red.Share == 1, $"Half way in it is {half:0.00}");
        Check.That(inside.Y < plain.Y * .45f && inside.X > inside.Y * 1.4f, $"Inside it is dark and red, but went from {plain} to {inside}"); Check.That(edge.Y < plain.Y - 8 && edge.Y > inside.Y + 8, $"On the way in it lies between: {edge}"); Check.That((over - plain).Length() < 6, $"The higher zone covers the lower one: {over}");
        World.Picture = new();
    }
    [Test] static void ARoofKeepsTheRainOut()
    {
        World.Picture = new() { AutoExposure = false, Bounce = Bounce.Sky }; World.Weather = Weather.Clear; World.Sun(150, 40); World.Ground(60, Surfaces.Concrete()); World.Camera(new(0, 1.6f, -3), new(0, 1.2f, 3));
        // All around, so that nothing outside is seen
        World.Box(new(0, 3.2f, 0), new(9, .2f, 9)); foreach (var (x, z) in new[] { (-4.4f, 0f), (4.4f, 0f), (0f, 4.4f), (0f, -4.4f) }) World.Box(new(x, 1.6f, z), new(z == 0 ? .2f : 9, 3.2f, x == 0 ? .2f : 9));
        World.Lamp(new(0, 2.6f, 0), Color.White, 60); Seen(); float Changes() { World.Weather.Rain = 0; Seen(); var dry = App.Pixels(out _, out _).ToArray(); World.Weather.Rain = 1; Seen(); int n = 0; var wet = App.Pixels(out _, out _); for (int i = 0; i < dry.Length; ++i) if (Math.Abs((int)(dry[i] >> 8 & 255) - (int)(wet[i] >> 8 & 255)) > 12) ++n; return 100f * n / dry.Length; }
        float inside = Changes(); Camera.Main!.Node.Position = new(0, 1.6f, -12); float outside = Changes(); World.Picture = new(); World.Weather = new();
        Check.That(inside < .02f && outside > .1f, $"Rain changes {inside:0.000} % of the picture under a roof, which should be none, and {outside:0.000} % in the open");
    }
}
