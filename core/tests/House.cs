/// <summary>Buildings from a floor plan, their doors and lamps, and things to use.</summary>
static class HouseTests
{
    /// <summary>Two rooms side by side with a door between them, and a way out of each to the south.</summary>
    static Building Make(DoorKind kind = DoorKind.Hinged, bool round = true)
    {
        World.Clear(); World.Ground(60);
        var b = World.Building(default, b => { b.Room("hall", 0, 0, 5, 5); b.Room("study", 5, 0, 5, 5); b.Door("hall", "study", kind: kind); if (round) { b.Gap("hall", Side.South, 1.2f, 2.2f); b.Gap("study", Side.South, 1.2f, 2.2f); } });
        World.StartPending(); App.Simulate(.1f); return b;
    }
    static FirstPerson Player(Vector3 at, float yaw) { var p = World.Spawn("Player", at).Add<FirstPerson>(); World.StartPending(); p.Yaw = yaw; return p; }

    [Test] static void WallsHoldAndDoorsLetThrough()
    {
        var house = Make(); var door = house.Openings[0].Door; var player = Player(house.Place("hall"), 90); string? In() => house.Where(player.Position + Vector3.UnitY);
        Input.Script("W@0-2"); App.Simulate(2.2f); Check.That(In() == "hall" && Usable.Now?.Node == door.Node, $"A shut door holds, and is offered for use: {In()}, {Usable.Now?.Text}");
        Input.Script("E@.1,W@1-3"); App.Simulate(3.2f); Check.That(door.Open && In() == "study", $"E opens it, and there is room to pass: open {door.Open}, in {In()}");
        player.Yaw = 0; Input.Script("W@0-3"); App.Simulate(3.2f); Check.That(In() == "study", $"Walls hold, but it is in {In() ?? "the open"}");
        Check.That(house.Where(new(-20, 1, 0)) == null, "Outside is no room");
    }

    [Test] static void EveryKindOfDoorOpensAndShuts()
    {
        foreach (var kind in Enum.GetValues<DoorKind>())
        {
            var door = Make(kind).Openings[0].Door; bool Free() => !Physics.Ray(new(4, 1.3f, 2.4f), Vector3.UnitX, out _, 2); // beside the gap between two leaves
            Check.That(!Free(), $"{kind} is shut"); door.Open = true; App.Simulate(1); Check.That(Free(), $"{kind} opens"); door.Open = false; App.Simulate(1); Check.That(!Free(), $"{kind} shuts");
        }
    }

    [Test] static void WalkersOpenDoorsAndGoAroundLockedOnes()
    {
        foreach (bool locked in (bool[])[false, true])
        {
            var house = Make(); var door = house.Openings[0].Door; door.Locked = locked; int tried = 0; door.Tried += _ => ++tried; float south = 99;
            var n = World.Spawn("Guard", house.Place("hall")); n.Add<Character>(c => c.Speed = 3); var w = World.Ready(n.Add<Walker>()); w.Go(house.Place("study"));
            for (int i = 0; i < 160 && !w.Arrived; ++i) { App.Simulate(.1f); south = MathF.Min(south, n.Position.Z); }
            Check.That(house.Where(n.Position + Vector3.UnitY) == "study", $"Locked {locked}: it gets there, but is at {n.Position}"); Check.That(south < 0 == locked && tried == 0, $"Locked {locked}: it came as far south as {south:0.0}");
            App.Simulate(3); Check.That(!door.Open, "A door that a walker opened shuts behind it");
        }
    }

    [Test] static void ALockWantsItsKey()
    {
        var door = Make().Openings[0].Door; var who = World.Spawn("Somebody"); bool has = false; int tried = 0; door.Locked = true; door.Tried += n => { if (n == who) ++tried; }; door.Key = n => n == who && has;
        Check.That(!door.Push(who) && !door.Open && tried == 1, "Without it the door holds and says so"); has = true; Check.That(door.Push(who) && door.Open && !door.Locked, "With it the door is unlocked for good");
    }

    [Test] static void ThingsAreUsedByWhoLooksAtThem()
    {
        World.Clear(); World.Ground(60); var player = Player(default, 0); int used = 0, held = 0;
        var chest = World.Box(new(0, .5f, 1.8f), new(.6f, .5f, .4f), null, BodyKind.Static); chest.Add<Usable>(u => { u.Text = "Open the chest"; u.Used += n => { if (n == player.Node) ++used; }; });
        var lever = World.Box(new(1.8f, 1.5f, 0), new(.2f, .2f, .2f), null, BodyKind.Static); lever.Add<Usable>(u => { u.Hold = .5f; u.Used += _ => ++held; }); App.Simulate(.2f);
        player.Pitch = 30; Input.Script("E@.1"); App.Simulate(.3f); Check.That(used == 1 && Usable.Now?.Text == "Open the chest", $"One press uses it once, not {used} times");
        player.Yaw = 180; Input.Script("E@.1"); App.Simulate(.3f); Check.That(used == 1 && Usable.Now == null, "Not behind one's back");
        player.Yaw = 90; player.Pitch = 0; Input.Script("E@.1-.3,E@.6-1.3"); App.Simulate(.5f); Check.That(held == 0, "Too short"); App.Simulate(1); Check.That(held == 1, $"Held once, not {held} times");
        World.Box(new(0, 1, 1.2f), new(2, 2, .1f), null, BodyKind.Static); player.Yaw = 0; player.Pitch = 30; App.Simulate(.3f); Check.That(Usable.Now == null, "Nothing works through a wall");
    }

