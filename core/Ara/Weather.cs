using System.Reflection;
namespace Ara;

public enum Sky { Colors, Atmosphere, Panorama }

/// <summary>Sky, light in the air, wind, rain, snow, clouds and sea. Change World.Weather at any time, or blend to a preset.</summary>
public sealed class Weather
{
    [Section("Sky")] public Sky Sky = Sky.Atmosphere;
    public Texture? Panorama;
    /// <summary>A material seen all around instead of the sky, such as Surfaces.Space. Your own surface function gets the direction as -s.view and gives s.emissive.</summary>
    public Material? Dome;
    /// <summary>Turns the panorama, in degrees.</summary>
    public float PanoramaTurn;
    /// <summary>Used by Sky.Colors.</summary>
    public Color Horizon = "#b9cbd8", Zenith = "#4f7fae";
    /// <summary>Light added everywhere, for places without a sky.</summary>
    public Color Ambient = Color.Black;
    /// <summary>How strongly the sky shines, and lights the shadows.</summary>
    [Range(0, 6)] public float SkyPower = 2.6f;
    [Range(0, 1)] public float Stars = .4f;
    /// <summary>0 crystal clear, 1 a normal day, 5 thick haze towards the sun.</summary>
    [Section("Fog and haze")] [Range(0, 10)] public float Haze = 1;
    /// <summary>0 none, .02 mist, .1 thick fog.</summary>
    [Range(0, .3f)] public float Fog;
    public float FogStart;
    /// <summary>Fog lies below this height and thins out above it. 0 fills everything.</summary>
    public float FogTop;
    public float FogBase;
    /// <summary>Clear takes the colour of the sky.</summary>
    public Color FogColor = Color.Clear;
    [Section("Wind")] public Vector3 Wind = new(1.5f, 0, .6f);
    [Range(0, 3)] public float Gusts = .8f;
    /// <summary>Volumetric clouds, 0 to 1 of the sky.</summary>
    [Section("Clouds")] [Range(0, 1)] public float Clouds;
    /// <summary>Thin streaks of ice far above them, 0 to 1. Only in a sky with Clouds, however few.</summary>
    [Range(0, 1)] public float HighClouds = .35f;
    /// <summary>0 flat layers, 1 towering.</summary>
    [Range(0, 1)] public float CloudHeight = .5f;
    public float CloudBase = 1500, CloudDepth = 3500;
    [Range(0, 3)] public float CloudDensity = 1;
    public float CloudSpeed = 12;
    public bool CloudShadows = true;
    /// <summary>Falling rain, 0 to 1.</summary>
    [Section("Rain and snow")] [Range(0, 1)] public float Rain;
    public Color RainColor = new(.75f, .82f, .9f, .22f);
    /// <summary>How wet every surface is.</summary>
    [Range(0, 1)] public float Wetness;
    [Range(0, 1)] public float Puddles;
    /// <summary>Snow lying on everything that faces up.</summary>
    [Range(0, 1)] public float Snow;
    /// <summary>Falling snow, 0 to 1.</summary>
    [Range(0, 1)] public float Snowfall;
    /// <summary>Lightning strikes per minute.</summary>
    [Range(0, 30)] public float Lightning;
    /// <summary>Loudness of the rain, wind and thunder that play by themselves. 0 leaves them to the game. Above 1 for a storm that drowns everything.</summary>
    [Range(0, 3)] public float Sounds = 1;
    [Section("Sea")] public bool Ocean;
    public float SeaLevel;
    /// <summary>How high the waves are in metres, from trough to crest, as sailors give it: .3 is a calm day, 1 a fresh wind, 3 a storm. A few waves are half as high again.</summary>
    [Range(0, 8)] public float WaveHeight = .4f;
    /// <summary>The sea repeats after this many metres, and no wave is longer. Forty times the height fits; less gives a small water finer ripples. Changing it makes a new sea.</summary>
    [Range(10, 400)] public float WaveLength = 100;
    [Range(0, 3)] public float WaveChop = 1.2f;
    public Color WaterColor = "#0b2a33";
    /// <summary>How quickly red, green and blue are lost with depth.</summary>
    public Vector3 WaterLoss = new(.42f, .10f, .06f);
    /// <summary>256 x 16 colour lookup strip that grades the final picture: 16 squares side by side, red to the right, green down, blue from square to square. Made or loaded with color: false.</summary>
    [Section("Grading")] public Texture? Grade;

