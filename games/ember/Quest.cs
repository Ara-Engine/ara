enum Phase { Title, Playing, Fallen, Ending, End }

/// <summary>The way up: which fires burn, who is still in the way, and what happens when one falls or arrives.</summary>
sealed class Quest : Component
{
    public static Quest? Now { get; private set; }
    /// <summary>What is kept between starts.</summary>
    public sealed class Kept { public int Lit; public float Seconds; public int Falls; public float Best; }
    public Phase Phase = Phase.Title; public int Lit; public Knight Hero = null!; public Bran Bran = null!; public Abbot Abbot = null!; public Kept Saved = new();
    public readonly List<Brazier> Fires = []; public readonly List<(int stage, Mind mind)> Foes = [];
    public float Since; public string Notice = "", Speaker = "", Words = ""; public double NoticeUntil, WordsUntil; Drift drift = null!; Node? gate; Voice? music; string tune = "";
    /// <summary>Somebody is after the player right now.</summary>
    public bool Hunted => Foes.Any(f => f.mind is { Alive: true, Life.Dead: false, Sees: true } m && m.Far < 22) || Abbot is { Awake: true, Life.Dead: false };
    /// <summary>Below this one has fallen off the mountain.</summary>
    public float Floor => Hero.Position.Z < -62 ? -9 : Hero.Position.Z < 60 ? 1 : 8;
    static readonly (Vector3 at, Vector3 wake, float yaw)[] places = [(new(-4.6f, Abbey.Court, -52.6f), new(-2.4f, Abbey.Court, -53), 10), (new(-6.2f, Abbey.Garth, -6.4f), new(-4, Abbey.Garth, -6), 20), (new(4.4f, Abbey.Garth, 30.2f), new(1.4f, Abbey.Garth, 32.4f), 0), (new(-6.4f, Abbey.Nave - 1, 66.4f), new(-4, Abbey.Nave - 1, 66), 20), (Abbey.Altar, Abbey.Altar, 0)];

    public override void Start()
    {
        Now = this; Saved = Save.Read<Kept>("ember") ?? new(); drift = World.Spawn<Drift>(); for (int i = 0; i < places.Length; ++i) { int k = i; Fires.Add(World.Spawn<Brazier>(places[i].at, b => { b.Index = k + 1; b.Size = k == 4 ? 2.6f : 1; })); }
    }
    public override void Stop() { if (Now == this) Now = null; }

