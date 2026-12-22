using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
namespace Ara;

/// <summary>An object from a map that Tiled made: a point or an area with a name, a class and properties.</summary>
public sealed class MapThing
{
    public string Name { get; init; } = "";
    /// <summary>Its class, called type in older files.</summary>
    public string Kind { get; init; } = "";
    /// <summary>The point, or the middle of the lower edge of an area or a picture.</summary>
    public Vector2 At { get; init; }
    public Vector2 Size { get; init; }
    /// <summary>In degrees, to the left.</summary>
    public float Turn { get; init; }
    /// <summary>Corners of a polygon or a line in the world.</summary>
    public Vector2[] Points { get; init; } = [];
    public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();
    /// <summary>A property as text, "" when it is not there.</summary>
    public string this[string name] => Values.TryGetValue(name, out var v) ? v : "";
    public float Number(string name, float other = 0) => float.TryParse(this[name], System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : other;
}

/// <summary>Reads maps from the editor Tiled: .tmj with .tsj, .tsx or built-in tilesets.</summary>
static class Tiled
{
    sealed class Set { public int first, count; public Tileset tiles = null!; public Dictionary<int, Solid> solid = []; public Dictionary<int, (int[] tiles, float fps)> moving = []; public HashSet<int> clear = []; }
    static string Text(JsonElement e, string name, string other = "") => e.TryGetProperty(name, out var v) ? v.ToString() : other;
    static float Number(JsonElement e, string name, float other = 0) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : other;
    static IEnumerable<JsonElement> List(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
    static Dictionary<string, string> Values(JsonElement e) { var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var p in List(e, "properties")) d[Text(p, "name")] = Text(p, "value"); return d; }

