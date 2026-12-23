using System.Text;
using System.Text.Json;
namespace Ara;

public enum TileShape { Square, Isometric, Hexagonal, HexagonalColumns }

/// <summary>What stops at a tile. The slopes are named by where they lead to when walking right, the low and high ones take two tiles.</summary>
public enum Solid
{
    None, Full,
    /// <summary>Holds only what lands on it from above.</summary>
    Ledge,
    Up, Down, UpLow, UpHigh, DownHigh, DownLow, Half
}

/// <summary>How a kind of tile picks its picture.</summary>
public enum Weave
{
    /// <summary>One of Tiles, by chance but always the same one in the same place. With Fps they are the frames of an animation.</summary>
    One,
    /// <summary>Three by three tiles from the corner at Tiles[0]: corners, edges and middle. Two by two tiles to the right of them are the inner corners. Quarters are put together, so thin walls work too.</summary>
    Nine,
    /// <summary>Sixteen tiles for which sides go on: above counts 1, right 2, below 4, left 8.</summary>
    Sides,
    /// <summary>The 47 tiles of a full blob set, in the usual order. With 4, 9 or 16 such sets one after the other every tile takes the one for its place, so that one large texture goes on across many tiles.</summary>
    Blob
}

/// <summary>A picture for certain neighbours. Around has nine signs for the tiles above, beside and below: # the same kind, . another, ? either.</summary>
public sealed class TileRule
{
    public string Around { get; set; } = "?????????";
    public int[] Tiles { get; set; } = [];
}

/// <summary>One kind of tile with a name, such as rock or planks. The map only stores where which kind is.</summary>
public sealed class TileKind
{
    public string Name { get; set; } = "";
    /// <summary>The sign for it in maps written as text.</summary>
    public string Key { get; set; } = "";
    public Weave Weave { get; set; }
    /// <summary>Numbers of tiles in the image, counted from the top left. See Weave.</summary>
    public int[] Tiles { get; set; } = [];
    /// <summary>More pictures for places with the same kind all around.</summary>
    public int[] Inner { get; set; } = [];
    /// <summary>How often one of them is used.</summary>
    [Range(0, 1)] public float InnerChance { get; set; } = .3f;
    /// <summary>Things that grow on top where the tile above is empty: grass, stones, snow.</summary>
    public int[] Above { get; set; } = [];
    [Range(0, 1)] public float AboveChance { get; set; } = .6f;
    /// <summary>The same for what hangs below.</summary>
    public int[] Below { get; set; } = [];
    [Range(0, 1)] public float BelowChance { get; set; } = .4f;
    /// <summary>Come before everything else.</summary>
    public List<TileRule> Rules { get; set; } = [];
    /// <summary>Other kinds that count as the same for the edges.</summary>
    public string[] Joins { get; set; } = [];
    public Solid Solid { get; set; }
    /// <summary>Frames per second when Tiles are an animation.</summary>
    public float Fps { get; set; }
    /// <summary>How much it shines itself, where the image called glow says so or as a whole.</summary>
    public float Glow { get; set; }
    /// <summary>Light passes through even if it is solid, as with glass or a fence.</summary>
    public bool Clear { get; set; }
}

/// <summary>The tiles that a map is made of: an image with a grid, and what the tiles in it mean. Write it in code or as a .tiles file beside the image.</summary>
public sealed class Tileset
{
    static readonly Dictionary<string, Tileset> cache = [];
    [Hide] public string? Source { get; internal set; }
    public string Image { get; set; } = "";
    /// <summary>Pixels of one tile.</summary>
    public int Width { get; set; } = 16;
    public int Height { get; set; } = 16;
    public int Margin { get; set; }
    public int Gap { get; set; }
    /// <summary>Pixels of the art per metre. A tile of that many pixels is a metre wide.</summary>
    public float PixelsPerMetre { get; set; } = Flat.PixelsPerMetre;
    public List<TileKind> Kinds { get; set; } = [];

