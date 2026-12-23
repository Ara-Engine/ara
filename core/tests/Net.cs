using System.Diagnostics;

public sealed class Tag : Component { [Synced] public string Says = ""; [Synced] public Vector3[] Trail = []; [Synced] float secret; public float Secret { get => secret; set => secret = value; } public int Applied; protected override void Apply() => ++Applied; }
[OwnerOnly] public sealed class Mover : Component { public static int Ran; public override void Tick() { ++Ran; Get<Character>()!.Wish = Vector3.UnitZ; } }
public sealed class Lift : Component { public override void Tick() { if (Mine) Node.Position = new(20, 3 + MathF.Sin((float)Time.Now * 2), 0); } }
public enum Mood { Calm, Wild }
public record struct Word(string Text, Node? About, int[] Numbers, Mood Mood, double? Exact);
public record struct Seen(Vector3 Lift, float Life, int Owner, int Peers, bool Broken);
public record struct Bye;

static class NetTests
{
    [Test] static void ValuesSurviveTheTrip()
    {
        var w = new Ara.Wire(4); var word = new Word("Grüße", null, [1, -70000, int.MinValue], Mood.Wild, Math.PI);
        w.Value(word, typeof(Word)); w.Value(new List<Vector3> { new(1, 2, 3) }, typeof(List<Vector3>)); w.Value(new Color(4, .5f, 0), typeof(Color));
        var r = new Ara.Wire(w.Data, 0, w.At); var back = (Word)r.Value(typeof(Word))!;
        Check.That(back.Text == word.Text && back.Numbers.SequenceEqual(word.Numbers) && back.Mood == Mood.Wild && back.Exact == Math.PI, $"came back as {back}");
        Check.That(((List<Vector3>)r.Value(typeof(List<Vector3>))!)[0] == new Vector3(1, 2, 3) && ((Color)r.Value(typeof(Color))!).R == 4 && r.Left == 0, "a list and a colour");
        for (int i = 0; i < 200; ++i) { var q = Rng.Game.Rotation; w.Restart(); w.Turn(q); var p = new Ara.Wire(w.Data, 0, w.At).Turn(); Check.That(MathF.Abs(Quaternion.Dot(p, q)) > .99999f, $"{q} came back as {p}"); }
        // Rubbish must throw, never crash or take forever
        var junk = new byte[200]; for (int i = 0; i < 3000; ++i) { for (int k = 0; k < junk.Length; ++k) junk[k] = (byte)Rng.Game.Next(); try { new Ara.Wire(junk, 0, junk.Length).Value(typeof(Word)); } catch (InvalidDataException) { } catch (ArgumentException) { } }
    }

    [Test] static void NothingSaidGetsLost()
    {
        Ara.Line a = new(1, new() { Number = 1 }), b = new(1, new() { Number = 0 }); var rng = new Rng(4); var heard = new List<(Ara.Line, byte[])>(); var back = new List<(Ara.Line, byte[])>(); var road = new List<(Ara.Line to, byte[] data)>();
        var sent = new List<byte[]>(); for (int i = 0; i < 400; ++i) { var m = new byte[rng.Range(0, i % 50 == 0 ? 30000 : 90)]; for (int k = 0; k < m.Length; ++k) m[k] = (byte)rng.Next(); sent.Add(m); }
        void Speak(Ara.Line from, Ara.Line to) { var w = new Ara.Wire(); from.Speak(p => { if (!rng.Chance(.3f)) road.Insert(rng.Chance(.1f) ? 0 : road.Count, (to, p.Taken)); }, () => { w.Restart(); return w; }); }
        int said = 0, rounds = 0;
        for (; heard.Count < sent.Count && rounds < 3000; ++rounds)
        {
            for (int k = 0; k < 4 && said < sent.Count; ++k) a.Say(sent[said++]);
            if (rounds % 3 == 0) b.Say([(byte)rounds]); Speak(a, b); Speak(b, a);
            foreach (var (to, data) in road.ToArray()) to.Take(new(data, 0, data.Length), to == b ? heard : back); road.Clear();
        }
        Check.That(heard.Count == sent.Count, $"{heard.Count} of {sent.Count} messages arrived"); for (int i = 0; i < sent.Count; ++i) Check.That(heard[i].Item2.SequenceEqual(sent[i]), $"message {i} is not what was sent");
    }

