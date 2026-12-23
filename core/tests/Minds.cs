public record struct Fought(float Theirs, float Mine);

/// <summary>Minds, and what happens when blades meet.</summary>
static class MindTests
{
    static void Floor() { World.Clear(); Nav.Clear(); Rng.Game = new(5); World.Ground(120); World.Camera(new(0, 9, -12), new(0, 1, 4)); }
    static Fighter Knight(Vector3 at, float yaw = 0, int team = 1, float life = 100, string model = "knight", Action<Fighter>? set = null)
    {
        var n = World.Model($"engine/models/{model}.glb", at).Node; n.Name = model; n.Rotation = Maths.Yaw(yaw); n.Add<Health>(h => { h.Team = team; h.Max = life; }); return n.Add<Fighter>(f => { f.Shield = Arms.Shield(); set?.Invoke(f); });
    }
    static Mind Raider(Vector3 at, Action<Mind>? set = null, Action<Fighter>? arms = null) => Knight(at, 180, 2, 100, "raider", arms).Node.Add<Mind>(m => set?.Invoke(m));
    static float Life(Component c) => c.Get<Health>()!.Life;

    // ---- blades
    [Test] static void ABladeHitsWhereItGoes()
    {
        Floor(); var a = Knight(default); var ahead = Knight(new(0, 0, 1.9f), 180, 2); var behind = Knight(new(0, 0, -1.6f), 0, 2); var friend = Knight(new(.9f, 0, 1.5f), 180, 1); App.Simulate(.1f); var outcomes = new List<Outcome>(); a.Struck += (_, how) => outcomes.Add(how);
        Check.That(a.Strike(new("slash", 20), ahead.Get<Health>()), "a rested fighter can strike"); Check.That(a.Doing == "slash" && a.Busy, a.Doing); App.Simulate(.15f); Check.That(Life(ahead) == 100, "nothing while the arm goes back"); App.Simulate(.9f);
        Check.That(Life(ahead) == 80 && outcomes.Count == 1, $"one hit, life {Life(ahead)}, {outcomes.Count} outcomes"); Check.That(Life(behind) == 100 && Life(friend) == 100, "neither those behind nor friends"); Check.That(!a.Busy, "and it is over");
        // Hips that wind up are part of the pose and do not turn whoever strikes
        a.Strike(new("cleave", 5), ahead.Get<Health>()); App.Simulate(.7f); Check.That(Vector3.Dot(a.Node.Forward, Vector3.UnitZ) > .98f, $"it keeps facing them: {a.Node.Forward}");
    }
    [Test] static void ItStepsInToReach()
    {
        Floor(); var a = Knight(default); var far = Knight(new(0, 0, 3.4f), 180, 2); App.Simulate(.1f); a.Strike(new("slash"), far.Get<Health>()); App.Simulate(1); Check.That(Life(far) < 100, $"it stepped to {a.Position.Z:0.00} and should have hit"); Check.That(a.Position.Z < 2.7f, "and did not run through them");
        Floor(); a = Knight(default); far = Knight(new(0, 0, 7), 180, 2); App.Simulate(.1f); a.Strike(new("slash"), far.Get<Health>()); App.Simulate(1); Check.That(Life(far) == 100 && a.Position.Z < 2.6f, $"but not across the field: {a.Position.Z:0.00}");
    }
    [Test] static void ShieldsParriesAndRolls()
    {
        (Fighter a, Fighter b) Duel(Action<Fighter, Fighter> set, Attack? with = null) { Floor(); var a = Knight(default); var b = Knight(new(0, 0, 2), 180, 2); App.Simulate(.1f); set(a, b); a.Strike(with ?? new("slash", 20), b.Get<Health>()); return (a, b); }
        var (x, y) = Duel((_, b) => b.Block = true); App.Simulate(.6f); Check.That(Life(y) == 100 && y.Steady < 1, $"a shield stops it and costs balance: {Life(y)}, {y.Steady:0.00}");
        (x, y) = Duel((_, b) => b.Block = true, new("slash", 20) { Sure = true }); App.Simulate(.6f); Check.That(Life(y) < 100, "but not everything");
        (x, y) = Duel((_, _) => { }); App.Simulate(x.Delay(new("slash")) - .12f); y.Block = true; App.Simulate(.25f); Check.That(Life(y) == 100 && x.Reeling, $"raised at the last moment it throws the other off balance: {x.Doing}");
        y.Block = false; App.Simulate(.7f); y.Strike(y.Finish!, x.Get<Health>()); App.Simulate(.7f); Check.That(Life(x) <= 0, $"which is the time for the last blow: {Life(x)}"); App.Simulate(.5f); Check.That(x.Get<Ragdoll>()!.Limp, "and they fall");
        (x, y) = Duel((_, _) => { }); App.Simulate(.12f); y.Dodge(); App.Simulate(.8f); Check.That(Life(y) == 100, "one who hops back is not there");
        (x, y) = Duel((_, _) => { }, new("smash", 10, 3)); App.Simulate(1.4f); Check.That(y.Down, $"a heavy blow throws them down: {y.Doing}"); App.Simulate(2.6f); Check.That(!y.Busy, $"and they get up: {y.Doing}");
        (x, y) = Duel((_, b) => b.Bulk = 3); App.Simulate(.45f); Check.That(Life(y) < 100 && !y.Busy, "an ogre does not even flinch");
    }
    [Test] static void ArrowsFlyAndStick()
    {
        Floor(); var a = Knight(default, set: f => { f.Stance = Stance.Bow; f.Shield = null; }); var b = Knight(new(0, 0, 18), 180, 2); App.Simulate(.1f); a.Strike(a.Light[0], b.Get<Health>()); App.Simulate(3); Check.That(Life(b) < 100, $"it drew, aimed and hit from 18 m: {a.Doing} {string.Join(" ", World.Everything().Where(n => n.Name == "Missile").Select(n => n.Position))}");
        World.Box(new(0, 1.5f, 9), new(3, 3, .5f)); App.Simulate(.1f); float life = Life(b); a.Strike(a.Light[0], b.Get<Health>()); App.Simulate(3); Check.That(Life(b) == life, "a wall stops it");
    }

