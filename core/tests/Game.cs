return App.Run(args, "Engine tests", () => { });

static class PhysicsTests
{
    [Test] static void BallFallsAndRests()
    {
        World.Ground(50);
        var ball = World.Ball(new(0, 10, 0), .5f).Get<Body>()!;
        App.Simulate(1);
        Check.Near(ball.Position.Y, 10 - 4.905f, .15f, "Height after one second of falling");
        App.Simulate(3);
        Check.Near(ball.Position.Y, .5f, .03f, "Resting height");
    }
    [Test] static void SameStartGivesSameEnd()
    {
        Vector3 Play()
        {
            World.Clear(); World.ResetClock();
            World.Ground(50);
            for (int i = 0; i < 30; ++i) World.Box(new(i % 3 * .9f, .5f + i * 1.02f, i % 2 * .3f), Vector3.One, null, BodyKind.Dynamic);
            App.Simulate(3);
            return World.All<Body>().Last().Position;
        }
        Vector3 a = Play(), b = Play();
        Check.That(a == b, $"Two identical runs ended at {a} and {b}");
    }
    [Test] static void RayAndSweep()
    {
        World.Ground(50);
        World.Box(new(0, 1, 5), new(2, 2, 2));
        App.Simulate(.05f);
        Check.That(Physics.Ray(new(0, 1, 0), Vector3.UnitZ, out var hit), "The ray missed the box");
        Check.Near(hit.Distance, 4, .01f, "Distance");
        Check.Near(hit.Normal.Z, -1, .01f, "Normal");
        Check.That(Physics.BallSweep(new(1.3f, 1, 0), .5f, Vector3.UnitZ * 10, out hit), "The ball missed the box");
        Check.That(!Physics.Clear(new(0, 1, 0), new(0, 1, 10)), "The box must block the view");
        var slope = World.Show(new MeshBuilder().Grid(4, 4, (x, z) => new(x - 2, x * .5f, z - 2)).Create(), null, new(20, 0, 0), null, BodyKind.Static); App.Simulate(.05f);
        Check.That(Physics.Ray(new(20, 5, 0), -Vector3.UnitY, out hit) && Vector3.Dot(hit.Normal, new Vector3(-.5f, 1, 0).Unit()) > .99f, $"The slope of an exact mesh points to {hit.Normal}");
        Check.That(Physics.Ray(new(20, -5, 0), Vector3.UnitY, out hit) && hit.Normal.Y < 0, "A surface hit from below must face down"); slope.Destroy();
        Check.That(Physics.Overlap(Shape.Ball(1), new(0, 1, 5)).Length > 0, "Nothing overlaps the box");
    }
    [Test] static void BlastThrowsThings()
    {
        World.Ground(50);
        var box = World.Box(new(2, .5f, 0), Vector3.One, null, BodyKind.Dynamic);
        App.Simulate(.5f);
        Physics.Blast(Vector3.Zero, 6, 12);
        App.Simulate(.3f);
        Check.That(box.Position.X > 2.5f && box.Position.Y > .6f, $"The box is at {box.Position}");
    }
    [Test] static void HingeKeepsItsDoor()
    {
        var post = World.Box(new(0, 1, 0), new(.1f, 2, .1f));
        var door = World.Box(new(.6f, 1, 0), new(1, 1.9f, .06f), null, BodyKind.Dynamic);
        var hinge = door.Add<Joint>(j => { j.Kind = JointKind.Hinge; j.To = post.Get<Body>(); j.Anchor = new(-.55f, 0, 0); j.FarAnchor = new(.05f, 0, 0); });
        App.Simulate(.1f);
        door.Get<Body>()!.Kick(new(0, 0, door.Get<Body>()!.ActualMass * 1.5f), door.Position + door.Right * .5f);
        App.Simulate(.5f);
        Check.That(MathF.Abs(hinge.Value) > 15, $"The door turned {hinge.Value} degrees");
        Check.Near(Vector3.Distance(door.ToWorld(new(-.55f, 0, 0)), new(.05f, 1, 0)), 0, .02f, "Hinge gap");
    }
    [Test] static void WeakJointBreaks()
    {
        var hook = World.Box(new(0, 5, 0), new(.2f, .2f, .2f));
        var load = World.Box(new(0, 4, 0), Vector3.One, null, BodyKind.Dynamic);
        load.Get<Body>()!.Mass = 500;
        bool broken = false;
        load.Add<Joint>(j => { j.Kind = JointKind.Ball; j.To = hook.Get<Body>(); j.Anchor = new(0, 1, 0); j.BreakForce = 1000; }).Broken += () => broken = true;
        App.Simulate(.5f);
        Check.That(broken && load.Position.Y < 3.9f, $"broken {broken}, height {load.Position.Y}");
    }
    [Test] static void PortalKeepsSpeed()
    {
        var a = World.Spawn("A", new(0, 1, 0)); var b = World.Spawn("B", new(50, 1, 0)); b.Rotation = Maths.Yaw(90);
        a.Add<Portal>(p => p.Exit = b); b.Add<Portal>(p => p.Exit = a);
        var ball = World.Spawn("Ball", new(.3f, 1.2f, 3)).Add<Body>(o => { o.Kind = BodyKind.Dynamic; o.Shapes = [Shape.Ball(.2f)]; o.Gravity = 0; o.Velocity = new(0, 0, -6); });
        App.Simulate(1);
        // In at the front of A moving to -Z, out at the front of B, which looks along +X.
        var (v, p) = (ball.Velocity, ball.Position); Check.Near(v.X, 6, .2f, "speed out of the exit"); Check.Near(p.X, 53, .3f, "way behind the exit"); Check.Near(p.Y, 1.2f, .02f, "height"); Check.Near(p.Z, .3f, .02f, "side");
    }
    [Test] static void ZoneSeesVisitors()
    {
        World.Ground(50);
        var log = new List<string>();
        var zone = World.Spawn("Gate", new(0, 1, 4)).Add<Zone>(z => z.Size = new(4, 2, 1));
        zone.Entered += n => log.Add("in " + n.Name); zone.Left += n => log.Add("out " + n.Name);
        var ball = World.Ball(new(0, .5f, 0), .4f); ball.Name = "Ball";
        App.Simulate(.1f);
        ball.Get<Body>()!.Velocity = new(0, 0, 8);
        App.Simulate(1.5f);
        Check.That(string.Join(",", log) == "in Ball,out Ball", $"Events: {string.Join(",", log)}");
    }
}

static class CharacterTests
{
    static Character Walker(Vector3 at) => World.Spawn("Walker", at).Add<Character>(c => c.Auto = true);
    [Test] static void WalksAtItsSpeed()
    {
        World.Ground(100);
        var c = Walker(new(0, .1f, 0));
        App.Simulate(.5f);
        Check.That(c.Grounded, "Not on the ground");
        c.Wish = new(0, 0, 1);
        App.Simulate(2);
        Check.Near(c.Velocity.Z, c.Speed, .1f, "Speed");
        Check.Near(c.Position.Y, 0, .05f, "Height");
    }
    [Test] static void JumpsToItsHeight()
    {
        World.Ground(100);
        var c = Walker(new(0, .1f, 0));
        App.Simulate(.5f);
        float top = 0, floor = c.Position.Y;
        c.Jump();
        for (int i = 0; i < 60; ++i) { App.Simulate(1 / 60f); top = MathF.Max(top, c.Position.Y - floor); }
        Check.Near(top, c.JumpHeight, .1f, "Jump height");
        Check.That(c.Grounded, "Did not land");
    }
    [Test] static void ClimbsStepsButNotWalls()
    {
        World.Ground(100);
        for (int i = 0; i < 5; ++i) World.Box(new(0, .15f + i * .3f, 2 + i * .5f), new(3, .3f, .5f));
        var c = Walker(new(0, .1f, 0));
        c.Wish = Vector3.UnitZ; c.Speed = 2;
        App.Simulate(2.0f);
        Check.That(c.Position.Y > .8f, $"Only climbed to {c.Position.Y}");
        World.Box(new(10, 1, 2), new(3, 2, .5f));
        var d = Walker(new(10, .1f, 0)); d.Wish = Vector3.UnitZ;
        App.Simulate(2);
        Check.That(d.Position.Z < 1.8f && d.Position.Y < .1f, $"Went through or over the wall: {d.Position}");
    }
}