    /// <summary>Wake up at a fire, with everyone still in the way who stands above it. 0 is the beginning of the road.</summary>
    public void Begin(int lit)
    {
        Vista.End(); Phase = Phase.Playing; Lit = lit; Since = 0; Time.Scale = 1; foreach (var (_, m) in Foes) if (m.Alive) m.Node.Destroy(); Foes.Clear(); foreach (var c in (Component?[])[Hero, Bran, Abbot]) if (c is { Alive: true }) c.Node.Destroy(); Open(); foreach (var f in Fires) f.Lit = f.Index <= lit; Hud.Clear();
        var (at, yaw) = lit == 0 ? (Abbey.On(Abbey.Start.X, Abbey.Start.Z), -18f) : (places[lit - 1].wake, places[lit - 1].yaw); Hero = Knight.Make(at + Vector3.UnitY * .05f, yaw); World.Ready(Hero); var me = Hero.Life; me.Ignored = lit > 0; World.After(5, () => me.Ignored = false, Hero.Node); // a moment to look around
        Bran = lit == 0 ? Bran.Make(new(-6.1f, Abbey.Court, -52.2f), 110, Hero, false) : Bran.Make(at + new Vector3(-1.6f, .05f, -1.4f), yaw, Hero, true); People(); Abbot = Abbot.Make(Abbey.Altar with { Y = Abbey.Nave, Z = 98 }, 0, Hero); World.Ready(Abbot); if (lit < 4) Shut(); Play("calm");
    }
    void People()
    {
        const float c = Abbey.Court, g = Abbey.Garth; void Add(int stage, Func<Mind> make) { if (stage < Lit) return; var m = make(); World.Ready(m); m.Get<Embers>()!.Cold = stage > Lit; Foes.Add((stage, m)); m.Life.Died += d => { if (d.From == Hero.Node) Hud.Hit(true); World.After(1, () => Bran.Cheer(), Node); }; }
        Vector3 P(float x, float y, float z) => new(x, y + .05f, z); var road = Abbey.On(-10, -93);
        Add(0, () => Ashen.Husk(road, 200, "road")); Add(0, () => Ashen.Husk(P(1.5f, c, -63.5f), 180, "gate")); Add(0, () => Ashen.Husk(P(-1.8f, c, -60.5f), 160, "gate", shield: true));
        Add(1, () => Ashen.Husk(P(-12, c, -47), 90, "court", true, false, P(-14, c, -47), P(2, c, -48), P(12, c, -40), P(9, c, -24), P(-2, c, -23), P(-3, c, -38))); Add(1, () => Ashen.Husk(P(-12, c, -34), 40, "court", axe: true)); Add(1, () => Ashen.Husk(P(-14, c, -31), 140, "court")); Add(1, () => Ashen.Archer(P(19, c + 3.25f, -41), 250, "court")); Add(1, () => Ashen.Archer(P(19, c + 3.25f, -30), 230, "court")); Add(1, () => Ashen.Husk(P(1.4f, g, -7.4f), 180, "stair", shield: true));
        Add(2, () => Ashen.Brute(P(2, g, 12), 200, "garth")); Add(2, () => Ashen.Husk(P(-15.4f, g, 9), 0, "garth", false, true, P(-15.4f, g, 0), P(-15.4f, g, 20))); Add(2, () => Ashen.Husk(P(8, g, 24.4f), 270, "garth", shield: true));
        Add(3, () => Ashen.Husk(P(-.8f, 13, 44), 180, "bridge", true)); Add(3, () => Ashen.Husk(P(.9f, 13.4f, 47), 180, "bridge", axe: true)); Add(3, () => Ashen.Archer(P(-5, 14, 65.5f), 180, "bridge")); Add(3, () => Ashen.Archer(P(5, 14, 66.5f), 180, "bridge"));
    }
    public void Light(Brazier fire)
    {
        fire.Kindle(); Lit = fire.Index; Hero.Life.Life = Hero.Life.Max; Hero.Flask = Knight.Sips; if (Lit == 5) { Finish(); return; }
        Tell(((string[])["The gate fire burns", "The cloister fire burns", "The bridge fire burns", "The church fire burns"])[Lit - 1]); Saved.Lit = Lit; Keep(); if (Bran.Mind.Life.Dead) { var at = fire.Position + new Vector3(1.5f, .05f, 1); Bran.Node.Destroy(); Bran = Bran.Make(at, 0, Hero, true); }
        // Its warmth wakes those who sit beyond it
        foreach (var (stage, m) in Foes) if (stage == Lit && m.Alive) World.After(Vector3.Distance(m.Position, fire.Position) * .05f + 1, () => m.Get<Embers>()!.Cold = false, m.Node); if (Lit == 4) Open();
        string[][] talk = [["You carry a living ember. Then it is not over.", "I am Bran. I kept this gate. My brothers still walk in there, burnt out and angry.", "Light every fire up to the church. I will be at your side."], ["The smith is in the cloister. When he lifts that club, do not trust your shield. Move."], ["Archers wait beyond the bridge. Get close to them, they hate that."], ["The abbot is in there. He let the great fire die, and it took him for it.", "Rest while you can."]];
        if (Lit == 1) Bran.Join(); Speech(talk[Lit - 1]);
    }
    public void Rest() { Hero.Life.Life = Hero.Life.Max; Hero.Flask = Knight.Sips; Tell("Rested"); }
    void Keep() { Saved.Seconds += Since; Since = 0; Save.Write("ember", Saved); }
    public void Tell(string words) { Notice = words; NoticeUntil = Time.Now + 3.6; }
    public void Say(string who, string words, float seconds = 0) { Speaker = who; Words = words; WordsUntil = Time.Now + (seconds > 0 ? seconds : 1.6 + words.Length * .055); }
    void Speech(string[] lines) { float at = 1.2f; var who = Bran; foreach (var l in lines) { World.After(at, () => who.Say(l), who.Node); at += 2 + l.Length * .055f; } }

