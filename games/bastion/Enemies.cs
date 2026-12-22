/// <summary>A sort of attacker: what it looks like, what it carries and what it takes to bring it down.</summary>
sealed record Breed(string Name, string Model, float Scale, float Life, float Speed, int Gold, int Harm, Action<ModelView, Rng> Arm)
{
    static readonly Mesh[] shields = [Arms.Shield("#b03a24", true), Arms.Shield("#c98f2e", true), Arms.Shield("#d8ccb0", true, "#b03a24")];
    public static readonly Breed
        Goblin = new("Goblin", "goblin", 1.7f, 62, 2.4f, 5, 1, (v, r) => { Liveries.Goblin(v); v.Hold(r.Pick([Arms.Sword(.38f), Arms.Club(.6f), Arms.Axe(.55f, .13f), Arms.Spear(1.5f)])); }),
        Raider = new("Raider", "raider", 1.55f, 85, 2.6f, 6, 1, (v, r) => { Liveries.Raider(v, r); v.Hold(r.Pick([Arms.Axe(), Arms.Sword(.8f), Arms.Spear()])); if (r.Chance(.7f)) v.Strap(r.Pick(shields)); }),
        Hound = new("Hound", "dog", 1.9f, 48, 4.6f, 5, 1, (v, _) => { v.Tint = "#8d8a94"; }),
        Knight = new("Dark knight", "knight", 1.65f, 230, 1.8f, 11, 2, (v, r) => { Liveries.Dark(v); v.Hold(r.Pick([Arms.Sword(1), Arms.Hammer()])); v.Strap(Arms.Shield("#1d1c20", cross: "#7a1a16")); }),
        Ogre = new("Ogre", "ogre", 1.75f, 2600, 1.5f, 120, 10, (v, _) => v.Hold(Arms.Club(1.7f, true), thick: .07f));
    public bool Beast => Model == "dog";
}

/// <summary>One figure in the colours of one side or the other.</summary>
static class Liveries
{
    static readonly Material blue = Surfaces.Fabric("#2b4f94"), gold = Surfaces.Fabric("#d9a93c"), green = Surfaces.Fabric("#4d5a34"), black = Surfaces.Fabric("#1a181b"), red = Surfaces.Fabric("#7a1a16"), navy = Surfaces.Fabric("#1d3566"), blood = Surfaces.Fabric("#4a0f0d"),
        burnt = Surfaces.Metal(rust: .12f, brushed: .3f, polish: .3f, color: "#34353b"), chain = Surfaces.Metal(rust: .2f, color: "#26272b");
    static readonly Material[] wools = [Surfaces.Fabric("#a33a26"), Surfaces.Fabric("#8c2f2a"), Surfaces.Fabric("#b5572a")]; static readonly Material ochre = Surfaces.Fabric("#b98a3e");
    public static void Goblin(ModelView v) => v.Dress("linen", ochre);
    public static void Raider(ModelView v, Rng r) => v.Dress(r.Chance(.5f) ? "leather" : "wool", r.Pick(wools));
    public static void Defender(ModelView v) => v.Dress("cloth", blue).Dress("cape", navy).Dress("emblem", gold);
    public static void Archer(ModelView v) => v.Dress("leather", blue).Dress("fur", green);
    public static void Dark(ModelView v) => v.Dress("cloth", black).Dress("cape", blood).Dress("emblem", red).Dress("plate", burnt).Dress("mail", chain);
}

/// <summary>One attacker on the road. The Traveller moves it, the Gait walks it, Health is the engine's; Match keeps the list of those alive.</summary>
sealed class Enemy : Component
{
    public Breed Breed = Breed.Goblin;
    public Match Match = null!;
    /// <summary>Where it starts, in metres along the road.</summary>
    public float From;
    public Health Life = null!;
    Traveller way = null!; ModelView view = null!; Animator animator = null!; Ragdoll? limp; Color plain;
    float slow, slowLeft, fallen, flash, tall = 1;

