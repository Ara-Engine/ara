using System.Text.Json;
namespace Ara;

/// <summary>One picture of a Sheet: its place in the image and in the whole frame, in pixels from the top left, how long it shows and what happens then.</summary>
public readonly record struct Frame(int X, int Y, int Width, int Height, int Left = 0, int Top = 0, float Seconds = .1f, string? Event = null);

/// <summary>A named run of frames, such as "walk".</summary>
public sealed class Move
{
    public string Name { get; init; } = "";
    /// <summary>Numbers of the frames in the order they show.</summary>
    public int[] Frames { get; init; } = [];
    /// <summary>Starts over at its end. Otherwise it stays on its last frame.</summary>
    public bool Loop { get; init; } = true;
    /// <summary>Seconds per frame, 0 for the frames' own.</summary>
    public float Each { get; init; }
    /// <summary>Names of events by position in Frames.</summary>
    public Dictionary<int, string> Events { get; init; } = [];
}

/// <summary>An image cut into frames, with named moves: an .aseprite file as it is, or any image with a grid or a small .json beside it.</summary>
public sealed unsafe class Sheet
{
    static readonly Dictionary<string, Sheet> cache = [];
    public string? Source { get; private set; }
    /// <summary>Size of a whole frame in pixels.</summary>
    public int Width { get; private set; }
    public int Height { get; private set; }
    public Texture Image { get; private set; } = null!;
    public IReadOnlyList<Frame> Frames { get; private set; } = [];
    public IReadOnlyDictionary<string, Move> Moves { get; private set; } = new Dictionary<string, Move>();
    /// <summary>Named areas from Aseprite, in pixels of the frame: left, top, right, bottom.</summary>
    public IReadOnlyDictionary<string, Vector4> Areas { get; private set; } = new Dictionary<string, Vector4>();
    /// <summary>Pixels of the art per metre of the world. Up to 48 it counts as pixel art and stays sharp, above that it is painted art and is drawn smooth.</summary>
    public float PixelsPerMetre { get; set; }
    /// <summary>Pixels on the left, top, right and bottom that keep their size when the picture is stretched with Fill.Nine.</summary>
    public Vector4 Border { get; set; }
    /// <summary>The point of the picture that sits on its node, from 0,0 at the bottom left to 1,1 at the top right. Null leaves it to the sprite.</summary>
    public Vector2? Pivot { get; set; }
    /// <summary>Relief for the light, and what shines by itself. Images beside this one that end in _n and _e, layers called normal and glow, or made from the picture.</summary>
    internal Texture? normals, glows; internal bool carved; // the relief was made by hand
    /// <summary>The image in memory, one RGBA value per pixel.</summary>
    internal uint[] pixels = [];
    /// <summary>Middle of every slice in every frame, in pixels from the top left.</summary>
    internal readonly Dictionary<string, Vector2[]> spots = [];
    DateTime time; string full = "";
    Sheet() { }

