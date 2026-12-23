enum Phase { Menu, Playing, Won, Lost }

/// <summary>So many of one breed, one every so many seconds, after a delay from the start of the wave.</summary>
sealed record Pack(Breed Breed, int Count, float Every, float After = 0);

/// <summary>What the player has reached, kept between starts.</summary>
sealed class Best
{
    public int Wave { get; set; }
    public int Score { get; set; }
    public bool Won { get; set; }
}

/// <summary>The rules: gold, lives, waves, where towers may stand, winning and losing.</summary>
sealed class Match : Component
{
    public static readonly Pack[][] Waves =
    [
        [new(Breed.Goblin, 10, 1.3f)],
        [new(Breed.Goblin, 14, 1.0f), new(Breed.Raider, 5, 1.4f, 6)],
        [new(Breed.Hound, 16, .7f), new(Breed.Goblin, 12, 1, 5)],
        [new(Breed.Knight, 8, 2.2f), new(Breed.Raider, 18, .8f, 3)],
        [new(Breed.Goblin, 30, .55f), new(Breed.Hound, 18, .6f, 9)],
        [new(Breed.Knight, 16, 1.3f), new(Breed.Raider, 24, .6f, 5), new(Breed.Hound, 12, .5f, 18)],
        [new(Breed.Goblin, 36, .4f), new(Breed.Knight, 18, .9f, 6), new(Breed.Hound, 22, .45f, 14)],
        [new(Breed.Goblin, 40, .24f), new(Breed.Raider, 26, .35f, 2), new(Breed.Hound, 18, .35f, 8), new(Breed.Knight, 14, .8f, 6), new(Breed.Ogre, 1, 1, 12)],
    ];
    public const float Break = 14;
    /// <summary>How much more life attackers have in each wave, as a factor.</summary>
    public static float Toughness(int wave) => 1 + (wave - 1) * .12f + (wave - 1) * (wave - 1) * .012f;

    public Phase Phase { get; private set; } = Phase.Menu;
    [Command("What you build with", Cheat = true)] public int Gold { get; private set; }
    public int Lives { get; private set; }
    /// <summary>Waves sent so far, 0 before the first.</summary>
    public int Wave { get; private set; }
    public int Kills { get; private set; }
    /// <summary>Seconds until the next wave comes by itself. 0 while one is still arriving.</summary>
    public float Countdown { get; private set; }
    /// <summary>Most of them alive at one moment in this game.</summary>
    public int Peak { get; private set; }
    public readonly List<Enemy> Attackers = [];
    public readonly List<Tower> Towers = [];
    public Best Best { get; private set; } = new();
    public bool NewBest { get; private set; }
    /// <summary>Seconds since Phase changed, for the screens that fade in.</summary>
    public float Since { get; private set; }
    readonly List<(Breed breed, double at)> due = [];

    public int Score => Kills * 10 + Math.Max(0, Lives) * 150 + (Phase == Phase.Won ? Gold + 2000 : 0);
    public int Coming => due.Count;
    public bool CanCall => Phase == Phase.Playing && Wave < Waves.Length && due.Count == 0;

    public override void Start()
    {
        Best = Save.Read<Best>("best");
        Reset();
    }

    void Reset()
    {
        foreach (var e in World.All<Enemy>().ToArray()) e.Node.Destroy();
        foreach (var s in World.All<Shot>().ToArray()) s.Node.Destroy();
        foreach (var t in Towers) if (t.Node.Alive) t.Node.Destroy();
        Attackers.Clear(); Towers.Clear(); due.Clear();
        Gold = 260; Lives = 20; Wave = 0; Kills = 0; Countdown = 0; Peak = 0; NewBest = false; Time.Scale = 1;
    }

    void Enter(Phase phase)
    {
        Phase = phase; Since = 0; Castle.Cheer(phase == Phase.Won);
        if (Get<PauseMenu>() is { } pause) pause.Allowed = phase == Phase.Playing;
    }

    public void ShowMenu() { Reset(); Enter(Phase.Menu); }

    /// <summary>A fresh game. The first wave waits longer, then comes by itself.</summary>
    public void Begin() { Reset(); Countdown = Break * 2; Enter(Phase.Playing); }

    /// <summary>Sets gold, waves sent and lives directly, for staged pictures and tests.</summary>
    public void Rig(int? gold = null, int? wave = null, int? lives = null)
    {
        Gold = gold ?? Gold; Wave = wave ?? Wave; Lives = lives ?? Lives;
    }

    /// <summary>Sends the next wave now. Calling early pays for the seconds saved.</summary>
    public void CallWave()
    {
        if (!CanCall) return;
        if (Wave > 0) Gold += (int)Countdown;
        double at = 0;
        foreach (var pack in Waves[Wave])
            for (int i = 0; i < pack.Count; ++i) due.Add((pack.Breed, Time.Now + at + pack.After + i * pack.Every));
        due.Sort((a, b) => a.at.CompareTo(b.at));
        ++Wave; Countdown = 0;
        Sound.Play("engine/sounds/alarm", .22f, .62f);
    }

