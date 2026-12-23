// The map: where the ore, the rocks and the dunes are. Plain integers, so every game has the same land.
using System;

public static class MapGen
{
    const int N = Factory.N, Mid = N / 2;
    static int Hash(int x, int z, int seed) { unchecked { uint h = (uint)(x * 374761393 + z * 668265263 + seed * 1442695041); h = (h ^ (h >> 13)) * 1274126177u; return (int)((h ^ (h >> 16)) & 1023); } }

    /// <summary>Ore fields as (x, z, radius) in cells from the middle.</summary>
    public static readonly (Item Ore, int X, int Z, int R)[] Fields =
    [
        (Item.IronOre, -11, 1, 6), (Item.CopperOre, 10, 13, 5), (Item.Ice, -26, 27, 6),
        (Item.IronOre, -5, -24, 7), (Item.CopperOre, 30, -10, 6), (Item.IronOre, 33, 32, 7), (Item.Ice, 35, -36, 6),
    ];

    /// <summary>Rock outcrops and dune ridges as (x, z, half width, half depth) from the middle. 1 is rock, 2 dune.</summary>
    public static readonly (int Kind, int X, int Z, int W, int D)[] Obstacles =
    [
        (1, 16, -3, 2, 3), (1, -18, 14, 4, 2), (2, -30, -8, 3, 12), (2, -12, 33, 9, 3), (1, 27, 16, 3, 4), (1, -20, -34, 5, 4),
        (2, 20, -28, 9, 3), (1, -44, 6, 6, 5), (2, 52, 6, 4, 14), (1, 2, -46, 8, 4), (2, -40, -42, 9, 4), (1, -8, 47, 6, 5),
    ];

    public static void Make(Factory f)
    {
        foreach (var (ore, cx, cz, r) in Fields)
            for (int z = -r - 1; z <= r + 1; ++z)
                for (int x = -r - 1; x <= r + 1; ++x)
                {
                    int limit = r * r + (Hash(cx + x, cz + z, 1) % (r * 2 + 1)) - r;
                    int gx = Mid + cx + x, gz = Mid + cz + z;
                    if (x * x + z * z <= limit && Factory.Inside(gx, gz)) f.Ore[Factory.Index(gx, gz)] = ore;
                }
        foreach (var (_, cx, cz, w, d) in Obstacles)
            for (int z = -d; z <= d; ++z)
                for (int x = -w; x <= w; ++x)
                {
                    int inside = x * x * d * d + z * z * w * w, max = w * w * d * d;
                    int gx = Mid + cx + x, gz = Mid + cz + z;
                    if (inside <= max + max * (Hash(gx, gz, 2) % 100 - 50) / 160 && Factory.Inside(gx, gz))
                    {
                        int c = Factory.Index(gx, gz);
                        if (f.Ore[c] == Item.None) f.Blocked[c] = true;
                    }
                }
        f.Set(Kind.Lander, Mid - 1, Mid - 1, 0, 0);
    }

    /// <summary>A new factory on the standard land.</summary>
    public static Factory New(bool calm = false) { var f = new Factory { Calm = calm }; Make(f); return f; }
}
