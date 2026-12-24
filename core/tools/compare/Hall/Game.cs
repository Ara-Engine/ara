// The hall of ../hall.py, lit by the numbers in ../hall.json: 1 in the picture is 1000 cd/m2.
//   ara shot . out.png --buffer hdr -- day hall
using System.Text.Json;
var words = args.Where(a => !a.StartsWith("--")).ToList();
return App.Run(args, "Hall", () =>
{
    var folder = Path.GetFullPath(Path.Combine(App.Root, "..")); using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "hall.json"))); var all = file.RootElement;
    bool day = !words.Contains("night"); var view = all.GetProperty("views").GetProperty(words.FirstOrDefault(w => all.GetProperty("views").TryGetProperty(w, out _)) ?? "hall");
    Vector3 V(JsonElement e) => new(-e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle()); Color C(JsonElement e) => Color.FromLinear(new Vector4(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle(), 1));
    var sky = all.GetProperty("sky"); var sun = all.GetProperty("sun");
    World.Weather = new() { Sky = Sky.Panorama, Panorama = Texture.Load(Path.Combine(folder, "sky.hdr"), false), PanoramaTurn = 180, /* Blender looks at the middle of the image along +X, which is -X here */ SkyPower = words.Contains("nosky") ? 0 : sky.GetProperty(day ? "nits" : "night").GetSingle() / 1000, Ambient = Color.Black, Haze = 0, Wind = default, Gusts = 0, Sounds = 0, CloudShadows = false, Stars = 0 };
    if (day && words.Contains("nosun")) { }
    else if (day)
    {
        var to = V(sun.GetProperty("towards"));
        World.Sun(MathF.Atan2(to.X, to.Z) / Maths.Degrees, MathF.Asin(to.Y) / Maths.Degrees, sun.GetProperty("lux").GetSingle() / 1000, C(sun.GetProperty("colour")));
    }
    else foreach (var (n, l) in all.GetProperty("lamps").EnumerateArray().Index()) if (!words.Any(w => w.StartsWith("lamp")) || words.Contains("lamp" + n)) World.Lamp(V(l.GetProperty("at")), C(l.GetProperty("colour")), l.GetProperty("lumen").GetSingle() / 1000 / (4 * MathF.PI), 40, !words.Contains("bare")).Radius = l.GetProperty("radius").GetSingle();
    World.Model(Path.Combine(folder, "hall.glb"));
    // "all" goes through the views, three seconds each: --at 3,6,9,12,15
    var order = new[] { "hall", "statue", "table", "court", "lion" };
    if (words.Contains("all")) for (int i = 1; i < 5; i++) { var v = all.GetProperty("views").GetProperty(order[i]); var (eye, to, fov) = (V(v.GetProperty("eye")), V(v.GetProperty("target")), v.GetProperty("fov").GetSingle()); World.After(i * 3 + .1f, () => World.Camera(eye, to, fov)); }
    var lens = World.Camera(V(view.GetProperty("eye")), V(view.GetProperty("target")), view.GetProperty("fov").GetSingle());
    var at = V(view.GetProperty("target")); if (words.Contains("slide")) lens.Node.Add<Slide>(x => x.At = at);
    var p = World.Picture; p.AutoExposure = false; if (words.Contains("rays")) p.Bounce = Bounce.RayTraced; if (words.Contains("probes")) p.Bounce = Bounce.Volume; p.Exposure = float.Parse(words.FirstOrDefault(w => w.StartsWith("exposure="))?[9..] ?? "1"); p.Bloom = 0; p.LightShafts = false; p.LensFlare = false;
});

/// <summary>Moves a camera sideways from the fourth second on.</summary>
sealed class Slide : Component
{
    public Vector3 At; Vector3 from; float t;
    public override void Start() => from = Position;
    public override void Frame() { t += Time.Delta; Position = from + Vector3.Normalize(Vector3.Cross(Vector3.UnitY, At - from)) * MathF.Max(0, t - 4) * 1.5f; Node.LookAt(At); }
}
