namespace Ara.Editor;

/// <summary>The panel for movements: states as boxes, ways between them as arrows. While the game runs it shows where the chosen figure is.</summary>
static class Graph
{
    public static Moves? Moves { get; private set; } public static Layer? Layer { get; private set; } public static State? State { get; private set; } public static Link? Way { get; private set; }
    static Animator? figure, tried; static Vector2 pan = new(40, 20); static float zoom = 1; static bool over, inspecting, fit, open; static Node? seen; static Rect canvas; static State? drag, linking; static Link? near; static bool any, panning, moved; static Vector2 grip, start;
    const float W = 158, H = 46, Side = 214; static readonly Color ink = Skin.Dim;
    public static bool Inspecting => inspecting && Moves != null && Studio.Tab == Studio.MovesTab;

    public static void Show(Moves m) { Moves = m; Layer = m.Layers.FirstOrDefault(); State = null; Way = null; Studio.Tab = Studio.MovesTab; fit = true; Focus(); }
    public static void Show(string path) { if (Moves.Load(path) is { } m) Show(m); }
    static void Focus() { inspecting = true; seen = Studio.Selected.LastOrDefault(); }
    static void Edit(string label, Action change, object? key = null) => Papers.Edit(Moves!, label, () => { change(); ++Moves!.Version; }, key, Again);
    static void Again()
    {
        ++Moves!.Version; var (layer, state, way) = (Layer?.Name, State?.Name, Way); Layer = Moves.Layers.Find(l => l.Name == layer) ?? Moves.Layers.FirstOrDefault(); State = state == null ? null : Layer?.Find(state); Way = way == null ? null : Layer?.Links.Find(l => l.From == way.From && l.To == way.To && l.When == way.When);
    }
    public static void SetState(string label, Property p, object? v) => Edit(label, () =>
    {
        // Ways follow a state to its new name
        if (p.Name == "Name" && v is string to && to != "" && State!.Name is { } from) foreach (var l in Layer!.Links) { l.To = l.To == from ? to : l.To; l.From = string.Join(", ", l.From.Split(',', StringSplitOptions.TrimEntries).Select(f => f == from ? to : f)); }
        if (p.Name != "Name" || v is not "") p.Set(State!, v);
    }, p);
    public static void SetWay(string label, Property p, object? v) => Edit(label, () => p.Set(Way!, v), p);
    public static void SetLayer(string label, Property p, object? v) => Edit(label, () => p.Set(Layer!, v), p);
    public static void SetAll(string label, Property p, object? v) => Edit(label, () => p.Set(Moves!, v), p);
    static string Free(string name) { string n = name; for (int i = 2; Layer!.Find(n) != null; ++i) n = $"{name} {i}"; return n; }
    static void Add(Vector2 at) { State? made = null; Edit("add a state", () => { Layer!.States.Add(made = new() { Name = Free("state"), Spot = Round(at - new Vector2(W, H) / 2) }); }); State = made; Way = null; Focus(); }
    static void Delete()
    {
        if (State is { } s) { Edit($"delete {s.Name}", () => { Layer!.States.Remove(s); Layer.Links.RemoveAll(l => l.To == s.Name || l.From == s.Name); foreach (var l in Layer.Links) l.From = string.Join(", ", l.From.Split(',', StringSplitOptions.TrimEntries).Where(f => f != s.Name)); }); State = null; } else if (Way is { } w) { Edit("delete a way", () => Layer!.Links.Remove(w)); Way = null; }
    }
    /// <summary>In a ring, the first one on the left, so that no way leads behind a box that it has nothing to do with.</summary>
    static void Arrange(Layer l)
    {
        int n = l.States.Count; float wide = MathF.Max(300, n * 86), high = n < 3 ? 0 : Math.Clamp(n * 15, 66, 160); for (int i = 0; i < n; ++i) { float a = MathF.PI * (1 + 2f * i / n); l.States[i].Spot = Round(new(wide * MathF.Cos(a), high * MathF.Sin(a))); }
    }
    static Vector2 Round(Vector2 v) => new(MathF.Round(v.X / 10) * 10, MathF.Round(v.Y / 10) * 10);

