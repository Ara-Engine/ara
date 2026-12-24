/// <summary>The hall: brick, steel, a furnace that burns, and evening sun through dusty windows. Nothing here moves.</summary>
static class Hall
{
    public const float Wide = 20, Deep = 14, High = 8;
    static readonly Material brick = Surfaces.Scanned(Scan.OldBrick, relief: .012f), steel = Surfaces.Paint("#39443f", wear: .75f, dirt: .8f), floor = Surfaces.Concrete(panels: 3, wear: .9f, color: "#6f6a63"), tin = Surfaces.Metal(rust: .7f, coat: .8f), fire = Surfaces.Scanned(Scan.Brick, tint: "#4a3a33"), iron = Surfaces.Metal(rust: .5f, color: "#6d6a66");

    public static void Make()
    {
        var sky = Weather.Clear; (sky.Clouds, sky.Haze, sky.Fog, sky.Wetness, sky.Puddles, sky.Wind) = (.3f, 2, .008f, .45f, .55f, default); World.Weather = sky; World.Sun(heading: 262, height: 24, power: 7, color: "#ffc98a");
        World.Ground(90, Surfaces.Asphalt(wear: .8f)); World.Box(new(0, .02f, 1), new(Wide, .1f, Deep), floor);
        float west = -Wide / 2, east = Wide / 2, south = 1 - Deep / 2, north = 1 + Deep / 2;
        World.Box(new(0, High / 2, north + .2f), new(Wide + .8f, High, .4f), brick); World.Box(new(0, High / 2, south - .2f), new(Wide + .8f, High, .4f), brick); World.Box(new(east + .2f, High / 2, 1), new(.4f, High, Deep), brick);
        // Four tall windows to the west, with bars, and a slit along the ridge of the roof
        World.Box(new(west - .2f, 1.4f, 1), new(.4f, 2.8f, Deep), brick); World.Box(new(west - .2f, High - .6f, 1), new(.4f, 1.2f, Deep), brick);
        for (int i = 0; i <= 4; ++i) World.Box(new(west - .2f, 4.8f, south + .5f + i * (Deep - 1) / 4), new(.4f, 4, i is 0 or 4 ? 1 : 1.1f), brick);
        var bars = Mesh.Build(b => { b.Part(steel); for (int i = 0; i < 4; ++i) { float z = south + .5f + (i + .5f) * (Deep - 1) / 4; for (int k = -1; k <= 1; ++k) b.Box(new(west - .2f, 4.8f, z + k * .55f), new(.05f, 4, .05f)); for (int k = 0; k < 4; ++k) b.Box(new(west - .2f, 3.2f + k, z), new(.05f, .05f, 2.2f)); } }); World.Show(bars, name: "Window bars");
        foreach (float side in new[] { -1f, 1 }) World.Box(new(0, High + .1f, 1 + side * (Deep / 4 + .35f)), new(Wide + .8f, .2f, Deep / 2 - .7f), tin);
        // The frame that carries the roof and the rail of the crane
        World.Show(Mesh.Build(b =>
        {
            b.Part(steel);
            void Beam(Vector3 at, Vector3 size) { bool up = size.Y > size.X && size.Y > size.Z, across = size.X > size.Z; if (up) { b.Box(at, new(size.X * .16f, size.Y, size.Z)); b.Box(at - Vector3.UnitX * size.X * .45f, size with { X = size.X * .1f }); b.Box(at + Vector3.UnitX * size.X * .45f, size with { X = size.X * .1f }); } else { b.Box(at, across ? size with { Z = size.Z * .16f } : size with { X = size.X * .16f }); b.Box(at - Vector3.UnitY * size.Y * .45f, size with { Y = size.Y * .1f }); b.Box(at + Vector3.UnitY * size.Y * .45f, size with { Y = size.Y * .1f }); } }
            for (int i = 0; i < 4; ++i)
            {
                float x = west + 2.2f + i * (Wide - 4.4f) / 3; Beam(new(x, High / 2, north - .2f), new(.3f, High, .3f)); Beam(new(x, High / 2, south + .2f), new(.3f, High, .3f)); Beam(new(x, High - .2f, 1), new(.24f, .36f, Deep));
                for (int k = 0; k < 6; ++k) { float z = south + 1.2f + k * (Deep - 2.4f) / 5; b.Tube([new(x, High - .4f, z), new(x, High - 1.3f, z + (k % 2 == 0 ? .9f : -.9f))], _ => .035f, 6); } b.Box(new(x, High - 1.35f, 1), new(.12f, .12f, Deep));
            }
            Beam(new(0, 6.1f, 2), new(Wide - .6f, .42f, .3f));
            // Pipes along the north wall
            b.Part(iron); foreach (var (y, r) in new[] { (5.2f, .16f), (5.65f, .1f), (.9f, .07f) }) b.Tube([new(west + .2f, y, north - .45f), new(east - .2f, y, north - .45f)], _ => r, 14); for (int i = 0; i < 5; ++i) b.Tube([new(-6 + i * 3.2f, 5.2f, north - .45f), new(-6 + i * 3.2f, .9f, north - .45f)], _ => .055f, 10);
        }), name: "Frame");
        Furnace(new(-7.2f, 0, 6));
        for (int i = 0; i < 3; ++i) { var at = new Vector3(-2 + i * 4.5f, 5.3f, -1.4f); World.Show(Mesh.Build(b => { b.Part(steel); b.Lathe(default, [new(.03f, .5f), new(.05f, .16f), new(.34f, 0), new(.32f, -.01f), new(.03f, .12f)], 24); b.Tube([new(0, .5f, 0), new(0, 2.4f, 0)], _ => .012f, 6); b.Part(new(Color.Black, .4f) { Glow = "#dfe9ff", GlowPower = 24 }); b.Ball(new(0, .06f, 0), .07f, 12); }), at: at, name: "Lamp"); World.Lamp(at - Vector3.UnitY * .1f, "#cfdcff", 13, 9, i == 1); }
    }