static class WorldTests
{
    /// <summary>A world that builds things while it is played would fill the memory otherwise.</summary>
    [Test] static unsafe void MeshesGoOnceNobodyShowsThem()
    {
        static ulong Built() => Mesh.Build(b => b.Ball(default, 1)).Id;
        static ulong Shown(out Node by) { var m = Mesh.Build(b => b.Part(new Material("#ff0000")).Ball(default, 1)); by = World.Show(m); return m.Id; }
        static ulong Dressed(out Node by) { var red = new Material("#ff0000"); var m = Mesh.Build(b => b.Part(red).Ball(default, 1)); by = World.Show(m.With((red, new Material("#0000ff")))); return m.Id; }
        static bool There(ulong mesh) { int n = 0; Native.ara_mesh_parts(mesh, &n, null); return n > 0; }
        void Wait() { GC.Collect(); GC.WaitForPendingFinalizers(); App.Simulate(1.1f); }
        ulong gone = Built(), kept = Shown(out var a), source = Dressed(out var b); Check.That(There(gone), "it is there at first"); Wait();
        Check.That(!There(gone), "A mesh that nothing holds or shows stays in memory"); Check.That(There(kept) && There(source), "One that is shown is gone, or the one it is a copy of"); a.Destroy(); b.Destroy(); a = b = null!; Wait();
        Check.That(!There(kept) && !There(source), "It stays after the last thing that showed it is gone");
    }
    /// <summary>Without drawing a game has to go the same way, so what grows in the background has to arrive there too.</summary>
    [Test] static void TreesAreSolidWithoutDrawing()
    {
        World.Terrain(400, 256, (x, z) => 0); World.Camera(new(0, 2, 0), new(0, 2, 5)); World.Forest(6, 0, Flora.Oak(1)); App.Simulate(1);
        Check.That(Enumerable.Range(0, 72).Any(i => Physics.Ray(new(0, 1.5f, 0), Maths.Around(i * 5), out _, 60)), "Nothing stands in the way in the middle of a forest");
    }
    [Test] public static void NewestCameraOfEqualsShows()
    {
        World.Clear(); World.Camera(new(1, 2, -9), default); App.Simulate(.1f); var second = World.Camera(new(5, 2, -9), default); App.Simulate(.1f);
        Check.That(Camera.Main == second, "asking for a camera again shows that one"); second.Priority = -1; App.Simulate(.1f); Check.Near(Camera.Main!.Position.X, 1, .01f, "a higher Priority still wins");
    }
    class Counter : Component { [Hide] public int Ticks, Frames, Stops; public float Level = 2; public Node? Friend; public List<string> Names = []; public override void Tick() => ++Ticks; public override void Frame() => ++Frames; public override void Stop() => ++Stops; }
    [Test] static void TimersAndTweens()
    {
        int fired = 0; float value = 0;
        World.After(.5f, () => ++fired);
        World.Tween(1, v => value = v);
        App.Simulate(.4f); Check.That(fired == 0, "The timer fired too early");
        App.Simulate(.2f); Check.That(fired == 1, "The timer did not fire once");
        App.Simulate(.6f); Check.Near(value, 1, .001f, "End of the tween");
    }
    [Test] static void ValuesFromTheCommandLineReachWhatComesLater()
    {
        var now = World.Spawn("A").Add<Counter>(); Overrides.Take(["Counter.Level=5", "Boss.Counter.Level=9"]);
        var later = World.Spawn("B").Add<Counter>(); var boss = World.Spawn("Boss").Add<Counter>(); App.Simulate(.05f); Overrides.Close();
        Check.That((now.Level, later.Level, boss.Level) == (5, 5, 9), $"{now.Level}, {later.Level}, {boss.Level} in place of 5, 5, 9");
    }
    [Test] static void QualityOnTheCommandLineBringsAllThatBelongsToIt()
    {
        var before = World.Picture; World.Picture = Picture.For(Quality.High);
        Overrides.Take(["Quality=Low", "Exposure=1.5"]); Overrides.Close();
        var p = World.Picture; World.Picture = before;
        Check.That(p.Quality == Quality.Low && p.Reflections == Reflections.Probes && p.Upscale == Upscale.Temporal && p.Exposure == 1.5f, $"{p.Quality}, {p.Reflections}, {p.Upscale}, {p.Exposure}");
    }
    [Test] static void ComponentsRunAndStop()
    {
        var n = World.Spawn("A"); var c = n.Add<Counter>();
        App.Simulate(.5f);
        Check.That(c.Ticks == 30 && c.Frames == 30, $"{c.Ticks} ticks, {c.Frames} frames");
        c.Enabled = false; App.Simulate(.1f);
        Check.That(c.Ticks == 30, "A disabled component ticked");
        n.Destroy(); App.Simulate(.1f);
        Check.That(c.Stops == 1 && !n.Alive, $"Stopped {c.Stops} times");
    }
    [Test] static void ParentsMoveChildren()
    {
        var a = World.Spawn("A", new(1, 0, 0)); var b = a.Spawn("B", new(0, 0, 2));
        a.Rotation = Maths.Angles(0, 90);
        Check.Near(Vector3.Distance(b.Position, new(3, 0, 0)), 0, .001f, "Child after a quarter turn to the right");
        b.SetParent(null);
        Check.Near(Vector3.Distance(b.Position, new(3, 0, 0)), 0, .001f, "Child after leaving its parent");
    }
    [Test] static void SceneSurvivesSaving()
    {
        World.Weather = Weather.Storm;
        var ground = World.Ground(50, new Material("#556677", .4f));
        var a = World.Spawn("Player", new(1, 2, 3)).Tag("hero");
        a.Add<Counter>(c => { c.Level = 7.5f; c.Names.AddRange(["x", "y"]); });
        var lamp = World.Lamp(new(0, 3, 0), "#ffcc88", 77, 9); lamp.Node.SetParent(a);
        a.Get<Counter>()!.Friend = ground;
        App.Simulate(.1f);
        var text = World.Capture();
        World.Clear(); World.Weather = Weather.Clear;
        World.Restore(text, true, "test");
        App.Simulate(.1f);
        var changed = World.Capture().Split('\n').Except(text.Split('\n')).FirstOrDefault();
        Check.That(changed == null, $"Saving and loading changed {changed}");
        var c2 = World.Find<Counter>()!;
        Check.That(c2.Level == 7.5f && c2.Names.Count == 2 && c2.Friend?.Name == ground.Name && c2.Node.Tags.Contains("hero"), "Values were lost");
        Check.That(World.Weather.Rain == 1, "Weather was lost");
        Check.Near(World.Find<Light>()!.Power, 77, 0, "Lamp power");
    }
    [Test] static void SavesFallBackWhenDamaged()
    {
        Save.Write("test", new Progress { Level = 1 }); Save.Write("test", new Progress { Level = 2 });
        Check.That(Save.Read<Progress>("test").Level == 2, "Wrong value");
        File.WriteAllText(Path.Combine(App.DataRoot, "saves", "test.json"), "{ broken");
        Check.That(Save.Read<Progress>("test").Level == 1, "The older save was not used");
        Save.Delete("test"); Save.Delete("never saved/at all");
        Check.That(!Save.Exists("test"), "Still there");
    }
    class Progress { public int Level; }
    [Test] static void ManyNodesStayFast()
    {
        for (int i = 0; i < 20000; ++i) World.Spawn("N", new(i, 0, 0)).Add<Counter>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        App.Simulate(1);
        Check.That(clock.Elapsed.TotalSeconds < .6, $"20,000 components need {clock.Elapsed.TotalMilliseconds / 60:0.0} ms a tick");
    }
}

static class InputTests
{
    [Test] static void ControlsCanBeMoved()
    {
        Input.Bind("Lamp", Pad.Y, Key.L); Check.That(Input.Actions.Contains("Lamp") && Input.Keys("Lamp") == "L", $"The lamp is on {Input.Keys("Lamp")}");
        Settings.Now.Keys["Lamp"] = [Key.LeftShift]; Check.That(Input.Keys("Lamp") == "Left shift", $"It moved to {Input.Keys("Lamp")}"); Settings.Now.Keys.Clear();
        var menu = World.Spawn<PauseMenu>(); App.Simulate(.1f); menu.Show(true); Check.That(Time.Scale == 0 && PauseMenu.Showing, "The game goes on behind the menu"); menu.Show(false); Check.That(Time.Scale == 1 && !PauseMenu.Showing, "It never goes on");
    }

    sealed class TwoButtons : Component { public Act A, B; public override void Draw() { Ui.Navigation = true; A = Ui.Press(Ui.Id("a"), new(100, 100, 200, 50)); B = Ui.Press(Ui.Id("b"), new(100, 200, 200, 50)); } }
    [Test] static void OnlyOneButtonLightsUp()
    {
        var two = World.Spawn<TwoButtons>(); Input.Script("At=200:125@.1-.2,Down@.4,Down@.6,At=200:130@.8-.9"); App.Simulate(.3f, draw: true); Check.That(two.A.Hover && !two.B.Hover, "The pointer is on the first");
        App.Simulate(.4f, draw: true); Check.That(two.B.Focused && !two.A.Hover, $"Keys went to the second: {two.B.Focused}, and the resting pointer still lights the first: {two.A.Hover}");
        App.Simulate(.4f, draw: true); Check.That(two.A.Hover && !two.B.Focused, "The pointer moved again"); Ui.Navigation = false;
    }

    [Test] static void AScriptedGamepadCountsAsOne()
    {
        Check.That(!Input.UsingPad, "Nobody touched one yet"); Input.Script("PadA@0-.1,W@.3-.5"); App.Simulate(.2f); Check.That(Input.UsingPad, "The gamepad was used last");
        App.Simulate(.2f); Check.That(!Input.UsingPad, "The keyboard was used last");
    }

    /// <summary>As buttons the triggers lie beyond those of the hardware, and once a script pressed the left shoulder instead.</summary>
    [Test] static void AScriptedTriggerIsATrigger()
    {
        Input.Script("PadRightTrigger@0-.3"); App.Simulate(.1f);
        Check.That(Input.Down(Pad.RightTrigger) && Input.Triggers() == new Vector2(0, 1), "It is pulled, as a button and as an axis"); foreach (var b in Enum.GetValues<Pad>()) Check.That(b == Pad.RightTrigger || !Input.Down(b), $"{b} is down too");
    }

