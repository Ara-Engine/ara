/// <summary>How figures move: states, steps, other skeletons, springs, faces and films.</summary>
static class MotionTests
{
    static (Node node, Animator figure, ModelView view) Figure(string model = "engine/models/man.glb", Moves? moves = null, float speed = 1.5f)
    {
        World.Clear(); World.Ground(200); World.Camera(new(0, 1.6f, -5), new(0, 1, 0)); var n = World.Spawn("Hero"); n.Add<Character>(c => { c.Speed = speed; c.Height = 1.8f; c.StepHeight = .4f; });
        var v = n.Add<ModelView>(v => v.Model = Model.Load(model)); var a = n.Add<Animator>(a => a.Moves = moves); if (moves != null) n.Add<Feet>(); return (n, a, v);
    }
    static Vector3 At(ModelView v, Bone bone) => v.Part(v.Model!.PartOf(bone)!.Name)!.World.Translation;

    // ---- states
    [Test] static void StatesFollowTheirConditions()
    {
        var m = new Moves(); m.State("stand", "idle"); m.Blend("go", "speed", ("walk", 1.4f), ("run", 4.2f)); m.Once("wave", "wave", "stand"); m.State("duck", "crouch");
        m.Go("stand", "go", "speed > .3"); m.Go("go", "stand", "speed < .2"); m.Go("stand", "wave", "hello"); m.Go("*", "duck", "low and not (speed > 3)"); m.Go("duck", "stand", "!low");
        var (n, a, _) = Figure(moves: m); var c = n.Get<Character>()!; App.Simulate(.3f); Check.That(a.In("stand"), "begins with the first state");
        c.Wish = Vector3.UnitZ; App.Simulate(.5f); Check.That(a.In("go"), $"goes when it walks, but is in {a.Current}"); c.Wish = default; App.Simulate(.6f); Check.That(a.In("stand"), "and stands again");
        a.Fire("hello"); App.Simulate(.1f); Check.That(a.In("wave"), "an event is enough for a moment"); App.Simulate(a.Model!.Clips[a.Model.ClipIndex("wave")].Seconds + .1f); Check.That(a.In("stand"), "plays once and goes on");
        a["low"] = true; App.Simulate(.1f); Check.That(a.In("duck"), "from any state"); a["low"] = false; App.Simulate(.1f); Check.That(a.In("stand"), "and back"); a.Go("wave"); App.Simulate(.05f); Check.That(a.In("wave"), "or because the game says so");
    }
    [Test] static void MomentsComeOnceInEveryRound()
    {
        var m = new Moves(); m.State("walk", "walk"); m.On("walk", .4f, "tap"); var (_, a, _) = Figure(moves: m); int taps = 0; a.Moment += name => taps += name == "tap" ? 1 : 0; float round = a.Model!.Clips[a.Model.ClipIndex("walk")].Seconds;
        App.Simulate(round * 5); Check.That(taps == 5, $"5 rounds, {taps} taps");
    }
    [Test] static void MovesSurviveSaving()
    {
        var m = new Moves(); m.Any("stand", ("idle", 3), ("look", 1)); m.Blend("go", "side", "forward", ("walk", 0, 1.4f), ("walk", 0, 0)); m.Go("stand", "go", "speed > .3", .25f, .5f); m.Layer("arms", "upper body", additive: true, weight: "tired").State("rest", "idle", .5f); m.On("walk", .2f, "tap", "engine/sounds/tick.ogg");
        try { m.Save("test.moves"); var text = File.ReadAllText(Assets.Full("test.moves")); var back = new Moves(); using var json = System.Text.Json.JsonDocument.Parse(text); Serial.Fill(back, json.RootElement); Check.That(Serial.Text(back) == text && back.Layers.Count == 2 && back.Layers[1].Additive && back.Layers[0].Links[0].After == .5f && back.Moments.Count == 1, "the file says all of it"); }
        finally { File.Delete(Assets.Full("test.moves")); }
    }
    [Test] static void ALayerMovesOnlyItsBones()
    {
        (Vector3 foot, Vector3 hand) Pose(bool aims) { Rng.Game = new(3); var m = new Moves(); m.State("walk", "walk"); if (aims) m.Layer("arms", "upper body").State("aim", "aim"); var (n, _, v) = Figure(moves: m); n.Get<Feet>()!.Enabled = false; App.Simulate(.7f); return (At(v, Bone.LeftFoot), At(v, Bone.RightHand)); }
        var (a, b) = (Pose(false), Pose(true)); Check.That(Vector3.Distance(a.foot, b.foot) < .01f, $"the foot goes on walking, {Vector3.Distance(a.foot, b.foot):0.000} m"); Check.That(Vector3.Distance(a.hand, b.hand) > .2f, "the hand aims");
    }

