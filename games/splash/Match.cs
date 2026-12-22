public enum Phase { Waiting, Ready, Fight, Over }

/// <summary>The rounds. The host decides, everyone else reads the same values.</summary>
public sealed class Match : Component
{
    public static Match Now = null!;
    public const int Seats = 6, Goal = 3;
    [Synced] public Phase Phase; [Synced] public int Round, Winner = -1; [Synced] public float Left = 1; [Synced] public int[] Stars = new int[8]; [Synced] public bool[] Down = [];
    /// <summary>The host wants to play too, instead of only watching the robots.</summary>
    public bool Playing; float next, bomb; int before; readonly Rng rng = new((ulong)Random.Shared.NextInt64()); Phase shown; float since;
    public override void Start()
    {
        Now = this;
        // A bomb takes the ground with it
        Hear<Burst>((b, _) => { if (Net.Decides && Phase == Phase.Fight) for (int i = 0; i < Down.Length; ++i) if ((Arena.Now.Columns[i].At - b.At).Flat().Length() < 1.9f) Down[i] = true; });
    }
    static IEnumerable<Robot> Robots => World.All<Robot>();
    public static Robot? Own => Robots.FirstOrDefault(r => r.Mine && !r.Bot);

    public override void Tick()
    {
        since += Time.Step; if (shown != Phase) { shown = Phase; since = 0; Tell(); }
        if (Own is { } me) { bool on = !Menu.Open; me.Get<Pilot>()!.Enabled = on; var view = me.Get<ThirdPerson>()!; view.Enabled = on && !me.Out; view.Camera.Enabled = view.Enabled; }
        if (!Net.Decides) return;
        if (Down.Length != Arena.Now.Columns.Count) Down = new bool[Arena.Now.Columns.Count]; Left -= Time.Step;
        switch (Phase)
        {
            case Phase.Waiting or Phase.Over when Left <= 0:
                if (Stars.Max() >= Goal) Stars = new int[8]; Seating(); Array.Clear(Down); foreach (var b in World.All<Bomb>().ToArray()) b.Node.Destroy(); ++Round; Phase = Phase.Ready; Left = 3; break;
            case Phase.Ready when Left <= 0: Phase = Phase.Fight; next = 5; bomb = 8; Left = 0; before = Robots.Count(); break;
            case Phase.Fight:
                if ((next += Time.Step * -1) <= 0) { next = Maths.Lerp(1.5f, .3f, Maths.Clamp01(-Left / 55)); Sink(); }
                if ((bomb -= Time.Step) <= 0) { bomb = rng.Range(4f, 7f); var firm = Enumerable.Range(0, Down.Length).Where(i => !Down[i]).ToArray(); if (firm.Length > 4) Net.Spawn("Bomb", Arena.Now.Columns[rng.Pick(firm)].At + Vector3.UnitY * 9); }
                var up = Robots.Where(r => !r.Out).ToArray(); if (-Left > 1 && up.Length <= 1) { Winner = up.Length == 1 ? up[0].Seat : -1; if (Winner >= 0) { Stars[Winner]++; } Phase = Phase.Over; Left = 4.5f; } break;
        }
    }
    /// <summary>One more column goes: from the outside in, a different one every time.</summary>
    void Sink()
    {
        int best = -1; float most = -1; for (int i = 0; i < Down.Length; ++i) if (!Down[i]) { float v = Arena.Now.Columns[i].Ring + rng.Range(0f, 1.8f); if (v > most) (most, best) = (v, i); }
        if (best >= 0 && Down.Count(d => !d) > 1) Down[best] = true;
    }
    /// <summary>A robot for everyone who is here, and machines for the empty places.</summary>
    void Seating()
    {
        var there = Robots.ToList(); foreach (var r in there.Where(r => !r.Bot && (Net.Who(r.Node.Get<Shared>()!.Owner) == null || r.Mine && !Playing)).ToArray()) { r.Node.Destroy(); there.Remove(r); }
        foreach (var p in Net.Peers) if ((!p.Me || Playing) && !there.Exists(r => !r.Bot && r.Node.Get<Shared>()!.Owner == p.Number)) Seat(there, p.Name, false, p.Number);
        int want = Math.Max(Seats, there.Count(r => !r.Bot)); while (there.Count > want && there.FindLast(r => r.Bot) is { } extra) { extra.Node.Destroy(); there.Remove(extra); }
        while (there.Count < want) Seat(there, names[(Round * 3 + there.Count) % names.Length], true, 0);
    }
    static readonly string[] names = ["Bolt", "Pixel", "Rusty", "Gizmo", "Sprocket", "Dot", "Widget", "Fuse", "Cog", "Nib", "Tock"];
    static void Seat(List<Robot> there, string name, bool bot, int owner)
    {
        int seat = 0; while (there.Exists(r => r.Seat == seat)) ++seat;
        there.Add(Net.Spawn("Robot", Robot.Place(seat), owner: owner, setup: n => { var r = n.Get<Robot>()!; (r.Seat, r.Name, r.Bot) = (seat, name, bot); }).Get<Robot>()!);
    }
    void Tell()
    {
        if (Phase == Phase.Fight) Sound.Play("engine/sounds/go", .6f); if (Phase == Phase.Over && Own is { } me) Sound.Play(Winner == me.Seat ? "engine/sounds/success" : "engine/sounds/coin", .5f);
    }
    public static Robot? At(int seat) => Robots.FirstOrDefault(r => r.Seat == seat);

