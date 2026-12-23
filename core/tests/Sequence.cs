/// <summary>Things that happen step by step.</summary>
static class SequenceTests
{
    sealed class Actor : Component
    {
        public readonly List<string> Said = []; public bool Door, Closed; public Sequence? Both;
        void Say(string text) => Said.Add($"{text} {Time.Tick}");
        IEnumerable<Wait> Part() { Say("part"); yield return .1f; Say("done"); }
        IEnumerable<Wait> All()
        {
            try { Say("begin"); yield return .5; yield return .5f; Say("second"); yield return Wait.For(Part()); yield return Wait.Until(() => Door); Say("door"); var a = Begin(Part()); var b = Begin(Part()); yield return a; yield return b; Say("both"); float to = 0; yield return Wait.Tween(.2f, t => to = t); Say($"{to:0}"); yield return 9; Say("never"); }
            finally { Closed = true; }
        }
        public override void Start() => Both = Begin(All());
    }
    [Test] static void ItWaitsForWhatItSays()
    {
        var a = World.Spawn("A").Add<Actor>(); App.Simulate(1.3f); Check.That(string.Join(", ", a.Said.Select(s => s.Split(' ')[0])) == "begin, second, part, done", string.Join(", ", a.Said));
        long T(int i) => long.Parse(a.Said[i].Split(' ')[1]); Check.That(T(1) - T(0) == 60 && T(3) - T(2) == 6, $"a second and a tenth to the tick: {string.Join(", ", a.Said)}");
        a.Door = true; App.Simulate(1); Check.That(a.Said.Count == 11 && a.Said[^2].StartsWith("both") && a.Said[^1].StartsWith("1 "), string.Join(", ", a.Said));
        a.Enabled = false; App.Simulate(12); Check.That(a.Both!.Running, "It stands still while its component is off"); a.Node.Destroy(); App.Simulate(.1f); Check.That(!a.Both.Running && a.Closed && a.Said.Count == 11, "and ends with it");
    }
    [Test] static void ItCanBeStoppedAndHoldsNothingUp()
    {
        int n = 0; Sequence? self = null; IEnumerable<Wait> Count() { while (true) { ++n; if (n == 5) self!.Stop(); yield return Wait.Tick; } }
        self = World.Begin(Count()); App.Simulate(1); Check.That(n == 5 && !self.Running, $"It stopped itself at {n}");
    }
}
