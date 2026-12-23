/// <summary>Somebody hits the air in front of them, and whoever is there flies.</summary>
public record struct Shove(Robot? By, Vector3 At, Vector3 Way);
/// <summary>A bomb went off.</summary>
public record struct Burst(Vector3 At);

/// <summary>One of the players. What it looks like and what can be done to it, the same on every machine. Pilot and Brain, which steer it, only run where it belongs.</summary>
public sealed class Robot : Component
{
    public static readonly Color[] Colors = ["#ff7a3c", "#2fb6ff", "#ffd23f", "#5fd068", "#c77dff", "#ff5d8f", "#f3f0ea", "#39e0c8"];
    [Synced] public int Place; [Synced] public string Name = "";
    /// <summary>Which of the people at its owner's machine it belongs to, from 1 on. 0 is a robot that plays by itself.</summary>
    [Synced] public int Player;
    public bool Bot => Player == 0;
    /// <summary>How often it was hit in this round. The more, the further it flies.</summary>
    [Synced] public int Hits;
    [Synced] public bool Out = true;
    int round = -1; float stunned, tired, dashing; Vector3 dash; bool wet; public ModelView Look = null!; Animator figure = null!;
    public Color Color => Colors[Place % Colors.Length];
    public Character Body => Get<Character>()!;
    public bool Ready => tired <= 0 && stunned <= 0 && !Out;
    public bool Stunned => stunned > 0;

    public override void Start()
    {
        if (Mine && Seats.Count > 1) Node.Seat = Player; Look = World.Model("engine/models/lark.glb"); Look.Node.SetParent(Node, keepWorld: false); figure = Look.Node.Add<Animator>(); Look.Node.Add<Gait>();
        Look.Tint = Color.Mix(Color.White, Color, .8f);
        Hear<Shove>((s, _) => { if (s.By == this) Swing(s); if (Mine && !Out && s.By != this && (Position + Vector3.UnitY * .8f - s.At) is var to && to.Length() < 2.3f && Vector3.Dot(to.Unit(), s.Way) > .25f) Fly((s.Way + to.Flat().Unit() * .6f).Unit(), 8.5f); });
        Hear<Burst>((b, _) => { var to = Position - b.At; if (Mine && !Out && to.Length() < 4.5f) Fly(to.Flat().Unit(Vector3.UnitZ), 12 * (1.2f - to.Length() / 4.5f)); });
    }
    void Fly(Vector3 way, float speed) { float k = 1 + Hits * .16f; ++Hits; stunned = .5f + .05f * Hits; Body.Velocity = way.Flat().Unit() * speed * k + Vector3.UnitY * (3.6f + .5f * k); if (Get<Pilot>() is { Enabled: true }) Camera.Shake(.35f); }
    void Swing(Shove s)
    {
        figure.Overlay("Interact", fade: .06f, speed: 2.2f); Sound.Play("engine/sounds/whoosh", s.At, .8f); Sound.Play("engine/sounds/hit_soft", s.At, .35f);
        World.Spawn("Ring", s.At + s.Way * .5f, Maths.Look(s.Way)).Add<Ring>(r => r.Color = Color);
    }
    /// <summary>Hit whatever is in front.</summary>
    public void Push(Vector3 way) { if (!Ready) return; tired = .55f; way = way.Flat().Unit(Node.Forward); Node.Rotation = Maths.Look(way); Net.Send(new Shove(this, Position + Vector3.UnitY * .9f + way * .4f, way)); }
    /// <summary>A short burst of speed, out of the way or over a gap.</summary>
    public void Dash(Vector3 way) { if (!Ready || dashing > -1.1f) return; dashing = .2f; dash = way.Flat().Unit(Node.Forward) * 13; Sound.Play("engine/sounds/whoosh", Position, .4f); Fx.Dust(Position, .35f, "#ffffff"); }