    /// <summary>Load an .aseprite file, or an image. width and height cut an image into frames of that many pixels, from the left and then down.
    /// "hero.png@16x24" says the same in one text.</summary>
    public static Sheet? Load(string path, int width = 0, int height = 0, float pixels = 0)
    {
        if (width > 0) path += $"@{width}x{(height > 0 ? height : width)}"; if (pixels > 0) path += $"@{pixels}";
        if (cache.TryGetValue(path, out var known)) return known;
        var parts = path.Split('@'); if (Assets.Find(parts[0]) is not { } full) return null;
        try { var s = Read(parts, full); s.Source = path; return cache[path] = s; }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or FormatException or IndexOutOfRangeException) { Log.Error($"{path}: {e.Message}"); return null; }
    }
    /// <summary>Make a sheet from code. pixels holds one RGBA value per pixel, see Color.Bytes. width and height are those of one frame.</summary>
    public static Sheet Create(int imageWidth, int imageHeight, uint[] pixels, int width = 0, int height = 0)
    {
        var s = new Sheet { PixelsPerMetre = Flat.PixelsPerMetre }; s.Grid(imageWidth, imageHeight, width, height, 0, 0); s.Finish(imageWidth, imageHeight, pixels, null, null); return s;
    }
    /// <summary>The tiles of an image, for a Tileset.</summary>
    internal static Sheet? Tiles(string path, int width, int height, int margin, int gap, float pixels)
    {
        var key = $"{path}@{width}x{height}+{margin}+{gap}@{pixels}"; if (cache.TryGetValue(key, out var known)) return known; if (Assets.Find(path) is not { } full) return null;
        if (Pixels(full, out int w, out int h) is not { } image) { Log.Error($"Cannot read image {path}"); return null; } var s = new Sheet { Source = key, PixelsPerMetre = pixels }; s.Grid(w, h, width, height, margin, gap);
        s.Finish(w, h, image, Beside(full, "_n", w, h), Beside(full, "_e", w, h)); return cache[key] = s;
    }
    static uint[]? Beside(string full, string end, int w, int h) { var other = Path.ChangeExtension(full, null) + end + Path.GetExtension(full); return File.Exists(other) && Pixels(other, out int ow, out int oh) is { } o && ow == w && oh == h ? o : null; }
    internal static uint[]? Pixels(string full, out int w, out int h)
    {
        int x, y; var p = Native.ara_image_read(full, &x, &y); (w, h) = (x, y); return p == null ? null : new ReadOnlySpan<uint>(p, w * h).ToArray();
    }
    static Sheet Read(string[] parts, string full)
    {
        var s = new Sheet { PixelsPerMetre = Flat.PixelsPerMetre, full = full, time = File.GetLastWriteTimeUtc(full) }; int width = 0, height = 0;
        foreach (var p in parts.Skip(1)) if (p.Split('x') is [var a, var b]) (width, height) = (int.Parse(a), int.Parse(b)); else s.PixelsPerMetre = float.Parse(p, System.Globalization.CultureInfo.InvariantCulture);
        if (Path.GetExtension(full).ToLowerInvariant() is ".aseprite" or ".ase") { s.Read(new Aseprite(File.ReadAllBytes(full))); return s; }
        var note = Path.ChangeExtension(full, ".json"); JsonElement json = default;
        if (full.EndsWith(".json")) { json = JsonDocument.Parse(File.ReadAllText(full)).RootElement; full = Path.Combine(Path.GetDirectoryName(full)!, json.TryGetProperty("image", out var i) ? i.GetString()! : json.GetProperty("meta").GetProperty("image").GetString()!); }
        else if (File.Exists(note)) json = JsonDocument.Parse(File.ReadAllText(note), new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }).RootElement;
        var pixels = Pixels(full, out int w, out int h) ?? throw new InvalidDataException("cannot read this image");
        if (json.ValueKind == JsonValueKind.Object) s.Read(json, w, h, width, height); else s.Grid(w, h, width, height, 0, 0);
        s.Finish(w, h, pixels, Beside(full, "_n", w, h), Beside(full, "_e", w, h)); return s;
    }
    void Grid(int w, int h, int width, int height, int margin, int gap)
    {
        Width = width > 0 ? Math.Min(width, w) : w; Height = height > 0 ? Math.Min(height, h) : width > 0 ? Math.Min(width, h) : h; var list = new List<Frame>();
        for (int y = margin; y + Height <= h; y += Height + gap) for (int x = margin; x + Width <= w; x += Width + gap) list.Add(new(x, y, Width, Height));
        Frames = list;
    }

    // ---- the plain .json: { "size": [16, 24], "pixels": 16, "pivot": [.5, 0], "border": [4, 4, 4, 4], "moves": { "run": { "frames": [4, 5, 6, 7], "fps": 12, "loop": true, "events": { "step": [1, 3] } } } }
    // Aseprite's own export is read too.
    void Read(JsonElement j, int w, int h, int width, int height)
    {
        float[] Numbers(string name) => j.TryGetProperty(name, out var v) ? [.. v.EnumerateArray().Select(x => x.GetSingle())] : [];
        if (j.TryGetProperty("frames", out var frames) && j.TryGetProperty("meta", out var meta)) { Exported(frames, meta); return; }
        if (Numbers("size") is [var a, var b] && width == 0) (width, height) = ((int)a, (int)b);
        if (j.TryGetProperty("pixels", out var p)) PixelsPerMetre = p.GetSingle();
        if (Numbers("pivot") is [var px, var py]) Pivot = new(px, py); if (Numbers("border") is [var l, var t, var r, var o]) Border = new(l, t, r, o);
        Grid(w, h, width, height, j.TryGetProperty("margin", out var m) ? m.GetInt32() : 0, j.TryGetProperty("gap", out var g) ? g.GetInt32() : 0);
        var moves = new Dictionary<string, Move>();
        if (j.TryGetProperty("moves", out var list)) foreach (var e in list.EnumerateObject())
        {
            var v = e.Value; var events = new Dictionary<int, string>(); bool plain = v.ValueKind == JsonValueKind.Array;
            if (!plain && v.TryGetProperty("events", out var on)) foreach (var x in on.EnumerateObject()) foreach (var i in x.Value.ValueKind == JsonValueKind.Array ? x.Value.EnumerateArray().Select(n => n.GetInt32()) : [x.Value.GetInt32()]) events[i] = x.Name;
            var numbers = (plain ? v : v.GetProperty("frames")).EnumerateArray().Select(n => n.GetInt32()).ToArray();
            if (numbers.Any(n => n < 0 || n >= Frames.Count)) throw new InvalidDataException($"the move {e.Name} names a frame that is not there, the image has {Frames.Count}");
            moves[e.Name] = new() { Name = e.Name, Frames = numbers, Each = !plain && v.TryGetProperty("fps", out var f) ? 1 / f.GetSingle() : 0, Loop = plain || !v.TryGetProperty("loop", out var again) || again.GetBoolean(), Events = events };
        }
        Moves = moves;
    }
    void Exported(JsonElement frames, JsonElement meta)
    {
        var list = new List<Frame>();
        foreach (var f in frames.ValueKind == JsonValueKind.Array ? frames.EnumerateArray() : frames.EnumerateObject().Select(x => x.Value))
        {
            int I(string box, string name) => f.GetProperty(box).GetProperty(name).GetInt32();
            (Width, Height) = (I("sourceSize", "w"), I("sourceSize", "h")); list.Add(new(I("frame", "x"), I("frame", "y"), I("frame", "w"), I("frame", "h"), I("spriteSourceSize", "x"), I("spriteSourceSize", "y"), f.GetProperty("duration").GetInt32() / 1000f));
        }
        Frames = list; var tags = new List<Aseprite.Tag>();
        if (meta.TryGetProperty("frameTags", out var all)) foreach (var t in all.EnumerateArray())
            tags.Add(new(t.GetProperty("name").GetString()!, t.GetProperty("from").GetInt32(), t.GetProperty("to").GetInt32(), t.GetProperty("direction").GetString() switch { "reverse" => 1, "pingpong" => 2, "pingpong_reverse" => 3, _ => 0 }, t.TryGetProperty("repeat", out var n) ? int.Parse(n.GetString()!) : 0));
        Tags(tags, null);
    }
    void Tags(List<Aseprite.Tag> tags, List<string?>? notes)
    {
        var moves = new Dictionary<string, Move>();
        foreach (var t in tags)
        {
            var once = Enumerable.Range(t.From, t.To - t.From + 1).ToList(); if (t.Way is 1 or 3) once.Reverse();
            if (t.Way > 1 && once.Count > 2) once.AddRange(once.Skip(1).Take(once.Count - 2).Reverse().ToArray());
            var order = Enumerable.Repeat(once, Math.Max(1, t.Times)).SelectMany(x => x).ToArray(); var events = new Dictionary<int, string>();
            if (notes != null) for (int i = 0; i < order.Length; ++i) if (notes[order[i]] is { Length: > 0 } text) events[i] = text;
            moves[t.Name] = new() { Name = t.Name, Frames = order, Loop = t.Times == 0, Events = events };
        }
        Moves = moves;
    }

    // Frames of an animation are mostly air and often the same, so each one is cut to what is there and packed once.
    void Read(Aseprite a)
    {
        (Width, Height) = (a.Width, a.Height); const int gap = 2; int n = a.Color.Count;
        var boxes = new (int x, int y, int w, int h)[n]; var same = new int[n]; var place = new (int x, int y)[n]; long area = 0; int widest = 0; var seen = new Dictionary<int, List<int>>();
        for (int i = 0; i < n; ++i)
        {
            int x0 = Width, y0 = Height, x1 = -1, y1 = -1; var hash = new HashCode();
            for (int k = 0; k < Width * Height; ++k) { uint c = a.Color[i][k] >> 24 == 0 && (a.Glow.Count == 0 || a.Glow[i][k] >> 24 == 0) ? 0 : a.Color[i][k] | 1; hash.Add(a.Color[i][k]); if (c == 0) continue; int x = k % Width, y = k / Width; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            if (x1 < 0) (x0, y0, x1, y1) = (0, 0, 0, 0); boxes[i] = (x0, y0, x1 - x0 + 1, y1 - y0 + 1); same[i] = i; int key = hash.ToHashCode();
            if (seen.TryGetValue(key, out var others)) { foreach (int o in others) if (a.Color[o].AsSpan().SequenceEqual(a.Color[i]) && (a.Glow.Count == 0 || a.Glow[o].AsSpan().SequenceEqual(a.Glow[i])) && (a.Normal.Count == 0 || a.Normal[o].AsSpan().SequenceEqual(a.Normal[i]))) { same[i] = o; break; } } else seen[key] = others = [];
            others.Add(i); if (same[i] == i) { area += (boxes[i].w + gap) * (boxes[i].h + gap); widest = Math.Max(widest, boxes[i].w); }
        }
        int w = 16; while (w < widest + gap || w * w < area * 1.1) w *= 2; int px = 0, py = 0, row = 0;
        foreach (int i in Enumerable.Range(0, n).Where(i => same[i] == i).OrderByDescending(i => boxes[i].h)) { var b = boxes[i]; if (px + b.w + gap > w) { px = 0; py += row; row = 0; } place[i] = (px + gap / 2, py + gap / 2); px += b.w + gap; row = Math.Max(row, b.h + gap); }
        int h = 4; while (h < py + row) h += 4; var sheet = new uint[w * h]; uint[]? normal = a.Normal.Count > 0 ? new uint[w * h] : null, glow = a.Glow.Count > 0 ? new uint[w * h] : null;
        for (int i = 0; i < n; ++i)
        {
            if (same[i] != i) continue; var b = boxes[i];
            void Copy(uint[] from, uint[] to) { for (int y = 0; y < b.h; ++y) Array.Copy(from, (b.y + y) * Width + b.x, to, (place[i].y + y) * w + place[i].x, b.w); }
            Copy(a.Color[i], sheet); if (normal != null) Copy(a.Normal[i], normal); if (glow != null) Copy(a.Glow[i], glow);
        }
        Frames = [.. Enumerable.Range(0, n).Select(i => { var b = boxes[same[i]]; var p = place[same[i]]; return new Frame(p.x, p.y, b.w, b.h, b.x, b.y, a.Seconds[i], a.Notes[i]); })];
        Tags(a.Tags, a.Notes); var areas = new Dictionary<string, Vector4>();
        foreach (var s in a.Slices)
        {
            if (!spots.TryGetValue(s.Name, out var spot)) spots[s.Name] = spot = new Vector2[n]; Array.Fill(spot, new(s.X + s.W / 2f, s.Y + s.H / 2f), Math.Clamp(s.From, 0, n), n - Math.Clamp(s.From, 0, n)); if (s.From > 0) continue;
            areas[s.Name] = new(s.X, s.Y, s.X + s.W, s.Y + s.H); if (s.Middle is { } m) Border = m;
            if (s.Pivot is { } v) Pivot = new((s.X + v.X) / Width, 1 - (s.Y + v.Y) / Height);
        }
        Areas = areas; Finish(w, h, sheet, normal, glow);
    }

    void Finish(int w, int h, uint[] colour, uint[]? normal, uint[]? glow)
    {
        // Clear pixels take the colour of their neighbours, or smooth edges would show a dark line.
        for (int pass = 0; pass < 2; ++pass)
        {
            var before = (uint[])colour.Clone();
            for (int y = 0; y < h; ++y) for (int x = 0; x < w; ++x)
            {
                int k = y * w + x; if (before[k] != 0 && before[k] >> 24 != 0 || pass == 1 && (before[k] & 0xffffff) != 0) continue; uint r = 0, g = 0, b = 0, n = 0;
                for (int j = Math.Max(0, y - 1); j <= Math.Min(h - 1, y + 1); ++j) for (int i = Math.Max(0, x - 1); i <= Math.Min(w - 1, x + 1); ++i) { uint c = before[j * w + i]; if (c >> 24 == 0 && (pass == 0 || c == 0)) continue; r += c & 255; g += c >> 8 & 255; b += c >> 16 & 255; ++n; }
                colour[k] = n > 0 ? r / n | g / n << 8 | b / n << 16 : 0;
            }
        }
        pixels = colour; bool smooth = !Crisp(PixelsPerMetre); Image = Texture.Create(w, h, colour, true, smooth);
        carved = normal != null; normals = Texture.Create(w, h, normal ?? Relief(w, h), false, smooth); glows = glow != null ? Texture.Create(w, h, Lit(glow), true, smooth) : null;
    }
    internal static bool Crisp(float pixelsPerMetre) => pixelsPerMetre <= 48;
    static uint[] Lit(uint[] glow) { var o = new uint[glow.Length]; for (int i = 0; i < o.Length; ++i) { uint c = glow[i], a = c >> 24; o[i] = (c & 255) * a / 255 | (c >> 8 & 255) * a / 255 << 8 | (c >> 16 & 255) * a / 255 << 16 | 0xff000000; } return o; }
    /// <summary>Lean of the surface at every pixel: round at the outline, and bright parts stand out a little. Enough for a lamp to find a side to light.</summary>
    uint[] Relief(int w, int h)
    {
        var o = new uint[w * h]; Array.Fill(o, 0xffff8080);
        Parallel.ForEach(Frames.Distinct(), f =>
        {
            int fw = f.Width, fh = f.Height; var high = new float[fw * fh]; const float deep = 6;
            uint At(int x, int y) => pixels[(f.Y + y) * w + f.X + x]; bool any = false;
            for (int i = 0; i < high.Length; ++i) { bool there = At(i % fw, i / fw) >> 24 > 127; high[i] = there ? deep : 0; any |= !there; }
            if (any) for (int pass = 0; pass < 2; ++pass)
                for (int k = 0; k < high.Length; ++k)
                {
                    int i = pass == 0 ? k : high.Length - 1 - k, x = i % fw, y = i / fw, d = pass == 0 ? -1 : 1; ref float v = ref high[i];
                    if (x + d >= 0 && x + d < fw) v = MathF.Min(v, high[i + d] + 1); if (y + d >= 0 && y + d < fh) { v = MathF.Min(v, high[i + d * fw] + 1); if (x + d >= 0 && x + d < fw) v = MathF.Min(v, high[i + d * fw + d] + 1.41f); if (x - d >= 0 && x - d < fw) v = MathF.Min(v, high[i + d * fw - d] + 1.41f); }
                }
            for (int i = 0; i < high.Length; ++i) { uint c = At(i % fw, i / fw); high[i] = (1 - MathF.Exp(-high[i] / 2)) * 1.6f + ((c & 255) * .3f + (c >> 8 & 255) * .59f + (c >> 16 & 255) * .11f) / 255 * .9f; }
            float H(int x, int y) => high[Math.Clamp(y, 0, fh - 1) * fw + Math.Clamp(x, 0, fw - 1)];
            for (int y = 0; y < fh; ++y) for (int x = 0; x < fw; ++x)
            {
                if (At(x, y) >> 24 == 0) continue; var n = new Vector2(H(x - 1, y) - H(x + 1, y), H(x, y + 1) - H(x, y - 1)); n /= MathF.Sqrt(1 + n.LengthSquared()); n *= .9f;
                o[(f.Y + y) * w + f.X + x] = (uint)(n.X * 127 + 128) | (uint)(n.Y * 127 + 128) << 8 | 0xffff0000;
            }
        });
        return o;
    }

    static double look;
    /// <summary>Saving a picture changes it in the running game and in the editor.</summary>
    internal static void Watch()
    {
        double now = Environment.TickCount64 / 1000.0; if (now < look) return; look = now + .7;
        foreach (var (path, s) in cache)
        {
            if (s.full == "" || !File.Exists(s.full) || File.GetLastWriteTimeUtc(s.full) == s.time) continue; s.time = File.GetLastWriteTimeUtc(s.full);
            try { var n = Read(path.Split('@'), s.full); s.Image.Free(); s.normals?.Free(); s.glows?.Free(); (s.Width, s.Height, s.Image, s.Frames, s.Moves, s.Areas, s.normals, s.glows, s.carved, s.pixels) = (n.Width, n.Height, n.Image, n.Frames, n.Moves, n.Areas, n.normals, n.glows, n.carved, n.pixels); Log.Info($"{path} changed"); }
            catch (Exception e) { Log.Warn($"{path}: {e.Message}"); }
        }
    }
}

