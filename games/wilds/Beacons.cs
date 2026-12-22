/// <summary>One of the five fires. Light it and the whole valley sees it.</summary>
public sealed class Beacon : Component
{
    public static readonly List<Beacon> All = [];
    public string Name = ""; public bool Lit { get; private set; }
    Node? star; Light? shine; float glow;
    public override void Start()
    {
        All.Add(this); Kit.Beacon(Position).SetParent(Node);
        Node.Add<Spot>(s => { s.Verb = "Light the beacon"; s.Up = 3.6f; s.Reach = 5; s.Ready = () => !Lit; s.Use = () => { var me = Explorer.Me!; var d = Position - me.Position; me.View.Heading = MathF.Atan2(d.X, d.Z) / Maths.Degrees; me.Node.Rotation = Maths.Yaw(me.View.Heading); me.Act("strike", 1.1f, () => Light()); }; });
        if (Game.Now.Lit.Contains(Name)) Light(true);
    }
    public override void Stop() => All.Remove(this);
    public void Light(bool again = false)
    {
        if (Lit) return; Lit = true; var top = Position + Vector3.UnitY * 2.7f;
        Fx.Fire(new(0, 2.7f, 0), 3.4f, light: false, parent: Node);
        Node.Spawn("Shine", new(0, 4.4f, 0)).Add<Light>(l => { l.Color = new(1, .64f, .34f); l.Power = 0; l.Range = 90; l.Radius = .8f; shine = l; });
        // Seen from the other end of the valley: a point of light that never gets smaller than a few pixels
        star = Node.Spawn("Star"); star.Add<MeshView>(v => { v.Mesh = Mesh.Quad(1, 1); v.Shadows = false; v.Material = new(new Color(1, .55f, .22f), 1) { Map = Fx.Dot, Blend = Blend.Add, Glow = new(1, .5f, .18f), GlowPower = 5, TwoSided = true, NoShadow = true }; });
        if (again) { glow = 1; return; }
        Sound.Pick("engine/sounds/boom_small")?.Play(top, .7f, .75f, 200, Bus.Effects, 6); Sound.Load("engine/sounds/success.ogg")?.Play(.6f, 1, Bus.Music);
        Fx.Flash(top, new(1, .6f, .25f), 4000, 60, .1f, 1.2f); Fx.Sparks(top, Vector3.UnitY, 60, null, 1.6f); Ara.Camera.Shake(.25f);
        Game.Kindled(this);
    }
    public override void Frame()
    {
        if (!Lit) return; glow = Maths.Damp(glow, 1, .8f, Time.Delta); float night = 1 - (Game.Sky?.Day ?? 1);
        if (shine != null) shine.Power = glow * (60 + night * 260) * (1 + .08f * MathF.Sin((float)Time.Now * 11) * MathF.Sin((float)Time.Now * 7.3f));
        if (star == null || Ara.Camera.Main is not { } eye) return;
        var at = Position + Vector3.UnitY * 4.4f; float far = Vector3.Distance(at, eye.Position), size = MathF.Max(5, far * .022f) * glow * Maths.Lerp(.75f, 1.2f, night) * Maths.Smooth(40, 220, far) * (1 + .1f * MathF.Sin((float)Time.Now * 9));
        star.Position = at; star.Rotation = eye.Rotation; star.LocalScale = new(MathF.Max(.01f, size));
    }
}

/// <summary>Two hundred paper lanterns that rise over the village when all is done.</summary>
public sealed class Lanterns : Component
{
    readonly List<(Node node, Vector3 from, float start, float phase)> all = [];
    public override void Start()
    {
        var rng = new Rng(8); float now = (float)Time.Now;
        for (int i = 0; i < 200; ++i)
        {
            var at = Land.Village + Maths.Around(rng.Range(0f, 360f)) * rng.Range(3f, 46f); at.Y = Land.Ground.Height(at.X, at.Z) + 1.5f; var n = World.Show(Kit.Lantern.Value, null, at); n.SetParent(Node); n.LocalScale = new(.01f); n.Get<MeshView>()!.Shadows = false;
            all.Add((n, at, now + rng.Range(0f, 26f), rng.Range(0f, 6.28f))); if (i % 14 == 0) n.Add<Light>(l => { l.Color = new(1, .5f, .2f); l.Power = 14; l.Range = 14; });
        }
    }
    public override void Frame()
    {
        float now = (float)Time.Now; var wind = World.Weather.Wind.Flat() * .32f;
        foreach (var (n, from, start, phase) in all)
        {
            float t = now - start; if (t < 0) continue; n.LocalScale = new(Maths.Smooth(0, 1.4f, t));
            n.Position = from + new Vector3(MathF.Sin(t * .4f + phase) * 1.2f, 1.15f * t - 2 * (1 - MathF.Exp(-t * .5f)), MathF.Cos(t * .33f + phase) * 1.2f) + wind * t * MathF.Min(1, t / 20); n.Rotation = Maths.Angles(MathF.Sin(t + phase) * 6, t * 9, MathF.Cos(t * .8f + phase) * 6);
        }
        if (now - all[0].start > 260) Node.Destroy();
    }
}
