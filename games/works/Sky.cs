// Day, night and dust storms of the red planet, all following the factory's clock.
using Ara;
using System;
using System.Numerics;

public sealed class Skies : Component
{
    Factory f = null!;
    Light sun = null!;
    Weather air = null!;
    Swarm motes = null!;
    readonly Vector3[] places = new Vector3[500];
    protected override bool InEditor => true;
    /// <summary>The factory whose hour and storm the sky shows.</summary>
    public void Use(Factory factory) { f = factory; if (App.Editing) Frame(); }
    /// <summary>Where the dust blows: around what the camera looks at.</summary>
    public Vector3 Around;
    public float Storm, Night;

    public override void Start()
    {
        air = Weather.Clear.Copy();
        air.Sky = Sky.Colors; air.Clouds = 0; air.Wetness = 0; air.Sounds = 0; air.Fog = 0; air.Wind = new(6, 0, 2);
        World.Weather = air;
        sun = World.Sun(heading: 130, height: 40, power: 7);
        var p = World.Picture; p.LensFlare = false; p.Bloom = .25f; p.Saturation = 1.06f; p.Contrast = 1.04f;
        var mote = Mesh.Build(b => { b.Part(new Material("#d8875a", 1) { Glow = "#8a4a2c", GlowPower = .5f, NoShadow = true }); b.Box(default, new(1.1f, .035f, .035f)); });
        motes = World.Spawn("Dust").Add<Swarm>(s => { s.Mesh = mote; s.Shadows = false; });
        World.Ready(motes);
        var rng = new Rng(5);
        for (int i = 0; i < places.Length; ++i) places[i] = new(rng.Range(-60f, 60f), rng.Range(.3f, 16f), rng.Range(-60f, 60f));
    }

    public override void Frame()
    {
        if (f == null) return;
        float minute = f.Minute;
        float day = Maths.Smooth(5 * 60, 8 * 60, minute) * (1 - Maths.Smooth(16.5f * 60, 19.5f * 60, minute));
        float low = Maths.Clamp01(MathF.Max(1 - MathF.Abs(minute - 6.3f * 60) / 110, 1 - MathF.Abs(minute - 18 * 60) / 110));
        Storm = Maths.Damp(Storm, f.Dust / 1000f, 3, Time.Delta); Night = 1 - day;
        float along = Math.Clamp((minute - 5 * 60) / (14.5f * 60), 0, 1);
        bool moon = minute < 5 * 60 || minute > 19.5f * 60;
        float height = moon ? 48 : 14 + 40 * MathF.Sin(along * MathF.PI), heading = moon ? 210 : 70 + along * 150;
        sun.Node.Rotation = Maths.Angles(new Vector3(height, heading + 180, 0));
        sun.Color = moon ? new Color(.5f, .62f, 1) : Color.Mix(new Color(1, .93f, .84f), new Color(1, .55f, .3f), low);
        sun.Power = (moon ? 1.4f : 1.2f + 5.8f * day) * (1 - .6f * Storm);
        var zenith = Color.Mix(new Color(.028f, .03f, .075f), new Color(.55f, .34f, .26f), day);
        var horizon = Color.Mix(new Color(.09f, .06f, .11f), new Color(.9f, .66f, .47f), day);
        horizon = Color.Mix(horizon, new Color(1f, .45f, .22f), low * .7f);
        var murk = Color.Mix(new Color(.1f, .045f, .03f), new Color(.66f, .34f, .18f), day);
        air.Zenith = Color.Mix(zenith, murk, Storm); air.Horizon = Color.Mix(horizon, murk, Storm);
        air.FogColor = air.Horizon; air.Fog = .0006f + .011f * Storm * Storm; air.Haze = .4f + 2 * Storm;
        air.Stars = (1 - day) * (1 - Storm);
        air.Ambient = Color.Mix(new Color(.10f, .11f, .2f), new Color(.05f, .025f, .015f), day);
        air.SkyPower = 1.1f;
        World.Picture.Exposure = 1 + .15f * (1 - day);

        int n = (int)(places.Length * Maths.Clamp01(Storm * 1.3f));
        motes.Count = n;
        float t = (float)Time.Now;
        for (int i = 0; i < n; ++i)
        {
            var q = places[i];
            float x = (q.X + t * (26 + i % 7 * 3) + 60) % 120 - 60, z = (q.Z + t * 8 + 60) % 120 - 60;
            motes.Jump(i, Matrix4x4.CreateRotationY(-.3f) * Matrix4x4.CreateTranslation(Around + new Vector3(x, q.Y + MathF.Sin(t * 2 + i) * .6f, z)));
        }
    }
}
