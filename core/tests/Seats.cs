/// <summary>Several people at one screen.</summary>
static class SeatTests
{
    /// <summary>Goes where its player wants, and writes down what it saw.</summary>
    sealed class Walker : Component
    {
        public Vector2 Wish; public int Jumps, Later; public Vector3 Seen; public float Wide;
        public override void Tick() { Wish = Input.Move; if (!Input.Pressed("Jump")) return; ++Jumps; World.Spawn("Made"); World.After(.1f, () => Later = Seats.Now); }
        public override void Draw() { Seen = Camera.ToScreen(Position); Wide = Ui.Width; }
    }
    static Walker[] Make(int count)
    {
        Seats.Count = count; var all = new Walker[count];
        for (int i = 0; i < count; ++i) { var n = World.Spawn("Player", new(i * 50, 0, 0)); n.Seat = i + 1; all[i] = n.Add<Walker>(); n.Spawn("Eye", new(0, 0, -5)).Add<Camera>(); }
        return all;
    }

    [Test] static void EveryoneHasTheirOwnControls()
    {
        var p = Make(2); Input.Script("W@0-1,1:LX=1@0-1,2:LX=-1@0-1,2:PadA@.3"); App.Simulate(.6f, draw: true);
        Check.That(p[0].Wish.X > .5f && p[1].Wish.X < -.5f, $"With two gamepads the first goes right and the second left: {p[0].Wish} and {p[1].Wish}");
        Check.That(p[0].Jumps == 0 && p[1].Jumps == 1, $"Only the second jumped: {p[0].Jumps} and {p[1].Jumps}");
        Check.That(World.Find("Made")?.Seat == 2 && p[1].Later == 2, "What a player's code makes and does later is that player's"); Check.That(Seats.Now == 0, "Nobody's code runs in between");
    }
    [Test] static void TwoShareAKeyboard()
    {
        var p = Make(2); Input.Script("W@0-1,Left@0-1,Space@.2,RightCtrl@.3,RightCtrl@.5"); App.Simulate(.7f);
        Check.That(p[0].Wish is { X: 0, Y: > .5f } && p[1].Wish is { X: < -.5f, Y: 0 }, $"W is for the one and the arrows for the other: {p[0].Wish} and {p[1].Wish}");
        Check.That(p[0].Jumps == 1 && p[1].Jumps == 2, $"Each has a key to jump: {p[0].Jumps} and {p[1].Jumps}");
    }
    [Test] static void EveryoneLooksAtTheirOwnPart()
    {
        var p = Make(4); App.Simulate(.1f, draw: true); Check.That(Seats.Divided, "The window is divided");
        foreach (var w in p) { Check.Near(w.Seen.X, w.Wide / 2, 2, $"Player {w.Node.Seat} in the middle of their part"); Check.Near(w.Seen.Z, 5, .1f, "It is five metres ahead"); }
        World.Spawn("Menu", new(0, 0, -9)).Add<Camera>(c => c.Priority = 5); App.Simulate(.1f, draw: true); Check.That(!Seats.Divided, "A picture for all takes the whole window");
    }
    [Test] static void SeatsAreInherited()
    {
        var a = World.Spawn("A"); var b = a.Spawn("B"); var c = b.Spawn("C"); b.Seat = 3; a.Seat = 2; Check.That((a.Seat, b.Seat, c.Seat) == (2, 3, 3), "What is below follows, unless it has its own"); a.Destroy();
        Seats.Count = 3; var kept = World.Spawn("Kept"); kept.Seat = 3; kept.Spawn("Hand"); var text = World.Capture(); World.Clear(); World.Restore(text, false, "test");
        Check.That(World.Find("Kept")?.Seat == 3 && World.Find("Hand")?.Seat == 3, "A scene keeps it");
    }
}
