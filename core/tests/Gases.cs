using Ara;

/// <summary>Smoke and fire that move by themselves.</summary>
static class GasTests
{
    [Test] static void AFireBurnsAboveItsHearthAndGoesOut()
    {
        World.Box(new(0, -.25f, 0), new(8, .5f, 8)); World.Weather.Wind = default; var fire = Fx.Blaze(new(1, 0, 0), 1.5f); App.Simulate(2);
        Check.That(fire.Fires is { power: > 2 } f && MathF.Abs(f.at.X - 1) < .35f && f.at.Y is > .3f and < 1.8f, $"It burns above the hearth, but {fire.Fires}");
        var lamp = fire.Node.Find("Glow")!.Get<Light>()!; Check.That(lamp.Power > 2, "It is a lamp");
        fire.Node.Find("Vent")!.Destroy(); App.Simulate(4); Check.That(fire.Fires == null && lamp.Power == 0, $"Without fuel it goes out, but {fire.Fires}");
    }
    [Test] static void FlamesGoAroundWhatIsAboveThem()
    {
        World.Box(new(0, -.25f, 0), new(8, .5f, 8)); World.Weather.Wind = default; World.Box(new(0, 1, 0), new(5, .2f, 5)); var fire = Fx.Blaze(default, 1.5f); float top = 0;
        for (int i = 0; i < 12; ++i) { App.Simulate(.25f); if (fire.Fires is { } f) top = MathF.Max(top, f.at.Y); }
        Check.That(top is > .2f and < .85f, $"They stay under the slab, but their middle was at {top:0.00}");
    }
    [Test] static void AFireballSwellsRisesAndVanishes()
    {
        World.Box(new(0, -.25f, 0), new(20, .5f, 20)); var ball = Fx.Fireball(new(0, 1.2f, 0), 1); App.Simulate(.3f); var early = ball.Fires; App.Simulate(1); var late = ball.Fires;
        Check.That(early is { power: > 20 }, $"It lights the place, but {early}"); Check.That(late is { } l && l.at.Y > early!.Value.at.Y + .5f, $"It rises, but from {early} to {late}");
        App.Simulate(3); Check.That(ball.Fires == null, $"Only smoke is left, but {ball.Fires}"); App.Simulate(7.5f); Check.That(!ball.Alive, "It cleans up after itself");
    }
}
