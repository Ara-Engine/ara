namespace Ara;

/// <summary>The built-in materials with their settings by name. Natural ones read a Scan; the others are computed in the shader, so they stay sharp up close and never repeat.
/// Every value may be left out. 0 stands for the usual amount; use .001 for none.</summary>
public static class Surfaces
{
    static Material Make(string name, Color? color, float roughness = .8f, float metalness = 0) => new(color ?? Color.White, roughness, metalness) { Surface = name, Name = name };
    static Vector4 V(float x = 0, float y = 0, float z = 0, float w = 0) => new(x, y, z, w);
    static Vector4 C(Color? c, float w = 0) => c is { } k ? k.Linear with { W = w } : new(0, 0, 0, w);

    // Scans that a surface function reads when the material names none. They load when the material is first shown.
    static readonly Dictionary<string, string[]> usual = new() { ["Terrain"] = ["grass", "soil", "gravel", "cliff", "sand", "snow"], ["Volume"] = ["grass", "soil", "gravel", "cliff", "sand", "snow"], ["Scanned"] = ["concrete"], ["Rock"] = ["boulder"], ["Ground"] = ["soil", "grass"], ["Sand"] = ["sand"], ["Snow"] = ["snow"], ["Bark"] = ["bark"], ["Concrete"] = ["concrete"], ["Road"] = ["tarmac", "asphalt"], ["Asphalt"] = ["tarmac", "asphalt"] };
    internal static void Furnish(Material m)
    {
        if (m.Surface == null || !usual.TryGetValue(m.Surface, out var names)) return;
        for (int i = 0; i < names.Length; ++i) if (!m.Has(i)) m.With(i, Scan.Load(names[i]));
    }