    [Test] static void Settings_answer_to_keys_alone()
    {
        World.Spawn<PauseMenu>(); var before = (Settings.Now.Quality, World.Picture.Quality); Settings.Now.Quality = Quality.Auto;
        Input.Script("Escape@.1,Down@.3,Enter@.5,Down@.7,Enter@.9,Down@1.1,Enter@1.3,Enter@1.5,Escape@1.7,Escape@2,Escape@2.3"); App.Simulate(1.42f, draw: true); var chosen = Settings.Now.Quality;
        App.Simulate(.2f, draw: true); bool listed = Ui.AnyOpen; App.Simulate(.2f, draw: true); bool closed = !Ui.AnyOpen && PauseMenu.Showing; App.Simulate(.7f, draw: true); bool gone = !PauseMenu.Showing;
        Settings.Now.Quality = before.Item1; World.Picture.Apply(before.Item2);
        Check.That(chosen == Quality.Low, $"One down from Automatic is Low, not {chosen}"); Check.That(listed && closed, "Escape closes the list and nothing else"); Check.That(gone, "Two more leave the menu");
    }
    [Test] static void ScriptedKeysPressAndRelease()
    {
        Input.Script("Space@0.1-0.3");
        int pressed = 0, down = 0, released = 0;
        var n = World.Spawn("Reader"); n.Add(new Reader { act = () => { if (Input.Pressed(Key.Space)) ++pressed; if (Input.Down(Key.Space)) ++down; if (Input.Released(Key.Space)) ++released; } });
        App.Simulate(1);
        Check.That(pressed == 1 && released == 1 && down is >= 11 and <= 13, $"pressed {pressed}, held {down} ticks, released {released}");
    }
    /// <summary>Whoever reads the code of a game sees the names of its controls, not the keys.</summary>
    [Test] static void AScriptPressesControlsByTheirNames()
    {
        Input.Bind("Wave", Pad.Y, Key.H); Input.Script("wave@.1-.3,2:Wave@.5-.7"); App.Simulate(.2f); Check.That(Input.Down(Key.H) && Input.Down("Wave"), "Its key is held");
        App.Simulate(.2f); Check.That(!Input.Down("Wave"), "And let go"); App.Simulate(.2f); Check.That(Input.Down(Pad.Y, 1) && !Input.Down(Key.H), "The second gamepad presses its button");
        Input.Script("Wive@.1"); string said = ""; try { App.Simulate(.3f); } catch (InvalidOperationException e) { said = e.Message; } Input.Script(""); Check.That(said.Contains("Wive") && said.Contains("Wave"), $"A wrong name is told, with the right ones: {said}");
    }
    [Test] static void OnAMapTheLettersCanBelongToTheGame()
    {
        var rig = World.Spawn("View").Add<MapCamera>(); World.Camera(default, Vector3.UnitZ); Input.Script("W@.1-.4"); App.Simulate(.5f, true); float walked = rig.Focus.Z; Check.That(walked > 1, $"W moves the view, {walked:0.0} m");
        rig.Letters = false; Input.Script("W@.1-.4,Q@.1-.4"); App.Simulate(.5f, true); Check.That(rig.Focus.Z == walked && rig.Yaw == 0, "Without letters it stays"); Input.Script("Up@.1-.4,1:PadRB@.2-.3"); App.Simulate(.25f, true);
        Check.That(Input.Down(Pad.RightShoulder, 0), "PadRB is the right shoulder"); App.Simulate(.25f, true); Check.That(rig.Focus.Z > walked + 1, "The arrows go on moving it"); Input.Script("");
    }
    class Reader : Component { public Action? act; public override void Tick() => act?.Invoke(); }
    class Sign : Component { public int Clicks; public Rect At; public override void Draw() { if (Ui.Button(At, "Build")) ++Clicks; } }
    [Test] static void ButtonsAnswerAndPlacesAreFoundWithoutDrawing()
    {
        World.Camera(new(0, 10, -10), new(0, 0, 0)); var sign = World.Spawn("Sign").Add<Sign>(s => s.At = new(1500, 900, 200, 60));
        App.Simulate(.1f); var p = Camera.ToScreen(default); Check.Near(p.X, Ui.Width / 2, 1, "The middle across"); Check.Near(p.Y, 540, 1, "The middle down"); Check.Near(p.Z, 14.14f, .05f, "Metres ahead");
        var (from, way) = Camera.Ray(new(p.X, p.Y)); Check.Near(Vector3.Distance(from + way * 14.14f, default), 0, .1f, "The ray misses by");
        Input.Script("At=1600:930@.1-.3, Mouse1@.4"); App.Simulate(1); Check.That(sign.Clicks == 1, $"The button was clicked {sign.Clicks} times");
        Input.Script("Click=build@.1"); App.Simulate(.5f); Check.That(sign.Clicks == 2, $"By its name the button was clicked {sign.Clicks - 1} times");
        Input.Script("Click=1600:930@.1, Double=Build@.3"); App.Simulate(.8f); Check.That(sign.Clicks == 5, $"Once at its place and twice by its name made {sign.Clicks - 2} clicks");
        Input.Script("Click=Sell@0"); string said = ""; try { App.Simulate(1.5f); } catch (InvalidOperationException e) { said = e.Message; } Check.That(said.Contains("There is: Build"), $"Without such a button it says '{said}'");
    }
    [Test] static void CapturesLeaveThePlayersSavesAlone() =>
        Check.That(App.DataRoot.StartsWith(Path.GetTempPath()) && !App.DataRoot.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ara")), $"Tests save in {App.DataRoot}");
}

static class VehicleTests
{
    static Vehicle Sports()
    {
        World.Ground(6000);
        var n = World.Spawn("Car", new(0, .02f, 0));
        return n.Add<Vehicle>(v =>
        {
            v.Axles(1.63f, 2.67f, .335f, .27f); v.Mass = 1469; v.Power = 552; v.TopSpeed = 334; v.Gears = 7; v.MaxRpm = 8500; v.ShiftTime = .07f; v.CenterHeight = .43f; v.Drag = .98f; v.Downforce = .58f; v.Balance = .425f;
            foreach (var w in v.Wheels) { w.Grip = 1.54f; w.WetGrip = 1.02f; w.Spring = 2.2f; }
        });
    }
    [Test] static void SportsCarAcceleratesAndStops()
    {
        var v = Sports(); App.Simulate(.6f);
        v.Throttle = 1; float t = 0, hundred = 0, two = 0;
        while (t < 14 && two == 0) { App.Simulate(1 / 60f); t += 1 / 60f; if (hundred == 0 && v.Kph >= 100) hundred = t; if (two == 0 && v.Kph >= 200) two = t; }
        Console.WriteLine($"    0-100 {hundred:0.00} s, 0-200 {two:0.00} s, gear {v.Gear}, {v.Rpm:0} rpm, height {v.Position.Y:0.000}");
        Check.That(hundred is > 2.4f and < 4, $"0-100 km/h took {hundred} s"); Check.That(two is > 6 and < 10, $"0-200 km/h took {two} s");
        v.Throttle = 0; v.Brake = 1; while (v.Kph > 100) App.Simulate(1 / 60f);
        var from = v.Position; while (v.Speed > .3f) App.Simulate(1 / 60f);
        float metres = Vector3.Distance(from, v.Position);
        Console.WriteLine($"    100-0 {metres:0.0} m");
        Check.That(metres is > 24 and < 38, $"Braking from 100 km/h took {metres} m");
    }
    [Test] static void CornersAndStaysUpright()
    {
        var v = Sports(); App.Simulate(.5f);
        while (v.Kph < 90) { v.Throttle = 1; App.Simulate(1 / 60f); }
        v.Steer = .22f; for (int i = 0; i < 240; ++i) { v.Throttle = v.Kph < 90 ? .6f : 0; App.Simulate(1 / 60f); }
        float g = MathF.Abs(v.Push.X) / 9.81f;
        Console.WriteLine($"    {g:0.00} g at {v.Kph:0} km/h, sliding {v.SlideAngle / Maths.Degrees:0.0} degrees, lean {v.Node.Up.Y:0.000}");
        Check.That(g is > .7f and < 1.8f && v.Node.Up.Y > .97f && MathF.Abs(v.SlideAngle) < .25f, $"{g} g, up {v.Node.Up}, slide {v.SlideAngle}");
    }
    [Test] static void TankTurnsOnTheSpotAndTruckClimbs()
    {
        World.Ground(500);
        var tank = World.Spawn("Tank", new(0, .05f, 0)).Add<Vehicle>(v =>
        {
            v.Mass = 40000; v.Power = 900; v.TopSpeed = 60; v.Drive = Drive.Tracks; v.CenterHeight = .9f;
            for (int i = 0; i < 12; ++i) v.Wheels.Add(new() { Mount = new(i % 2 == 0 ? -1.4f : 1.4f, .4f, (i / 2 - 2.5f) * .9f), Radius = .4f, Width = .5f, Travel = .2f, Spring = 1.4f });
        });
        App.Simulate(1);
        tank.Steer = 1; App.Simulate(1.5f);
        float turned = tank.Node.Angles.Y; var moved = tank.Position.Flat().Length();
        Console.WriteLine($"    turned {turned:0} degrees, moved {moved:0.00} m");
        Check.That(turned > 15 && moved < 1, $"Turned {turned} degrees, moved {moved} m");
        tank.Steer = 0; tank.Throttle = 1; App.Simulate(6);
        Check.That(tank.Kph is > 25 and < 66, $"Tank at {tank.Kph} km/h");
    }
    [Test] static void ParkedCarHoldsOnASlope()
    {
        World.Box(default, new(40, 1, 200), null).Rotation = Maths.Angles(-12, 0);
        var v = World.Spawn("Car", new(0, .8f, 0), Maths.Angles(-12, 0)).Add<Vehicle>();
        App.Simulate(1); var at = v.Position; App.Simulate(4);
        Check.Near(Vector3.Distance(at, v.Position), 0, .1f, "Metres it rolled");
    }
}
static class DestructionTests
{
    [Test] static void PiecesFillTheWhole()
    {
        var f = Fracture.Of(Mesh.Box(2, 1, .5f), 20).Result;
        Check.Near(f.Pieces.Sum(p => p.Volume), 1, .002f, "Volume of all pieces");
        Check.That(f.Pieces.All(p => p.Neighbours.Length > 0), "Every piece touches another");
    }
    [Test] static void BlastBreaksTheWallButNotItsFarEnd()
    {
        World.Ground(50);
        World.Box(new(0, 1.5f, 0), new(8, 3, .3f)).Add<Breakable>(b => b.Pieces = 60);
        App.Simulate(.1f);
        Physics.Blast(new(-3, 1, -1), 4, 14); App.Simulate(1.5f);
        var pieces = World.All<Body>().Where(b => b.Node.Name.EndsWith("piece")).ToList();
        Check.That(pieces.Any(b => b.Kind == BodyKind.Dynamic) && pieces.Any(b => b.Kind == BodyKind.Static && b.Position.X > 2), $"{pieces.Count} pieces, {pieces.Count(b => b.Kind == BodyKind.Dynamic)} loose");
    }
    [Test] static void HeavyBallGoesThrough()
    {
        World.Ground(50);
        World.Box(new(0, 1.5f, 0), new(4, 3, .2f)).Add<Breakable>(b => b.Pieces = 40);
        var ball = World.Ball(new(0, 1.5f, -4), .3f).Get<Body>()!; ball.Mass = 100; ball.Fast = true; ball.Velocity = new(0, 1, 20);
        App.Simulate(.6f);
        Check.That(ball.Position.Z > 2, $"The ball stopped at {ball.Position}");
    }
}
static class CollapseTests
{
    [Test] static void RoofFallsWhenItsWallsGo()
    {
        World.Ground(50); var brick = Surfaces.Brick(); Node Wall(float x) { var w = World.Box(new(x, 1.5f, 0), new(.25f, 3, 6), brick); w.Add<Breakable>(b => { b.Strength = 9; b.Life = 0; }); return w; }
        var walls = new[] { Wall(-3), Wall(0), Wall(3) }; var roof = World.Box(new(0, 3.15f, 0), new(6.6f, .3f, 6.4f), Surfaces.Concrete()); bool fell = false; roof.Add<Supported>().Fell += () => fell = true;
        var hut = World.Box(new(0, 3.9f, 0), new(1, 1.2f, 1)); hut.Add<Supported>(); App.Simulate(1); Check.That(!fell && MathF.Abs(roof.Position.Y - 3.15f) < .01f, "The roof came down by itself");
        Explosive.Blast(new(-2.2f, 1, 0), 3.4f, 0, 26); App.Simulate(1.5f); Check.That(!fell, "Two walls are enough to hold it");
        Explosive.Blast(new(1.5f, 1.2f, 0), 8, 0, 60); App.Simulate(3);
        Check.That(fell && roof.Position.Y < 2.8f, $"The roof hangs in the air at {roof.Position.Y:0.0}, fell {fell}"); Check.That(hut.Position.Y < 3.6f, $"What stood on the roof hangs at {hut.Position.Y:0.0}");
    }
    [Test] static void CrowdsPassThroughEachOther()
    {
        World.Clear(); World.Ground(200); var all = new List<Walker>();
        for (int i = 0; i < 120; ++i)
        {
            bool left = i % 2 == 0; var at = new Vector3(left ? -14 - i / 20 * 1.2f : 14 + i / 20 * 1.2f, 0, i % 20 * 1.2f);
            var n = World.Spawn("Person", at); n.Add<Character>(c => c.Speed = 3); all.Add(World.Ready(n.Add<Walker>())); all[^1].Go(at with { X = -at.X });
        }
        float close = 9;
        for (int k = 0; k < 40; ++k)
        {
            App.Simulate(.5f);
            for (int a = 0; a < all.Count; ++a) for (int b = 0; b < a; ++b) close = MathF.Min(close, Vector3.Distance(all[a].Position, all[b].Position));
        }
        Check.That(all.Count(w => w.Arrived) > 115, $"{all.Count(w => w.Arrived)} of 120 arrived"); Check.That(close > .5f, $"nobody stood inside another: {close:0.00} m");
    }
    [Test] static void NothingFloatsWhenAPlatformBreaksWithItsLegs()
    {
        World.Ground(50); var wood = Surfaces.Scanned(Scan.Load("planks")); for (int i = 0; i < 4; ++i) World.Box(new(i % 2 * 3 - 1.5f, 2, i / 2 * 3 - 1.5f), new(.3f, 4, .3f), wood).Add<Breakable>(b => { b.Strength = 6; b.Life = 0; });
        var top = World.Box(new(0, 4.1f, 0), new(4, .2f, 4), wood); top.Name = "Top"; top.Add<Supported>(); top.Add<Breakable>(b => { b.Strength = 6; b.Pieces = 24; b.Life = 0; }); App.Simulate(1);
        top.Get<Breakable>()!.Break(new(1.4f, 4.1f, 1.4f)); App.Simulate(1); int Up() => World.Everything().Count(n => n.Name == "Top piece" && n.Position.Y > 3.5f); Check.That(Up() > 12, $"The rest of the platform stays on its legs, {Up()} pieces");
        Explosive.Blast(new(0, .8f, 0), 5, 0, 26); App.Simulate(4); Check.That(Up() == 0, $"{Up()} pieces hang in the air without legs");
    }
}

static class CombatTests
{
    static (Node, Ragdoll, Health) Someone(Vector3 at, string name = "soldier")
    {
        var n = World.Model($"engine/models/{name}.glb", at).Node; n.Add<Character>(); n.Need<Animator>().Play("idle"); return (n, n.Add<Ragdoll>(), n.Add<Health>());
    }
    [Test] static void LimpBodyFallsAndStandsUp()
    {
        World.Ground(50); var (n, r, _) = Someone(default); App.Simulate(.5f);
        float Height() => n.Get<ModelView>()!.Part("Bip01 Head")!.World.Translation.Y; float stood = Height(); var limbs = r.Limbs;
        Check.That(limbs.Count is > 12 and < 24, $"A person has {limbs.Count} limbs"); Check.That(limbs.Count(l => l.Above == null) == 1, "Limbs must hang together");
        r.Fall(new(0, 0, 3)); App.Simulate(3);
        Check.That(stood > 1.4f && Height() < .5f, $"The head was at {stood:0.00} and lies at {Height():0.00}"); Check.That(n.Position.Z > .3f, $"The node stayed behind at {n.Position}");
        foreach (var b in r.Bodies) { Check.That(b.Position.Y > -.05f, $"{b.Node.Name} sank to {b.Position.Y}"); if (b.Get<Fallen>()!.Limb is { Above: { } up } l) { float gap = Vector3.Distance(b.Position, r.Bodies.First(x => x.Get<Fallen>()!.Limb == up).Position); Check.That(gap < 1.1f, $"{l.Name} came off, {gap} m"); } }
        App.Simulate(6); Check.That(r.Settled, "It never comes to rest");
        r.Rise(.5f); App.Simulate(1); Check.Near(Height(), stood, .08f, "Height of the head after standing up"); Check.That(World.All<Fallen>().Count() == 0, "Bodies of limbs were left behind");
    }
    [Test] static void ShotsFindTheHead()
    {
        World.Ground(50); var (n, r, life) = Someone(new(0, 0, 10)); World.Box(new(2, 1, 5), new(2, 2, .4f)); var (behind, _, safe) = Someone(new(4, 0, 10));
        var gun = World.Spawn("Gun", new(0, 1.2f, 0)).Add<Gun>(g => { g.Spread = 0; g.Damage = 30; g.Magazine = 3; g.ReloadTime = .5f; }); App.Simulate(.2f); string limb = ""; life.Hurt += d => limb = d.Limb;
        Vector3 target = n.Get<ModelView>()!.Part("Bip01 Spine1")!.World.Translation; gun.Aim = () => (gun.Position, target - gun.Position);
        Check.That(gun.Shoot(), "The gun does not fire"); Check.That(limb.Contains("Spine") || limb.Contains("Arm"), $"It hit the {limb}"); Check.Near(life.Life, limb.Contains("Spine") ? 70 : 79, .1f, "Life after one shot");
        target = new(4, 1, 10); App.Simulate(.2f); gun.Shoot(); Check.Near(safe.Life, 100, .1f, "Life behind a wall");
        target = n.Get<ModelView>()!.Part("Bip01 Head")!.World.Translation + Vector3.UnitY * .08f; App.Simulate(.2f); gun.Shoot();
        Check.That(limb.Contains("Head") && life.Dead && r.Limp, $"Head shot: {limb}, life {life.Life}, limp {r.Limp}");
        App.Simulate(.2f); Check.That(!gun.Shoot() && gun.Loaded == 0, "An empty magazine must not fire"); gun.Reload(); App.Simulate(.6f); Check.That(gun.Loaded == 3, $"{gun.Loaded} rounds after reloading");
    }
    [Test] static void BarrelsSetEachOtherOff()
    {
        World.Ground(50); var barrels = Enumerable.Range(0, 4).Select(i => { var b = World.Box(new(i * 2.5f, .5f, 0), new(.6f, 1, .6f), null, BodyKind.Dynamic); b.Add<Health>(h => h.Max = 30); b.Add<Explosive>(e => { e.Radius = 4; e.Damage = 120; }); return b; }).ToArray();
        var (n, r, life) = Someone(new(5, 0, 1.5f)); App.Simulate(.2f); barrels[0].Get<Health>()!.Take(new(50)); App.Simulate(1.5f);
        Check.That(barrels.All(b => !b.Alive), "A barrel is left"); Check.That(life.Dead && r.Limp, $"Whoever stood next to it has {life.Life} left");
    }
    [Test] static void GuardsSeeHearAndForget()
    {
        World.Ground(80); World.Box(new(0, 1.5f, 10), new(6, 3, .4f)); var (guard, _, _) = Someone(default); guard.Get<Health>()!.Team = 1; var eyes = guard.Add<Senses>(s => { s.Memory = 1.5f; s.Doubt = .3f; }); eyes.Cares = h => h.Team == 0; Vector3 heard = default; eyes.Heard += (at, _) => heard = at;
        var (thief, _, me) = Someone(new(0, 0, 20)); App.Simulate(1.5f); Check.That(eyes.Target == null, "It sees through a wall");
        Senses.Noise(new(5, 0, 5), 10); Check.That(heard.X == 5, "It is deaf");
        thief.Teleport(new(8, 0, 14)); App.Simulate(1.5f); Check.That(eyes.Target == me && eyes.Sees, $"It misses someone in plain view, alarm {eyes.Alarm}");
        thief.Teleport(new(0, 0, -15)); App.Simulate(2.5f); Check.That(eyes.Target == null, "It never forgets");
        Check.That(Nav.Cover(new(0, 0, 7), new(0, 0, 25), out var at) && !Physics.Clear(new(0, 1.5f, 25), at + Vector3.UnitY * .75f, Layers.Only(Layers.World)), $"No cover behind the wall, {at}");
    }
}

static class TerrainTests
{
    static float Hill(float x, float z) => MathF.Sin(x * .05f) * 6 + z * .1f;
    [Test] static void GroundIsWhereItSays()
    {
        var land = World.Terrain(256, 128, Hill); App.Simulate(.1f);
        for (int i = 0; i < 12; ++i)
        {
            float x = i * 17 - 95.3f, z = 60 - i * 9.7f;
            Check.That(Physics.Ray(new(x, 100, z), -Vector3.UnitY, out var hit, 200), "No ground under the point");
            Check.Near(hit.Point.Y, land.Height(x, z), .02f, $"Height at {x}, {z}"); Check.Near(land.Height(x, z), Hill(x, z), .1f, "Shape");
        }
    }
    [Test] static void RoadsLieLevel()
    {
        var land = World.Terrain(256, 128, Hill);
        land.Level([new(-80, 5, 0), new(80, 5, 0)], 10, 12); App.Simulate(.1f);
        Check.Near(land.Height(20, 3), 5, .01f, "On the road"); Check.Near(land.Height(20, 60), Hill(20, 60), .1f, "Far from it");
    }
    [Test] static void EditsSurviveSaving()
    {
        var land = World.Terrain(256, 128, Hill); land.Raise(new(10, 0, 10), 20, 7); land.Paint(new(10, 0, 10), 10, new Color(1, 0, 0)); App.Simulate(.1f);
        float before = land.Height(10, 10); string file = Path.Combine(App.DataRoot, "test.scene.json");
        World.Save(file); World.Clear(); World.Load(file); App.Simulate(.1f);
        var again = World.Find<Terrain>()!;
        Check.Near(again.Height(10, 10), before, .01f, "Height after loading"); Check.That(again.Cover(10, 10).R > .9f, "The paint is gone");
        Check.That(!File.ReadAllText(file).Contains("\"Tile "), "Tiles were written to the scene");
    }
    [Test] static void AnotherGridKeepsTheHills()
    {
        var land = World.Terrain(256, 128, Hill); land.Paint(new(10, 0, 10), 10, new Color(1, 0, 0)); land.Cells = 256; App.Simulate(.1f);
        Check.Near(land.Height(20, 60), Hill(20, 60), .1f, "Height on a finer grid"); Check.That(land.Cover(10, 10).R > .9f, "The paint is gone");
        land.Size = 512; Check.Near(land.Height(40, 120), Hill(20, 60), .1f, "Height on a wider land");
    }
    [Test] static void EditingALakeOrRoadMovesItsHole()
    {
        try
        {
            App.Editing = true; World.Playing = false;
            var land = World.Terrain(256, 128, Hill);
            var lake = World.Spawn<Lake>(land.On(-40, 0), l => l.Size = new(50, 40)); var road = World.Spawn("Road").Add<Road>();
            road.Need<Spline>().Points = [new(-90, 9, 45), new(90, 9, 45)]; World.StartPending();
            Check.That(land.Height(-40, 0) < Hill(-40, 0) - 2, "No basin under the lake"); Check.Near(land.Height(60, 45), 9, .2f, "The land under the road");
            land.Raise(new(100, 0, -100), 12, 5); float hill = land.Height(100, -100);
            lake.Position = land.On(40, -40); for (int i = 0; i < 3; ++i) World.RunFrame(Time.Step, 1);
            Check.Near(land.Height(-40, -8), Hill(-40, -8), .01f, "Where the lake was"); Check.That(land.Cover(-40, -8).R == 0, "Mud stays where the lake was"); Check.That(land.Height(40, -40) < Hill(40, -40) - 2, "No basin at the new place");
            Check.Near(land.Height(-60, 45), 9, .2f, "The road after the lake left"); Check.Near(land.Height(100, -100), hill, .01f, "A hill that was raised by hand");
            lake.Node.Destroy(); road.Node.Destroy();
            for (int i = 0; i < 40; ++i) { float x = i * 5 - 100, z = i * 37 % 160 - 100; if (Vector2.Distance(new(x, z), new(100, -100)) > 14) Check.Near(land.Height(x, z), Hill(x, z), .05f, $"The untouched land at {x}, {z}"); }
        }
        finally { World.Clear(); App.Editing = false; World.Playing = true; }
    }
}
static class MoverTests
{
    [Test] static void WalkersFindTheWayAround()
    {
        Nav.Clear(); World.Ground(60);
        World.Box(new(0, 1.5f, 0), new(12, 3, .5f));
        App.Simulate(.1f);
        var way = Nav.Path(new(0, 0, -5), new(0, 0, 5));
        Check.That(way is { Count: >= 2 } && way.Any(p => MathF.Abs(p.X) > 6), "The way goes through the wall");
        var n = World.Spawn("Guard", new(0, .1f, -5)); n.Add<Character>(); var w = n.Add<Walker>(); bool? arrived = null; w.Done += ok => arrived = ok;
        w.Go(new(0, 0, 5)); App.Simulate(8);
        Check.That(arrived == true && Vector2.Distance(n.Position.XZ(), new(0, 5)) < 1, $"It stands at {n.Position}, arrived {arrived}");
        World.Box(new(20, 1.5f, 0), new(6, 3, .3f)); World.Box(new(20, 1.5f, 6), new(6, 3, .3f)); World.Box(new(17, 1.5f, 3), new(.3f, 3, 6)); World.Box(new(23, 1.5f, 3), new(.3f, 3, 6));
        App.Simulate(.1f); Nav.Clear();
        Check.That(Nav.Path(new(0, 0, 5), new(20, 0, 3)) == null, "A closed room has no way in");
    }
    [Test] static void WalkersUseRampsAndFloors()
    {
        Nav.Clear(); World.Ground(60);
        World.Box(new(0, 3.9f, 8), new(8, .2f, 8)); // upper floor at 4 m
        var ramp = World.Box(new(0, 1.9f, -.6f), new(2, .2f, 10.2f)); ramp.Rotation = Maths.Angles(-23.2f, 0);
        App.Simulate(.1f);
        var way = Nav.Path(new(0, 0, -8), new(0, 4, 9));
        Check.That(way != null && MathF.Abs(way[^1].Y - 4) < .2f, "No way up the ramp");
        Check.That(Nav.Path(new(3, 0, 8), new(-3, 0, 8)) is { } under && under.All(p => p.Y < 1), "Walking under the floor");
    }
    [Test] static void PlaneCarriesItselfAndStalls()
    {
        var n = World.Spawn("Plane", new(0, 500, 0)); n.Add<Body>(b => { b.Kind = BodyKind.Dynamic; b.Mass = 3000; b.Shapes = [Shape.Box(new(8, 1, 8))]; b.Velocity = new(0, 0, 80); });
        var f = n.Add<Flyer>(); f.Throttle = .6f; App.Simulate(5);
        Check.Near(n.Position.Y, 500, 25, "Height after five seconds of level flight");
        f.Throttle = 0; n.Need<Body>().Velocity = new(0, 0, 8); float y = n.Position.Y; App.Simulate(3);
        Check.That(n.Position.Y < y - 15, "It must fall without speed");
    }
    [Test] static void DroneHolds()
    {
        var n = World.Spawn("Drone", new(0, 20, 0)); n.Add<Body>(b => { b.Kind = BodyKind.Dynamic; b.Mass = 4; b.Shapes = [Shape.Box(new(.5f, .1f, .5f))]; });
        var f = n.Add<Flyer>(x => { x.Style = Flyer.Kind.Hover; x.TopSpeed = 60; }); App.Simulate(2);
        Check.Near(Vector3.Distance(n.Position, new(0, 20, 0)), 0, .3f, "Drift while hovering");
        f.Move = new(0, 0, 1); App.Simulate(4); Check.That(n.Position.Z > 20 && n.Up.Y > .8f, $"At {n.Position}");
    }
    [Test] static void TravellersFollowTheirLineInStep()
    {
        World.Spawn("Land").Add<Terrain>(t => t.Size = 128).Shape((x, z) => MathF.Sin(x * .1f) * 2); World.Camera(new(0, 60, -40), default);
        var road = World.Spawn("Road", new(0, 0, 0)).Add<Spline>(s => s.Points = [new(-40, 0, 0), new(0, 0, 10), new(40, 0, 0)]);
        Traveller Walk(float scale, AtEnd end) { var n = World.Spawn("Walker"); n.LocalScale = new(scale); n.Add<ModelView>(v => v.Model = Model.Load("engine/models/man.glb")); n.Add<Animator>(); n.Add<Gait>(); return n.Add<Traveller>(t => { t.Route = road; t.Speed = 3; t.Aside = 1.5f; t.End = end; }); }
        var a = Walk(1, AtEnd.Stop); var b = Walk(2, AtEnd.Back); int there = 0; a.Reached += () => ++there; App.Simulate(1); var soon = a.Ahead(3); App.Simulate(3);
        Check.Near(a.Along, 12, .2f, "Metres after four seconds"); Check.Near(Vector3.Distance(soon, a.Position), 0, .2f, "It is beside where it was expected by"); Check.Near(a.Position.Y, Terrain.Main!.Height(a.Position.X, a.Position.Z), .05f, "Height above the land");
        Check.Near((a.Position - road.At(a.Along)).Flat().Length(), 1.5f, .1f, "Metres beside the line");
        App.Simulate(road.Length / 3 + 1 - 4); Check.That(a.Arrived && there == 1 && !b.Arrived && b.Along < road.Length - 1, $"{there} arrivals, the other turned at {b.Along:0}");
        var eye = Camera.ToScreen(Terrain.Main.On(12, 6)); Check.That(Terrain.Main.Pick(new Vector2(eye.X, eye.Y), out var hit), "Nothing under the pointer"); Check.Near(Vector3.Distance(hit, Terrain.Main.On(12, 6)), 0, .1f, "The land under the pointer is off by");
        Check.That(!Terrain.Main.Pick(new(0, 5, 0), Vector3.UnitY, out _), "There is land in the sky");
    }
    [Test] static void SplineMeasures()
    {
        var s = World.Spawn("Loop").Add<Spline>(); s.Closed = true;
        for (int i = 0; i < 16; ++i) { float a = i * MathF.Tau / 16; s.Points.Add(new(MathF.Sin(a) * 100, 0, MathF.Cos(a) * 100)); }
        Check.Near(s.Length, 200 * MathF.PI, 4, "Length"); Check.Near(MathF.Abs(s.Bend(50)), .01f, .001f, "Bend");
        Check.Near(s.Nearest(s.At(123) + new Vector3(0, 3, 0)), 123, .2f, "Nearest");
    }
}

static class ModelTests
{
    /// <summary>An arm on a base. The arm turns a quarter to the left in one second.</summary>
    static string Arm()
    {
        var data = new MemoryStream(); var w = new BinaryWriter(data);
        foreach (float v in new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }) w.Write(v);                             // a triangle
        foreach (float v in new float[] { 0, 1 }) w.Write(v);                                                  // times
        foreach (float v in new float[] { 0, 0, 0, 1, 0, 0, MathF.Sqrt(.5f), MathF.Sqrt(.5f) }) w.Write(v);    // turns about Z
        var path = Path.Combine(Path.GetTempPath(), $"ara-arm-{Environment.ProcessId}.gltf");
        File.WriteAllText(path, $$"""
            { "asset": { "version": "2.0" }, "scene": 0, "scenes": [{ "nodes": [0] }],
              "nodes": [{ "name": "Base", "mesh": 0, "children": [1] }, { "name": "Arm", "mesh": 0, "translation": [0, 2, 0] }],
              "materials": [{ "name": "Paint", "pbrMetallicRoughness": { "baseColorFactor": [1, 0, 0, 1], "roughnessFactor": 0.4 } }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0 }, "material": 0 }] }],
              "animations": [{ "name": "Wave", "samplers": [{ "input": 1, "output": 2 }], "channels": [{ "sampler": 0, "target": { "node": 1, "path": "rotation" } }] }],
              "buffers": [{ "byteLength": {{data.Length}}, "uri": "data:application/octet-stream;base64,{{Convert.ToBase64String(data.ToArray())}}" }],
              "bufferViews": [{ "buffer": 0, "byteOffset": 0, "byteLength": 36 }, { "buffer": 0, "byteOffset": 36, "byteLength": 8 }, { "buffer": 0, "byteOffset": 44, "byteLength": 32 }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [0, 0, 0], "max": [1, 1, 0] },
                            { "bufferView": 1, "componentType": 5126, "count": 2, "type": "SCALAR", "min": [0], "max": [1] }, { "bufferView": 2, "componentType": 5126, "count": 2, "type": "VEC4" }] }
            """);
        return path;
    }
    [Test] static void ModelHasPartsMaterialsAndMotion()
    {
        var path = Arm();
        try
        {
            var model = Model.Load(path)!;
            Check.That(model.Parts.Select(p => p.Name).SequenceEqual(["Base", "Arm"]) && model.Triangles == 2, $"{model.Parts.Count} parts, {model.Triangles} triangles");
            Check.Near(model.Material("Paint")!.Roughness, .4f, .001f, "Roughness");
            var view = World.Model(path); var player = view.Node.Add<Animator>();
            App.Simulate(.1f); player.Play("Wave", 0); App.Simulate(.5f);
            // glTF is right-handed, so its X points to our left.
            var tip = Vector3.Transform(-Vector3.UnitX, view.Part("Arm")!.World);
            Check.That(tip.Y > 2.4f, $"The arm's tip is at {tip}");
            var again = Model.LoadAsync(path); Check.That(again.IsCompleted && again.Result == model, "A loaded model must be shared");
            var large = Model.Load(path, 3)!; Check.That(large.MeshAt(0) == model.MeshAt(0) && large.Bounds.Max.Y > model.Bounds.Max.Y * 2.9f, "Another size must share the meshes");
            var solid = World.Spawn("Solid", new(20, 0, 0)).Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [.. large.Shapes(true)]; }); App.Simulate(.1f);
            Check.That(Physics.Ray(new(19, 6.5f, -5), Vector3.UnitZ, out var hit, 10) && hit.Body == solid, "The arm must be solid where it shows, three times as high");
        }
        finally { File.Delete(path); }
    }
    static Vector3 Joint(Animator a, string bone) => a.Get<ModelView>()!.Part(bone)!.World.Translation;
    [Test] static void HandsHoldThingsAnywhereInTheWorld()
    {
        var there = new Vector3(640, 3, -410); var held = new List<(Animator, Node, Grip)>();
        foreach (var at in new[] { default, there }) { var n = World.Model("engine/models/soldier.glb", at, 1, Maths.Yaw(70)).Node; var a = n.Need<Animator>(); a.Play("aim", 0); var gun = World.Spawn("Gun", at + Vector3.Transform(Vector3.UnitZ, Maths.Yaw(70)) * .3f + Vector3.UnitY * 1.35f, Maths.Yaw(70)); held.Add((a, gun, n.Add<Grip>(g => g.Item = gun))); }
        World.Camera(there + new Vector3(0, 1.5f, -4), there); App.Simulate(.5f, true);
        foreach (var (a, gun, g) in held) foreach (var (bone, spot) in new[] { ("Bip01 R Hand", g.Right), ("Bip01 L Hand", g.Left) }) { var (wrist, knuckle, bar) = (Joint(a, bone), Joint(a, bone.Replace("Hand", "Finger2")), gun.ToWorld(spot!.Value.At)); float off = Vector3.Distance(Vector3.Lerp(wrist, knuckle, Maths.Clamp01(Vector3.Dot(bar - wrist, knuckle - wrist) / (knuckle - wrist).LengthSquared())), bar); Check.That(off < .07f, $"{bone} at {a.Position.X:0} is {off * 100:0} cm off"); }
    }
}

