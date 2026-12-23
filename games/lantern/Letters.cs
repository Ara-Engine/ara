/// <summary>Letters and small signs on the screen, in whole pixels so they are as sharp as the art.</summary>
static class Letters
{
    // Every letter of letters.png and how many pixels wide it is
    const string All = "A5B5C5D5E5F5G5H5I3J5K5L5M5N5O5P5Q5R5S5T5U5V5W5X5Y5Z505132535455565758595.1,2!1?5'1-3:1/5+3";
    static readonly Sheet? font = Sheet.Load("letters.png@6x8"), signs = Sheet.Load("signs.png@12x14");
    /// <summary>One pixel of the art on the screen.</summary>
    public static float Pixel => MathF.Max(1, MathF.Round(Ui.Height * Ui.Scale / 270)) / Ui.Scale;
    static float Snap(float v) => MathF.Round(v * Ui.Scale) / Ui.Scale;
    static int Of(char c) { c = char.ToUpperInvariant(c); for (int i = 0; i < All.Length; i += 2) if (All[i] == c) return i / 2; return -1; }
    public static float Width(ReadOnlySpan<char> text) { int w = 0; foreach (char c in text) w += Of(c) is >= 0 and var i ? All[i * 2 + 1] - '0' + 1 : 4; return w * Pixel; }
    /// <summary>align 0 begins at x, .5 is around it, 1 ends there.</summary>
    public static void Write(ReadOnlySpan<char> text, float x, float y, Color color, float align = 0)
    {
        float p = Pixel; x = Snap(x - Width(text) * align); y = Snap(y); var dark = new Color(.02f, .02f, .06f, color.A * .8f);
        for (int pass = 0; pass < 2; ++pass)
        {
            float at = x; foreach (char c in text) { int i = Of(c); if (i < 0) { at += 4 * p; continue; } Ui.Image(new(at + (1 - pass) * p, y + (1 - pass) * p, 6 * p, 8 * p), font, i, pass == 0 ? dark : color); at += (All[i * 2 + 1] - '0' + 1) * p; }
        }
    }
    /// <summary>0 to 3 a flame, 4 a flame that is out, 5 a seed.</summary>
    public static void Sign(int sign, float x, float y, Color? tint = null) => Ui.Image(new(Snap(x), Snap(y), 12 * Pixel, 14 * Pixel), signs, sign, tint);
}
