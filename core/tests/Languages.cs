using System.Numerics;
using Ara;

static class LanguageTests
{
    static Writing Lay(string s, float px = 100) => Writing.Of(s, Font.Medium, px);

    [Test] static void NumbersPickTheirForm()
    {
        void Is(string code, params (double n, int form)[] all) { foreach (var (n, form) in all) Check.That(Language.Form(code, n) == form, $"{code}: {n} takes form {Language.Form(code, n)}, not {form}"); }
        Is("en", (0, 1), (1, 0), (2, 1), (1.5, 1)); Is("fr", (0, 0), (1, 0), (1.5, 0), (2, 1)); Is("ja", (0, 0), (1, 0), (7, 0));
        Is("ru", (1, 0), (2, 1), (5, 2), (11, 2), (12, 2), (21, 0), (22, 1), (111, 2), (1.5, 1)); Is("pl", (1, 0), (3, 1), (5, 2), (12, 2), (21, 2), (22, 1)); Is("cs", (1, 0), (4, 1), (5, 2), (21, 2));
        Is("ar", (0, 0), (1, 1), (2, 2), (3, 3), (10, 3), (11, 4), (99, 4), (100, 5), (102, 5), (103, 3), (111, 4)); Is("lt", (1, 0), (11, 2), (21, 0), (22, 1)); Is("sl", (1, 0), (2, 1), (3, 2), (5, 3), (101, 0));
    }

    [Test] static void FilesAreReadAsAWriterMeansThem()
    {
        var d = Language.Read(["# a comment", "start = Start here = now", "long = One", "  two", "", "  not this", "{0} = \\n{0}", "=nothing"]);
        Check.That(d["start"] == "Start here = now" && d["long"] == "One\ntwo" && d["{0}"] == "\n{0}" && d.Count == 3, string.Join(" / ", d.Select(p => $"{p.Key}:{p.Value}")));
        Check.That(T("{0} apple | {0} apples", 1) == "1 apple" && T("{0} apple | {0} apples", 7) == "7 apples" && T("{1:0.0} of {0} {2}", "all", 1.5f) == "1.5 of all {2}", "Values and forms");
    }