    /// <summary>One-metre squares for blocking out a level.</summary>
    public static Material Grid(Color? color = null) => Make("Grid", color);
    public static Material Asphalt(float wear = 0, float stone = 0) => Make("Asphalt", null).With(0, V(wear, stone));
    /// <summary>For meshes whose coordinates are metres across and along. The Road component uses it by itself.</summary>
    public static Material Road(float width = 8, float lanes = 2, float wear = 0, Color? paint = null) => Make("Road", null).With(0, V(width, lanes, wear)).With(1, C(paint));
    public static Material Kerb(Color? first = null, Color? second = null, float block = 0) => Make("Kerb", null).With(0, V(block)).With(1, C(first)).With(2, C(second));
    /// <summary>panels is the size of the formwork in metres.</summary>
    public static Material Concrete(float panels = 0, float wear = 0, Color? color = null) => Make("Concrete", color).With(0, V(panels, wear));
    public static Material Brick(Color? color = null, float wear = 0, Color? mortar = null, float length = 0, float height = 0) => Make("Brick", color).With(0, V(length, height, wear)).With(1, C(mortar));
    public static Material Cobbles(float size = 0, float round = 0, Color? color = null, Color? joint = null) => Make("Cobbles", color).With(0, V(size, round)).With(1, C(joint));
    /// <summary>A painted wall or ceiling indoors. rough is the texture that the roller left, wear brings cracks and stains and from .4 on lets the paint come off, gloss is for kitchens and hospitals.</summary>
    public static Material Plaster(Color? color = null, float rough = 0, float wear = 0, float gloss = 0) => Make("Plaster", color ?? "#d9d3c7", .9f).With(0, V(rough, wear, gloss));
    /// <summary>Printed paper on a wall, in stripes this wide in metres with an ornament on every other one. ornament .001 leaves the stripes.</summary>
    public static Material Wallpaper(Color? color = null, Color? print = null, float stripe = 0, float ornament = 0, float wear = 0, float shine = 0) => Make("Wallpaper", color ?? "#8d9a84", .8f).With(0, V(stripe, ornament, wear, shine)).With(1, C(print, print == null ? 0 : 1));
    /// <summary>Polished stone with veins. slab is the size of the plates in metres, negative for one piece as in columns and tops. A second colour lays a checkerboard.</summary>
    public static Material Marble(Color? color = null, float slab = 0, float veins = 0, float polish = 0, float wear = 0, Color? vein = null, Color? second = null) => Make("Marble", color ?? "#d8d4cc", .2f).With(0, V(slab, veins, polish, wear)).With(1, C(vein)).With(2, C(second, second == null ? 0 : 1));
    /// <summary>Give a second colour for a checkerboard.</summary>
    public static Material Tiles(float size = 0, float gloss = 0, Color? color = null, Color? second = null, Color? joint = null, float joints = 0, float variation = 0) => Make("Tiles", color).With(0, V(size, joints, variation, gloss)).With(1, C(second, second == null ? 0 : 1)).With(2, C(joint));
    /// <summary>A whole building front on one box: windows, floors and rooms behind the glass. lit is the share of rooms with light.</summary>
    public static Material Facade(float window = 0, float floor = 0, float lit = 0, float glass = 0, Color? wall = null, Color? light = null, float brightness = 0) => Make("Facade", wall).With(0, V(window, floor, lit, glass)).With(1, C(light, brightness));
    /// <summary>Boards. A negative length lets them stand upright instead of lying. A negative plank width makes one solid piece, for beams, and with a negative length for posts and shafts.</summary>
    public static Material Wood(float plank = 0, float length = 0, float varnish = 0, float weather = 0, Color? color = null) => Make("Wood", color).With(0, V(plank, length, varnish, weather));
    /// <summary>Wooden shingles for roofs and walls, in rows. round shapes their ends, from 0 to 1 for a church.</summary>
    public static Material Shingles(float width = 0, float row = 0, float weather = 0, float round = 0, Color? color = null) => Make("Shingles", color).With(0, V(width, row, weather, round));
    /// <summary>Straw on a roof, in courses this high. .001 is a haystack.</summary>
    public static Material Thatch(float course = 0, Color? color = null) => Make("Thatch", color, .95f).With(0, V(course));
    /// <summary>Bare metal, a little rusty unless rust is .001. A coat of 1 gives the dull grey of zinc-dipped steel: barriers, roofs, lamp posts.</summary>
    public static Material Metal(float rust = 0, float brushed = 0, float polish = 0, Color? color = null, float coat = 0) => Make("Metal", color ?? "#b8bcc0", .4f, 1).With(0, V(rust, brushed, polish, coat));
    /// <summary>Painted steel that has been used, with scratches, dirt and rust. For something new wear and dirt are .001. gloss goes from .001, dull like chalk, to 1, a new car; .6 without it. Walls of a house are Plaster.</summary>
    public static Material Paint(Color color, float wear = 0, float gloss = 0, float dirt = 0) => Make("Paint", color, .4f).With(0, V(wear, gloss, dirt));
    /// <summary>Hull plates with seams, bolts, vents and strip lights, for ships, stations and factories.</summary>
    public static Material Panels(float size = 0, float wear = 0, float lit = 0, Color? color = null, Color? light = null, float brightness = 0, Color? accent = null, float share = 0) => Make("Panels", color, .5f).With(0, V(size, wear, lit)).With(1, C(light, brightness)).With(2, C(accent, share));
    public static Material Fabric(Color? color = null, float threads = 0, float fuzz = 0, Color? second = null) => Make("Fabric", color, .9f).With(0, V(threads, fuzz)).With(1, C(second, second == null ? 0 : 1));
    /// <summary>For boulders and cliffs of any shape. A colour takes the place of the scan's average colour.</summary>
    public static Material Rock(Scan? scan = null, float size = 1, float moss = 0, Color? color = null, Color? mossColor = null) => Make("Rock", color, .9f).With(0, V(size, moss)).With(1, C(mossColor)).With(0, scan);
    /// <summary>Flat ground that joins up between pieces. cover is the share that a second scan, usually grass, grows over.</summary>
    public static Material Ground(Scan? scan = null, float cover = 0, Color? color = null, Color? coverColor = null, float size = 1, Scan? over = null) => Make("Ground", color, .95f).With(0, V(size, cover)).With(1, C(coverColor)).With(0, scan).With(1, over);
    public static Material Sand(float ripples = 0, float spacing = 0, Color? color = null) => Make("Sand", color, .95f).With(0, V(ripples, spacing));
    public static Material Snow(float crust = 0) => Make("Snow", null, .8f).With(0, V(crust));
    public static Material Ice(float snow = 0) => Make("Ice", null, .1f).With(0, V(snow));
    public static Material Lava(float speed = 0, float crust = 0, float scale = 0, Color? color = null, float brightness = 0) => Make("Lava", null).With(0, V(speed, crust, scale)).With(1, C(color, brightness));
    /// <summary>A photographed material, see Scan. relief is the depth of its joints and grains in metres, for walls and floors seen up close. natural blends around corners, for rocks and earth.</summary>
    public static Material Scanned(Scan scan, float size = 1, float relief = 0, bool natural = false, Color? tint = null) => Make("Scanned", tint).With(0, V(size, relief, natural ? 1 : 0)).With(0, scan);
    /// <summary>Landscape that chooses its own cover. rock is the steepness where rock begins, sand and snow are heights in metres. Colours replace the average colour of a scan.</summary>
    public static Material Terrain(float rock = 0, float sand = 0, float snow = 0, float dry = 0, Color? grass = null, Color? soil = null, Color? stone = null, Color? sandColor = null,
        Scan? grassScan = null, Scan? soilScan = null, Scan? pathScan = null, Scan? stoneScan = null, Scan? sandScan = null, Scan? snowScan = null)
        => Make("Terrain", null, 1).With(0, V(rock, sand, snow, dry)).With(1, C(grass)).With(2, C(soil)).With(3, C(stone)).With(4, C(sandColor))
            .With(0, grassScan).With(1, soilScan).With(2, pathScan).With(3, stoneScan).With(4, sandScan).With(5, snowScan);
    /// <summary>A glowing energy field. Strike makes it flare where something hit.</summary>
    public static Material Shield(Color? color = null, float brightness = 0, float cell = 0) { var m = Make("Shield", null).With(0, V(cell)).With(1, C(color, brightness)); m.Look = Look.Unlit; m.Blend = Blend.Add; m.TwoSided = true; m.NoShadow = true; return m; }
    /// <summary>Send a ring of light over a Shield from the point that was hit.</summary>
    public static void Strike(Material shield, Vector3 at) => World.Tween(1.6f, k => shield[2] = k < 1 ? new(at, k * 1.6f + .001f) : default, Ease.Linear);
    /// <summary>Stars, a galaxy and glowing gas for Weather.Dome. gas is the share of the sky it covers, sun the width of the sun in degrees.</summary>
    public static Material Space(float gas = .55f, Color? first = null, Color? second = null, float brightness = 0, float stars = 0, float sun = 0, float seed = 0, float glare = 0)
        => Make("Space", null, 1).With(0, V(gas, stars, seed, sun)).With(1, C(first, brightness)).With(2, C(second, glare));
    /// <summary>A world seen from space, for World.Planet or any ball. sea, clouds, ice and craters go from 0 to 1, with .001 for none; turn is how often the clouds go around in a minute.</summary>
    public static Material Planet(float sea = 0, float clouds = .5f, float cities = 1, float ice = 0, float craters = 0, Color? land = null, Color? dry = null, Color? water = null, float seed = 0, float turn = .01f)
        => Make("Planet", null, .9f).With(0, V(sea, clouds, cities, seed)).With(1, C(land)).With(2, C(dry)).With(3, C(water)).With(4, V(craters, ice, turn));
    /// <summary>The air around a planet of this share of the ball's size. World.Planet makes it by itself.</summary>
    public static Material Air(float ground = 0, Color? color = null, float density = 0, float brightness = 0) { var m = Make("Air", Color.Black, 1).With(0, V(ground, density)).With(1, C(color, brightness)); m.Look = Look.Unlit; m.Blend = Blend.Add; m.NoShadow = true; return m; }
    /// <summary>Car paint: a coloured metal flake coat under clear lacquer.</summary>
    public static Material CarPaint(Color color, float flakes = .35f) => new(color, .38f, flakes) { Look = Look.Clearcoat, Clearcoat = 1, ClearcoatRoughness = .03f, Name = "CarPaint" };
    public static Material Chrome() => new("#d8dadd", .05f, 1) { Name = "Chrome" };
    public static Material Rubber() => new("#17181a", .85f) { Name = "Rubber" };
    public static Material Plastic(Color color, float roughness = .45f) => new(color, roughness) { Name = "Plastic" };
}