static class EditorTests
{
    static string Tree() => string.Join(" ", World.roots.Where(n => !n.Helper).Select(Text));
    static string Text(Node n) => $"{n.Name}@{n.Position.X:0.#},{n.Position.Y:0.#},{n.Position.Z:0.#}" + (n.Children.Any() ? $"({string.Join(" ", n.Children.Select(Text))})" : "");
    sealed class Builds : Component
    {
        public int Ticks, Frames; public Node? Made;
        public override void Start() { World.Sun(); Made = World.Show(Mesh.Box(1, 1, 1), new Material("#888888"), new(0, 2, 0)); }
        public override void Tick() { Ticks++; Made!.Position += Vector3.UnitX * .1f; }
        public override void Frame() => Frames++;
    }
    /// <summary>The editor shows a game that makes everything in its Start: it runs for a moment and then nothing of it goes on.</summary>
    [Test] static void AGlanceBuildsTheWorldAndHoldsIt()
    {
        var b = World.Spawn("Game").Add<Builds>();
        try
        {
            World.Playing = false; World.StartPending(); Check.That(b.Made == null, "It started without a glance");
            World.Glance(10); Check.That(b.Made != null && b.Ticks == 10, $"{b.Ticks} ticks"); float x = b.Made!.Position.X; Check.That(MathF.Abs(x - 1) < 1e-3f, $"It stands at {x}, where the last tick put it");
            int frames = b.Frames; World.RunFrame(Time.Step, 1); Check.That(b.Frames == frames && b.Made.Position.X == x, "It went on by itself");
        }
        finally { World.Playing = true; }
    }
    [Test] static void SomebodyWithNothingToDoStandsIdle()
    {
        var man = World.Model("engine/models/man.glb"); man.Add<Animator>(); var hand = man.Part("Bip01 L Hand")!; App.Simulate(.3f, draw: true);
        float wide = MathF.Abs(hand.World.Translation.X); Check.That(wide < .55f, $"The arms hang down, but a hand is {wide:0.00} m to the side");
    }
    [Test] static void FiguresStandInTheEditorAsTheyBegin()
    {
        World.Clear(); var knight = World.Model("engine/models/knight.glb"); knight.Node.Add<Animator>(a => a.Clip = "idle"); knight.Strap(Arms.Shield(Color.White)); var hand = knight.Part("Bip01 L Hand")!;
        World.Playing = false;
        try
        {
            World.StartPending(); World.RunFrame(Time.Step, 1); World.RunFrame(Time.Step, 1); float wide = MathF.Abs(hand.World.Translation.X); Check.That(wide < .55f, $"The arms hang down, but a hand is {wide:0.00} m to the side");
            var shield = World.All<Held>().First().Node.Position; Check.That(shield.Y > .7f && Vector3.Distance(shield, hand.World.Translation) < .5f, $"The shield is on the arm, not at {shield}");
        }
        finally { World.Playing = true; }
    }
    [Test] static void UndoTakesEveryEditBack()
    {
        Ara.Editor.History.Clear();
        var paint = new Material("#ff0000"); var a = World.Show(Mesh.Cube, paint, new(1, 0, 0)); a.Name = "A"; var b = a.Spawn("B", new(0, 2, 0)); b.Add<Light>(); var c = World.Spawn("C", new(5, 0, 0));
        var start = Tree(); List<string> states = [start];
        void Do(Action edit) { edit(); states.Add(Tree()); }
        Do(() => { var was = Ara.Editor.History.Place.Of(a); a.Position = new(3, 0, 0); Ara.Editor.History.Moved("move", [was]); });
        Do(() => Ara.Editor.History.Hang([c], a, 0));
        Do(() => { Ara.Editor.Studio.Select(b); Ara.Editor.Studio.Duplicate(); });
        Do(() => { Ara.Editor.Studio.Select(b, c); Ara.Editor.Studio.Group(); });
        Do(() => Ara.Editor.History.Delete([World.Find("A")!]));
        for (int i = states.Count - 2; i >= 0; --i) { Ara.Editor.History.Undo(); Check.That(Tree() == states[i], $"Undo {i}: {Tree()} instead of {states[i]}"); }
        var back = World.Find("A")!;
        Check.That(back.Get<MeshView>()!.Material == paint && back.Children.First().Get<Light>() != null, "Undo must bring back the same material and components");
        for (int i = 1; i < states.Count; ++i) { Ara.Editor.History.Redo(); Check.That(Tree() == states[i], $"Redo {i}: {Tree()} instead of {states[i]}"); }
        Ara.Editor.History.Clear(); Ara.Editor.Studio.Select();
    }
    [Test] static void ImportingBringsWhatAModelNeeds()
    {
        var from = Directory.CreateTempSubdirectory().FullName; string[] made = ["imported.gltf", "imported.bin", "maps/skin colour.png"];
        try
        {
            Directory.CreateDirectory(Path.Combine(from, "maps")); foreach (var f in made.Skip(1)) File.WriteAllText(Path.Combine(from, f), "x");
            File.WriteAllText(Path.Combine(from, made[0]), """{"buffers":[{"uri":"imported.bin"}],"images":[{"uri":"maps/skin%20colour.png"},{"uri":"data:image/png;base64,AA"},{"uri":"../secret.png"}]}""");
            Ara.Editor.Files.Import([Path.Combine(from, made[0])]);
            foreach (var f in made) Check.That(File.Exists(Assets.Full(f)), $"{f} was not copied");
        }
        finally { Directory.Delete(from, true); foreach (var f in made) File.Delete(Assets.Full(f)); var maps = Assets.Full("maps"); if (Directory.Exists(maps)) Directory.Delete(maps); }
    }
    [Test] static void PlayingLeavesTheSceneAsItWas()
    {
        World.Ground(20); World.Ball(new(0, 5, 0), .5f).Name = "Ball"; World.Weather = Weather.Storm; App.Simulate(.02f);
        var before = Tree(); var storm = World.Weather.Clouds; var kept = World.Keep();
        World.Find("Ball")!.Get<Body>()!.Velocity = new(4, 0, 0); World.Weather = Weather.Clear; World.Spawn("Extra"); App.Simulate(1);
        Check.That(Tree() != before, "The ball must move");
        World.Clear(); World.Return(kept, true);
        Check.That(Tree() == before && World.Weather.Clouds == storm, $"{Tree()} instead of {before}");
    }
}
static class ShapeTests
{
    [Test] static void GridCountsSquares()
    {
        int calls = 0; var b = new MeshBuilder().Grid(3, 2, (x, z) => { ++calls; return new(x, 0, z); }).Create().Bounds; Check.That(b.Max.X == 3 && b.Max.Z == 2, $"3 by 2 squares end at {b.Max}"); Check.That(calls >= 12, "with a point at every corner");
    }
    [Test] static void EverySolidFacesOutward()
    {
        Dictionary<string, Action<MeshBuilder>> solids = new()
        {
            ["box"] = b => b.Box(default, Vector3.One), ["round box"] = b => b.RoundBox(default, Vector3.One, .1f, 3), ["cylinder"] = b => b.Cylinder(default, .5f, .3f, 1, 16), ["ball"] = b => b.Ball(default, .5f, 24),
            ["capsule"] = b => b.Capsule(default, .3f, 1.6f, 16), ["rock"] = b => b.Rock(default, 1, 3), ["torus"] = b => b.Torus(default, .5f, .15f, 24), ["tube"] = b => b.Tube([new(0, 0, 0), new(0, 1, 0), new(1, 2, 0)], _ => .2f),
            ["extrusion"] = b => b.Extrude([new(0, 0), new(1, 0), new(1, 1), new(0, 1)], .5f), ["wall with windows"] = b => b.Extrude([new(0, 0), new(5, 0), new(5, 3), new(0, 3)], .3f, [new(1, 1), new(2, 1), new(2, 2), new(1, 2)], [new(3, 1), new(3, 2), new(4, 2), new(4, 1)]), ["word"] = b => b.Letters("Open 8", 1), ["loft"] = b => b.Loft([new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)], [new(0, 0, 1), new(1, 0, 1), new(0, 1, 1)]), ["loft the other way"] = b => b.Loft([new(0, 0, 0), new(0, 1, 0), new(1, 0, 0)], [new(0, 0, 1), new(0, 1, 1), new(1, 0, 1)])
        };
        foreach (var (name, build) in solids)
        {
            var b = new MeshBuilder(); build(b); float volume = 0;
            for (int i = 0; i < b.Indices.Count; i += 3) { Vector3 p = b.Positions[(int)b.Indices[i]], q = b.Positions[(int)b.Indices[i + 1]], r = b.Positions[(int)b.Indices[i + 2]]; volume += Vector3.Dot(p, Vector3.Cross(r, q)) / 6; }
            Check.That(volume > .02f, $"The {name} encloses {volume:0.000} m³, so it is inside out");
        }
    }
}