    // ---- steps
    [Test] static void FeetStayWhereTheyLand()
    {
        foreach (float speed in (float[])[1.1f, 1.6f, 2.4f, 4.4f])
        {
            var (n, a, v) = Figure(speed: speed); n.Add<Gait>(); n.Get<Character>()!.Wish = Vector3.UnitZ; App.Simulate(1.5f); float slid = 0, planted = 0, least = 9, hips = 0; int count = 0;
            for (int i = 0; i < 150; ++i) { App.Simulate(Time.Step); least = MathF.Min(least, At(v, Bone.LeftToes).Y); }
            var last = At(v, Bone.LeftToes);
            for (int i = 0; i < 180; ++i) { App.Simulate(Time.Step); var now = At(v, Bone.LeftToes); if (now.Y < least + .012f && last.Y < least + .012f) { slid += (now - last).Flat().Length(); planted += Time.Step; } hips += At(v, Bone.Hips).Y; ++count; last = now; }
            Log.Info($"{speed} m/s: a foot on the ground moves {slid / planted * 100:0} cm/s, hips at {hips / count:0.00} m"); Check.That(planted > .3f && slid / planted < .1f, $"at {speed} m/s a foot on the ground slides {slid / planted:0.00} m/s"); Check.That(hips / count > .8f, $"without sinking to its knees, hips at {hips / count:0.00}");
        }
    }
    [Test] static void FeetFindTheStairs()
    {
        var (n, _, v) = Figure(); World.Box(new(.35f, .1f, 0), new(.6f, .2f, 1), Surfaces.Concrete()); n.Position = new(0, .02f, 0); n.Add<Gait>(); App.Simulate(2); float l = At(v, Bone.LeftFoot).Y, r = At(v, Bone.RightFoot).Y;
        Check.That(MathF.Abs(MathF.Abs(l - r) - .2f) < .05f, $"one foot stands on the step, {MathF.Abs(l - r):0.00} m higher");
    }
    [Test] static void AnimalsLieAlongTheSlope()
    {
        foreach (var kind in (string[])["deer", "horse"])
        {
            World.Clear(); var hill = World.Box(default, new(6, .4f, 40), Surfaces.Concrete()); hill.Rotation = Maths.Angles(-18, 0, 0); World.Camera(new(5, 1.6f, 0), default); var n = World.Spawn("Animal", new(0, 1.2f, 0)); n.Add<Character>(c => { c.Speed = 1.2f; c.Wish = Vector3.UnitZ; });
            var v = n.Add<ModelView>(v => v.Model = Model.Load($"engine/models/{kind}.glb")); n.Add<Animator>(); n.Add<Gait>(); App.Simulate(2); float worst = 0, up = hill.Up.Y; var legs = v.Model!.Legs; Check.That(legs.Length == 4, $"the {kind} has {legs.Length} legs");
            for (int i = 0; i < 60; ++i) { App.Simulate(Time.Step); float least = 9; foreach (var l in legs) { int foot = l.Toe >= 0 ? l.Toe : l.Foot; float high = Vector3.Dot(v.Part(v.Model.Parts[foot].Name)!.World.Translation - hill.Position, hill.Up) - .2f - v.Model.Parts[foot].Matrix.Translation.Y; least = MathF.Min(least, high); } worst = MathF.Max(worst, MathF.Abs(least)); }
            Check.That(worst < .06f, $"the {kind} stands {worst:0.00} m away from the hill");
        }
    }
    [Test] static void NobodyWalksOnTheSpotAtAWall()
    {
        var m = new Moves(); m.State("stand", "idle"); m.State("go", "walk"); m.Go("stand", "go", "speed > .3"); m.Go("go", "stand", "speed < .2"); var (n, a, _) = Figure(moves: m); World.Box(new(0, 1, 1.5f), new(4, 2, .4f)); n.Get<Character>()!.Wish = Vector3.UnitZ;
        App.Simulate(.4f); Check.That(a.In("go"), "walks up to it"); App.Simulate(2); Check.That(a.In("stand"), "and stands");
    }

