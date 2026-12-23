/// <summary>Warmth, the sack, the day, words and menus. Everything small and at the edges.</summary>
sealed class Hud : Component
{
    static readonly Color Ink = "#f4efe4", Warm = "#ffb060", Cold = "#9fd4ff", Ground = "#0c0f13";
    static string banner = "", under = "", tip = ""; static double bannerAt = -99, tipAt = -99, tipEnd = -99; public static float Dark; public static double Struck = -99, Ended = -99; float warmth = 100, frost, ring, panel; PauseMenu menu = null!;

    public static void Banner(string title, string line) { banner = title; under = line; bannerAt = Time.Now; }
    public static void Tip(string text, float seconds = 4.5f) { if (tip != text || Time.Now > tipEnd) tipAt = Time.Now; tip = text; tipEnd = Time.Now + seconds; Sound.Play("engine/sounds/ui_move", .4f); }
    /// <summary>To black, do something there, and back.</summary>
    public static void Black(float down, float up, Action then) => World.Tween(down, k => Dark = k, Ease.InOut, () => { then(); World.Tween(up, k => { if (!Game.Lost) Dark = 1 - k; }, Ease.InOut); });

    public override void Start()
    {
        Ara.Hud.Clear(); bannerAt = tipAt = tipEnd = Struck = Ended = -99; Ui.Theme = new() { Text = Ink, Accent = Warm, OnAccent = "#20130a", Shade = "#000000c0", Fill = "#ffffff22" }; Dark = 1; World.Tween(Game.Title ? 2.5f : 1.6f, k => { if (!Game.Busy) Dark = 1 - k; });
        menu = Node.Add<PauseMenu>(m => { m.Title = "Burrow"; m.Restart = () => Game.Fresh(); m.Switched += on => { if (on) Game.Remember(); }; });
    }
    public override void Frame() { menu.Allowed = !Game.Title && !Game.Busy; if (!Game.Title && !Game.Won && !Game.Lost) App.MouseLook = !menu.Open; }

    public override void Draw()
    {
        float dt = App.FrameStep;
        if (Game.Title) Title();
        else if (Digger.Me is { } me && !Game.Watched && !Game.Lost)
        {
            Edges(me, dt); if (!menu.Open && !Game.Busy) { Middle(me); Listening(me, dt); Life(me, dt); Sack(me); Day(); Hints(me); }
        }
        if (Dark > 0) { Ui.Layer = 1; Ui.Box(Ui.Screen, new(.012f, .014f, .02f, Dark)); }
        Ui.Layer = 2; if (!Game.Title && !menu.Open && !Game.Lost && Ended < 0) { Announce(); Tips(); } panel = Maths.Damp(panel, Ended > 0 && Time.Now - Ended > 1.2 ? 1 : 0, 5, dt); if (panel > .01f && (Game.Won || Game.Lost)) Over(); Ui.Layer = 0;
    }