/// <summary>How a picture fills a size other than its own.</summary>
public enum Fill
{
    Stretch,
    /// <summary>The border keeps its size, see Sheet.Border. For boxes, signs and platforms.</summary>
    Nine,
    /// <summary>The picture repeats.</summary>
    Tile
}

/// <summary>A picture in a 2D game, still or moving. Needs a FlatCamera to be seen.</summary>
[Menu("2D", "image")]
public sealed class Sprite : FlatPart
{
    /// <summary>The picture: an image, or a sheet of frames. "hero.png@16x24" cuts an image into frames.</summary>
    public Sheet? Sheet { get; set { field = value; Restart(); } }
    /// <summary>The move that plays, such as "run". Empty shows one frame.</summary>
    [Synced] public string Move { get; set { if (field == value) return; field = value; Restart(); } } = "";
    /// <summary>The frame to show when no move plays.</summary>
    public int Index { get; set; }
    /// <summary>1 as drawn, 2 twice as fast.</summary>
    public float Speed { get; set; } = 1;
    /// <summary>Look the other way.</summary>
    [Section("Look")] [Synced] public bool Flip { get; set; }
    public Color Tint { get; set; } = Color.White;
    /// <summary>The point that sits on the node: 0.5, 0 is the middle of the bottom edge.</summary>
    public Vector2 Pivot { get; set; } = new(.5f, .5f);
    /// <summary>Metres. Zero takes it from the picture.</summary>
    public Vector2 Size { get; set; }
    public Fill Fill { get; set; }
    /// <summary>Pixels of the art per metre, 0 for what the sheet says. Up to 48 stays sharp, above that is smooth.</summary>
    public float PixelsPerMetre { get; set; }
    /// <summary>A line around the picture, one pixel of the art wide.</summary>
    public Color Outline { get; set; } = Color.Clear;
    /// <summary>1 takes all of the light around it, 0 shows its colours as they were painted.</summary>
    [Section("Light")] [Range(0, 1)] public float Lit { get; set; } = 1;
    /// <summary>How brightly it shines itself. Above 1 it blooms, and it lights what is near. A layer or image called glow says which parts do, and those shine with 1.5 when this is empty.</summary>
    [Range(0, 8)] public float? Glow { get; set; }
    /// <summary>Lamps cast its shadow.</summary>
    public bool Shadow { get; set; }
    /// <summary>Adds to what is behind instead of covering it, for light and magic.</summary>
    public bool Add { get; set; }

