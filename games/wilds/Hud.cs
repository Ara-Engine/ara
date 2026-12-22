/// <summary>Compass, prompts, words, map and menus. Everything stays out of the way until it is needed.</summary>
public sealed class Hud : Component
{
    static readonly Color Ink = "#f4efe4", Warm = "#ffb45c", Sea = "#7fa3ad";
    static string who = "", words = "", banner = "", under = "", place = ""; static double said, wordsEnd, bannerAt = -99, placeAt = -99; static float black; static Action? inDark;
    bool map; PauseMenu menu = null!; float open; Texture chart = null!; Vector2 look; float zoom = 1; double autosave = 20;

    public static void Say(string name, string text, float seconds) { who = name; words = text; said = Time.Now; wordsEnd = Time.Now + seconds; Sound.Load("engine/sounds/ui_move.ogg")?.Play(.5f); }
    public static void Banner(string title, string line) { banner = title; under = line; bannerAt = Time.Now; }
    /// <summary>To black, do something there, and back.</summary>
    public static void Black(float down, float up, Action then) { inDark = then; World.Tween(down, k => black = k, Ease.InOut, () => { inDark?.Invoke(); inDark = null; World.Tween(up, k => black = 1 - k, Ease.InOut); }); }
    /// <summary>Use the nearest thing.</summary>
    public static void Use() { if (Explorer.Me is { } me && Spot.Near(me.Position) is { } s) s.Use?.Invoke(); }

    public override void Start()
    {
        chart = Chart(); Ui.Theme = new() { Accent = Warm, OnAccent = "#20160a", Shade = "#000000c0", Fill = "#ffffff26" };
        menu = Node.Add<PauseMenu>(m => { m.Restart = null; m.Switched += on => { if (on) Game.Remember(); }; });
        black = Game.Title ? 1 : 0; if (Game.Title) World.Tween(2.5f, k => black = 1 - k);
    }
    public override void Tick()
    {
        if (Explorer.Me is not { } me) return;
        Game.Watch(); if (Time.Now > autosave) { autosave = Time.Now + 20; Game.Remember(); }
        foreach (var (name, at, size) in Land.Places) if (name != place && Vector3.Distance(at.Flat(), me.Position.Flat()) < size) { place = name; placeAt = Time.Now; if (!Game.Now.Seen.Contains(name)) { Game.Now.Seen.Add(name); if (Time.Now - bannerAt > 8) Banner(name, ""); } }
    }
    public override void Frame()
    {
        if (Explorer.Me is not { } me) return;
        if (Input.Pressed(Key.M) || Input.Pressed(Pad.Back)) { map = !map; look = me.Position.XZ(); zoom = 2.2f; Sound.Load("engine/sounds/ui_click.ogg")?.Play(.5f); }
        menu.Allowed = !map; if (map && (Input.Pressed(Key.Escape) || Input.Pressed(Pad.Start))) map = false; // Escape puts the map away before it pauses
        bool busy = map || menu.Open; App.MouseLook = !busy; me.View.Control = me.Control && !busy;
    }

    public override void Draw()
    {
        float dt = App.FrameStep; open = Maths.Damp(open, map ? 1 : 0, 12, dt);
        if (Game.Title) Title();
        else if (Explorer.Me is { } me)
        {
            if (!menu.Open && open < .98f) using (Ui.Fade(1 - open)) { Compass(me); Prompt(me); Hints(me); }
            Words(); Announce(); if (open > .01f) Map(me);
        }
        if (black > 0) { Ui.Layer = 3; Ui.Box(Ui.Screen, Color.Black.Fade(black)); Ui.Layer = 0; }
    }

