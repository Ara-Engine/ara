namespace Ara;

/// <summary>Lightning and thunder. Weather.Lightning makes it strike by itself; Strike places one.</summary>
public static class Lightning
{
    // Its own randomness: the weather must never change how a game plays out.
    static readonly Rng rng = new(77);
    static double next;
    static float flash;
    static readonly Material glow = new(Color.Black) { Glow = new(.78f, .86f, 1), GlowPower = 1, NoShadow = true };
    // The light around the channel: a ribbon that faces the camera and fades to its sides.
    static readonly Material halo = new(Color.White) { Map = Texture.Paint(64, 4, (u, v) => { float d = 1 - MathF.Abs(u * 2 - 1); return new(.45f, .62f, 1, d * d * d * .5f); }), Blend = Blend.Add, Look = Look.Unlit, Glow = new(.45f, .62f, 1), GlowPower = 1, TwoSided = true, NoShadow = true };
    static readonly string[] thunder = ["thunder_0", "thunder_1", "thunder_2"];

    /// <summary>For the clouds: where the light in them is, seen from the camera, and how bright.</summary>
    internal static Vector4 Sky => flash <= 0 ? default : new(Vector3.Normalize(source - (Camera.Main?.Position ?? default)), flash);
    static Vector3 source;

    /// <summary>A bolt from the clouds down to this point, with its light and thunder. The thunder arrives as late as it should.</summary>
    public static void Strike(Vector3 at, float height = 900)
    {
        var bolt = new MeshBuilder { Detail = false }; bolt.Part(glow);
        var top = new Vector3(rng.Range(-.35f, .35f) * height, height, rng.Range(-.35f, .35f) * height);
        float away = Camera.Main is { } eye ? Vector3.Distance(eye.Position, at) : 500, thick = Math.Clamp(away * .0015f, .12f, 4);
        float shine = 260 * MathF.Exp(MathF.Min(14, World.Weather.Fog * away * .9f)); // it burns through mist
        bool seen = World.Weather.Fog * away < 7; // farther ones only light up the clouds
        if (seen) Branch(bolt, top, default, thick, 0, Vector3.Normalize(at - (Camera.Main?.Position ?? default)));
        var n = seen ? World.Show(bolt.Create(), null, at) : World.Spawn("", at); n.Name = "Lightning"; n.Helper = true;
        var view = n.Get<MeshView>(); if (view != null) view.Shadows = false;
        // Two or three discharges run down the same channel within a third of a second.
        int strokes = rng.Range(2, 4); float close = Math.Clamp(1.4f - away / 5000, .25f, 1);
        var lamp = away < 1500 ? n.Spawn("Light", new(0, 60, 0)).Add<Light>(l => { l.Color = new(.74f, .84f, 1); l.Range = 700; l.Power = 0; }) : null;
        float[] starts = [0, rng.Range(.07f, .12f), rng.Range(.17f, .26f)];
        World.Tween(.42f, k =>
        {
            float t = k * .42f, light = 0;
            for (int i = 0; i < strokes; ++i) if (t >= starts[i]) light = MathF.Max(light, MathF.Exp(-(t - starts[i]) * 22) * (i == 0 ? 1 : .75f));
            flash = light * close; source = at + top * .8f; if (!n.Alive) return;
            float glare = light * shine; if (view != null) view.Glow = new(glare, glare, glare); if (lamp != null) lamp.Power = light * 60000;
        }, Ease.Linear, () => { flash = 0; n.Destroy(); });
        float gain = Math.Clamp(1.25f - away / 4500, .12f, 1.1f), dull = Math.Clamp(away / 4000, 0, .85f), pitch = rng.Range(.82f, 1.08f);
        var sound = Sound.Load($"engine/sounds/{rng.Pick(thunder)}.ogg");
        World.After(away / 340, () => { if (sound?.Play(gain * World.Weather.Sounds, pitch, Bus.Ambience) is { } v) v.Muffle = dull; });
    }