    Sheet? sheet; string made = "";
    [Hide] public Sheet? Sheet { get { var key = $"{Image}|{Width}x{Height}+{Margin}+{Gap}@{PixelsPerMetre}"; if (key != made) { made = key; sheet = Image != "" ? Ara.Sheet.Tiles(Image, Width, Height, Margin, Gap, PixelsPerMetre) : null; } return sheet; } }
    public static Tileset? Load(string path)
    {
        if (cache.TryGetValue(path, out var known)) return known; if (Assets.Find(path) is not { } full) return null;
        var t = new Tileset { Source = path };
        try { Serial.Fill(t, JsonDocument.Parse(File.ReadAllText(full), new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }).RootElement); } catch (JsonException e) { Log.Error($"{path}: {e.Message}"); }
        // An image in the same folder can be given by its name alone.
        if (t.Image != "" && !Assets.Exists(t.Image) && Path.GetDirectoryName(path) is { Length: > 0 } folder) t.Image = folder.Replace('\\', '/') + "/" + t.Image;
        return cache[path] = t;
    }
    public void Save(string path) { Source = path; cache[path] = this; File.WriteAllText(Assets.Full(path), Serial.Text(this)); }
    public TileKind? Kind(string name) => Kinds.Find(k => k.Name == name);
    /// <summary>The kind that is just this one tile of the image. Made when it is not there yet.</summary>
    public TileKind Single(int tile, Solid solid = Solid.None)
    {
        var name = solid == Solid.None ? "Tile " + tile : $"Tile {tile} {solid}"; if (Kind(name) is { } k) return k; k = new() { Name = name, Tiles = [tile], Solid = solid }; Kinds.Add(k); return k;
    }
}

/// <summary>One sheet of a map: what lies where. The first row of the image is at the top, rows of the map count upwards.</summary>
public sealed class TileLayer
{
    internal const int Side = 32;
    internal sealed class Piece { public readonly int[] cells = new int[Side * Side]; public AraSprite[] quads = []; public int count; public readonly List<(int quad, int kind)> moving = []; public readonly List<(int first, float height)> rows = []; public bool stale = true; public int step; public Vector2 low, high; }
    public string Name { get; set; } = "Ground";
    public Depth Depth { get; set; } = Depth.Main;
    public int Order { get; set; }
    /// <summary>Its solid tiles stop things. Off for decoration.</summary>
    public bool Solid { get; set; } = true;
    public Color Tint { get; set; } = Color.White;
    [Range(0, 1)] public float Lit { get; set; } = 1;
    [Range(-1, 1)] public float Distance { get; set; }
    /// <summary>The tiles as text, one line per row: where it starts, and then how often which kind.</summary>
    public string[] Rows { get => Write(); set => Read(value); }
    [Hide] public bool Shown { get; set; } = true;
    internal readonly Dictionary<(int, int), Piece> pieces = [];

    /// <summary>The kind at a place as a number, 0 for nothing. The low 16 bits count from 1 through Tilemap.Names, above them 1 mirrors, 2 turns upside down and 4 swaps the axes.</summary>
    public int this[int x, int y]
    {
        get => pieces.TryGetValue((x >> 5, y >> 5), out var p) ? p.cells[(y & 31) * Side + (x & 31)] : 0;
        internal set
        {
            if (!pieces.TryGetValue((x >> 5, y >> 5), out var p)) { if (value == 0) return; pieces[(x >> 5, y >> 5)] = p = new(); }
            ref int c = ref p.cells[(y & 31) * Side + (x & 31)]; if (c == value) return; c = value; p.stale = true;
            // Edges depend on the neighbours.
            for (int j = -1; j <= 1; ++j) for (int i = -1; i <= 1; ++i) if (pieces.TryGetValue((x + i >> 5, y + j >> 5), out var n)) n.stale = true;
        }
    }
    /// <summary>Every place that is not empty.</summary>
    public IEnumerable<(int x, int y, int cell)> All() { foreach (var ((px, py), p) in pieces.OrderBy(p => p.Key.Item2).ThenBy(p => p.Key.Item1)) for (int i = 0; i < p.cells.Length; ++i) if (p.cells[i] != 0) yield return (px * Side + i % Side, py * Side + i / Side, p.cells[i]); }
    string[] Write()
    {
        var lines = new List<string>();
        foreach (var row in All().GroupBy(c => c.y).OrderByDescending(g => g.Key))
        {
            var line = new StringBuilder(); int next = int.MinValue, same = 0, last = 0; void End() { if (same > 0) line.Append(' ').Append(last).Append(same > 1 ? "x" + same : ""); same = 0; }
            foreach (var (x, _, cell) in row.OrderBy(c => c.x))
            {
                if (next == int.MinValue) line.Append(x).Append(',').Append(row.Key).Append(':'); else if (x != next) { End(); (last, same) = (0, x - next); End(); }
                if (cell != last || same == 0) { End(); last = cell; } ++same; next = x + 1;
            }
            End(); lines.Add(line.ToString());
        }
        return [.. lines];
    }
    void Read(string[] lines)
    {
        pieces.Clear();
        foreach (var line in lines)
        {
            var parts = line.Split([' ', ':'], StringSplitOptions.RemoveEmptyEntries); var at = parts[0].Split(','); int x = int.Parse(at[0]), y = int.Parse(at[1]);
            foreach (var part in parts.Skip(1)) { var run = part.Split('x'); int cell = int.Parse(run[0]), n = run.Length > 1 ? int.Parse(run[1]) : 1; for (; n > 0; --n) this[x++, y] = cell; }
        }
    }
}

