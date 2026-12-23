using System.Numerics;
using Ara;

static class TerminalTests
{
    public enum Tool { Rope, Lamp, Ladder }
    static int coins; static string told = ""; [Command("Nothing hurts you", Cheat = true)] static bool Ghost;
    [Command("What you hold")] static Tool Held; [Command("How far you see")][Range(1, 9)] static float Sight = 2;
    [Command("Gives coins")] static string Pay(int count, string to = "you") { coins += count; return $"{count} for {to}"; }
    [Command("Tells everybody", Name = "tell")] static void Say(string who, string words) => told = $"{who}|{words}";
    [Command("Goes wrong")] static void Trip() => throw new InvalidOperationException("The rope is torn");
    public sealed class Lamp : Component { [Command("How bright lamps are")] public float Glow = 1; public int Seen; public override void Tick() { if (Input.Pressed(Key.W)) ++Seen; } }

    [Test] static void LinesRunAndAnswer()
    {
        coins = 0; Held = Tool.Rope; Sight = 2;
        Check.That(Terminal.Run("pay 3") == "3 for you" && Terminal.Run("PAY 4 \"Old Runar\"") == "4 for Old Runar" && coins == 7, $"{coins} coins");
        Terminal.Run("tell runar mind the stones"); Check.That(told == "runar|mind the stones", told); // what is left over belongs to the last text
        Check.That(Terminal.Run("held la").Contains("one of") && Held == Tool.Rope && Terminal.Run("held lam") == "held is lamp" && Held == Tool.Lamp, $"Holds {Held}");
        Check.That(Terminal.Run("sight") == "sight is 2. How far you see" && Terminal.Run("sight 50; sight") == "sight is 9. How far you see", $"Sees {Sight}");
        Check.That(Terminal.Run("glow 2").Contains("no Lamp"), "Without a lamp nothing can glow"); var a = World.Spawn<Lamp>(); var b = World.Spawn<Lamp>(); Terminal.Run("glow 2.5"); Check.That(a.Glow == 2.5f && b.Glow == 2.5f, $"Lamps glow {a.Glow}, {b.Glow}");
        Terminal.Run("set bloom .25; set weather.rain 1"); Check.That(World.Picture.Bloom == .25f && World.Weather.Rain == 1, $"Bloom is {World.Picture.Bloom}");
        foreach (var (line, answer) in new[] { ("pai 3", "Did you mean pay?"), ("pay", "pay <count> [to]"), ("pay many", "count is a whole number, not many"), ("trip", "The rope is torn"), ("set blom 1", "has blom") }) { var said = Terminal.Run(line); Check.That(said.Contains(answer), $"{line} says '{said}'"); }
    }

    [Test] static void CheatsSwitchOff()
    {
        Check.That(!Terminal.Cheated, "Nobody cheated yet"); Terminal.Run("ghost"); Terminal.Run("speed 3"); Check.That(Ghost && Terminal.Cheated && Time.Scale == 3, "Both cheats work");
        Terminal.Cheats = false; Check.That(!Ghost && Time.Scale == 1, "Without cheats everything is as it was"); Check.That(Terminal.Run("ghost on").Contains("cheats are off") && !Ghost, "They stay off");
    }

    [Test] static void TheLineIsCompleted()
    {
        string[] For(string line) => [.. Terminal.Complete(line).Select(c => c.line)];
        Check.That(For("gh").SequenceEqual(["ghost", "sight "]) && For("pa")[0] == "pay " && For("held l").SequenceEqual(["held lamp", "held ladder"]) && For("ghost o").SequenceEqual(["ghost on", "ghost off"]) && For("set bloo").Contains("set bloom"), string.Join(", ", For("held l").Concat(For("pa"))));
        World.Spawn("Old mill"); Check.That(For("go mil").SequenceEqual(["go \"Old mill\""]), string.Join(", ", For("go mil")));
    }

    [Test] static void AnOpenConsoleTakesTheKeys()
    {
        World.Camera(new(0, 1, -5), default); var lamp = World.Spawn<Lamp>(); coins = 0;
        Input.Script("W@.1,Backquote@.3,W@.5,Type=pay 2@.7,Enter@.9,Up@1.1,Enter@1.2,Backquote@1.4,W@1.6"); App.Simulate(1.3f, draw: true); Check.That(Terminal.Open && coins == 4 && lamp.Seen == 1, $"Open {Terminal.Open}, {coins} coins, the game saw W {lamp.Seen} times");
        App.Simulate(.6f, draw: true); Check.That(!Terminal.Open && lamp.Seen == 2, $"Closed again the game saw W {lamp.Seen} times");
    }

    [Test] static void SketchesStandForTheirTime()
    {
        World.Camera(new(0, 0, -5), default); int Lines() { int n = 0; Sketch.Flush((_, _, _, _) => ++n, (_, _, _) => ++n); return n; }
        App.Simulate(.1f); Sketch.Line(new(-1, 0, 0), new(1, 0, 0), seconds: .5f); Sketch.Text(default, "here", seconds: .2f); Sketch.Line(new(0, -1, 0), new(0, 1, 0)); Sketch.Line(new(0, 0, -20), new(0, 0, -30), seconds: .5f);
        int now = Lines(); App.Simulate(.1f); int soon = Lines(); App.Simulate(.2f); int later = Lines(); App.Simulate(.3f); int end = Lines(); Check.That((now, soon, later, end) == (3, 2, 1, 0), $"{now}, {soon}, {later}, {end} are visible"); // the one behind the eye never is
        Sketch.On = false; Sketch.Ball(default, 1); Check.That(Lines() == 0, "Switched off there is nothing"); Sketch.On = true;
    }
}
