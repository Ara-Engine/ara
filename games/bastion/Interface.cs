/// <summary>Everything flat: the start menu, the bar with gold, lives and waves, the tower buttons and the end screens.</summary>
sealed class Interface : Component
{
    static readonly Color Ink = "#f4ead2", Dim = "#b9ae94", Panel = "#14100cd0", Gold = "#f0c050", Red = "#e8584a";
    Match match = null!; Player player = null!;

    public override void Start()
    {
        match = Get<Match>()!; player = Get<Player>()!;
        var t = Ui.Theme; t.Accent = Gold; t.OnAccent = "#20160a"; t.Text = Ink; t.Fill = "#3a2f22e0"; t.Hover = "#55442e"; t.Radius = 10;
    }

    public override void Draw()
    {
        player.Covered.Clear();
        Ui.Navigation = match.Phase != Phase.Playing;
        switch (match.Phase)
        {
            case Phase.Menu: Title(); break;
            case Phase.Playing: Bars(); Playing(); break;
            default: Bars(); Over(); break;
        }
    }

    Rect Covered(Rect r, Color? tint = null)
    {
        player.Covered.Add(r);
        Ui.Glass(r, tint ?? Panel, 14);
        Ui.Outline(r, "#f0c05050", 1.5f, 14);
        return r;
    }

    bool settings;

    void Title()
    {
        var r = new Rect(120, 150, 560, 780);
        var inside = Covered(r).Shrink(46);
        Ui.Text("BASTION", inside.CutTop(120), 130, Gold, Align.Center, Font.DisplayBold, 8);
        Ui.Text("Hold the road. Eight waves.", inside.CutTop(40, gap: 40), 28, Dim, Align.Center);
        if (Ui.Button(inside.CutTop(78, gap: 16), "Play", strong: true, icon: "swords")) match.Begin();
        if (Ui.Button(inside.CutTop(64, gap: 16), "Settings", icon: "settings")) settings = !settings;
        if (Ui.Button(inside.CutTop(64, gap: 36), "Quit", icon: "log-out")) App.Quit();
        if (settings) Settings.Draw(Covered(new Rect(710, 150, 720, 780)).Shrink(40));
        Ui.Text("Best result", inside.CutTop(30), 22, Dim, Align.Center);
        var best = match.Best.Score == 0 ? "No battle yet" : $"{match.Best.Score} points · {(match.Best.Won ? "held the keep" : $"fell in wave {match.Best.Wave}")}";
        Ui.Text(best, inside.CutTop(46, gap: 24), 32, Ink, Align.Center, Font.Bold);
        Ui.Paragraph("WASD pan · wheel zoom · Q E turn\n1 2 3 build · click a tower to upgrade or sell\nSpace next wave · F faster · Esc pause", inside, 21, Dim, Align.Center, leading: 1.6f);
    }

    void Stat(ref Rect bar, string icon, string value, string label, Color color, float width = 190)
    {
        var r = bar.CutLeft(width);
        Ui.Icon(icon, r.CutLeft(62), 36, color);
        Ui.Text(value, new Rect(r.X, r.Y + 4, r.W, 46), 46, Ink, font: Font.DisplayBold);
        Ui.Text(label, new Rect(r.X, r.Y + 48, r.W, 22), 18, Dim);
    }

    void Bars()
    {
        var bar = Covered(new Rect(24, 20, 600, 96)).Shrink(16, 10);
        Stat(ref bar, "coins", match.Gold.ToString(), "gold", Gold, 200);
        Stat(ref bar, "heart", match.Lives.ToString(), "lives", Red, 165);
        Stat(ref bar, "flag", $"{match.Wave} / {Match.Waves.Length}", "wave", Ink, 190);
    }

