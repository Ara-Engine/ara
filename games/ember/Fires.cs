/// <summary>An iron bowl on three legs. The abbey's fires have gone out; whoever carries an ember lights them again. A lit one heals, fills the flask, and is where one wakes up after falling.</summary>
sealed class Brazier : Component
{
    public int Index; public float Size = 1; Node? fire; bool lit;
    static Mesh Bowl => field ??= Mesh.Build(b =>
    {
        b.Detail = true; b.Part(Abbey.Iron); b.Lathe(default, [new(.0f, .98f), new(.3f, 1.02f), new(.43f, 1.16f), new(.47f, 1.24f), new(.5f, 1.24f), new(.5f, 1.2f), new(.46f, 1.12f), new(.33f, .94f), new(0, .86f)], 28);
        for (int i = 0; i < 3; ++i) { Vector3 P(float r, float y) => Vector3.Transform(new(0, y, r), Maths.Yaw(i * 120)); b.Tube([P(.44f, 1.2f), P(.4f, .95f), P(.24f, .6f), P(.26f, .3f), P(.44f, .03f), P(.52f, .02f)], _ => .024f, 8); }
        b.Torus(new(0, .56f, 0), .235f, .014f, 24); b.Part(Coal); var dice = new Rng(3); for (int i = 0; i < 26; ++i) { var c = dice.InCircle * .34f; b.Rock(new(c.X, 1.08f + dice.Range(0f, .1f), c.Y), dice.Range(.09f, .17f), i, .7f, 6); }
        b.Part(Abbey.Timber); for (int i = 0; i < 5; ++i) { var a = Maths.Yaw(i * 72 + 11); b.Tube([Vector3.Transform(new(0, 1.12f, .36f), a), Vector3.Transform(new(.03f, 1.42f, -.06f), a)], _ => .042f, 7); }
    });
    static readonly Material Coal = new(new Color(.05f, .045f, .04f), .95f) { Surface = "Ash", Glow = new(1, .3f, .06f), GlowPower = 0 };
    public bool Lit
    {
        get => lit;
        set { if (lit == value) return; lit = value; if (!value) { fire?.Destroy(); fire = null; return; } fire = Fx.Fire(new(0, 1.1f, 0), 1.15f * Size, light: false, parent: Node); fire.Spawn("Glow", new(0, .75f, 0)).Add<Flicker>(f => { f.Color = new(1, .56f, .27f); f.Power = 150 * MathF.Pow(Size, 1.1f); f.Range = 15 * Size; f.Size = .3f * Size; f.Shadows = Size > 1; }); }
    }
    public override void Start() { if (Size == 1) Node.Add<MeshView>(v => v.Mesh = Bowl); Node.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes.Add(Shape.Cylinder(.45f * Size, 1.3f).At(Vector3.UnitY * .65f)); }); }
    /// <summary>With a burst of sparks and a ring of light, as the player sees it happen.</summary>
    public void Kindle()
    {
        Lit = true; var at = Position + Vector3.UnitY * 1.4f; Fx.Flash(at, new(1, .6f, .25f), 60 * Size, 24 * Size, .1f, 1.1f); Fx.Sparks(at, Vector3.UnitY, 90, new(1, .6f, .25f), 1.1f); Fx.Smoke(at, Size); Foley.Hit(at, Stuff.Wood, 5, 6); Sound.Load("engine/sounds/fire.ogg")?.Play(at, 1.4f, .8f);
    }
}

/// <summary>Sparks and flakes in the air around the camera: snow everywhere, embers the more of them, the higher one gets.</summary>
sealed class Drift : Component
{
    Particles embers = null!; public float Much = 8;
    public override void Start() => embers = Node.Add<Particles>(p => { p.Material = new() { Map = Fx.Dot, Blend = Blend.Add, Glow = new(1, .42f, .12f), GlowPower = 16 }; p.Max = 900; p.Rate = Much; p.Life = 7; p.LifeRandom = .5f; p.Size = .012f; p.Random = 1; p.Volume = true; p.Spread = .5f; p.Velocity = new(.5f, .35f, -.3f); p.Gravity = Vector3.UnitY * .03f; p.Turn = 0; p.FadeIn = .2f; p.FadeOut = .4f; });
    public override void LateFrame() { Node.Position = (Camera.Main?.Position ?? default) + Vector3.UnitY; Node.LocalScale = new(16, 6, 16); embers.Rate = Much; }
}
