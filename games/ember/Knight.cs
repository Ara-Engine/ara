/// <summary>The player: a knight with sword, shield, and a flask that the fires fill again.</summary>
sealed class Knight : Component
{
    public const int Sips = 3;
    public int Flask = Sips; public Fighter Fighter = null!; public Health Life = null!; public ThirdPerson View = null!; Mesh? bottle;
    /// <summary>What the button would do here, or "".</summary>
    public string Offer { get; private set; } = "";
    public static Knight Make(Vector3 at, float yaw)
    {
        var view = World.Model("engine/models/knight.glb", at, 1, Maths.Yaw(yaw)); view.Node.Name = "Knight"; foreach (var m in view.Model!.Materials) m.Weathering = 0; view.Dress("cloth", new Material("#7d2a1c", .95f) { Map = view.Model!.Material("cloth")?.Map, Weathering = 0 }); view.Node.Add<Health>(h => { h.Team = 1; h.Max = 100; });
        view.Node.Add<ThirdPerson>(t => { t.Distance = 3.7f; t.Height = 1.45f; t.WalkSpeed = 2; t.RunSpeed = 5.2f; t.Shoulder = .35f; t.Fov = 60; }); return view.Node.Add<Knight>();
    }
    public override void Start()
    {
        Life = Get<Health>()!; View = Get<ThirdPerson>()!; Input.Bind("Use", Pad.X, Key.R);
        Fighter = Node.Add<Fighter>(f => { f.Shield = Arms.Shield("#7d2a1c", cross: "#c9b48a"); f.Light = [new("slash", 20), new("backslash", 20), new("thrust", 24, 1.3f), new("chop", 32, 1.8f)]; f.Heavy = [new("cleave", 46, 2.1f), new("whirl", 38, 1.8f)]; f.Rush = new("thrust", 30, 1.6f); f.Skin = Stuff.Metal; });
    }
    Brazier? near;
    public override void Tick()
    {
        Offer = ""; near = null; var q = Quest.Now!; if (Life.Dead || q.Phase != Phase.Playing) return; if (Position.Y < q.Floor) { Life.Take(new(999, Position)); return; } if (Fighter.Busy) return;
        foreach (var f in q.Fires) if (Vector3.Distance(f.Position, Position) < 2.6f * f.Size) near = f;
        if (near == null) Offer = Flask > 0 && Life.Share < .95f ? "Drink" : ""; else if (!q.Hunted) Offer = near.Lit ? Life.Share < 1 || Flask < Sips ? "Rest" : "" : near.Index > q.Lit + 1 ? "" : "Light the fire";
        if (Input.Pressed("Use") && Fighter.Control) Use();
    }
    /// <summary>Does what is offered.</summary>
    public void Use()
    {
        if (Offer == "") return; if (near == null) { if (!Fighter.Perform("drink", 1.15f)) return; --Flask; World.After(.75f, () => { if (Life.Dead) return; Life.Life = MathF.Min(Life.Max, Life.Life + 48); Sound.Load("engine/sounds/pickup.ogg")?.Play(Position + Vector3.UnitY, .4f, .7f); }, Node); }
        else if (near.Lit) Quest.Now!.Rest(); else { Fighter.StandDown(); Quest.Now!.Light(near); }
    }
}