    void Playing()
    {
        // Life bars over the hurt.
        foreach (var e in match.Attackers)
            if (e.Life.Share < .999f || e.Breed == Breed.Ogre) Hud.Life(e.Crown, e.Life.Share, e.Breed == Breed.Ogre ? 130 : e.Breed == Breed.Knight ? 50 : 36, e.Slowed ? "#6cc8ff" : default(Color?));

        var info = Covered(new Rect(MathF.Max(644, Ui.Width / 2 - 260), 20, 520, 96)).Shrink(12);
        var fast = info.CutRight(96, gap: 12);
        if (Ui.Button(fast, Time.Scale > 1 ? "2.5×##speed" : "1×##speed", icon: "fast-forward")) Time.Scale = Time.Scale > 1 ? 1 : 2.5f;
        string call = match.CanCall ? (match.Wave == 0 ? $"Start  ({match.Countdown:0})" : $"Next wave  +{(int)match.Countdown}")
            : match.Wave >= Match.Waves.Length && match.Coming == 0 ? $"Last stand: {match.Attackers.Count} left" : $"{match.Attackers.Count} on the road, {match.Coming} coming";
        if (Ui.Button(info, call + "##call", strong: match.CanCall, icon: "swords", enabled: match.CanCall)) match.CallWave();

        var cards = new Rect(Ui.Width / 2 - 570, Ui.Height - 156, 1140, 136);
        foreach (var type in TowerType.All)
        {
            var card = cards.CutLeft(364, gap: 24);
            player.Covered.Add(card);
            int cost = type.Ranks[0].Cost;
            bool chosen = player.Placing == type.Kind, afford = match.Gold >= cost;
            var act = Ui.Press(Ui.Id(type.Name), card);
            Ui.Glass(card, chosen ? "#3a2c14f0" : Panel, 14);
            Ui.Outline(card, chosen ? type.Color : act.Hover ? "#f0c050a0" : "#f0c05040", chosen ? 4 : 1.5f, 14);
            var inner = card.Shrink(16, 12);
            var left = inner.CutLeft(64);
            Ui.Icon(type.Icon, new Rect(left.X, left.Y, 56, 70), 46, type.Color);
            Ui.Text($"[{(int)type.Kind + 1}]", new Rect(left.X, left.Bottom - 30, 56, 26), 20, Dim, Align.Center);
            Ui.Text(type.Name, inner.CutTop(36), 30, Ink, font: Font.Bold);
            Ui.Text(type.Blurb, inner.CutTop(30), 18, Dim);
            Ui.Icon("coins", inner.CutLeft(30), 24, Gold);
            Ui.Text(cost.ToString(), inner, 34, afford ? Gold : Red, font: Font.DisplayBold);
            if (act.Clicked) player.Choose(type.Kind);
        }

        if (player.Picked is { Alive: true } tower) Details(tower);
        if (player.Problem != null)
            Ui.Text(player.Problem, Ui.Mouse.X + 28, Ui.Mouse.Y + 12, 28, "#ffb0a0", font: Font.Bold);
        if (match.Wave == 0 && player.Placing == null && player.Picked == null)
            Ui.Text("Pick a tower below and place it beside the road", new Rect(0, Ui.Height - 214, Ui.Width, 40), 28, Ink, Align.Center, Font.Bold);
    }

    void Details(Tower tower)
    {
        var p = Camera.ToScreen(tower.Position + Vector3.UnitY * 3);
        float x = Math.Clamp(p.X + 70, 20, Ui.Width - 400), y = Math.Clamp(p.Y - 130, 130, Ui.Height - 480);
        var inside = Covered(new Rect(x, y, 380, 292), "#14100cee").Shrink(18);
        Ui.Text(tower.Type.Name, inside.CutTop(36), 30, tower.Type.Color, font: Font.Bold);
        Ui.Text($"Level {tower.Level + 1} of {tower.Type.Ranks.Length}", inside.CutTop(26), 20, Dim);
        Ui.Text($"Damage {tower.Rank.Damage:0} every {tower.Rank.Reload:0.0#} s · range {tower.Rank.Range:0.#} m", inside.CutTop(30), 20, Ink);
        var next = tower.Best ? null : tower.Type.Ranks[tower.Level + 1];
        Ui.Text(next == null ? "" : $"Next: {next.Damage:0} every {next.Reload:0.0#} s · {next.Range:0.#} m", inside.CutTop(30, gap: 12), 18, Dim);
        var up = inside.CutTop(58, gap: 10);
        if (next == null) Ui.Button(up, "Fully built##up", icon: "star", enabled: false);
        else if (Ui.Button(up, $"Upgrade  {next.Cost}  [U]##up", strong: true, icon: "arrow-up", enabled: match.Gold >= next.Cost)) match.Upgrade(tower);
        if (Ui.Button(inside.CutTop(52), $"Sell  +{tower.SellPrice}  [X]##sell", icon: "coins")) { match.Sell(tower); player.Picked = null; }
    }

    void Over()
    {
        using var fade = Ui.Fade(Maths.Clamp01((match.Since - .4f) * 1.5f));
        Ui.Box(Ui.Screen, "#00000060");
        var inside = Covered(Ui.Screen.Middle(660, 600), "#14100cee").Shrink(48);
        bool won = match.Phase == Phase.Won;
        Ui.Icon(won ? "trophy" : "skull", inside.CutTop(100), 86, won ? Gold : Red);
        Ui.Text(won ? "THE KEEP HOLDS" : "THE KEEP HAS FALLEN", inside.CutTop(90, gap: 10), 62, won ? Gold : Red, Align.Center, Font.DisplayBold, 3);
        Ui.Text(won ? $"{match.Lives} lives left · {match.Kills} fell" : $"In wave {match.Wave} of {Match.Waves.Length} · {match.Kills} fell", inside.CutTop(40), 28, Ink, Align.Center);
        Ui.Text($"{match.Score} points", inside.CutTop(60), 46, Ink, Align.Center, Font.DisplayBold);
        Ui.Text(match.NewBest ? "A new best" : $"Best {match.Best.Score}", inside.CutTop(40, gap: 24), 24, match.NewBest ? Gold : Dim, Align.Center);
        if (Ui.Button(inside.CutTop(72, gap: 14), "Again", strong: true, icon: "rotate-ccw")) match.Begin();
        if (Ui.Button(inside.CutTop(60), "Main menu", icon: "house")) match.ShowMenu();
    }
}