    public Enemy Spawn(Breed breed, float along)
    {
        var enemy = World.Spawn<Enemy>(default, e => { e.Breed = breed; e.Match = this; e.From = along; });
        World.Ready(enemy);
        Attackers.Add(enemy);
        Peak = Math.Max(Peak, Attackers.Count);
        return enemy;
    }

    /// <summary>An attacker died by a tower.</summary>
    public void Fell(Enemy e)
    {
        Attackers.Remove(e);
        Gold += e.Breed.Gold; ++Kills;
    }

    /// <summary>An attacker reached the gate.</summary>
    public void Breach(Enemy e)
    {
        Attackers.Remove(e);
        if (Phase != Phase.Playing) return;
        Lives = Math.Max(0, Lives - e.Breed.Harm);
        Sound.Play("engine/sounds/fail", .5f, 1.2f);
        Camera.Shake(.4f);
        if (Lives == 0) End(Phase.Lost);
    }

    void End(Phase phase)
    {
        Enter(phase);
        due.Clear(); Time.Scale = 1;
        NewBest = Score > Best.Score;
        if (NewBest) Best = new Best { Score = Score, Wave = Wave, Won = phase == Phase.Won };
        if (NewBest) Save.Write("best", Best);
        Sound.Play(phase == Phase.Won ? "engine/sounds/success" : "engine/sounds/fail", .9f, phase == Phase.Won ? 1 : .6f);
    }

    /// <summary>Why a tower cannot stand here, or null when it can. Gold is not looked at.</summary>
    public string? Forbidden(Vector3 at)
    {
        if (MathF.Abs(at.X) > Level.Field.X || MathF.Abs(at.Z) > Level.Field.Y) return "Too far out";
        if (Route.Distance(at.X, at.Z) < 3.9f) return "Keep the road clear";
        if (Level.FromKeep(at.X, at.Z) < 15) return "Too close to the keep";
        if (Level.Water.Inside(at.X, at.Z) > -2.2f) return "Too wet";
        if (Level.Land.Normal(at.X, at.Z).Y < .9f) return "Too steep";
        foreach (var t in Towers) if (Vector2.Distance(Maths.XZ(t.Position), Maths.XZ(at)) < 3.7f) return "Another tower is in the way";
        return null;
    }

    /// <summary>Builds if the place is free and the gold is there.</summary>
    public Tower? Build(Kind kind, Vector3 at)
    {
        int cost = TowerType.Of(kind).Ranks[0].Cost;
        if (Phase != Phase.Playing || Gold < cost || Forbidden(at) != null) return null;
        Gold -= cost;
        var tower = World.Spawn<Tower>(at, t => { t.Kind = kind; t.Match = this; t.Spent = cost; });
        Towers.Add(tower);
        Sfx.At("engine/sounds/break_stone", at, .5f, 1.4f);
        Fx.Dust(at, 2.2f);
        return tower;
    }

    public bool Upgrade(Tower t)
    {
        if (Phase != Phase.Playing || t.Best || Gold < t.Type.Ranks[t.Level + 1].Cost) return false;
        Gold -= t.Type.Ranks[t.Level + 1].Cost;
        t.Spent += t.Type.Ranks[t.Level + 1].Cost;
        t.Upgrade();
        Sfx.At("engine/sounds/success", t.Position, .5f, 1.5f);
        Fx.Dust(t.Position, 2.2f); Fx.Sparks(t.Position + Vector3.UnitY * 4, Vector3.UnitY, 40, "#ffd070");
        return true;
    }

    public void Sell(Tower t)
    {
        if (Phase != Phase.Playing) return;
        Gold += t.SellPrice;
        Towers.Remove(t);
        Sfx.At("engine/sounds/coin", t.Position, .8f);
        Fx.Dust(t.Position, 2.2f);
        t.Node.Destroy();
    }

    /// <summary>Quiet while there is time to build. The drums come with the wave, and more joins in as the road fills.</summary>
    public static readonly Song Theme = new(100) { Gain = .7f, ["build"] = ["quest_pads", "quest_harp"], ["wave"] = ["quest_drums", "quest_bass", "quest_pads", "quest_strings", "quest_brass"] };
    public override void Frame()
    {
        Since += App.FrameStep; bool wave = Phase == Phase.Playing && (due.Count > 0 || Attackers.Count > 0);
        Theme.Go(wave ? "wave" : "build"); Theme.Intensity = wave ? .45f + (due.Count + Attackers.Count) / 24f + (Wave >= Waves.Length ? .3f : 0) : 1;
    }

    public override void Tick()
    {
        if (Phase != Phase.Playing) return;
        while (due.Count > 0 && due[0].at <= Time.Now)
        {
            Spawn(due[0].breed, Route.Entry + Rng.Game.Range(-1f, 1f));
            due.RemoveAt(0);
        }
        if (due.Count > 0 || Wave >= Waves.Length)
        {
            if (Wave >= Waves.Length && due.Count == 0 && Attackers.Count == 0) End(Phase.Won);
            return;
        }
        // The break counts from the moment the last attacker of a wave is on the road.
        if (Countdown <= 0) Countdown = Break;
        Countdown -= Time.Delta;
        if (Countdown <= 0) CallWave();
    }
}
