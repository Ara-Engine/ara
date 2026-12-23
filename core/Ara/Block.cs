namespace Ara;

public enum BlockForm { Cube, /// <summary>One can look through it, but not walk.</summary>
    Glass, /// <summary>With holes in it.</summary>
    Leaves, /// <summary>Two crossed pictures that one walks through: grass, flowers, torches.</summary>
    Plant, Water }

/// <summary>One kind of block for a world of Blocks. It takes its look from a picture file, from a function that paints, or from any Material. The usual ones are ready: Block.Grass, Block.Stone, Block.Planks.</summary>
public sealed class Block(string name)
{
    public string Name => name;
    /// <summary>Image files in Assets for all sides, and for the top and the bottom when they look different.</summary>
    public string? Picture { get; init; }
    public string? Top { get; init; }
    public string? Bottom { get; init; }
    /// <summary>The same as functions: u to the right and v down, 0..1, and they get colours back. Light parts stand out a little.</summary>
    public Func<float, float, Color>? Paint { get; init; }
    public Func<float, float, Color>? PaintTop { get; init; }
    public Func<float, float, Color>? PaintBottom { get; init; }
    /// <summary>Any material in place of pictures: Surfaces.Brick(), Surfaces.Scanned(Scan.Slate).</summary>
    public Material? Material { get; init; }
    public BlockForm Form { get; init; }
    /// <summary>Brightness of its own light. The nearest ones around the camera really light the world.</summary>
    public float Glow { get; init; }
    /// <summary>Colour of that light, and of the dust when it breaks.</summary>
    public Color Color { get; init; } = "#8a8a8a";
    /// <summary>For your game: seconds of digging until it breaks. 0 never breaks.</summary>
    public float Hard { get; init; } = 1;
    [Range(0, 1)] public float Roughness { get; init; } = .9f;
    [Range(0, 1)] public float Metal { get; init; }
    /// <summary>For stone, soil and the like: some blocks show the picture mirrored, so that one does not see it repeat.</summary>
    public bool Mixed { get; init; }
    /// <summary>What it sounds like.</summary>
    public Stuff Stuff { get; init; } = Stuff.Stone;
    public bool Solid => Form is BlockForm.Cube or BlockForm.Glass or BlockForm.Leaves;
    public override string ToString() => Name;
    internal byte id; internal byte[] tiles = new byte[3]; // sides, top, bottom