    // ---- while playing
    void Edges(Digger me, float dt)
    {
        frost = Maths.Damp(frost, Maths.Smooth(62, 8, me.Warmth) * .9f + me.Chill * .2f, 2.5f, dt); if (frost > .01f) Ui.Image(Ui.Screen, Kit.Frost, Color.White.Fade(MathF.Min(1, frost)));
        float blow = Maths.Smooth(.7f, 0, (float)(Time.Now - Struck)); if (blow > 0) foreach (int s in (int[])[0, 1]) { var r = new Rect(s * Ui.Width * .7f, 0, Ui.Width * .3f, Ui.Height); Color a = new(.6f, .03f, .02f, blow * .5f), b = new(.6f, .03f, .02f, 0); Ui.Shade(r, s == 0 ? a : b, s == 0 ? b : a); }
    }
    static void Middle(Digger me)
    {
        var c = Ui.Screen.Center; Ui.Circle(c, 3.6f, Color.Black.Fade(.35f)); Ui.Circle(c, 2.4f, Ink.Fade(.9f));
        float y = c.Y + 26; for (int i = me.Found.Count - 1; i >= 0; --i) { var (text, color, at) = me.Found[i]; float age = (float)(Time.Now - at), k = Maths.Smooth(0, .12f, age) * Maths.Smooth(2, 1.4f, age); if (k <= 0) continue; Ui.Text(text, c.X + 44, y - Maths.Smooth(0, 2, age) * 14, 25, color.Fade(k), font: Font.Strong); y += 32; }
        if (me.Offer is not { } o) return; if (o.act != null) Ara.Hud.Prompt("Use", o.text, c.X, Ui.Height * .66f); else Ui.Text(o.text, c.X, Ui.Height * .66f + 8, 23, Ink.Fade(.72f), Align.Center);
    }
    /// <summary>Where the nearest sleeping ember is, if any is left.</summary>
    public static Vector3? Nearest(Vector3 from) => Ember.All.Count == 0 ? null : Ember.All.MinBy(e => Vector3.Distance(e.Position, from))!.Position;
    /// <summary>What one hears in the ground: a ring around the middle, ahead is up.</summary>
    void Listening(Digger me, float dt)
    {
        ring = Maths.Damp(ring, me.Listening > 0 ? 1 : 0, 6, dt); if (ring < .01f) return; var c = Ui.Screen.Center; const float r = 205; using var fade = Ui.Fade(ring);
        float wave = me.Heard; for (int i = 0; i < 3; ++i) { float t = wave - i * .28f; if (t is > 0 and < 1.6f) Ui.Arc(c, 30 + t * 330, 2.5f, 0, 360, Ink.Fade(.6f * (1 - t / 1.6f))); } Ui.Arc(c, r, 9, 0, 360, Ground.Fade(.28f)); Ui.Arc(c, r, 2, 0, 360, Ink.Fade(.45f));
        void Mark(Vector3 at, string icon, Color color, bool big)
        {
            var d = at - me.Position; float a = MathF.Atan2(d.X, d.Z) - me.View.Yaw * Maths.Degrees, down = d.Y; var dir = new Vector2(MathF.Sin(a), -MathF.Cos(a)); if (d.Flat().Length() < 2) dir = new(0, down < 0 ? 1 : -1); var p = c + dir * r; float beat = big ? .5f + .5f * MathF.Sin((float)Time.Now * Maths.Lerp(11, 2.5f, Maths.Clamp01(d.Length() / 80))) : 0;
            Ui.Circle(p, 27, Ground.Fade(.62f)); if (big) Ui.Shadow(Rect.Around(p, 30, 30), color.Fade(.35f + .4f * beat), 30, 15, true); Ui.Icon(icon, Rect.Around(p, 40, 40), big ? 36 + beat * 3 : 25, color); var q = c + dir * (r + 58); string far = $"{d.Length():0} m"; float w = Ui.Measure(far, big ? 23 : 19, Font.Strong); bool tilt = MathF.Abs(down) > 3; if (tilt) w += 24; Ui.Shadow(Rect.Around(q, w, 20), Ground.Fade(.6f), 26, 10);
            float x = q.X - w / 2; if (tilt) { Ui.Icon(down < 0 ? "arrow-down" : "arrow-up", new(x - 4, q.Y - 12, 24, 24), 21, color); x += 24; } Ui.Text(far, x, q.Y - 14, big ? 23 : 19, color, font: Font.Strong);
        }
        if (Vector3.Distance(me.Position, Home.Room) > 16) Mark(Home.Room, "house", Ink.Fade(.75f), false); if (Game.Now.Carried.Count + Game.Now.Burning.Count > 0) Mark(Land.Furnace, "heater", Game.Now.Carried.Count > 0 ? Warm : Ink.Fade(.75f), Ember.All.Count == 0); if (Nearest(me.Position) is { } e) Mark(e, "flame", Warm, true);
    }
    void Life(Digger me, float dt)
    {
        warmth = Maths.Damp(warmth, me.Warmth, 7, dt); float k = warmth / 100, low = Maths.Smooth(32, 12, warmth), beat = low * (.5f + .5f * MathF.Sin((float)Time.Now * 7)), x = 56, y = Ui.Height - 84; var color = Color.Mix(Cold, Warm, Maths.Smooth(.15f, .6f, k));
        Ui.Shadow(new(x, y, 300, 34), Ground.Fade(.5f), 46, 17); Ui.Icon(me.Chill > .5f ? "snowflake" : "flame", new(x - 4, y - 4, 40, 40), 33 + beat * 5, me.Chill > .5f ? Cold : color); var bar = new Rect(x + 46, y + 11, 250, 10); Ui.Box(bar, Ink.Fade(.18f), 5); if (k > .02f) Ui.Box(new(bar.X, bar.Y, MathF.Max(10, bar.W * k), bar.H), color, 5);
        float deep = Land.Below(me.Position); if (deep > 1.5f && Vector3.Distance(me.Position, Home.Room) > 7) Ui.Text($"{deep:0} m below the snow", x + 46, y - 22, 20, Ink.Fade(.7f), font: Font.Medium);
    }
    static void Sack(Digger me)
    {
        var now = Game.Now; float x = Ui.Width - 56, y = Ui.Height - 80; void One(string icon, float n, Color c, string? of = null) { string s = ((int)n).ToString() + of; float w = Ui.Measure(s, 27, Font.Strong); x -= w; Ui.Text(s, x, y - 4, 27, n >= 1 ? Ink : Ink.Fade(.4f), font: Font.Strong); x -= 36; Ui.Icon(icon, new(x, y - 2, 30, 30), 25, n >= 1 ? c : c.Fade(.4f)); x -= 26; }
        float wide = 420; Ui.Shadow(new(Ui.Width - 56 - wide, y - 4, wide, 34), Ground.Fade(.5f), 46, 17); One("shovel", now.Soil, "#c9a27a"); One("gem", now.Iron, "#c3ccd4", now.Pick == 1 ? $"/{Game.Price}" : null); One("gem", now.Copper, "#e08a55", now.Pick == 0 ? $"/{Game.Price}" : null); One("gem", now.Coal, "#8e8a94");
    }
    /// <summary>The day as a line from dawn to dawn, and below it the five embers.</summary>
    static void Day()
    {
        var now = Game.Now; const float wide = 380; float x = Ui.Width / 2 - wide / 2, y = 52, at = (float)((now.Hours - 6) % 24 / 24); at = at < .5f ? at * 1.3684f : .6842f + (at - .5f) * .6316f; bool night = at > .6842f; // the night passes twice as fast
        Ui.Shadow(new(x, 30, wide, 60), Ground.Fade(.45f), 60, 30); float split = x + wide * .6842f; Ui.Box(new(x, y, split - x - 3, 5), Warm.Fade(night ? .25f : .4f), 2.5f); Ui.Box(new(split + 3, y, x + wide - split - 3, 5), Cold.Fade(night ? .45f : .28f), 2.5f);
        var p = new Vector2(x + wide * at, y + 2.5f); Ui.Circle(p, 17, Ground.Fade(.75f)); Ui.Icon(night ? "moon" : "sun", Rect.Around(p, 30, 30), 24, night ? Cold : Warm); Ui.Text($"Day {Math.Min(Game.Days, now.Day)} of {Game.Days}", x - 22, y - 12, 22, Ink.Fade(.85f), Align.Right, Font.Medium);
        for (int i = 0; i < 5; ++i) { bool burns = i < now.Burning.Count, have = i < now.Burning.Count + now.Carried.Count; var q = new Vector2(x + wide + 34 + i * 30, y + 3); if (burns) Ui.Shadow(Rect.Around(q, 18, 18), Warm.Fade(.55f), 16, 9, true); Ui.Icon("flame", Rect.Around(q, 28, 28), have ? 25 : 22, burns ? Warm : have ? "#ff7a3c" : Ink.Fade(.35f)); }
    }
    static readonly (string id, string action, string what, Func<Digger, bool> when)[] lessons =
    [
        ("dig", "Dig", "Dig, through anything", _ => true), ("listen", "Listen", "Listen for the embers", _ => true), ("fill", "Fill", "Put soil back: steps, walls, a closed door", _ => Game.Now.Soil > 8), ("lamp", "Lamp", "Set a lamp, for one coal", me => Game.Now.Coal >= 1 && (Land.Below(me.Position) > 4 || !me.Sheltered && Game.Sky.Day < .3f)), ("charge", "Charge", "Throw a charge, for two coal and a copper", me => Game.Now.Coal >= 4 && Game.Now.Copper >= 1 && Land.Below(me.Position) > 3)
    ];
    static readonly float[] seen = new float[5];
    /// <summary>What was not tried yet, when there is a use for it. Two at most.</summary>
    static void Hints(Digger me)
    {
        float y = Ui.Height - 178; int shown = 0; for (int i = 0; i < lessons.Length && shown < 2; ++i) { var (id, action, what, when) = lessons[i]; bool on = !Game.Now.Learned.Contains(id) && when(me); seen[i] = Maths.Damp(seen[i], on ? 1 : 0, 5, App.FrameStep); if (seen[i] < .02f) continue; Ara.Hud.Prompt(action, what, 56, y, Align.Left, seen[i]); y -= 54; ++shown; }
    }
    static void Tips()
    {
        float k = Maths.Smooth(0, .25f, (float)(Time.Now - tipAt)) * Maths.Smooth(0, .5f, (float)(tipEnd - Time.Now)); if (k <= 0) return; using var fade = Ui.Fade(k); float w = Ui.Measure(tip, 28, Font.Medium), y = Ui.Height * .775f; Ui.Shadow(Rect.Around(new(Ui.Width / 2, y + 17), w + 20, 34), Ground.Fade(.6f), 50, 17); Ui.Text(tip, Ui.Width / 2, y, 28, Ink, Align.Center, Font.Medium);
    }
    static void Announce()
    {
        float t = (float)(Time.Now - bannerAt), k = Maths.Smooth(0, .8f, t) * Maths.Smooth(5.6f, 4.4f, t); if (k <= 0) return; using var fade = Ui.Fade(k); float y = Ui.Height * .22f; Ui.Shadow(Rect.Around(new(Ui.Width / 2, y + 60), 560, 60), Ground.Fade(.32f), 190, 60);
        Ui.Text(banner, Ui.Width / 2, y, 82, Ink, Align.Center, Font.Display, Maths.Lerp(1, 4, Maths.Clamp01(t / 5.6f))); if (under != "") Ui.Text(under, Ui.Width / 2, y + 104, 28, Ink.Fade(.9f), Align.Center, Font.Medium);
    }

