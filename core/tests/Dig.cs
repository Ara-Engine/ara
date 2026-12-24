/// <summary>Ground that is dug, filled and hollowed out.</summary>
static class DigTests
{
    static Terrain Land(Func<float, float, float>? height = null) => World.Terrain(128, 64, height ?? ((_, _) => 0));

    [Test] static void ThingsFallIntoAHole()
    {
        var land = Land(); var ball = World.Ball(new(0, 1, 0), .4f).Get<Body>()!; var beside = World.Ball(new(12, 1, 0), .4f).Get<Body>()!; App.Simulate(1);
        Check.Near(ball.Position.Y, .4f, .05f, "The ball rests on the land");
        land.Dig(Vector3.Zero, 4); Check.Near(land.Height(0, 0), -4, .2f, "The height at the bottom counts at once"); App.Simulate(2.5f);
        Check.Near(ball.Position.Y, -3.6f, .3f, "The ball lies at the bottom"); Check.Near(beside.Position.Y, .4f, .05f, "The land beside it stays");
        Check.That(Physics.Ray(new(0, 5, 2), -Vector3.UnitY, out var hit) && MathF.Abs(hit.Point.Y + 3.46f) < .2f, $"A ray finds the bottom at {hit.Point.Y}");
        Check.That(Physics.Ray(new(0, -2, 0), Vector3.UnitX, out hit) && MathF.Abs(hit.Point.X - 3.46f) < .2f && hit.Normal.X < -.7f, $"and the wall at {hit.Point.X}, facing {hit.Normal}");
        // Nothing falls through the line where the hole meets the land
        for (int i = 0; i < 24; ++i) { float a = i / 24f * MathF.Tau; Check.That(Physics.Ray(new(MathF.Cos(a) * 4.6f, 5, MathF.Sin(a) * 4.6f), -Vector3.UnitY, out hit, 8) && hit.Point.Y > -1.5f, $"There is no ground beside the hole at {a}"); }
    }
    [Test] static void ASteepHillLooksTheSameBesideAHole()
    {
        World.Sun(heading: 270, height: 45); World.Picture.AutoExposure = false; var land = Land((x, _) => x * 1.3f); World.Camera(new(-9, 9, 0), new(0, 0, 0), 50);
        // What lies three metres from the middle is drawn with the hole from then on, and was not touched
        Vector3[] Beside()
        {
            App.Simulate(.7f, true); var all = App.Pixels(out int w, out int h).ToArray();
            return [.. Enumerable.Range(0, 120).Select(i => { float z = 2.4f + i % 12 * .1f, x = (i / 12 - 5) * .2f; var at = Camera.ToScreen(new(x, x * 1.3f, z)); uint p = all[(int)(at.Y / 1080 * h) * w + (int)(at.X / Ui.Width * w)]; return new Vector3(p & 255, p >> 8 & 255, p >> 16 & 255); })];
        }
        var before = Beside(); land.Dig(Vector3.Zero, 1.2f); App.Simulate(.3f); var after = Beside(); Check.That(land.Dug(0, 2.8f), "The place is drawn with the hole");
        float changed = before.Zip(after, Vector3.Distance).Average(); Check.That(changed < 15, $"The rock beside the hole changed by {changed}");
    }
    [Test] static void ATunnelHoldsItsRoof()
    {
        var land = Land(); land.Dig(Form.Tunnel([new(-20, -6, 0), new(20, -6, 0)], 2, 1)); App.Simulate(.2f);
        Check.That(land.Solid(new(0, -2, 0)) && !land.Solid(new(0, -6, 0)) && land.Solid(new(0, -8, 0)), "Rock over it and under it, air in it");
        Check.Near(land.Height(0, 0), 0, .01f, "The land over it is as before"); Check.That(!land.Dug(0, 0), "and was not opened");
        Check.That(Physics.Ray(new(0, -6, 0), Vector3.UnitX, out var hit, 50) && hit.Point.X > 19 && Physics.Ray(new(0, -6, 0), -Vector3.UnitY, out hit) && MathF.Abs(hit.Point.Y + 7) < .15f, "One can look along it and stand in it");
    }
    [Test] static void HaulsAndFills()
    {
        var gold = new Earth { Name = "Gold", Share = .2f, From = 0 }; var land = Land(); land.Ores = [gold]; float ball = 4f / 3 * MathF.PI * 27;
        var got = land.Dig(new(0, -20, 0), 3); Check.Near(got.Total, ball, ball * .05f, "A ball of ground"); Check.That(got[Earth.Rock] > got.Total * .5f && got[Earth.Soil] == 0, "Deep down it is rock");
        Check.Near(land.Dig(new(0, -20, 0), 3).Total, 0, .2f, "Nothing comes out twice");
        Check.That(land.Dig(new(30, 0, 0), 1.5f).Most == Earth.Soil, "On top it is soil");
        var put = land.Fill(new(0, -20, 0), 3, gold); Check.Near(put[gold], ball, ball * .05f, "What was filled"); Check.That(land.KindAt(new(0, -20, 0)) == gold, "is what was asked for");
        Check.Near(land.Dig(new(0, -20, 0), 3)[gold], ball, ball * .05f, "and comes out again");
        land.Fill(Form.Box(new(-30, 1, 0), new(6, 4, 6))); App.Simulate(.2f); Check.Near(land.Height(-30, 0), 3, .1f, "A heap raises the ground");
    }
    [Test] static void CavesFollowFromTheSeed()
    {
        Vector3[] Plan(int seed) { World.Clear(); var land = World.Terrain(256, 128, (x, z) => MathF.Sin(x / 30) * 8); land.Caves = new() { Seed = seed, Count = 6, Entrances = 2 }; return [.. land.Caves.Tunnels.SelectMany(t => t)]; }
        var first = Plan(4); var again = Plan(4); Check.That(first.SequenceEqual(again), "The same seed"); Check.That(!first.SequenceEqual(Plan(5)), "Another seed gives other caves");
        var land = Terrain.Main!; Check.That(land.Caves!.Halls.Count > 3 && land.Caves.Mouths.Count == 2, "Halls and entrances");
        foreach (var t in land.Caves.Tunnels) foreach (var p in t) Check.That(!land.Solid(p + new Vector3(0, 1.6f, 0)), $"One can stand at {p}");
    }
    [Test] static void AVolumeIsDugWhereverItIsAndHoweverItIsTurned()
    {
        var rock = World.Volume(new(100, 50, -30), new(24, 24, 24), p => p.Length() - 10); rock.Node.Rotation = Quaternion.CreateFromAxisAngle(new Vector3(1, 2, 3).Unit(), 1.1f);
        var ball = World.Ball(new(100, 62, -30), .5f).Get<Body>()!; App.Simulate(1.5f); Check.Near(ball.Position.Y, 60.5f, .25f, "The ball lies on top");
        var haul = World.Dig(Form.Capsule(new(100, 50, -30), new(100, 70, -30), 2)); Check.That(haul.Most == Earth.Rock && MathF.Abs(haul.Total - 143) < 12, $"A shaft to the middle gives {haul.Total}"); App.Simulate(6);
        Check.Near(ball.Position.Y, 48.5f, .6f, "The ball fell down the shaft"); Check.That(!rock.Solid(new(100, 55, -30)) && rock.Solid(new(103, 55, -30)), "It is open there and solid beside it");
        var island = World.Island(new(0, 80, 0), 20, 3); Check.That(island.Solid(new(0, 76, 0)) && !island.Solid(new(0, 95, 0)) && island.KindAt(new(0, 68, 0)) == Earth.Rock, "An island has rock in it");
    }
}
