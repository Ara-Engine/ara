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
}