    [Test] static void AHouseStandsAgainAfterTheEditorPlayed()
    {
        var house = Make(); house.Lights.Add(new() { Room = "study", Kind = FixtureKind.Tube, Across = 2, Bright = .5f }); house.Openings[0].Locked = true; house.Rail = 1; World.StartPending(); App.Simulate(.1f);
        var kept = World.Keep(); World.Clear(); World.Return(kept, true); World.StartPending(); App.Simulate(.2f); var again = World.All<Building>().Single();
        Check.That(again != house && again.Rooms.Count == 2 && again.Openings.Count == 3 && again.Rail == 1, "The plan is the same"); Check.That(again.Openings[0].Door.Locked && again.Fixtures("study").Count() == 2, "And so are its door and lamps");
        Check.That(World.All<Door>().Count() == 1 && World.All<Fixture>().Count() == 2, "Nothing stands there twice");
    }

    /// <summary>Panels once shone sideways, and next to nothing.</summary>
    [Test] static void LampsLightWhatIsInFrontOfThem()
    {
        World.Clear(); World.Weather = new() { Sky = Sky.Colors, Horizon = "#000000", Zenith = "#000000", SkyPower = 0 }; World.Picture.AutoExposure = false; World.Picture.Exposure = 1; World.Ground(100, new Material("#808080", 1)); var eye = World.Camera(new(0, 6, -.01f), new(0, 0, 0)).Node;
        float Floor(LightKind kind, float pitch)
        {
            var lamp = World.Spawn<Light>(new(0, 2.5f, 0), l => { l.Kind = kind; l.Power = 20; l.Range = 12; l.Angle = 150; l.Panel = new(1.2f, .1f); l.Shadows = true; }); lamp.Node.Rotation = Maths.Angles(pitch, 0); App.Simulate(.7f, true);
            var p = App.Pixels(out int w, out int h); float all = 0; int n = 0; for (int y = h * 2 / 5; y < h * 3 / 5; ++y) for (int x = w * 2 / 5; x < w * 3 / 5; ++x) { all += p[y * w + x] >> 8 & 255; ++n; } lamp.Node.Destroy(); return all / n;
        }
        float spot = Floor(LightKind.Spot, 90), panel = Floor(LightKind.Area, 90), away = Floor(LightKind.Area, -90); World.Picture = new();
        Check.That(spot > 25 && panel > spot * .6f && panel < spot * 1.3f, $"A panel of the same power lights the floor like a spot does: {panel:0} and {spot:0}"); Check.That(away < panel * .2f, $"What is behind it stays dark: {away:0} of {panel:0}");
    }
    [Test] static void AFlashlightFollowsTheEyesALittleLate()
    {
        World.Clear(); World.Ground(20); var who = World.Spawn("Player"); who.Add<Character>(); var eyes = who.Add<FirstPerson>(); var light = who.Add<Flashlight>(f => f.Power = 50); App.Simulate(.5f, true);
        float Off() => MathF.Acos(Math.Clamp(Vector3.Dot(light.Lamp.Node.Forward, eyes.Look), -1, 1)) * 180 / MathF.PI;
        Check.That(light.Lamp.Power == 50 && Off() < 1, $"It shines ahead, but {light.Lamp.Power} and {Off():0.0} degrees off"); eyes.Yaw += 60; App.Simulate(.05f, true); Check.That(Off() is > 5 and < 60, $"The hand comes after the eyes, but is {Off():0.0} degrees off"); App.Simulate(1, true); Check.That(Off() < 1, $"and gets there: {Off():0.0}");
        bool told = true; light.Switched += on => told = on; Input.Script("F@.1"); App.Simulate(.4f, true); Check.That(!light.On && !told && light.Lamp.Power == 0, "F switches it off"); var lamp = light.Lamp.Node; who.Destroy(); App.Simulate(.1f); Check.That(!lamp.Alive, "and it goes with its owner");
    }

    [Test] static void NoWindBlowsInAClosedRoom()
    {
        World.Clear(); World.Ground(60); World.Weather = new() { Wind = new(9, 0, 4) }; World.Building(default, b => { b.Room("a", 0, 0, 5, 4); b.Window("a", Side.South); b.Door("a", Side.North); }); App.Simulate(.1f, true);
        Check.That(World.Weather.Lee(new(2.5f, 1, 2)), "Inside it is still"); Check.That(!World.Weather.Lee(new(2.5f, 1, -3)) && !World.Weather.Lee(new(2.5f, 5, 2)), "Beside the house and above it the wind blows");
    }
}