/// <summary>Bran, who kept the abbey's gate and has waited at its cold hearth ever since. He walks with whoever brings a fire, and fights where the player fights.</summary>
sealed class Bran : Component
{
    public Mind Mind = null!; Knight hero = null!; bool with; double quiet;
    public static Bran Make(Vector3 at, float yaw, Knight hero, bool with)
    {
        var view = World.Model("engine/models/raider.glb", at, 1.03f, Maths.Yaw(yaw)); view.Node.Name = "Bran"; foreach (var m in view.Model!.Materials) m.Weathering = 0; view.Node.Add<Health>(h => { h.Team = 1; h.Max = 260; h.Regain = 7; h.Rest = 3; });
        view.Node.Add<Fighter>(f => { f.Weapon = Arms.Axe(.95f, .22f, true); f.Shield = Arms.Shield("#2f4a52", true, "#b9a57a"); f.Strength = .55f; f.Bulk = 1.3f; }); var b = view.Node.Add<Bran>(); b.hero = hero; b.with = with; view.Node.Get<Health>()!.Ignored = !with; return b;
    }
    public override void Start() => Mind = Node.Add<Mind>(m =>
    {
        m.Bravery = 1; m.Skill = .85f; m.Band = "ours";
        m.When(x => with && x.FarFrom(hero.Node) > 16).Follow(hero.Node);
        m.When(x => with && x.Sees).Fight();
        m.When(x => with).Follow(hero.Node, 2.4f);
        m.Otherwise.Do("wait by the cold fire", x => { x.Settle("sit"); x.Look(hero.Position + Vector3.UnitY * 1.6f); });
    });
    public void Join() { with = true; Mind.Life.Ignored = false; }
    public void Say(string words, float seconds = 0) { Quest.Now!.Say("Bran", words, seconds); Get<Ara.Face>()?.Say(words); }
    static readonly string[] cheers = ["That one is at peace.", "They were brothers of mine once.", "Well struck.", "Ash to ash."];
    int cheer; public void Cheer() { if (with && Time.Now > quiet && !Mind.Life.Dead) { quiet = Time.Now + 25; Say(cheers[cheer++ % cheers.Length]); } }
}

/// <summary>The abbot who let the fire die and burns with what was left of it. He gets worse three times: first the sword, then the sword in flames and brothers out of the ash, then everything faster.</summary>
sealed class Abbot : Component
{
    public Health Life = null!; public Mind Mind = null!; public int Stage; public bool Awake; Fighter fighter = null!; Knight hero = null!; readonly List<Node> bowls = [];
    static readonly Attack[] first = [new("sweep", 30, 2.6f), new("backsweep", 26, 2)], heavy = [new("smash", 42, 3) { Quake = 1.8f, Often = .7f, Rest = 3 }];
    public static Abbot Make(Vector3 at, float yaw, Knight hero)
    {
        var n = Ashen.Burning(at, yaw); var a = n.Add<Abbot>(); a.hero = hero; return a;
    }
    public override void Start()
    {
        Life = Get<Health>()!; fighter = Node.Add<Fighter>(f => { f.Stance = Stance.Heavy; f.Weapon = Arms.Sword(1.5f, "#1c1512"); f.Bulk = 4; f.Balance = 160; f.Light = [.. first]; f.Heavy = [.. heavy]; f.Step = 2.6f; f.Skin = Stuff.Metal; });
        Life.Ignored = true; Mind = Node.Add<Mind>(m => { m.Bravery = 1; m.Skill = .45f; m.Walk = 1.5f; m.Run = 3.8f; m.Band = "church"; m.When(_ => Awake).Fight(); m.Otherwise.Do("keep vigil", x => x.Face(Abbey.Altar)); });
        fighter.Began += move => { if (move == "leap") World.After(fighter.Delay(Ashen.Leap), Wave, Node); if (move == "smash" && Stage > 0) World.After(1.02f / fighter.Now!.Speed, Wave, Node); };
        Life.Died += _ => Stop();
    }
    public override void Stop() { foreach (var b in bowls) b.Destroy(); bowls.Clear(); }
    public void Wake() { if (Awake) return; Awake = true; Life.Ignored = false; Mind.Tell(hero.Life); fighter.Perform("roar"); Camera.Shake(.5f, Position, 40); }
    public override void Tick()
    {
        if (Life.Dead || !Awake) return; int now = Life.Share > .64f ? 0 : Life.Share > .3f ? 1 : 2; if (now <= Stage || fighter.Busy && !fighter.Reeling) return; Stage = now; Life.Immune = true; World.After(1.6f, () => Life.Immune = false, Node);
        fighter.Reel(); World.After(.1f, () => { fighter.Perform("roar"); }, Node); var at = Position + Vector3.UnitY * 1.6f; Fx.Flash(at, new(1, .45f, .12f), 90, 26, .3f, 1.2f); Fx.Sparks(at, Vector3.UnitY, 120, new(1, .5f, .2f), 1.4f); Wave();
        if (Stage == 1)
        {
            // The blade catches fire and so does what oil is left along the nave, and two of the brothers get up
            foreach (var (x, z) in ((float, float)[])[(-7.9f, 84), (7.9f, 88), (-7.9f, 104), (7.9f, 103)]) bowls.Add(Fx.Fire(new(x, Abbey.Nave + .05f, z), 1.25f, smoke: false));
            fighter.Glow = new(1, .42f, .1f); fighter.Weapon = Arms.Sword(1.5f, "#1c1512"); fighter.Heavy = [.. heavy, Ashen.Leap, new("sweep", 40, 3) { Speed = .85f, Sure = true, Rest = 6 }];
            foreach (int s in (int[])[-1, 1]) { var from = new Vector3(s * 8.4f, Abbey.Nave, 96); Fx.Smoke(from, 1.6f, new(.2f, .18f, .17f), 4); Fx.Sparks(from, Vector3.UnitY, 50, new(1, .5f, .2f)); var h = Ashen.Husk(from, 180, "church", s > 0, s < 0); Quest.Now!.Foes.Add((4, h)); World.After(.2f, () => h.Tell(hero.Life), h.Node); }
        }
        else { fighter.Strength = 1.1f; Mind.Skill = .8f; Mind.Run = 5; foreach (var a in fighter.Light) a.Speed = 1.22f; fighter.Light.Add(new("sweep", 30, 2.6f) { Speed = 1.35f }); Get<Embers>()!.Heat = 5; }
    }
    /// <summary>A ring of fire runs over the ground from where he struck.</summary>
    void Wave() { if (Alive && !Life.Dead) World.Spawn<Fireline>(Position + Node.Forward * 1.6f, r => r.By = Node); }
}

