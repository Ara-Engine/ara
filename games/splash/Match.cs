public enum Phase { Waiting, Ready, Fight, Over }

/// <summary>So many people play at the machine that says this.</summary>
public record struct Sitting(int People);

/// <summary>The rounds. The host decides, everyone else reads the same values.</summary>
public sealed class Match : Component
{
    public static Match Now = null!;
    public const int Places = 6, Most = 8, Goal = 3;
    [Synced] public Phase Phase; [Synced] public int Round, Winner = -1; [Synced] public float Left = 1; [Synced] public int[] Stars = new int[8]; [Synced] public bool[] Down = [];
    /// <summary>The host wants to play too, instead of only watching the robots.</summary>
    public bool Playing; float next, bomb; int before; readonly int[] sitting = [.. Enumerable.Repeat(1, 256)]; readonly Rng rng = new(Rng.Game.Next()); Phase shown; float since;
    public override void Start()
    {
        Now = this;
        Hear<Sitting>((m, from) => sitting[from] = Math.Clamp(m.People, 1, Seats.Most));
        // A bomb takes the ground with it
        Hear<Burst>((b, _) => { if (Net.Decides && Phase == Phase.Fight) for (int i = 0; i < Down.Length; ++i) if ((Arena.Now.Columns[i].At - b.At).Flat().Length() < 1.9f) Down[i] = true; });
    }
    static IEnumerable<Robot> Robots => World.All<Robot>();
    /// <summary>The robots of the people at this machine.</summary>
    static IEnumerable<Robot> Ours => Robots.Where(r => r.Mine && !r.Bot);
    /// <summary>The robot of one of them, or of the only one.</summary>
    public static Robot? Own(int seat) => Ours.FirstOrDefault(r => r.Player == Math.Max(1, seat));

    public override void Tick()
    {
        since += Time.Step; if (shown != Phase) { shown = Phase; since = 0; Tell(); }
        foreach (var me in Ours) { bool on = !Menu.Open; me.Get<Pilot>()!.Enabled = on; var view = me.Get<ThirdPerson>()!; view.Enabled = on && !me.Out; view.Camera.Enabled = view.Enabled; }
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
                var up = Robots.Where(r => !r.Out).ToArray(); if (-Left > 1 && up.Length <= 1) { Winner = up.Length == 1 ? up[0].Place : -1; if (Winner >= 0) { Stars[Winner]++; } Phase = Phase.Over; Left = 4.5f; } break;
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
        foreach (var p in Net.Peers) if (!p.Me || Playing)
                for (int k = 1; k <= sitting[p.Number]; ++k) if (there.Count(r => !r.Bot) < Most && !there.Exists(r => !r.Bot && r.Player == k && r.Node.Get<Shared>()!.Owner == p.Number))
                    {
                        if (there.Count >= Places && there.FindLast(r => r.Bot) is { } makesRoom) { makesRoom.Node.Destroy(); there.Remove(makesRoom); }
                        Enter(there, k == 1 ? p.Name : $"{p.Name} {k}", k, p.Number);
                    }
        while (there.Count < Places) Enter(there, names[(Round * 3 + there.Count) % names.Length], 0, 0);
    }
    static readonly string[] names = ["Bolt", "Pixel", "Rusty", "Gizmo", "Sprocket", "Dot", "Widget", "Fuse", "Cog", "Nib", "Tock"];
    static void Enter(List<Robot> there, string name, int player, int owner)
    {
        int place = 0; while (there.Exists(r => r.Place == place)) ++place;
        there.Add(Net.Spawn("Robot", Robot.Spot(place), owner: owner, setup: n => { var r = n.Get<Robot>()!; (r.Place, r.Name, r.Player) = (place, name, player); }).Get<Robot>()!);
    }
    void Tell()
    {
        if (Phase == Phase.Fight) Sound.Play("engine/sounds/go", .6f); if (Phase == Phase.Over && Ours.Any()) Sound.Play(Ours.Any(r => r.Place == Winner) ? "engine/sounds/success" : "engine/sounds/coin", .5f);
    }
    public static Robot? At(int place) => Robots.FirstOrDefault(r => r.Place == place);