    // ---- the usual ones
    // Smooth noise that repeats after one block
    static float Spots(float u, float v, int cells, int seed)
    {
        float x = u * cells, y = v * cells; int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y); float a = x - i, b = y - j; a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b);
        float At(int p, int q) { p = (p % cells + cells) % cells; q = (q % cells + cells) % cells; uint h = (uint)(p * 374761393 + q * 668265263 + seed * 1274126177); h = (h ^ h >> 13) * 1274126177; return ((h ^ h >> 16) & 0xffff) / 65535f; }
        return Maths.Lerp(Maths.Lerp(At(i, j), At(i + 1, j), a), Maths.Lerp(At(i, j + 1), At(i + 1, j + 1), a), b);
    }
    static float Rough(float u, float v, int cells, int seed) => Spots(u, v, cells, seed) * .5f + Spots(u, v, cells * 2, seed + 1) * .28f + Spots(u, v, cells * 4, seed + 2) * .22f;
    // Stones side by side: how far inside one a point lies, and a number for it
    static (float inside, float own) Stones(float u, float v, int cells, int seed)
    {
        float x = u * cells, y = v * cells, best = 9, second = 9, own = 0; int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y);
        for (int q = j - 1; q <= j + 1; ++q) for (int p = i - 1; p <= i + 1; ++p)
        {
            int a = (p % cells + cells) % cells, b = (q % cells + cells) % cells; uint h = (uint)(a * 374761393 + b * 668265263 + seed * 1274126177); h = (h ^ h >> 13) * 1274126177; h ^= h >> 16;
            float d = new Vector2(p + .2f + (h & 255) / 425f - x, q + .2f + (h >> 8 & 255) / 425f - y).Length(); if (d < best) { second = best; best = d; own = (h >> 16 & 255) / 255f; } else if (d < second) second = d;
        }
        return (second - best, own);
    }
    static Color Mix(Color a, Color b, float t) => Color.Mix(a, b, Maths.Clamp01(t));
    static Color Lit(Color c, float by) => c * by;
    static Color Earthy(float u, float v) { var (inside, own) = Stones(u, v, 6, 5); var c = Lit(Mix("#4e3724", "#7b5a3c", Rough(u, v, 5, 3)), .8f + Spots(u, v, 32, 9) * .35f); return own > .72f && inside > .22f ? Lit("#8b7c6a", .75f + inside * .35f) : c; }
    static Color Turf(float u, float v) => Lit(Mix("#465f2b", "#82974c", Rough(u, v, 7, 11)), .62f + Spots(u, v, 32, 13) * .7f);
    static Color Rocky(float u, float v) { float n = Rough(u, v, 4, 21), crack = MathF.Abs(Rough(u, v, 3, 27) - .5f); return Lit(Mix("#6f6f70", "#96948f", n), (.82f + Spots(u, v, 32, 23) * .26f) * Maths.Lerp(.8f, 1, Maths.Smooth(0, .03f, crack))); }
    static Func<float, float, Color> Vein(Color of, int seed) => (u, v) => { var (inside, own) = Stones(u, v, 5, seed); float body = own > .52f ? Maths.Smooth(.16f, .3f, inside) : 0; return Mix(Rocky(u, v), Lit(of, .7f + inside * .8f + Spots(u, v, 24, seed) * .25f), body); };
    // Many small leaves, one over the other
    static Color Foliage(float u, float v, int cells, int seed, Color dark, Color light)
    {
        float top = -1; Color c = Lit(dark, .35f) with { A = 0 };
        for (int layer = 0; layer < 3; ++layer) for (int q = -1; q <= 1; ++q) for (int p = -1; p <= 1; ++p)
        {
            float x = u * cells + layer * .33f, y = v * cells + layer * .61f; int i = (int)MathF.Floor(x) + p, j = (int)MathF.Floor(y) + q, a = (i % cells + cells) % cells, b = (j % cells + cells) % cells;
            uint h = (uint)(a * 374761393 + b * 668265263 + (seed + layer) * 1274126177); h = (h ^ h >> 13) * 1274126177; h ^= h >> 16; float high = layer + (h & 255) / 255f; if (high < top) continue;
            var d = new Vector2(x - i - .2f - (h >> 8 & 255) / 425f, y - j - .2f - (h >> 16 & 255) / 425f); float turn = (h >> 5 & 1023) / 1023f * MathF.Tau; d = new(d.X * MathF.Cos(turn) + d.Y * MathF.Sin(turn), d.Y * MathF.Cos(turn) - d.X * MathF.Sin(turn));
            float t = d.X / .72f, half = .34f * (1 - t * t) * (1 - t * .3f); if (MathF.Abs(t) >= 1 || MathF.Abs(d.Y) > half) continue; top = high;
            c = Lit(Mix(dark, light, (h >> 24) / 255f * .6f + high / 3 * .4f), (.62f + high * .16f) * (MathF.Abs(d.Y) < .03f ? 1.25f : .85f + MathF.Abs(d.Y) / half * .2f)) with { A = 1 };
        }
        return c;
    }
    static float Row(float v, int n, out float at) { at = v * n; float i = MathF.Floor(at); at -= i; return i; }
    static Color Wooden(float u, float v, Color dark, Color light) => Mix(dark, light, Rough(u, v, 3, 31) * .6f + Spots(u * .999f, v, 40, 33) * .15f + MathF.Abs(Spots(u, v * .12f, 24, 35) - .5f) * .9f);

    public static readonly Block Dirt = new("Dirt") { Mixed = true, Paint = Earthy, Color = "#6b5138", Hard = .5f, Stuff = Stuff.Dirt };
    public static readonly Block Grass = new("Grass") { Paint = (u, v) => v < .16f + Spots(u, .3f, 13, 41) * .2f ? Lit(Turf(u, v), 1.02f - v) : Lit(Earthy(u, v), v < .4f ? .85f : 1), PaintTop = Turf, PaintBottom = Earthy, Color = "#64803a", Hard = .6f, Stuff = Stuff.Grass };
    public static readonly Block Stone = new("Stone") { Mixed = true, Paint = Rocky, Color = "#83827f", Hard = 1.6f };
    public static readonly Block Cobble = new("Cobble") { Mixed = true, Paint = (u, v) => { var (inside, own) = Stones(u, v, 5, 51); return Lit(Mix("#5f5e5d", "#9b978f", own), Maths.Lerp(.42f, 1.04f, Maths.Smooth(0, .3f, inside)) * (.86f + Spots(u, v, 32, 53) * .22f)); }, Color = "#83827f", Hard = 1.8f };
    public static readonly Block Gravel = new("Gravel") { Mixed = true, Paint = (u, v) => { var (inside, own) = Stones(u, v, 10, 57); return Lit(Mix("#6b655d", "#a39a8d", own), Maths.Lerp(.5f, 1.05f, Maths.Smooth(0, .4f, inside))); }, Color = "#857d73", Hard = .6f, Stuff = Stuff.Gravel };
    public static readonly Block Sand = new("Sand") { Mixed = true, Paint = (u, v) => Lit(Mix("#cdb27c", "#e3cf9c", Rough(u, v, 4, 61)), .9f + Spots(u, v, 48, 63) * .16f), Color = "#d8c18c", Hard = .4f, Stuff = Stuff.Sand };
    public static readonly Block Sandstone = new("Sandstone") { Paint = (u, v) => Lit(Mix("#bfa068", "#dcc48e", Rough(u * .999f, v, 3, 65) * .4f + Spots(.2f, v, 9, 67) * .6f), .9f + Spots(u, v, 40, 69) * .14f), PaintTop = (u, v) => Lit("#d8bf88", .86f + Rough(u, v, 6, 66) * .2f), Color = "#cdb27a", Hard = 1.2f };
    public static readonly Block Snow = new("Snow") { Mixed = true, Paint = (u, v) => Lit("#eef3f8", .93f + Rough(u, v, 5, 71) * .08f), Color = "#eef3f8", Hard = .3f, Roughness = .7f, Stuff = Stuff.Snow };
    public static readonly Block Ice = new("Ice") { Mixed = true, Paint = (u, v) => Mix("#8fc0dc", "#d6eef8", Rough(u, v, 3, 73) * .7f + (MathF.Abs(Rough(u, v, 4, 75) - .5f) < .02f ? .5f : 0)), Color = "#a9d4ea", Hard = .8f, Roughness = .12f, Stuff = Stuff.Glass };
    public static readonly Block Trunk = new("Trunk") { Paint = (u, v) => { float ridge = MathF.Abs(MathF.Sin((u + Spots(u, v, 4, 81) * .11f) * MathF.Tau * 5)); return Lit(Mix("#3d2b1c", "#7a5c3f", ridge * .8f + Spots(u, v * .4f, 24, 83) * .3f), .85f + Spots(u, v, 32, 85) * .2f); },
        PaintTop = (u, v) => { float r = new Vector2(u - .5f, v - .5f).Length(); return MathF.Max(MathF.Abs(u - .5f), MathF.Abs(v - .5f)) > .44f ? Lit("#54402c", .8f + Spots(u, v, 24, 87) * .4f) : Mix("#a98252", "#cfa877", .5f + .5f * MathF.Sin((r + Spots(u, v, 5, 89) * .05f) * 62)); }, Color = "#7a5c3f", Hard = 1.2f, Stuff = Stuff.Wood };
    public static readonly Block Planks = new("Planks") { Paint = (u, v) => { float i = Row(v, 4, out float at), shift = i % 2 * .5f + .25f, end = MathF.Abs((u + shift) % 1 - .5f); float gap = MathF.Min(MathF.Min(at, 1 - at) * .25f, .5f - end); return Lit(Wooden(u, (v + i * .37f) % 1, "#8d6538", "#c79a62"), Maths.Lerp(.42f, .9f + i % 3 * .07f, Maths.Smooth(0, .018f, gap))); }, Color = "#b08550", Hard = 1, Roughness = .75f, Stuff = Stuff.Wood };
    public static readonly Block Brick = new("Brick") { Paint = (u, v) => { float i = Row(v, 4, out float at), x = (u * 2 + i % 2 * .5f) % 1; float gap = MathF.Min(MathF.Min(at, 1 - at) * .25f, MathF.Min(x, 1 - x) * .5f); return gap < .022f ? Lit("#b5aca0", .8f + Spots(u, v, 32, 91) * .2f) : Lit(Mix("#7d3a2a", "#a8553d", Spots(MathF.Floor(u * 2 + i % 2 * .5f) / 2 + .1f, i / 4 + .1f, 8, 93)), .85f + Rough(u, v, 9, 95) * .25f); }, Color = "#96492f", Hard = 1.8f };
    public static readonly Block Leaves = new("Leaves") { Form = BlockForm.Leaves, Paint = (u, v) => Foliage(u, v, 7, 101, "#35531f", "#7c9a48"), Color = "#4f7a2c", Hard = .3f, Stuff = Stuff.Grass };
    public static readonly Block Needles = new("Needles") { Form = BlockForm.Leaves, Paint = (u, v) => Lit(Mix("#1e3d26", "#41684a", Spots(u, v, 28, 105)), .6f + Spots(u, v, 32, 107) * .6f) with { A = Rough(u, v, 9, 109) > .38f ? 1 : 0 }, Color = "#345a3c", Hard = .3f, Stuff = Stuff.Grass };
    public static readonly Block Glass = new("Glass") { Form = BlockForm.Glass, Paint = (u, v) => { float e = MathF.Min(MathF.Min(u, 1 - u), MathF.Min(v, 1 - v)); return e < .05f ? "#c6dade" : new Color(.8f, .93f, .96f, MathF.Abs((u + v) % 1 - .55f) < .035f ? 1 : 0); }, Color = "#cfe6ea", Hard = .4f, Roughness = .06f, Stuff = Stuff.Glass };
    public static readonly Block Coal = new("Coal") { Mixed = true, Paint = Vein("#1d1d20", 111), Color = "#2a2a2d", Hard = 2 };
    public static readonly Block Iron = new("Iron") { Mixed = true, Paint = Vein("#c99a78", 113), Color = "#c99a78", Hard = 2.4f, Roughness = .6f, Metal = .3f };
    public static readonly Block Gold = new("Gold") { Mixed = true, Paint = Vein("#f0c23c", 115), Color = "#f0c23c", Hard = 2.6f, Roughness = .45f, Metal = .5f };
    public static readonly Block Crystal = new("Crystal") { Mixed = true, Paint = (u, v) => { var (inside, own) = Stones(u, v, 4, 117); return Lit(Mix("#2aa5d8", "#b6f2ff", own * .5f + inside * .7f), .6f + inside * .7f); }, Color = "#5fd6ff", Glow = 2.5f, Hard = 1.4f, Roughness = .2f, Stuff = Stuff.Glass };
    public static readonly Block Lamp = new("Lamp") { Paint = (u, v) => { float e = MathF.Min(MathF.Min(u, 1 - u), MathF.Min(v, 1 - v)); return e < .1f || MathF.Abs(u - .5f) < .035f || MathF.Abs(v - .5f) < .035f ? Lit("#4b3a28", .8f + e) : Mix("#ffb657", "#fff0c4", Rough(u, v, 4, 119)); }, Color = "#ffbe70", Glow = 5, Hard = .6f, Stuff = Stuff.Glass };
    public static readonly Block Torch = new("Torch") { Form = BlockForm.Plant, Paint = (u, v) => { float x = MathF.Abs(u - .5f); return v > .44f && x < .045f ? Lit("#7a5733", .8f + Spots(u, v, 16, 121) * .4f) : v is > .28f and < .47f && x < .075f * Maths.Smooth(.26f, .4f, v) + .01f ? Mix("#ff8a2a", "#fff2b8", 1 - x * 14) : new Color(0, 0, 0, 0); }, Color = "#ffa850", Glow = 6, Hard = .1f, Stuff = Stuff.Wood };
    public static readonly Block TallGrass = new("Tall grass") { Form = BlockForm.Plant, Paint = (u, v) => { float best = 0; for (int i = 0; i < 13; ++i) { float a = (i + .5f) / 13, top = .12f + Spots(a, .3f, 16, 123) * .5f, lean = (Spots(a, .7f, 16, 125) - .5f) * .3f, t = (1 - v) / (1 - top); if (t < 1 && MathF.Abs(u - a - lean * t * t) < .022f * (1.15f - t)) best = MathF.Max(best, .55f + t * .6f); } return best > 0 ? Lit("#6d9a38", best) : new Color(.3f, .45f, .15f, 0); }, Color = "#6d9a38", Hard = .05f, Stuff = Stuff.Grass };
    static Func<float, float, Color> Bloom(Color petals) => (u, v) =>
    {
        float r = new Vector2(u - .5f, v - .3f).Length(), a = MathF.Atan2(v - .3f, u - .5f); if (r < .05f) return "#f4c93a"; if (r < .12f + .05f * MathF.Abs(MathF.Sin(a * 2.5f))) return Lit(petals, .75f + r * 2.4f);
        return v > .3f && MathF.Abs(u - .5f) < .018f || v > .62f && MathF.Abs(MathF.Abs(u - .5f) - (v - .62f) * .35f - .02f) < .028f * (1.05f - v) * 3 ? "#558033" : new Color(.35f, .5f, .2f, 0);
    };
    public static readonly Block Poppy = new("Poppy") { Form = BlockForm.Plant, Paint = Bloom("#d8402c"), Color = "#d8402c", Hard = .05f, Stuff = Stuff.Grass };
    public static readonly Block Bluebell = new("Bluebell") { Form = BlockForm.Plant, Paint = Bloom("#5a6fd8"), Color = "#5a6fd8", Hard = .05f, Stuff = Stuff.Grass };
    public static readonly Block Water = new("Water") { Form = BlockForm.Water, Color = "#2f6f86", Hard = 0, Stuff = Stuff.Water };
    /// <summary>The bottom of the world. Never breaks.</summary>
    public static readonly Block Bedrock = new("Bedrock") { Mixed = true, Paint = (u, v) => Lit(Rocky(u, v), .42f), Color = "#3a3a3c", Hard = 0 };
    /// <summary>All of the usual ones.</summary>
    public static IReadOnlyList<Block> Usual { get; } = [Dirt, Grass, Stone, Cobble, Gravel, Sand, Sandstone, Snow, Ice, Trunk, Planks, Brick, Leaves, Needles, Glass, Coal, Iron, Gold, Crystal, Lamp, Torch, TallGrass, Poppy, Bluebell, Water, Bedrock];

    // ---- all pictures in one, 16 by 16 of them, and a second one with their relief
    internal const int Side = 64, Across = 16;
    internal static unsafe (Texture look, Texture relief) Atlas(IReadOnlyList<Block> kinds)
    {
        const int wide = Side * Across; var look = new uint[wide * wide]; var relief = new uint[wide * wide]; var jobs = new List<(int tile, string? file, Func<float, float, Color>? paint, float glow)>();
        int Tile(string? file, Func<float, float, Color>? paint, float glow) { int at = jobs.FindIndex(j => j.file == file && j.paint == paint && j.glow == glow); if (at < 0) { at = jobs.Count; if (at == Across * Across) throw new InvalidOperationException("Too many different pictures on blocks, 256 fit"); jobs.Add((at, file, paint, glow)); } return at; }
        foreach (var b in kinds)
        {
            if (b.Material != null || b.Form == BlockForm.Water) continue; var plain = b.Color; Func<float, float, Color>? all = b.Paint ?? (b.Picture == null ? (_, _) => plain : null);
            b.tiles[0] = (byte)Tile(b.Picture, all, b.Glow); b.tiles[1] = b.Top != null || b.PaintTop != null ? (byte)Tile(b.Top, b.PaintTop, b.Glow) : b.tiles[0]; b.tiles[2] = b.Bottom != null || b.PaintBottom != null ? (byte)Tile(b.Bottom, b.PaintBottom, b.Glow) : b.tiles[0];
        }
        // Files are read one after the other, everything else at once
        var files = new Dictionary<string, (uint[] pixels, int w, int h)>();
        foreach (var f in jobs.Select(j => j.file).OfType<string>().Distinct()) { int w = 0, h = 0; var p = Assets.Find(f) is { } full ? Native.ara_image_read(full, &w, &h) : null; if (p == null) { Log.Error($"Cannot read image {f}"); continue; } files[f] = (new Span<uint>(p, w * h).ToArray(), w, h); }
        Parallel.ForEach(jobs, j =>
        {
            int left = j.tile % Across * Side, top = j.tile / Across * Side; var high = new float[Side * Side]; (uint[] pixels, int w, int h) from = default; if (j.file != null) files.TryGetValue(j.file, out from);
            for (int y = 0; y < Side; ++y) for (int x = 0; x < Side; ++x)
            {
                uint c = from.pixels != null ? from.pixels[y * from.h / Side * from.w + x * from.w / Side] : j.paint?.Invoke((x + .5f) / Side, (y + .5f) / Side).Bytes ?? 0xffff00ff;
                look[(top + y) * wide + left + x] = c; high[y * Side + x] = ((c & 255) * .3f + (c >> 8 & 255) * .59f + (c >> 16 & 255) * .11f) / 255;
            }
            float H(int x, int y) => high[(y & Side - 1) * Side + (x & Side - 1)];
            for (int y = 0; y < Side; ++y) for (int x = 0; x < Side; ++x)
            {
                float a = (H(x - 1, y) - H(x + 1, y)) * 1.1f, b = (H(x, y + 1) - H(x, y - 1)) * 1.1f, low = H(x, y) - (H(x - 3, y) + H(x + 3, y) + H(x, y - 3) + H(x, y + 3)) / 4;
                static uint Byte(float v) => (uint)(Maths.Clamp01(v) * 255 + .5f); relief[(top + y) * wide + left + x] = Byte(a * .5f + .5f) | Byte(b * .5f + .5f) << 8 | Byte(.9f + low * 2) << 16 | Byte(j.glow / 16) << 24;
            }
        });
        return (Texture.Create(wide, wide, look, true, true, false, true), Texture.Create(wide, wide, relief, false));
    }
}