    /// <summary>Halve a line again and again, moving the middle aside, as real channels do at every scale.</summary>
    static void Branch(MeshBuilder m, Vector3 from, Vector3 to, float thick, int depth, Vector3 look)
    {
        List<Vector3> path = [from, to];
        for (float off = Vector3.Distance(from, to) * .13f; path.Count < (depth == 0 ? 96 : 24); off *= .56f)
            for (int i = path.Count - 1; i > 0; --i) { var d = rng.Direction; d.Y *= .3f; path.Insert(i, (path[i] + path[i - 1]) / 2 + d * off); }
        m.Part(glow).Tube(path, i => thick * (depth == 0 ? 1 : 1 - .6f * i / path.Count), 4, false);
        if (depth < 2)
        {
            m.Part(halo); int first = m.Positions.Count;
            for (int i = 0; i < path.Count; ++i)
            {
                var side = Vector3.Normalize(Vector3.Cross(look, path[Math.Min(i + 4, path.Count - 1)] - path[Math.Max(i - 4, 0)])) * thick * 14 * (depth == 0 ? 1 : 1 - (float)i / path.Count);
                m.Vertex(path[i] - side, -look, new(0, .5f)); m.Vertex(path[i] + side, -look, new(1, .5f));
                if (i > 0) { int k = first + i * 2; m.Triangle(k - 2, k - 1, k); m.Triangle(k - 1, k + 1, k); }
            }
        }
        if (depth == 2) return;
        for (int k = depth == 0 ? 7 : 2; k > 0; --k)
        {
            int i = rng.Range(path.Count / 8, path.Count * 7 / 8); var way = Vector3.Normalize(to - from); var aside = rng.Direction;
            float length = (depth == 0 ? .28f : .4f) * Vector3.Distance(from, to) * rng.Range(.4f, 1); Branch(m, path[i], path[i] + Vector3.Normalize(way + aside * .8f) * length, thick * .6f, depth + 1, look);
        }
    }

    internal static void Update()
    {
        float rate = World.Weather.Lightning; if (rate <= 0 || Camera.Main is not { } eye) { next = 0; return; }
        if (next == 0 || next > Time.Now + 240 / rate) next = Time.Now + rng.Range(.2f, 1.2f) * 60 / rate;
        if (Time.Now < next || !World.Playing) return;
        next = Time.Now + rng.Range(.35f, 1.65f) * 60 / rate;
        // Mostly somewhere in front, where it is seen.
        var way = eye.Node.Forward with { Y = 0 }; if (way.LengthSquared() < .01f) way = Vector3.UnitZ;
        var at = eye.Position + Vector3.Transform(Vector3.Normalize(way), Maths.Angles(0, rng.Range(-70f, 70f))) * MathF.Exp(rng.Range(MathF.Log(350), MathF.Log(2600)));
        at.Y = Terrain.Main?.Height(at.X, at.Z) ?? 0; if (World.Weather.Ocean) at.Y = MathF.Max(at.Y, World.Weather.SeaLevel);
        Strike(at);
    }
}

/// <summary>Rain, wind and water you can hear. Under a roof the rain drums above and the wind stays outside.</summary>
static class Ambience
{
    static Voice? rain, roof, wind, surf, stream, rapids, cave; static float covered; static double look, shore; static Vector3 beach, bend; static float near, steep;
    public static void Update()
    {
        var w = World.Weather; bool on = w.Sounds > 0 && !!World.Playing && Camera.Main != null;
        if (on && Time.Now >= look) { look = Time.Now + .25; under = Physics.Ray(Camera.Main!.Position, Vector3.UnitY, out _, 25); }
        covered = Maths.Damp(covered, under ? 1 : 0, 4, App.FrameStep); float loud = on ? w.Sounds * AmbienceZone.Rest * (1 - .5f * Acoustics.Enclosed) : 0, wet = MathF.Sqrt(w.Rain) * loud;
        Loop(ref rain, "rain", wet * (1 - covered * .75f) * .55f, covered * .5f, 1);
        Loop(ref roof, "rain_roof", wet * covered * .5f, 0, 1);
        float blow = Math.Clamp((w.Wind.Length() - 3) / 14, 0, 1);
        Loop(ref wind, "wind", loud * blow * (1 - covered * .8f) * .5f, covered * .6f, .8f + blow * .3f);
        if (on && Time.Now >= shore) { shore = Time.Now + .4; near = w.Ocean ? Shore(Camera.Main!.Position, w.SeaLevel) : 0; steep = River.Hear(Camera.Main!.Position, 80, out bend); }
        if (!on) { near = 0; steep = -1; }
        Loop(ref surf, "surf", loud * near * Math.Clamp(.2f + w.WaveHeight * .5f, .2f, 1) * .8f, covered * .4f, 1, beach, 140, 12);
        Loop(ref stream, "stream", steep < 0 ? 0 : loud * .55f * (1 - steep * .6f), covered * .3f, 1, bend, 60, 4);
        Loop(ref cave, "cave", on ? w.Sounds * AmbienceZone.Rest * Acoustics.Cave * .6f : 0, 0, 1);
        Loop(ref rapids, "rapids", steep < 0 ? 0 : loud * (.12f + steep * .8f), covered * .3f, .9f + steep * .15f, bend, 110, 7);
    }
    static bool under;
    /// <summary>How near the waterline is, 0 to 1, and where.</summary>
    static float Shore(Vector3 eye, float sea)
    {
        if (Terrain.Main is not { } land) return 0;
        bool dry = land.Height(eye.X, eye.Z) > sea;
        foreach (float r in (ReadOnlySpan<float>)[4, 10, 20, 35, 55, 80, 110]) for (int i = 0; i < 12; ++i)
        {
            var p = eye + Maths.Around(i * 30) * r;
            if (land.Height(p.X, p.Z) > sea == dry) continue;
            beach = p.WithY(sea); return 1 - r / 140;
        }
        return 0;
    }
    static void Loop(ref Voice? v, string name, float gain, float muffle, float pitch, Vector3? at = null, float range = 0, float close = 0)
    {
        if (gain < .004f) { v?.Stop(.4f); v = null; return; }
        if (v is not { Playing: true }) v = Sound.Load($"engine/sounds/{name}.ogg") is { } s ? Sound.Start(new() { sound = s.Id, bus = (int)Bus.Ambience, pitch = 1, loop = 1, spatial = at != null ? 1 : 0, position = at ?? default, range = range, near_range = close, reverb = at != null ? 1 : 0 }) : null;
        if (v != null) { v.state.gain = gain; v.state.lowpass = muffle; v.state.pitch = pitch; if (at is { } p) v.state.position = Vector3.Distance(p, v.state.position) > 60 ? p : Maths.Damp(v.state.position, p, 3, App.FrameStep); v.Send(); }
    }
}