static class LetterTests
{
    static float Volume(Action<MeshBuilder> build) { var b = new MeshBuilder(); build(b); float v = 0; for (int i = 0; i < b.Indices.Count; i += 3) { Vector3 At(int k) => b.Positions[(int)b.Indices[i + k]]; v += Vector3.Dot(At(0), Vector3.Cross(At(2), At(1))) / 6; } return v; }
    [Test] static void HolesStayOpen()
    {
        float wall = Volume(b => b.Extrude([new(0, 0), new(5, 0), new(5, 3), new(0, 3)], .5f, [new(1, 1), new(2, 1), new(2, 2), new(1, 2)], [new(3, 1), new(3, 2), new(4, 2), new(4, 1)]));
        Check.Near(wall, 6.5f, .001f, "Wall with two windows");
        // As much as its outline says, for letters with none, one, two and very crooked edges, from both kinds of font files
        foreach (var letter in "IOB8&%@g§كه語") { float ink = Font.Bold.Shape(letter).Sum(r => { float a = 0; for (int i = 0; i < r.Length; ++i) { Vector2 p = r[i], q = r[(i + 1) % r.Length]; a += (p.X * q.Y - q.X * p.Y) / 2; } return a; }), solid = Volume(b => b.Letters($"{letter}", 1, .5f)) * 2; float size = 1 / Font.Bold.Shape('H').Max(r => r.Max(p => p.Y)); Check.That(ink != 0 && MathF.Abs(solid / (size * size) - MathF.Abs(ink)) < .01f * MathF.Abs(ink), $"{letter} covers {MathF.Abs(ink):0.000}, but its solid {solid / (size * size):0.000}"); }
    }
    [Test] static void SignsReadFromTheFront()
    {
        var b = new MeshBuilder(); float wide = b.Letters("L", 2, .2f); float foot = b.Positions.Where(p => p.Y < .1f).Min(p => p.X), top = b.Positions.Where(p => p.Y > 1.9f).Min(p => p.X);
        Check.That(foot < top - .3f && b.Positions.Max(p => p.Z) == .2f && MathF.Abs(b.Positions.Max(p => p.Y) - 2) < .01f && wide is > .8f and < 1.6f, $"The foot of an L points to the reader's right, {foot} {top} {wide}");
    }
}
static class SoundTests
{
    [Test] static void ThingsKnowWhatTheyAreMadeOf()
    {
        var land = World.Terrain(128, 64, (x, z) => x > 20 ? (x - 20) * 1.5f : 0); land.PaintPath([new(-30, 0, -40), new(-30, 0, 40)], 6, new(1, 0, 0));
        var crate = World.Box(new(0, 1, 0), Vector3.One, Surfaces.Wood()); var car = World.Box(new(0, 1, 9), Vector3.One, Surfaces.Paint("#a02020"));
        App.Simulate(.1f);
        Stuff At(float x, float z) => Physics.Ray(new(x, 60, z), -Vector3.UnitY, out var hit) ? Foley.Of(hit.Node, hit.Point) : Stuff.Auto;
        Check.That(At(0, 0) == Stuff.Wood && At(0, 9) == Stuff.Metal, $"Crate {At(0, 0)}, car {At(0, 9)}");
        Check.That(At(-10, 20) == Stuff.Grass && At(-30, 0) == Stuff.Gravel && At(40, 0) == Stuff.Stone, $"Meadow {At(-10, 20)}, path {At(-30, 0)}, cliff {At(40, 0)}");
    }
    [Test] static void FeetAreHeard()
    {
        World.Ground(80, Surfaces.Wood()); World.Camera(new(0, 2, -5), new(0, 1, 0));
        int Count(string who, float speed)
        {
            var n = World.Spawn("Walker"); var body = n.Add<Character>(); body.Speed = speed; int steps = 0; bool wood = true;
            var v = World.Model($"engine/models/{who}.glb").Node.SetParent(n, false); v.Add<Animator>(); v.Add<Gait>(); v.Add<Steps>(s => s.Stepped += (_, on, _) => { ++steps; wood &= on == Stuff.Wood; });
            body.Wish = Vector3.UnitZ; App.Simulate(1); steps = 0; App.Simulate(4); n.Destroy(); Check.That(wood, "The floor is wood"); return steps;
        }
        int man = Count("man", 1.4f), horse = Count("horse", 1.6f);
        Check.That(man is >= 6 and <= 10, $"A man takes about 8 steps in 4 seconds, heard {man}"); Check.That(horse is >= 10 and <= 20, $"A horse puts down four feet, heard {horse}");
    }
    [Test] static void FeetLeavePrintsInSnowOnly()
    {
        int Prints(Material ground)
        {
            World.Clear(); World.Ground(80, ground); World.Camera(new(0, 2, -5), new(0, 1, 0)); var n = World.Spawn("Walker"); var body = n.Add<Character>(); body.Speed = 1.5f;
            var v = World.Model("engine/models/man.glb").Node.SetParent(n, false); v.Add<Animator>(); v.Add<Gait>(); v.Add<Steps>();
            body.Wish = Vector3.UnitZ; App.Simulate(4); return World.Everything().Count(x => x.Name == "Print");
        }
        int snow = Prints(Surfaces.Snow()), wood = Prints(Surfaces.Wood()); Check.That(snow >= 6 && wood == 0, $"{snow} prints in snow, {wood} on wood");
    }
}