/// <summary>Fire that runs outward over the floor. Roll through it.</summary>
sealed class Fireline : Component
{
    public Node By = null!; float reach = .6f;
    /// <summary>How far the edge of the fire still is from a place.</summary>
    public float From(Vector3 at) => Vector3.Distance(at, Position) - reach;
    readonly HashSet<Health> met = []; Particles fire = null!; Light glow = null!; readonly Rng dice = new(5);
    public override void Start()
    {
        fire = Fx.Shared("ring", p => { Fx.Gas(p, "fire", new(.2f, .19f, .18f), new(1, .5f, .16f), 9); p.Max = 700; p.Life = .55f; p.Size = .62f; p.Random = .4f; p.Turn = 0; p.Spread = .3f; p.Velocity = Vector3.UnitY * .9f; p.Fps = 0; p.FadeIn = .1f; p.FadeOut = .5f; }); glow = Node.Add<Light>(l => { l.Color = new(1, .45f, .15f); l.Power = 160; l.Range = 11; });
        Sound.Load("engine/sounds/boom_small_1.ogg")?.Play(Position, .5f, .6f, 60);
    }
    public override void Tick()
    {
        float before = reach; reach += 7.5f * Time.Step; int n = 3 + (int)(reach * 1.6f); for (int i = 0; i < n; ++i) { var way = Maths.Around(dice.Range(0f, 360f)); fire.Burst(1, Position + way * reach + Vector3.UnitY * .3f, Vector3.UnitY, null, 1.1f - reach * .05f); }
        glow.Power = 160 * (1 - reach / 10); foreach (var h in Health.Living.ToArray()) if (h.Team == 1 && !met.Contains(h)) { var to = h.Position - Position; float far = to.Flat().Length(); if (far > reach + .2f || far < before - .5f || MathF.Abs(to.Y) > .7f) continue; met.Add(h); if (h.Get<Fighter>() is { Slips: true }) continue; h.Take(new(18, h.Position + Vector3.UnitY * .5f, to.Flat().Unit() * 3, By.Alive ? By : null)); Fx.Flash(h.Position + Vector3.UnitY, new(1, .5f, .2f), 8, 5); }
        if (reach > 10) Node.Destroy();
    }
}
