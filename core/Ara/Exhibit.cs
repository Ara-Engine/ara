using System.Text;
namespace Ara;

/// <summary>
/// The option --model: instead of the game, one model on squares of a metre beside a post of 1.8 m, from four sides on one picture. So one knows how large it is, where its front is and
/// what its parts are called, before writing code with it.
/// </summary>
sealed partial class Exhibit : Component
{
    static readonly (string name, Vector3 from)[] sides = [("From the front and its right", new(.62f, .42f, 1)), ("Front, seen from +Z", new(0, .06f, 1)), ("Its right side, seen from +X", new(1, .06f, 0)), ("From above, +Z is up and +X to the right", new(0, 1, 0))];
    ModelView view = null!; Camera camera = null!; Bounds box; int side; Vector3 post;

    /// <summary>What "ara surface" asks for: photo|name|metres|size|seed|relief|roughness|even</summary>
    public static void Grow(string wish)
    {
        var w = wish.Split('|'); float N(int i) => float.Parse(w[i], System.Globalization.CultureInfo.InvariantCulture); File.Delete(Assets.Full(w[1] + "_color.jpg")); Scan.Grow(w[0], w[1], N(2), (int)N(3), (int)N(4), N(5), N(6), N(7));
    }
    public static void Set(string path)
    {
        if (path.StartsWith('@')) { World.Spawn<Wall>(default, w => w.List = path[1..]); return; }
        World.Weather = Weather.Clear; World.Weather.Clouds = .2f; World.Sun(heading: 215, height: 48);
        if (path.StartsWith("Assets/")) path = path[7..]; if (Scan.Has(path)) { World.Spawn<Swatch>(default, s => s.Scan = Scan.Load(path)); return; } string[] places = [path, $"engine/models/{path}.glb", $"Models/{path}.glb", $"Models/{path}/{path}.gltf"];
        var node = World.Model(places.FirstOrDefault(Assets.Exists) ?? throw new App.Unknown($"There is no model {path}. This game has: {string.Join(", ", Directory.EnumerateFiles(Path.Combine(App.Root, "Assets"), "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".glb") || f.EndsWith(".gltf")).Select(f => Path.GetRelativePath(Path.Combine(App.Root, "Assets"), f)).DefaultIfEmpty("none"))}")); World.Spawn<Exhibit>(default, e => { e.view = node.Get<ModelView>()!; e.box = e.view.Model!.Bounds; });
    }
    public override void Start()
    {
        World.Ground(400, Surfaces.Grid("#7b8088")).Position = new(0, MathF.Min(0, box.Min.Y) - .002f, 0); var size = box.Size; float gap = MathF.Max(.4f, size.X * .08f); post = new(box.Max.X + gap, .9f, box.Min.Z - gap);
        if (size.Length() is > .6f and < 60) World.Show(Mesh.Cylinder(.05f, 1.8f), Surfaces.Paint("#e8742a"), post);
        camera = Node.Add<Camera>(c => { c.Priority = int.MaxValue; c.Fov = 24; }); Aim();
        Log.Info(Text());
    }
    void Aim()
    {
        var way = Vector3.Normalize(sides[side].from); var turn = side == 3 ? Maths.Angles(90, 0) : Maths.Look(-way); var s = box.Size / 2; float w = 0, h = 0, d = 0;
        for (int i = 0; i < 8; ++i) { var c = Vector3.Transform(new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1) * s, Quaternion.Inverse(turn)); w = MathF.Max(w, c.X); h = MathF.Max(h, c.Y); d = MathF.Max(d, c.Z); }
        float up = MathF.Tan(camera.Fov / 2 * Maths.Degrees); Node.Teleport(box.Center + way * (d + MathF.Max(h * 1.22f, w * 1.15f * App.Height / App.Width) / up), turn);
    }
    /// <summary>The four pictures, on one.</summary>
    public static bool Save(string file)
    {
        var e = World.All<Exhibit>().First(); var sheet = new Contacts(sides.Length);
        for (e.side = 0; e.side < sides.Length; ++e.side) { e.Aim(); for (int i = 0; i < 28; ++i) { if (i == 27) { Ui.Begin(App.Width, App.Height); World.RunDraw(); Ui.End(); } World.Hold(Time.Step); } sheet.Add(); }
        return sheet.Save(file);
    }
    public override void Draw()
    {
        var s = box.Size; Ui.Box(new(14, 14, Ui.Measure(sides[side].name, 34) + 30, 88), "#000000a0", 10); Ui.Text(sides[side].name, 28, 22, 34, "#ffffff", font: Font.Medium);
        Ui.Text(side switch { 1 => $"{s.X:0.00} m wide, {s.Y:0.00} m high", 2 => $"{s.Z:0.00} m long, {s.Y:0.00} m high", 3 => $"{s.X:0.00} m by {s.Z:0.00} m", _ => $"{view.Model!.Triangles:N0} triangles" }, 28, 64, 26, "#ffffffc0");
        if (side is 1 or 2) return;
        var parts = view.Model!.Parts.Where(p => p.Mesh != null).ToList(); if (parts.Count is < 2 or > 40) return;
        foreach (var p in parts) { var at = Camera.ToScreen(p.Mesh!.Bounds.Moved(p.Matrix).Center); var w = Ui.Measure(p.Name, 20) + 14; Ui.Box(new(at.X - w / 2, at.Y - 14, w, 28), "#000000a8", 6); Ui.Text(p.Name, at.X, at.Y - 12, 20, "#ffffff", Align.Center); }
    }
    /// <summary>The same in words and numbers.</summary>
    string Text()
    {
        var m = view.Model!; var s = box.Size; var b = new StringBuilder();
        b.Append($"{s.X:0.###} m wide (x), {s.Y:0.###} m high (y), {s.Z:0.###} m long (z). It reaches from {box.Min:0.##} to {box.Max:0.##} around its origin. {m.Triangles:N0} triangles\n");
        var parts = m.Parts.Where(p => p.Mesh != null).ToList();
        if (parts.Count > 0) b.Append("Parts with a shape, where their middle is and how large they are:\n");
        foreach (var p in parts.Take(60)) { var o = p.Mesh!.Bounds.Moved(p.Matrix); b.Append($"  {p.Name}  at {o.Center:0.##}  {o.Size.X:0.##} x {o.Size.Y:0.##} x {o.Size.Z:0.##} m\n"); }
        if (parts.Count > 60) b.Append($"  and {parts.Count - 60} more\n");
        if (m.Materials.Count > 0) b.Append($"Materials: {string.Join(", ", m.Materials.Select(x => x.Name))}\n");
        if (m.Parts.Where(p => p.Mesh == null && !Small().IsMatch(p.Name)).Select(p => p.Name).ToList() is { Count: > 0 } bones) b.Append($"Bones and places: {string.Join(", ", bones.Take(60))}{(bones.Count > 60 ? $" and {bones.Count - 60} more" : "")}\n");
        if (m.Clips.Count > 0) b.Append($"Movements: {string.Join(", ", m.Clips.Select(c => $"{c.Name} {c.Seconds:0.0} s{(c.Stride > 0 ? $" at {c.Stride:0.0} m/s" : "")}"))}\n");
        return b.ToString().TrimEnd();
    }
    /// <summary>Fingers and faces: nobody hangs something on them, and they fill the list.</summary>
    [System.Text.RegularExpressions.GeneratedRegex("Finger|Thumb|Index|Middle|Ring|Pinky|Eye|Lip|Mouth|Cheek|Tongue|Jaw|Nose|Masseter|Caninus|_end$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)] private static partial System.Text.RegularExpressions.Regex Small();
}

/// <summary>The option --model with a surface: a wall, a floor and a ball of it, close up, wide enough to see whether it repeats, and from above.</summary>
sealed class Swatch : Component
{
    static readonly (string name, Vector3 at, Vector3 to, float fov)[] views = [("As a wall, a floor and a ball", new(1.4f, 1.5f, 3.9f), new(-.1f, .75f, 0), 42), ("Close up", new(2.1f, .42f, 2.5f), new(1.6f, 0, 1.75f), 40), ("Wide", new(4, 1.8f, 6), new(12, -.6f, 40), 60), ("From above, three times across", default, default, 20)];
    public Scan Scan = null!; Camera camera = null!; int side;
    public override void Start()
    {
        World.Sun(heading: 60, height: 32); var natural = Surfaces.Scanned(Scan, natural: true); var plain = Surfaces.Scanned(Scan);
        World.Show(Mesh.Box(120, .2f, 120), plain, new(0, -.1f, 0)); World.Show(Mesh.Box(4.4f, 2.4f, .2f), plain, new(0, 1.2f, -.9f)); World.Show(Mesh.Ball(.45f), natural, new(-.75f, .45f, .5f)); World.Show(Mesh.RoundBox(new(.7f, .7f, .7f), .04f), plain, new(.7f, .35f, .3f));
        camera = Node.Add<Camera>(c => c.Priority = int.MaxValue); Aim(); Log.Info($"{Scan.Name}: one repeat is {Scan.Size:0.##} m wide. In code: Surfaces.Scanned(Scan.Load(\"{Scan.Name}\"))");
    }
    void Aim()
    {
        var (_, at, to, fov) = views[side]; camera.Fov = fov;
        if (side == 3) Node.Teleport(new(20, 3 * Scan.Size / 2 / MathF.Tan(fov / 2 * Maths.Degrees), 0), Maths.Angles(90, 0)); else Node.Teleport(at, Maths.Look(Vector3.Normalize(to - at)));
    }
    /// <summary>The four pictures, on one.</summary>
    public bool Save(string file)
    {
        var sheet = new Contacts(views.Length); for (side = 0; side < views.Length; ++side) { Aim(); for (int i = 0; i < 40; ++i) { if (i == 39) { Ui.Begin(App.Width, App.Height); World.RunDraw(); Ui.End(); } World.Hold(Time.Step); } sheet.Add(); }
        return sheet.Save(file);
    }
    public override void Draw() { var name = views[side].name; Ui.Box(new(14, 14, Ui.Measure(name, 30) + 28, 50), "#000000a0", 10); Ui.Text(name, 28, 21, 30, "#ffffff", font: Font.Medium); }
}

/// <summary>Small pictures side by side with their names, for "ara find WORDS OUT.png". The list has a line for each: file|name|remark.</summary>
sealed class Wall : Component
{
    /// <summary>How many stand in a row, and how large each is, in pixels.</summary>
    public const int Across = 6, Wide = 240, High = 300;
    public string List = ""; (Texture? image, string name, string about)[] all = [];
    public override void Start() { all = [.. File.ReadLines(List).Select(l => l.Split('|')).Select(p => (Texture.Load(p[0], compress: false), p[1], p[2]))]; Node.Add<Camera>(); }
    public override void Draw()
    {
        float k = Ui.Width / (Across * Wide); Ui.Box(Ui.Screen, "#1a1b1f");
        for (int i = 0; i < all.Length; ++i)
        {
            var r = new Rect(i % Across * Wide * k, i / Across * High * k, Wide * k, High * k).Shrink(6 * k); Ui.Box(r, "#26282e", 10 * k); var (image, name, about) = all[i];
            if (image != null) Ui.Image(new(r.X, r.Y, r.W, r.W), image, radius: 10 * k); Ui.Text(name, new Rect(r.X + 8 * k, r.Bottom - 56 * k, r.W - 12 * k, 26 * k), 17 * k, "#ffffff", font: Font.Medium); Ui.Text(about, new Rect(r.X + 8 * k, r.Bottom - 31 * k, r.W - 12 * k, 24 * k), 14 * k, "#ffffff90");
        }
    }
}
