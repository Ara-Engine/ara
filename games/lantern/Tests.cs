/// <summary>Run with `ara test games/lantern`. They play with the keys, as somebody at home would.</summary>
static partial class LanternTests
{
    static string keys = ""; static Keeper K => Keeper.Now; static Vector2 At => new(K.Position.X, K.Position.Y);
    static void Hold(string want) { if (want == keys) return; keys = want; Input.Script(want == "" ? "" : string.Join(',', want.Split('+').Select(k => k + "@0-600"))); }
    static void Wait(float seconds) { Hold(""); App.Simulate(seconds); }
    /// <summary>Walk to x. At every place in jumps it presses Space for so many seconds, and it uses the flare when something dark is close.</summary>
    static void Go(float x, float within, params (float at, float hold)[] jumps)
    {
        int way = MathF.Sign(x - At.X), next = 0; float held = 0; string walk = way > 0 ? "D" : "A";
        for (float t = 0; t < within; t += Time.Step)
        {
            if ((x - At.X) * way <= 0 && K.Free) { Hold(""); return; }
            if (next < jumps.Length && (At.X - jumps[next].at) * way >= 0 && K.Walk.Grounded) held = jumps[next++].hold; held -= Time.Step;
            bool dark = World.All<Shade>().Any(s => !s.Dead && Vector2.Distance(At, new(s.Position.X, s.Position.Y)) < 3) || World.All<Moth>().Any(m => !m.Dead && Vector2.Distance(K.Middle, new(m.Position.X, m.Position.Y)) < 3);
            Hold(walk + (held > 0 ? "+Space" : "") + (dark && Time.Tick % 26 < 4 ? "+J" : "")); App.Simulate(Time.Step);
        }
        Hold(""); throw new Check.Failed($"The keeper does not get to {x} within {within} s but is at {At} with {K.Flames} flames");
    }
    /// <summary>Fall through ledges until y.</summary>
    static void Down(float y, float within = 6) { for (float t = 0; t < within && At.Y > y; t += .2f) { Hold("S+Space"); App.Simulate(.1f); Hold("S"); App.Simulate(.1f); } Hold(""); App.Simulate(.4f); Check.That(At.Y <= y, $"It gets down to {y}, not {At}"); }
    /// <summary>Wait at the edge for a platform to come near, and jump onto it.</summary>
    static void Board(Shuttle lift, float near, string way, float hold = .25f)
    {
        var from = K.Walk.Ground?.Get<Shuttle>();
        for (float t = 0; t < 20 && !(MathF.Abs(lift.Position.X - At.X) < near && MathF.Abs(lift.Position.Y - At.Y) < 1.6f); t += Time.Step)
        {
            bool edge = from == null || (At.X - from.Position.X) * (way == "D" ? 1 : -1) > 1.2f, dark = World.All<Moth>().Any(m => !m.Dead && Vector2.Distance(K.Middle, new(m.Position.X, m.Position.Y)) < 3);
            Hold(!edge ? way : dark && Time.Tick % 26 < 4 ? "J" : ""); App.Simulate(Time.Step);
        }
        Hold(way + "+Space"); App.Simulate(hold); for (float t = 0; t < 2 && K.Walk.Ground != lift.Node; t += Time.Step) { float d = lift.Position.X - At.X; Hold(d > .3f ? "D" : d < -.3f ? "A" : ""); App.Simulate(Time.Step); } Hold(""); Check.That(K.Walk.Ground == lift.Node, $"It stands on the platform, not at {At}");
    }
    /// <summary>Up between two walls until it stands on the way out at height y, to the right.</summary>
    static void Climb(float y, float within = 20)
    {
        for (float t = 0; t < within && !(At.Y >= y && K.Walk.Grounded); t += Time.Step) { int wall = K.Walk.Wall; Hold(At.Y >= y - .1f && K.Walk.Facing > 0 ? "D" : At.X < 160.6f ? "D" + (At.X > 160 ? "+Space" : Time.Tick % 26 < 4 ? "+J" : "") : wall != 0 ? (wall > 0 ? "D" : "A") + (Time.Tick % 2 == 0 ? "+Space" : "") : K.Walk.Facing > 0 ? "D+Space" : "A+Space"); App.Simulate(Time.Step); }
        Hold(""); Check.That(At.Y >= y, $"It climbs up to {y}, not {At}");
    }
    static void Start(Vector2? at = null) { Save.Delete("lantern"); keys = ""; Input.Script(""); Lantern.Make(); App.Simulate(1.5f); Hold("Space"); App.Simulate(.1f); Wait(.6f); Check.That(Story.Now.Running, "Space begins the game"); if (at is { } there) { K.Put(there); App.Simulate(.1f); } }

