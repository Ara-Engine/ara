namespace Ara;

/// <summary>Pieces that many games show while playing: a compass, a crosshair with hit marks, where a blow came from, key prompts and marks in the world.
/// Call them from Draw. They use Ui.Theme.</summary>
public static class Hud
{
    static readonly List<(Vector3 from, float amount, double at)> blows = []; static double hitAt = -9, killAt = -9; static float low;
    /// <summary>A shot landed. The next crosshairs show it.</summary>
    public static void Hit(bool dead = false) { if (dead) killAt = App.Clock; else hitAt = App.Clock; }
    /// <summary>Something hurt the player from there.</summary>
    public static void Hurt(Vector3 from, float amount) { blows.RemoveAll(b => App.Clock - b.at > 2); blows.Add((from, amount, App.Clock)); }
    /// <summary>Forget old marks, when a level starts again.</summary>
    public static void Clear() { blows.Clear(); hitAt = killAt = -9; low = 0; }

    static readonly float[] frames = new float[120]; static (string name, float ms)[] passes = []; static double passesAt; static App.FrameStats stats;
    /// <summary>Frame times and what takes them. App.ShowStats draws it.</summary>
    internal static void Stats()
    {
        frames[Time.Frame % frames.Length] = App.FrameStep * 1000;
        if (App.Clock - passesAt > .5) { passesAt = App.Clock; stats = App.Stats; passes = [.. App.Passes.Where(p => p.gpu > .05f && p.name != "GPU Frame").Take(12).Select(p => (p.name, p.gpu))]; }
        using var straight = Ui.AsIs(Ui.Screen); Ui.Layer = 3; var box = new Rect(Ui.Width - 372, 12, 360, 196 + passes.Length * 19); Ui.Box(box, "#0b0e12d8", 8); var r = box.Shrink(16, 12); var s = stats;
        Ui.Text($"{1 / App.FrameTime:0}", r.X, r.Y, 34, Color.White, font: Font.Display); Ui.Text("frames a second", r.X + 62, r.Y + 14, 15, "#9aa4b0");
        Ui.Text($"{App.Width} × {App.Height}", r.Right, r.Y + 14, 15, "#9aa4b0", Align.Right); r.CutTop(46);
        var graph = r.CutTop(44); for (int i = 0; i < frames.Length; ++i)
        {
            float ms = frames[(Time.Frame + 1 + i) % frames.Length], h = Maths.Clamp01(ms / 50) * graph.H;
            Ui.Box(new(graph.X + i * graph.W / frames.Length, graph.Bottom - h, graph.W / frames.Length - .6f, h), ms < 17.5f ? "#5cc48a" : ms < 34 ? "#e0b050" : "#e0604c");
        }
        void Row(string name, string value, Color? color = null) { var row = r.CutTop(19); Ui.Text(name, row, 15, color ?? "#c8d0d8"); Ui.Text(value, row, 15, color ?? "#c8d0d8", Align.Right, Font.Mono); }
        r.CutTop(8); Row("Processor / graphics", $"{s.Cpu:0.0} / {s.Gpu:0.0} ms", Color.White); Row("Objects / lights / bodies", $"{s.Objects} / {s.Lights} / {s.Bodies}"); Row("Graphics memory", $"{s.Memory >> 20} MB"); r.CutTop(6);
        foreach (var (name, ms) in passes) Row(name, $"{ms:0.00}", "#8d97a3");
        Ui.Layer = 0;
    }

    /// <summary>The way the camera looks, in degrees.</summary>
    static float Yaw => Camera.Main is { } c ? MathF.Atan2(c.Node.Forward.X, c.Node.Forward.Z) / Maths.Degrees : 0;
    static float Wrap(float d) => (d % 360 + 540) % 360 - 180;