    // ---- while playing
    static void Compass(Explorer me)
    {
        const float wide = 700, per = 5.2f; float x = Ui.Width / 2, y = 44, yaw = me.View.Yaw; var ink = Ink; Ui.Box(new(0, 0, Ui.Width, 190), new(.02f, .03f, .04f, .42f), 0, Color.Clear);
        float Off(float heading) { float d = (heading - yaw) % 360; if (d > 180) d -= 360; if (d < -180) d += 360; return d * per; } float Dim(float o) => Maths.Smooth(wide / 2, wide / 2 - 130, MathF.Abs(o));
        for (int a = 0; a < 360; a += 15)
        {
            float o = Off(a), k = Dim(o); if (k <= 0) continue; string? name = a switch { 0 => "N", 45 => "NE", 90 => "E", 135 => "SE", 180 => "S", 225 => "SW", 270 => "W", 315 => "NW", _ => null };
            if (name != null) Ui.Text(name, x + o, y - 15, name.Length == 1 ? 27 : 19, ink.Fade(k * (name.Length == 1 ? 1 : .7f)), Align.Center, Font.Display); else Ui.Box(new(x + o - 1.5f, y - 4, 3, 9), ink.Fade(k * .7f));
        }
        void Mark(Vector3 at, string icon, Color c, bool say)
        {
            var d = (at - me.Position).Flat(); float o = Math.Clamp(Off(MathF.Atan2(d.X, d.Z) / Maths.Degrees), -wide / 2, wide / 2), k = MathF.Max(.35f, Dim(o)); Ui.Icon(icon, Rect.Around(new(x + o, y + 32), 26, 26), 23, c.Fade(k));
            if (say && MathF.Abs(o) < 90) Ui.Text(d.Length() < 995 ? $"{d.Length():0} m" : $"{d.Length() / 1000:0.0} km", x + o, y + 47, 18, c.Fade(k * .85f), Align.Center, Font.Medium);
        }
        var next = Beacon.All.Where(b => !b.Lit).MinBy(b => Vector3.Distance(b.Position, me.Position));
        foreach (var b in Beacon.All) Mark(b.Position, "flame", b.Lit ? Warm : Ink.Fade(.75f), b == next); if (!Game.Now.Met || next == null && !Game.Now.Done) Mark(Land.Village, "house", Warm, true);
    }
    static void Prompt(Explorer me)
    {
        if (me.Now != Explorer.Way.Foot || !me.Control || Time.Now < wordsEnd - .5 && who != "" || Spot.Near(me.Position) is not { } s) return;
        var p = Ara.Camera.ToScreen(s.Place); if (p.Z <= 0) return; float w = Ui.Measure(s.Verb, 23, Font.Strong) + 66; var r = Rect.Around(new(Math.Clamp(p.X, w, Ui.Width - w), Math.Clamp(p.Y, 140, Ui.Height - 180)), w, 46);
        Ui.Glass(r, new(.05f, .05f, .05f, .5f), 23); Cap(new(r.X + 7, r.Y + 7, 32, 32), Input.UsingPad ? "X" : "E"); Ui.Text(s.Verb, r.X + 50, r.Y + 10, 23, Ink, font: Font.Strong);
    }
    static void Cap(Rect r, string name) { Ui.Box(r, Ink, name.Length == 1 ? 8 : 7); Ui.Text(name, r, name.Length > 2 ? 16 : 20, "#17130c", Align.Center, Font.Bold); }
    static readonly Dictionary<Explorer.Way, (string key, string pad, string what)[]> keys = new()
    {
        [Explorer.Way.Foot] = [("Space", "A", "Jump, again in the air to open the wing"), ("H", "↓", "Whistle for the horse"), ("M", "Back", "Map")], [Explorer.Way.Glide] = [("W", "↑", "Dive"), ("S", "↓", "Rise"), ("Space", "A", "Let go")],
        [Explorer.Way.Ride] = [("Shift", "RT", "Gallop"), ("Space", "A", "Jump"), ("E", "X", "Get off")], [Explorer.Way.Sail] = [("W", "RT", "Set the sail"), ("E", "X", "Go ashore")], [Explorer.Way.Swim] = [("Shift", "", "Swim faster")]
    };
    static readonly Dictionary<Explorer.Way, double> learned = []; static Explorer.Way shown;
    static void Hints(Explorer me)
    {
        // Each way of moving explains itself the first times, then keeps quiet.
        if (me.Now != shown) { shown = me.Now; } double seen = learned[shown] = learned.GetValueOrDefault(shown) + App.FrameStep; float k = (float)(1 - Maths.Smooth(16, 18, (float)seen)); if (k <= 0) return;
        float y = Ui.Height - 58; foreach (var (key, pad, what) in keys[shown].Reverse()) { var name = Input.UsingPad ? pad : key; if (name == "") continue; float w = MathF.Max(34, Ui.Measure(name, 16, Font.Bold) + 18); using (Ui.Fade(k)) { Ui.Shadow(new(48, y + 6, w + 14 + Ui.Measure(what, 21, Font.Medium), 20), new(.02f, .03f, .04f, .6f), 50, 10); Cap(new(48, y, w, 32), name); Ui.Text(what, 48 + w + 14, y + 4, 21, Ink, font: Font.Medium); } y -= 44; }
    }
    static void Words()
    {
        float k = Maths.Smooth(0, .3f, (float)(Time.Now - said)) * Maths.Smooth(0, .5f, (float)(wordsEnd - Time.Now)); if (k <= 0 || words == "") return;
        using var fade = Ui.Fade(k); const float wide = 980; float h = Ui.ParagraphHeight(words, wide, 30, Font.Medium), y = Ui.Height - 110 - h; if (who != "") Ui.Text(who, Ui.Width / 2, y - 40, 23, Warm, Align.Center, Font.Strong, 1); Ui.Paragraph(words, new(Ui.Width / 2 - wide / 2, y, wide, h), 30, Ink, Align.Center, Font.Medium);
    }
    static void Announce()
    {
        float t = (float)(Time.Now - bannerAt), k = Maths.Smooth(0, .9f, t) * Maths.Smooth(6.2f, 5, t); if (k <= 0) return; using var fade = Ui.Fade(k);
        float space = Maths.Lerp(5, 11, Maths.Clamp01(t / 6)), y = Ui.Height * .235f; Ui.Shadow(Rect.Around(new(Ui.Width / 2, y + 62), 560, 60), new(.02f, .03f, .04f, .55f), 150, 60); Ui.Text(banner.ToUpperInvariant(), Ui.Width / 2, y, 74, Ink, Align.Center, Font.Display, space);
        if (under != "") { Ui.Box(Rect.Around(new(Ui.Width / 2, y + 100), 90 * k, 2), Warm.Fade(.8f)); Ui.Text(under, Ui.Width / 2, y + 118, 28, Ink, Align.Center, Font.Medium); }
    }