    public override void Tick()
    {
        Look.Node.Active = !Out || Position.Y < Arena.Top - 1 && Position.Y > -3;
        if (Position.Y < .1f != wet) { wet = !wet; if (wet && Match.Now.Phase == Phase.Fight) { Fx.Splash(Position with { Y = 0 }, 2.2f); if (Get<Pilot>() is { Enabled: true }) Sound.Play("engine/sounds/fail", .5f); } }
        if (!Mine) return;
        tired -= Time.Step; stunned -= Time.Step; dashing -= Time.Step; var body = Body;
        if (round != Match.Now.Round && Match.Now.Phase == Phase.Ready) { round = Match.Now.Round; (Out, Hits, stunned, tired) = (false, 0, 0, 0); var at = Spot(Place); Node.Teleport(at, Maths.Look(-at.Flat())); Get<ThirdPerson>()!.Yaw = Get<ThirdPerson>()!.Heading = Maths.Look(-at.Flat()).ToAngles().Y; }
        if (Stunned || Out || Match.Now.Phase == Phase.Ready) body.Wish = default;
        body.Grip = Stunned ? 5 : 60; body.AirControl = Stunned ? 0 : .35f; if (dashing > 0) body.Velocity = dash with { Y = MathF.Max(0, body.Velocity.Y) };
        if (!Out && Position.Y < 0) { Out = true; body.Velocity = default; }
        if (Out) { body.Velocity = default; Node.Teleport(new(Place * 3, -40, 0)); }
        else if (body.Wish.LengthSquared() > .02f && !Stunned) Node.Rotation = Quaternion.Slerp(Rotation, Maths.Look(body.Wish), 1 - MathF.Exp(-14 * Time.Step));
    }
    public static Vector3 Spot(int place) => Vector3.Transform(new(0, Arena.Top + .1f, Arena.Size * 5.2f), Maths.Yaw(place * 45 + 30));

    /// <summary>The name over its head, for whoever draws right now.</summary>
    public void Tag()
    {
        if (Out) return; var at = Camera.ToScreen(Position + Vector3.UnitY * 2.15f); if (at.Z <= 0) return;
        float size = Math.Clamp(260 / at.Z, 16, 24), wide = Ui.Measure(Name, size, Font.Strong) + 34; var r = new Rect(at.X - wide / 2, at.Y - size, wide, size * 1.5f);
        using var fade = Ui.Fade(Maths.Clamp01(3 - at.Z / 22)); Ui.Box(r, "#0c1418a0", r.H / 2); Ui.Circle(new(r.X + r.H / 2, r.Y + r.H / 2), size * .3f, Color); Ui.Text(Name, r.X + r.H * .95f, r.Y + size * .2f, size, font: Font.Strong);
    }
}

/// <summary>A wave of air that spreads and fades.</summary>
sealed class Ring : Component
{
    static readonly Mesh shape = Mesh.Torus(.5f, .035f, 40); public Color Color; float age; MeshView view = null!;
    public override void Start() => view = Node.Spawn("Wave", default, Maths.Angles(90, 0)).Add<MeshView>(v => { v.Mesh = shape; v.Material = new(Color.Black, 1) { Look = Look.Unlit, Blend = Blend.Add, Glow = Color, GlowPower = 5, NoShadow = true }; v.Shadows = false; });
    public override void Frame() { age += Time.Delta; float t = age / .3f; if (t >= 1) { Node.Destroy(); return; } Position += Node.Forward * 5.5f * Time.Delta; view.Node.LocalScale = new Vector3(1, 1 - t * .6f, 1) * (.5f + 2.6f * MathF.Sqrt(t)); view.Fade = t; }
}

/// <summary>Reads keys, mouse and gamepad for your own robot.</summary>
[OwnerOnly]
public sealed class Pilot : Component
{
    public override void Tick()
    {
        var r = Get<Robot>()!; var view = Get<ThirdPerson>()!; var move = PauseMenu.Showing ? default : Input.Move; var way = Vector3.Transform(new(move.X, 0, move.Y), Maths.Yaw(view.Yaw));
        r.Body.Wish = way; if (PauseMenu.Showing || r.Stunned) return;
        if (Input.Pressed("Jump")) r.Body.Jump(); if (Input.Pressed("Shove")) r.Push(Vector3.Transform(Vector3.UnitZ, Maths.Yaw(view.Yaw))); if (Input.Pressed("Dash")) r.Dash(way);
    }
}