    static readonly FieldInfo[] fields = typeof(Weather).GetFields();
    public Weather Copy() => (Weather)MemberwiseClone();
    /// <summary>Halfway between two kinds of weather. Switches such as the sky type change at the middle.</summary>
    public static Weather Mix(Weather a, Weather b, float t)
    {
        if (t <= 0) return a.Copy();
        if (t >= 1) return b.Copy();
        var r = (t < .5f ? a : b).Copy();
        foreach (var f in fields)
        {
            var (x, y) = (f.GetValue(a), f.GetValue(b));
            if (Equals(x, y) || f.Name == nameof(WaveLength)) continue;
            if (x is float p && y is float q) f.SetValue(r, Maths.Lerp(p, q, t));
            else if (x is Color c && y is Color d) f.SetValue(r, Color.Mix(c, d, t));
            else if (x is Vector3 v && y is Vector3 w) f.SetValue(r, Vector3.Lerp(v, w, t));
        }
        return r;
    }

    public static Weather Clear => new() { Clouds = .28f, CloudHeight = .6f, CloudShadows = false };
    public static Weather Overcast => new() { Clouds = 1, CloudHeight = .3f, CloudDensity = 1.3f, Haze = 2, Wind = new(4, 0, 2), WaveHeight = .8f };
    public static Weather Storm => new() { Clouds = .97f, CloudHeight = .75f, CloudDensity = 1.8f, Haze = 4, Fog = .006f, Rain = 1, Wetness = 1, Puddles = .75f, Wind = new(11, 0, 5), Gusts = 1.8f, WaveHeight = 2.6f, Lightning = 5 };
    public static Weather Drizzle => new() { Clouds = .92f, CloudHeight = .35f, CloudDensity = 1.3f, Haze = 3, Fog = .004f, Rain = .4f, Wetness = .85f, Puddles = .4f, Wind = new(4, 0, 2), WaveHeight = .8f };
    public static Weather Winter => new() { Clouds = .8f, CloudHeight = .3f, Haze = 2.5f, Fog = .006f, Snow = .85f, Snowfall = .6f, Wind = new(3, 0, 1) };
    public static Weather Mist => new() { Clouds = .5f, Haze = 4, Fog = .03f, FogTop = 30, Wetness = .35f, Wind = new(.8f, 0, .3f) };
    /// <summary>An empty place lit only by what you add: rooms, menus, space.</summary>
    public static Weather Indoors => new() { Sky = Sky.Colors, Horizon = Color.Black, Zenith = Color.Black, Ambient = "#1a1d22", Stars = 0 };

    /// <summary>Stars and glowing gas, no air. The sun is World.Sun; see World.Planet too.</summary>
    public static Weather Space => new() { Sky = Sky.Colors, Horizon = "#0b1119", Zenith = "#10151f", Ambient = "#04060a", SkyPower = 1, Stars = 0, Haze = 0, Wind = default, Gusts = 0, Sounds = 0, CloudShadows = false, Dome = Surfaces.Space() };

    /// <summary>Whether the wind stays out of a place: a roof above it, and walls towards the wind and away from it. Capes and cloth ask, so that nothing blows in a room.</summary>
    public bool Lee(Vector3 at)
    {
        if (Wind.Flat().LengthSquared() < .01f) return true; var way = Wind.Flat().Unit(); const uint mask = 1u << Layers.World | 1u << Layers.Doors;
        return Physics.Ray(at, Vector3.UnitY, out _, 14, mask) && Physics.Ray(at, -way, out _, 22, mask) && Physics.Ray(at, way, out _, 22, mask);
    }
    /// <summary>What it looks like with the eye below a lake: the light fades by the metre into the colour of the water.</summary>
    bool below;
    internal Weather Under(Lake lake)
    {
        var w = Copy(); var loss = lake.Loss; float deep = lake.Position.Y - Ara.Camera.Eye.at.Y;
        float day = World.All<Light>().FirstOrDefault(l => l.Kind == LightKind.Sun) is { } s ? s.Power * Maths.Clamp01(-s.Node.Forward.Y * 2) / 8 : 0; // the light that comes down is lost on the way too
        w.below = true; w.Fog = loss.Y * .9f; w.FogStart = 0; w.FogTop = w.FogBase = lake.Position.Y; w.CloudShadows = false; w.Rain = 0;
        w.FogColor = Color.FromLinear(new Vector4(lake.Color.Linear3 * (new Vector3(.2f) + new Vector3(3.4f) * day) * new Vector3(MathF.Exp(-loss.X * deep), MathF.Exp(-loss.Y * deep), MathF.Exp(-loss.Z * deep)), 1));
        return w;
    }

