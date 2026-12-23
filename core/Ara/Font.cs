using System.Runtime.InteropServices;
using System.Text;
namespace Ara;

/// <summary>Letters. The engine's fonts write Latin, Cyrillic, Greek, Arabic, Persian, Chinese, Japanese and Korean without a word from you: what one font lacks comes from the
/// next that has it, in a weight that fits. Other writing needs one line, see More.</summary>
public sealed class Font
{
    internal uint Id { get; }
    internal float Slant { get; }
    readonly string name;
    static readonly Dictionary<string, Font> cache = [];
    Font(uint id, string name, float slant = 0) { Id = id; this.name = name; Slant = slant; }
    /// <summary>The same letters leaning forward, for speed and emphasis.</summary>
    public Font Lean => field ??= new(Id, name, .2f);
    /// <summary>Load a TTF or OTF file.</summary>
    public static Font Load(string path)
    {
        if (cache.TryGetValue(path, out var f)) return f;
        return cache[path] = new(Assets.Find(path) is { } full ? Native.ara_font_load(full) : 0, Path.GetFileNameWithoutExtension(path));
    }
    static Font Engine(string name) => cache.TryGetValue(name, out var f) ? f : cache[name] = new(Native.ara_font_load(Path.Combine(App.EngineRoot, "fonts", name)), name);
    public static Font Regular => Engine("Inter-Regular.ttf");
    public static Font Medium => Engine("Inter-Medium.ttf");
    public static Font Strong => Engine("Inter-SemiBold.ttf");
    public static Font Bold => Engine("Inter-Bold.ttf");
    /// <summary>Tall and narrow, for numbers and headlines.</summary>
    public static Font Display => Engine("BarlowCondensed-SemiBold.ttf");
    public static Font DisplayBold => Engine("BarlowCondensed-Bold.ttf");
    public static Font Mono => Engine("JetBrainsMono-Regular.ttf");
    public static Font Icons => Engine("Lucide.ttf");

    /// <summary>Fonts for writing that the engine has none for, such as Thai or Hindi: Font.More.Add(Font.Load("fonts/thai.ttf")). They come before the engine's own.</summary>
    public static List<Font> More { get; } = [];

    // ---- where a letter comes from that this font does not have
    static readonly Dictionary<(uint font, int rune), uint> sources = []; static int more;
    /// <summary>The font that draws this character in place of this one.</summary>
    internal uint For(int rune)
    {
        if (rune <= 32 || Id == 0) return Id;
        if (more != More.Count) { more = More.Count; Forget(); }
        if (sources.TryGetValue((Id, rune), out uint id)) return id;
        return sources[(Id, rune)] = Has(Id, rune) ? Id : More.Concat(Others(rune)).FirstOrDefault(f => f.Id != 0 && Has(f.Id, rune))?.Id ?? Id;
        static bool Has(uint font, int rune) => Native.ara_font_has(font, (uint)rune) != 0;
    }
    static readonly Dictionary<(uint font, uint code), List<Vector2[]>> shapes = [];
    /// <summary>The outline of a letter, a ring of points for every edge it has. 1 is the size of the font, Y 0 the line it stands on.</summary>
    public IReadOnlyList<Vector2[]> Shape(int letter) => Shape(For(letter), (uint)letter);
    internal static unsafe List<Vector2[]> Shape(uint font, uint code)
    {
        if (shapes.TryGetValue((font, code), out var known)) return known;
        var points = new Vector3[Native.ara_letter_shape(font, code, null, 0)];
        fixed (Vector3* p = points) Native.ara_letter_shape(font, code, p, points.Length);
        return shapes[(font, code)] = [.. points.GroupBy(p => p.Z).Select(g => g.Select(p => new Vector2(p.X, p.Y)).ToArray())];
    }
    /// <summary>Another language prefers other fonts for the same characters.</summary>
    internal static void Forget() { sources.Clear(); Ui.Forget(); }

