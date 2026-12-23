/// <summary>The brothers who were in the abbey when its fire turned on them. Three kinds, and each is a few lines: what it carries, and what it does when.</summary>
static class Ashen
{
    /// <summary>A figure turned to coal, with embers in its cracks that go out when it falls.</summary>
    static Node Body(string model, string name, Vector3 at, float yaw, float life, float scale = 1, float heat = 1.6f, float cracks = 0)
    {
        var view = World.Model($"engine/models/{model}.glb", at, scale, Maths.Yaw(yaw)); view.Node.Name = name; foreach (var m in view.Model!.Materials) view.Dress(m.Name, Burnt(m, cracks)); view.Glow = new(heat, heat, heat); view.Node.Add<Embers>(e => e.Heat = heat); view.Node.Add<Health>(h => { h.Team = 2; h.Max = life; }); return view.Node;
    }
    static readonly Dictionary<Material, Material> burnt = [];
    static Material Burnt(Material m, float cracks) { if (burnt.TryGetValue(m, out var b)) return b; b = m.Copy(); b.Surface = "Ash"; b.Weathering = .2f; b.Glow = new(1, .3f, .05f); b.GlowPower = 1; b[0] = new(cracks, 0, 0, 0); return burnt[m] = b; }

    /// <summary>Sword or axe, sometimes a shield. They hunt together, wait for their turn and block. Those with nothing to do sit by the cold hearths, or walk the round they always walked.</summary>
    public static Mind Husk(Vector3 at, float yaw, string band, bool shield = false, bool axe = false, params Vector3[] round)
    {
        var n = Body("raider", "Husk", at, yaw, 70); n.Add<Fighter>(f => { f.Weapon = axe ? Arms.Axe(.85f, .2f) : Arms.Sword(.86f); if (shield) f.Shield = Arms.Shield("#2a2320", true); f.Strength = .7f; f.Skin = Stuff.Soft; f.Light = [new("slash", 18), new("backslash", 18), new("chop", 26, 1.5f)]; f.Heavy = [new("cleave", 36, 2) { Often = .4f, Rest = 5 }]; });
        return n.Add<Mind>(m =>
        {
            m.Band = band; m.Skill = shield ? .6f : .35f; m.Bravery = 1; m.Run = 4.1f; m.Walk = 1.1f;
            Sleep(m); m.When(x => x.Sees).Fight();
            m.When(x => x.Lost).Search(12);
            m.When(x => x.Noise != null).Investigate();
            if (round.Length > 0) m.Otherwise.Patrol(round); else m.Otherwise.Idle(shield ? 0 : 3);
        });
    }
    /// <summary>Small and quick, with a bow. It keeps away from blades, runs when somebody gets close, and never fights alone for long.</summary>
    public static Mind Archer(Vector3 at, float yaw, string band)
    {
        var n = Body("goblin", "Archer", at, yaw, 40, 1.12f); n.Add<Fighter>(f => { f.Stance = Stance.Bow; f.Bulk = .7f; f.Light = [new("loose", 15) { Before = "draw", Missile = Arms.Arrow(feathers: "#c8501e"), Pace = 34, Range = new(7, 34) }]; });
        return n.Add<Mind>(m =>
        {
            m.Band = band; m.Skill = .5f; m.Bravery = .5f; m.Run = 5;
            Sleep(m); m.When(x => x.Sees && x.Far < 4.5f).Flee().For(1.6f).Rest(5);
            m.When(x => x.Afraid).Flee();
            m.When(x => x.Sees).Fight();
            m.When(x => x.Lost).Search(8);
            m.When(x => x.Noise != null).Investigate();
            m.Otherwise.Guard();
        });
    }
    /// <summary>The smith. Slow and never afraid; from afar it comes running and jumps. Its club has to be stepped away from, no shield helps.</summary>
    public static Mind Brute(Vector3 at, float yaw, string band)
    {
        var n = Body("ogre", "Brute", at, yaw, 380, 1, 2.2f); n.Add<Fighter>(f => { f.Stance = Stance.Heavy; f.Weapon = Arms.Club(1.6f, true); f.Bulk = 3; f.Strength = .8f; f.Light = [new("sweep", 34, 2.6f), new("backsweep", 30, 2)]; f.Heavy = [new("smash", 44, 3) { Quake = 2, Sure = true, Often = .6f, Rest = 4 }, Leap]; });
        return n.Add<Mind>(m => { m.Band = band; m.Bravery = 1; m.Skill = .55f; m.Walk = 1.6f; m.Run = 3.6f; Sleep(m); m.When(x => x.Sees || x.Lost && x.Unseen < 6).Fight(); m.When(x => x.Lost).Search(10); m.When(x => x.Noise != null).Investigate(); m.Otherwise.Idle(4); });
    }
    /// <summary>Before anything else: who is cold sits there like a figure of coal.</summary>
    static void Sleep(Mind m) { var heat = m.Get<Embers>()!; m.When(_ => heat.Cold).Do("lie cold", x => x.Settle("sit")); }
    public static Node Burning(Vector3 at, float yaw) => Body("knight", "Abbot", at, yaw, 1000, 1.7f, 2.6f, 4);
    public static Attack Leap => new("leap", 42, 3) { Quake = 2.6f, Sure = true, Range = new(4.2f, 8), Rest = 9, Often = 2 };
}

/// <summary>The heat in somebody burnt: it flares when they are hit and goes out when they fall. Then they turn to ash.</summary>
sealed class Embers : Component
{
    public float Heat = 1.6f;
    /// <summary>Burnt out and still, until a fire is lit nearby.</summary>
    public bool Cold { get; set { field = value; life ??= Get<Health>()!; life.Ignored = value; if (Get<Senses>() is { } s) s.Enabled = !value; if (!value) sparks?.Burst(40, Position + Vector3.UnitY, Vector3.UnitY); } } float now; ModelView view = null!; Particles? sparks; Health life = null!; float dead;
    public override void Start()
    {
        view = Get<ModelView>()!; life = Get<Health>()!; now = Cold ? 0 : Heat; life.Hurt += d => { now = Heat * 3.2f; sparks!.Burst(26, d.Point, d.Push.Unit(Vector3.UnitY)); };
        sparks = Node.Spawn("Embers", new(0, 1.1f, 0)).Add<Particles>(p => { p.Material = new() { Map = Fx.Dot, Blend = Blend.Add, Glow = new(1, .45f, .12f), GlowPower = 22 }; p.Max = 160; p.Rate = 5; p.Life = 1.8f; p.Size = .013f; p.Grow = .2f; p.Random = 1; p.Spread = .7f; p.Velocity = Vector3.UnitY * .7f; p.Gravity = Vector3.UnitY * .5f; p.Turn = 0; p.FadeOut = .5f; });
    }
    public override void Frame()
    {
        now = Maths.Damp(now, life.Dead || Cold ? 0 : Heat, life.Dead ? 1.1f : Cold ? 5 : 1.4f, Time.Delta); view.Glow = new(now, now, now); sparks!.Enabled = !Cold; if (!life.Dead) return;
        if (dead == 0) sparks!.Rate = 60; dead += Time.Delta; if (dead > 2) sparks!.Rate = 0; if (dead > 7) view.Fade = Maths.Clamp01((dead - 7) / 2);
    }
    public override void Tick() { if (life.Dead && dead > 9.2f) Node.Destroy(); }
}