    public override void Draw()
    {
        if (Menu.Open) return; float w = Ui.Width; var all = Robots.OrderBy(r => r.Place).ToArray(); float wide = 190, x = w / 2 - all.Length * (wide + 10) / 2 + 5;
        foreach (var r in all)
        {
            var box = new Rect(x, 26, wide, 62); x += wide + 10; bool me = r.Mine && !r.Bot; using var fade = Ui.Fade(r.Out ? .45f : 1); Ui.Glass(box, me ? "#1b2a30d0" : "#10181ca8", 14); if (me) Ui.Outline(box, r.Color, 2, 14);
            Ui.Circle(new(box.X + 26, box.Y + 31), 11, r.Color); if (r.Out) Ui.Icon("x", Rect.Around(new(box.X + 26, box.Y + 31), 22, 22), 18, "#10181c"); Ui.Text(r.Name, box.X + 48, box.Y + 9, 21, font: Font.Strong);
            for (int i = 0; i < Goal; ++i) Ui.Icon("star", new(box.X + 47 + i * 20, box.Y + 35, 18, 18), 16, i < Stars[r.Place] ? "#ffd23f" : "#ffffff30"); if (r.Hits > 0) Ui.Text($"×{r.Hits}", box.X + box.W - 14, box.Y + 33, 19, Color.Mix(Color.White, "#ff5a3c", Maths.Clamp01(r.Hits / 7f)), Align.Right, Font.Strong);
        }
        void Big(string text, Color color, string under = "") { float k = Maths.Clamp01(since * 5); using var f = Ui.Fade(k); Ui.Text(text, w / 2, 190 - 20 * (1 - k), 96, color, Align.Center, Font.DisplayBold, 2); if (under != "") Ui.Text(under, w / 2, 298, 28, align: Align.Center); }
        if (Phase == Phase.Ready) Big(MathF.Ceiling(MathF.Max(.01f, Left)).ToString(), Color.White, Round == 1 || !Ours.Any() ? "Stay on the stones. Shove the others off" : $"Round {Round}"); else if (Phase == Phase.Fight && since < .9f) Big("GO", "#ffd23f");
        else if (Phase == Phase.Over) { var r = At(Winner); bool all3 = r != null && Stars[Winner] >= Goal; Big(r == null ? "Nobody is left" : Seats.Count == 1 && r == Own(1) ? all3 ? "You win the game" : "You win the round" : $"{r.Name} wins the {(all3 ? "game" : "round")}", r?.Color ?? Color.White); }
        if (Net.On && !Net.Decides && Net.Who(0) is { } host) Ui.Text($"{host.Ping * 1000:0} ms", w - 24, Ui.Height - 40, 18, Ui.Theme.Dim, Align.Right);
    }
}

/// <summary>What one of the people at this machine sees: the platform from afar while their robot is out, names over the others, and what they can do. Everybody has their own.</summary>
public sealed class Onlooker : Component
{
    public override void Start() { Node.Add<Camera>(c => c.Fov = 50); Node.Add<Orbit>(o => { o.Focus = new(0, 1.4f, 0); o.Distance = 21; o.Zoom = new(12, 40); o.Pitch = 21; o.Drift = 3; o.Yaw = Node.Seat * 90; }); }
    public override void Draw()
    {
        var own = Match.Own(Node.Seat); if (Menu.Open) return; foreach (var r in World.All<Robot>()) if (r != own) r.Tag();
        float w = Ui.Width, h = Ui.Height; void Line(string text) => Ui.Text(text, new Rect(30, h - 130, w - 60, 40), 26, align: Align.Center);
        if (own == null) Line("You play from the next round on"); else if (own.Out && Match.Now.Phase == Phase.Fight) Line("You are in the water. The next round is close");
        if (Match.Now.Round > 2 || own is not { Out: false }) return; float x = w / 2 - long_ / 2, from = x; foreach (var (what, gap) in ((string, float)[])[("Shove", 34), ("Dash", 34), ("Jump", 0)]) x += Hud.Prompt(what, what, x, h - 76, Align.Left) + gap; long_ = x - from;
    }
    float long_ = 580;
}