/// <summary>A map of tiles: square, isometric or hexagonal, with layers, edges that fit themselves, moving tiles and solid ground without seams. Its node is the lower left corner of tile 0, 0.</summary>
[Menu("2D", "grid-3x3")]
public sealed class Tilemap : FlatPart
{
    internal static readonly List<Tilemap> maps = [];
    public Tileset? Tiles { get; set { field = value; kinds = null; Stale(); } }
    public TileShape Shape { get; set { field = value; Stale(); } }
    /// <summary>Metres from tile to tile. Zero takes it from the tiles, and half as high as wide for isometric ones.</summary>
    public Vector2 Cell { get; set { field = value; Stale(); } }
    /// <summary>Names of the kinds that the numbers in the layers mean, so a map still fits when its Tileset has changed.</summary>
    public List<string> Names { get; set { field = value; kinds = null; } } = [];
    public List<TileLayer> Layers { get; set; } = [new()];
    /// <summary>Lamps cast shadows of the solid tiles.</summary>
    public bool Shadows { get; set { field = value; Stale(); } } = true;
    /// <summary>Things stop at the solid tiles.</summary>
    public bool Collides { get; set; } = true;
    TileKind?[]? kinds; Node? ground; bool solidStale = true; (Vector2 low, Vector2 high)? span; bool spanKnown;
    public Tilemap() => Shape = TileShape.Square;

    internal void Fresh() => Stale();
    void Stale() { foreach (var l in Layers) foreach (var p in l.pieces.Values) p.stale = true; Moved(); }
    void Moved() { solidStale = true; spanKnown = false; Changed(); }
    public override void Start() { base.Start(); maps.Add(this); }
    public override void Stop() { base.Stop(); maps.Remove(this); }
    protected override void Apply() { if (solidStale && World.Playing) BuildSolid(); solidStale = false; }

    // ---- places
    Vector2 Each => Cell != default ? Cell : Tiles == null ? Vector2.One : new Vector2(Tiles.Width, Shape == TileShape.Isometric ? Tiles.Width / 2f : Tiles.Height) / Tiles.PixelsPerMetre;
    /// <summary>The middle of a tile in the world.</summary>
    public Vector2 Middle(int x, int y) => Local(x, y) + new Vector2(Position.X, Position.Y);
    Vector2 Local(int x, int y)
    {
        var e = Each; return Shape switch
        {
            TileShape.Isometric => new((x - y) * e.X / 2, (x + y + 1) * e.Y / 2), TileShape.Hexagonal => new((x + .5f + (y & 1) * .5f) * e.X, (y * .75f + .5f) * e.Y),
            TileShape.HexagonalColumns => new((x * .75f + .5f) * e.X, (y + .5f + (x & 1) * .5f) * e.Y), _ => new((x + .5f) * e.X, (y + .5f) * e.Y)
        };
    }
    /// <summary>The tile at a place in the world.</summary>
    public (int x, int y) Tile(Vector2 at)
    {
        at -= new Vector2(Position.X, Position.Y); var e = Each;
        if (Shape == TileShape.Square) return ((int)MathF.Floor(at.X / e.X), (int)MathF.Floor(at.Y / e.Y));
        if (Shape == TileShape.Isometric) { float a = at.X / e.X, b = at.Y / e.Y; return ((int)MathF.Floor(b + a), (int)MathF.Floor(b - a)); }
        // The nearest middle, which for hexagons is the right one
        int gx = (int)MathF.Round(at.X / (Shape == TileShape.Hexagonal ? e.X : e.X * .75f)), gy = (int)MathF.Round(at.Y / (Shape == TileShape.Hexagonal ? e.Y * .75f : e.Y)); var best = (gx, gy); float near = float.MaxValue; var round = new Vector2(1, e.X / e.Y);
        for (int j = -2; j <= 2; ++j) for (int i = -2; i <= 2; ++i) { float d = ((Local(gx + i, gy + j) - at) * round).LengthSquared(); if (d < near) { near = d; best = (gx + i, gy + j); } }
        return best;
    }
    /// <summary>The area that has tiles, in the world. Null while it is empty.</summary>
    public (Vector2 low, Vector2 high)? Area
    {
        get
        {
            if (!spanKnown)
            {
                spanKnown = true; span = null;
                foreach (var l in Layers) if (l.Distance == 0) foreach (var (x, y, _) in l.All()) { var m = Local(x, y); var h = Each / 2; span = span is { } s ? (Vector2.Min(s.low, m - h), Vector2.Max(s.high, m + h)) : (m - h, m + h); }
            }
            var o = new Vector2(Position.X, Position.Y); return span is { } a ? (a.low + o, a.high + o) : null;
        }
    }
    /// <summary>What all maps cover together.</summary>
    internal static (Vector2 low, Vector2 high)? Span { get { (Vector2 low, Vector2 high)? all = null; foreach (var m in maps) if (m.running && m.Area is { } a) all = all is { } b ? (Vector2.Min(a.low, b.low), Vector2.Max(a.high, b.high)) : a; return all; } }