    static ulong dome, painted; static Mesh? ball;
    /// <summary>Keeps the dome around the eye.</summary>
    internal unsafe void SendDome()
    {
        if (Dome == null) { if (dome != 0) Native.ara_remove(dome); dome = painted = 0; return; }
        if (Dome.Look != Look.Unlit) Dome.Look = Look.Unlit; _ = Dome.Ready; ball ??= Mesh.Build(b => { b.Detail = false; const int n = 64; b.Grid(n, n / 2, (x, y) => { float a = x * MathF.Tau / n, h = (y * 2f / n - .5f) * MathF.PI; return new(MathF.Sin(a) * MathF.Cos(h), MathF.Sin(h), MathF.Cos(a) * MathF.Cos(h)); }); });
        ulong want = ball.Variant(0, Dome.Id); if (dome == 0) { dome = Native.ara_object_create(painted = want); var o = new AraObject { color = Vector4.One, emissive = Vector4.One, flags = 66 }; Native.ara_object_set(dome, &o); }
        if (painted != want) Native.ara_object_mesh(dome, painted = want);
        ulong id = dome; var place = Matrix4x4.CreateScale(Ara.Camera.Reach * .93f) * Matrix4x4.CreateTranslation(Ara.Camera.Eye.at); Native.ara_transforms(1, &id, &place);
    }
    internal unsafe void Send()
    {
        bool colors = Sky == Sky.Colors;
        var w = new AraWeather
        {
            sky = (int)Sky, panorama = Panorama?.Id ?? 0, panorama_angle = PanoramaTurn * Maths.Degrees, horizon = Horizon.Linear3, zenith = Zenith.Linear3, ambient = Ambient.Linear3 + new Vector3(.02f, .03f, .05f) * World.Dark, exposure = SkyPower, stars = Stars,
            fog_color = FogColor.Linear3, fog_tinted = MathF.Min(1, FogColor.A), fog_start = FogStart, fog_density = Fog, fog_bottom = FogBase, fog_top = below ? -1 : FogTop > FogBase ? FogTop : 10000, fog_height = FogTop > FogBase ? 1 : 0,
            haze = Haze, wind = Wind, gust = Gusts, gust_size = 1, clouds = Clouds > 0 && !colors ? 1 : 0, cloud_cover = Clouds, cloud_type = CloudHeight, cloud_height = CloudBase, cloud_thickness = CloudDepth, cloud_density = CloudDensity,
            cloud_speed = CloudSpeed, cloud_scale = 1, cloud_ice = HighClouds, cloud_shadows = CloudShadows ? 1 : 0, rain = Rain, rain_color = RainColor.Linear,
            ocean = Ocean ? 1 : 0, sea_level = SeaLevel, wave_height = WaveHeight, wave_length = WaveLength, wave_chop = WaveChop, wave_speed = 1, water_color = WaterColor.Linear, water_extinction = WaterLoss,
            wetness = Wetness, puddles = Puddles, snow = Snow, ripples = Rain, flash = Ara.Lightning.Sky
        };
        if (!below) LookZone.Alter(ref w); LookZone.Colours(Grade);
        Native.ara_weather(&w);
    }
}

public enum Quality { Auto, Low, Medium, High, Ultra }
/// <summary>How bright light becomes a picture. Film keeps shadows open and burns to white softly; Aces is darker and harder.</summary>
public enum Tone { Film, Aces, Uchimura, None }
public enum Smoothing { Off, Fxaa, Temporal }
public enum Occlusion { Off, Good, RayTraced }
/// <summary>What smooth surfaces mirror. Screen looks into the last picture, and into a blurred one of the surroundings for the rest. RayTraced follows real rays, which also find what is hidden or beyond the edges, and RayTracedFast takes the light there from the last picture where that has it.</summary>
public enum Reflections { Probes, Screen, RayTraced, RayTracedFast }
/// <summary>Light that surfaces throw back. RayTraced follows it from what the picture shows, so corners, folds and the shade under a chair are right, and stands in for Occlusion; RayTracedFast does the same with a quarter of the rays. Where the graphics card cannot trace rays, compute shaders follow them through the same triangles, here and in Reflections. Volume follows it into probes around the camera, a metre and more apart; VolumeFast does half the work and takes a little longer to notice a change.</summary>
public enum Bounce { Sky, Screen, RayTraced, Surfels, Volume, VolumeFast, RayTracedFast }
public enum Shadows { Off, Maps, RayTraced }
public enum Upscale { Off, Fsr, Temporal }