static class RiverTests
{
    static (Terrain land, River river) Valley()
    {
        var land = World.Terrain(256, 256, (x, z) => 20 + z * .04f + MathF.Abs(x) * .2f + Noise.Fbm(x / 40, z / 40, 3) * 2);
        var n = World.Spawn("River"); n.Add<Spline>(s => { for (float z = 110; z >= -110; z -= 20) s.Points.Add(new(MathF.Sin(z / 40) * 8, 0, z)); });
        return (land, n.Add<River>().Ready());
    }
    [Test] static void RunsDownhillInABedAndCarriesThings()
    {
        var (land, river) = Valley(); float last = float.MaxValue;
        for (float z = 100; z >= -100; z -= 10)
        {
            float x = MathF.Sin(z / 40) * 8; var here = river.At(x, z);
            Check.That(here != null, $"No water in the middle at {z}"); var (height, flow) = here!.Value;
            Check.That(height < last, $"The water climbs at {z}"); last = height;
            Check.That(land.Height(x, z) < height - .8f, $"The bed lies {height - land.Height(x, z):0.0} m deep at {z}"); Check.That(flow.Z < 0, "It must flow down the valley");
        }
        Check.That(river.At(40, 0) == null && land.Height(40, 0) > river.At(MathF.Sin(0) * 8, 0)!.Value.height, "The hill beside it must be dry");
        var ball = World.Ball(new(MathF.Sin(1.5f) * 8, river.At(MathF.Sin(1.5f) * 8, 60)!.Value.height + .5f, 60), .3f); ball.Get<Body>()!.Mass = 30; ball.Add<Floats>();
        App.Simulate(8);
        Check.That(ball.Position.Z < 55 && ball.Position.Y > land.Height(ball.Position.X, ball.Position.Z) + .2f, $"The ball must drift down the river, but is at {ball.Position}");
    }
    [Test] static void LakeDigsABedAndHoldsWaterInsideItsShore()
    {
        var land = World.Terrain(256, 256, (x, z) => 12 + x * .06f + Noise.Fbm(x / 40, z / 40, 3) * 2); float level = land.Height(0, 0) - .4f;
        var lake = World.Spawn("Lake", new(0, level, 0)).Add<Lake>(l => { l.Size = new(80, 60); l.Depth = 5; }).Ready();
        Check.That(land.Height(0, 0) < level - 4, $"The middle is {level - land.Height(0, 0):0.0} m deep");
        for (int a = 0; a < 360; a += 10) for (float r = 5; r < 60; r += .5f)
        {
            var p = Maths.Around(a) * r; float wet = level - land.Height(p.X, p.Z);
            if (lake.At(p.X, p.Z) == null && lake.Inside(p.X, p.Z) > -1.3f) Check.That(wet < .1f, $"Water would hang {wet:0.0} m over the land {r} m from the middle");
        }
        Check.Near(Water.Height(0, 0), level, .001f, "The surface"); Check.That(Water.Height(60, 0) < -1000 && Water.Over(new(0, level - 2, 0)) is > 1.99f and < 2.01f, "Dry beside it, two metres of water two metres down");
        var box = World.Box(new(0, level + 2, 0), Vector3.One, null, BodyKind.Dynamic); box.Add<Floats>(); App.Simulate(5); Check.That(MathF.Abs(box.Position.Y - level) < .5f, $"A box must float, but is {box.Position.Y - level:0.0} m from the surface");
    }
    [Test] static void SwimsDivesAndClimbsOutOfAPool()
    {
        World.Box(new(0, -3.5f, 0), new(30, 1, 30)); World.Box(new(0, -1.5f, 12), new(30, 3, 6)); World.Spawn("Pool", new(0, -.4f, 0)).Add<Lake>(l => { l.Size = new(30, 18); l.Square = true; }).Ready();
        var n = World.Spawn("Swimmer", new(0, 1, -6)); var body = n.Add<Character>(); float feet = body.Height * .8f;
        App.Simulate(3); Check.That(body.Swimming, "It must swim in deep water"); Check.Near(body.Deep, feet, .15f, "Treading water, the feet hang this deep");
        body.Wish = new(0, -1, 0); App.Simulate(1.2f); Check.That(body.Deep > 2.2f, $"Diving brought it {body.Deep:0.0} m down");
        body.Wish = default; App.Simulate(3); Check.Near(body.Deep, feet, .15f, "It must float up again");
        body.Wish = Vector3.UnitZ; float t = 0; while (t < 12 && !(body.Grounded && !body.Swimming)) { App.Simulate(.1f); t += .1f; }
        Check.That(n.Position.Z > 8.5f && n.Position.Y > -.1f, $"It must climb onto the edge, but is at {n.Position}"); Check.That(t is > 3 and < 10, $"It took {t:0.0} s to cross 15 metres");
    }
    [Test] static void ErosionCarvesTheSameLandEveryTime()
    {
        float[] Land()
        {
            var t = World.Terrain(256, 128, (x, z) => Noise.Ridged(x / 100, z / 100, 5) * 60);
            float[] Look() => [.. Enumerable.Range(0, 900).Select(i => t.Height(i % 30 * 8 - 116, i / 30 * 8 - 116))];
            var before = Look(); t.Erode(); var after = Look();
            float change = before.Zip(after).Average(p => MathF.Abs(p.First - p.Second)); Check.That(change is > .1f and < 8, $"Erosion must change the land, but not flatten it: {change:0.00} m"); return after;
        }
        Check.That(Land().SequenceEqual(Land()), "Two runs differ");
    }
}