    public override void Draw()
    {
        if (Menu.Open) return; float w = Ui.Width; var all = Robots.OrderBy(r => r.Seat).ToArray(); float wide = 190, x = w / 2 - all.Length * (wide + 10) / 2 + 5;
        foreach (var r in all)
        {
            var box = new Rect(x, 26, wide, 62); x += wide + 10; bool me = r == Own; using var fade = Ui.Fade(r.Out ? .45f : 1); Ui.Glass(box, me ? "#1b2a30d0" : "#10181ca8", 14); if (me) Ui.Outline(box, r.Color, 2, 14);
            Ui.Circle(new(box.X + 26, box.Y + 31), 11, r.Color); if (r.Out) Ui.Icon("x", Rect.Around(new(box.X + 26, box.Y + 31), 22, 22), 18, "#10181c"); Ui.Text(r.Name, box.X + 48, box.Y + 9, 21, font: Font.Strong);
            for (int i = 0; i < Goal; ++i) Ui.Icon("star", new(box.X + 47 + i * 20, box.Y + 35, 18, 18), 16, i < Stars[r.Seat] ? "#ffd23f" : "#ffffff30"); if (r.Hits > 0) Ui.Text($"×{r.Hits}", box.X + box.W - 14, box.Y + 33, 19, Color.Mix(Color.White, "#ff5a3c", Maths.Clamp01(r.Hits / 7f)), Align.Right, Font.Strong);
        }
        void Big(string text, Color color, string under = "") { float k = Maths.Clamp01(since * 5); using var f = Ui.Fade(k); Ui.Text(text, w / 2, 190 - 20 * (1 - k), 96, color, Align.Center, Font.DisplayBold, 2); if (under != "") Ui.Text(under, w / 2, 298, 28, align: Align.Center); }
        if (Phase == Phase.Ready) Big(MathF.Ceiling(MathF.Max(.01f, Left)).ToString(), Color.White, Round == 1 || Own == null ? "Stay on the stones. Shove the others off" : $"Round {Round}"); else if (Phase == Phase.Fight && since < .9f) Big("GO", "#ffd23f");
        else if (Phase == Phase.Over) { var r = At(Winner); bool all3 = r != null && Stars[Winner] >= Goal; Big(r == null ? "Nobody is left" : r == Own ? all3 ? "You win the game" : "You win the round" : $"{r.Name} wins the {(all3 ? "game" : "round")}", r?.Color ?? Color.White); }
        else if (Own is { Out: true }) Ui.Text("You are in the water. The next round is close", w / 2, Ui.Height - 120, 26, align: Align.Center); else if (Own == null) Ui.Text("You play from the next round on", w / 2, Ui.Height - 120, 26, align: Align.Center);
        if (Round <= 2 && Own is { Out: false }) { float y = Ui.Height - 76, px = w / 2 - 290; px += Hud.Prompt("Shove", "Shove", px, y, Align.Left) + 34; px += Hud.Prompt("Dash", "Dash", px, y, Align.Left) + 34; Hud.Prompt("Jump", "Jump", px, y, Align.Left); }
        if (Net.On && !Net.Decides && Net.Who(0) is { } host) Ui.Text($"{host.Ping * 1000:0} ms", w - 24, Ui.Height - 40, 18, Ui.Theme.Dim, Align.Right);
    }
}