/// <summary>The life you hear but do not see: birds by day, crickets and owls at night, leaves in the wind. Belongs on a forest.</summary>
[Menu("Sound", "bird")]
public sealed class Wildlife : Component
{
    [Range(0, 2)] public float Gain { get; set; } = 1;
    /// <summary>Birds per minute around the listener.</summary>
    public float Birds { get; set; } = 16;
    public bool Crickets { get; set; } = true;
    /// <summary>1 where animals live, 0 where they do not. Grass and earth when not set.</summary>
    [Hide] public Func<Vector3, float>? Where { get; set; }
    readonly Rng rng = new(9); double next, look; float life; Voice? leaves, crickets;
    static float Green(Vector3 p) => Terrain.Main is not { } land ? 1 : land.Stuff(p.X, p.Z) == Stuff.Grass && (!World.Weather.Ocean || land.Height(p.X, p.Z) > World.Weather.SeaLevel + 1) ? 1 : 0;
    public override void Frame()
    {
        if (!World.Playing || Camera.Main is not { } eye) { Quiet(); return; }
        var at = eye.Position; var w = World.Weather;
        if (Time.Now >= look)
        {
            // How much of the land around here is alive, and how far below the listener it is
            look = Time.Now + .5; float sum = 0; for (int i = 0; i < 8; ++i) { var p = at + Maths.Around(i * 45) * 22; sum += (Where ?? Green)(p); }
            life = AmbienceZone.Rest * (1 - .8f * Acoustics.Enclosed) * sum / 8 * (1 - Maths.Smooth(25, 120, at.Y - (Terrain.Main?.Height(at.X, at.Z) ?? at.Y)));
        }
        float day = Maths.Smooth(-.02f, .12f, World.SunHeight), calm = (1 - Maths.Clamp01(w.Rain * 2.5f)) * w.Sounds * Gain * Foley.Volume * life;
        Loop(ref leaves, "leaves", life * w.Sounds * Gain * Foley.Volume * Maths.Clamp01(w.Wind.Length() / 9) * .5f);
        Loop(ref crickets, "crickets", Crickets ? calm * (1 - day) * .35f * (1 - w.Snow) : 0);
        if (Time.Now < next || calm < .05f) return;
        bool night = day < .3f; next = Time.Now + rng.Range(.2f, 1.8f) * 60 / Birds * (night ? 5 : 1);
        var from = at + Maths.Around(rng.Range(0f, 360f)) * rng.Range(9f, 55f); from.Y = MathF.Max(at.Y, Terrain.Main?.Height(from.X, from.Z) ?? 0) + rng.Range(3f, 9f);
        if ((Where ?? Green)(from) < .5f) return;
        Sound.Pick(night ? "engine/sounds/owl" : "engine/sounds/bird")?.Play(from, calm * rng.Range(.3f, .9f), rng.Range(.88f, 1.15f), 90, Bus.Ambience, 5);
    }
    static void Loop(ref Voice? v, string name, float gain)
    {
        if (gain < .004f) { v?.Stop(1); v = null; return; }
        if (v is not { Playing: true }) v = Sound.Load($"engine/sounds/{name}.ogg")?.Play(0, 1, Bus.Ambience, true);
        if (v != null) v.Gain = Maths.Damp(v.Gain, gain, 1.5f, App.FrameStep);
    }
    void Quiet() { leaves?.Stop(1); crickets?.Stop(1); leaves = crickets = null; }
    public override void Stop() => Quiet();
}