    // ---- minds
    [Test] static void TheFirstRuleThatIsSoWins()
    {
        Floor(); bool danger = false, bored = false; var log = new List<string>(); var n = World.Spawn("Cat"); IEnumerable<float> Play(Mind m) { try { log.Add("play"); yield return .5f; log.Add("played"); } finally { log.Add("end"); } }
        var mind = n.Add<Mind>(m => { m.When(_ => danger).Do("hide", _ => { }).For(1); m.When(_ => bored).Do(Play).Rest(2); m.Otherwise.Do("sleep", _ => { }); });
        App.Simulate(.3f); Check.That(mind.Wants == "sleep" && mind.Why == "nothing else is so", $"{mind.Wants} because {mind.Why}"); bored = true; App.Simulate(.3f); Check.That(mind.Wants == "play" && mind.Why == "bored", $"{mind.Wants} because {mind.Why}");
        danger = true; App.Simulate(.2f); Check.That(mind.Wants == "hide" && log is ["play", "end"], $"an earlier rule interrupts, and what was begun is cleaned up: {mind.Wants}, {string.Join(" ", log)}");
        danger = false; App.Simulate(.4f); Check.That(mind.Wants == "hide", "for at least a second"); App.Simulate(.8f); Check.That(mind.Wants == "sleep", $"play has to rest first: {mind.Wants}"); App.Simulate(2); Check.That(log.Contains("played"), "and then comes to its end"); Check.That(mind.Story.Contains("hide, because danger"), mind.Story);
    }
    [Test] static void OneLineMakesAnEnemy()
    {
        Floor(); World.Box(new(-14, 2, 6), new(1, 4, 12)); Nav.Clear(); var hero = Knight(new(0, 0, -4), life: 300); var foe = Raider(new(0, 0, 8)); App.Simulate(1); Check.That(foe.Wants.StartsWith("idle") || foe.Sees, foe.Wants); App.Simulate(7);
        Check.That(foe.Enemy == hero.Get<Health>() && foe.Wants.StartsWith("fight"), $"it sees and fights: {foe.Wants}, knows {foe.Knows}"); Check.That(Life(hero) < 300, "and hits");
        hero.Node.Teleport(new(-22, 0, 6)); App.Simulate(4); Check.That(foe.Lost && foe.Wants.StartsWith("search"), $"behind a wall it searches: {foe.Wants}"); hero.Get<Health>()!.Team = 2; App.Simulate(30); Check.That(foe.Enemy == null && foe.Wants.StartsWith("idle"), $"and gives up: {foe.Wants}, knows {foe.Knows}");
    }
    [Test] static void AFewAttackAndTheOthersWait()
    {
        Floor(); var hero = Knight(default, life: 1e6f); hero.Bulk = 50; var pack = Enumerable.Range(0, 6).Select(i => Raider(new(-5 + i * 2, 0, 9), m => { m.Band = "pack"; m.Bravery = 1; })).ToArray(); App.Simulate(5); int most = 0, near = 0; var angles = new List<float>();
        for (int i = 0; i < 40; ++i) { App.Simulate(.25f); most = Math.Max(most, pack.Count(p => p.Fighter!.Attacking)); near += pack.Count(p => Vector3.Distance(p.Position, hero.Position) < 7); }
        Check.That(most is > 0 and <= 2, $"{most} at a time"); Check.That(near > 200, $"the others stay around: {near} of 240; {string.Join("; ", pack.Select(p => p.Wants + " " + p.Position.ToString("0.0")))}"); float spread = pack.Max(a => pack.Max(b => Vector3.Dot((a.Position - hero.Position).Flat().Unit(), -(b.Position - hero.Position).Flat().Unit()))); Check.That(spread > .7f, $"on all sides: {spread:0.00}");
    }
    [Test] static void TwoCannotKeepOneFromMoving()
    {
        Floor(); var a = Knight(default, life: 1000); var l = Knight(new(1.6f, 0, .6f), 250, 2); var r = Knight(new(-1.6f, 0, .6f), 110, 2); App.Simulate(.1f); int staggers = 0; a.Began += s => staggers += s == "stagger" ? 1 : 0;
        l.Strike(new("slash", 5), a.Get<Health>()); App.Simulate(.35f); r.Strike(new("slash", 5), a.Get<Health>()); App.Simulate(1); Check.That(Life(a) == 990 && staggers == 1, $"both hit, one stagger: life {Life(a)}, {staggers} staggers");
    }
    [Test] static void GunsShootFromCover()
    {
        Floor(); foreach (var (x, z) in ((float, float)[])[(-3, 12), (3, 12), (0, 16)]) World.Box(new(x, .6f, z), new(2, 1.2f, .6f), new Material("#808080")); var hero = World.Model("engine/models/knight.glb", default); hero.Node.Add<Character>(); hero.Node.Add<Health>(h => { h.Team = 1; h.Max = 60; });
        var guard = World.Model("engine/models/guard.glb", new(9, 0, 15), 1, Maths.Yaw(211)); guard.Node.Add<Animator>(); guard.Node.Add<Health>(h => h.Team = 2); var gun = guard.Node.Spawn("Gun", new(.1f, 1.4f, .3f)).Add<Gun>(g => { g.Damage = 9; g.Magazine = 12; }); int shots = 0; gun.Fired += () => ++shots;
        var m = guard.Node.Add<Mind>(m => { m.When(x => x.Sees || x.Lost && x.Unseen < 4).Shoot(); m.Otherwise.Guard(); }); bool hid = false; for (int i = 0; i < 200 && !hero.Node.Get<Health>()!.Dead; ++i) { App.Simulate(.1f); hid |= m.Step == "in cover"; }
        Check.That(hid && shots > 3 && hero.Node.Get<Health>()!.Life < 60, $"it hid ({hid}), shot {shots} times, and hit: life {hero.Node.Get<Health>()!.Life:0}"); Check.That(!Physics.Clear(new(0, 1.5f, 0), m.Position + Vector3.UnitY * .75f, Nav.Mask), $"and left the open: {m.Position:0.0}");
    }
    [Test] static void AWayEndsBesideWhatIsCutOff()
    {
        Floor(); World.Box(new(0, .6f, 8), new(1.6f, 1.2f, 1.6f), new Material("#808080")); App.Simulate(.1f); var way = Nav.Path(default, new(0, 1.2f, 8)); Check.That(way != null && way[^1].Y < .2f && Vector3.Distance(way[^1], new(0, 0, 8)) < 2.5f, $"it ends at the foot of the block: {(way == null ? "no way" : way[^1])}");
    }
    [Test] static void ABandSharesWhatItKnowsAndLosesCourage()
    {
        Floor(); World.Box(new(6, 2, 0), new(1, 4, 30)); Nav.Clear(); var hero = Knight(new(0, 0, 0), life: 1e6f); hero.Bulk = 50; Raider(new(0, 0, 9), m => m.Band = "b"); var behind = Raider(new(10, 0, 9), m => m.Band = "b"); var stranger = Raider(new(12, 0, 5), m => m.Band = "c");
        App.Simulate(4.5f); Check.That(behind.Enemy != null, $"it was told: {behind.Knows}"); Check.That(stranger.Enemy == null, $"nobody told this one: {stranger.Knows}");
        var last = Raider(new(0, 0, 14), m => { m.Band = "b"; m.Bravery = .3f; }); App.Simulate(2); foreach (var m in World.All<Mind>().ToArray()) if (m != last && m.Band == "b") m.Life.Take(new(1000)); last.Life.Take(new(40)); App.Simulate(1); Check.That(last.Afraid && last.Wants.StartsWith("flee"), $"the last one runs: {last.Wants}, courage {last.Courage:0.00}");
        float far = last.Far; App.Simulate(2.5f); Check.That(last.Far > far + 3, $"away: {far:0.0} m, then {last.Far:0.0} m");
    }
    [Test] static void WallsMuffleNoises()
    {
        Floor(); World.Box(new(0, 2, 6), new(30, 4, .5f)); var open = Raider(new(0, 0, -9)); var closed = Raider(new(0, 0, 13)); open.Node.Rotation = Maths.Yaw(180); App.Simulate(.2f); Senses.Noise(default, 16); App.Simulate(.2f);
        Check.That(open.Noise != null && open.Wants.StartsWith("investigate"), $"9 m in the open: {open.Wants}"); Check.That(closed.Noise == null, "13 m behind a wall"); App.Simulate(9); Check.That(open.FromHome > 4, $"it goes there: {open.Wants}"); App.Simulate(14); Check.That(open.Noise == null && open.Wants.StartsWith("idle"), open.Wants);
        // Steps: who runs behind somebody is heard, who creeps is not
        float Behind(float speed) { Floor(); var ears = Raider(default); ears.Node.Rotation = Maths.Yaw(0); var w = Knight(new(-3, 0, -7), 90); w.Get<Character>(); App.Simulate(.1f); var c = w.Get<Character>()!; c.Speed = speed; c.Wish = Vector3.UnitX; App.Simulate(1.2f); return ears.Noise != null || ears.Enemy != null ? 1 : 0; }
        Check.That(Behind(4.5f) == 1, "running is heard"); Check.That(Behind(.8f) == 0, "creeping is not");
    }
    [Test] static void ACompanionFollowsAndHelps()
    {
        Floor(); var hero = Knight(default, life: 1e6f); var friend = Knight(new(-3, 0, -3)); var mind = friend.Node.Add<Mind>(m => { m.Skill = .9f; m.When(x => x.Sees).Fight(); m.Otherwise.Follow(hero.Node); }); var walk = hero.Get<Character>(); App.Simulate(.1f); walk = hero.Get<Character>()!; walk.Speed = 4; walk.Wish = Vector3.UnitZ; App.Simulate(4);
        Check.That(mind.FarFrom(hero.Node) < 4, $"it keeps up: {mind.FarFrom(hero.Node):0.0} m"); walk.Wish = default; var foe = Knight(hero.Position + new Vector3(3, 0, 5), 180, 2, 60, "raider"); App.Simulate(7); Check.That(foe.Get<Health>()!.Dead, $"and fights: {mind.Wants}, life {Life(foe)}\n{mind.Story}"); App.Simulate(4); Check.That(mind.Wants.StartsWith("follow"), mind.Wants);
    }
    [Test] static void TheSameFightTwice()
    {
        string Fight() { Floor(); Time.Tick = 0; Time.Now = 0; var a = Knight(default, life: 400); a.Node.Add<Mind>(); a.Get<Health>()!.Team = 1; for (int i = 0; i < 3; ++i) Raider(new(-3 + i * 3, 0, 9), m => m.Band = "x"); App.Simulate(12); return string.Join(" ", World.All<Mind>().Select(m => $"{m.Position:0.000} {m.Life.Life:0.0} {m.Wants}")); }
        var (one, two) = (Fight(), Fight()); Check.That(one == two, $"\n{one}\n{two}");
    }
    [Test] static void CalmMindsLeaveNoGarbage()
    {
        Floor(); for (int i = 0; i < 30; ++i) World.Spawn("M", new(i % 6 * 3, 0, i / 6 * 3)).Add<Mind>(m => m.Otherwise.Guard()); App.Simulate(12); long before = GC.GetAllocatedBytesForCurrentThread(); App.Simulate(2); long each = (GC.GetAllocatedBytesForCurrentThread() - before) / 120; Check.That(each < 600, $"{each} bytes a tick for 30 minds");
    }
    [Test] static void PlacesAreWhatWasAskedFor()
    {
        Floor(); World.Box(new(0, 1.5f, 5), new(4, 3, .5f)); Nav.Clear(); App.Simulate(.1f); var eye = new Vector3(0, 1.6f, 0); Check.That(new Place(new(0, 0, 7), 5) { HiddenFrom = eye }.Find(out var at) && !Physics.Clear(eye, at + Vector3.UnitY * 1.1f), $"hidden at {at}");
        Check.That(new Place(default, 12) { Of = default(Vector3), Least = 6, Most = 9, Sees = eye }.Find(out at) && at.Length() is > 5 and < 10 && Physics.Clear(eye, at + Vector3.UnitY * 1.5f), $"in view between 6 and 9 m: {at}"); Check.That(!new Place(default, 3) { Of = default(Vector3), Least = 8 }.Find(out _), "none is none");
    }
    // ---- a fight between two machines
    static void Kinds()
    {
        Floor(); void Kind(string name, int team, Action<Node> more) => Net.Kind(name, n => { n.Add<ModelView>(v => v.Model = Model.Load($"engine/models/{name}.glb")); n.Add<Character>(); n.Add<Health>(h => h.Team = team); n.Add<Fighter>(); more(n); }); Kind("knight", 1, _ => { }); Kind("raider", 2, n => n.Add<Mind>());
    }
    [Test] static void GuestFights()
    {
        if (Environment.GetEnvironmentVariable("ARA_TEST_PORT") is not { } port) return; // only runs inside the next test
        Kinds(); bool bye = false; Net.Hear<Bye>((_, _) => bye = true); Net.Join("127.0.0.1:" + port); Check.That(NetTests.Until(() => World.All<Mind>().Any(), 9), "their raider is here"); var raider = World.All<Mind>().Single(); var foe = raider.Get<Fighter>()!;
        var me = Net.Spawn("knight", raider.Position - Vector3.UnitZ * 1.9f).Get<Fighter>()!; NetTests.Until(() => false, .3f); Check.That(NetTests.Until(() => { me.Strike(new("chop", 30, 2), foe.Get<Health>()); return Life(foe) < 100; }, 15), "a blow of mine counts there, and I see it"); Check.That(raider.Wants == "nothing", $"it does not think here: {raider.Wants}");
        bool swung = false; Check.That(NetTests.Until(() => { swung |= foe.Attacking && me.Menace == foe; return Life(me) < 100; }, 20), $"it strikes back, life {Life(me)}"); Check.That(swung, "and I saw it coming"); Net.Send(new Fought(Life(foe), Life(me)), 0); Check.That(NetTests.Until(() => bye, 9), "good bye"); Net.Leave();
    }
    [Test] static void BlowsCrossTheNetwork()
    {
        Kinds(); int port = 21000 + Environment.ProcessId % 4000; Fought? fought = null; Net.Hear<Fought>((m, _) => fought = m); Check.That(Net.Host(port), "hosting"); var raider = Net.Spawn("raider", new(0, 0, 8)).Get<Fighter>()!; raider.Node.Rotation = Maths.Yaw(180);
        var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, ["--test", "MindTests.GuestFights"]) { RedirectStandardOutput = true }; start.Environment["ARA_TEST_PORT"] = Net.HostPort.ToString(); using var other = System.Diagnostics.Process.Start(start)!; var output = other.StandardOutput.ReadToEndAsync();
        try
        {
            bool warned = false; Check.That(NetTests.Until(() => { warned |= raider.Menace != null; return fought != null; }, 40), $"they fought: {raider.Get<Mind>()!.Wants}"); Check.That(warned, "the raider saw the guest's blow coming"); var knight = World.All<Fighter>().Single(f => f != raider); Check.That(MathF.Abs(Life(raider) - fought!.Value.Theirs) < 31 && MathF.Abs(Life(knight) - fought.Value.Mine) < 31, $"both tell the same story: {fought}, here {Life(raider)} and {Life(knight)}");
            Net.Send(new Bye());
        }
        finally { NetTests.Until(() => other.HasExited, 5); Net.Leave(); if (!other.HasExited) { other.Kill(); other.WaitForExit(); } if (other.ExitCode != 0) Log.Info("The guest said:\n" + output.Result); }
        Check.That(other.ExitCode == 0, "the guest is content too");
    }
}