    // ---- what is where
    public TileLayer Layer(string name) => Layers.Find(l => l.Name == name) ?? throw new ArgumentException($"The map has no layer called {name}");
    /// <summary>Add a layer, in front of or behind the others by its Depth.</summary>
    public TileLayer Layer(string name, Depth depth, bool solid = false) { var l = Layers.Find(l => l.Name == name); if (l == null) Layers.Add(l = new() { Name = name, Depth = depth, Solid = solid }); return l; }
    internal int Number(string kind)
    {
        int i = Names.IndexOf(kind); if (i >= 0) return i + 1; if (Tiles?.Kind(kind) == null) { Log.Error($"{Tiles?.Source ?? "The tiles"}: there is no kind called {kind}"); return 0; }
        Names.Add(kind); kinds = null; return Names.Count;
    }
    TileKind? Of(int cell) { cell &= 0xffff; if (cell == 0 || Tiles == null) return null; kinds ??= [null, .. Names.Select(Tiles.Kind)]; return cell < kinds.Length ? kinds[cell] : null; }
    /// <summary>Put a kind of tile somewhere. Null clears the place.</summary>
    public void Set(int x, int y, string? kind, TileLayer? layer = null) => Put(x, y, kind == null ? 0 : Number(kind), layer);
    public void Set(int x, int y, int width, int height, string? kind, TileLayer? layer = null) { int n = kind == null ? 0 : Number(kind); for (int j = 0; j < height; ++j) for (int i = 0; i < width; ++i) Put(x + i, y + j, n, layer); }
    internal void Put(int x, int y, int cell, TileLayer? layer = null) { layer ??= Layers[0]; if (layer[x, y] == cell) return; layer[x, y] = cell; Moved(); }
    /// <summary>The kind of tile at a place, or null.</summary>
    public TileKind? Get(int x, int y, TileLayer? layer = null) => Of((layer ?? Layers[0])[x, y]);
    public TileKind? Get(Vector2 at, TileLayer? layer = null) { var (x, y) = Tile(at); return Get(x, y, layer); }
    /// <summary>There is a full solid tile at a place.</summary>
    public bool IsSolid(Vector2 at) { var (x, y) = Tile(at); foreach (var l in Layers) if (l.Solid && Of(l[x, y]) is { Solid: Solid.Full }) return true; return false; }
    /// <summary>Middles of all tiles of a kind.</summary>
    public IEnumerable<Vector2> Find(string kind) { foreach (var l in Layers) foreach (var (x, y, c) in l.All()) if (Of(c)?.Name == kind) yield return Middle(x, y); }
    /// <summary>Write a map as text. Signs are the Key of the kinds, and what is no kind goes to thing with its place: the middle of the lower edge of that tile. The last line is row y.</summary>
    public Tilemap Write(string text, Action<char, Vector2>? thing = null, int x = 0, int y = 0, TileLayer? layer = null)
    {
        var lines = text.Replace("\r", "").Trim('\n').Split('\n'); var number = new Dictionary<char, int>(); var things = new List<(char, Vector2)>();
        foreach (var k in Tiles?.Kinds ?? []) if (k.Key.Length == 1) number[k.Key[0]] = Number(k.Name);
        for (int j = 0; j < lines.Length; ++j) for (int i = 0; i < lines[j].Length; ++i)
        {
            char c = lines[j][i]; int ty = y + lines.Length - 1 - j; if (number.TryGetValue(c, out int n)) Put(x + i, ty, n, layer); else if (c is not (' ' or '.')) things.Add((c, Middle(x + i, ty) - new Vector2(0, Each.Y / 2)));
        }
        if (thing != null) foreach (var (c, at) in things) thing(c, at); return this;
    }

    /// <summary>Take the tiles and layers of a map from Tiled, a .tmj file. Objects in it go to thing. Tiles are solid when they or their layer have a property called solid, or a shape in Tiled's collision editor.</summary>
    public void Load(string path, Action<MapThing>? thing = null)
    {
        try { Tiled.Read(this, path, thing); } catch (Exception e) when (e is IOException or JsonException or InvalidDataException or FormatException or KeyNotFoundException) { Log.Error($"{path}: {e.Message}"); }
    }

