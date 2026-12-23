// Takes the small pictures of the engine's surfaces that the editor shows. Run core/tools/previews.py after changing a surface.
using System.Reflection;
return App.Run(args, "Previews", () =>
{
    World.Weather = new() { Sky = Sky.Colors, Horizon = "#6b7480", Zenith = "#2c3440", Clouds = 0, SkyPower = .7f, Haze = 0 };
    World.Picture = Picture.For(Quality.Ultra); World.Picture.Bloom = .3f; World.Picture.AutoExposure = false; World.Picture.Volumetric = false;
    World.Sun(140, 42, 4.5f);
    var all = typeof(Surfaces).GetMethods().Where(m => m.ReturnType == typeof(Material) && m.IsStatic).OrderBy(m => m.Name).ToArray();
    for (int i = 0; i < all.Length; ++i)
    {
        var m = (Material)all[i].Invoke(null, [.. all[i].GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : p.ParameterType == typeof(Color) ? (object)(Color)"#b3372b" : null)])!;
        World.Show(Mesh.Ball(1, 96), m, new(i * 20, 0, 0));
        World.Show(Mesh.Plane(18, 18), new Material("#2a2d31", .8f), new(i * 20, -1.01f, 0));
    }
    var camera = World.Camera(new(0, 1.2f, -5), default, 24);
    camera.Node.Add<Tour>();
});
sealed class Tour : Component
{
    int last = -1;
    public override void LateFrame() { int i = (int)(Time.Now / .6f); if (i != last) { last = i; Node.Teleport(new(i * 20, 1.2f, -5)); } }
}