    // ---- every frame
    static Player? Live => figure is { Alive: true } && World.Playing && figure.Moves == Moves ? figure.player : null;
    public static void Update()
    {
        bool here = Studio.Tab == Studio.MovesTab, came = here && !open; open = here;
        if (Studio.Selected.LastOrDefault() is { } s && (s != seen || came)) { inspecting = false; seen = s; if (s.Below<Animator>().FirstOrDefault() is { } f && (figure = f).Moves is { } m && Studio.Tab == Studio.MovesTab && Moves != m) { Show(m); inspecting = false; } }
        // Play builds a world that is made by code anew, and its figures too
        if (figure is not { Alive: true } && figure != null && Moves != null && World.All<Animator>().FirstOrDefault(a => a.Moves == Moves || Moves.Source == null && a.Moves is { } b && b.Layers.Select(l => l.Name).SequenceEqual(Moves.Layers.Select(l => l.Name)) && b.Layers[0].States.Select(s => s.Name).SequenceEqual(Moves.Layers[0].States.Select(s => s.Name))) is { } same) { figure = same; Moves = same.Moves; Again(); }
        // Try the chosen state on the chosen figure, while nothing plays
        var now = Studio.Tab == Studio.MovesTab && !World.Playing && inspecting && State is { Motions.Count: > 0 } && Studio.Selected.LastOrDefault()?.Below<Animator>().FirstOrDefault() is { } on ? on : null; if (tried != null && tried != now) { if (tried.Alive) { tried.Shown.Clear(); tried.Show(); } tried = null; }
        if (now?.Model is not { } model) return; tried = now; now.Shown.Clear(); int n = State!.Motions.Count, k = (int)(App.Clock / 2.5) % n; var motion = State.Motions[k]; int clip = model.ClipIndex(motion.Clip); if (clip < 0 && model.Borrow()) clip = model.ClipIndex(motion.Clip); if (clip < 0) return;
        float length = model.Clips[clip].Seconds, t = (float)(App.Clock % length); now.Shown.Add((clip, motion.Speed < 0 ? length - t : t, 1, null, 1)); now.Show();
    }
    public static bool Keys()
    {
        if (Studio.Tab != Studio.MovesTab || Moves == null || !over || World.Playing || Input.Down(Key.LeftCtrl)) return false; if (Input.Pressed(Key.Delete) || Input.Pressed(Key.Backspace)) Delete(); else if (Input.Pressed(Key.F)) fit = true; else if (Input.Pressed(Key.Escape)) { linking = null; any = false; State = null; Way = null; } else return false; return true;
    }

