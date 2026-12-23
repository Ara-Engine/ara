using System.Globalization;
namespace Ara.Editor;

/// <summary>One picture taken apart: what each pass of the renderer cost and wrote, and what they all did to the pixel that one clicks.</summary>
static class Frames
{
    static IEnumerator<bool>? taking; static List<Dissection.Pass> all = []; static int picked = -1, output; static Vector2? spot; static Texture? image; static string[] story = []; static bool every;
    public static void Take() { Drop(); taking = Dissection.Taking().GetEnumerator(); }
    public static void Drop() { taking = null; all = []; picked = -1; spot = null; story = []; image?.Free(); image = null; Dissection.Drop(); }
    /// <summary>For every picture of the editor, before it is drawn.</summary>
    public static void Update()
    {
        if (taking == null || taking.MoveNext()) return; taking = null; all = Dissection.Passes;
        if (all.Count == 0) { Skin.Say("This graphics card cannot tell what it did", "circle-x", Skin.Red); return; } Pick(all.Where(p => p.Outputs.Any(o => o.Kept) && p.Draws + p.Dispatches > 0).MaxBy(p => p.Ms)?.Id ?? 0);
    }
    static void Pick(int id) { picked = id; var o = all[id].Outputs; output = Math.Max(0, Array.FindIndex(o, x => x.Kept && !Dissection.Even(x))); Show(); }
    static void Show()
    {
        image?.Free(); image = null; if (output >= all[picked].Outputs.Length || all[picked].Outputs[output] is not { Kept: true } o) return;
        float k = MathF.Min(1, MathF.Min(1280f / o.Wide, 1280f / o.High)); int w = Math.Max(1, (int)(o.Wide * k)), h = Math.Max(1, (int)(o.High * k)); image = Texture.Create(w, h, Dissection.Look(o, w, h), mips: false);
    }
    static void Ask(Vector2 at, float shape)
    {
        spot = at; var view = Ui.Dock ?? new Rect(0, 0, App.Width, App.Height); List<string> lines = []; if (MathF.Abs(view.W / view.H - shape) < .02f) lines.AddRange(Dissection.Who(new Vector2(view.X, view.Y) + at * new Vector2(view.W, view.H), Dissection.Depth(all, at)));
        story = [.. lines, "", .. Dissection.Story(all, at, shape, true)];
    }
    public static void Draw(Rect r)
    {
        if (all.Count == 0)
        {
            Skin.Note(new(r.X, r.Y, r.W, r.H - 54), "layers", taking != null ? "Taking it apart" : "One picture, pass by pass", "What each step of the renderer cost, drew and wrote. A click on a pixel tells what is there, which lamps reach it, and what every step did to it.");
            if (taking == null && Skin.Flat(new Rect(r.Center.X - 80, r.Bottom - 50, 160, 30), "Take one apart", "layers", filled: true)) Take(); return;
        }
        var list = r.CutLeft(MathF.Min(560, r.W * .38f), 10); var top = list.CutTop(34).Shrink(8, 4); if (Skin.Flat(top.CutRight(96, 6), "Take again", "layers")) { Take(); return; } if (Skin.Flat(top.CutRight(54, 6), "All", tip: "Also the ones that cost next to nothing", on: every)) every = !every;
        Ui.Text(string.Create(CultureInfo.InvariantCulture, $"{all.Where(p => p.Parent < 0).Sum(p => p.Ms):0.0} ms, {all.Sum(p => p.Draws)} draws, {Dissection.Many(all.Sum(p => p.Triangles))} triangles"), top, 12.5f, Skin.Dim);
        var rows = all.Where(p => every || p.Ms >= .03 || p.Id == picked).ToList(); double most = all.Where(p => p.Leaf).Max(p => p.Ms) + 1e-6; const float h = 21;
        using (Ui.Scroll(list, "frame passes", rows.Count * h + 6, out var inside))
            for (int i = 0; i < rows.Count; ++i)
            {
                var row = new Rect(inside.X, inside.Y + i * h, inside.W, h); if (row.Bottom < list.Y) continue; if (row.Y > list.Bottom) break; var p = rows[i]; var id = Ui.Id("pass" + p.Id); Ui.Called(id, p.Name); var a = Ui.Press(id, row, false); if (a.Clicked) Pick(p.Id);
                if (p.Id == picked) Ui.Box(row.Shrink(6, 0), Skin.Select, 5); else if (a.Hover) Ui.Box(row.Shrink(6, 0), Color.White.Fade(.04f), 5); if (p.Leaf) Ui.Box(new Rect(row.X + 8, row.Y + 3, (row.W - 16) * (float)(p.Ms / most), h - 6), Skin.Blue.Fade(.18f), 3);
                Ui.Text(p.Name, new Rect(row.X + 14 + p.Depth * 14, row.Y, row.W - 150 - p.Depth * 14, h), 12.5f, p.Leaf ? Skin.Text : Skin.Dim); Ui.Text(Dissection.Many(p.Triangles), new Rect(row.X, row.Y, row.W - 72, h), 11.5f, Skin.Faint, Align.Right); Ui.Text(p.Ms.ToString("0.00", CultureInfo.InvariantCulture), new Rect(row.X, row.Y, row.W - 16, h), 12, Skin.Text, Align.Right);
            }
        var now = all[picked]; var facts = r.CutRight(MathF.Max(330, r.W * .42f), 10); var o = output < now.Outputs.Length ? now.Outputs[output] : null;
        var names = r.CutTop(28); for (int i = 0; i < now.Outputs.Length; ++i) { var name = now.Outputs[i].Name is "" ? now.Outputs[i].Format : now.Outputs[i].Name; float w = Ui.Measure(name, 13) + 20; if (names.W < w && names.W < r.W) names = r.CutTop(28); var b = names.CutLeft(w, 4); if (Skin.Flat(b.Shrink(0, 3), name, on: i == output, filled: i == output)) { output = i; Show(); } }
        if (image != null && o != null)
        {
            var area = r.Shrink(0, 4); float shape = o.Wide / (float)o.High, w = MathF.Min(area.W, area.H * shape); var at = new Rect(area.X, area.Y, w, w / shape); Ui.Image(at, image); var a = Ui.Press(Ui.Id("frame picture"), at, false); if (a.Hover) Ui.Cursor(6);
            if (a.Clicked) Ask((Ui.Mouse - new Vector2(at.X, at.Y)) / new Vector2(at.W, at.H), shape);
            if (spot is { } s) { var c = new Vector2(at.X, at.Y) + s * new Vector2(at.W, at.H); foreach (var (size, ink) in new[] { (3f, Color.Black), (1f, Color.White) }) { Ui.Box(new Rect(c.X - 9, c.Y - size / 2, 18, size), ink); Ui.Box(new Rect(c.X - size / 2, c.Y - 9, size, 18), ink); } }
        }
        else Ui.Text("It wrote nothing that can be shown", r, 12.5f, Skin.Faint, Align.Center);
        string Line(string name, string value) => value == "" ? "" : $"{name}{value}\n";
        var text = Line("", now.Name) + Line("", string.Create(CultureInfo.InvariantCulture, $"{now.Ms:0.000} ms{(now.Beside ? ", beside the others" : "")}")) + Line("draws      ", now.Draws > 0 ? now.Draws.ToString() : "") + Line("compute    ", now.Dispatches > 0 ? now.Dispatches.ToString() : "") + Line("triangles  ", Dissection.Many(now.Triangles)) + Line("pixels     ", now.Pixels > 0 ? string.Create(CultureInfo.InvariantCulture, $"{Dissection.Many(now.Pixels)}, each {now.Over:0.0} times") : "")
            + Line("shaders    ", string.Join(", ", now.Shaders)) + Line("picture    ", o != null ? $"{o.Wide}x{o.High} {o.Format}" : "") + (story.Length > 0 ? "\n" + string.Join('\n', story) : image != null ? "\nClick the picture for the story of a pixel" : "");
        Ui.Box(new Rect(facts.X, facts.Y + 4, facts.W - 8, facts.H - 8), Skin.Well, 8); var body = facts.Shrink(12, 10); body.W -= 8; using var _ = Ui.Scroll(body, "frame facts", Ui.ParagraphHeight(text, body.W - 12, 11.5f, Font.Mono), out var c2); Ui.Paragraph(text, c2, 11.5f, Skin.Text, font: Font.Mono);
    }
}
