/// <summary>The place: a planet, its moon, the asteroid belt, and dust that shows how fast one flies.</summary>
static class Belt
{
    public static void Make(bool rocks = true)
    {
        World.Weather = Weather.Space; World.Weather.Ambient = "#7286ad"; World.Sun(heading: 118, height: 24, power: 5.5f, color: "#fff1e0"); World.Picture.AutoExposure = false; Physics.Gravity = default; Audio.Room(0, 0);
        World.Planet(new(-14000, -17500, 27000), 17000, Surfaces.Planet(turn: .1f, seed: 3)); World.Planet(new(16500, 7500, 23000), 1500, Surfaces.Planet(sea: .001f, clouds: .001f, cities: .001f, ice: .001f, craters: 1, land: "#6c655c", dry: "#8a7f72", seed: 4), airHeight: 0);
        World.Spawn("Dust").Add<Dust>(); if (!rocks) return;
        // The belt runs past the carrier in a long arc. Large rocks are solid, the small ones only fill it
        var dice = new Rng(12); var stone = Surfaces.Rock(Scan.Slate, 9, color: "#4c4640"); var shapes = Enumerable.Range(0, 6).Select(i => Mesh.Rock(1, 200 + i, .62f, 40)).ToArray(); var small = Enumerable.Range(0, 3).Select(i => Mesh.Rock(1, 220 + i, .7f, 10)).ToArray();
        Vector3 On(float t, float loose) { float a = (t - .5f) * 2.1f; var p = new Vector3(MathF.Sin(a) * 3900, 120 + 170 * MathF.Sin(t * 9), 4600 - (1 - MathF.Cos(a)) * 5600 - 2700); return p + dice.InSphere * new Vector3(520, 260, 520) * loose; }
        for (int i = 0; i < 95; ++i) { var at = On(dice.Value, 1); float size = 14 + MathF.Pow(dice.Value, 3) * 92; if (at.Length() < 420 + size) continue; var n = World.Show(dice.Pick(shapes), stone, at, dice.Rotation); n.Name = "Asteroid"; n.LocalScale = new Vector3(dice.Range(.75f, 1.3f), dice.Range(.7f, 1), 1) * size; n.Add<Body>(b => { b.Kind = BodyKind.Static; b.Fit = Fit.Hull; }); }
        foreach (var mesh in small) { var s = World.Spawn("Rubble").Add<Swarm>(s => { s.Mesh = mesh; s.Material = stone; s.Shadows = false; s.DrawDistance = 2600; }); for (int i = 0; i < 420; ++i) s.Add(Matrix4x4.CreateScale(dice.Range(.6f, 1.2f) * (1 + 7 * MathF.Pow(dice.Value, 4))) * Matrix4x4.CreateFromQuaternion(dice.Rotation) * Matrix4x4.CreateTranslation(On(dice.Value, 1.3f))); }
    }
}
/// <summary>Specks around the camera. They stay where they are, and those left behind come back ahead.</summary>
sealed class Dust : Component
{
    const int count = 220; const float room = 150; readonly Vector3[] at = new Vector3[count]; Swarm swarm = null!;
    public override void Start() { var dice = new Rng(5); for (int i = 0; i < count; ++i) at[i] = new Vector3(dice.Value, dice.Value, dice.Value) * room; swarm = Node.Add<Swarm>(s => { s.Mesh = Mesh.Ball(.022f); s.Material = new(Color.Black, 1) { Glow = "#b8ccdd", GlowPower = .9f }; s.Shadows = false; }); swarm.Count = count; World.Ready(swarm); }
    public override void LateFrame()
    {
        if (Camera.Main is not { } eye) return; var low = eye.Position - new Vector3(room / 2); var v = Ace.Now?.Me is { Alive: true } me ? me.Velocity : default; float speed = v.Length(); var look = Matrix4x4.CreateScale(1, 1, 1 + speed * .16f) * Matrix4x4.CreateFromQuaternion(Maths.Look(speed > 1 ? v : Vector3.UnitZ));
        for (int i = 0; i < count; ++i) { var p = at[i] - low; p -= new Vector3(MathF.Floor(p.X / room), MathF.Floor(p.Y / room), MathF.Floor(p.Z / room)) * room; var place = low + p; float far = Vector3.Distance(place, eye.Position); swarm[i] = Matrix4x4.CreateScale(far < 6 || far > room / 2 ? 0 : 1) * look * Matrix4x4.CreateTranslation(place); }
    }
}
