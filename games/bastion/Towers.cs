enum Kind { Archer, Bombard, Frost }

/// <summary>One level of a tower: what it costs to get there and what it does.</summary>
sealed record Rank(int Cost, float Range, float Damage, float Reload, float Splash = 0, float Slow = 0);

/// <summary>Name, words and levels of the three towers.</summary>
sealed record TowerType(Kind Kind, string Name, string Blurb, string Icon, Color Color, Rank[] Ranks)
{
    public static readonly TowerType[] All =
    [
        new(Kind.Archer, "Watchtower", "Quick arrows, one at a time", "bow-arrow", "#e8b04a", [new(70, 11, 14, .5f), new(60, 12.5f, 22, .42f), new(110, 14, 36, .34f)]),
        new(Kind.Bombard, "Bombard", "Slow, but hits a whole crowd", "bomb", "#e8633c", [new(130, 12, 38, 2.2f, Splash: 3), new(110, 13.5f, 70, 2, Splash: 3.4f), new(180, 15, 125, 1.8f, Splash: 4)]),
        new(Kind.Frost, "Frost spire", "Chills everyone it hits", "snowflake", "#5cc4ff", [new(90, 10, 6, 1.1f, Splash: 2.2f, Slow: .4f), new(80, 11, 11, .95f, Splash: 2.6f, Slow: .5f), new(130, 12.5f, 20, .8f, Splash: 3, Slow: .6f)]),
    ];
    public static TowerType Of(Kind k) => All[(int)k];
}

/// <summary>A placed tower: picks the attacker nearest to the gate within range and shoots at it.</summary>
sealed class Tower : Component
{
    public Kind Kind;
    public Match Match = null!;
    public int Level;
    /// <summary>Gold put into it, for the price of selling.</summary>
    public int Spent;
    public TowerType Type => TowerType.Of(Kind);
    public Rank Rank => Type.Ranks[Level];
    public bool Best => Level == Type.Ranks.Length - 1;
    public int SellPrice => Spent * 7 / 10;
    float wait, yaw = 180, kick, risen = 1; int next; Node? body, head, barrel; readonly List<Bowman> men = [];

    public override void Start() => Build();
    public void Upgrade() { ++Level; Build(); }

    void Build()
    {
        body?.Destroy(); head?.Destroy(); men.Clear(); barrel = null; risen = 0;
        body = World.Show(Models.Base(Kind, Level), null, Position, body: BodyKind.Static, name: "Tower"); body.SetParent(Node);
        head = Node.Spawn("Head", new(0, Models.Top(Kind, Level), 0)); head.LocalRotation = Maths.Yaw(yaw);
        if (Kind == Kind.Archer)
        {
            // A better tower has more bowmen on it
            Vector3[] places = Level switch { 0 => [new(0, 0, .35f)], 1 => [new(-.62f, 0, .4f), new(.62f, 0, .2f)], _ => [new(-.72f, 0, .5f), new(.72f, 0, .5f), new(0, 0, -.45f)] };
            foreach (var p in places) men.Add(head.Spawn("Bowman", p).Add<Bowman>());
        }
        else if (Kind == Kind.Bombard)
        {
            float s = 1 + Level * .16f; head.Add<MeshView>(v => v.Mesh = Models.Head(Kind, Level));
            barrel = head.Spawn("Barrel", new(0, .78f * s, .1f)); barrel.LocalScale = Vector3.One * s; barrel.Add<MeshView>(v => v.Mesh = Models.Barrel);
        }
        else { head.Add<MeshView>(v => v.Mesh = Models.Head(Kind, Level)); head.Spawn("Glow", new(0, 1.2f, 0)).Add<Light>(l => { l.Color = "#5cc4ff"; l.Power = 18 + Level * 14; l.Range = 8; }); }
    }

    public override void Frame()
    {
        // It rises out of the ground, and the gun kicks
        if (risen < 1) { risen = MathF.Min(1, risen + App.FrameStep * 2.2f); float s = Ease.Back.At(risen); Node.LocalScale = new(1, MathF.Max(.02f, s), 1); }
        if (barrel != null) { kick = Maths.Damp(kick, 0, 5, App.FrameStep); barrel.LocalPosition = barrel.LocalPosition with { Z = .1f - kick * .42f }; }
    }

