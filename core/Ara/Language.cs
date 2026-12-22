using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
namespace Ara;

/// <summary>Brings T into every file of a game.</summary>
public static class Texts
{
    /// <summary>A text in the player's language: T("Start"), T("Wave {0}", wave), T("{0} apple | {0} apples", count). See Language.</summary>
    public static string T(string text, params ReadOnlySpan<object?> values) => Language.Text(text, values);
}

/// <summary>
/// Texts in the player's language. Write T("Start") where the game says something, and put a file per language into Assets/languages: ar.txt, de.txt, pt-br.txt.
/// They hold lines such as "Start = ابدأ". The settings offer every language that has a file, and the first start takes the one the computer uses.
/// Buttons and other controls look their labels up by themselves.
/// </summary>
public static class Language
{
    /// <summary>The language of the texts in the code. It needs no file, but en.txt may hold them when the code only has names such as T("intro").</summary>
    public static string Own { get; set; } = "en";
    /// <summary>The language in use, by the name of its file.</summary>
    public static string Now { get; private set; } = "en";
    /// <summary>The languages this game has, its own first.</summary>
    public static IReadOnlyList<string> All => all ??= [Own, .. Files().Select(f => f.code).Where(c => c != Own).Order()];
    static List<string>? all;
    /// <summary>True for Arabic, Persian, Hebrew and Urdu. The whole interface runs the other way then.</summary>
    public static bool RightToLeft { get; private set; }
    /// <summary>Another language is in use, for games that keep pictures or sounds with words in them.</summary>
    public static event Action? Changed;

    static readonly Dictionary<string, Dictionary<string, string>> loaded = [], engine = [];
    static readonly HashSet<string> told = [];
    static Dictionary<string, string>? now, own, ours;

    /// <summary>A text in the player's language. Values go where {0}, {1:0.0} and so on stand. When a text has several forms with | between them, the first number picks the right one for the language:
    /// T("{0} apple | {0} apples", 5).</summary>
    public static string Text(string text, params ReadOnlySpan<object?> values) => Text(text, null, values);
    /// <summary>The same for texts that name their values, which prepare turns into numbers.</summary>
    internal static string Text(string text, Func<string, string>? prepare, ReadOnlySpan<object?> values)
    {
        var found = Find(text); var code = Now;
        if (found == null) { if (Now != Own && told.Add($"{Now} {text}")) Log.Warn($"languages/{Now}.txt has no \"{Short(text)}\""); found = own?.GetValueOrDefault(text) ?? text; code = Own; }
        if (values.Length == 0 && !found.Contains(" | ")) return found;
        return Fill(prepare != null ? prepare(found) : found, code, values);
    }
    static string? Find(string text) => now?.GetValueOrDefault(text) ?? ours?.GetValueOrDefault(text) ?? (Now == Own && own == null ? text : null);
    /// <summary>The text of a control, or the label itself when the language does not have it.</summary>
    internal static ReadOnlySpan<char> Quiet(ReadOnlySpan<char> label)
    {
        if (now != null && now.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(label, out var s)) return s;
        if (ours != null && ours.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(label, out s)) return s;
        return own != null && own.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(label, out s) ? s : label;
    }
    /// <summary>For the engine's own menus, which more languages know than the game does.</summary>
    internal static string Say(string text, params ReadOnlySpan<object?> values) => values.Length == 0 ? Quiet(text).ToString() : Fill(Quiet(text).ToString(), Now, values);

    /// <summary>Speak another language from now on: Language.Use("ar"). The settings menu does this and remembers it.</summary>
    public static void Use(string code)
    {
        code = Best(code) ?? Own;
        own = Load(Own); now = Load(code); ours = code == "en" ? null : Engine(code) ?? Engine(code.Split('-')[0]);
        if (Now == code && RightToLeft == Backwards(code)) return;
        Now = code; RightToLeft = Backwards(code); Font.Forget(); Changed?.Invoke();
    }
    static bool Backwards(string code) => code.Split('-')[0] is "ar" or "fa" or "he" or "ur" or "ps" or "ckb" or "sd" or "yi";