static class PictureTests
{
    [Test] static void MarksShowOnEveryGround()
    {
        foreach (var look in new Material[] { new(Color.White) { Surface = "Ground" }, Surfaces.Concrete(), new(new Color(.6f, .6f, .6f)) })
        {
            World.Clear(); World.Sun(20, 60); World.Ground(60, look); World.Camera(new(0, 6, -.1f), default, 50); App.Simulate(.4f, true); float before = Middle();
            Physics.Ray(new(0, 2, 0), -Vector3.UnitY, out var hit, 5); Decal.Mark(hit, Texture.Paint(8, 8, (_, _) => Color.White), 3, new(.01f, .01f, .01f)); App.Simulate(.6f, true); float after = Middle(), beside = At(.9f);
            Check.That(after < before * .5f, $"{look.Surface}: a black mark turns {before:0.00} into {after:0.00}"); Check.That(beside > before * .5f, $"{look.Surface}: it is 3 metres wide, not more");
        }
        static float Middle() => At(.5f);
        static float At(float x) { var all = App.Pixels(out int w, out int h); float sum = 0; for (int i = 0; i < 100; ++i) { var p = all[(h / 2 - 5 + i / 10) * w + (int)(x * w) - 5 + i % 10]; sum += (p & 255) + (p >> 8 & 255) + (p >> 16 & 255); } return sum / 76500; }
    }
    [Test] static void MirroredThingsLookTheSameFromOutside()
    {
        World.Clear(); World.Day(12); World.Ground(30, new Material(new Color(.3f, .3f, .3f))); World.Camera(new(0, 1, -6), new(0, 1, 0), 40);
        foreach (int side in (int[])[-1, 1]) World.Show(Mesh.Ball(.8f), new Material(new Color(.7f, .7f, .7f), .6f), new(side * 1.2f, 1, 0)).LocalScale = new(side, 1, 1);
        App.Simulate(.8f, true); var all = App.Pixels(out int w, out int h);
        // Down each ball's middle, from its bright top to its dark underside
        foreach (float y in (float[])[.55f, 0, -.55f])
        {
            float left = Light(-1, y, all), right = Light(1, y, all);
            Check.Near(left, right, .05f, $"brightness {y} m from the middle of a mirrored ball, beside one that is not");
        }
        float Light(int side, float y, ReadOnlySpan<uint> all) { float metre = h / 2 / (6 * MathF.Tan(20 * MathF.PI / 180)); int px = (int)(w / 2 + side * 1.2f * metre), py = (int)(h / 2 - y * metre); float sum = 0; for (int i = 0; i < 100; ++i) { var p = all[(py - 5 + i / 10) * w + px - 5 + i % 10]; sum += (p & 255) + (p >> 8 & 255) + (p >> 16 & 255); } return sum / 76500; }
    }
    [Test] static void EveryQualityShowsTheScene()
    {
        var kept = World.Picture; float? high = null;
        foreach (var q in new[] { Quality.High, Quality.Medium, Quality.Low, Quality.Ultra })
        {
            World.Clear(); World.Picture = new(); World.Picture.Apply(q);
            World.Sun(); World.Ground(60); World.Box(new(0, 1, 6), new(2, 2, 2), Surfaces.Brick()); World.Show(Flora.Oak(1), null, new(4, 0, 9)); World.Camera(new(0, 2, -4), new(0, 1, 6));
            for (int i = 0; i < 36; ++i) { App.Simulate(Time.Step, true); Check.That(App.Flaws(out var at) == 0, $"{q}: undefined pixels in frame {i}, the first at {at}"); }
            float Light(int from, int to) { var all = App.Pixels(out int w, out int h); float sum = 0; for (int y = h * from / 100; y < h * to / 100; ++y) for (int x = 0; x < w; x += 7) { var p = all[y * w + x]; sum += (p & 255) + (p >> 8 & 255) + (p >> 16 & 255); } return sum / ((h * to / 100 - h * from / 100) * ((w + 6) / 7)) / 765; }
            float sky = Light(2, 20), land = Light(70, 98); Check.That(MathF.Abs(sky - land) > .08f, $"{q}: sky ({sky:0.00}) and ground ({land:0.00}) look the same");
            high ??= land; Check.Near(land, high.Value, .12f, $"{q}: brightness of the ground");
        }
        World.Picture = kept;
    }
}