/// <summary>How the picture is made: quality, exposure and colour. Change World.Picture at any time.</summary>
public sealed class Picture
{
    /// <summary>Rendered resolution compared to the screen.</summary>
    [Section("Resolution")] [Range(.4f, 1)] public float Scale = 1;
    /// <summary>Million pixels to draw at most. A larger screen is filled by the temporal upscaler, so 4K does not cost four times as much. 0 sets no limit.</summary>
    [Range(0, 9)] public float Most;
    public Upscale Upscale = Upscale.Off;
    public Smoothing Smoothing = Smoothing.Temporal;
    [Section("Light")] public Occlusion Occlusion = Occlusion.RayTraced;
    [Range(0, 4)] public float OcclusionStrength = 1;
    public Reflections Reflections = Reflections.RayTracedFast;
    public Bounce Bounce = Bounce.RayTracedFast;
    [Range(0, 4)] public float BounceStrength = 1;
    public Shadows Shadows = Shadows.Maps;
    public int ShadowSize = 2048;
    /// <summary>How many lamps cast a shadow at the same time. The strongest and nearest ones win.</summary>
    public int LampShadows = 14;
    public bool ContactShadows = true;
    [Section("Exposure and colour")] public Tone Tone = Tone.Film;
    [Range(.1f, 8)] public float Exposure = 1;
    /// <summary>Adapt like an eye when moving between dark and bright places.</summary>
    public bool AutoExposure = true;
    [Range(.02f, .5f)] public float AutoKey = .22f;
    public float AutoSpeed = 1.2f;
    [Range(-.3f, .3f)] public float Brightness;
    [Range(.5f, 1.6f)] public float Contrast = 1;
    [Range(0, 2)] public float Saturation = 1;
    /// <summary>Colder below 0, warmer above.</summary>
    [Range(-1, 1)] public float Warmth;
    /// <summary>Multiplies the picture, white for none.</summary>
    public Color Tint = Color.White;
    /// <summary>Moves the dark parts towards a colour and the bright ones towards another, grey for none.</summary>
    public Color DarkTint = new(.5f, .5f, .5f), LightTint = new(.5f, .5f, .5f);
    /// <summary>How far very bright things, such as lamps and fire, bleed into their surroundings. 0 is off.</summary>
    [Section("Lens")] [Range(0, 3)] public float Bloom = 1;
    [Range(0, 1)] public float MotionBlur;
    [Range(0, 1)] public float Sharpen = .3f;
    [Range(0, 10)] public float Aberration;
    public bool LightShafts = true;
    [Range(0, 1)] public float ShaftStrength = .15f;
    public bool Volumetric = true;
    public bool LensFlare = true;
    /// <summary>More detail in the distance above 1, faster below.</summary>
    [Section("Detail")] [Range(.25f, 4)] public float Detail = 1;
    public Color Outline = Color.Black;
    [Range(0, 5)] public float OutlineWidth;
    public Quality Quality = Quality.High;

    public Picture Copy() => (Picture)MemberwiseClone();
    public static bool RayTracing => Native.ara_ray_tracing() != 0;
    /// <summary>A preset for a class of machine. Auto looks at the graphics card, and at how it did when the game ran before.</summary>
    public static Picture For(Quality q)
    {
        if (q == Quality.Auto)
        {
            var gb = App.Stats.Budget / 1e9;
            q = Settings.Now.Proven != Quality.Auto ? Settings.Now.Proven : Native.ara_adapter_shared() != 0 ? gb > 3 ? Quality.Medium : Quality.Low : RayTracing && gb > 7 ? Quality.High : gb > 3 && !App.Adapter.Contains("Intel") ? Quality.Medium : Quality.Low;
        }
        var p = new Picture { Quality = q };
        p.Apply(q);
        return p;
    }
    /// <summary>Switch quality and keep the look: exposure, colour and effects stay.</summary>
    public void Apply(Quality q)
    {
        Quality = q;
        (Occlusion, Reflections, Bounce, Shadows, ShadowSize, LampShadows, Upscale, Scale, Volumetric, Detail, Most) = q switch
        {
            Quality.Low => (Occlusion.Good, Reflections.Probes, Bounce.VolumeFast, /* without it, rooms are as bright as the day outside */ Shadows.Maps, 1024, 10, Upscale.Temporal, .6f, false, .6f, .9f),
            Quality.Medium => (Occlusion.Good, Reflections.Screen, Bounce.VolumeFast, Shadows.Maps, 1536, 14, Upscale.Temporal, .75f, true, .85f, 1.4f),
            Quality.Ultra => (Occlusion.RayTraced, Reflections.RayTraced, Bounce.RayTraced, Shadows.Maps, 3072, 28, Upscale.Off, 1f, true, 1.5f, 0f),
            _ => (Occlusion.RayTraced, Reflections.RayTracedFast, Bounce.RayTracedFast, Shadows.Maps, 2048, 14, Upscale.Off, 1f, true, 1f, 2.4f)
        };
    }