    [Test] static void TheWoodCanBeWalked()
    {
        Start(); Go(31, 8); Go(46, 6, (32.2f, .4f)); Check.That(World.All<Post>().First(p => p.Position.X < 45).Lit, "The first post burns"); Go(55, 6, (46.1f, .3f)); Go(72, 12, (55.2f, .4f), (61.2f, .4f), (66.2f, .3f)); Go(98.5f, 9); Down(-19);
        Check.That(At.Y < -18 && K.Flames == Keeper.Most, $"Down in the halls with all flames, {At} with {K.Flames}");
    }
    [Test] static void TheHallsCanBeCrossed()
    {
        Start(new(101, -20)); Go(107.2f, 8); var lifts = World.All<Shuttle>().OrderBy(l => l.Position.X).ToArray(); Board(lifts[0], 3.2f, "D"); for (int i = 0; i < 400 && lifts[0].Position.X < 116.3f; ++i) App.Simulate(Time.Step); Go(135.8f, 9, (117, .2f)); Check.That(Story.Now.Kept.Post >= 0, "The post before the big hall burns");
        Board(lifts[1], 5, "D"); for (int i = 0; i < 600 && lifts[1].Position.Y < -17.8f; ++i) App.Simulate(Time.Step); Board(lifts[2], 4.2f, "D", .3f); for (int i = 0; i < 600 && lifts[2].Position.X < 150; ++i) App.Simulate(Time.Step); Go(157.6f, 5, (150.4f, .35f)); App.Simulate(2);
        Check.That(K.Claws, "The stone gives the claws"); Go(163, 4); Climb(8); Go(167.5f, 4); Check.That(At.Y > 7.9f, $"It is in the alcove with the post, {At}");
    }
    [Test] static void TheHeightsNeedClawsAndWings()
    {
        Start(new(167.5f, 8)); K.Claws = true; Go(165.5f, 4); Climb(24); Go(177.6f, 5); Check.That(K.Walk.Grounded && !K.Wings, $"Out in the open, {At}");
        Go(195, 12, (177.6f, .2f), (181.6f, .2f), (185.6f, .2f), (189.4f, .2f)); App.Simulate(2); Check.That(K.Wings, $"The stone gives the wings, {At}");
        Go(198.9f, 4); Hold("D+Space"); App.Simulate(.36f); Hold("D+W+LeftShift"); App.Simulate(.25f); Go(210, 3); Check.That(At.Y > 26.9f && Story.Now.Kept.Post >= 0, $"Over the gap with a dash, {At}");
        Go(213.4f, 5); Hold("D"); App.Simulate(.6f); Go(219.5f, 3); App.Simulate(.4f); Check.That(At.Y > 33.9f, $"The mushrooms throw it up, {At}"); Go(221.9f, 3); Hold("D+Space"); App.Simulate(.36f); Hold("D+W+LeftShift"); App.Simulate(.25f); Go(231.5f, 3); Check.That(At.Y > 33.9f, $"Before the great lamp, {At}");
    }
    [Test] static void GloomFallsAndTheLampBurns()
    {
        Start(new(233, 34)); K.Claws = K.Wings = true; Go(240, 4); App.Simulate(3.4f); var g = Gloom.Now; Check.That(g.Awake && Gate.Now.Position.Y < 35, "Gloom is awake and the bars are down"); var bowls = World.All<Brazier>().Where(b => b.Position.X > 236).OrderBy(b => b.Position.X).ToArray(); int hurt = 0, falls = 0;
        for (int round = 0; round < 3; ++round)
        {
            double began = Time.Now; bool back = false; while (!g.Down && Time.Now - began < 90) { if ((back ? bowls.LastOrDefault(b => !b.Lit) : bowls.FirstOrDefault(b => !b.Lit)) is { } b) { Light(b); if (b == bowls[2]) back = true; if (b == bowls[0]) back = false; } else App.Simulate(.1f); }
            Log.Info($"round {round} took {Time.Now - began:0.0} s"); Check.That(g.Down, $"With three fires it falls, round {round}"); K.Flames = 3; To(g.Position.X, 34, 6); Hold("J"); App.Simulate(.3f); Wait(.2f); Check.That(g.Wounds == round + 1, $"The flare hurts it, {g.Wounds} in round {round}"); App.Simulate(2);
        }
        Check.That(g.Over, "It burns"); App.Simulate(6); Check.That(World.All<GreatLamp>().First().Lit, "The great lamp is lit"); App.Simulate(7); Hold("Space"); App.Simulate(.1f); Check.That(Save.Read<Kept>("lantern").Best > 0, "The best time is kept");
        void Light(Brazier b)
        {
            for (int tries = 0; tries < 12 && !b.Lit; ++tries) { K.Flames = 3; To(b.Position.X, b.Position.Y, 5); Hold("J"); App.Simulate(.25f); Wait(.2f); } Check.That(b.Lit, $"The fire at {b.Position.X} burns, the keeper is at {At}");
        }
        // Up over the planks at the side, or along the ground
        void To(float x, float y, float within)
        {
            for (float t = 0; t < within; t += Time.Step)
            {
                K.Flames = 3; if (MathF.Abs(At.X - x) < .8f && MathF.Abs(At.Y - y) < 1.5f && K.Walk.Grounded) break; float goal = x; bool up = y > 38;
                if (up && At.Y < 37.5f) goal = At.X < 249.5f ? 243 : 256; bool jump = up && K.Walk.Grounded && MathF.Abs(At.X - goal) < 1.4f || up && At.Y > 37.5f && K.Walk.Grounded && MathF.Abs(At.X - x) is < 5.6f and > 2.4f; if (jump) held = .36f; held -= Time.Step;
                float d = goal - At.X; Hold((d > .25f ? "D" : d < -.25f ? "A" : "S") + (held > 0 ? "+Space" : "")); App.Simulate(Time.Step);
            }
            Hold("");
        }
    }
    static float held;
}