    // ---- pictures
    static int Hash(int x, int y, int k) { uint h = (uint)(x * 374761393 + y * 668265263 + k * 1440662683); h = (h ^ h >> 13) * 1274126177; return (int)((h ^ h >> 16) & 0xffffff); }
    static bool Chance(int x, int y, int k, float p) => Hash(x, y, k) < p * 0xffffff;
    static readonly int[] blob = [0, 1, 4, 5, 7, 16, 17, 20, 21, 23, 28, 29, 31, 64, 65, 68, 69, 71, 80, 81, 84, 85, 87, 92, 93, 95, 112, 113, 116, 117, 119, 124, 125, 127, 193, 197, 199, 209, 213, 215, 221, 223, 241, 245, 247, 253, 255];
    static readonly (int x, int y)[] ring = [(0, 1), (1, 1), (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1)];
    bool Same(TileLayer layer, TileKind kind, int x, int y) { int cell = layer[x, y]; if (cell == 0) return Beyond(layer, x, y); var other = Of(cell); return other == kind || other != null && Array.IndexOf(kind.Joins, other.Name) >= 0; }
    // Ground goes on past the edge of the map.
    int left, right, low, high;
    bool Beyond(TileLayer layer, int x, int y) => x < left || x > right || y < low || y > high;
    void Measure(TileLayer layer) { (left, right, low, high) = (int.MaxValue, int.MinValue, int.MaxValue, int.MinValue); foreach (var (x, y, _) in layer.All()) (left, right, low, high) = (Math.Min(left, x), Math.Max(right, x), Math.Min(low, y), Math.Max(high, y)); }