/// <summary>Plays for a robot without a player: stays on what stands, chases whoever is near and shoves them towards the edge.</summary>
[OwnerOnly]
public sealed class Brain : Component
{
    float think, nerve; Vector3 way; readonly Rng rng = new(Rng.Game.Next());
    public override void Tick()
    {
        var r = Get<Robot>()!; if (!r.Bot || r.Out || Match.Now.Phase != Phase.Fight) { if (r.Bot) r.Body.Wish = default; return; }
        if ((think -= Time.Step) <= 0) { think = rng.Range(.09f, .16f); way = Think(r); }
        r.Body.Wish = way; if (!Arena.Now.Safe(Position + r.Body.Velocity.Flat() * .28f + way * .5f) && r.Body.Grounded && !r.Stunned) { if (Arena.Now.Safe(Position + way * 3.4f)) r.Body.Jump(); else r.Body.Wish = Home(r); }
    }
    /// <summary>To the nearest column that still stands, better one near the middle.</summary>
    Vector3 Home(Robot r) { Arena.Column? best = null; float least = 1e9f; foreach (var c in Arena.Now.Columns) if (c.Solid) { float cost = (c.At - Position).Flat().Length() + c.At.Flat().Length() * .35f; if (cost < least) (least, best) = (cost, c); } return best == null ? default : (best.At - Position).Flat().ClampLength(1); }
    Vector3 Think(Robot r)
    {
        nerve = Maths.Lerp(nerve, rng.Range(0f, 1f), .08f); var here = Arena.Now.Under(Position); if (here is not { Solid: true }) return Home(r).Unit();
        if (World.All<Bomb>().FirstOrDefault(b => Vector3.Distance(b.Position, Position) < 3.4f) is { } bomb) { if (Vector3.Distance(bomb.Position, Position) < 1.7f && nerve > .5f) r.Push(bomb.Position - Position); return (Position - bomb.Position).Flat().Unit() * .6f + Home(r) * .7f; }
        var prey = World.All<Robot>().Where(o => o != r && !o.Out && o.Position.Y > 1).MinBy(o => Vector3.Distance(o.Position, Position) - o.Hits * .4f); if (prey == null) return Home(r) * .5f;
        var to = (prey.Position - Position).Flat(); float far = to.Length(), mine = Position.Flat().Length(), theirs = prey.Position.Flat().Length();
        if (far < 1.9f && r.Ready && rng.Chance(.3f + nerve * .3f)) { r.Push(to); return default; }
        // Come from the inside, so that the push goes out
        var from = prey.Position - prey.Position.Flat().Unit() * 1.1f; var side = Vector3.Cross(Vector3.UnitY, to.Unit()) * (nerve - .5f);
        if (mine > theirs + .8f && far < 3) return (-Position.Flat().Unit() + side).Unit(); return ((from - Position).Flat().Unit() + side * .8f).Unit() * (.6f + nerve * .4f);
    }
}

/// <summary>Drops from the sky, rolls, blinks and goes off. It can be shoved like anyone else.</summary>
public sealed class Bomb : Component
{
    static readonly Mesh shape = Mesh.Build(b => { b.Part(Surfaces.Plastic("#23262b", .25f)); b.Ball(default, .34f, 36); b.Part(Surfaces.Metal()); b.Cylinder(new(0, .35f, 0), .1f, .09f, .1f, 20); });
    float age; MeshView view = null!; Light glow = null!;
    public override void Start()
    {
        view = Node.Add<MeshView>(v => v.Mesh = shape); Node.Add<Body>(b => { b.Shapes = [Shape.Ball(.34f)]; b.Mass = 14; b.Bounce = .35f; b.SpinDrag = 1.2f; b.Drag = .25f; }); glow = Node.Add<Light>(l => { l.Color = "#ff5a2a"; l.Range = 5; l.Power = 0; });
        Get<Explosive>()!.Exploded += () => { if (Mine) Net.Send(new Burst(Position)); };
        Hear<Shove>((s, _) => { if (Mine && Position - s.At is var to && to.Length() < 2.3f && Vector3.Dot(to.Unit(), s.Way) > .1f) Get<Body>()!.Velocity = s.Way * 9.5f + Vector3.UnitY * 2.5f; });
    }
    public override void Tick() { age += Time.Step; float beat = MathF.Sin(age * age * 5); view.Glow = beat > .2f ? new Color(4, .6f, .2f) : Color.Black; glow.Power = beat > .2f ? 40 : 0; if (beat > .2f && MathF.Sin((age - Time.Step) * (age - Time.Step) * 5) <= .2f) Sound.Play("engine/sounds/tick", Position, .5f); if (Mine && Position.Y < -1) Node.Destroy(); }
}