    // ---- the panel
    static Vector2 On(Vector2 spot) => new Vector2(canvas.X, canvas.Y) + pan + spot * zoom; static Vector2 Of(Vector2 at) => (at - new Vector2(canvas.X, canvas.Y) - pan) / zoom; static Rect Box(State s) { var p = On(s.Spot); return new(p.X, p.Y, W * zoom, H * zoom); }
    /// <summary>The box that stands for every state stays left above the others.</summary>
    static Rect Any { get { var p = On(Layer!.States.Count == 0 ? new(-150, 0) : new(Layer.States.Min(s => s.Spot.X) - 150, Layer.States.Min(s => s.Spot.Y) + 6)); return new(p.X, p.Y, 84 * zoom, 34 * zoom); } }
    public static void Draw(Rect r)
    {
        over = Ui.Over(r); Bar(r.CutTop(34, 1)); if (Moves == null) { Skin.Note(new(r.X, r.Y - 20, r.W, r.H), "workflow", "No movements are open", "Select a figure whose Animator has Moves, open a .moves file, or press New movements."); return; }
        foreach (var l in Moves.Layers) if (l.States.Count > 1 && l.States.TrueForAll(s => s.Spot == default)) { Arrange(l); fit = true; }
        if (Layer == null || !Moves.Layers.Contains(Layer)) Layer = Moves.Layers.FirstOrDefault(); if (Layer == null) return; var live = Live; var side = r.CutLeft(Side, 1); Left(side, live); canvas = r; using var _ = Ui.Clip(r); Ui.Box(r, Skin.Well);
        if (fit && r.W > 50) { fit = false; if (Layer.States.Count > 0) { var low = new Vector2(Layer.States.Min(s => s.Spot.X) - 160, Layer.States.Min(s => s.Spot.Y) - 4); var high = new Vector2(Layer.States.Max(s => s.Spot.X) + W, Layer.States.Max(s => s.Spot.Y) + H); var size = high - low; zoom = Math.Clamp(MathF.Min((r.W - 60) / size.X, (r.H - 24) / size.Y), .45f, 1.15f); pan = new Vector2(r.W, r.H) / 2 - (low + high) / 2 * zoom; } }
        for (float g = 24 * zoom, x = r.X + (pan.X % g + g) % g; x < r.Right && zoom > .5f; x += g) for (float y = r.Y + (pan.Y % g + g) % g; y < r.Bottom; y += g) Ui.Box(new(x, y, 1, 1), Color.White.Fade(.07f));
        var part = live?.Parts.FirstOrDefault(p => p.Of.Name == Layer.Name); Mouse(); for (int pass = 0; pass < 2; ++pass) foreach (var l in Layer.Links) foreach (var (a, b) in Ends(l)) Arrow(l, a, b, part, pass == 1);
        if (linking != null || any) { var a = linking != null ? Box(linking).Center : Any.Center; Ui.Line(a, Ui.Mouse, Skin.Accent, 2); Head(a, Ui.Mouse, Ui.Mouse, Skin.Accent); }
        var every = Any; Ui.Box(every, Skin.Raised, 17 * zoom); Ui.Outline(every, any ? Skin.Accent : Skin.Line, 1, 17 * zoom); Ui.Text("any", every, 13 * zoom, Skin.Dim, Align.Center); foreach (var s in Layer.States) Draw(s, part);
        if (Layer.States.Count == 0) Ui.Text("Double click to add a state", r, 13, Skin.Faint, Align.Center);
    }
    static void Draw(State s, Player.Part? part)
    {
        var b = Box(s); if (b.Right < canvas.X || b.X > canvas.Right) return; bool now = part is { Now: >= 0 } && part.States[part.Now].Name == s.Name, first = Layer!.States[0] == s, on = s == State; float glow = Ui.Follow(Ui.Id("state" + s.Name), now ? 1 : 0, 9); var tint = now ? Skin.Green : on ? Skin.Accent : first ? Skin.Blue : Skin.Faint;
        if (glow > .01f) Ui.Shadow(b, Skin.Green.Fade(.55f * glow), 22, 8, true); Ui.Box(b, Color.Mix("#222227", "#1f3d2c", glow), 7 * zoom); Ui.Outline(b, on ? Skin.Accent : Color.Mix(Color.White.Fade(.12f), Skin.Green, glow), on ? 2 : 1.2f, 7 * zoom); Ui.Box(new(b.X, b.Y + 8 * zoom, 3 * zoom, b.H - 16 * zoom), tint, 1.5f);
        using var _ = Ui.Clip(b); Ui.Text(s.Name, b.X + 13 * zoom, b.Y + 6 * zoom, 14 * zoom, Skin.Text, font: Font.Medium); var what = s.Motions.Count == 0 ? "does nothing" : s.Motions.Count == 1 ? s.Motions[0].Clip : s.By != "" || s.by != null ? $"{s.Motions.Count} by {(s.By == "" ? "code" : s.Along == "" ? s.By : s.By + ", " + s.Along)}" : $"one of {s.Motions.Count}"; Ui.Text(what, b.X + 13 * zoom, b.Y + 25 * zoom, 11.5f * zoom, Skin.Dim);
        float right = b.Right - 18 * zoom; foreach (var (show, icon) in ((bool, string)[])[(s.Loop && s.Motions.Count > 0, "repeat"), (s.Travel, "footprints")]) if (show) { Ui.Icon(icon, new(right, b.Y + 6 * zoom, 12 * zoom, 14 * zoom), 11 * zoom, Skin.Faint); right -= 16 * zoom; }
        if (now && part!.Mix is { Seconds: > .01f } mix) { var (_, _, to) = mix.Span(0); Ui.Box(new(b.X, b.Bottom - 3 * zoom, b.W * Maths.Clamp01(to / mix.Seconds), 3 * zoom), Skin.Green, 1.5f); }
    }
    static IEnumerable<(Rect a, Rect b)> Ends(Link l) { if (Layer!.Find(l.To) is not { } to) yield break; foreach (var name in l.From.Split(',', StringSplitOptions.TrimEntries)) if (name == "*") yield return (Any, Box(to)); else if (Layer.Find(name) is { } from && from != to) yield return (Box(from), Box(to)); }
    /// <summary>The line between two boxes, a little to the left of the middle, so that ways there and back lie side by side.</summary>
    static (Vector2 a, Vector2 b) Between(Rect from, Rect to)
    {
        var way = Vector2.Normalize(to.Center - from.Center + new Vector2(1e-3f)); var off = new Vector2(way.Y, -way.X) * 7 * zoom; Vector2 Edge(Rect r, Vector2 dir) { float k = MathF.Min(MathF.Abs(dir.X) < 1e-4f ? 1e6f : r.W / 2 / MathF.Abs(dir.X), MathF.Abs(dir.Y) < 1e-4f ? 1e6f : r.H / 2 / MathF.Abs(dir.Y)); return r.Center + dir * k; } return (Edge(from, way) + off, Edge(to, -way) + off);
    }
    static void Head(Vector2 a, Vector2 b, Vector2 tip, Color c) { var way = Vector2.Normalize(b - a + new Vector2(1e-3f)); var side = new Vector2(-way.Y, way.X); float s = 7 * MathF.Max(.7f, zoom); for (float k = 0; k < s; k += .8f) Ui.Line(tip - way * k - side * k * .55f, tip - way * k + side * k * .55f, c, 1.3f); }
    static void Arrow(Link l, Rect from, Rect to, Player.Part? part, bool words)
    {
        var (a, b) = Between(from, to); bool on = l == Way, hot = !on && l == near && Ui.Over(canvas) && drag == null; float lit = part?.Last is { } last && last.From == l.From && last.To == l.To && last.When == l.When ? Maths.Clamp01(1 - (float)(Time.Now - part.Changed) / 1.2f) : 0;
        if (!words)
        {
            var c = Color.Mix(on ? Skin.Accent : hot ? Skin.Text : ink.Fade(.65f), Skin.Green, lit); Ui.Line(a, b, c, on || lit > 0 ? 2.4f : 1.5f); Head(a, b, b, c); return;
        }
        if (!on && !hot && lit <= 0 && zoom < .7f) return; var text = l.When != "" ? l.When : l.when != null ? "by code" : l.After > 0 ? l.After >= 1 ? "at its end" : $"after {l.After * 100:0} %" : ""; if (text == "") return; if (!on && !hot && text.Length > 26) text = text[..24] + "…";
        float size = 11.5f, w = Ui.Measure(text, size) + 12; var m = Vector2.Lerp(a, b, .3f); if (!on && !hot && w > (b - a).Length() - 24) return; var box = Rect.Around(m, w, 18); Ui.Box(box, on || hot ? "#2c2c33" : Skin.Well, 4); Ui.Text(text, box, size, on || hot ? Skin.Text : Skin.Dim, Align.Center);
    }
    static float Away(Link l, Vector2 p) { float least = 1e9f; foreach (var (from, to) in Ends(l)) { var (a, b) = Between(from, to); var d = b - a; float t = Maths.Clamp01(Vector2.Dot(p - a, d) / MathF.Max(1, d.LengthSquared())); least = MathF.Min(least, (p - a - d * t).Length()); } return least; }
    static void Mouse()
    {
        var id = Ui.Id("graph"); var a = Ui.Press(id, canvas, false); var m = Ui.Mouse; if (Ui.Over(canvas) && Input.Wheel.Y != 0) { var at = Of(m); zoom = Math.Clamp(zoom * MathF.Pow(1.13f, Input.Wheel.Y), .3f, 2); pan = m - new Vector2(canvas.X, canvas.Y) - at * zoom; }
        if (Ui.Over(canvas) && Input.Pressed(Key.Mouse3)) panning = true; if (panning) { pan += Ui.MouseDelta; Ui.Cursor(5); if (!Input.Down(Key.Mouse3)) panning = false; return; }
        var hit = Layer!.States.FindLast(s => Box(s).Contains(m)); var way = near = hit == null ? Layer.Links.Where(l => Away(l, m) < 9).MinBy(l => Away(l, m)) : null; bool edit = !World.Playing;
        // Pull a new way out of the right end of a box
        bool Grip(Rect b) => m.X > b.Right - 9 * zoom && m.X < b.Right + 9 * zoom && m.Y > b.Y && m.Y < b.Bottom; var source = Layer.States.FindLast(s => Grip(Box(s))); if (edit && drag == null && linking == null && !any && (source != null || Grip(Any))) { var b = source != null ? Box(source) : Any; Ui.Circle(new(b.Right, b.Center.Y), 6, Skin.Accent); Ui.Cursor(6); }
        if (a.RightClicked) { if (hit != null) { State = hit; Way = null; Focus(); Skin.Menu([new("New way from here", "arrow-right", Enabled: edit, Do: () => { linking = hit; moved = true; }), new("Start with it", "flag", Enabled: Layer.States[0] != hit, Do: () => Edit("start with " + hit.Name, () => { Layer.States.Remove(hit); Layer.States.Insert(0, hit); })), new("Go there now", "play", Enabled: Live != null, Do: () => figure!.Go(hit.Name)), Skin.Item.Break, new("Delete", "trash-2", "Del", Delete, Danger: true)]); } else if (way != null) { Way = way; State = null; Focus(); Skin.Menu([new("Delete", "trash-2", "Del", Delete, Danger: true)]); } else { var at = Of(m); Skin.Menu([new("New state", "plus", Enabled: edit, Do: () => Add(at)), new("Show all", "maximize-2", "F", () => fit = true)]); } return; }
        if (a.Pressed)
        {
            start = m; if (linking != null || any) { Finish(hit); return; } if (edit && source != null) { linking = source; moved = false; return; } if (edit && Grip(Any)) { any = true; moved = false; return; }
            State = hit; Way = way; Focus(); if (hit != null) { drag = hit; grip = Of(m) - hit.Spot; } else if (way == null) { if (a.Double && edit) { Add(Of(m)); return; } panning = false; }
        }
        if (drag != null && edit && Ui.Dragging(id)) { var s = drag; var to = Round(Of(m) - grip); if (to != s.Spot) Edit("arrange states", () => s.Spot = to, "arrange"); } else if (a.Held && drag == null && linking == null && !any && State == null && Way == null) pan += Ui.MouseDelta; if (!Input.Down(Key.Mouse1)) drag = null;
        if ((linking != null || any) && Input.Released(Key.Mouse1) && (m - start).Length() > 6 && !moved) Finish(hit);
    }
    static void Finish(State? to) { var from = any ? "*" : linking!.Name; linking = null; any = false; if (to == null || to.Name == from) return; Link? made = null; Edit($"way to {to.Name}", () => { bool once = from != "*" && Layer!.Find(from) is { Loop: false }; Layer!.Links.Add(made = new() { From = from, To = to.Name, After = once ? 1 : 0 }); }); Way = made; State = null; Focus(); }