    int Weight => name.Contains("SemiBold") ? 2 : name.Contains("Bold") || name.Contains("Black") ? 3 : name.Contains("Medium") ? 1 : 0;
    IEnumerable<Font> Others(int rune)
    {
        int w = Weight;
        if (rune is >= 0x600 and < 0x780 or >= 0x8a0 and < 0x900 or >= 0xfb50 and < 0xfe00 or >= 0xfe70 and < 0xff00) { if (Script($"IBMPlexSansArabic-{weights[w]}.ttf") is { } arabic) yield return arabic; }
        else if (rune >= 0x1100 && rune is < 0x1200 or >= 0x2e80 and < 0xa000 or >= 0xac00 and < 0xd7b0 or >= 0xf900 and < 0xfb00 or >= 0xfe30 and < 0xfe50 or >= 0xff00 and < 0xfff0 or >= 0x20000)
        {
            // The same character has another shape in each of these countries. The language decides, then what the game offers.
            string own = Han(Language.Now) is { } h ? h : rune is >= 0x3040 and < 0x3100 ? "JP" : rune is >= 0xac00 and < 0xd7b0 ? "KR" : "SC";
            foreach (var place in new[] { own }.Concat(Language.All.Select(Han).OfType<string>()).Concat(["SC", "JP", "KR", "TC"]).Distinct())
                if (Script($"NotoSans{place}-{(w >= 2 ? "Bold" : "Regular")}.otf") is { } han) yield return han;
        }
        if (name.Contains("Condensed") && Script($"FiraSansCondensed-{weights[Math.Max(1, w)]}.ttf") is { } narrow) yield return narrow;
        yield return w switch { 0 => Regular, 1 => Medium, 2 => Strong, _ => Bold };
        yield return Mono;
    }
    static readonly string[] weights = ["Regular", "Medium", "SemiBold", "Bold"];
    static string? Han(string language) => language switch { "ja" => "JP", "ko" => "KR", "zh-hant" or "zh-tw" or "zh-hk" => "TC", _ when language.StartsWith("zh") => "SC", _ => null };

    // ---- the fonts for other writing. A game ships with those it needs
    static Font? Script(string file)
    {
        if (cache.TryGetValue(file, out var f)) return f.Id != 0 ? f : null;
        var path = Kept(file); cache[file] = f = new(path != null ? Native.ara_font_load(path) : 0, file);
        return f.Id != 0 ? f : null;
    }
    static string? Kept(string file)
    {
        var kept = App.Kept(file); if (File.Exists(kept)) return kept;
        var from = Path.Combine(App.EngineRoot, "scripts", file); if (!File.Exists(from)) return null;
        try { File.Copy(from, kept + ".part", true); File.SetLastWriteTimeUtc(kept + ".part", DateTime.UtcNow); File.Move(kept + ".part", kept, true); return kept; } catch (IOException) { return from; }
    }
    /// <summary>Ship the letters for these languages too. Languages with a file in Assets/languages bring theirs along; this is for what players type and what comes over the network: Font.Keep("ar", "ja").</summary>
    public static void Keep(params ReadOnlySpan<string> languages)
    {
        if (App.Shipped) return;
        foreach (var l in languages)
        {
            if (Han(l) is { } place) { Kept($"NotoSans{place}-Regular.otf"); Kept($"NotoSans{place}-Bold.otf"); }
            else if (l is "ar" or "fa" or "ur" or "ps" or "ckb") foreach (var w in weights) Kept($"IBMPlexSansArabic-{w}.ttf");
            else if (l is "ru" or "uk" or "be" or "bg" or "sr" or "mk" or "kk" or "el") foreach (var w in weights.AsSpan(1)) Kept($"FiraSansCondensed-{w}.ttf");
        }
    }
}

/// <summary>A line of text whose letters depend on each other: joined, marked, from right to left or both ways at once. Lengths are in pixels.</summary>
internal sealed unsafe class Writing
{
    /// <summary>What to draw, from left to right.</summary>
    internal AraLetter[] Letters = [];
    internal float Width;
    /// <summary>The line starts on the right.</summary>
    internal bool Right;
    /// <summary>A letter as readers count them: which characters it is made of, where it stands, and whether it runs from right to left.</summary>
    internal readonly record struct Cell(int From, int To, float Left, float End, bool Back);
    /// <summary>In reading order.</summary>
    internal Cell[] Cells = [];