    /// <summary>The language as its speakers write it.</summary>
    public static string Name(string code) => names.GetValueOrDefault(code) ?? names.GetValueOrDefault(code.Split('-')[0]) ?? code;
    static readonly Dictionary<string, string> names = new()
    {
        ["en"] = "English", ["ar"] = "العربية", ["bg"] = "Български", ["ca"] = "Català", ["cs"] = "Čeština", ["da"] = "Dansk", ["de"] = "Deutsch", ["el"] = "Ελληνικά", ["es"] = "Español", ["es-419"] = "Español (Latinoamérica)", ["et"] = "Eesti",
        ["fa"] = "فارسی", ["fi"] = "Suomi", ["fr"] = "Français", ["he"] = "עברית", ["hi"] = "हिन्दी", ["hr"] = "Hrvatski", ["hu"] = "Magyar", ["id"] = "Bahasa Indonesia", ["it"] = "Italiano", ["ja"] = "日本語", ["ko"] = "한국어", ["lt"] = "Lietuvių", ["lv"] = "Latviešu",
        ["ms"] = "Bahasa Melayu", ["nb"] = "Norsk", ["nl"] = "Nederlands", ["no"] = "Norsk", ["pl"] = "Polski", ["pt"] = "Português", ["pt-br"] = "Português (Brasil)", ["ro"] = "Română", ["ru"] = "Русский", ["sk"] = "Slovenčina", ["sl"] = "Slovenščina", ["sr"] = "Српски",
        ["sv"] = "Svenska", ["th"] = "ไทย", ["tr"] = "Türkçe", ["uk"] = "Українська", ["ur"] = "اردو", ["vi"] = "Tiếng Việt", ["zh"] = "简体中文", ["zh-hant"] = "繁體中文"
    };