    /// <summary>A strip along the top with the directions and marks for places: a point, an icon, a colour, and whether to write how far it is.</summary>
    public static void Compass(IEnumerable<(Vector3 at, string icon, Color color, bool far)>? marks = null, float y = 40, float wide = 640)
    {
        using var straight = Ui.AsIs(Ui.Screen); // east stays on the right in every language
        const float per = 5.2f; float x = Ui.Width / 2, yaw = Yaw; var ink = Ui.Theme.Text;
        float Dim(float o) => Maths.Smooth(wide / 2, wide / 2 - 120, MathF.Abs(o));
        Ui.Shade(new(x - wide / 2, y - 22, wide / 2, 44), default, new(0, 0, 0, .34f)); Ui.Shade(new(x, y - 22, wide / 2, 44), new(0, 0, 0, .34f), default);
        for (int a = 0; a < 360; a += 15)
        {
            float o = Wrap(a - yaw) * per, k = Dim(o); if (k <= 0) continue;
            string? name = a switch { 0 => "N", 45 => "NE", 90 => "E", 135 => "SE", 180 => "S", 225 => "SW", 270 => "W", 315 => "NW", _ => null };
            if (name != null) Ui.Text(name = Language.Say(name), x + o, y - 15, name.Length == 1 ? 27 : 19, ink.Fade(k * (name.Length == 1 ? 1 : .7f)), Align.Center, Font.Display); else Ui.Box(new(x + o - 1, y - 5, 2, 10), ink.Fade(k * .55f), 1);
        }
        if (marks == null || Camera.Main is not { } eye) return;
        foreach (var (at, icon, color, far) in marks)
        {
            var d = (at - eye.Position).Flat(); float o = Math.Clamp(Wrap(MathF.Atan2(d.X, d.Z) / Maths.Degrees - yaw) * per, -wide / 2, wide / 2), k = MathF.Max(.4f, Dim(o));
            Ui.Icon(icon, Rect.Around(new(x + o, y + 34), 26, 26), 24, color.Fade(k)); if (far) Ui.Text(Far(d.Length()), x + o, y + 49, 18, color.Fade(k * .9f), Align.Center);
        }
    }
    static string Far(float metres) => metres < 995 ? Language.Say("{0:0} m", metres) : Language.Say("{0:0.0} km", metres / 1000);

    /// <summary>A mark on a place in the world. It stays at the edge of the screen when the place is out of view.</summary>
    public static void Mark(Vector3 at, string icon, Color color, bool far = true, string? label = null)
    {
        if (Camera.Main is not { } eye) return; using var straight = Ui.AsIs(Ui.Screen);
        var local = Vector3.Transform(at - eye.Position, Quaternion.Conjugate(eye.Node.Rotation)); float tan = MathF.Tan(eye.Fov * .5f * Maths.Degrees), k = Ui.Height / 2 / tan;
        var p = new Vector2(local.X, -local.Y) / MathF.Max(.05f, MathF.Abs(local.Z)) * k; var room = new Vector2(Ui.Width / 2 - 70, Ui.Height / 2 - 110);
        if (local.Z < 0) p = p.LengthSquared() < 1 ? new(0, room.Y) : p * 1e3f; float over = MathF.Max(MathF.Abs(p.X) / room.X, MathF.Abs(p.Y) / room.Y); bool off = over > 1; if (off) p /= over;
        var c = Ui.Screen.Center + p; Ui.Circle(c, 19, new(0, 0, 0, .35f)); Ui.Icon(icon, Rect.Around(c, 24, 24), 22, color);
        if (off) { var way = Vector2.Normalize(p); var side = new Vector2(-way.Y, way.X); var tip = c + way * 34; Ui.Line(tip, tip - way * 9 + side * 9, color, 3); Ui.Line(tip, tip - way * 9 - side * 9, color, 3); }
        else { if (label != null) Ui.Text(label, c.X, c.Y - 46, 20, color, Align.Center); if (far) Ui.Text(Far(local.Length()), c.X, c.Y + 22, 18, color.Fade(.9f), Align.Center); }
    }

    /// <summary>How much life something has left, as a bar over it: Hud.Life(node.Position + Vector3.UnitY * 2, health.Share). Its colour goes from good to danger unless you give one.
    /// wide is in interface units.</summary>
    public static void Life(Vector3 at, float share, float wide = 44, Color? color = null)
    {
        var p = Camera.ToScreen(at); if (p.Z <= 0 || p.X < -wide || p.X > Ui.Width + wide || p.Y < -20 || p.Y > Ui.Height + 20) return;
        float high = MathF.Max(5, wide * .1f); var r = new Rect(p.X - wide / 2, p.Y - high, wide, high); share = Maths.Clamp01(share); var t = Ui.Theme;
        Ui.Box(new(r.X - 1.5f, r.Y - 1.5f, r.W + 3, r.H + 3), new(0, 0, 0, .62f), 2.5f);
        if (share > 0) Ui.Box(new(r.X, r.Y, MathF.Max(2, r.W * share), r.H), color ?? (share > .5f ? Color.Mix("#e8c04a", "#8fd05a", share * 2 - 1) : Color.Mix(t.Danger, "#e8c04a", share * 2)), 1.5f);
    }

