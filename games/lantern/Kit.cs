/// <summary>The tiles of the game. Art/tiles.py paints them and says where each kind begins.</summary>
static class Kit
{
    static int[] Set(int first) => [.. Enumerable.Range(first, 47 * 16)];
    static int[] Few(int first, int count) => [.. Enumerable.Range(first, count)];
    static IEnumerable<TileKind> Slopes(string name, string keys, int first)
    {
        Solid[] solid = [Solid.Up, Solid.Down, Solid.UpLow, Solid.UpHigh, Solid.DownHigh, Solid.DownLow];
        for (int i = 0; i < 6; ++i) yield return new() { Name = $"{name} {solid[i]}", Key = keys[i].ToString(), Tiles = [first + i, first + 47 + i, first + 94 + i, first + 141 + i], Solid = solid[i] };
    }
    static string[] Names(string name) => [.. new[] { Solid.Up, Solid.Down, Solid.UpLow, Solid.UpHigh, Solid.DownHigh, Solid.DownLow }.Select(s => $"{name} {s}")];
    public static readonly Tileset Ground = new()
    {
        Image = "ground.png", Kinds =
        [
            new() { Name = "earth", Key = "#", Weave = Weave.Blob, Tiles = Set(0), Solid = Solid.Full, Joins = [.. Names("earth"), "stone", "hall"], Above = Few(3384, 6), AboveChance = .8f, Below = Few(3478, 6), BelowChance = .45f },
            .. Slopes("earth", "/\\abcd", 752),
            new() { Name = "stone", Key = "S", Weave = Weave.Blob, Tiles = Set(940), Solid = Solid.Full, Joins = [.. Names("stone"), "earth", "hall"], Above = Few(3431, 6), AboveChance = .35f, Below = Few(3525, 6), BelowChance = .35f },
            .. Slopes("stone", "<>efgh", 1692),
            new() { Name = "hall", Key = "H", Weave = Weave.Blob, Tiles = Set(1880), Solid = Solid.Full, Joins = ["stone", "earth"], Below = Few(3525, 6), BelowChance = .12f },
            new() { Name = "wall", Key = "%", Weave = Weave.Blob, Tiles = Set(2632) },
            new() { Name = "planks", Key = "=", Solid = Solid.Ledge, Tiles = [3573], Rules = [new() { Around = "???.?.???", Tiles = [3575] }, new() { Around = "???.?????", Tiles = [3572] }, new() { Around = "?????.???", Tiles = [3574] }] },
            new() { Name = "thorns", Key = "^", Tiles = Few(3619, 3) },
        ]
    };
}