    /// <summary>Is one letter after the other not enough for this text?</summary>
    internal static bool Needed(ReadOnlySpan<char> text)
    {
        int i = text.IndexOfAnyExceptInRange('\0', '\u02ff'); if (i < 0) return false;
        for (; i < text.Length; ++i)
            if (text[i] is >= '\u0300' and <= '\u036f' or >= '\u0590' and <= '\u109f' or >= '\u1100' and <= '\u11ff' or >= '\u1700' and <= '\u18af' or >= '\u200c' and <= '\u200f' or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069'
                or >= '\ua800' and <= '\uabff' or >= '\ufb1d' and <= '\ufdff' or >= '\ufe00' and <= '\ufe0f' or >= '\ufe20' and <= '\ufe2f' or >= '\ufe70' and <= '\ufefe' or '\ud802' or '\ud803' or '\ud83a' or '\ud83b') return true;
        return false;
    }
    /// <summary>Does it hold letters that run from right to left?</summary>
    internal static bool Backwards(ReadOnlySpan<char> text) => text.IndexOfAnyInRange('\u0590', '\u08ff') >= 0 || text.IndexOfAnyInRange('\ufb1d', '\ufdff') >= 0 || text.IndexOfAnyInRange('\ufe70', '\ufefe') >= 0;
    /// <summary>1 when the text starts on the left, 2 when it starts on the right. In a language that runs from right to left every text with such letters does, elsewhere its first letter decides.</summary>
    internal static int Reading(ReadOnlySpan<char> text)
    {
        if (!Backwards(text)) return 1;
        if (Language.RightToLeft) return 2;
        foreach (var r in text.EnumerateRunes()) if (Rune.IsLetter(r)) return Backwards(r.ToString()) ? 2 : 1;
        return 1;
    }