    internal unsafe void Send()
    {
        float all = App.Width * App.Height / 1e6f * Scale * Scale, room = Most > 0 && all > Most ? MathF.Sqrt(Most / all) : 1;
        var p = new AraPicture
        {
            scale = MathF.Max(.4f, Scale * room), upscale = (int)(room < 1 && Upscale == Upscale.Off ? Upscale.Temporal : Upscale), aa = (int)Smoothing, ao = (int)Occlusion, ao_strength = OcclusionStrength, ao_range = 1, reflections = (int)Reflections, bounce = (int)Bounce, shadows = (int)Shadows,
            shadow_size = ShadowSize, contact_shadows = ContactShadows ? 1 : 0, tonemap = (int)Tone, exposure = Exposure * World.DayExposure, brightness = Brightness, contrast = Contrast, saturation = Saturation, auto_exposure = AutoExposure ? 1 : 0,
            exposure_key = AutoKey, exposure_rate = AutoSpeed, bloom = Bloom, motion_blur = MotionBlur, sharpen = Sharpen, aberration = Aberration, light_shafts = LightShafts ? 1 : 0, shafts_strength = ShaftStrength,
            volumetric = Volumetric ? 1 : 0, lens_flare = LensFlare ? 1 : 0, dither = 1, lod = Detail, outline = Outline.Linear with { W = OutlineWidth }, gi_boost = BounceStrength, occlusion = 1
        };
        LookZone.Alter(ref p);
        Native.ara_picture(&p);
        Light.Share();
    }
}

public static partial class World
{
    /// <summary>The weather now. Assign a preset, or change single fields.</summary>
    public static Weather Weather { get; set; } = Weather.Clear;
    public static Picture Picture { get; set; } = new();
    /// <summary>Global(0..31) in surface functions.</summary>
    public static readonly Vector4[] ShaderValues = new Vector4[32];
    static Weather? from, to;
    static float changeTime, changeLength;
    /// <summary>Let the weather turn over some seconds.</summary>
    public static void ChangeWeather(Weather target, float seconds)
    {
        if (seconds <= 0) { Weather = target; to = null; return; }
        from = Weather.Copy(); to = target; changeTime = 0; changeLength = seconds;
    }
    static unsafe void Present(float dt, bool hold)
    {
        if (to != null && from != null && !hold)
        {
            changeTime += Time.Delta;
            Weather = Weather.Mix(from, to, Maths.Smooth(0, changeLength, changeTime));
            if (changeTime >= changeLength) to = null;
        }
        LookZone.Look(Ara.Camera.Eye.at);
        (Lake.Over(Ara.Camera.Eye.at) is { } lake ? (Shown ?? Weather).Under(lake) : Shown ?? Weather).Send();
        Picture.Send();
        fixed (Vector4* v = ShaderValues) Native.ara_globals(v, 32);
        Dry.Send(); Water.Send();
        if (EditorCamera is { } e) e(); else Ara.Camera.Send(dt);
        (Shown ?? Weather).SendDome(); Swarm.SendAll();
        Window.SendAll();
        Audio.Update();
        Snowfall.Update(); if (!hold) { Lightning.Update(); Ambience.Update(); }
        Native.ara_cloth_sync();
        Material.Flush();
    }
    internal static Action? EditorCamera;
    /// <summary>Weather to show instead, for a clear view while editing.</summary>
    internal static Weather? Shown;
    internal static void Present(float dt) => Present(dt, false);
    /// <summary>Draw the same moment again, so that temporal effects settle.</summary>
    internal static void Hold(float dt) { Present(dt, true); Ui.Flush(); Sync(); Native.ara_render(dt); }
}
