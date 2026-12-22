/// <summary>Everything on the screen: aim, brackets around ships, radar, state of the ship, radio and the last panel.</summary>
static class Display
{
    static readonly Color Ink = "#e6f1fb", Cyan = "#7fd0ff", Red = "#ff6a4a", Amber = "#ffc061"; static float panel;
    static Vector2 At(Vector3 s) => new(s.X, s.Y);

    public static void Draw(bool paused)
    {
        Ui.Theme = new() { Text = Ink, Accent = Cyan, OnAccent = "#04121d", Danger = Red }; panel = Maths.Damp(panel, Mission.Over ? 1 : 0, 5, App.FrameStep); if (paused) return;
        if (Ace.Now is { Watch: > 0 }) { Radio(); return; }
        using (Ui.Fade(1 - panel)) { if (Ace.Now is { } ace) { Marks(ace); Aim(ace); Ship(ace); Radar(ace); Hud.Wounds(ace.Me.Life); } Goals(); Radio(); }
        if (panel > .01f) Panel();
    }

    // Brackets around ships, arrows for those beyond the edge
    static void Marks(Ace ace)
    {
        foreach (var c in Craft.All) if (c != ace.Me && c.Alive) Mark(c.Position, c.Life, c.Team == 2 ? Red : Cyan, c.Name, c.Life == ace.Target, c.Model == Model.Maul ? 11 : 7, ace);
        if (Dreadnought.Now is { Dying: false } big) { if (big.Shielded) foreach (var g in big.Generators) Mark(g.Position, g, Red, "Generator", g == ace.Target, 11, ace); else Mark(big.Core.Position, big.Core, Amber, "Reactor", big.Core == ace.Target, 18, ace); }
        foreach (var m in Missile.All) if (m.Team == 2 && Camera.ToScreen(m.Position) is { Z: > 0 } s) { Ui.Line(At(s) + new Vector2(0, -9), At(s) + new Vector2(8, 6), Amber, 2); Ui.Line(At(s) + new Vector2(8, 6), At(s) + new Vector2(-8, 6), Amber, 2); Ui.Line(At(s) + new Vector2(-8, 6), At(s) + new Vector2(0, -9), Amber, 2); }
        if (Carrier.Now is { } home && Camera.ToScreen(home.Position + new Vector3(0, 90, 0)) is { Z: > 0 } h) { Ui.Text("HALCYON", h.X, h.Y - 26, 18, Cyan.Fade(.8f), Align.Center, Font.Display, 1.5f); Bar(new(h.X - 45, h.Y, 90, 4), home.Life.Share, home.Life.Share < .35f ? Red : Cyan); }
    }
    static void Mark(Vector3 at, Health life, Color color, string name, bool chosen, float size, Ace ace)
    {
        var s = Camera.ToScreen(at); float far = Vector3.Distance(at, ace.Position); if (far > 3600 && !chosen) return; var p = At(s); var screen = Ui.Screen.Shrink(46);
        if (s.Z > 0 && screen.Contains(p))
        {
            float r = Math.Clamp(size * 900 / MathF.Max(1, s.Z), chosen ? 15 : 7, 130), leg = MathF.Min(r * .5f, 14), w = chosen ? 2 : 1.4f; var c = color.Fade(chosen ? 1 : .62f);
            for (int i = 0; i < 4; ++i) { var d = new Vector2(i % 2 == 0 ? 1 : -1, i < 2 ? 1 : -1); var corner = p + d * r; Ui.Line(corner, corner - new Vector2(d.X * leg, 0), c, w); Ui.Line(corner, corner - new Vector2(0, d.Y * leg), c, w); }
            if (!chosen) return; Ui.Text(name, p.X + r + 12, p.Y - r - 4, 20, c, font: Font.Display, spacing: .5f); Ui.Text(far > 1000 ? $"{far / 1000:0.0} km" : $"{far:0} m", p.X + r + 12, p.Y - r + 17, 17, Ink.Fade(.75f), font: Font.Mono); Bar(new(p.X + r + 12, p.Y - r + 42, 74, 3), life.Share, c); if (life.Get<Craft>() is { MaxShield: > 0 } k) Bar(new(p.X + r + 12, p.Y - r + 36, 74, 3), k.Shield / k.MaxShield, Ink);
            if (ace.Lock > 0) { float turn = App.FrameStep * 0 + (1 - ace.Lock) * 140; var lc = ace.Lock >= 1 ? Red : Amber; for (int i = 0; i < 4; ++i) Ui.Arc(p, r + 16 + (1 - ace.Lock) * 40, 2.5f, turn + i * 90 - 18, 36, lc); if (ace.Lock >= 1) Ui.Text("LOCK", p.X, p.Y + r + 22, 20, Red, Align.Center, Font.DisplayBold, 2); }
        }
        else
        {
            // An arrow on a ring around the middle, only for what matters
            if (!chosen && far > 1300) return; var eye = Camera.Main!.Node; var local = Vector3.Transform(at - eye.Position, Quaternion.Conjugate(eye.Rotation)); var d = new Vector2(local.X, -local.Y); d = d.LengthSquared() < 1e-4f ? Vector2.UnitY : Vector2.Normalize(d); var tip = Ui.Screen.Center + d * (chosen ? 330 : 318); var side = new Vector2(-d.Y, d.X); float k = chosen ? 13 : 7; var c = color.Fade(chosen ? 1 : .5f);
            Ui.Line(tip, tip - d * k + side * k * .7f, c, 2.5f); Ui.Line(tip, tip - d * k - side * k * .7f, c, 2.5f);
        }
    }
    static void Aim(Ace ace)
    {
        var nose = Camera.ToScreen(ace.Position + ace.Node.Forward * 900); if (nose.Z <= 0) return; var n = At(nose); var c = ace.Me.Overheated ? Red : Ink;
        foreach (float a in (float[])[0, 90, 180, 270]) { var d = new Vector2(MathF.Cos(a * Maths.Degrees), MathF.Sin(a * Maths.Degrees)); Ui.Line(n + d * 9, n + d * 17, c.Fade(.9f), 2); } Ui.Circle(n, 1.8f, c); Ui.Arc(n, 27, 2.5f, 140, 80, Ink.Fade(.16f)); Ui.Arc(n, 27, 2.5f, 140, 80 * ace.Me.Heat, ace.Me.Overheated ? Red : Amber);
        if (!ace.Demo) { var at = n + ace.Me.Fly.Pointer * new Vector2(1, -1) * 210; if ((at - n).Length() > 14) { Ui.Line(n + Vector2.Normalize(at - n) * 32, at - Vector2.Normalize(at - n) * 7, Cyan.Fade(.22f), 1.5f); Ui.Arc(at, 7, 2, 0, 360, Cyan.Fade(.9f)); } }
        // Shoot here to hit
        if (ace.Target is { } t && ace.Lead != default && Vector3.Distance(t.Position, ace.Position) < 1500 && Camera.ToScreen(ace.Lead) is { Z: > 0 } l) { var p = At(l); bool on = (p - n).Length() < 16; Ui.Arc(p, 11, 2, 0, 360, on ? Amber : Red.Fade(.95f)); Ui.Circle(p, 2.2f, on ? Amber : Red); if (Camera.ToScreen(t.Position) is { Z: > 0 } b && (At(b) - p).Length() > 26) Ui.Line(At(b), p + Vector2.Normalize(At(b) - p) * 12, Red.Fade(.3f), 1.2f); }
    }
    // Darkens the sky behind writing, without an edge
    static void Dim(Rect r) => Ui.Shadow(r, new(0, 0, 0, .5f), 90, 60);
    static void Bar(Rect r, float share, Color color) { Ui.Box(r, new(0, 0, 0, .5f), r.H / 2); if (share > .005f) Ui.Box(new(r.X, r.Y, r.W * Maths.Clamp01(share), r.H), color, r.H / 2); }
    static void Ship(Ace ace)
    {
        var me = ace.Me; float x = 60, y = Ui.Height - 128; Dim(new(-60, y - 20, 560, 200)); Row("SHIELD", me.Shield / me.MaxShield, Cyan, x, y); Row("HULL", me.Life.Share, me.Life.Share < .35f ? Red : Ink, x, y + 34);
        float speed = me.Velocity.Length() * 3.6f; Ui.Text($"{speed:0}", x + 372, y - 10, 54, Ink, Align.Right, Font.Display); Ui.Text("km/h", x + 380, y + 18, 18, Ink.Fade(.6f)); Bar(new(x, y + 74, 372, 5), me.Fly.Throttle, me.Fly.Throttle > 1.01f ? Amber : Ink.Fade(.75f));
        x = Ui.Width - 60; Dim(new(Ui.Width - 260, y - 20, 400, 200)); Ui.Text("MISSILES", x, y - 6, 18, Ink.Fade(.65f), Align.Right, Font.Display, 1.5f); for (int i = 0; i < 8; ++i) Ui.Box(new(x - 12 - i * 19, y + 22, 9, 28), i < me.Missiles ? Ink : Ink.Fade(.16f), 3); if (Mission.Reserve > 0) Ui.Text(Mission.Reserve == 1 ? "1 ship in reserve" : $"{Mission.Reserve} ships in reserve", x, y + 62, 18, Ink.Fade(.6f), Align.Right);
        if (me.Overheated) Ui.Text("GUNS TOO HOT", Ui.Width / 2, Ui.Height * .62f, 24, Red, Align.Center, Font.DisplayBold, 2); if (me.Life.Share < .35f && Time.Now % .8 < .5) Ui.Text("HULL CRITICAL  ·  FLY PAST A HANGAR FOR REPAIRS", Ui.Width / 2, Ui.Height * .66f, 22, Red, Align.Center, Font.Display, 1.5f);
        static void Row(string name, float share, Color c, float x, float y) { Ui.Text(name, x, y, 18, Ink.Fade(.65f), font: Font.Display, spacing: 1.5f); for (int i = 0; i < 20; ++i) Ui.Box(new(x + 74 + i * 9, y + 3, 6, 15), share * 20 > i ? c.Fade(share * 20 > i + 1 ? 1 : .55f) : Ink.Fade(.14f), 1.5f); }
    }
    // Seen from behind the ship: forward is up, height above or below is a stem
    static void Radar(Ace ace)
    {
        var mid = new Vector2(Ui.Width / 2, Ui.Height - 104); const float wide = 132, tall = 62, reach = 2600; Ui.Glass(Rect.Around(mid, wide * 2 + 34, tall * 2 + 30), new(.02f, .05f, .08f, .42f), 22); foreach (float k in (float[])[1, .5f]) { Vector2 last = default; for (int i = 0; i <= 48; ++i) { float a = i * MathF.Tau / 48; var p = mid + new Vector2(MathF.Cos(a) * wide, MathF.Sin(a) * tall) * k; if (i > 0) Ui.Line(last, p, Cyan.Fade(k == 1 ? .4f : .16f), 1.2f); last = p; } } Ui.Line(mid + new Vector2(0, -tall), mid + new Vector2(0, tall), Cyan.Fade(.12f)); Ui.Line(mid - new Vector2(wide, 0), mid + new Vector2(wide, 0), Cyan.Fade(.12f));
        Ui.Line(mid + new Vector2(0, -6), mid + new Vector2(5, 5), Ink, 2); Ui.Line(mid + new Vector2(0, -6), mid + new Vector2(-5, 5), Ink, 2); var turn = Quaternion.Conjugate(ace.Node.Rotation);
        void Dot(Vector3 at, Color c, float r) { var d = Vector3.Transform(at - ace.Position, turn) / reach; float l = d.Length(); if (l > 1) d /= l; float k = MathF.Sqrt(l > 1 ? 1 : l) / MathF.Max(1e-3f, MathF.Min(1, l)); d *= k; var foot = mid + new Vector2(d.X * wide, -d.Z * tall); var p = foot - new Vector2(0, d.Y * 44); Ui.Line(foot, p, c.Fade(.45f), 1.2f); Ui.Circle(p, r, c.Fade(l > 1 ? .5f : 1)); }
        if (Carrier.Now is { } home) Dot(home.Position, Cyan, 6); if (Dreadnought.Now is { Dying: false } big) Dot(big.Position, Red, 7); foreach (var c in Craft.All) if (c != ace.Me && c.Alive) Dot(c.Position, c.Life == ace.Target ? Amber : c.Team == 2 ? Red : Cyan, c.Model == Model.Maul ? 4.4f : 3); foreach (var m in Missile.All) if (m.Team == 2) Dot(m.Position, Amber, 2);
    }
    static void Goals()
    {
        float y = 44; Dim(new(-60, -40, 520, 180)); Ui.Text(Mission.Goal, 60, y, 34, Ink, font: Font.Display, spacing: .5f); y += 46; if (Dreadnought.Now is { Dying: false } big) { Ui.Text(big.Shielded ? $"{big.Generators.Count} of 4 generators" : "Reactor", 60, y, 20, Ink.Fade(.75f)); if (!big.Shielded) Bar(new(160, y + 9, 220, 6), big.Core.Share, Amber); Ui.Text("Main gun", 60, y + 30, 20, Ink.Fade(.75f)); Bar(new(160, y + 39, 220, 6), big.Charge, Red); } else if (Craft.All.Count(c => c.Team == 2) is > 0 and var n) Ui.Text($"{n} raiders", 60, y, 20, Ink.Fade(.75f));
        y = 48; foreach (var (text, color, at) in Mission.Feed) { float k = 1 - Maths.Smooth(5, 6.5f, (float)(Time.Now - at)); if (k <= 0) continue; Ui.Text(text, Ui.Width - 60, y, 19, color.Fade(k), Align.Right); y += 28; }
    }
    static void Radio()
    {
        float y = 128; foreach (var (who, what, at) in Mission.Radio) { float age = (float)(Time.Now - at), k = Maths.Smooth(0, .25f, age) * (1 - Maths.Smooth(6.5f, 7.5f, age)); if (k <= 0) continue; float w = Ui.Measure(what, 22) + 110; var band = new Color(0, .01f, .02f, .5f * k); Ui.Shade(new(Ui.Width / 2 - w / 2 - 80, y - 2, w / 2 + 80, 34), default, band); Ui.Shade(new(Ui.Width / 2, y - 2, w / 2 + 80, 34), band, default); Ui.Text(who.ToUpperInvariant(), Ui.Width / 2 - w / 2 + 92, y + 4, 18, Cyan.Fade(k), Align.Right, Font.DisplayBold, 1.2f); Ui.Text(what, Ui.Width / 2 - w / 2 + 106, y, 22, Ink.Fade(k)); y += 34; }
    }
    static void Panel()
    {
        using var _ = Ui.Fade(panel); bool won = Mission.Won; Ui.Shade(new(0, 0, 980, Ui.Height), new(0, .01f, .02f, .8f), default); float x = 110, y = Ui.Height / 2 - 220; Ui.Text(Mission.Verdict, x, y, 74, Ink, font: Font.Display); Ui.Text(won ? "The belt is quiet again." : "The raiders own the belt now.", x, y + 88, 26, Ink.Fade(.7f)); y += 160;
        foreach (var (name, value) in ((string, string)[])[("Time", $"{(int)Mission.Took / 60}:{(int)Mission.Took % 60:00}"), ("Shot down by you", $"{Mission.Kills}"), ("Halcyon", Carrier.Now is { } c ? $"{c.Life.Share * 100:0} %" : "lost")]) { Ui.Text(name, x, y, 26, Ink.Fade(.7f)); Ui.Text(value, x + 520, y - 4, 36, Ink, Align.Right, Font.Display); Ui.Box(new(x, y + 42, 520, 1), Ink.Fade(.14f)); y += 54; }
        y += 26; if (Ui.Button(new(x, y, 200, 58), "Again", strong: true)) App.Restart(); if (Ui.Button(new(x + 216, y, 170, 58), "Quit")) App.Quit();
    }
}