    Move? move; int at; float left; Action? then; readonly List<(string move, string name, Action act)> heard = [];
    Color flash; float flashLeft, flashLong; Vector2 squash; float squashSpeed;
    /// <summary>An event of the move happened, by its name.</summary>
    public event Action<string>? Event;
    /// <summary>A move that does not loop has shown its last frame.</summary>
    [Hide] public bool Done { get; private set; }
    /// <summary>Position in the move, counted in frames.</summary>
    [Hide] public int Step => at;
    void Restart() { move = Sheet != null && Move != "" ? Sheet.Moves.GetValueOrDefault(Move) : null; at = 0; Done = false; then = null; left = move != null ? Long(0) : 0; }
    float Long(int i) => move!.Each > 0 ? move.Each : Sheet!.Frames[move.Frames[i]].Seconds;
    /// <summary>Play a move of the sheet. Asking for the one that plays already changes nothing. next follows when it ends, for moves that loop too.</summary>
    public Sprite Play(string name, string? next = null)
    {
        if (Move == name && !Done && next == null) return this;
        if (Sheet != null && !Sheet.Moves.ContainsKey(name)) { if (Move != name) Log.Warn($"{Sheet.Source} has no move called {name}. It has {string.Join(", ", Sheet.Moves.Keys)}"); return this; }
        Move = name; Restart(); if (next != null) then = () => Play(next); Say(0); return this;
    }
    /// <summary>Play a move once and then do something.</summary>
    public Sprite Play(string name, Action done) { Move = ""; Play(name); then = done; return this; }
    /// <summary>The sheet has a move of that name.</summary>
    public bool Has(string name) => Sheet?.Moves.ContainsKey(name) == true;
    /// <summary>Do something whenever a move reaches a frame, counted from 0 within the move.</summary>
    public Sprite On(string move, int frame, Action act) { heard.Add((move, "#" + frame, act)); return this; }
    /// <summary>Do something whenever an event of that name comes up in any move.</summary>
    public Sprite On(string name, Action act) { heard.Add(("", name, act)); return this; }
    /// <summary>Turn into a colour for a moment, for hits.</summary>
    public void Flash(Color color, float seconds = .12f) { flash = color; flashLeft = flashLong = seconds; }
    /// <summary>Squeeze it flat with a positive amount or pull it long with a negative one. It springs back.</summary>
    public void Squash(float amount) => squash.X = amount;