    // ---- menus
    static void Title()
    {
        Ui.Shade(new(0, 0, Ui.Width * .6f, Ui.Height), new(.01f, .015f, .03f, .72f), Color.Clear); using var fade = Ui.Fade(Maths.Smooth(.6f, 2.2f, (float)Time.Now)); App.MouseLook = false; Ui.Navigation = true; float x = 120, y = Ui.Height * .25f; bool old = Game.Now.Learned.Count > 0;
        Ui.Text("Burrow", x - 6, y, 176, Ink, font: Font.Display, spacing: 2); Ui.Text("Winter will not leave. Five embers, five days, one old furnace.", x, y + 206, 28, Ink.Fade(.88f)); y = Ui.Height * .56f;
        if (Ui.Button(new(x, y, 330, 60), old ? $"Continue, day {Game.Now.Day}" : "Set out", true)) { settings = false; Leave(Game.Play); } y += 74; if (old) { if (Ui.Button(new(x, y, 330, 52), "Start again")) Leave(() => Game.Fresh()); y += 66; }
        if (Ui.Button(new(x, y, 330, 52), "Settings")) settings = !settings; y += 66; if (Ui.Button(new(x, y, 330, 52), "Quit")) App.Quit();
        if (settings) { var s = new Rect(Ui.Width - 760, 190, 640, 700); Ui.Glass(s, "#080a10d8", 4); Settings.Draw(s.Shrink(38)); }
    }
    static bool settings;
    static void Leave(Action to) { Ui.Navigation = false; Sound.Play("engine/sounds/ui_ok", .6f); Black(.8f, 1.6f, to); }
    void Over()
    {
        using var fade = Ui.Fade(panel); float x = 120, y = Ui.Height * .3f + (1 - panel) * 20; var now = Game.Now; if (Game.Won) Ui.Shade(new(0, 0, Ui.Width * .6f, Ui.Height), new(.01f, .015f, .03f, .6f), Color.Clear);
        Ui.Text(Game.Won ? "Spring" : "Winter stays", x - 4, y, 120, Ink, font: Font.Display, spacing: 2); Ui.Text(Game.Won ? $"The furnace has burned since the {Game.Names[now.Day - 1][4..]}, and the valley breathes." : $"{now.Burning.Count} of 5 embers burned when the fifth night was over.", x, y + 142, 28, Ink.Fade(.9f));
        Ui.Text($"{now.Dug:#,0} cubic metres dug     {Lamp.All.Count} {(Lamp.All.Count == 1 ? "lamp" : "lamps")} set     {Math.Min(Game.Days, now.Day)} {(now.Day == 1 ? "day" : "days")}", x, y + 188, 22, Ink.Fade(.65f)); y += 262; bool back = Game.Lost && Save.Exists("morning");
        if (back) { if (Ui.Button(new(x, y, 330, 60), "Back to the last morning", true)) { Ended = -99; Game.Fresh(Save.Read<Journey>("morning")); } y += 74; } if (Ui.Button(new(x, y, 330, back ? 52 : 60), Game.Won ? "Play again" : "Start again", !back)) { Ended = -99; Game.Fresh(); } y += back ? 66 : 74; if (Ui.Button(new(x, y, 330, 52), "Quit")) App.Quit();
    }
}