    // ---- two whole games, in two processes, over a bad line
    static (Node crate, Node dummy, Node lift, Node pot) Both()
    {
        World.Clear(); World.Ground(200); Mover.Ran = 0;
        Net.Kind("Runner", n => { n.Add<Character>(); n.Add<Tag>(); n.Add<Mover>(); n.Add<Health>(); }); Net.Kind("Hero", n => { n.Add<Sprite>(s => s.Sheet = Sheet.Load("walker.aseprite")); n.Add<Platformer>(p => { p.Player = false; p.Speed = 1; }); });
        Node Level(string name, Vector3 at, Action<Node> more) { var n = World.Box(at, Vector3.One, null, BodyKind.Dynamic); n.Name = name; n.Add<Shared>(); more(n); return n; }
        var crate = Level("Crate", new(4, .5f, 0), _ => { }); var dummy = Level("Dummy", new(-4, .5f, 0), n => n.Add<Health>());
        var lift = World.Spawn("Lift", new(20, 3, 0)); lift.Add<Shared>(); lift.Add<Lift>(); var pot = Level("Pot", new(-8, .5f, 0), n => n.Add<Breakable>());
        Net.Trouble = (.04f, .08f); return (crate, dummy, lift, pot);
    }
    internal static bool Until(Func<bool> done, float seconds) { var clock = Stopwatch.StartNew(); while (!done()) { if (clock.Elapsed.TotalSeconds > seconds) return false; App.Simulate(Time.Step); } return true; }

    [Test] static void GuestSide()
    {
        if (Environment.GetEnvironmentVariable("ARA_TEST_PORT") is not { } port) return; // only runs inside the next test
        var (crate, dummy, lift, pot) = Both(); string? why = null; bool bye = false; Net.Ended += w => why = w; Net.Name = "Guest"; Net.Hear<Bye>((_, _) => bye = true);
        Net.Join("127.0.0.1:" + port); Check.That(Until(() => Net.On, 9), $"joined: {why}"); Check.That(Net.Me == 1 && !Net.Decides && !crate.Mine, "a guest owns nothing of the level");
        var runner = Net.Spawn("Runner", new(0, 0, 0)); runner.Get<Tag>()!.Says = "here"; runner.Get<Tag>()!.Secret = 7; runner.Get<Tag>()!.Trail = [new(1, 2, 3)];
        Net.Spawn("Hero", new(60, 0, 0)).Get<Platformer>()!.Wish = new(-1, 0);
        crate.Get<Shared>()!.Take(); crate.Teleport(new(4, .5f, 9)); dummy.Get<Health>()!.Take(new(30)); pot.Get<Breakable>()!.Break(pot.Position);
        Net.Send(new Word("hello", crate, [5], Mood.Wild, null), 0);
        Check.That(Until(() => dummy.Get<Health>()!.Life == 70, 5), $"the blow came back as {dummy.Get<Health>()!.Life}");
        bool still = true; for (int i = 0; i < 90; ++i) { App.Simulate(Time.Step); still &= MathF.Abs(lift.Position.Y - (3 + MathF.Sin((float)Time.Now * 2))) < 2.1f; }
        Net.Send(new Seen(lift.Position, dummy.Get<Health>()!.Life, crate.Get<Shared>()!.Owner, Net.Peers.Count, !pot.Alive), 0);
        Check.That(Until(() => bye, 20), "the host said good bye"); Net.Leave();
    }