/// <summary>The title: play against robots, open the game to others, or join one in the local network.</summary>
public sealed class Menu : Component
{
    public static bool Open { get; private set; } = true;
    public string Into = ""; string address = "", name = "", trouble = ""; float shown = 1; PauseMenu pause = null!;
    sealed class Kept { public string Name = "Player"; public string Address = ""; }
    readonly List<Node> views = [];
    /// <summary>One view for the title that belongs to nobody, or one for everybody who plays here.</summary>
    void Look(bool each)
    {
        foreach (var v in views) v.Destroy(); views.Clear();
        for (int i = each ? 1 : 0; i <= (each ? Seats.Count : 0); ++i) { var n = World.Spawn("View"); n.Seat = i; n.Add<Onlooker>(); views.Add(n); }
    }
    public override void Start()
    {
        Open = true; Input.Bind("Shove", Pad.X, Key.Mouse1, Key.J); Input.Bind("Dash", Pad.B, Key.LeftShift, Key.K); Input.Bind("Jump", Pad.A, Key.Space, Key.L); var kept = Save.Read<Kept>("player") ?? new(); (name, address) = (kept.Name, kept.Address); Net.Name = name;
        if (App.Arguments.FirstOrDefault(a => a.StartsWith("here=")) is { } here && int.TryParse(here[5..], out int n)) Seats.Count = n; Look(false);
        pause = Node.Add<PauseMenu>(p => { p.Title = "Splash"; p.Restart = null; p.Entries.Add(("Leave the game", () => { Net.Leave(); Show(); })); });
        Net.Began += Enter; Net.Ended += why => { trouble = why; if (!Open) Show(); };
        Theme.Play("wait", 2);
        if (Into == "play") Alone(); else if (Into == "host") Net.Host(); else if (Into.StartsWith("join")) Net.Join(Into.Contains('=') ? Into[(Into.IndexOf('=') + 1)..] : "127.0.0.1");
    }
    void Enter() { Open = false; trouble = ""; Look(true); Net.Send(new Sitting(Seats.Count)); Match.Now.Playing = true; if (Net.Decides) { Match.Now.Stars = new int[8]; Match.Now.Phase = Phase.Waiting; Match.Now.Left = .1f; } App.MouseLook = true; }
    void Alone() => Enter();
    void Show() { Open = true; Look(false); Match.Now.Playing = false; App.MouseLook = false; Match.Now.Phase = Phase.Waiting; Match.Now.Left = .1f; }
    void Remember() { Net.Name = name; Save.Write("player", new Kept { Name = name, Address = address }); }
    static readonly Song Theme = new(100) { Gain = .6f, ["wait"] = ["quest_harp", "quest_pads"], ["fight"] = ["quest_harp", "quest_drums", "quest_bass", "quest_strings"] };
    public override void Frame() { Theme.Go(Match.Now.Phase is Phase.Fight or Phase.Ready && !Open ? "fight" : "wait"); pause.Allowed = !Open; if (Open && App.MouseLook) App.MouseLook = false; }

    public override void Draw()
    {
        shown = Maths.Damp(shown, Open ? 1 : 0, 10, App.FrameStep); if (shown < .01f) return; using var fade = Ui.Fade(shown); float h = Ui.Height;
        Ui.Box(new(0, 0, 500, h), "#05232ae0"); Ui.Shade(new(500, 0, 560, h), "#05232ae0", "#05232a00"); float x = 110 - 40 * (1 - shown), y = 120;
        Ui.Text("SPLASH", x - 4, y, 168, "#fff6e8", font: Font.DisplayBold, spacing: 2); Ui.Text("Robots. A platform. A lot of sea.", x, y + 188, 28, "#cfe8e6"); var list = new Rect(x, y + 258, 470, h - y - 312);
        if (Ui.Field(list.CutTop(54, 14), "Your name", ref name, "Player")) Remember();
        var row1 = list.CutTop(48, Seats.Count > 1 ? 4 : 14); Ui.Text("Players here", new Rect(row1.X, row1.Y, 200, row1.H), 22);
        for (int i = Seats.Most; i >= 1; --i) if (Ui.Button(row1.CutRight(56, 8), $"{i}", strong: i == Seats.Count) && Open) Seats.Count = i;
        if (Seats.Count > 1) { var line2 = list.CutTop(26, 12); for (int i = 1; i <= Seats.Count; ++i) { string with = Seats.Device(i); Ui.Text($"{i}  {(with == "" ? "No pad" : with)}", line2.CutLeft(116), 17, with == "" ? Ui.Theme.Danger : Ui.Theme.Dim); } }
        if (Ui.Button(list.CutTop(62, 12), "Play against robots", strong: true, icon: "play") && Open) Alone();
        if (Ui.Button(list.CutTop(56, 26), "Open a game for others", icon: "radio") && Open && !Net.Host()) trouble = "The network says no";
        Ui.Text("Games nearby", list.CutTop(28, 8), 20, Ui.Theme.Dim); var near = Net.Nearby.Take(3).ToArray();
        foreach (var g in near) { var row = list.CutTop(56, 8); if (Ui.Button(row, $"{g.Name}'s game", icon: "gamepad-2", enabled: g.Players < g.Room) && Open) Net.Join(g.Address, g.Port); Ui.Text($"{g.Players} of {g.Room}", row.X + row.W - 18, row.Y + 16, 20, Ui.Theme.Dim, Align.Right); }
        if (near.Length == 0) Ui.Text("None yet. Yours shows up here for others", list.CutTop(40, 8), 19, Ui.Theme.Faint);
        list.CutTop(8); var line = list.CutTop(54, 12); if (Ui.Button(line.CutRight(130, 10), "Join", enabled: address != "") && Open) { Remember(); Net.Join(address); } if (Ui.Field(line, "Address", ref address, "192.168.1.20")) Remember();
        if (Net.Joining || trouble != "") Ui.Text(Net.Joining ? "Looking for the game…" : trouble, list.CutTop(34), 22, Net.Joining ? Ui.Theme.Text : Ui.Theme.Danger);
        if (Ui.Button(new(x, h - 96, 150, 50), "Quit", icon: "log-out")) App.Quit();
    }
}