    void Say(int step)
    {
        if (move == null) return; var name = move.Events.GetValueOrDefault(step) ?? Sheet!.Frames[move.Frames[step]].Event;
        if (name != null) { Event?.Invoke(name); for (int i = 0; i < heard.Count; ++i) if (heard[i].move == "" && heard[i].name == name) heard[i].act(); }
        for (int i = 0; i < heard.Count; ++i) if (heard[i].move == move.Name && heard[i].name.Length > 1 && heard[i].name[0] == '#' && int.Parse(heard[i].name.AsSpan(1)) == step) heard[i].act();
    }
    public override void Tick()
    {
        if (move == null || Done && move.Loop == false) return;
        left -= Time.Delta * Speed;
        for (int guard = 0; left <= 0 && guard < 100; ++guard)
        {
            if (at + 1 < move.Frames.Length) { ++at; left += Long(at); Say(at); if (move == null) return; continue; }
            var next = then; then = null; if (!move.Loop || next != null) { Done = true; next?.Invoke(); return; }
            at = 0; left += Long(0); Say(0); if (move == null) return;
        }
    }
    public override void Frame()
    {
        flashLeft = MathF.Max(0, flashLeft - Time.Delta); if (squash.X == 0 && squashSpeed == 0) return;
        float dt = MathF.Min(Time.Delta, .05f); squashSpeed += (-squash.X * 420 - squashSpeed * 26) * dt; squash.X += squashSpeed * dt; if (MathF.Abs(squash.X) + MathF.Abs(squashSpeed) * .05f < .004f) { squash.X = 0; squashSpeed = 0; }
    }