    // ---- files
    static string Folder => Path.Combine(App.AssetRoot, "languages");
    static IEnumerable<(string code, string path)> Files() => Directory.Exists(Folder) ? Directory.EnumerateFiles(Folder, "*.txt").Select(p => (Path.GetFileNameWithoutExtension(p).ToLowerInvariant(), p)) : [];
    static Dictionary<string, string>? Load(string code)
    {
        if (loaded.TryGetValue(code, out var d)) return d;
        return Files().FirstOrDefault(f => f.code == code).path is { } path ? loaded[code] = Read(File.ReadLines(path)) : null;
    }
    static Dictionary<string, string>? Engine(string code)
    {
        if (engine.TryGetValue(code, out var d)) return d;
        using var s = typeof(Language).Assembly.GetManifestResourceStream("language/" + code); if (s == null) return null;
        return engine[code] = Read(new StreamReader(s).ReadToEnd().Split('\n'));
    }
    /// <summary>"name = text" lines. # starts a comment, an indented line goes on with the text above, \n starts a new line in it.</summary>
    internal static Dictionary<string, string> Read(IEnumerable<string> lines)
    {
        var d = new Dictionary<string, string>(); string? last = null;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd(); if (line.Length == 0) { last = null; continue; }
            if (line[0] == '#') continue;
            if (line[0] is ' ' or '\t') { if (last != null) d[last] += (d[last] == "" ? "" : "\n") + line.Trim().Replace("\\n", "\n"); continue; }
            int i = line.IndexOf(" = ", StringComparison.Ordinal); int n = 3; if (i < 0) (i, n) = (line.IndexOf('='), 1); if (i <= 0) continue;
            last = line[..i].Trim().Replace("\\n", "\n"); d[last] = line[Math.Min(line.Length, i + n)..].Trim().Replace("\\n", "\n");
        }
        return d;
    }

    /// <summary>What other languages say and this one does not. A test can demand that this is empty for every language but the first.</summary>
    public static IEnumerable<string> Missing(string code) { var mine = Load(code); return code == Own && mine == null ? [] : All.Select(Load).OfType<Dictionary<string, string>>().SelectMany(d => d.Keys).Concat(code == Own ? [] : Script.AllTexts()).Distinct().Where(k => mine == null || !mine.ContainsKey(k)); }

    static readonly Dictionary<string, DateTime> stamps = []; static double looked;
    /// <summary>At the start: which languages there are, which one this player wants, and whether any lacks something. chosen is empty until the player chose one.</summary>
    internal static void Open(string chosen)
    {
        Font.Keep([.. All]); Use(chosen != "" ? chosen : App.Headless ? Own : Wanted().Select(Best).FirstOrDefault(c => c != null) ?? Own);
        if (App.Shipped) return;
        foreach (var code in All.Skip(1)) if (Missing(code).ToList() is { Count: > 0 } gaps) Log.Warn($"languages/{code}.txt lacks {gaps.Count} text{(gaps.Count > 1 ? "s" : "")}: {string.Join(", ", gaps.Take(6).Select(g => $"\"{Short(g)}\""))}{(gaps.Count > 6 ? " and more" : "")}");
        foreach (var (_, path) in Files()) stamps[path] = File.GetLastWriteTimeUtc(path);
    }
    /// <summary>A file that was saved while the game runs is read again.</summary>
    internal static void Watch()
    {
        if (App.Shipped || stamps.Count == 0 || App.Clock - looked < .5) return;
        looked = App.Clock;
        foreach (var (code, path) in Files()) if (File.GetLastWriteTimeUtc(path) is var time && stamps.GetValueOrDefault(path) != time) { stamps[path] = time; loaded.Remove(code); all = null; told.Clear(); own = Load(Own); now = Load(Now); Ui.Forget(); }
    }
    static string Short(string s) => s.Length > 40 ? s[..40] + "…" : s;

    // ---- which language the player wants
    /// <summary>The language of this game that is closest: "de-AT" finds de, "zh-TW" finds zh-hant, "pt" finds pt-br.</summary>
    static string? Best(string code)
    {
        code = code.ToLowerInvariant().Replace('_', '-');
        if (code is "zh-tw" or "zh-hk" or "zh-mo" || code.StartsWith("zh-hant")) code = "zh-hant"; else if (code.StartsWith("zh")) code = "zh"; else if (code is "nn" or "nb" or "no" && !All.Contains(code)) code = All.Contains("nb") ? "nb" : "no";
        var root = code.Split('-')[0];
        return All.Contains(code) ? code : All.Contains(root) ? root : All.FirstOrDefault(c => c.Split('-')[0] == root);
    }
    static IEnumerable<string> Wanted()
    {
        if (OperatingSystem.IsWindows()) { var name = new char[85]; int n = GetUserDefaultLocaleName(name, name.Length); return n > 1 ? [new string(name, 0, n - 1)] : []; }
        return new[] { "LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG" }.SelectMany(v => (Environment.GetEnvironmentVariable(v) ?? "").Split(':')).Select(v => v.Split('.', '@')[0]).Where(v => v is not ("" or "C" or "POSIX"));
    }
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetUserDefaultLocaleName([Out] char[] name, int length);

    // ---- values and plurals
    static string Fill(string text, string code, ReadOnlySpan<object?> values)
    {
        if (text.Contains(" | "))
        {
            var forms = text.Split(" | "); double? count = null; foreach (var v in values) if (Number(v) is { } n) { count = n; break; }
            int want = Forms(code).Length, which = count is { } c ? Form(code, c) : forms.Length - 1;
            if (forms.Length != want && told.Add($"{code} | {text}")) Log.Warn($"languages/{code}.txt: \"{Short(text)}\" has {forms.Length} forms, but {Name(code)} counts in {want}: {string.Join(" | ", Forms(code))}");
            text = forms[Math.Min(which, forms.Length - 1)];
        }
        if (!text.Contains('{')) return text;
        var b = new StringBuilder(text.Length + 16);
        for (int i = 0; i < text.Length; ++i)
        {
            int end = text[i] == '{' ? text.IndexOf('}', i) : -1; var inside = end > 0 ? text[(i + 1)..end] : ""; int colon = inside.IndexOf(':');
            if (end < 0 || !int.TryParse(colon < 0 ? inside : inside[..colon], out int k) || k < 0 || k >= values.Length) { b.Append(text[i]); continue; }
            b.Append(values[k] is IFormattable f ? f.ToString(colon < 0 ? null : inside[(colon + 1)..], CultureInfo.InvariantCulture) : values[k]?.ToString()); i = end;
        }
        return b.ToString();
    }
    static double? Number(object? v) => v switch { int i => i, float f => f, double d => d, long l => l, uint u => u, short s => s, byte b => b, _ => null };

    /// <summary>The forms a language has for numbers, in the order they stand in a file, each with a number that takes it.</summary>
    internal static string[] Forms(string code) => code.Split('-')[0] switch
    {
        "ja" or "ko" or "zh" or "vi" or "th" or "id" or "ms" or "lo" or "my" => ["any number"],
        "ru" or "uk" or "be" or "sr" or "hr" or "bs" => ["1, 21", "2, 3, 4", "5, 11, 20"],
        "pl" => ["1", "2, 3, 4", "5, 12, 20"],
        "cs" or "sk" => ["1", "2, 3, 4", "0, 5, 20"],
        "lt" => ["1, 21", "2, 9", "0, 10, 11"],
        "lv" => ["0, 10, 11", "1, 21", "2, 9"],
        "ro" => ["1", "0, 2, 19", "20, 100"],
        "sl" => ["1, 101", "2, 102", "3, 4", "0, 5"],
        "he" => ["1", "2", "0, 3, 10"],
        "ar" => ["0", "1", "2", "3 to 10", "11 to 99", "100"],
        _ => ["1", "0, 2, 5"]
    };
    /// <summary>Which form a number takes, as the Unicode consortium lists it for each language.</summary>
    internal static int Form(string code, double count)
    {
        double abs = Math.Abs(count); bool whole = abs == Math.Floor(abs); long n = (long)abs, ten = n % 10, hundred = n % 100; int last = Forms(code).Length - 1;
        switch (code.Split('-')[0])
        {
            case "ja" or "ko" or "zh" or "vi" or "th" or "id" or "ms" or "lo" or "my": return 0;
            case "ru" or "uk" or "be" or "sr" or "hr" or "bs": return !whole ? 1 : ten == 1 && hundred != 11 ? 0 : ten is >= 2 and <= 4 && hundred is < 12 or > 14 ? 1 : 2;
            case "pl": return !whole ? 1 : n == 1 ? 0 : ten is >= 2 and <= 4 && hundred is < 12 or > 14 ? 1 : 2;
            case "cs" or "sk": return whole && n == 1 ? 0 : !whole || n is >= 2 and <= 4 ? 1 : 2;
            case "lt": return whole && ten == 1 && hundred is < 11 or > 19 ? 0 : whole && ten >= 2 && hundred is < 11 or > 19 ? 1 : 2;
            case "lv": return ten == 0 || hundred is >= 11 and <= 19 ? 0 : ten == 1 ? 1 : 2;
            case "ro": return whole && n == 1 ? 0 : !whole || n == 0 || hundred is >= 1 and <= 19 ? 1 : 2;
            case "sl": return hundred == 1 && whole ? 0 : hundred == 2 && whole ? 1 : hundred is 3 or 4 || !whole ? 2 : 3;
            case "he": return whole && n is 1 or 2 ? (int)n - 1 : 2;
            case "ar": return !whole ? 5 : n < 3 ? (int)n : hundred is >= 3 and <= 10 ? 3 : hundred is >= 11 and <= 99 ? 4 : 5;
            case "fr" or "fa" or "hi" or "hy" or "pt" when code != "pt-pt": return abs < 2 && (code != "fa" || abs <= 1) ? 0 : last;
            default: return whole && n == 1 ? 0 : last;
        }
    }
}