    /// <summary>Four lines around the centre that open with the spread, given in degrees, and marks for hits.</summary>
    public static void Crosshair(float spread, float shown = 1, bool dot = true)
    {
        var c = Ui.Screen.Center; float fov = Camera.Main?.Fov ?? 60, gap = 5 + MathF.Tan(spread * Maths.Degrees) / MathF.Tan(fov * .5f * Maths.Degrees) * Ui.Height / 2; var ink = Ui.Theme.Text;
        if (shown > .01f)
        {
            foreach (var (x, y) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)]) { var a = c + new Vector2(x, y) * gap; Ui.Line(a, a + new Vector2(x, y) * 13, Color.Black.Fade(.45f * shown), 5); Ui.Line(a, a + new Vector2(x, y) * 12, ink.Fade(.95f * shown), 2.2f); }
            if (dot) { Ui.Circle(c, 2.6f, Color.Black.Fade(.45f * shown)); Ui.Circle(c, 1.6f, ink.Fade(shown)); }
        }
        float hit = Maths.Clamp01(1 - (float)(App.Clock - hitAt) / .22f), kill = Maths.Clamp01(1 - (float)(App.Clock - killAt) / .5f), k = MathF.Max(hit, kill); if (k <= 0) return;
        var color = (kill > 0 ? Ui.Theme.Danger : ink).Fade(MathF.Min(1, k * 1.6f)); float r = 11 + (1 - k) * 5;
        foreach (var (x, y) in ((int, int)[])[(1, 1), (-1, 1), (1, -1), (-1, -1)]) { var w = new Vector2(x, y) * .7071f; Ui.Line(c + w * r, c + w * (r + (kill > 0 ? 16 : 12)), color, kill > 0 ? 3.4f : 2.6f); }
    }

    /// <summary>Arcs that show where blows came from, and edges that darken and redden as life runs out.</summary>
    public static void Wounds(Health of)
    {
        low = Maths.Damp(low, Maths.Smooth(.6f, .05f, of.Share), 6, App.FrameStep); Mix.LowHealth.Blend(of.Dead ? .6f : MathF.Round(Maths.Smooth(.42f, .1f, of.Share), 1), .3f); float beat = .85f + .15f * MathF.Sin((float)App.Clock * 6);
        if (low > .01f) { float a = low * beat, w = Ui.Width * .3f, h = Ui.Height * .34f; var red = new Color(.30f, .01f, .0f, .62f * a); Ui.Shade(new(0, 0, w, Ui.Height), red, default); Ui.Shade(new(Ui.Width - w, 0, w, Ui.Height), default, red); Ui.Box(new(0, 0, Ui.Width, h), red, 0, default(Color)); Ui.Box(new(0, Ui.Height - h, Ui.Width, h), default, 0, red); }
        if (Camera.Main is not { } eye) return;
        foreach (var (from, amount, at) in blows)
        {
            float k = 1 - (float)(App.Clock - at) / 1.4f; if (k <= 0) continue;
            var d = (from - eye.Position).Flat(); float a = Wrap(MathF.Atan2(d.X, d.Z) / Maths.Degrees - Yaw); Ui.Arc(Ui.Screen.Center, 190, 11, a - 19, 38, Ui.Theme.Danger.Fade(MathF.Min(1, k * 1.6f) * Maths.Clamp01(.45f + amount / 40)));
        }
    }

    /// <summary>A key cap and what it does. Returns how wide it is. Align.Center puts it around x.</summary>
    public static float Prompt(string action, string text, float x, float y, Align align = Align.Center, float shown = 1)
    {
        if (shown < .01f) return 0; var t = Ui.Theme; string key = Input.Keys(action); text = Language.Quiet(text).ToString(); const float high = 40; float cap = MathF.Max(high, Ui.Measure(key, 22, t.Strong) + 24), all = cap + 14 + Ui.Measure(text, 25, t.Font);
        if (align == Align.Center) x -= all / 2; else if (align == Align.Right) x -= all;
        using (Ui.Fade(shown))
        {
            Ui.Shadow(new(x, y, all, high), new(0, 0, 0, .5f), 26, 12); var r = new Rect(x, y, cap, high); Ui.Box(r, new(.05f, .055f, .06f, .72f), 8); Ui.Outline(r, t.Text.Fade(.75f), 2, 8); Ui.Text(key, r, 22, t.Text, Align.Center, t.Strong);
            Ui.Text(text, new Rect(x + cap + 14, y, all, high), 25, t.Text);
        }
        return all;
    }
}