    static void Bar(Rect r)
    {
        r = r.Shrink(8, 4); bool live = World.Playing; var name = Moves == null ? "Open movements" : Moves.Source != null ? Path.GetFileNameWithoutExtension(Moves.Source) : figure is { Alive: true } && figure.Moves == Moves ? "Made by code, on " + figure.Node.Name : "New movements"; var pick = r.CutLeft(Ui.Measure(name, 13) + 44, 6);
        if (Skin.Flat(pick, name + (Moves != null && Papers.Changed(Moves) ? "  •" : ""), "workflow", "Open other movements", filled: false)) Finder.Open("Open movements", Files.All(Kind.Moves).Select(f => new Finder.Entry(Path.GetFileNameWithoutExtension(f), "workflow", () => Show(f), f)).Concat(World.All<Animator>().Where(a => a.Moves != null).DistinctBy(a => a.Moves).Select(a => new Finder.Entry("Those of " + (a.Node.Parent?.Name ?? a.Node.Name), "person-standing", () => { Studio.Select(a.Node); figure = a; Show(a.Moves!); }, "in this scene"))).Append(new("New movements", "plus", Make)), pick);
        if (Moves == null) { if (Skin.Flat(r.CutLeft(130, 4), "New movements", "plus")) Make(); return; }
        if (Skin.Tool(r.CutLeft(28, 2), "save", "Save the movements", Papers.Changed(Moves))) Papers.Save(Moves, ".moves"); r.CutLeft(8);
        if (!live) { if (Skin.Flat(r.CutLeft(84, 4), "State", "plus", "Add a state. A double click does it too")) Add(Of(canvas.Center)); if (Skin.Flat(r.CutLeft(84, 4), "Layer", "layers", "States of their own for a part of the body")) Skin.AskText("Name of the layer", "arms", "Add", n => { if (n == "") return; Layer? made = null; Edit("add a layer", () => { made = Moves!.Layer(n, "upper body"); made.States.Add(new() { Name = "nothing" }); }); Layer = made; State = null; Way = null; fit = true; Focus(); }); }
        if (Skin.Tool(r.CutRight(28, 2), "maximize-2", "Show all of it", keys: "F")) fit = true; if (!live && Skin.Tool(r.CutRight(28, 2), "layout-dashboard", "Arrange the states")) { Edit("arrange states", () => Arrange(Layer!)); fit = true; } Ui.Text(live ? Live != null ? "Live: " + figure!.Node.Path : "Select a figure with these movements to see it live" : "Pull a way out of the right end of a state" + (Moves.Source == null ? ". Save it as a file to keep what you change" : ""), new Rect(r.X + 10, r.Y, r.W - 20, r.H), 12, Skin.Faint);
    }
    static void Make() { var m = new Moves(); m.State("stand", "idle"); m.Blend("go", "speed", ("walk", 1.4f), ("run", 4.2f)); m.Go("stand", "go", "speed > .3"); m.Go("go", "stand", "speed < .2"); Show(m); }
    /// <summary>Layers, and the values that lead from state to state.</summary>
    static void Left(Rect r, Player? live)
    {
        Ui.Text("Layers", r.X + 12, r.Y + 7, 11.5f, Skin.Faint); r.CutTop(26); foreach (var l in Moves!.Layers.ToArray())
        {
            var row = r.CutTop(25); var id = Ui.Id("layer" + l.Name); var a = Ui.Press(id, row, false); bool on = l == Layer; if (on) Ui.Box(row, Color.White.Fade(.07f)); else if (a.Warm > 0) Ui.Box(row, Color.White.Fade(.03f * a.Warm)); Ui.Icon("layers", new(row.X + 10, row.Y, 16, row.H), 13, on ? Skin.Accent : Skin.Dim); Ui.Text(l.Name == "" ? "layer" : l.Name, new Rect(row.X + 32, row.Y, row.W - 110, row.H), 13, on ? Skin.Text : Skin.Dim);
            var now = live?.Parts.FirstOrDefault(p => p.Of.Name == l.Name); Ui.Text(now is { Now: >= 0 } ? now.States[now.Now].Name : l.Bones, new Rect(row.X, row.Y, row.W - 10, row.H), 11.5f, now != null ? Skin.Green : Skin.Faint, Align.Right); if (a.Clicked) { Layer = l; State = null; Way = null; fit = true; Focus(); }
            if (a.RightClicked) { Layer = l; Skin.Menu([new("Delete the layer", "trash-2", Danger: true, Enabled: Moves.Layers.Count > 1, Do: () => { Edit("delete a layer", () => Moves.Layers.Remove(l)); Layer = null; })]); }
        }
        r.CutTop(6); Ui.Text("Values", r.X + 12, r.Y + 5, 11.5f, Skin.Faint); r.CutTop(24); var names = live != null ? [.. live.Names] : Known().Select((n, i) => new KeyValuePair<string, int>(n, i)).ToArray(); using var _ = Ui.Scroll(r, "values", names.Length * 22, out var c);
        foreach (var (name, place) in names)
        {
            var row = c.CutTop(22); if (live == null) { Ui.Text(name, new Rect(row.X + 12, row.Y, row.W, row.H), 12.5f, Skin.Dim); continue; } float v = live.Values[place]; var a = Ui.Press(Ui.Id("value" + name), row, false); if (a.Warm > 0) Ui.Box(row, Color.White.Fade(.05f * a.Warm)); Ui.Text(name, new Rect(row.X + 12, row.Y, row.W, row.H), 12.5f, v != 0 ? Skin.Text : Skin.Dim); Ui.Text($"{MathF.Round(v, 2) + 0:0.##}", new Rect(row.X, row.Y, row.W - 12, row.H), 12.5f, v != 0 ? Skin.Green : Skin.Faint, Align.Right, Font.Mono); Skin.Tip(Ui.Id("value" + name), a, row, "Click: as if it happened now"); if (a.Clicked) figure!.Fire(name);
        }
    }
    /// <summary>All names that conditions and mixtures use.</summary>
    static string[] Known()
    {
        List<string> names = []; void Read(string text) { if (text != "") _ = new Rule(text, n => { if (!names.Contains(n)) names.Add(n); return 0; }); } foreach (var l in Moves!.Layers) { Read(l.Weight); foreach (var s in l.States) { Read(s.By); Read(s.Along); } foreach (var k in l.Links) Read(k.When); } return [.. names];
    }
    /// <summary>Where the running figure is in the mixture of the chosen state.</summary>
    public static Vector2? At => Live is { } p && Array.FindIndex(p.Parts, x => x.Of.Name == Layer?.Name) is >= 0 and var i && p.Parts[i] is { Now: >= 0 } part && part.States[part.Now].Name == State?.Name ? p.Aim(part) : null;
    /// <summary>What is wrong with a condition.</summary>
    public static string? Wrong(string when) => new Rule(when, _ => 0).Error;
    public static Model? Model => figure is { Alive: true } ? figure.Model : Studio.Selected.LastOrDefault()?.Below<ModelView>().FirstOrDefault(v => v.Model != null)?.Model ?? Ara.Model.Load("engine/models/man.glb");
}