    void Build(TileLayer layer, (int x, int y) key, TileLayer.Piece p)
    {
        p.stale = false; p.count = 0; p.moving.Clear(); p.rows.Clear(); p.low = new(1e9f); p.high = new(-1e9f); var sheet = Tiles!.Sheet!; var image = sheet.Image; float k = 1 / Tiles.PixelsPerMetre; var e = Each; bool square = Shape == TileShape.Square;
        uint plain = 256 | (Sheet.Crisp(Tiles.PixelsPerMetre) ? 16u : 0); int columns = Math.Max(1, (image.Width - Tiles.Margin + Tiles.Gap) / (Tiles.Width + Tiles.Gap));
        void Add(int tile, Vector2 middle, int turn, TileKind kind, int part = -1, bool solid = false)
        {
            if (tile < 0 || tile >= sheet.Frames.Count) return; if (p.count == p.quads.Length) Array.Resize(ref p.quads, Math.Max(64, p.count * 2));
            var f = sheet.Frames[tile]; float u0 = f.X, v0 = f.Y, w = f.Width, h = f.Height; var half = new Vector2(w, h) * k / 2;
            if (part >= 0) { w /= 2; h /= 2; u0 += (part & 1) * w; v0 += (part >> 1) * h; half /= 2; middle += new Vector2((part & 1) * 2 - 1, 1 - (part >> 1) * 2) * half; }
            float ul = u0 / image.Width, ur = (u0 + w) / image.Width, vt = v0 / image.Height, vb = (v0 + h) / image.Height; if ((turn & 1) != 0) (ul, ur) = (ur, ul); if ((turn & 2) != 0) (vt, vb) = (vb, vt);
            p.quads[p.count++] = new() { uv = new(ul, vt, ur, vb), position = middle, right = (turn & 4) != 0 ? new(0, -half.X) : new(half.X, 0), up = (turn & 4) != 0 ? new(-half.Y, 0) : new(0, half.Y), repeat = Vector2.One, color = layer.Tint.Bytes, image = image.Id, normal = sheet.normals?.Id ?? 0, glowmap = sheet.glows?.Id ?? 0, glow = kind.Glow, lit = layer.Lit, flags = plain | (solid ? 64u : 0) };
            p.low = Vector2.Min(p.low, middle - half); p.high = Vector2.Max(p.high, middle + half);
        }
        // From the farthest row to the nearest, first what lies flat in it and then what stands: feet are in front of all the ground they touch, and behind a wall when they are above its middle.
        const int wide = TileLayer.Side; bool slanted = Shape == TileShape.Isometric, steps = Shape == TileShape.HexagonalColumns; int ox = key.x * wide, oy = key.y * wide;
        for (int line = slanted || steps ? wide * 2 - 2 + (steps ? 1 : 0) : wide - 1; line >= 0; --line) for (int stands = 0; stands < 2; ++stands)
        {
            int from = slanted ? Math.Max(0, line - wide + 1) : steps ? line & 1 : 0, last = slanted ? Math.Min(line, wide - 1) : wide - 1, by = steps ? 2 : 1; int began = p.count; int Row(int i) => slanted ? line - i : steps ? line >> 1 : line;
            for (int i = from; i <= last; i += by)
            {
                int row = Row(i), y = oy + row, x = ox + i, cell = p.cells[row * wide + i]; if (Of(cell) is not { } kind || kind.Solid != Solid.None != (stands == 1)) continue; var middle = Local(x, y); int turn = cell >> 16;
                if (!square) middle.Y += Tiles.Height * k / 2 - e.Y / 2; // tall tiles stand on their lower edge
                bool solid = Shadows && layer.Solid && layer.Distance == 0 && square && !kind.Clear && kind.Solid is not (Solid.None or Solid.Ledge); int around = 0; for (int n = 0; n < 8; ++n) if (Same(layer, kind, x + ring[n].x, y + ring[n].y)) around |= 1 << n;
                TileRule? rule = null; foreach (var r in kind.Rules) if (Fits(r.Around, around)) { rule = r; break; }
                if (rule != null) Add(rule.Tiles[Hash(x, y, 3) % rule.Tiles.Length], middle, turn, kind, -1, solid);
                else if (around == 255 && kind.Inner.Length > 0 && Chance(x, y, 1, kind.InnerChance)) Add(kind.Inner[Hash(x, y, 2) % kind.Inner.Length], middle, turn, kind, -1, solid);
                else if (kind.Tiles.Length == 0) continue;
                else if (kind.Weave == Weave.Sides) Add(kind.Tiles[Math.Min(kind.Tiles.Length - 1, (around & 1) | (around >> 2 & 1) << 1 | (around >> 4 & 1) << 2 | (around >> 6 & 1) << 3)], middle, turn, kind, -1, solid);
                else if (kind.Weave == Weave.Blob)
                {
                    int m = around; for (int n = 1; n < 8; n += 2) if ((m >> n - 1 & 1) == 0 || (m >> (n + 1) % 8 & 1) == 0) m &= ~(1 << n); // a corner only counts between two sides
                    int sets = kind.Tiles.Length / blob.Length, side = (int)MathF.Sqrt(sets), at = sets < 2 ? 0 : (x % side + side) % side + ((-y % side + side) % side) * side;
                    Add(kind.Tiles[Math.Min(kind.Tiles.Length - 1, at * blob.Length + Array.IndexOf(blob, m))], middle, turn, kind, -1, solid);
                }
                else if (kind.Weave == Weave.Nine)
                {
                    // Every quarter looks at its own two sides and the corner between them.
                    int Quarter(int part)
                    {
                        int sx = (part & 1) != 0 ? 1 : 0, sy = part >> 1; bool side = (around >> (sx != 0 ? 2 : 6) & 1) != 0, end = (around >> (sy != 0 ? 4 : 0) & 1) != 0, corner = (around >> (sy == 0 ? sx != 0 ? 1 : 7 : sx != 0 ? 3 : 5) & 1) != 0;
                        if (side && end && !corner) return kind.Tiles[0] + 3 + sx + sy * columns; return kind.Tiles[0] + (side ? 1 : sx * 2) + (end ? 1 : sy * 2) * columns;
                    }
                    int a = Quarter(0), b = Quarter(1), c = Quarter(2), d = Quarter(3); if (a == b && b == c && c == d) Add(a, middle, turn, kind, -1, solid); else { Add(a, middle, 0, kind, 0, solid); Add(b, middle, 0, kind, 1, solid); Add(c, middle, 0, kind, 2, solid); Add(d, middle, 0, kind, 3, solid); }
                }
                else if (kind.Fps > 0 && kind.Tiles.Length > 1) { p.moving.Add((p.count, cell & 0xffff)); Add(kind.Tiles[0], middle, turn, kind, -1, solid); }
                else Add(kind.Tiles[Hash(x, y, 4) % kind.Tiles.Length], middle, turn, kind, -1, solid);
                if (kind.Above.Length > 0 && !Beyond(layer, x, y + 1) && layer[x, y + 1] == 0 && Chance(x, y, 5, kind.AboveChance)) Add(kind.Above[Hash(x, y, 6) % kind.Above.Length], middle + new Vector2(0, e.Y), 0, kind);
                if (kind.Below.Length > 0 && !Beyond(layer, x, y - 1) && layer[x, y - 1] == 0 && Chance(x, y, 7, kind.BelowChance)) Add(kind.Below[Hash(x, y, 8) % kind.Below.Length], middle - new Vector2(0, e.Y), 0, kind);
            }
            if (p.count > began) p.rows.Add((began, Local(ox + from, oy + Row(from)).Y + (stands == 0 ? e.Y / 2 - .005f : 0)));
        }
    }
    static bool Fits(string rule, int around)
    {
        ReadOnlySpan<int> sign = [7, 0, 1, 6, -1, 2, 5, 4, 3]; int n = 0;
        foreach (char c in rule) { if (char.IsWhiteSpace(c)) continue; if (n >= 9) break; int bit = sign[n++]; if (bit < 0 || c == '?') continue; if (c == '#' != ((around >> bit & 1) != 0)) return false; }
        return true;
    }
    internal override Bounds? Box => Area is { } a ? new(new(a.low.X - Position.X, a.low.Y - Position.Y, 0), new(a.high.X - Position.X, a.high.Y - Position.Y, 0)) : new(default, Vector3.One);
    protected internal override void Show()
    {
        if (Tiles?.Sheet is not { } sheet) return; bool rows = ByHeight || Shape is not TileShape.Square;
        foreach (var layer in Layers)
        {
            if (!layer.Shown) continue; var shift = new Vector2(Position.X, Position.Y) + Shift + (Flat.Eye - new Vector2(Position.X, Position.Y)) * layer.Distance; bool measured = false; const float near = 6;
            foreach (var (key, p) in layer.pieces)
            {
                if (p.stale) { if (!measured) { Measure(layer); measured = true; } Build(layer, key, p); }
                if (p.count == 0) continue; Vector2 a = p.low + shift, b = p.high + shift; if (b.X < Flat.Corner.X - near || a.X > Flat.Corner.X + Flat.Size.X + near || a.Y > Flat.Corner.Y + near || b.Y < Flat.Corner.Y - Flat.Size.Y - near) continue;
                if (p.moving.Count > 0 && (int)(Flat.Clock * 60) is var step && step != p.step)
                {
                    p.step = step;
                    foreach (var (quad, number) in p.moving) if (Of(number) is { } kind) { var f = sheet.Frames[Math.Clamp(kind.Tiles[(int)(Flat.Clock * kind.Fps) % kind.Tiles.Length], 0, sheet.Frames.Count - 1)]; ref var q = ref p.quads[quad]; bool mx = q.uv.X > q.uv.Z, my = q.uv.Y > q.uv.W; float u0 = (float)f.X / sheet.Image.Width, u1 = (float)(f.X + f.Width) / sheet.Image.Width, v0 = (float)f.Y / sheet.Image.Height, v1 = (float)(f.Y + f.Height) / sheet.Image.Height; q.uv = new(mx ? u1 : u0, my ? v1 : v0, mx ? u0 : u1, my ? v0 : v1); }
                }
                int depth = (int)layer.Depth + layer.Order + (int)Depth + Order; if (!rows) { Flat.Put(p.quads, 0, p.count, shift, depth, 1e6f); continue; } // behind everything else there
                // Rows are sorted among the things that walk between them.
                for (int r = 0; r < p.rows.Count; ++r) { int first = p.rows[r].first, end = r + 1 < p.rows.Count ? p.rows[r + 1].first : p.count; Flat.Put(p.quads, first, end - first, shift, depth, p.rows[r].height + shift.Y); }
            }
        }
    }

