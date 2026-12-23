using System.Diagnostics;

/// <summary>What was dug and built survives saves, scenes and the network.</summary>
static class KeptTests
{
    static readonly Earth Gold = new() { Name = "Gold", Share = .06f, From = 1, Stuff = Stuff.Metal };
    [Test] static void APresetGivesItsValuesToOthersOfItsKind()
    {
        var one = World.Spawn("Boss").Add<Health>(h => { h.Max = 900; h.Regain = 3; }); var other = World.Spawn("B").Add<Health>(h => { h.Max = 5; h.Rest = 77; }); var file = Assets.Full(Preset.Keep(one, "Of a test"));
        try { other.Use("Of a test"); Check.That((other.Max, other.Regain) == (900, 3), $"{other.Max}, {other.Regain}"); Check.Near(other.Rest, new Health().Rest, .001f, "What the preset leaves out is as usual"); } finally { File.Delete(file); }
    }
    static (Terrain land, Volume rock, Blocks blocks) Make()
    {
        World.Clear(); var land = World.Terrain(128, 64, (x, z) => MathF.Sin(x * .1f) * 2); land.Ores = [Gold]; land.Caves = new() { Seed = 5, Count = 4, Depth = new(8, 25) };
        var rock = World.Asteroid(new(0, 80, 0), 8, 3, Gold); rock.Node.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, .7f);
        var blocks = World.Blocks(3, c => { for (int z = 0; z < c.Size; ++z) for (int x = 0; x < c.Size; ++x) c.Fill(c.X + x, c.Z + z, 0, 12, Block.Stone); }); blocks.Node.Position = new(0, 200, 0); World.StartPending(); App.Simulate(.1f); return (land, rock, blocks);
    }
    /// <summary>One number for every point that matters: in the ground or not, and what kind.</summary>
    static string Look((Terrain land, Volume rock, Blocks blocks) w)
    {
        var s = new System.Text.StringBuilder(); var rng = new Rng(9);
        for (int i = 0; i < 500; ++i) { var p = new Vector3(rng.Range(-14, 14), rng.Range(-12, 5), rng.Range(-14, 14)); float far = w.land.Solid(p) ? 1 : 0; s.Append(far).Append(far > 0 ? w.land.KindAt(p).Name[0] : '-'); p = w.rock.Position + rng.Direction * rng.Range(3, 9); s.Append(w.rock.Solid(p) ? w.rock.KindAt(p).Name[0] : '.'); s.Append(w.blocks.At(new Vector3(rng.Range(-9, 9), rng.Range(200, 216), rng.Range(-9, 9)))?.Name[0] ?? ' '); }
        return s.ToString();
    }
    static int Apart(string a, string b) { int n = 0; for (int i = 0; i < a.Length; ++i) if (a[i] != b[i]) ++n; return n; }
    static void Dig((Terrain land, Volume rock, Blocks blocks) w)
    {
        w.land.Dig(Form.Tunnel([new(-9, 1, 0), new(0, -5, 2), new(9, -6, 0)], 2.2f, 1).Rough(.3f)); w.land.Fill(new(4, 3, -8), 3, Gold); w.land.Dig(Form.Box(new(-6, 0, -7), new(5, 9, 5), Quaternion.CreateFromAxisAngle(Vector3.UnitY, .5f), .4f)); w.land.Soften(new(-9, 1, 0), 3);
        w.rock.Dig(w.rock.Position + new Vector3(5, 3, 0), 3); w.rock.Fill(w.rock.Position + new Vector3(-6, 0, 2), 2.5f, Gold); w.blocks.Fill(new(-4, 211.5f, -4), new(3, 205.5f, 2), null); w.blocks.Fill(new(-4, 214.5f, -4), new(3, 214.5f, 2), Block.Planks); w.blocks.Set(new(1.5f, 206.5f, 1.5f), Block.Lamp);
    }

    [Test] static void ASaveHoldsWhatWasDug()
    {
        var a = Make(); var untouched = Look(a); Check.That(a.land.Changes.Length == 0 && a.rock.Changes.Length == 0 && a.blocks.Changes.Length == 0, "Nothing to save before, and caves are not saved"); Dig(a); App.Simulate(.2f); var dug = Look(a);        Check.That(Apart(untouched, dug) > 60, "There is a difference");
        var (land, rock, blocks) = (a.land.Changes, a.rock.Changes, a.blocks.Changes); Check.That(land.Length < 40000 && rock.Length < 12000 && blocks.Length < 900, $"Saves are small: {land.Length}, {rock.Length} and {blocks.Length} bytes");
        var b = Make(); Check.That(Look(b) == untouched, "A new world is as it was"); b.land.Dig(new(10, 0, 10), 2); b.blocks.Set(new(8.5f, 211.5f, 8.5f), null); b.land.Changes = land; b.rock.Changes = rock; b.blocks.Changes = blocks; App.Simulate(Time.Step); Check.That(Physics.Ray(new(3.1f, -5, 2), -Vector3.UnitY, out var floor, 3) && floor.Distance < 1.6f, "and the next moment one can stand on the land"); Check.That(Physics.Ray(new(-1.5f, 213, 0), -Vector3.UnitY, out floor) && MathF.Abs(floor.Point.Y - 205) < .1f, $"and on the blocks ({floor.Point})"); App.Simulate(.3f);
        Check.That(Apart(Look(b), dug) < 4, $"The save brings all of it back, {Apart(Look(b), dug)} of {dug.Length} differ"); Check.That(Physics.Ray(new(3.1f, -5, 2), -Vector3.UnitY, out var hit, 3) && hit.Distance < 1.6f && Physics.Ray(new(0, -5, 2), -Vector3.UnitY, out _, 20) && Physics.Ray(new(-1.5f, 213, 0), -Vector3.UnitY, out hit) && MathF.Abs(hit.Point.Y - 205) < .1f, "and it is solid");
        // What the editor does when a game stops, and when somebody takes a step back
        var scene = World.Keep(); World.Clear(); World.Return(scene, true); World.StartPending(); App.Simulate(.2f); var c = (Terrain.Main!, World.All<Volume>().Single(), Blocks.Main!); Check.That(c.Item1 != b.land, "A new land"); Check.That(c.Item1.Solid(new(0, -5, 2)) == false && c.Item1.KindAt(new(4, 3, -8)).Name == "Gold", "that was dug as well"); Check.That(c.Item3.Changes.Length > 0 && !c.Item2.Solid(c.Item2.Position + new Vector3(5, 3, 0)), "and the others too");
    }
    [Test] static void GroundKnowsWhatItIs()
    {
        var w = Make(); w.land.Dig(new(0, 0, 0), 5); App.Simulate(.2f); Check.That(Physics.Ray(new(0, 4, 0), -Vector3.UnitY, out var hit) && Foley.Of(hit.Node, hit.Point) == Stuff.Stone, $"Deep down it is rock, not {Foley.Of(hit.Node, hit.Point)}");
        Check.That(Physics.Ray(new(20, 9, 20), -Vector3.UnitY, out hit) && Foley.Of(hit.Node, hit.Point) == Stuff.Grass, "on top is grass"); w.land.Fill(new(20, 2, 20), 3, Gold); App.Simulate(.2f); Check.That(Physics.Ray(new(20, 9, 20), -Vector3.UnitY, out hit) && Foley.Of(hit.Node, hit.Point) == Stuff.Metal, "and on gold it rings");
        Check.That(Physics.Ray(new(2, 219, 2), -Vector3.UnitY, out hit) && Foley.Of(hit.Node, hit.Point) == Stuff.Stone && Fx.DustOf(hit.Node, hit.Point) == Block.Stone.Color, "Blocks know it too");
        // People find their way through what was dug
        Nav.Clear(); w.land.Dig(Form.Box(new(-20, 0, 20), new(1.6f, 14, 24))); w.land.Fill(Form.Box(new(-20, -9, 20), new(3, 2, 26)), Earth.Rock); App.Simulate(.3f); var way = Nav.Path(new(-26, w.land.Height(-26, 20), 20), new(-14, w.land.Height(-14, 20), 20)); Check.That(way == null || way.Count == 0 || way.Max(p => MathF.Abs(p.Z - 20)) > 10, "Around the trench");
        w.land.Fill(Form.Box(new(-20, w.land.Height(-23, 20) - 1.5f, 20), new(9, 3, 3)), Earth.Rock); App.Simulate(.3f); way = Nav.Path(new(-26, w.land.Height(-26, 20), 20), new(-14, w.land.Height(-14, 20), 20)); Check.That(way is { Count: > 0 } && way.Max(p => MathF.Abs(p.Z - 20)) < 6, "and over the bridge");
    }
    [Test] static void ExplosionsBiteWhenTheyShould()
    {
        var w = Make(); float before = w.land.Height(10, 10); Explosive.Blast(new(10, before + .5f, 10)); App.Simulate(.2f); Check.Near(w.land.Height(10, 10), before, .01f, "Without a crater the land stays"); Explosive.Blast(new(10, before + .5f, 10), 5, 140, 16, null, 3); App.Simulate(.2f); Check.That(w.land.Height(10, 10) < before - 1.5f, "with one there is a hole");
        Explosive.Blast(new(0, 212, 0), crater: 3); Check.That(w.blocks.Top(0, 0) < 211, "in blocks too");
    }

    [Test] static void TheEditorDigsAndTakesItBack()
    {
        var w = Make(); Ara.Editor.History.Clear(); float before = w.land.Height(0, 0); foreach (var ground in new Component[] { w.land, w.rock, w.blocks })
        {
            var was = ground.Keep(); var untouched = Look(w); if (ground == w.land) w.land.Dig(new(0, before, 0), 3); else if (ground == w.rock) w.rock.Dig(w.rock.Position + new Vector3(6, 0, 0), 4); else w.blocks.Dig(Form.Ball(new(0, 211, 0), 3)); App.Simulate(.2f);
            var (now, dug) = (ground.Keep(), Look(w)); Check.That(dug != untouched, "something happened"); var find = Ara.Editor.History.Find(ground); Ara.Editor.History.Add("dig", () => ((Component)find()!).Return(was!), () => ((Component)find()!).Return(now!));
            Ara.Editor.History.Undo(); App.Simulate(.2f); Check.That(Look(w) == untouched, $"{ground.GetType().Name}: undo closes the hole"); Ara.Editor.History.Redo(); App.Simulate(.2f); Check.That(Look(w) == dug, "and redo opens it again");
        }
        Ara.Editor.History.Clear();
    }

    // ---- two whole games, in two processes, over a bad line
    public record struct Said(string What); public record struct Go;
    static bool Until(Func<bool> done, float seconds) { var clock = Stopwatch.StartNew(); while (!done()) { if (clock.Elapsed.TotalSeconds > seconds) return false; App.Simulate(Time.Step); } return true; }
    static void Quarrel((Terrain land, Volume rock, Blocks blocks) w, bool host)
    {
        // Both change the same places at the same time
        for (int i = 0; i < 6; ++i) { if (host == (i % 2 == 0)) w.land.Dig(new(3 + i * .7f, 0, 9), 2.2f); else w.land.Fill(new(3.4f + i * .7f, .5f, 9), 2, Gold); w.rock.Dig(w.rock.Position + new Vector3(host ? -5 : -4, i, i), 2); for (int k = 0; k < 9; ++k) w.blocks.Set(new(k % 3 - 5.5f, 211.5f, k / 3 + 4.5f), host ? i % 3 == 0 ? null : Block.Brick : i % 2 == 0 ? Block.Glass : Block.Sand); App.Simulate(.05f); }
    }
    [Test] static void GuestDigs()
    {
        if (Environment.GetEnvironmentVariable("ARA_DIG_PORT") is not { } port) return; // only runs inside the next test
        Net.Trouble = (.04f, .08f); var w = Make(); bool go = false; Net.Hear<Go>((_, _) => go = true); Net.Join("127.0.0.1:" + port); Check.That(Until(() => Net.On, 9), "joined"); Check.That(Until(() => w.land.Changes.Length > 0 && w.rock.Changes.Length > 0 && w.blocks.Changes.Length > 0, 9), "what was dug before has arrived"); Until(() => false, .3f); Net.Send(new Said(Look(w)), 0);
        Check.That(Until(() => go, 9), "go"); Quarrel(w, false); Until(() => false, 1.6f); Net.Send(new Said(Look(w)), 0); Until(() => !Net.On, 9);
    }
    [Test] static void EverybodyHasTheSameHoles()
    {
        var w = Make(); Dig(w); App.Simulate(.1f); var heard = new List<string>(); Net.Hear<Said>((m, from) => { if (from == 1) heard.Add(m.What); }); Net.Trouble = (.04f, .08f); Check.That(Net.Host(21000 + Environment.ProcessId % 4000), "hosting");
        var start = new ProcessStartInfo(Environment.ProcessPath!, ["--test", "KeptTests.GuestDigs"]) { RedirectStandardOutput = true }; start.Environment["ARA_DIG_PORT"] = Net.HostPort.ToString(); using var other = Process.Start(start)!; var output = other.StandardOutput.ReadToEndAsync();
        try
        {
            Check.That(Until(() => heard.Count == 1, 25), "a guest came and looked"); int apart = Apart(heard[0], Look(w)); Check.That(apart < 4, $"it sees the same holes, {apart} places differ");
            Net.Send(new Go()); Quarrel(w, true); Check.That(Until(() => heard.Count == 2, 9), "both dug"); apart = Apart(heard[1], Look(w)); Check.That(apart < 6, $"and still have the same ground, {apart} places differ");
        }
        finally { Net.Trouble = null; Net.Leave(); if (!other.WaitForExit(8000)) { other.Kill(); other.WaitForExit(); } if (other.ExitCode != 0) Log.Info("The guest said:\n" + output.Result); }
        Check.That(other.ExitCode == 0, "the guest is content too");
    }
}