    /// <summary>Where a slice of the sheet is in the world right now, such as the hand or the end of a gun. In Aseprite a slice can lie somewhere else in every frame.</summary>
    public Vector2 Spot(string slice)
    {
        var at = new Vector2(Position.X, Position.Y); if (Sheet == null || Sheet.Frames.Count == 0 || !Sheet.spots.TryGetValue(slice, out var all)) return at;
        var p = all[move != null ? move.Frames[this.at] : Math.Clamp(Index, 0, Sheet.Frames.Count - 1)]; var box = Box!.Value; var m = Node.Matrix; float x = box.Min.X + p.X / Sheet.Width * Extent.X, y = box.Max.Y - p.Y / Sheet.Height * Extent.Y; if (Flip) x = -x;
        return new(m.M11 * x + m.M21 * y + m.M41, m.M12 * x + m.M22 * y + m.M42);
    }

    /// <summary>Metres it covers, before the scale of its node.</summary>
    [Hide] public Vector2 Extent => Size != default ? Size : Sheet == null ? Vector2.One : new Vector2(Sheet.Width, Sheet.Height) / Density;
    float Density => PixelsPerMetre > 0 ? PixelsPerMetre : Sheet?.PixelsPerMetre ?? Flat.PixelsPerMetre;
    internal override Bounds? Box { get { var e = Extent; var p = Sheet?.Pivot is { } s && Pivot == new Vector2(.5f, .5f) ? s : Pivot; return new(new(-p.X * e.X, -p.Y * e.Y, 0), new((1 - p.X) * e.X, (1 - p.Y) * e.Y, 0)); } }
    protected internal override void Show()
    {
        if (Sheet == null || Sheet.Frames.Count == 0) return;
        var f = Sheet.Frames[move != null ? move.Frames[at] : Math.Clamp(Index, 0, Sheet.Frames.Count - 1)]; float density = Density; var e = Extent; var box = Box!.Value; var image = Sheet.Image;
        var m = Node.Matrix; Vector2 x = new(m.M11, m.M12), y = new(m.M21, m.M22), o = new Vector2(m.M41, m.M42) + Shift; if (Flip) x = -x; if (squash.X != 0) { x *= 1 + squash.X; y *= 1 - squash.X; }
        var q = new AraSprite
        {
            repeat = Vector2.One, color = Tint.Bytes, outline = Outline.Bytes, image = image.Id, normal = Sheet.normals?.Id ?? 0, glowmap = Sheet.glows?.Id ?? 0, glow = Glow ?? (Sheet.glows != null ? 1.5f : 0), lit = Lit * Near,
            flags = (Sheet.Crisp(density) ? 16u : 0) | (Add ? 32u : 0) | (Shadow ? 128u : 0), mix = flashLeft > 0 ? flash.Fade(flashLeft / flashLong).Bytes : Haze.Bytes
        };
        // A part of the picture, given in pixels, onto a part of the shape, given in metres from the pivot.
        void Put(float px, float py, float pw, float ph, float left, float top, float w, float h, Vector2 repeat)
        {
            if (w <= 0 || h <= 0) return; q.uv = new(px / image.Width, py / image.Height, (px + pw) / image.Width, (py + ph) / image.Height); q.repeat = repeat;
            q.position = o + x * (left + w / 2) + y * (top - h / 2); q.right = x * (w / 2); q.up = y * (h / 2); Quad(ref q, m.M42);
        }
        if (Fill == Fill.Tile)
        {
            var each = new Vector2(f.Width, f.Height) / density; float w = e.X, left = box.Min.X;
            if (Endless is { } view) { float home = left + o.X, first = MathF.Floor((view.X - home) / each.X), last = MathF.Ceiling((view.Y - home) / each.X); left += first * each.X; w = (last - first) * each.X; }
            Put(f.X, f.Y, f.Width, f.Height, left, box.Max.Y, w, e.Y, new(w / each.X, e.Y / each.Y));
        }
        else if (Fill == Fill.Nine && Sheet.Border != default)
        {
            q.flags |= 256; if (!Sheet.carved) q.normal = 0; // the found relief of the frame would show wherever the middle repeats
            var b = Sheet.Border; var c = b / density; float mx = f.Width - b.X - b.Z, my = f.Height - b.Y - b.W, wx = e.X - c.X - c.Z, wy = e.Y - c.Y - c.W;
            ReadOnlySpan<float> px = [0, b.X, b.X + mx], pw = [b.X, mx, b.Z], lx = [0, c.X, c.X + wx], lw = [c.X, wx, c.Z], py = [0, b.Y, b.Y + my], ph = [b.Y, my, b.W], ly = [0, c.Y, c.Y + wy], lh = [c.Y, wy, c.W];
            for (int j = 0; j < 3; ++j) for (int i = 0; i < 3; ++i) if (pw[i] > 0 && ph[j] > 0) Put(f.X + px[i], f.Y + py[j], pw[i], ph[j], box.Min.X + lx[i], box.Max.Y - ly[j], lw[i], lh[j], new(i == 1 ? wx * density / mx : 1, j == 1 ? wy * density / my : 1));
        }
        else
        {
            var k = e / new Vector2(Sheet.Width, Sheet.Height);
            if (Endless is { } view && e.X > 0) { q.flags |= 256; float first = MathF.Floor((view.X - o.X - box.Max.X) / e.X), last = MathF.Ceiling((view.Y - o.X - box.Min.X) / e.X); for (float i = first; i <= last; ++i) Put(f.X, f.Y, f.Width, f.Height, box.Min.X + f.Left * k.X + i * e.X, box.Max.Y - f.Top * k.Y, f.Width * k.X, f.Height * k.Y, Vector2.One); }
            else Put(f.X, f.Y, f.Width, f.Height, box.Min.X + f.Left * k.X, box.Max.Y - f.Top * k.Y, f.Width * k.X, f.Height * k.Y, Vector2.One);
        }
    }
}