    public override void Tick()
    {
        if (head == null) return;
        wait -= Time.Delta; if (Kind == Kind.Frost) head.LocalRotation = Maths.Yaw((float)Time.Now * 24);
        Enemy? target = null; float reach = Rank.Range * Rank.Range;
        foreach (var e in Match.Attackers) if (e.Stands && (e.Position - Position).Flat().LengthSquared() <= reach && (target == null || e.Along > target.Along)) target = e;
        foreach (var m in men) m.Aim(target, 1 - wait / Rank.Reload);
        if (target == null) return;
        if (Kind != Kind.Frost)
        {
            var way = target.Position - Position; float want = MathF.Atan2(way.X, way.Z) / Maths.Degrees, turn = Maths.AngleDelta(yaw * Maths.Degrees, want * Maths.Degrees) / Maths.Degrees; yaw += Math.Clamp(turn, -420 * Time.Delta, 420 * Time.Delta); head.LocalRotation = Maths.Yaw(yaw);
            if (MathF.Abs(turn) > 25) return;
        }
        if (wait > 0) return;
        wait = Rank.Reload; kick = 1;
        var from = Kind switch { Kind.Archer => men[next++ % men.Count].Loose(), Kind.Bombard => barrel!.ToWorld(new(0, .5f, 1.05f)), _ => head.Position + new Vector3(0, 1.6f, 0) };
        Shot.Fire(this, target, from);
    }
}

/// <summary>Stands on a watchtower and draws a longbow. The left hand holds the bow, the right one the string; Grip moves the arms.</summary>
sealed class Bowman : Component
{
    const float Scale = 1.5f;
    static readonly Hold bow = new(default, Vector3.UnitY, new(-1, 0, -.25f), .0175f);
    ModelView man = null!; Node item = null!, arrow = null!; Grip grip = null!; Animator animator = null!; float drawn, aim; Vector3 mark; bool aiming;

    public override void Start()
    {
        // The body stands sideways to the target
        man = World.Model("engine/models/raider.glb", default, Scale); Liveries.Archer(man); man.Node.SetParent(Node); man.Node.LocalPosition = default; man.Node.LocalRotation = Maths.Yaw(52);
        animator = man.Node.Add<Animator>(a => { a.Clip = "idle"; a.Speed = Rng.Game.Range(.85f, 1.15f); });
        item = Node.Spawn("Bow", new(-.12f, 1.42f * Scale, .62f * Scale)); item.LocalScale = Vector3.One * Scale; item.Add<MeshView>(v => v.Mesh = Arms.Bow());
        arrow = item.Spawn("Arrow"); arrow.Add<MeshView>(v => v.Mesh = Arms.Arrow());
        grip = man.Node.Add<Grip>(g => { g.Item = item; g.Left = bow; g.LeftElbow = new(-.9f, .9f, .5f); g.RightElbow = new(.9f, 1.55f, -.6f); });
    }
    /// <summary>Follow a target. Ready goes from 0 after a shot to 1 when the next one may fly.</summary>
    public void Aim(Enemy? target, float ready) { aiming = target != null; if (target != null) mark = target.Chest; drawn = Math.Clamp((ready - .3f) / .5f, 0, 1); }
    /// <summary>Let go. Returns where the arrow starts.</summary>
    public Vector3 Loose() { drawn = 0; return arrow.Position; }

    public override void LateTick()
    {
        aim = Maths.Damp(aim, aiming ? 1 : 0, 7, Time.Delta); float pull = aim * drawn * .46f;
        // At rest the bow hangs low and slanted
        var up = Node.Position + Vector3.UnitY * 1.42f * Scale; var level = aiming || aim > .05f ? Maths.Look((mark - up).Unit(Node.Forward)) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .2f) : Node.Rotation;
        item.LocalPosition = Vector3.Lerp(new(-.3f, .98f, .34f), new(-.1f, 1.43f, .6f), Maths.Smooth(0, 1, aim)) * Scale;
        item.Rotation = Quaternion.Slerp(Node.Rotation * Maths.Angles(38, -20, 50), level, Maths.Smooth(0, 1, aim));
        item.Get<MeshView>()!.Mesh = Arms.Bow(pull); arrow.LocalPosition = Arms.Nock(pull); arrow.Active = aim > .5f && drawn > .02f;
        // The other hand hooks the string with two fingers and draws it to the cheek
        grip.Right = new(Arms.Nock(pull) + new Vector3(0, -.012f, 0), Vector3.UnitY, new(.55f, 0, -.8f), .008f); grip.RightWeight = Maths.Smooth(.2f, .8f, aim);
        if (aiming) animator.LookAt("Bip01 Head", mark);
    }
}

/// <summary>An arrow, a cannonball or a splinter of ice on its way.</summary>
sealed class Shot : Component
{
    Match match = null!; Kind kind; Rank rank = null!; Enemy target = null!; Vector3 from, to; float time, flight, arc;