    [Test] static void TwoGamesMeet()
    {
        var (crate, dummy, lift, pot) = Both(); Word? word = null; Seen? seen = null; Peer? came = null, went = null; int port = 17000 + Environment.ProcessId % 4000;
        Net.Came += p => came = p; Net.Went += p => went = p; Net.Hear<Word>((m, from) => { if (from == 1) word = m; }); double when = 0; Net.Hear<Seen>((m, _) => { seen = m; when = Time.Now; });
        Check.That(Net.Host(port), "hosting"); var start = new ProcessStartInfo(Environment.ProcessPath!, ["--test", "NetTests.GuestSide"]) { RedirectStandardOutput = true }; start.Environment["ARA_TEST_PORT"] = Net.HostPort.ToString();
        using var other = Process.Start(start)!; var output = other.StandardOutput.ReadToEndAsync();
        try
        {
            Check.That(Until(() => came != null, 25), "a guest came"); Check.That(came!.Name == "Guest" && Net.Peers.Count == 2, $"it is {came.Name}");
            Check.That(Until(() => word != null, 5), "it said something"); Check.That(word!.Value is { Text: "hello", Mood: Mood.Wild, Exact: null } w && w.About == crate && w.Numbers[0] == 5, $"it said {word}");
            var runner = World.All<Tag>().Single().Node; Check.That(!runner.Mine && Until(() => runner.Get<Tag>()!.Says == "here", 3), "its runner is here, with its values"); Check.That(runner.Get<Tag>()!.Secret == 7 && runner.Get<Tag>()!.Trail.Length == 1 && runner.Get<Tag>()!.Applied > 0, "private values and lists too");
            // The runner walks at five metres a second there. Here it has to glide along as evenly, but for a few ticks in which this machine was busy with something else.
            Until(() => false, .5f); float least = 0, most = 0; var speeds = new float[90];
            for (int again = 0; again < 4 && !(least > 3 && most < 7.5f); ++again)
            {
                for (int i = 0; i < speeds.Length; ++i) { float z = runner.Position.Z; App.Simulate(Time.Step); speeds[i] = (runner.Position.Z - z) / Time.Step; }
                Array.Sort(speeds); (least, most) = (speeds[4], speeds[^5]);
            }
            Log.Info($"its runner moves at {least:0.0} to {most:0.0} m/s, answers take {came.Ping * 1000:0} ms"); Check.That(least > 3 && most < 7.5f, $"it moves evenly: {least:0.0} to {most:0.0} m/s"); Check.That(Mover.Ran == 0, "what thinks for it does not run here");
            var hero = World.All<Platformer>().Single(); float x = hero.Position.X; Until(() => false, .5f); Check.That(hero.Position.X < x - .3f && hero.Get<Sprite>() is { Move: "walk", Flip: true }, $"its flat hero walks to the left here too, from {x} to {hero.Position.X}, and shows {hero.Get<Sprite>()!.Move}");
            Check.That(Until(() => seen != null, 6), "it looked around"); var s = seen!.Value; Check.That(s is { Life: 70, Owner: 1, Peers: 2, Broken: true } && Enumerable.Range(0, 60).Any(ago => MathF.Abs(s.Lift.Y - (3 + MathF.Sin((float)(when - ago * Time.Step) * 2))) < .08f) && s.Lift.Y != 3, $"it sees {s}, and the lift was not there within the second before");
            Check.That(dummy.Get<Health>()!.Life == 70 && !pot.Alive && crate.Get<Shared>()!.Owner == 1 && MathF.Abs(crate.Position.Z - 9) < .3f, $"it hurt the dummy ({dummy.Get<Health>()!.Life}), broke the pot and moved the crate to {crate.Position}");
            Net.Send(new Bye()); Check.That(Until(() => went != null, 5), "it left"); Check.That(!runner.Alive && crate.Mine && Net.Peers.Count == 1, "its runner went along, the crate stays");
        }
        finally { Net.Trouble = null; Net.Leave(); if (!other.WaitForExit(8000)) { Log.Info("The guest did not stop"); other.Kill(); other.WaitForExit(); } if (other.ExitCode != 0) Log.Info("The guest said:\n" + output.Result); }
        Check.That(other.ExitCode == 0, "the guest is content too");
    }
}
