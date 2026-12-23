/// <summary>What a player did comes back as it was.</summary>
static class ReplayTests
{
    [Test] static unsafe void ARecordingGivesBackEveryFrame()
    {
        var file = Path.Combine(App.Root, ".ara", "last.play"); var dice = new Rng(7); var frames = new List<(float dt, Vector2 mouse, bool key, int pad)>();
        try
        {
            Recording.Begin(99, new() { Scene = "x.scene" });
            for (int i = 0; i < 500; ++i)
            {
                var s = new AraInput { mouse = new(dice.Range(0, 1920), 7), width = 640 }; bool key = dice.Value > .5f; s.keys[(int)Key.W] = (byte)(key ? 1 : 0); var pad = dice.Range(0, 99); s.pads[2].buttons = (uint)pad;
                frames.Add((dice.Range(.001f, .1f), s.mouse, key, pad)); Recording.Add(&s, frames[^1].dt);
            }
            Recording.End(); var o = new App.Options(); Check.That(Recording.Open("last", o) && o.Scene == "x.scene" && Recording.Seed == 99, "How the game was started");
            Check.Near((float)Recording.Left, frames.Sum(f => f.dt), .01f, "Its length");
            var real = new AraInput();
            foreach (var f in frames) { float dt = 0; var s = Recording.Next(&real, ref dt); Check.That(dt == f.dt && s->mouse == f.mouse && s->keys[(int)Key.W] != 0 == f.key && s->pads[2].buttons == f.pad && s->width == 640, "A frame is not as it was"); }
            float last = 5; Check.That(Recording.Next(&real, ref last) == &real && last == 5 && !Recording.On, "At its end the real input goes on");
        }
        finally { Recording.Stop(); File.Delete(file); App.Arguments.Clear(); }
    }
}