    int hints;
    public override void Tick()
    {
        if (Phase == Phase.Title) return; Since += Time.Step; drift.Much = Maths.Lerp(6, 60, Maths.Smooth(-120, 90, Hero.Position.Z)) + (Abbot is { Stage: > 0, Life.Dead: false } ? 160 : 0);
        if (Phase == Phase.Playing && Hero.Life.Dead) { Phase = Phase.Fallen; ++Saved.Falls; Keep(); Sound.Load("engine/sounds/fail.ogg")?.Play(.4f, .6f); World.After(3.4f, () => { if (Phase == Phase.Fallen) Begin(Lit); }, Node); }
        if (Phase != Phase.Playing) return; Play(Abbot.Awake && !Abbot.Life.Dead ? "action" : Hunted ? "tense" : "calm");
        if (!Abbot.Awake && !Abbot.Life.Dead && Lit >= 4 && Hero.Position.Z > 84 && Hero.Position.Y > 14.5f) { Abbot.Wake(); Shut(); if (Bran.Position.Z < 76) Bran.Node.Teleport(Hero.Position - Hero.Node.Forward * 2 + Vector3.UnitY * .1f); Bran.Say("There he is. Watch the blade, and roll through the fire!"); }
        if (Abbot.Awake && Abbot.Life.Dead && gate != null) { Open(); Tell("The abbot rests"); foreach (var (_, m) in Foes) if (m.Alive && !m.Life.Dead) m.Life.Take(new(999, m.Position + Vector3.UnitY)); World.After(4, () => Bran.Say("It is done. The great bowl is behind him. Light it."), Bran.Node); }
        if (Lit == 0 && hints < 3 && Since > ((float[])[1.5f, 9, 17])[hints]) ++hints;
    }
    /// <summary>What a new player is told on the road, one after the other.</summary>
    public string Hint => Phase != Phase.Playing || Lit > 0 ? "" : Hero.Position.Z < -112 ? "move" : Hero.Position.Z < -84 ? "fight" : Hero.Position.Z < -66 ? "guard" : "";
    /// <summary>Fire in the portal: nobody comes in before its time, and nobody leaves until it is decided.</summary>
    void Open() { if (gate == null) return; gate.Destroy(); gate = null; World.After(.1f, () => Nav.Clear(new(0, Abbey.Nave, 71), 4), Node); }
    void Shut()
    {
        Open();         gate = World.Spawn("Gate", new(0, Abbey.Nave, 71)); for (int i = -2; i <= 2; ++i) Fx.Fire(new(i * .95f, 0, 0), 1.7f, smoke: false, light: i == 0, parent: gate); var body = gate.Spawn("Block", new(0, 2, 0)); body.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes.Add(Shape.Box(new(5, 4, .6f))); }); World.After(.1f, () => Nav.Clear(new(0, Abbey.Nave, 71), 4), Node);
    }
    void Finish()
    {
        Phase = Phase.Ending; Keep(); float all = Saved.Seconds; if (Saved.Best == 0 || all < Saved.Best) Saved.Best = all; Total = (all, Saved.Falls); Saved.Lit = 0; Saved.Seconds = 0; Saved.Falls = 0; Save.Write("ember", Saved); Hero.Fighter.Control = Hero.View.Control = false; Hero.Fighter.StandDown(); Play("calm"); foreach (var f in Fires) f.Lit = true; Ending.Play(this);
    }
    public (float seconds, int falls) Total;
    void Play(string what) { if (tune == what) return; tune = what; music?.Stop(1.5f); music = Sound.Load($"engine/sounds/music_{what}.ogg")?.Play(.3f, 1, Bus.Music, loop: true); }
}
