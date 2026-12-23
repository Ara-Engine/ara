// Photographs the people and animals of the library for "ara find", the editor and agents. Run core/tools/portraits.py after the list has changed.
return App.Run(args, "Portraits", () =>
{
    World.Weather = new() { Sky = Sky.Colors, Horizon = "#a9aeb8", Zenith = "#8a909b", Clouds = 0, SkyPower = 1.8f, Haze = 0 };
    World.Picture = Picture.For(Enum.Parse<Quality>(Environment.GetEnvironmentVariable("Q") ?? "Ultra")); World.Picture.Bloom = .2f; World.Picture.AutoExposure = false; World.Picture.Exposure = 1.4f; World.Picture.Volumetric = false;
    World.Sun(215, 34, 6);
    var files = File.ReadAllLines(Path.Combine(App.Root, ".ara", "list.txt"));
    for (int i = 0; i < files.Length; ++i)
    {
        var view = World.Model(files[i], new(i * 40, 0, 0)); view.Node.Tag("sitter"); (view.Node.Get<Animator>() ?? view.Node.Add<Animator>()).Play("idle", 0);
    }
    World.Show(Mesh.Plane(4000, 4000), new Material("#6d727b", .95f), new(0, -.002f, 0));
    World.Spawn<Tour>();
});

/// <summary>One after the other, seen from the front and a little to the side: people from the knees up, animals whole.</summary>
sealed class Tour : Component
{
    public const float Each = .5f; int last = -1; Camera camera = null!;
    public override void Start() { camera = Node.Add<Camera>(c => c.Fov = 20); Turn(0); }
    public override void LateFrame() { int i = (int)(Time.Now / Each); if (i != last) Turn(i); }
    void Turn(int i)
    {
        last = i; if (World.Tagged("sitter").ElementAtOrDefault(i) is not { } n) return; var box = n.Get<ModelView>()!.Model!.Bounds; var at = n.Position + new Vector3(box.Center.X, 0, box.Center.Z);
        bool animal = box.Size.Z > box.Size.Y * .75f, forged = n.Name is "goblin" or "ogre" or "knight" or "raider"; // their heads are larger than the ones they were made from
        float tall = animal ? MathF.Max(box.Size.Y, box.Size.Z * .82f) * 1.3f : box.Max.Y * (forged ? .85f : .62f); var middle = at + new Vector3(0, animal ? box.Max.Y * .5f : box.Max.Y * (forged ? 1.18f : 1.03f) - tall / 2, 0);
        var way = Vector3.Normalize(animal ? new(.95f, .22f, .75f) : new(.34f, .1f, 1)); Node.Teleport(middle + way * (tall / 2 / MathF.Tan(10 * Maths.Degrees)), Maths.Look(-way));
    }
}