    /// <summary>Still on its feet. The node lives on for a while after that.</summary>
    public bool Stands => !Life.Dead;
    public bool Slowed => slowLeft > 0;
    /// <summary>Metres along the road.</summary>
    public float Along => way.Along;
    /// <summary>Where shots should aim, and the top of its head.</summary>
    public Vector3 Chest => Position + new Vector3(0, tall * .62f * Breed.Scale, 0);
    public Vector3 Crown => Position + new Vector3(0, tall * Breed.Scale + .25f, 0);
    /// <summary>Where its chest will be in this many seconds.</summary>
    public Vector3 Ahead(float seconds) => way.Ahead(seconds) + (Chest - Position);

    public override void Start()
    {
        var rng = Rng.Game; Node.LocalScale = Vector3.One * Breed.Scale * rng.Range(.95f, 1.06f);
        view = Node.Add<ModelView>(v => v.Model = Model.Load($"engine/models/{Breed.Model}.glb")); Breed.Arm(view, rng); plain = view.Tint; tall = view.Model!.Bounds.Max.Y;
        animator = Node.Add<Animator>(); Node.Add<Gait>(g => g.Sounds = false);
        way = Node.Add<Traveller>(t => { t.Route = Route.Way; t.OnLand = true; t.Along = From; t.Aside = rng.Range(-1.6f, 1.6f); t.Speed = Breed.Speed; });
        way.Reached += () => { Match.Breach(this); Node.Destroy(); };
        float life = Breed.Life * Match.Toughness(Math.Max(1, Match.Wave)); Life = Node.Add<Health>(h => { h.Max = h.Life = life; h.Team = 2; }); Life.Died += Die;
        if (Breed == Breed.Ogre) Steps();
    }
    /// <summary>The ground shakes under an ogre.</summary>
    void Steps() => Every(.62f, () => { if (Stands) { Sfx.At("engine/sounds/impact", Position, .35f, .6f); Fx.Dust(Position, .8f, strength: .5f); } return Stands; });

    /// <summary>Slows it by a share for some seconds. The strongest one counts.</summary>
    public void Chill(float share, float seconds)
    {
        if (!Stands) return;
        slow = Slowed ? MathF.Max(slow, share) : share; slowLeft = MathF.Max(slowLeft, seconds); way.Speed = Breed.Speed * (1 - slow); view.Tint = Color.Mix(plain, "#7fc4ff", .7f);
    }
    /// <summary>Take a blow. A push throws the dead through the air.</summary>
    public void Hurt(float amount, Vector3 push = default) { if (!Stands) return; flash = .09f; Life.Take(new Damage(amount, Chest, push)); }

    static int thrown;
    void Die(Damage last)
    {
        Match.Fell(this); view.Tint = plain; view.Flash = default; way.Enabled = false; Get<Gait>()!.Control = false; fallen = .001f;
        Fx.Puff(Chest, Vector3.UnitY, Breed == Breed.Goblin || Breed == Breed.Ogre ? "#4a5a28" : "#6a4a3a", Breed.Scale); Sfx.At("engine/sounds/hit_soft", Position, .8f, Breed == Breed.Ogre ? .5f : Rng.Game.Range(.8f, 1.15f));
        if (last.Push != default && thrown < 14) { ++thrown; limp = Node.Add<Ragdoll>(); World.Ready(limp); limp.Fall(last.Push); }
        else animator.Play("die", .1f, loop: false, restart: true);
        if (Breed == Breed.Ogre) { Camera.Shake(.5f); After(.9f, () => { Fx.Dust(Position, 4); Sfx.At("engine/sounds/impact", Position, 1, .6f); }); }
    }
    public override void Stop() { if (limp != null) --thrown; }

    public override void Tick()
    {
        if (fallen > 0)
        {
            // The dead lie for a while, then the earth takes them
            fallen += Time.Delta; if (limp == null && fallen > 5) Node.Position -= new Vector3(0, Time.Delta * .4f, 0); if (fallen > (limp == null ? 7 : 5)) Node.Destroy();
            return;
        }
        if (flash > 0) { flash -= Time.Delta; view.Flash = flash > 0 ? new Color(.55f, .38f, .22f) : default; }
        if (slowLeft > 0 && (slowLeft -= Time.Delta) <= 0) { way.Speed = Breed.Speed; view.Tint = plain; }
    }
}