/// <summary>The title: play against robots, open the game to others, or join one in the local network.</summary>
public sealed class Menu : Component
{
    public static bool Open { get; private set; } = true;
    public string Begin = ""; string address = "", name = "", trouble = ""; float shown = 1; PauseMenu pause = null!;
    sealed class Kept { public string Name = "Player"; public string Address = ""; }
    public override void Start()
    {
        Open = true; Input.Bind("Shove", Pad.X, Key.Mouse1, Key.J); Input.Bind("Dash", Pad.B, Key.LeftShift, Key.K); var kept = Save.Read<Kept>("player") ?? new(); (name, address) = (kept.Name, kept.Address); Net.Name = name;
        World.Spawn("Overview").Add<Camera>(c => c.Fov = 50).Node.Add<Orbit>(o => { o.Focus = new(0, 1.4f, 0); o.Distance = 21; o.Zoom = new(12, 40); o.Pitch = 21; o.Drift = 3; });
        pause = Node.Add<PauseMenu>(p => { p.Title = "Splash"; p.Restart = null; p.Entries.Add(("Leave the game", () => { Net.Leave(); Show(); })); });
        Net.Began += Enter; Net.Ended += why => { trouble = why; if (!Open) Show(); };
        Theme.Play("wait", 2);
        if (Begin == "play") Alone(); else if (Begin == "host") Net.Host(); else if (Begin.StartsWith("join")) Net.Join(Begin.Contains('=') ? Begin[(Begin.IndexOf('=') + 1)..] : "127.0.0.1");
    }
    void Enter() { Open = false; trouble = ""; Match.Now.Playing = true; if (Net.Decides) { Match.Now.Stars = new int[8]; Match.Now.Phase = Phase.Waiting; Match.Now.Left = .1f; } App.MouseLook = true; }
    void Alone() => Enter();
    void Show() { Open = true; Match.Now.Playing = false; App.MouseLook = false; Match.Now.Phase = Phase.Waiting; Match.Now.Left = .1f; }
    void Remember() { Net.Name = name; Save.Write("player", new Kept { Name = name, Address = address }); }
    static readonly Song Theme = new(100) { Gain = .6f, ["wait"] = ["quest_harp", "quest_pads"], ["fight"] = ["quest_harp", "quest_drums", "quest_bass", "quest_strings"] };
    public override void Frame() { Theme.Go(Match.Now.Phase is Phase.Fight or Phase.Ready && !Open ? "fight" : "wait"); pause.Allowed = !Open; if (Open && App.MouseLook) App.MouseLook = false; }

    public override void Draw()
    {
        shown = Maths.Damp(shown, Open ? 1 : 0, 10, App.FrameStep); if (shown < .01f) return; using var fade = Ui.Fade(shown); float h = Ui.Height;
        Ui.Box(new(0, 0, 500, h), "#05232ae0"); Ui.Shade(new(500, 0, 560, h), "#05232ae0", "#05232a00"); float x = 110 - 40 * (1 - shown), y = 120;
        Ui.Text("SPLASH", x - 4, y, 168, "#fff6e8", font: Font.DisplayBold, spacing: 2); Ui.Text("Robots. A platform. A lot of sea.", x, y + 188, 28, "#cfe8e6"); var list = new Rect(x, y + 258, 470, h - y - 312);
        if (Ui.Field(list.CutTop(54, 14), "Your name", ref name, "Player")) Remember();
        if (Ui.Button(list.CutTop(62, 12), "Play against robots", strong: true, icon: "play") && Open) Alone();
        if (Ui.Button(list.CutTop(56, 26), "Open a game for others", icon: "radio") && Open && !Net.Host()) trouble = "The network says no";
        Ui.Text("Games nearby", list.CutTop(28, 8), 20, Ui.Theme.Dim); var near = Net.Nearby.Take(4).ToArray();
        foreach (var g in near) { var row = list.CutTop(56, 8); if (Ui.Button(row, $"{g.Name}'s game", icon: "gamepad-2", enabled: g.Players < g.Room) && Open) Net.Join(g.Address, g.Port); Ui.Text($"{g.Players} of {g.Room}", row.X + row.W - 18, row.Y + 16, 20, Ui.Theme.Dim, Align.Right); }
        if (near.Length == 0) Ui.Text("None yet. Yours shows up here for others", list.CutTop(40, 8), 19, Ui.Theme.Faint);
        list.CutTop(8); var line = list.CutTop(54, 12); if (Ui.Button(line.CutRight(130, 10), "Join", enabled: address != "") && Open) { Remember(); Net.Join(address); } if (Ui.Field(line, "Address", ref address, "192.168.1.20")) Remember();
        if (Net.Joining || trouble != "") Ui.Text(Net.Joining ? "Looking for the game…" : trouble, list.CutTop(34), 22, Net.Joining ? Ui.Theme.Text : Ui.Theme.Danger);
        if (Ui.Button(new(x, h - 96, 150, 50), "Quit", icon: "log-out")) App.Quit();
    }
}
