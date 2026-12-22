/// <summary>What a journey relies on: every way to travel works, and the story can be finished.</summary>
static class Tests
{
    static Explorer Begin()
    {
        Game.Fresh(); App.Simulate(1);
        return Explorer.Me!;
    }
    static void Look(Explorer me, Vector3 at) { var d = at - me.Position; me.View.Yaw = me.View.Heading = MathF.Atan2(d.X, d.Z) / Maths.Degrees; }

    [Test] static void EveryBeaconLitBringsTheLanterns()
    {
        var me = Begin();
        foreach (var b in Beacon.All.ToArray())
        {
            me.Node.Teleport(Land.Ground.On(b.Position.X + 2.4f, b.Position.Z - 2.4f, .1f)); App.Simulate(.5f);
            Input.Script("E@0"); App.Simulate(3);
            Check.That(b.Lit, $"{b.Name} burns after E");
        }
        Check.That(World.Find<Lanterns>() == null, "nothing happens before coming home");
        me.Node.Teleport(Land.Ground.On(Land.Village.X + 8, Land.Village.Z + 8, .1f)); App.Simulate(20);
        Check.That(World.Find<Lanterns>() != null, "the village lets its lanterns go");
        App.Simulate(65);
        Check.That(Game.Now.Done, "the journey is done");
    }

    [Test] static void RunarSendsYouOutAndRemembersYou()
    {
        var me = Begin(); var runar = Speaker.Find("Runar")!; int wrong = App.Failures;
        void Meet() { me.Node.Teleport(Land.Ground.On(runar.Position.X + 1.4f, runar.Position.Z - 1.4f, .1f)); App.Simulate(.5f); Input.Script("E@0"); App.Simulate(.3f); Check.That(Dialogue.Now != null, "E begins to talk"); }
        void Until(string choice) { for (int i = 0; i < 30 && Dialogue.Now is { } d; ++i) { if (d.Choices.ToList().IndexOf(choice) is >= 0 and var k) { d.Choose(k); return; } if (d.Choices.Count == 0) d.Next(); App.Simulate(.1f); } Check.That(false, $"nobody offers \"{choice}\""); }
        Meet(); Until("Why me?"); Until("I will light them."); for (int i = 0; i < 6; ++i) { Dialogue.Now?.Next(); App.Simulate(.1f); }
        Check.That(Game.Now.Met && Dialogue.Now == null && App.MouseLook, "he said what he had to say");
        Game.Now.Lit.Add("Watch Hill"); Meet(); Until("Where is the next one?"); App.Simulate(.1f); Check.That(Dialogue.Now!.Text.StartsWith("Holm"), Dialogue.Now.Text); Dialogue.Now.Close();
    }

    [Test] static void AHorseCarriesYouOverEveryBridge()
    {
        var me = Begin(); var horse = World.Find<Horse>()!;
        var bridges = World.Everything().Where(n => n.Name == "Bridge").ToArray();
        Check.That(bridges.Length >= 2, $"the trails cross the river ({bridges.Length} bridges)");
        me.Ride(horse);
        foreach (var bridge in bridges)
            foreach (int way in (int[])[1, -1])
            {
                var along = bridge.Forward * way; float half = bridge.Get<MeshView>()!.Mesh!.Bounds.Size.Z / 2;
                var from = bridge.Position - along * (half + 16); var to = bridge.Position + along * (half + 16);
                horse.Node.Teleport(Land.Ground.On(from.X, from.Z, .2f)); App.Simulate(.3f); Look(me, to);
                float low = float.MaxValue; Input.Script("W@0-12, LeftShift@2-12");
                for (int i = 0; i < 120 && Vector3.Dot(horse.Position - to, along) < 0; ++i)
                {
                    // Steers like a hand would: at a point on the line over the bridge, a little ahead
                    Look(me, bridge.Position + along * (Vector3.Dot(horse.Position - bridge.Position, along) + 7)); App.Simulate(.1f);
                    if (Land.River.Distance(horse.Position.X, horse.Position.Z, 30) < 5) low = MathF.Min(low, horse.Position.Y - Water.Height(horse.Position.X, horse.Position.Z));
                }
                Check.That(Vector3.Dot(horse.Position - to, along) >= 0, $"across at {bridge.Position.X:0},{bridge.Position.Z:0} (stopped {(horse.Position - bridge.Position).Flat().Length():0} m from the middle)");
                Check.That(low > .2f, $"with dry hooves ({low:0.0} m over the water)");
            }
    }

    [Test] static void TheWingCrossesTheValley()
    {
        var me = Begin(); var hill = Land.Hills[2];
        me.Node.Teleport(Land.Ground.On(hill.X + 13, hill.Z, .1f)); App.Simulate(.5f);
        Look(me, me.Position + Vector3.UnitX * 100); var from = me.Position;
        Input.Script("LeftShift@0-6, W@0-6"); float glided = 0; bool flew = false;
        for (int i = 0; i < 1800; ++i)
        {
            if (me.Now == Explorer.Way.Foot && !me.Body.Grounded && !flew) Input.Script("Space@0");
            App.Simulate(.1f);
            if (me.Now == Explorer.Way.Glide) { flew = true; glided += .1f; if (glided is > 25 and < 25.1f) Input.Script("W@0-60"); } else if (flew) break;
        }
        Check.That(flew, "Space in the air opens the wing"); float far = (me.Position - from).Flat().Length();
        Check.That(far > 150 && me.Now is Explorer.Way.Foot or Explorer.Way.Swim, $"it carried {far:0} m in {glided:0} s");
    }

    [Test] static void TheBoatSailsToTheIsland()
    {
        var me = Begin(); var boat = World.Find<Skiff>()!; me.Sail(boat); App.Simulate(1); var from = boat.Position;
        Input.Script("W@0-6"); App.Simulate(6);
        float sailed = (boat.Position - from).Flat().Length(); Check.That(sailed > 18, $"it sails {sailed:0} m in six seconds");
        Check.That(boat.Node.Up.Y > .8f && boat.Position.Y > -1, "upright and afloat");
        me.Leave(); App.Simulate(2);
        Check.That(me.Now is Explorer.Way.Swim or Explorer.Way.Foot && !boat.Player, $"and lets you go ({me.Now})");
    }

    [Test] static void SwimmingTheRiverEndsOnTheOtherBank()
    {
        var me = Begin(); var river = Land.River.Node.Need<Spline>(); int swam = 0;
        for (float at = 300; at < river.Length - 300; at += 240)
        {
            var (middle, turn) = river.Pose(at); if (Water.Height(middle.X, middle.Z) - Land.Ground.Height(middle.X, middle.Z) < 1.3f) continue;
            me.Node.Teleport(middle.WithY(Water.Height(middle.X, middle.Z) - 1.2f)); App.Simulate(1);
            if (me.Now == Explorer.Way.Swim) ++swam;
            Look(me, me.Position + Vector3.Transform(Vector3.UnitX, turn) * 50); Input.Script("W@0-30");
            for (int i = 0; i < 30 && !(me.Now == Explorer.Way.Foot && me.Body.Grounded && Land.River.Distance(me.Position.X, me.Position.Z, 60) > 9); ++i) App.Simulate(1);
            Check.That(me.Now == Explorer.Way.Foot, $"out of the water {at:0} m down the river");
        }
        Check.That(swam > 3, $"deep enough to swim in {swam} places");
    }
}