    // ---- solid ground. Rows of tiles become one box, and equal rows below each other one higher box, so a floor has no seams that a foot or a crate could catch on.
    void BuildSolid()
    {
        ground?.Destroy(); ground = null; if (!Collides || Tiles == null) return; ground = Node.Spawn("Ground"); ground.Helper = true;
        List<Shape> full = [], ledges = []; var e = Each; const float deep = 2;
        foreach (var layer in Layers)
        {
            if (!layer.Solid || layer.Distance != 0) continue;
            if (Shape != TileShape.Square) { foreach (var (x, y, c) in layer.All()) if (Of(c) is { Solid: Solid.Full }) full.Add(Outline(Local(x, y), e, deep)); continue; }
            var open = new Dictionary<(int x, int n), (int y, int h)>(); var rows = new SortedDictionary<int, List<(int x, int cell)>>(); foreach (var (x, y, c) in layer.All()) { if (!rows.TryGetValue(y, out var row)) rows[y] = row = []; row.Add((x, c)); }
            void Close((int x, int n) k, (int y, int h) v) => full.Add(Ara.Shape.Box(new(k.n * e.X, v.h * e.Y, deep)).At(new((k.x + k.n / 2f) * e.X, (v.y + v.h / 2f) * e.Y, 0)));
            int last = int.MinValue; var slopes = new HashSet<(int, int)>();
            foreach (var (y, row) in rows)
            {
                row.Sort((a, b) => a.x.CompareTo(b.x)); var runs = new HashSet<(int x, int n)>(); int from = 0, count = 0, ledgeFrom = 0, ledge = 0;
                void EndLedge() { if (ledge > 0) ledges.Add(Ara.Shape.Box(new(ledge * e.X, .2f, deep)).At(new((ledgeFrom + ledge / 2f) * e.X, (y + 1) * e.Y - .1f, 0))); ledge = 0; }
                foreach (var (x, c) in row)
                {
                    var solid = Of(c)?.Solid ?? Solid.None;
                    if (solid == Solid.Full) { if (count > 0 && x == from + count) ++count; else { if (count > 0) runs.Add((from, count)); (from, count) = (x, 1); } }
                    else if (solid == Solid.Ledge) { if (ledge > 0 && x == ledgeFrom + ledge) ++ledge; else { EndLedge(); (ledgeFrom, ledge) = (x, 1); } }
                    else if (solid != Solid.None && slopes.Add((x, y))) full.Add(Slope(layer, x, y, solid, slopes, e, deep));
                }
                if (count > 0) runs.Add((from, count)); EndLedge();
                foreach (var (k, v) in open.ToArray()) if (y != last + 1 || !runs.Contains(k)) { Close(k, v); open.Remove(k); }
                foreach (var k in runs) open[k] = open.TryGetValue(k, out var v) ? (v.y, v.h + 1) : (y, 1); last = y;
            }
            foreach (var (k, v) in open) Close(k, v);
        }
        void Body(List<Shape> shapes, bool ledge) { if (shapes.Count == 0) return; var n = ground.Spawn(ledge ? "Ledges" : "Solid"); n.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = shapes; b.Ledge = ledge; b.Friction = .7f; b.Bounce = 0; }).Ready(); }
        Body(full, false); Body(ledges, true);
    }
    /// <summary>Height of a sloped tile at its left and right side, 0 to 1.</summary>
    internal static (float left, float right) Sides(Solid s) => s switch { Solid.Up => (0, 1), Solid.Down => (1, 0), Solid.UpLow => (0, .5f), Solid.UpHigh => (.5f, 1), Solid.DownHigh => (1, .5f), Solid.DownLow => (.5f, 0), Solid.Half => (.5f, .5f), Solid.Full => (1, 1), _ => (0, 0) };
    // A slope that goes on over several tiles is one shape.
    Shape Slope(TileLayer layer, int x, int y, Solid solid, HashSet<(int, int)> done, Vector2 e, float deep)
    {
        var (a, b) = Sides(solid); float start = y + a, end = y + b, lean = b - a; int n = 1, row = y;
        while (true)
        {
            bool found = false;
            for (int dy = -1; dy <= 1 && !found; ++dy) if (Of(layer[x + n, row + dy])?.Solid is { } next && next is not (Solid.None or Solid.Full or Solid.Ledge) && Sides(next) is var (c, d) && d - c == lean && MathF.Abs(row + dy + c - end) < .01f && done.Add((x + n, row + dy))) { row += dy; end = row + d; ++n; found = true; }
            if (!found) break;
        }
        // From the slope down to the lower edge of its first and last tile
        float lowLeft = lean < 0 ? MathF.Max(row, start - 1) : y, lowRight = lean > 0 ? MathF.Max(y, end - 1) : lean < 0 ? row : y; var points = new List<Vector3>();
        foreach (float z in new[] { -deep / 2, deep / 2 }) foreach (var p in new[] { new Vector2(x, start), new(x + n, end), new(x, MathF.Min(lowLeft, start - .02f)), new(x + n, MathF.Min(lowRight, end - .02f)) }) points.Add(new(p.X * e.X, p.Y * e.Y, z));
        return Ara.Shape.Hull([.. points]);
    }
    Vector2[] Ring => Shape switch
    {
        TileShape.Isometric => [new(0, .5f), new(.5f, 0), new(0, -.5f), new(-.5f, 0)], TileShape.Hexagonal => [new(0, .5f), new(.5f, .25f), new(.5f, -.25f), new(0, -.5f), new(-.5f, -.25f), new(-.5f, .25f)],
        TileShape.HexagonalColumns => [new(.5f, 0), new(.25f, -.5f), new(-.25f, -.5f), new(-.5f, 0), new(-.25f, .5f), new(.25f, .5f)], _ => [new(-.5f, .5f), new(.5f, .5f), new(.5f, -.5f), new(-.5f, -.5f)]
    };
    /// <summary>Corners of a tile in the world.</summary>
    internal Vector2[] Corners(int x, int y) { var m = Middle(x, y); var e = Each; return [.. Ring.Select(p => m + p * e)]; }
    Shape Outline(Vector2 m, Vector2 e, float deep) => Ara.Shape.Hull([.. Ring.SelectMany(p => new[] { new Vector3(m + p * e, -deep / 2), new Vector3(m + p * e, deep / 2) })]);
    /// <summary>Build changed ground now instead of at the end of the tick, when the next line already needs it.</summary>
    public void Settle() { if (solidStale && World.Playing) { BuildSolid(); solidStale = false; } }
}