    /// <summary>Several tilesets become several maps below the first one.</summary>
    public static void Read(Tilemap map, string path, Action<MapThing>? thing)
    {
        var full = Assets.Find(path) ?? throw new FileNotFoundException(path); var root = JsonDocument.Parse(File.ReadAllText(full)).RootElement; var folder = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
        float tw = Number(root, "tilewidth"), th = Number(root, "tileheight"), ppm = Values(root).TryGetValue("pixels", out var own) ? float.Parse(own, System.Globalization.CultureInfo.InvariantCulture) : Flat.PixelsPerMetre; int w = (int)Number(root, "width"), h = (int)Number(root, "height");
        var shape = Text(root, "orientation") switch { "isometric" => TileShape.Isometric, "hexagonal" => Text(root, "staggeraxis") == "x" ? TileShape.HexagonalColumns : TileShape.Hexagonal, "staggered" => throw new InvalidDataException("staggered maps are not supported, make it isometric"), _ => TileShape.Square };
        float side = Number(root, "hexsidelength"); var cell = shape switch { TileShape.Hexagonal => new(tw, (th + side) / 1.5f), TileShape.HexagonalColumns => new((tw + side) / 1.5f, th), _ => new Vector2(tw, th) } / ppm; bool even = Text(root, "staggerindex") == "even";
        var sets = List(root, "tilesets").Select(t => ReadSet(t, folder, ppm)).OfType<Set>().OrderBy(s => s.first).ToArray(); var maps = new Tilemap[Math.Max(1, sets.Length)];
        for (int i = 0; i < maps.Length; ++i)
        {
            maps[i] = i == 0 ? map : map.Node.Spawn(Path.GetFileNameWithoutExtension(sets[i].tiles.Image)).Add<Tilemap>();
            maps[i].Layers.Clear(); maps[i].Names.Clear(); maps[i].Tiles = i < sets.Length ? sets[i].tiles : null; maps[i].Shape = shape; maps[i].Cell = cell;
        }
        // Tiled counts rows downwards from the top.
        int Lift(int n, bool rows) { int up = h - 1 - n; return shape == TileShape.Hexagonal && rows && (h - 1 & 1) != (even ? 1 : 0) ? up + 1 : up; }
        (int, int) Place(int c, int r) => shape == TileShape.Isometric ? (h - 1 - r, w - 1 - c) : (shape == TileShape.HexagonalColumns && even ? c + 1 : c, Lift(r, true));
        Vector2 At(float x, float y)
        {
            var home = new Vector2(map.Position.X, map.Position.Y); if (shape == TileShape.Isometric) { float c = x / th, r = y / th; return home + new Vector2(((h - 1 - r) - (w - 1 - c)) * cell.X / 2, (h - r + w - c) * cell.Y / 2); }
            return home + new Vector2(x, (shape == TileShape.Hexagonal ? h * (th + side) / 2 + (th - side) / 2 : h * th) - y) / ppm;
        }
        int order = 0; bool main = false;
        void Layers(JsonElement parent, bool shown, Vector2 far)
        {
            foreach (var l in List(parent, "layers"))
            {
                bool visible = shown && (!l.TryGetProperty("visible", out var v) || v.GetBoolean()); var values = Values(l); var name = Text(l, "name"); var distance = new Vector2(1 - (1 - far.X) * Number(l, "parallaxx", 1), 0); ++order;
                switch (Text(l, "type"))
                {
                    case "group": Layers(l, visible, distance); break;
                    case "objectgroup": if (visible) foreach (var o in List(l, "objects")) thing?.Invoke(Thing(o, At, ppm)); break;
                    case "imagelayer":
                    {
                        if (!visible || Text(l, "image") == "") break; var sprite = map.Node.Spawn(name).Add<Sprite>(s => { s.Sheet = Sheet.Load(Join(folder, Text(l, "image"))); s.Pivot = new(0, 1); s.Depth = main ? Depth.Front : Depth.Far; s.Order = order; });
                        var at = At(Number(l, "offsetx"), Number(l, "offsety")); sprite.Position = new(at, 0); if (distance.X != 0) sprite.Node.Add<Parallax>(p => { p.Distance = distance.X; p.Repeat = Text(l, "repeatx") == "True"; }); break;
                    }
                    case "tilelayer":
                    {
                        bool all = values.TryGetValue("solid", out var so) ? so == "True" : name.Contains("collision", StringComparison.OrdinalIgnoreCase) || name.Contains("solid", StringComparison.OrdinalIgnoreCase); var made = new TileLayer?[maps.Length]; bool holds = all;
                        void Put(int c, int r, uint gid)
                        {
                            if (gid == 0) return; bool fx = (gid & 0x80000000) != 0, fy = (gid & 0x40000000) != 0, swap = (gid & 0x20000000) != 0; int id = (int)(gid & 0x0fffffff), n = Array.FindLastIndex(sets, s => s.first <= id); if (n < 0) return; var set = sets[n]; id -= set.first;
                            var solid = set.solid.TryGetValue(id, out var own) ? own : all ? Solid.Full : Solid.None; if (fx) solid = solid switch { Solid.Up => Solid.Down, Solid.Down => Solid.Up, Solid.UpLow => Solid.DownLow, Solid.DownLow => Solid.UpLow, Solid.UpHigh => Solid.DownHigh, Solid.DownHigh => Solid.UpHigh, _ => solid }; holds |= solid != Solid.None;
                            var kind = set.tiles.Single(id, solid); if (set.moving.TryGetValue(id, out var m)) (kind.Tiles, kind.Fps) = m; kind.Clear = set.clear.Contains(id); var layer = made[n] ??= new() { Name = name };
                            // Tiled mirrors after it has swapped the axes, a cell before.
                            int turn = swap ? (fy ? 1 : 0) | (fx ? 2 : 0) | 4 : (fx ? 1 : 0) | (fy ? 2 : 0); var (x, y) = Place(c, r); layer[x, y] = maps[n].Number(kind.Name) | turn << 16;
                        }
                        void Fill(JsonElement from, int x0, int y0, int width) { int i = 0; foreach (uint g in Data(from, Text(l, "encoding"), Text(l, "compression"))) { Put(x0 + i % width, y0 + i / width, g); ++i; } }
                        if (l.TryGetProperty("chunks", out var chunks)) foreach (var c in chunks.EnumerateArray()) Fill(c, (int)Number(c, "x"), (int)Number(c, "y"), (int)Number(c, "width")); else Fill(l, 0, 0, Math.Max(1, (int)Number(l, "width")));
                        var depth = values.TryGetValue("depth", out var d) && Enum.TryParse<Depth>(d, true, out var wanted) ? wanted : distance.X > 0 ? Depth.Back : holds ? Depth.Main : main ? Depth.Front : Depth.Behind; main |= holds;
                        for (int n = 0; n < maps.Length; ++n) if (made[n] is { } layer)
                        {
                            (layer.Depth, layer.Order, layer.Solid, layer.Shown, layer.Distance) = (depth, order, holds, visible, distance.X); var tint = l.TryGetProperty("tintcolor", out var tc) ? Color.Parse(tc.GetString()!.Length == 9 ? "#" + tc.GetString()![3..] : tc.GetString()!) : Color.White;
                            layer.Tint = tint.Fade(Number(l, "opacity", 1)); maps[n].Layers.Add(layer);
                        }
                        break;
                    }
                }
            }
        }
        Layers(root, true, default); foreach (var m in maps) m.Fresh();
    }
    static string Join(string folder, string file) { var parts = new List<string>(); foreach (var p in (folder + "/" + file.Replace('\\', '/')).Split('/')) if (p == ".." && parts.Count > 0) parts.RemoveAt(parts.Count - 1); else if (p is not ("" or ".")) parts.Add(p); return string.Join('/', parts); }
    static MapThing Thing(JsonElement o, Func<float, float, Vector2> at, float ppm)
    {
        float x = Number(o, "x"), y = Number(o, "y"), w = Number(o, "width"), h = Number(o, "height"); bool picture = o.TryGetProperty("gid", out _); JsonElement p = default; bool many = o.TryGetProperty("polygon", out p) || o.TryGetProperty("polyline", out p);
        return new()
        {
            Name = Text(o, "name"), Kind = Text(o, "class", Text(o, "type")), At = at(x + w / 2, picture ? y : y + h), Size = new Vector2(w, h) / ppm, Turn = -Number(o, "rotation"), Values = Values(o), Points = many ? [.. p.EnumerateArray().Select(q => at(x + Number(q, "x"), y + Number(q, "y")))] : []
        };
    }
    static IEnumerable<uint> Data(JsonElement from, string encoding, string compression)
    {
        var data = from.GetProperty("data"); if (data.ValueKind == JsonValueKind.Array) { foreach (var v in data.EnumerateArray()) yield return v.GetUInt32(); yield break; }
        var raw = Convert.FromBase64String(data.GetString()!.Trim()); if (compression != "")
        {
            using Stream z = compression switch { "zlib" => new ZLibStream(new MemoryStream(raw), CompressionMode.Decompress), "gzip" => new GZipStream(new MemoryStream(raw), CompressionMode.Decompress), _ => throw new InvalidDataException($"cannot read layers packed with {compression}, choose zlib in the map's properties") };
            var o = new MemoryStream(); z.CopyTo(o); raw = o.ToArray();
        }
        for (int i = 0; i + 3 < raw.Length; i += 4) yield return BitConverter.ToUInt32(raw, i);
    }