    // ---- the map
    static Texture Chart()
    {
        const int n = 1024; var land = Land.Ground; float Up(float x, float z) => land.Height(x, z); var paper = new Vector3(.86f, .79f, .66f); var trees = Land.Trees;
        return Texture.Paint(n, n, (u, v) =>
        {
            float x = (u - .5f) * Land.Size, z = (.5f - v) * Land.Size, h = Up(x, z), e = 5; var c = paper * (1 + Noise.Fbm(u * 9, v * 9, 4) * .10f + Noise.At(u * 300, v * 300) * .025f);
            if (h < 0) { float d = Maths.Smooth(0, -26, h); c = Vector3.Lerp(new(.62f, .68f, .64f), new(.42f, .54f, .55f), d); if (h > -1.4f) c *= .62f; return new(c.X, c.Y, c.Z); }
            var slope = new Vector3(Up(x - e, z) - Up(x + e, z), 2 * e, Up(x, z - e) - Up(x, z + e)).Unit(); float light = Vector3.Dot(slope, new Vector3(-.55f, .62f, .56f)); c *= Maths.Lerp(.62f, 1.16f, Maths.Smooth(.1f, 1, light));
            float wood = Maths.Smooth(-.05f, .25f, Noise.Fbm(x / 130, z / 130, 3)) * Maths.Smooth(Land.TreeLine, Land.TreeLine - 90, h) * Maths.Smooth(.72f, .86f, slope.Y); c = Vector3.Lerp(c, c * new Vector3(.70f, .80f, .56f), wood * .85f);
            if (h > Land.SnowLine) c = Vector3.Lerp(c, new(.95f, .94f, .92f), Maths.Smooth(Land.SnowLine, Land.SnowLine + 90, h) * Maths.Smooth(.5f, .8f, slope.Y) * .8f);
            // Contours every 20 metres, a stronger one every 100
            float steep = MathF.Sqrt(MathF.Max(0, 1 - slope.Y * slope.Y)) / MathF.Max(.05f, slope.Y) * 4; float Line(float every, float wide) => Maths.Smooth(steep * wide + .4f, steep * wide * .4f, MathF.Abs((h + every / 2) % every - every / 2)); c *= 1 - .17f * Line(20, .55f) * Maths.Smooth(9, 3, steep) - .24f * Line(100, .8f);
            if (Land.River.Distance(x, z, 14) < 10) c = new(.42f, .55f, .57f); var cover = land.Cover(x, z); if (cover.R > .5f && cover.B < .05f && cover.A > .5f) c = Vector3.Lerp(c, new(.46f, .28f, .17f), .75f);
            return new(c.X, c.Y, c.Z);
        });
    }
    void Map(Explorer me)
    {
        using var fade = Ui.Fade(open); Ui.Box(Ui.Screen, new(.04f, .035f, .03f, .72f)); float side = 940; var r = new Rect(Ui.Width / 2 - side / 2, 70 + (1 - open) * 24, side, side); Ui.Shadow(r, Color.Black.Fade(.8f), 50, 4);
        var move = Input.Move; if (map) { zoom = Math.Clamp(zoom * MathF.Exp(Input.Wheel.Y * .16f), 1, 6); look += move * (900 / zoom) * App.FrameStep; if (Input.Down(Ara.Key.Mouse1)) look += new Vector2(-Ui.MouseDelta.X, Ui.MouseDelta.Y) * Land.Size / side / zoom; }
        float half = Land.Size / 2 / zoom; look = new(Math.Clamp(look.X, -Land.Size / 2 + half, Land.Size / 2 - half), Math.Clamp(look.Y, -Land.Size / 2 + half, Land.Size / 2 - half));
        Ui.Image(r, chart, null, new((look.X - half) / Land.Size + .5f, .5f - (look.Y + half) / Land.Size, 1 / zoom, 1 / zoom), 3);
        Vector2 On(Vector3 p) => new(r.X + ((p.X - look.X) / half * .5f + .5f) * side, r.Y + (.5f - (p.Z - look.Y) / half * .5f) * side);
        using (Ui.Clip(r))
        {
            Color dark = "#33261a"; var theme = Ui.Theme.Shade; Ui.Theme.Shade = Color.Clear;
            foreach (var (name, at, _) in Land.Places) { var p = On(at); bool fire = Game.Names.Contains(name); if (!fire) Ui.Icon(name == "Hallvik" ? "house" : "trees", Rect.Around(p, 30, 30), 26, dark); Ui.Text(name, p.X, p.Y + 17, 22, dark, Align.Center, Font.Strong); }
            foreach (var b in Beacon.All) { var p = On(b.Position); if (b.Lit) Ui.Shadow(Rect.Around(p, 34, 34), new(1, .45f, .1f, .9f), 26, 17, true); Ui.Icon("flame", Rect.Around(p, 34, 34), 30, b.Lit ? "#d9480f" : dark.Fade(.75f)); }
            if (World.Find<Horse>() is { Rider: null } horse) Ui.Icon("paw-print", Rect.Around(On(horse.Position), 26, 26), 20, "#6b3f1d"); if (World.Find<Skiff>() is { } skiff) Ui.Icon("sailboat", Rect.Around(On(skiff.Position), 28, 28), 24, "#274a57");
            var here = On(me.Position); float yaw = me.View.Yaw * Maths.Degrees; var ahead = new Vector2(MathF.Sin(yaw), -MathF.Cos(yaw)); Ui.Circle(here, 11, Ink); Ui.Circle(here, 8, "#c2331c"); Ui.Line(here + ahead * 12, here + ahead * 24, "#c2331c", 5);
            Ui.Theme.Shade = theme;
        }
        Ui.Outline(r, new(.25f, .18f, .11f), 3, 3); float hour = Game.Sky?.Hour ?? 0; Ui.Text($"{(int)hour:00}:{(int)(hour % 1 * 6) * 10:00}   {Game.Now.Lit.Count} of {Game.Names.Length} beacons lit", r.X, r.Bottom + 12, 22, Ink.Fade(.8f)); Ui.Text("Wheel to zoom, drag to move", r.Right, r.Bottom + 12, 20, Ink.Fade(.6f), Align.Right);
    }