    static void Furnace(Vector3 at)
    {
        // Thick walls around a mouth that opens to the south, with a hood that takes the smoke
        World.Box(at + new Vector3(-1.35f, 1.1f, 0), new(.9f, 2.2f, 2.4f), fire); World.Box(at + new Vector3(1.35f, 1.1f, 0), new(.9f, 2.2f, 2.4f), fire); World.Box(at + new Vector3(0, 1.1f, .95f), new(1.8f, 2.2f, .5f), fire); World.Box(at + new Vector3(0, 2.45f, 0), new(3.6f, .5f, 2.4f), fire); World.Box(at + new Vector3(0, .15f, -.1f), new(1.8f, .3f, 1.7f), fire);
        World.Show(Mesh.Build(b => { b.Part(iron); b.Lathe(new(0, 2.7f, 0), [new(1.3f, 0), new(1.25f, .1f), new(.42f, 1.5f), new(.4f, 6)], 32); b.Box(new(0, 1.72f, -1.22f), new(2.2f, .12f, .1f)); b.Box(new(-.98f, .9f, -1.22f), new(.12f, 1.75f, .1f)); b.Box(new(.98f, .9f, -1.22f), new(.12f, 1.75f, .1f)); }), at: at, name: "Hood");
        Fx.Blaze(at + new Vector3(0, .32f, 0), 1.25f); World.Show(Mesh.Build(b => { b.Part(Surfaces.Lava(speed: .3f, crust: .7f)); for (int i = 0; i < 26; ++i) { var r = new Rng((ulong)i + 1); b.Rock(new(r.Range(-.75f, .75f), .36f, r.Range(-.7f, .5f)), r.Range(.1f, .2f), i, .5f, 5); } }), at: at, name: "Coals");
    }
}