    /// <summary>Every engine text has the same places for values in every language, and none lacks one.</summary>
    [Test] static void TheEngineSpeaksAllItsLanguagesCompletely()
    {
        Dictionary<string, string> Texts(string name) { using var s = typeof(App).Assembly.GetManifestResourceStream(name)!; return Language.Read(new StreamReader(s).ReadToEnd().Split('\n')); }
        var names = typeof(App).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("language/")).ToList(); var all = names.ToDictionary(n => n, Texts); var keys = all["language/ar"].Keys.ToHashSet();
        static string Places(string s) => string.Concat(System.Text.RegularExpressions.Regex.Matches(s, @"\{\d[^}]*\}").Select(m => m.Value).Order());
        foreach (var (name, texts) in all)
        {
            var off = keys.Except(texts.Keys).Concat(texts.Keys.Except(keys)).ToList(); Check.That(off.Count == 0, $"{name} and Arabic differ in: {string.Join(", ", off)}");
            foreach (var (k, v) in texts) Check.That(v != "" && Places(k) == Places(v), $"{name}: \"{k}\" became \"{v}\"");
        }
    }

    [Test] static void ArabicLettersJoinAndRunFromTheRight()
    {
        var word = Lay("سلام"); float apart = "سلام".Sum(c => Lay(c.ToString()).Width);
        Check.That(word.Right && word.Width < apart * .8f, $"Joined letters are narrower than single ones: {word.Width:0} of {apart:0}");
        Check.That(word.Cells.Length == 4 && word.Cells[0].Left > word.Cells[1].Left && word.Cells[1].Left > word.Cells[2].Left && word.Cells[2].Left > word.Cells[3].Left, "The first letter stands on the right");
        Check.That(word.Letters.Length == 3 && MathF.Abs(word.Cells[1].Left - word.Cells[2].End) < .01f, "Lam and alef are one shape, and the caret can still stand between them");
        Check.That(MathF.Abs(word.Caret(0) - word.Width) < .01f && word.Caret(4) < .01f, $"The caret starts at {word.Caret(0):0} of {word.Width:0} and ends at {word.Caret(4):0}");
        var marked = Lay("بِسْمِ"); Check.That(marked.Cells.Length == 3 && marked.Step(0, 1) == 2 && marked.Step(6, -1) == 4, $"Marks belong to their letters: {marked.Cells.Length} letters");
        foreach (var s in new[] { "مرحبًا بالعالم", "سالم Aurora 42!", "Score: 12 نقطة" }) { var l = Lay(s); foreach (var c in l.Cells) Check.That(l.Hit(c.Back ? c.End - 1 : c.Left + 1) == c.From && l.Hit(c.Back ? c.Left + 1 : c.End - 1) == c.To, $"A click on letter {c.From} of {s} lands on it"); }
    }

    [Test] static void ALineWithBothDirectionsIsInOrder()
    {
        // As the picture shows it from left to right, one digit per character: where each character of the text stands.
        string Order(string s) => string.Join(" ", Lay(s).Cells.OrderBy(c => c.Left).Select(c => c.From));
        Check.That(Order("ab جد 12") == "0 1 2 6 7 5 4 3", $"Left to right with Arabic in it: {Order("ab جد 12")}");
        Check.That(Order("جد ab 12") == "3 4 5 6 7 2 1 0", $"Right to left with Latin in it: {Order("جد ab 12")}");
        Check.That(Order("جد (ab)") == "3 4 5 6 2 1 0" || Order("جد (ab)") == "6 4 5 3 2 1 0", $"Brackets: {Order("جد (ab)")}");
    }

    [Test] static void LinesBreakWhereTheWritingAllowsIt()
    {
        void Try(string text, float width) { float one = Ui.ParagraphHeight("x", 1e5f, 60), high = Ui.ParagraphHeight(text, width, 60); Check.That(MathF.Round(high / one) >= 2 && high / one < 12, $"{text[..8]} takes {high / one:0} lines"); }
        Try("日の出の少し前、あなたは港に着いた。漁師たちは網の支度をしている。", 700); Try("وصلتَ إلى الميناء قبل شروق الشمس بقليل. الصيادون يجهزون شباكهم.", 700); Try("해가 뜨기 조금 전에 항구에 도착했다. 어부들은 그물을 손질한다.", 700);
        var at = Writing.Breaks("港に着いた。漁師「サレム」"); Check.That(at.Contains(1) && !at.Contains(5) && at.Contains(6) && !at.Contains(9) && !at.Contains(12), $"No line starts with a full stop or ends with an opening bracket: {string.Join(" ", at)}");
    }

    class Corner : Component { public int Clicks; public Vector2 Seen; public override void Draw() { if (Ui.Button(new(40, 40, 300, 100), "Corner")) ++Clicks; Seen = Camera.ToScreen(new(-2, 0, 10)) is var p ? new(p.X, p.Y) : default; } }
    [Test] static void TheScreenTurnsAroundInArabic()
    {
        World.Camera(new(0, 0, 0), new(0, 0, 10)); var c = World.Spawn<Corner>(); App.Simulate(.1f, true); float left = c.Seen.X;
        void Click(float x) { Scripted.Load($"At={x}:90@0-0.05,Mouse1@0.1-0.15"); App.Simulate(.3f, true); }
        try
        {
            typeof(Language).GetProperty("RightToLeft")!.SetValue(null, true); App.Simulate(.1f, true);
            Check.That(MathF.Abs(c.Seen.X - (Ui.Width - left)) < 6, $"A place in the world keeps its pixel, {c.Seen.X:0} counted from the right was {left:0} from the left");
            Click(190); Check.That(c.Clicks == 1 && Ui.ToPixels(new(190, 90)).X > App.Width * .85f, "The button of the starting corner is on the right now and still answers");
        }
        finally { typeof(Language).GetProperty("RightToLeft")!.SetValue(null, false); App.Simulate(.05f, true); }
    }
}