    // ---- menus
    void Title()
    {
        float k = Maths.Smooth(1.2f, 3, (float)Time.Now); Ui.Shade(new(0, 0, Ui.Width * .55f, Ui.Height), new(0, 0, 0, .55f), Color.Clear); using var fade = Ui.Fade(k); float x = 120; App.MouseLook = false;
        Ui.Text("WILDS", x - 6, Ui.Height * .26f, 168, Ink, font: Font.Display, spacing: 14); Ui.Text("Five beacons. One valley. A wing of canvas.", x, Ui.Height * .26f + 206, 28, Ink.Fade(.85f));
        float y = Ui.Height * .56f; bool old = Game.Now.Met || Game.Now.Lit.Count > 0; Ui.Navigation = true;
        if (Ui.Button(new(x, y, 330, 60), old ? "Continue" : "Set out", true)) Leave(Game.Play); y += 74; if (old) { if (Ui.Button(new(x, y, 330, 52), "Start again")) Leave(Game.Fresh); y += 66; }
        if (Ui.Button(new(x, y, 330, 52), "Quit")) App.Quit(); Ui.Text("Best with a controller, fine with a keyboard", x, Ui.Height - 90, 20, Ink.Fade(.5f));
    }
    static void Leave(Action to) { Ui.Navigation = false; Sound.Load("engine/sounds/ui_ok.ogg")?.Play(.6f); Black(.8f, 1.6f, to); }
}