    public static void Fire(Tower tower, Enemy target, Vector3 from)
    {
        var (kind, rank) = (tower.Kind, tower.Rank); float flight = MathF.Max(.12f, Vector3.Distance(from, target.Chest) / (kind switch { Kind.Archer => 38, Kind.Bombard => 16, _ => 22 })) + (kind == Kind.Bombard ? .35f : 0);
        var node = World.Spawn("Shot", from);
        var shot = node.Add<Shot>(s =>
        {
            (s.match, s.kind, s.rank, s.target, s.from, s.flight) = (tower.Match, kind, rank, target, from, flight);
            s.to = target.Ahead(flight); s.arc = kind switch { Kind.Bombard => 5, Kind.Archer => .5f, _ => .9f }; if (kind == Kind.Bombard) s.to = Level.Land.On(s.to.X, s.to.Z, .3f);
        });
        node.Add<MeshView>(v => v.Mesh = kind switch { Kind.Archer => Arms.Arrow(), Kind.Bombard => Models.Ball, _ => Models.Splinter });
        if (kind == Kind.Archer) node.LocalScale = Vector3.One * 1.6f;
        var (width, life, color) = kind switch { Kind.Archer => (.05f, .12f, new Color(1, .95f, .85f, .4f)), Kind.Bombard => (.4f, .35f, new Color(.5f, .48f, .45f, .55f)), _ => (.26f, .14f, new Color(.45f, .8f, 1, .6f)) };
        node.Add<Trail>(t => { t.Width = width; t.Life = life; t.Color = color; t.End = color.Fade(0); t.Add = kind == Kind.Frost; });
        node.Teleport(from, Maths.Look((shot.to - from).Unit()));
        if (kind == Kind.Archer) Sfx.At("engine/sounds/whoosh", from, .45f, Rng.Game.Range(1.6f, 2));
        else if (kind == Kind.Frost) Sfx.At("engine/sounds/zap", from, .3f, Rng.Game.Range(1.3f, 1.7f));
        else { Sfx.At("engine/sounds/boom_small", from, .9f, Rng.Game.Range(.8f, 1)); Fx.Muzzle(from, (Vector3.UnitY + (shot.to - from).Flat().Unit() * 1.8f).Unit(), 3); Fx.Smoke(from, 1.1f, "#c9c4ba", 3); }
    }

    public override void Tick()
    {
        time += Time.Delta; float t = Maths.Clamp01(time / flight);
        // Arrows and ice follow their mark, a cannonball lands where it was aimed
        if (kind != Kind.Bombard && target.Node.Alive && target.Stands) to = Vector3.Lerp(to, target.Chest, t);
        var at = Vector3.Lerp(from, to, t) + new Vector3(0, arc * 4 * t * (1 - t), 0);
        if (Vector3.DistanceSquared(at, Position) > 1e-6f) Node.Rotation = Maths.Look((at - Position).Unit());
        Node.Position = at; if (t >= 1) { Land(); Node.Destroy(); }
    }

    void Land()
    {
        if (rank.Splash <= 0) { if (target.Node.Alive) target.Hurt(rank.Damage); Sfx.At("engine/sounds/hit_wood", to, .25f, 1.4f); return; }
        foreach (var e in match.Attackers.ToArray())
        {
            var d = (e.Position - to).Flat(); if (!e.Stands || d.Length() > rank.Splash) continue;
            if (rank.Slow > 0) e.Chill(rank.Slow, 1.8f);
            e.Hurt(rank.Damage, kind == Kind.Bombard ? d.Unit(Vector3.UnitX) * Rng.Game.Range(2.5f, 5) + new Vector3(0, Rng.Game.Range(4, 7f), 0) : default);
        }
        if (kind == Kind.Frost) { Fx.Puff(to, Vector3.UnitY, "#cdeeff", 1.6f); Fx.Sparks(to, Vector3.UnitY, 12, "#8fd8ff", .5f); Sfx.At("engine/sounds/hit_stone", to, .2f, 2); return; }
        Fx.Explosion(Level.Land.On(to.X, to.Z), rank.Splash * .55f); Camera.Shake(.12f);
    }
}

/// <summary>Sounds in the world, never a dozen of one kind at once.</summary>
static class Sfx
{
    static readonly Dictionary<string, double> last = [];
    public static void At(string name, Vector3 at, float gain, float pitch = 1) { if (last.TryGetValue(name, out var when) && Time.Now - when is >= 0 and < .06) return; last[name] = Time.Now; Sound.Play(name, at, gain, pitch, range: 160, near: 22); }
}