    // ---- figures of other origin
    /// <summary>A figure in T pose with the names of another tool, longer legs and a skin on every bone.</summary>
    static string Stranger()
    {
        (string name, int up, float x, float y, float z)[] bones = [("Hips", -1, 0, 1.2f, 0), ("Spine", 0, 0, .1f, 0), ("Spine1", 1, 0, .12f, 0), ("Spine2", 2, 0, .12f, 0), ("Neck", 3, 0, .14f, 0), ("Head", 4, 0, .1f, 0),
            ("LeftShoulder", 3, .05f, .1f, 0), ("LeftArm", 6, .12f, 0, 0), ("LeftForeArm", 7, .3f, 0, 0), ("LeftHand", 8, .27f, 0, 0), ("RightShoulder", 3, -.05f, .1f, 0), ("RightArm", 10, -.12f, 0, 0), ("RightForeArm", 11, -.3f, 0, 0), ("RightHand", 12, -.27f, 0, 0),
            ("LeftUpLeg", 0, .1f, -.05f, 0), ("LeftLeg", 14, 0, -.55f, 0), ("LeftFoot", 15, 0, -.52f, 0), ("LeftToeBase", 16, 0, -.07f, .14f), ("RightUpLeg", 0, -.1f, -.05f, 0), ("RightLeg", 18, 0, -.55f, 0), ("RightFoot", 19, 0, -.52f, 0), ("RightToeBase", 20, 0, -.07f, .14f)];
        int n = bones.Length; var data = new MemoryStream(); var w = new BinaryWriter(data); Vector3 Where(int i) => i < 0 ? default : new Vector3(bones[i].x, bones[i].y, bones[i].z) + Where(bones[i].up);
        for (int i = 0; i < n; ++i) foreach (var d in (Vector3[])[new(.03f, 0, 0), new(-.03f, 0, 0), new(0, .03f, .03f)]) { var p = Where(i) + d; w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
        int joints = (int)data.Length; for (int i = 0; i < n; ++i) for (int k = 0; k < 3; ++k) w.Write([(byte)i, 0, 0, 0]); int weights = (int)data.Length; for (int i = 0; i < n * 3; ++i) { w.Write(1f); w.Write(0f); w.Write(0f); w.Write(0f); }
        int binds = (int)data.Length; for (int i = 0; i < n; ++i) { var p = -Where(i); foreach (float v in (float[])[1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, p.X, p.Y, p.Z, 1]) w.Write(v); }
        string F(float v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture); var nodes = bones.Select((b, i) => $"{{\"name\":\"mixamorig:{b.name}\",\"translation\":[{F(b.x)},{F(b.y)},{F(b.z)}]{(bones.Any(c => c.up == i) ? ",\"children\":[" + string.Join(",", Enumerable.Range(0, n).Where(c => bones[c].up == i)) + "]" : "")}}}").Append($"{{\"name\":\"Body\",\"mesh\":0,\"skin\":0}}");
        var path = Path.Combine(Path.GetTempPath(), $"ara-stranger-{Environment.ProcessId}.gltf");
        File.WriteAllText(path, $$"""
            { "asset": { "version": "2.0" }, "scene": 0, "scenes": [{ "nodes": [0, {{n}}] }], "nodes": [{{string.Join(",", nodes)}}], "skins": [{ "joints": [{{string.Join(",", Enumerable.Range(0, n))}}], "inverseBindMatrices": 3 }],
              "meshes": [{ "primitives": [{ "attributes": { "POSITION": 0, "JOINTS_0": 1, "WEIGHTS_0": 2 } }] }], "buffers": [{ "byteLength": {{data.Length}}, "uri": "data:application/octet-stream;base64,{{Convert.ToBase64String(data.ToArray())}}" }],
              "bufferViews": [{ "buffer": 0, "byteOffset": 0, "byteLength": {{joints}} }, { "buffer": 0, "byteOffset": {{joints}}, "byteLength": {{weights - joints}} }, { "buffer": 0, "byteOffset": {{weights}}, "byteLength": {{binds - weights}} }, { "buffer": 0, "byteOffset": {{binds}}, "byteLength": {{data.Length - binds}} }],
              "accessors": [{ "bufferView": 0, "componentType": 5126, "count": {{n * 3}}, "type": "VEC3", "min": [-1, 0, -1], "max": [1, 2, 1] }, { "bufferView": 1, "componentType": 5121, "count": {{n * 3}}, "type": "VEC4" }, { "bufferView": 2, "componentType": 5126, "count": {{n * 3}}, "type": "VEC4" }, { "bufferView": 3, "componentType": 5126, "count": {{n}}, "type": "MAT4" }] }
            """);
        return path;
    }
    [Test] static void AnyHumanSkeletonUsesTheMovements()
    {
        var path = Stranger(); try
        {
            var (n, a, v) = Figure(path); Check.That(v.Model!.Human, "its bones are known by their names"); n.Add<Gait>(); App.Simulate(1); var hand = At(v, Bone.LeftHand); Check.That(hand.Y < At(v, Bone.LeftUpperArm).Y - .35f, $"out of the T pose the arms hang down, hand at {hand.Y:0.00}");
            Check.That(MathF.Abs(At(v, Bone.LeftFoot).Y - .08f) < .05f, $"long legs stand on the ground, foot at {At(v, Bone.LeftFoot).Y:0.00}"); n.Get<Character>()!.Wish = Vector3.UnitZ; float ahead = -9, behind = 9; App.Simulate(1);
            for (int i = 0; i < 90; ++i) { App.Simulate(Time.Step); float z = At(v, Bone.LeftFoot).Z - At(v, Bone.Hips).Z; ahead = MathF.Max(ahead, z); behind = MathF.Min(behind, z); } Check.That(ahead > .2f && behind < -.2f, $"it walks, the foot goes from {behind:0.00} to {ahead:0.00}");
        }
        finally { File.Delete(path); }
    }

    // ---- what follows by itself
    [Test] static void SpringsDoNotCareAboutTheFrameRate()
    {
        Vector3 Swing(int fps, out float longest)
        {
            World.Clear(); World.Camera(new(0, 1.6f, -5), new(0, 1, 0)); var n = World.Spawn("Knight"); var v = n.Add<ModelView>(v => v.Model = Model.Load("engine/models/knight.glb")); n.Add<Animator>(a => a.Clip = "idle"); n.Add<Springs>(s => s.Wind = 0); App.Simulate(.1f);
            var tip = v.Model!.Parts.Where(p => p.Name.Contains("cape", StringComparison.OrdinalIgnoreCase)).MinBy(p => v.Part(p.Name)!.World.Translation.Y)!.Name; longest = 0; double t = 0; int ticks = 0;
            for (int i = 0; i < fps * 1.5f; ++i) { t += 1.0 / fps; while (ticks < t * 60) { ++ticks; World.RunTick(); } n.Teleport(new(MathF.Sin((float)t * 4) * .8f, 0, 0), n.Rotation); World.RunFrame(1f / fps, 1); longest = MathF.Max(longest, Vector3.Distance(v.Part(tip)!.World.Translation, n.Position + Vector3.UnitY * 1.4f)); }
            return v.Part(tip)!.World.Translation - n.Position;
        }
        var a = Swing(30, out float la); var b = Swing(144, out float lb); Check.That(Vector3.Distance(a, b) < .12f, $"the hem hangs {Vector3.Distance(a, b):0.00} m apart at 30 and 144 pictures a second"); Check.That(MathF.Max(la, lb) < 1.6f, $"and never tears away, {MathF.Max(la, lb):0.00} m");
    }
    [Test] static void TheMouthFollowsTheVoice()
    {
        var voice = Sound.Make(2, t => t is > .5f and < 1.5f ? MathF.Sin(t * 900) * .5f * (MathF.Sin(t * 25) > -.6f ? 1 : 0) : 0); var (n, _, v) = Figure(); Camera.Main!.Node.Position = new(0, 1.7f, 1.5f); var face = n.Add<Face>(f => f.Lively = false); App.Simulate(.3f); var jaw = v.Model!.PartOf(Bone.Jaw)!.Name; var head = v.Model.PartOf(Bone.Head)!.Name;
        float Open() { Matrix4x4.Invert(v.Part(head)!.World, out var back); var m = v.Part(jaw)!.World * back; return m.Translation.Length() + MathF.Abs(m.M12) + MathF.Abs(m.M13) + MathF.Abs(m.M23); } float still = Open(), quiet = 0, loud = 0; face.Say(voice);
        for (int i = 0; i < 110; ++i) { App.Simulate(Time.Step); float o = MathF.Abs(Open() - still); if (i < 24) quiet = MathF.Max(quiet, o); else if (i < 85) loud = MathF.Max(loud, o); } Check.That(loud > quiet * 3 && loud > .01f, $"open {loud:0.000} while there is a voice, {quiet:0.000} before"); App.Simulate(1); Check.That(!face.Talking, "and closes after it");
    }

    // ---- films
    static Film Gate(out Node gate, out Light lamp)
    {
        World.Clear(); World.Camera(new(0, 2, -9), default); gate = World.Box(default, Vector3.One); gate.Name = "Gate"; lamp = World.Spawn("Lamp").Add<Light>(); lamp.Power = 10;
        return new Film { Return = 0 }.Shot(0, 1, new(3, 1, 0), look: "Gate").Shot(1, 1, new(-3, 1, 0), new(-3, 2, 0), look: "Gate").Move("Gate", (.2f, default), (1.2f, new(0, 3, 0))).Set("Lamp", "Light.Power", (0, 10), (1, 100)).Say("", .5f, "Open the gate", 1).Event(1.5f, "open");
    }
    [Test] static void AFilmEndsTheSameWhenItIsSkipped()
    {
        string End(bool skip)
        {
            var film = Gate(out var gate, out var lamp); int opened = 0; bool done = false; var c = film.Play().On("open", () => ++opened); c.Done += () => done = true; App.Simulate(.7f); Check.That(Film.Showing && gate.Position.Y is > .5f and < 2.5f && lamp.Power is > 30 and < 95, $"it is on its way, gate at {gate.Position.Y:0.00}, lamp at {lamp.Power:0}");
            Check.That(MathF.Abs(Camera.Main!.Position.X - 3) < .1f, "seen by the first camera"); App.Simulate(.5f); Check.That(MathF.Abs(Camera.Main.Position.X + 3) < .1f, "then by the second"); if (skip) c.Skip(); else App.Simulate(1.2f); App.Simulate(.1f);
            Check.That(done && opened == 1 && !Film.Showing, $"done {done}, opened {opened} times"); Check.That(MathF.Abs(Camera.Main!.Position.Z + 9) < .01f, "the game has its camera back"); return $"{gate.Position.Y:0.00} {lamp.Power:0.0}";
        }
        string played = End(false), skipped = End(true); Check.That(played == "3.00 100.0" && played == skipped, $"played {played}, skipped {skipped}");
    }
    [Test] static void AFilmSurvivesSaving()
    {
        var film = Gate(out _, out _); try { film.Save("test.film"); var text = File.ReadAllText(Assets.Full("test.film")); var back = new Film(); using var json = System.Text.Json.JsonDocument.Parse(text); Serial.Fill(back, json.RootElement); Check.That(Serial.Text(back) == text && back.Tracks.Count == film.Tracks.Count && back.Length == film.Length, "the file says all of it"); }
        finally { File.Delete(Assets.Full("test.film")); }
    }
    [Test] static void ActorsWaitForTheFilmAndGoOn()
    {
        var (n, _, _) = Figure(); n.Add<Gait>(); var c = n.Get<Character>()!; new Film { Bars = false }.Move("Hero", (0, default), (2, new(0, 0, 3))).Play(); App.Simulate(1); Check.That(!c.Enabled && n.Position.Z is > .8f and < 2.2f, $"the film walks the hero, {n.Position.Z:0.0} m"); App.Simulate(1.3f);
        Check.That(c.Enabled && MathF.Abs(n.Position.Z - 3) < .05f, "leaves them where it ends"); c.Wish = Vector3.UnitX; App.Simulate(1); Check.That(n.Position.X > .8f, "and the game has them back");
    }

    [Test] static void ALiftGoesUpAndDownForever()
    {
        World.Clear(); World.Camera(new(0, 2, -9), default); var shaft = World.Spawn("Shaft", new(10, 5, 0), Maths.Yaw(90)); var lift = World.Box(default, Vector3.One); lift.SetParent(shaft, false); lift.LocalPosition = new(0, 0, 2);
        lift.Add<Cinema>(c => { c.Loop = true; c.Film = new Film().Move("", (0, default), (1, new(0, 3, 1)), (2, default)); }); float low = 99, high = -99;
        for (int i = 0; i < 60 * 9; ++i) { App.Simulate(Time.Step); low = MathF.Min(low, lift.Position.Y); high = MathF.Max(high, lift.Position.Y); } Check.That(MathF.Abs(low - 5) < .02f && MathF.Abs(high - 8) < .02f, $"between {low:0.00} and {high:0.00}"); Check.That(!Film.Showing, "and the player keeps the camera"); Check.That(Vector3.Distance(lift.LocalPosition, new(0, 3, 3)) < .1f, $"measured from where it stood, {lift.LocalPosition}");
    }

    [Test] static void MovingNeedsNoNewMemory()
    {
        var m = new Moves(); m.State("stand", "idle"); m.Blend("go", "speed", ("walk", 1.4f), ("run", 4.2f)); m.Go("stand", "go", "speed > .3 and not low"); m.Go("go", "stand", "speed < .2"); m.Layer("arms", "upper body", weight: "ready").State("aim", "aim");
        var (n, a, _) = Figure("engine/models/knight.glb", m); n.Get<Character>()!.Wish = Vector3.UnitX; a["ready"] = .5f; n.Add<Springs>(); var other = World.Spawn("Other", new(2, 0, 0)); other.Add<Character>().Wish = -Vector3.UnitX; other.Add<ModelView>(v => v.Model = Model.Load("engine/models/man.glb")); other.Add<Animator>(); other.Add<Gait>(g => g.Sounds = false);
        World.Box(new(0, 5, 0), Vector3.One).Add<Cinema>(c => { c.Loop = true; c.Film = new Film().Move("", (0, default), (1, new(0, 1, 0)), (2, default)); }); World.Spawn("Lamp").Add<Light>(); App.Simulate(3);
        long before = GC.GetAllocatedBytesForCurrentThread(); App.Simulate(2); long each = (GC.GetAllocatedBytesForCurrentThread() - before) / 120; Check.That(each < 200, $"{each} bytes a tick");
    }

    // ---- the panels
    [Test] static void FilmsAndGraphsCanBeUndone()
    {
        Ara.Editor.History.Clear(); var film = Gate(out _, out _); string before = Serial.Text(film); Ara.Editor.Papers.Edit(film, "move a cue", () => film.Tracks[0].Cues[0].At = .5f); string after = Serial.Text(film); Ara.Editor.Papers.Edit(film, "delete a track", () => film.Tracks.RemoveAt(1));
        Ara.Editor.History.Undo(); Check.That(Serial.Text(film) == after, "the track is back"); Ara.Editor.History.Undo(); Check.That(Serial.Text(film) == before, "and the cue"); Ara.Editor.History.Redo(); Check.That(Serial.Text(film) == after, "and forward again"); Ara.Editor.History.Clear();
    }
}