    // ---- tilesets
    static Set? ReadSet(JsonElement t, string folder, float ppm)
    {
        int first = (int)Number(t, "firstgid"); if (Text(t, "source") is { Length: > 0 } source)
        {
            var path = Join(folder, source); if (Assets.Find(path) is not { } full) return null; folder = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
            if (path.EndsWith(".tsx") || path.EndsWith(".xml")) return ReadXml(XDocument.Load(full).Root!, first, folder, ppm); t = JsonDocument.Parse(File.ReadAllText(full)).RootElement;
        }
        var s = Make(first, folder, Text(t, "image"), (int)Number(t, "tilewidth"), (int)Number(t, "tileheight"), (int)Number(t, "margin"), (int)Number(t, "spacing"), ppm, Text(t, "name")); if (s == null) return null;
        foreach (var tile in List(t, "tiles"))
        {
            int id = (int)Number(tile, "id"); if (List(tile, "animation").Select(a => ((int)Number(a, "tileid"), Number(a, "duration"))).ToArray() is { Length: > 0 } frames) s.moving[id] = ([.. frames.Select(f => f.Item1)], 1000 / MathF.Max(1, frames.Average(f => f.Item2)));
            var shapes = tile.TryGetProperty("objectgroup", out var g) ? List(g, "objects").Select(o => (Number(o, "x"), Number(o, "y"), Number(o, "width"), Number(o, "height"), List(o, "polygon").Select(p => new Vector2(Number(p, "x"), Number(p, "y"))).ToArray())).ToArray() : [];
            Meaning(s, id, Text(tile, "class", Text(tile, "type")), Values(tile), shapes);
        }
        return s;
    }
    static Set? ReadXml(XElement t, int first, string folder, float ppm)
    {
        static float N(XElement e, string name) => e.Attribute(name) is { } a ? float.Parse(a.Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        var s = Make(first, folder, t.Element("image")?.Attribute("source")?.Value ?? "", (int)N(t, "tilewidth"), (int)N(t, "tileheight"), (int)N(t, "margin"), (int)N(t, "spacing"), ppm, t.Attribute("name")?.Value ?? ""); if (s == null) return null;
        foreach (var tile in t.Elements("tile"))
        {
            int id = (int)N(tile, "id"); if (tile.Element("animation")?.Elements("frame").ToArray() is { Length: > 0 } frames) s.moving[id] = ([.. frames.Select(f => (int)N(f, "tileid"))], 1000 / MathF.Max(1, frames.Average(f => N(f, "duration"))));
            var shapes = tile.Element("objectgroup")?.Elements("object").Select(o => (N(o, "x"), N(o, "y"), N(o, "width"), N(o, "height"), o.Element("polygon")?.Attribute("points")?.Value.Split(' ').Select(p => p.Split(',')).Select(p => new Vector2(float.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture))).ToArray() ?? [])).ToArray() ?? [];
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var p in tile.Element("properties")?.Elements("property") ?? []) values[p.Attribute("name")!.Value] = p.Attribute("value")?.Value is { } v ? v == "true" ? "True" : v : p.Value;
            Meaning(s, id, tile.Attribute("class")?.Value ?? tile.Attribute("type")?.Value ?? "", values, shapes);
        }
        return s;
    }
    static Set? Make(int first, string folder, string image, int w, int h, int margin, int gap, float ppm, string name)
    {
        if (image == "") { Log.Error($"The tileset {name} has an own image for every tile. Use one image with a grid"); return null; }
        return new() { first = first, tiles = new() { Image = Join(folder, image), Width = w, Height = h, Margin = margin, Gap = gap, PixelsPerMetre = ppm } };
    }
    /// <summary>What stops at a tile: its property or class "solid", "ledge", "up" and so on, or the shape drawn for it in Tiled's collision editor.</summary>
    static void Meaning(Set s, int id, string kind, Dictionary<string, string> values, (float x, float y, float w, float h, Vector2[] points)[] shapes)
    {
        if (values.TryGetValue("clear", out var c) && c == "True") s.clear.Add(id); var word = values.TryGetValue("solid", out var v) ? v : kind; float w = s.tiles.Width, h = s.tiles.Height;
        if (word is "True" or "true" || word.Equals("solid", StringComparison.OrdinalIgnoreCase)) { s.solid[id] = Solid.Full; return; } if (word != "" && Enum.TryParse<Solid>(word, true, out var named)) { s.solid[id] = named; return; }
        foreach (var o in shapes)
        {
            if (o.points.Length == 0) { s.solid[id] = o.h < h * .4f && o.y < h * .3f ? Solid.Ledge : o.y > h * .3f ? Solid.Half : Solid.Full; continue; }
            // Height of the upper side at the left and the right
            var p = o.points.Select(q => q + new Vector2(o.x, o.y)).ToArray(); float High(float x) => 1 - p.Where(q => MathF.Abs(q.X - x) < w * .1f).Select(q => q.Y).DefaultIfEmpty(h).Min() / h; float a = MathF.Round(High(0) * 2) / 2, b = MathF.Round(High(w) * 2) / 2;
            s.solid[id] = (a, b) switch { (0, 1) => Solid.Up, (1, 0) => Solid.Down, (0, .5f) => Solid.UpLow, (.5f, 1) => Solid.UpHigh, (1, .5f) => Solid.DownHigh, (.5f, 0) => Solid.DownLow, (.5f, .5f) => Solid.Half, _ => Solid.Full };
        }
    }
}