    static readonly Dictionary<(uint font, int size, int reading), Dictionary<string, Writing>> known = []; static int count;
    internal static void Forget() { known.Clear(); count = 0; }
    /// <summary>Shape a line, or take it from the ones done before. reading 0 finds out by itself where it starts.</summary>
    internal static Writing Of(ReadOnlySpan<char> text, Font font, float px, int reading = 0)
    {
        if (reading == 0) reading = Reading(text);
        var key = (font.Id, (int)MathF.Round(px * 4), reading);
        if (count > 4000) Forget();
        if (!known.TryGetValue(key, out var lines)) known[key] = lines = [];
        if (lines.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out var line)) return line;
        ++count; return lines[text.ToString()] = Shape(text, font, key.Item2 / 4f, reading);
    }
    static Writing Shape(ReadOnlySpan<char> text, Font font, float px, int reading)
    {
        var codes = new uint[text.Length]; var at = new int[text.Length + 1]; int n = 0, i = 0;
        foreach (var r in text.EnumerateRunes()) { codes[n] = (uint)r.Value; at[n++] = i; i += r.Utf16SequenceLength; }
        at[n] = text.Length;
        // Spaces, digits and foreign words between joined letters look right in the font of those letters, when it has them.
        var fonts = new uint[n]; uint first = 0;
        for (i = 0; i < n; ++i) { fonts[i] = font.For((int)codes[i]); if (first == 0 && codes[i] is >= 0x590 and < 0x1100 or >= 0xfb1d and < 0xfdff or >= 0xfe70 and < 0xff00) first = fonts[i]; }
        if (first != 0) for (i = 0; i < n; ++i) if (fonts[i] != first && Native.ara_font_has(first, codes[i]) != 0) fonts[i] = first;
        var room = new AraLetter[n * 4 + 8]; var starts = new byte[n]; int made, right;
        fixed (uint* c = codes, f = fonts) fixed (AraLetter* o = room) fixed (byte* s = starts)
        {
            made = Native.ara_shape(c, n, f, px, reading, Tag(Language.Now), o, room.Length, &right);
            Native.ara_breaks(c, n, s);
        }
        var line = new Writing { Letters = room[..made], Right = right != 0 };
        // Where each letter stands: glyphs know the first character they came from.
        var left = new float[n]; var end = new float[n]; var back = new bool[n]; var inked = new bool[n]; float pen = 0;
        foreach (var l in line.Letters)
        {
            int s = l.start; if (!inked[s]) { left[s] = pen; end[s] = pen + l.advance; } else { left[s] = MathF.Min(left[s], pen); end[s] = MathF.Max(end[s], pen + l.advance); }
            inked[s] = true; back[s] = l.right != 0; pen += l.advance;
        }
        line.Width = pen;
        var cells = new List<Cell>(n); List<int> ends = [];
        int Next(int i) { do ++i; while (i < n && (starts[i] & 2) == 0); return i; }
        bool Wide(int i, int to) { for (; i < to; ++i) if (inked[i] && end[i] > left[i]) return true; return false; }
        for (i = 0; i < n;)
        {
            // One shape may stand for several letters, as in لا. They share its width.
            int from = i; ends.Clear(); do ends.Add(i = Next(i)); while (i < n && !Wide(i, Next(i)));
            float a = float.MaxValue, b = float.MinValue; bool turned = cells.Count > 0 && cells[^1].Back;
            for (int k = i - 1; k >= from; --k) if (inked[k] && end[k] > left[k]) { a = MathF.Min(a, left[k]); b = MathF.Max(b, end[k]); turned = back[k]; }
            if (b < a) a = b = cells.Count == 0 ? 0 : turned ? cells[^1].Left : cells[^1].End;
            float step = (b - a) / ends.Count;
            for (int k = 0; k < ends.Count; ++k) { float l = turned ? b - (k + 1) * step : a + k * step; cells.Add(new(at[k == 0 ? from : ends[k - 1]], at[ends[k]], l, l + step, turned)); }
        }
        line.Cells = [.. cells];
        return line;
    }
    /// <summary>One letter after the other, in the same form, for text fields.</summary>
    internal static Writing Plain(ReadOnlySpan<char> text, Func<int, int, (float left, float width)> place)
    {
        var line = new Writing(); var cells = new List<Cell>(text.Length); int i = 0, before = 0; float pen = 0;
        foreach (var r in text.EnumerateRunes()) { var (kern, width) = place(before, r.Value); pen += kern; cells.Add(new(i, i + r.Utf16SequenceLength, pen, pen + width, false)); pen += width; i += r.Utf16SequenceLength; before = r.Value; }
        line.Cells = [.. cells]; line.Width = pen; return line;
    }

    // ---- for typing
    /// <summary>Where the caret stands before this character.</summary>
    internal float Caret(int at)
    {
        if (Cells.Length == 0) return 0;
        int i = Array.FindIndex(Cells, c => at < c.To); if (i < 0) return Cells[^1].Back ? Cells[^1].Left : Cells[^1].End;
        var next = Cells[i]; // between two directions the caret belongs to the one the line has
        if (i > 0 && next.Back != Right && Cells[i - 1].Back == Right) return Right ? Cells[i - 1].Left : Cells[i - 1].End;
        return next.Back ? next.End : next.Left;
    }
    /// <summary>The character that a click means.</summary>
    internal int Hit(float x)
    {
        if (Cells.Length == 0) return 0;
        var best = Cells[0]; float near = float.MaxValue;
        foreach (var c in Cells) { float d = x < c.Left ? c.Left - x : x > c.End ? x - c.End : 0; if (d < near) (near, best) = (d, c); }
        return x < (best.Left + best.End) / 2 != best.Back ? best.From : best.To;
    }
    /// <summary>The next place for the caret, one letter on or back.</summary>
    internal int Step(int at, int by) => by > 0 ? Cells.FirstOrDefault(c => c.To > at) is { To: > 0 } n ? n.To : at : Cells.LastOrDefault(c => c.From < at) is { To: > 0 } p ? p.From : 0;
    /// <summary>The stretches that a selection covers.</summary>
    internal IEnumerable<(float left, float width)> Marked(int from, int to)
    {
        float a = 0, b = -1;
        foreach (var c in Cells.Where(c => c.From >= from && c.To <= to).OrderBy(c => c.Left)) { if (b < a) (a, b) = (c.Left, c.End); else if (c.Left <= b + .5f) b = MathF.Max(b, c.End); else { yield return (a, b - a); (a, b) = (c.Left, c.End); } }
        if (b > a) yield return (a, b - a);
    }

    /// <summary>Where a new line may start, for text without spaces between words or with letters that join.</summary>
    internal static List<int> Breaks(string text)
    {
        var codes = new uint[text.Length]; var at = new int[text.Length]; int n = 0, i = 0;
        foreach (var r in text.EnumerateRunes()) { codes[n] = (uint)r.Value; at[n++] = i; i += r.Utf16SequenceLength; }
        var flags = new byte[n]; fixed (uint* c = codes) fixed (byte* f = flags) Native.ara_breaks(c, n, f);
        List<int> list = []; for (i = 1; i < n; ++i) if ((flags[i] & 1) != 0) list.Add(at[i]);
        return list;
    }
    /// <summary>The name that fonts have for a language, for shapes that differ between countries.</summary>
    static uint Tag(string language) => (language.Split('-')[0] switch { "ar" => "ARA ", "fa" => "FAR ", "ur" => "URD ", "ja" => "JAN ", "ko" => "KOR ", "zh" => language is "zh-hant" or "zh-tw" or "zh-hk" ? "ZHT " : "ZHS ", "tr" => "TRK ", "ro" => "ROM ", "sr" => "SRB ", _ => "" }) is { Length: 4 } t
        ? t[0] | (uint)t[1] << 8 | (uint)t[2] << 16 | (uint)t[3] << 24 : 0;
}
