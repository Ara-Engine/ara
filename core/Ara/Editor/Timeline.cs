namespace Ara.Editor;

/// <summary>The film panel: tracks over time. Dragging in the ruler shows any moment in the scene, and everything is as before when the panel closes.</summary>
static class Timeline
{
    public static Film? Film { get; private set; } static Cinema? on; static bool own;
    static float time, left, per = 90; static bool fit, playing, record, through = true, curves, stale = true, built = true, engaged;
    static readonly List<Cue> chosen = []; static Track? track;
    public static IReadOnlyList<Cue> Chosen => chosen; public static Track? Picked => track;
    /// <summary>The inspector shows cues while the last click was in this panel.</summary>
    public static bool Inspecting { get => inspecting && Film != null && Studio.Tab == 3; set => inspecting = value; } static bool inspecting;
    static bool Open => Film != null && Studio.Tab == 3 && !World.Playing;
    const float Row = 26, Names = 216;

    // ---- which film
    public static void Show(Film f, Cinema? at = null) { Rest(); Film = f; on = at; chosen.Clear(); track = f.Tracks.FirstOrDefault(); time = 0; fit = true; stale = built = true; Studio.Tab = 3; }
    public static void Show(string path) { if (Document.Load(typeof(Film), path) is Film f) Show(f); }
    static Cinema Stand()
    {
        if (on is { Alive: true }) return on; own = false; on = World.All<Cinema>().FirstOrDefault(c => c.Film == Film && !c.once); if (on != null) return on;
        own = true; var n = World.Spawn("Film"); n.Helper = true; return on = n.Add<Cinema>(c => { c.Film = Film; c.Auto = false; });
    }
    /// <summary>Everything back where it was before the panel moved it.</summary>
    public static void Rest() { if (engaged && on is { Alive: true }) { on.Back(); if (own) { on.Node.Destroy(); on = null; } } engaged = playing = record = false; stale = built = true; }
    static float Length => MathF.Max(1, Film!.Length);

    // ---- changing it
    static void Edit(string label, Action change, object? key = null)
    {
        Papers.Edit(Film!, label, change, key, Again); foreach (var t in Film!.Tracks) t.Sort(); built = stale = true;
    }
    /// <summary>Undo made new cues: hold on to the same places in the lists.</summary>
    static void Again() { chosen.Clear(); track = track != null && Film!.Tracks.Find(t => t.Kind == track.Kind && t.Target == track.Target && t.Field == track.Field) is { } same ? same : Film!.Tracks.FirstOrDefault(); built = stale = true; }
    public static void Set(string label, Property p, object? value) => Edit(label, () => { foreach (var c in chosen) p.Set(c, value); }, p);
    public static void SetTrack(string label, Property p, object? value) => Edit(label, () => p.Set(track!, value), p);
    public static void SetFilm(string label, Property p, object? value) => Edit(label, () => p.Set(Film!, value), p);
    static void Choose(Cue? c, Track? t, bool more = false) { if (!more) chosen.Clear(); if (c != null && !chosen.Remove(c)) chosen.Add(c); if (t != null) track = t; inspecting = true; seen = Studio.Selected.LastOrDefault(); }
    static Node? seen;
    static void Delete() { if (chosen.Count == 0) return; Edit(chosen.Count == 1 ? "delete a cue" : $"delete {chosen.Count} cues", () => { foreach (var t in Film!.Tracks) t.Cues.RemoveAll(chosen.Contains); }); chosen.Clear(); }
    static List<(Track track, Cue cue)> copied = [];
    static Cue Copy(Cue c, float at) { var made = new Cue(); foreach (var p in Property.Of(typeof(Cue))) p.Set(made, p.Get(c)); made.At = at; return made; }
    static void Paste()
    {
        if (copied.Count == 0) return; float first = copied.Min(c => c.cue.At); List<Cue> made = []; Edit("paste cues", () => { foreach (var (t, c) in copied) if (Film!.Tracks.Contains(t)) { var n = Copy(c, time + c.At - first); t.Cues.Add(n); made.Add(n); } }); chosen.Clear(); chosen.AddRange(made);
    }
    /// <summary>The name a film finds a node by.</summary>
    static string PathOf(Node n)
    {
        var from = Stand().Node; for (var p = n.Parent; p != null; p = p.Parent) if (p == from) { var path = n.Name; for (var q = n.Parent!; q != from; q = q.Parent!) path = q.Name + "/" + path; return path; }
        return n == from ? "" : World.Find(n.Name) == n ? n.Name : n.Path;
    }
    /// <summary>The cue at this moment, or a new one there.</summary>
    static Cue At(Track t, float when) { foreach (var c in t.Cues) if (MathF.Abs(c.At - when) < .02f) return c; var made = t.Before(when) is >= 0 and var i ? new Cue { Ease = t.Cues[i].Ease } : new(); made.At = when; return t.Add(made); }
    static void KeyCamera(bool cut)
    {
        var from = Stand().Node; var view = through && Lens is { } l ? (l.At, l.Turn, l.Fov) : (Stage.At, Maths.Angles(Stage.Pitch, Stage.Yaw), Stage.Fov); Cue? made = null;
        Edit(cut ? "cut to this view" : "camera here", () =>
        {
            var t = track = Film!.Track(TrackKind.Camera); int i = t.Before(time); var before = i >= 0 ? t.Cues[i] : null; made = cut && before != null && time - before.At > .02f ? t.Add(new() { At = time }) : At(t, time);
            if (before != null && before != made) (made.Aperture, made.Shake, made.Ease) = (before.Aperture, before.Shake, before.Ease);
            made.Cut = cut || t.Cues.Count == 1; made.Place = from.ToLocal(view.Item1); made.Turn = Quaternion.Conjugate(from.Rotation) * view.Item2; made.Look = ""; made.On = ""; made.Fov = view.Item3;
        });
        Choose(made, track); through = true;
    }
    /// <summary>A cue on the chosen track with what is true now.</summary>
    static void KeyNow()
    {
        if (track is not { } t) return; if (t.Kind == TrackKind.Camera) { KeyCamera(false); return; } var from = Stand().Node; var who = t.Target == "" ? from : from.Find(t.Target) ?? World.Find(t.Target); Cue? made = null;
        Edit("add a cue", () =>
        {
            made = At(t, time); if (t.Kind == TrackKind.Move && who != null) { made.Place = from.ToLocal(who.Position); if (who.Below<Animator>().FirstOrDefault() == null) made.Turn = Quaternion.Conjugate(from.Rotation) * who.Rotation; }
            if (t.Kind == TrackKind.Value) made.Value = Knob.Find(who, t.Field, on!)?.Value ?? default; if (t.Kind == TrackKind.Say && made.Text == "") made.Text = "…"; if (t.Kind == TrackKind.Act && made.Text == "") made.Text = "idle"; if (t.Kind == TrackKind.Event && made.Text == "") made.Text = "event";
        });
        Choose(made, t);
    }
    static void Add(TrackKind kind, string target = "", string field = "", bool key = true) { Edit("add a track", () => { var t = Film!.Tracks.Find(t => t.Kind == kind && t.Target == target && t.Field == field); if (t == null) Film.Tracks.Add(t = new() { Kind = kind, Target = target, Field = field }); track = t; }); if (key) KeyNow(); }
    static IEnumerable<Skin.Item> Adding()
    {
        if (!Film!.Tracks.Exists(t => t.Kind == TrackKind.Camera)) yield return new("Camera, from this view", "video", Do: () => KeyCamera(true));
        if (Studio.Selected.LastOrDefault() is { Helper: false } n)
        {
            var name = PathOf(n); yield return new($"Move {n.Name}", "move", Do: () => Add(TrackKind.Move, name)); yield return new($"A value of {n.Name}…", "sliders-horizontal", Do: () => Values(n, name));
            if (n.Below<Animator>().Any() || n.Below<ModelView>().Any(v => v.Model?.Clips.Count > 0)) yield return new($"{n.Name} acts", "person-standing", Do: () => Add(TrackKind.Act, name)); yield return new($"{n.Name} says something", "message-square", Do: () => Add(TrackKind.Say, name)); yield return new($"Sound from {n.Name}", "volume-2", Do: () => Add(TrackKind.Sound, name)); yield return Skin.Item.Break;
        }
        else yield return new("Select a node for more", "mouse-pointer-click", Enabled: false);
        yield return new("Fade to black", "moon", Do: () => Add(TrackKind.Value, "", "Film.Black")); yield return new("Weather, picture, time…", "cloud-sun", Do: () => Values(null, "")); yield return new("Narrator", "captions", Do: () => Add(TrackKind.Say)); yield return new("Sound or music", "music", Do: () => Add(TrackKind.Sound)); yield return new("Event for the game", "flag", Do: () => Add(TrackKind.Event));
    }
    static void Values(Node? n, string name)
    {
        IEnumerable<(string field, string where)> All()
        {
            if (n == null) { foreach (var p in Property.Of(typeof(Weather))) if (Knob.Fits(p.Type)) yield return ("Weather." + p.Name, p.Tip); foreach (var p in Property.Of(typeof(Picture))) if (Knob.Fits(p.Type)) yield return ("Picture." + p.Name, p.Tip); yield return ("Time.Scale", "How fast the game runs"); yield break; }
            yield return ("Scale", "Size of the node"); yield return ("Active", "Whether it is there"); foreach (var c in n.Below<Component>().Take(60)) foreach (var p in Property.Of(c.GetType())) { if (Knob.Fits(p.Type)) yield return (c.GetType().Name + "." + p.Name, p.Tip); else if (p.Type == typeof(Material)) foreach (var m in Property.Of(p.Type)) if (Knob.Fits(m.Type)) yield return ($"{c.GetType().Name}.{p.Name}.{m.Name}", m.Tip); }
        }
        Finder.Open("Which value", All().DistinctBy(v => v.field).Select(v => new Finder.Entry(v.field, "sliders-horizontal", () => Add(TrackKind.Value, name, v.field), v.where)));
    }

    // ---- recording: whatever is moved or changed in the scene becomes a cue
    sealed record State(Vector3 At, Quaternion Turn, Vector3 Scale, Dictionary<(string, string), object?> Values); static readonly Dictionary<Node, State> states = []; static int mark; static bool busy;
    static State Take(Node n) { var values = new Dictionary<(string, string), object?>(); foreach (var c in n.Components) foreach (var p in Property.Of(c.GetType())) if (Knob.Fits(p.Type)) values[(c.GetType().Name, p.Name)] = p.Get(c); return new(n.Position, n.Rotation, n.LocalScale, values); }
    static void Watch()
    {
        foreach (var n in Studio.Selected) states.TryAdd(n, Take(n)); bool just = busy; busy = Input.Down(Key.Mouse1) || Ui.Editing; if (busy || just) return; // a drag is written into the history in the frame after it
        if (History.Count < mark) { states.Clear(); mark = History.Count; return; }
        foreach (var (n, was) in states.ToArray())
        {
            if (!n.Alive || n == on?.Node) { states.Remove(n); continue; } var now = Take(n); bool moved = Vector3.Distance(now.At, was.At) > 1e-4f, turned = MathF.Abs(Quaternion.Dot(now.Turn, was.Turn)) < .999999f, sized = Vector3.Distance(now.Scale, was.Scale) > 1e-4f; var other = now.Values.Where(v => was.Values.TryGetValue(v.Key, out var w) && !Equals(w, v.Value)).ToList();
            if (!moved && !turned && !sized && other.Count == 0) continue;
            var name = PathOf(n); var from = Stand().Node; int steps = History.Count - mark; bool person = n.Below<Animator>().Any(); var back = Quaternion.Conjugate(from.Rotation);
            // The film remembers how things were before it: give it the state from before this change
            n.Position = was.At; n.Rotation = was.Turn; n.LocalScale = was.Scale; foreach (var ((type, field), _) in other) { var c = n.Components.First(c => c.GetType().Name == type); Property.Of(c.GetType()).First(p => p.Name == field).Set(c, was.Values[(type, field)]); }
            void Value(string field, object? before, object? after) { var t = track = Film!.Track(TrackKind.Value, name, field); if (t.Cues.Count == 0 && time > .02f) t.Add(new() { Value = Knob.Of(before) }); var c = At(t, time); c.Value = Knob.Of(after); chosen.Clear(); chosen.Add(c); }
            Edit("record", () =>
            {
                if (moved || turned)
                {
                    var t = track = Film!.Track(TrackKind.Move, name); if (t.Cues.Count == 0 && time > .02f) t.Add(new() { Place = from.ToLocal(was.At), Turn = person ? null : back * was.Turn });
                    var c = At(t, time); c.Place = from.ToLocal(now.At); if (turned || !person || c.Turn != null) c.Turn = back * now.Turn; c.On = ""; chosen.Clear(); chosen.Add(c);
                }
                if (sized) Value("Scale", was.Scale, now.Scale); foreach (var ((type, field), v) in other) Value($"{type}.{field}", was.Values[(type, field)], v);
            });
            if (steps > 0) History.Join("record", steps + 1); states.Clear(); return;
        }
    }

    // ---- every frame, before the picture
    /// <summary>What the film's camera sees, when the view looks through it.</summary>
    public static Cinema.Lens? Lens => through && Open && !Studio.Flying && on is { Alive: true } c ? c.Shoot(time) : null;
    public static void Update()
    {
        if (!Open) { if (engaged) Rest(); return; }
        if (Studio.Flying && through) { through = false; if (on is { Alive: true } c && c.Shoot(time) is { } l) { var a = l.Turn.ToAngles(); (Stage.At, Stage.Yaw, Stage.Pitch) = (l.At, a.Y, a.X); } }
        if (Studio.Selected.LastOrDefault() is { } s && s != seen) { inspecting = false; seen = s; }
        if (playing) { float before = time; time += App.FrameStep; stale = true; foreach (var t in Film!.Tracks) if (!t.Off && t.Kind is TrackKind.Sound or TrackKind.Say) foreach (var k in t.Cues) if (k.At > before && k.At <= time && k.Sound != "") Sound.Pick(k.Sound)?.Play(k.Gain, k.Speed); if (time >= Length) { time = Length; playing = false; } }
        if (record && !stale) Watch(); if (!stale) return; var stand = Stand(); if (built) { stand.Back(); built = false; } stand.Film = Film; stand.Preview(time); engaged = true; stale = false; states.Clear(); mark = History.Count;
    }
    static void Go(float t) { time = MathF.Max(0, t); stale = true; }
    /// <summary>Shortcuts while the pointer is over the panel.</summary>
    public static bool Keys()
    {
        if (!Open || !over) return false; bool ctrl = Input.Down(Key.LeftCtrl) || Input.Down(Key.RightCtrl); bool P(Key k) => Input.Pressed(k);
        if (ctrl) { if (P(Key.C)) copied = [.. Film!.Tracks.SelectMany(t => t.Cues.Where(chosen.Contains).Select(c => (t, Copy(c, c.At))))]; else if (P(Key.V)) Paste(); else if (P(Key.A)) { chosen.Clear(); chosen.AddRange(Film!.Tracks.SelectMany(t => t.Cues)); } else return false; return true; }
        if (P(Key.Space)) Toggle(); else if (P(Key.Delete) || P(Key.Backspace)) Delete(); else if (P(Key.K)) KeyNow(); else if (P(Key.R)) record = !record; else if (P(Key.C)) curves = !curves; else if (P(Key.Home)) Go(0); else if (P(Key.End)) Go(Length); else if (P(Key.F)) Fit();
        else if (P(Key.Left)) Go(time - (Input.Down(Key.LeftShift) ? 1 : 1 / 30f)); else if (P(Key.Right)) Go(time + (Input.Down(Key.LeftShift) ? 1 : 1 / 30f));
        else if (P(Key.Comma)) Go(Film!.Tracks.SelectMany(t => t.Cues).Where(c => c.At < time - .01f).Select(c => c.At).DefaultIfEmpty(0).Max()); else if (P(Key.Period)) Go(Film!.Tracks.SelectMany(t => t.Cues).Where(c => c.At > time + .01f).Select(c => c.At).DefaultIfEmpty(Length).Min()); else return false; return true;
    }
    static void Toggle() { playing = !playing; if (playing && time >= Length - .01f) Go(0); }
    static void Fit() { left = 0; per = Math.Clamp((lanes.W - 40) / Length, 6, 400); }

    // ---- the panel
    static Rect lanes; static bool over; static float scroll; static Track? shown;
    enum Drag { None, Time, Cues, Length, Box, Point, Handle, Pan } static Drag drag; static Vector2 from; static List<(Cue cue, float at, Vector4 value)> held = []; static int channel, handle; static (float low, float high) range;
    static float X(float t) => lanes.X + 14 + (t - left) * per; static float T(float x) => left + (x - lanes.X - 14) / per;
    static float Snap(float t) { if (Input.Down(Key.LeftAlt)) return t; float best = MathF.Round(t * 20) / 20, near = 7 / per; if (MathF.Abs(t - time) < near) return time; foreach (var k in Film!.Tracks) foreach (var c in k.Cues) if (!chosen.Contains(c) && MathF.Abs(c.At - t) < near) return c.At; return best; }
    static readonly Dictionary<TrackKind, (string icon, Color color)> looks = new()
    {
        [TrackKind.Camera] = ("video", "#5aa2f5"), [TrackKind.Move] = ("move", "#5fc479"), [TrackKind.Value] = ("sliders-horizontal", "#c792ea"), [TrackKind.Act] = ("person-standing", "#f0a35e"), [TrackKind.Sound] = ("volume-2", "#4fc3c0"), [TrackKind.Say] = ("message-square", "#e8d06a"), [TrackKind.Event] = ("flag", "#f2655b")
    };
    static string Title(Track t) => t.Kind switch { TrackKind.Camera => "Camera", TrackKind.Value => (t.Target == "" ? "" : t.Target.Split('/')[^1] + "  ") + t.Field, TrackKind.Event => "Events", TrackKind.Say when t.Target == "" => t.Name == "" ? "Narrator" : t.Name, TrackKind.Sound when t.Target == "" => "Sound", _ => t.Target == "" ? "This node" : t.Target.Split('/')[^1] };
    public static void Draw(Rect r)
    {
        over = Ui.Over(r); bool live = World.Playing; if (live && Cinema.Main is { Film: { } f } main) { if (Film != f) { Film = f; chosen.Clear(); track = null; } time = main.Now; }
        Bar(r.CutTop(34, 1), live);
        if (Film == null) { Skin.Note(new(r.X, r.Y - 20, r.W, r.H), "film", "No film is open", "Press New film for a cutscene, or open one. Then move the view and press K for the first camera."); return; }
        var ruler = r.CutTop(24, 1); lanes = new(r.X + Names, r.Y, r.W - Names, r.H); Ruler(new(lanes.X, ruler.Y, lanes.W, ruler.H), live); Ui.Box(new(r.X, ruler.Y, Names, ruler.H), Skin.Well); Ui.Text($"{Film.Tracks.Count} tracks", new Rect(r.X + 12, ruler.Y, Names, ruler.H), 11.5f, Skin.Faint);
        if (fit && lanes.W > 50) { fit = false; Fit(); }
        float all = Film.Tracks.Count * Row + 30, most = MathF.Max(0, all - r.H); if (over && !curves && Input.Wheel.Y != 0 && !Input.Down(Key.LeftCtrl) && Ui.Mouse.X < lanes.X) scroll -= Input.Wheel.Y * Row; if (track != shown && (shown = track) != null && Film.Tracks.IndexOf(track!) is >= 0 and var row) scroll = MathF.Min(MathF.Max(scroll, (row + 1) * Row - r.H), row * Row); scroll = Math.Clamp(scroll, 0, most);
        using (Ui.Clip(new(r.X, r.Y, Names - 1, r.H))) for (int i = 0; i < Film.Tracks.Count; ++i) NameRow(new(r.X, r.Y + i * Row - scroll, Names - 1, Row), Film.Tracks[i], live);
        using (Ui.Clip(lanes)) { Ui.Box(lanes, Skin.Well); Work(live); if (curves && track != null) Curves(track); else for (int i = 0; i < Film.Tracks.Count; ++i) Lane(new(lanes.X, r.Y + i * Row - scroll, lanes.W, Row - 1), Film.Tracks[i]); float x = X(time); Ui.Box(new(x - .75f, lanes.Y, 1.5f, lanes.H), record ? Skin.Red : Skin.Accent); if (X(Film.Length) is var end) Ui.Box(new(end, lanes.Y, MathF.Max(0, lanes.Right - end), lanes.H), Color.Black.Fade(.25f)); if (drag == Drag.Box) { var b = Box(); Ui.Box(b, Skin.Accent.Fade(.1f)); Ui.Outline(b, Skin.Accent.Fade(.8f)); } }
        Ui.Box(new(lanes.X - 1, ruler.Y, 1, r.H + 25), Skin.Edge); if (record) Ui.Outline(lanes, Skin.Red.Fade(.6f), 1.5f);
    }
    static Rect Box() { var to = Ui.Mouse; return new(MathF.Min(from.X, to.X), MathF.Min(from.Y, to.Y), MathF.Abs(to.X - from.X), MathF.Abs(to.Y - from.Y)); }
    static void Bar(Rect r, bool live)
    {
        r = r.Shrink(8, 4); var name = Film == null ? "Open a film" : Film.Source != null ? Path.GetFileNameWithoutExtension(Film.Source) : on is { Alive: true, once: false } c && !own ? "Film of " + c.Node.Name : "New film"; float w = Ui.Measure(name, 13) + 44; var pick = r.CutLeft(w, 6);
        if (Skin.Flat(pick, name + (Film != null && Papers.Changed(Film) ? "  •" : ""), "film", "Open another film", filled: false) && !live) Finder.Open("Open a film", Files.All(Kind.Film).Select(f => new Finder.Entry(Path.GetFileNameWithoutExtension(f), "film", () => Show(f), f)).Concat(World.All<Cinema>().Where(c => c.Film != null && c.Film.Source == null && !c.Node.Helper).Select(c => new Finder.Entry("Film of " + c.Node.Name, "film", () => Show(c.Film!, c), "in this scene"))).Append(new("New film", "plus", Make)), pick);
        if (Film == null) { if (!live && Skin.Flat(r.CutLeft(94, 4), "New film", "plus")) Make(); return; } if (live) { Ui.Text("Shows what plays. Stop the game to change it", r, 12.5f, Skin.Faint); return; }
        if (Skin.Tool(r.CutLeft(28, 2), "save", "Save the film", Papers.Changed(Film))) Papers.Save(Film, ".film"); r.CutLeft(8);
        if (Skin.Tool(r.CutLeft(28, 2), "skip-back", "To the start", keys: "Home")) Go(0); if (Skin.Tool(r.CutLeft(28, 2), playing ? "pause" : "play", playing ? "Pause" : "Play it in the scene", playing, "Space")) Toggle();
        if (Skin.Tool(r.CutLeft(28, 2), "circle-dot", "Record: whatever you move or change in the scene gets a cue here", record, "R", color: Skin.Red)) record = !record; var clock = r.CutLeft(150, 8); Ui.Text($"{time:0.00}", clock.X + 8, clock.Y + 3, 16, record ? Skin.Red : Skin.Text, font: Font.Mono); Ui.Text($"/ {Film.Length:0.00} s", clock.X + 66, clock.Y + 5, 13, Skin.Faint, font: Font.Mono);
        if (Skin.Flat(r.CutLeft(84, 4), "Track", "plus", "Add a track")) Skin.Menu(Adding()); if (Skin.Flat(r.CutLeft(70, 4), "Cue", "diamond", "Add a cue to the chosen track with what is true now. K")) KeyNow(); if (Skin.Flat(r.CutLeft(116, 4), "Camera here", "video", "The film's camera is where you look from now, at this time")) KeyCamera(false); if (Skin.Flat(r.CutLeft(70, 12), "Cut", "scissors", "A new shot begins here with this view")) KeyCamera(true);
        if (Skin.Tool(r.CutRight(28, 2), "settings-2", "Settings of the film", inspecting && chosen.Count == 0 && track == null)) { chosen.Clear(); track = null; inspecting = true; seen = Studio.Selected.LastOrDefault(); } if (Skin.Tool(r.CutRight(28, 2), "maximize-2", "Show all of it", keys: "F")) Fit(); if (Skin.Tool(r.CutRight(28, 2), "spline", "Curves of the chosen track", curves, "C")) curves = !curves; if (Skin.Tool(r.CutRight(28, 2), through ? "eye" : "eye-off", through ? "The view looks through the film's camera. Fly with the right button to leave it" : "Look through the film's camera", through)) through = !through;
    }
    static void Make() { Show(new Film()); Skin.Say("Move the view where the film should begin and press Camera here", "film", Skin.Blue, 5); }
    static void Ruler(Rect r, bool live)
    {
        Ui.Box(r, Skin.Raised); using var _ = Ui.Clip(r); float step = 60; foreach (var s in (float[])[.1f, .25f, .5f, 1, 2, 5, 10, 30]) if (s * per >= 56) { step = s; break; }
        for (float t = MathF.Max(0, MathF.Floor(left / step) * step); X(t) < r.Right; t += step) { float x = X(t); Ui.Box(new(x, r.Bottom - 8, 1, 8), Skin.Faint); for (int k = 1; k < 5; ++k) Ui.Box(new(x + step * per * k / 5, r.Bottom - 4, 1, 4), Skin.Faint.Fade(.5f)); Ui.Text(step < 1 ? $"{t:0.0#}" : $"{t:0}", x + 4, r.Y + 3, 11.5f, Skin.Dim); }
        float now = X(time); var c = record ? Skin.Red : Skin.Accent; Ui.Box(new(now - 5, r.Y + 3, 10, 13), c, new Vector4(3, 3, 5, 5)); Ui.Box(new(now - .75f, r.Y + 14, 1.5f, 12), c); if (live) return;
        var id = Ui.Id("film time"); var a = Ui.Press(id, r, false); if (a.Held) { playing = false; Go(Input.Down(Key.LeftAlt) ? T(Ui.Mouse.X) : Snap2(T(Ui.Mouse.X))); if (Ui.Mouse.X > r.Right - 12) left += App.FrameStep * 3; else if (Ui.Mouse.X < r.X + 12) left = MathF.Max(0, left - App.FrameStep * 3); }
    }
    /// <summary>The playhead holds on to cues.</summary>
    static float Snap2(float t) { float near = 5 / per; foreach (var k in Film!.Tracks) foreach (var c in k.Cues) if (MathF.Abs(c.At - t) < near) return c.At; return t; }
    static void NameRow(Rect r, Track t, bool live)
    {
        if (r.Bottom < lanes.Y || r.Y > lanes.Bottom) return; using var g = Ui.Group(Film!.Tracks.IndexOf(t)); var id = Ui.Id("track"); var a = Ui.Press(id, r, false); var (icon, color) = looks[t.Kind]; bool picked = t == track; if (picked) Ui.Box(r, Color.White.Fade(.07f)); else if (a.Warm > 0) Ui.Box(r, Color.White.Fade(.03f * a.Warm));
        Ui.Box(new(r.X, r.Y + 3, 3, r.H - 6), color.Fade(t.Off ? .25f : 1), 1.5f); Ui.Icon(icon, new(r.X + 10, r.Y, 16, r.H), 13, t.Off ? Skin.Faint : color); Ui.Text(Title(t), new Rect(r.X + 32, r.Y, r.W - 60, r.H), 13, t.Off ? Skin.Faint : picked ? Skin.Text : Color.Mix(Skin.Dim, Skin.Text, a.Warm)); if (live) return;
        if ((a.Hover || t.Off) && Skin.Tool(new(r.Right - 25, r.Y + 2, 22, 22), t.Off ? "eye-off" : "eye", t.Off ? "Left out" : "Leave it out", size: 13)) { Edit(t.Off ? "use a track" : "leave out a track", () => t.Off = !t.Off); return; }
        if (a.Clicked) { chosen.Clear(); Choose(null, t); } if (a.Double && Find(t) is { } n) Studio.Select(n); if (a.RightClicked) { Choose(null, t); Menu(t); }
    }
    static Node? Find(Track t) => t.Target == "" ? on is { Alive: true } c && !own ? c.Node : null : Stand().Node.Find(t.Target) ?? World.Find(t.Target);
    static void Menu(Track t)
    {
        int i = Film!.Tracks.IndexOf(t); void Swap(int to) => Edit("move a track", () => { Film!.Tracks.RemoveAt(i); Film.Tracks.Insert(to, t); });
        List<Skin.Item> items = [new("Add a cue here", "diamond", "K", KeyNow), new("Select the node", "mouse-pointer-click", Enabled: Find(t) != null, Do: () => Studio.Select(Find(t)!)), new("Leave it out", "eye-off", On: t.Off, Do: () => Edit("leave out a track", () => t.Off = !t.Off))];
        if (t.Kind == TrackKind.Move) items.AddRange([new("Walk on the ground", "footprints", On: t.Ground, Do: () => Edit("walk on the ground", () => t.Ground = !t.Ground)), new("Point the way it goes", "navigation", On: t.Along, Do: () => Edit("point the way it goes", () => t.Along = !t.Along))]);
        items.AddRange([Skin.Item.Break, new("Move up", "arrow-up", Enabled: i > 0, Do: () => Swap(i - 1)), new("Move down", "arrow-down", Enabled: i < Film.Tracks.Count - 1, Do: () => Swap(i + 1)), new("Delete the track", "trash-2", Danger: true, Do: () => { Edit("delete a track", () => Film.Tracks.Remove(t)); track = null; chosen.Clear(); })]); Skin.Menu(items);
    }
    static void Menu(Cue c, Track t)
    {
        void Each(string label, Action<Cue> act) => Edit(label, () => { foreach (var x in chosen) act(x); }); List<Skin.Item> items = [];
        if (t.Kind == TrackKind.Camera) items.AddRange([new("A new shot begins here", "scissors", On: c.Cut, Do: () => { bool cut = !c.Cut; Each("cut", x => x.Cut = cut); }), Skin.Item.Break]);
        if (t.Kind is TrackKind.Camera or TrackKind.Move or TrackKind.Value) { foreach (var (e, text) in ((Ease, string)[])[(Ease.Smooth, "Smooth, without stopping"), (Ease.Linear, "Even"), (Ease.InOut, "Soft at both ends"), (Ease.In, "Starts slowly"), (Ease.Out, "Ends slowly"), (Ease.Step, "Waits, then jumps"), (Ease.Back, "Goes too far and back"), (Ease.Elastic, "Swings"), (Ease.Bounce, "Bounces"), (Ease.Custom, "A curve of its own")]) items.Add(new(text, On: chosen.TrueForAll(x => x.Ease == e), Do: () => { Each("ease", x => x.Ease = e); if (e == Ease.Custom) curves = true; })); items.Add(Skin.Item.Break); }
        items.AddRange([new("Copy", "copy", "Ctrl C", () => copied = [.. Film!.Tracks.SelectMany(t => t.Cues.Where(chosen.Contains).Select(c => (t, Copy(c, c.At))))]), new("Paste", "clipboard", "Ctrl V", Paste, copied.Count > 0), new("Go there", "skip-forward", Do: () => Go(c.At)), new("Delete", "trash-2", "Del", Delete, Danger: true)]); Skin.Menu(items);
    }
    /// <summary>How long a cue shows as a block. 0 is a point.</summary>
    static float Span(Track t, int i) => t.Kind switch
    {
        TrackKind.Say => Film.Lasts(t, t.Cues[i]), TrackKind.Sound => t.Cues[i].Length > 0 ? t.Cues[i].Length : t.Cues[i].Sound != "" && Sound.Pick(t.Cues[i].Sound) is { } s ? s.Seconds / MathF.Max(.05f, t.Cues[i].Speed) : 1,
        TrackKind.Act => t.Cues[i].Length > 0 ? t.Cues[i].Length : (i + 1 < t.Cues.Count ? t.Cues[i + 1].At : Film!.Length) - t.Cues[i].At, _ => 0
    };
    static (Cue cue, bool edge)? Under(Track t, float x)
    {
        for (int i = t.Cues.Count - 1; i >= 0; --i) { float a = X(t.Cues[i].At), w = Span(t, i) * per; if (w > 0) { if (MathF.Abs(x - a - w) < 5 && w > 14) return (t.Cues[i], true); if (x >= a - 4 && x <= a + w) return (t.Cues[i], false); } else if (MathF.Abs(x - a) < 8) return (t.Cues[i], false); } return null;
    }
    static Track? RowAt(float y) { int i = (int)MathF.Floor((y - lanes.Y + scroll) / Row); return i >= 0 && i < Film!.Tracks.Count ? Film.Tracks[i] : null; }
    /// <summary>The mouse over the lanes.</summary>
    static void Work(bool live)
    {
        var id = Ui.Id("lanes"); var a = Ui.Press(id, lanes, false); var m = Ui.Mouse; if (Ui.Over(lanes) && Input.Wheel != default)
        {
            if (Input.Down(Key.LeftShift) || Input.Wheel.X != 0) left = MathF.Max(0, left - (Input.Wheel.Y + Input.Wheel.X) * 60 / per); else { float t = T(m.X); per = Math.Clamp(per * MathF.Pow(1.18f, Input.Wheel.Y), 4, 900); left = MathF.Max(0, t - (m.X - lanes.X - 14) / per); }
        }
        if (Ui.Over(lanes) && Input.Pressed(Key.Mouse3)) drag = Drag.Pan; if (drag == Drag.Pan) { left = MathF.Max(0, left - Ui.MouseDelta.X / per); if (!Input.Down(Key.Mouse3)) drag = Drag.None; return; } if (live) return;
        bool more = Input.Down(Key.LeftShift) || Input.Down(Key.LeftCtrl); if (curves && track != null) { Bend(a, track); return; }
        var t0 = RowAt(m.Y); var hit = t0 != null ? Under(t0, m.X) : null; if (a.Hover && drag == Drag.None && hit is { edge: true }) Ui.Cursor(3);
        if (a.RightClicked && t0 != null) { if (hit is { } h) { if (!chosen.Contains(h.cue)) Choose(h.cue, t0); Menu(h.cue, t0); } else { Choose(null, t0); Go(Snap(T(m.X))); Menu(t0); } return; }
        if (a.Pressed)
        {
            from = m; if (hit is { } h) { if (more || !chosen.Contains(h.cue)) Choose(h.cue, t0, more); else Choose(null, t0, true); drag = h.edge ? Drag.Length : Drag.Cues; held = [.. chosen.Select(c => (c, c.At, new Vector4(Film!.Lasts2(t0!, c))))]; }
            else if (a.Double && t0 != null) { Choose(null, t0); Go(Snap(T(m.X))); Studio.Later(KeyNow); } else { drag = Drag.Box; if (!more) chosen.Clear(); if (t0 != null) { track = t0; inspecting = true; seen = Studio.Selected.LastOrDefault(); } }
        }
        if (drag == Drag.Cues && Ui.Dragging(id)) { float by = (m.X - from.X) / per, first = held.Min(h => h.at); var lead = held.Find(h => h.cue == chosen[^1]); by = MathF.Max(-first, Snap(lead.at + by) - lead.at); Edit("move cues", () => { foreach (var (c, at, _) in held) c.At = MathF.Round((at + by) * 1000) / 1000; }, "drag"); }
        else if (drag == Drag.Length && Ui.Dragging(id)) Edit("length of a cue", () => { foreach (var (c, at, was) in held) c.Length = MathF.Max(.05f, Snap(at + was.X + (m.X - from.X) / per) - at); }, "length");
        else if (drag == Drag.Box && Ui.Dragging(id)) { var b = Box(); if (!more) chosen.Clear(); for (int i = 0; i < Film!.Tracks.Count; ++i) { float y = lanes.Y + i * Row - scroll; if (y + Row < b.Y || y > b.Bottom) continue; foreach (var c in Film.Tracks[i].Cues) if (X(c.At) >= b.X && X(c.At) <= b.Right && !chosen.Contains(c)) chosen.Add(c); } }
        if (drag != Drag.None && !Input.Down(Key.Mouse1)) { if (drag == Drag.Cues && !((m - from).Length() > 4) && hit is { } h) Go(h.cue.At); drag = Drag.None; }
    }
    static void Diamond(Vector2 at, Color color, bool on, float size = 5.5f) { if (on) { Ui.Line(at - new Vector2(size + 2, 0), at + new Vector2(0, size + 2), Color.White, 2); Ui.Line(at + new Vector2(0, size + 2), at + new Vector2(size + 2, 0), Color.White, 2); Ui.Line(at + new Vector2(size + 2, 0), at - new Vector2(0, size + 2), Color.White, 2); Ui.Line(at - new Vector2(0, size + 2), at - new Vector2(size + 2, 0), Color.White, 2); } for (float y = -size; y <= size; y += 1) { float w = size - MathF.Abs(y); Ui.Box(new(at.X - w, at.Y + y - .5f, w * 2 + .5f, 1.2f), color); } }
    static void Lane(Rect r, Track t)
    {
        if (r.Bottom < lanes.Y || r.Y > lanes.Bottom) return; Ui.Box(r, Color.White.Fade(t == track ? .05f : .02f)); var color = looks[t.Kind].color.Fade(t.Off ? .3f : 1); float mid = r.Center.Y;
        if (t.Kind == TrackKind.Camera)
            for (int i = 0, n = 0; i < t.Cues.Count; ++i)
            {
                if (i > 0 && !t.Cues[i].Cut) continue; int k = i + 1; while (k < t.Cues.Count && !t.Cues[k].Cut) ++k; float a = X(t.Cues[i].At), b = X(k < t.Cues.Count ? t.Cues[k].At : MathF.Max(Film!.Length, t.Cues[^1].At)); ++n; var block = new Rect(a, r.Y + 2, MathF.Max(3, b - a - 1), r.H - 4);
                Ui.Box(block, color.Fade(.28f), 4); Ui.Box(new(a, r.Y + 2, 2, r.H - 4), color, 1); if (block.W > 50) { using var _ = Ui.Clip(block); Ui.Text(t.Cues[i].Look != "" ? t.Cues[i].Look.Split('/')[^1] : $"Shot {n}", a + 14, r.Y + 5, 12, Skin.Text.Fade(.8f)); }
            }
        else if (t.Kind is TrackKind.Move or TrackKind.Value && t.Cues.Count > 1) Ui.Box(new(X(t.Cues[0].At), mid - 1.5f, X(t.Cues[^1].At) - X(t.Cues[0].At), 3), color.Fade(.35f), 1.5f);
        for (int i = 0; i < t.Cues.Count; ++i)
        {
            var c = t.Cues[i]; float x = X(c.At), w = Span(t, i) * per; bool on = chosen.Contains(c);
            if (w > 0)
            {
                var block = new Rect(x, r.Y + 2, MathF.Max(4, w - 1), r.H - 4); Ui.Box(block, color.Fade(on ? .5f : .3f), 4); if (on) Ui.Outline(block, Color.White.Fade(.9f), 1.5f, 4); else Ui.Box(new(x, r.Y + 2, 2, r.H - 4), color, 1);
                using var _ = Ui.Clip(block); Ui.Text(t.Kind == TrackKind.Sound ? Path.GetFileNameWithoutExtension(c.Sound) : c.Text == "" ? "by itself" : c.Text, x + 8, r.Y + 5, 12, Skin.Text);
            }
            else if (t.Kind == TrackKind.Event) { Diamond(new(x, mid), color, on); Ui.Text(c.Text, x + 11, r.Y + 5, 12, Skin.Dim); }
            else Diamond(new(x, mid), t.Kind == TrackKind.Value && t.Field.Contains("Color") ? new Color(c.Value.X, c.Value.Y, c.Value.Z) : color, on);
        }
    }

    // ---- curves
    /// <summary>The numbers of a track that can be drawn: how to read and write them in a cue, and what they are at any time.</summary>
    static (string name, Color color, Func<Cue, float> get, Action<Cue, float> set)[] Channels(Track t)
    {
        static Vector3 With(Vector3 v, int i, float x) { v[i] = x; return v; } static Vector4 With4(Vector4 v, int i, float x) { v[i] = x; return v; } Color[] rgb = [Skin.X, Skin.Y, Skin.Z];
        if (t.Kind is TrackKind.Move or TrackKind.Camera) return [.. Enumerable.Range(0, 3).Select(i => ("XYZ"[i].ToString(), rgb[i], (Func<Cue, float>)(c => (c.Place ?? default)[i]), (Action<Cue, float>)((c, v) => c.Place = With(c.Place ?? default, i, v))))];
        if (t.Kind != TrackKind.Value) return []; var type = Knob.Find(Find(t), t.Field, Stand())?.Type ?? typeof(float); int count = type == typeof(Vector2) ? 2 : type == typeof(Vector3) || type == typeof(Color) ? 3 : type == typeof(Vector4) ? 4 : 1;
        return [.. Enumerable.Range(0, count).Select(i => (count == 1 ? "" : (type == typeof(Color) ? "RGB" : "XYZW")[i].ToString(), count == 1 ? looks[TrackKind.Value].color : i < 3 ? rgb[i] : Skin.Dim, (Func<Cue, float>)(c => c.Value[i]), (Action<Cue, float>)((c, v) => c.Value = count == 1 ? new(v, v, v, 1) : With4(c.Value, i, v))))];
    }
    static float Sample(Track t, int i, float at) => t.Kind == TrackKind.Value ? t.Now(at)[i] : Stand().Node.ToLocal(Stand().Path(t, at))[i];
    static float Y(float v) => lanes.Bottom - 20 - (v - range.low) / (range.high - range.low) * (lanes.H - 40); static float V(float y) => range.low + (lanes.Bottom - 20 - y) / (lanes.H - 40) * (range.high - range.low);
    static void Curves(Track t)
    {
        var all = Channels(t); if (all.Length == 0 || t.Cues.Count == 0) { Skin.Note(lanes, "spline", "No curve here", "Choose a track that moves something or changes a value."); return; }
        if (drag is Drag.None or Drag.Box) { float low = float.MaxValue, high = float.MinValue; for (int i = 0; i < all.Length; ++i) for (float x = lanes.X; x < lanes.Right; x += 12) { float v = Sample(t, i, MathF.Max(0, T(x))); low = MathF.Min(low, v); high = MathF.Max(high, v); } float pad = MathF.Max(.05f, (high - low) * .12f); range = (low - pad, high + pad); }
        float step = MathF.Pow(10, MathF.Floor(MathF.Log10((range.high - range.low) / 2))); if ((range.high - range.low) / step > 8) step *= 2; if ((range.high - range.low) / step > 8) step *= 2.5f; for (float v = MathF.Ceiling(range.low / step) * step; v <= range.high; v += step) { Ui.Box(new(lanes.X, Y(v), lanes.W, 1), Color.White.Fade(MathF.Abs(v) < step * .01f ? .12f : .05f)); Ui.Text($"{v:0.###}", lanes.X + 4, Y(v) - 14, 10.5f, Skin.Faint); }
        for (int i = 0; i < all.Length; ++i)
        {
            Vector2? last = null; for (float x = MathF.Max(lanes.X, X(0)); x <= lanes.Right + 3; x += 3) { var p = new Vector2(x, Y(Sample(t, i, T(x)))); if (last is { } l) Ui.Line(l, p, all[i].color.Fade(.9f), 1.8f); last = p; }
            for (int k = 0; k < t.Cues.Count; ++k) { var c = t.Cues[k]; var p = new Vector2(X(c.At), Y(all[i].get(c))); if (k + 1 < t.Cues.Count && chosen.Contains(c) && MathF.Abs(all[i].get(t.Cues[k + 1]) - all[i].get(c)) > 1e-5f) { var (h1, h2) = Handles(t, k, all[i].get); var q = new Vector2(X(t.Cues[k + 1].At), Y(all[i].get(t.Cues[k + 1]))); var ink = Skin.Text.Fade(c.Ease == Ease.Custom ? .8f : .3f); Ui.Line(p, h1, ink, 1); Ui.Line(q, h2, ink, 1); Ui.Circle(h1, 4, ink); Ui.Circle(h2, 4, ink); } Diamond(p, all[i].color, chosen.Contains(c), 4.5f); }
        }
        Ui.Text(Title(t) + (t.Kind == TrackKind.Value ? "" : "  place in metres"), lanes.Right - 12, lanes.Y + 6, 12, Skin.Dim, Align.Right);
    }
    static (Vector2, Vector2) Handles(Track t, int k, Func<Cue, float> get) { Cue a = t.Cues[k], b = t.Cues[k + 1]; float d = b.At - a.At, v = get(a), w = get(b); return (new(X(a.At + a.Bend.X * d), Y(Maths.Lerp(v, w, a.Bend.Y))), new(X(a.At + a.Bend.Z * d), Y(Maths.Lerp(v, w, a.Bend.W)))); }
    static void Bend(in Act a, Track t)
    {
        var all = Channels(t); var m = Ui.Mouse; if (all.Length == 0) return; bool more = Input.Down(Key.LeftShift) || Input.Down(Key.LeftCtrl);
        (Cue cue, int channel, int handle)? Hit()
        {
            for (int i = 0; i < all.Length; ++i) for (int k = 0; k < t.Cues.Count; ++k) { var c = t.Cues[k]; if (chosen.Contains(c) && k + 1 < t.Cues.Count && MathF.Abs(all[i].get(t.Cues[k + 1]) - all[i].get(c)) > 1e-5f) { var (h1, h2) = Handles(t, k, all[i].get); if ((h1 - m).Length() < 8) return (c, i, 1); if ((h2 - m).Length() < 8) return (c, i, 2); } }
            for (int i = 0; i < all.Length; ++i) foreach (var c in t.Cues) if ((new Vector2(X(c.At), Y(all[i].get(c))) - m).Length() < 9) return (c, i, 0); return null;
        }
        if (a.RightClicked && Hit() is { } r) { if (!chosen.Contains(r.cue)) Choose(r.cue, t); Menu(r.cue, t); return; }
        if (a.Pressed) { from = m; if (Hit() is { } h) { channel = h.channel; handle = h.handle; if (h.handle == 0) { if (more || !chosen.Contains(h.cue)) Choose(h.cue, t, more); drag = Drag.Point; } else { chosen.Remove(h.cue); chosen.Add(h.cue); drag = Drag.Handle; } held = [.. chosen.Select(c => (c, c.At, new Vector4(all[h.channel].get(c))))]; } else if (a.Double) { Go(Snap(T(m.X))); Studio.Later(KeyNow); } else { drag = Drag.Box; if (!more) chosen.Clear(); } }
        if (drag == Drag.Point && (m - from).Length() > 3) { float by = MathF.Max(-held.Min(h => h.at), (m.X - from.X) / per), up = V(m.Y) - V(from.Y); if (Input.Down(Key.LeftShift)) { if (MathF.Abs(m.X - from.X) > MathF.Abs(m.Y - from.Y)) up = 0; else by = 0; } var set = all[Math.Min(channel, all.Length - 1)].set; Edit("move points", () => { foreach (var (c, at, was) in held) { c.At = MathF.Round((at + by) * 100) / 100; set(c, was.X + up); } }, "point"); }
        else if (drag == Drag.Handle && chosen.Count > 0 && (m - from).Length() > 1)
        {
            var c = chosen[^1]; int k = t.Cues.IndexOf(c); if (k >= 0 && k + 1 < t.Cues.Count) { var get = all[channel].get; var b = t.Cues[k + 1]; float x = Maths.Clamp01((T(m.X) - c.At) / (b.At - c.At)), y = Math.Clamp((V(m.Y) - get(c)) / (get(b) - get(c)), -1.5f, 2.5f); Edit("bend a curve", () => { c.Ease = Ease.Custom; c.Bend = handle == 1 ? c.Bend with { X = x, Y = y } : c.Bend with { Z = x, W = y }; }, "handle"); }
        }
        else if (drag == Drag.Box && (m - from).Length() > 4) { var b = Box(); if (!more) chosen.Clear(); foreach (var c in t.Cues) if (all.Any(i => b.Contains(new(X(c.At), Y(i.get(c))))) && !chosen.Contains(c)) chosen.Add(c); }
        if (!Input.Down(Key.Mouse1) && drag != Drag.Pan) { if (drag == Drag.Point && (m - from).Length() <= 3) Go(chosen.LastOrDefault()?.At ?? time); drag = Drag.None; }
    }
    static float Lasts2(this Film _, Track t, Cue c) => Span(t, t.Cues.IndexOf(c));

    // ---- over the scene
    /// <summary>Ways of everything that moves, the camera, and the words, drawn over the view.</summary>
    public static void Guide(Rect r)
    {
        if (!Open || on is not { Alive: true } c) return; using var _ = Ui.Clip(r); bool seen = Lens != null;
        foreach (var t in Film!.Tracks)
        {
            if (t.Off || t.Kind is not (TrackKind.Move or TrackKind.Camera) || t.Cues.Count == 0 || seen && t.Kind == TrackKind.Camera) continue; var color = looks[t.Kind].color.Fade(t == track ? .95f : .4f); Vector3? last = null; float a = t.Cues[0].At, b = t.Cues[^1].At; int n = Math.Clamp((int)((b - a) * 12), 1, 400);
            for (int i = 0; i <= n; ++i) { float at = a + (b - a) * i / n; var p = c.Path(t, at); if (last is { } l && Vector3.Distance(l, p) < 90 && !t.Cues.Exists(k => k.Cut && k.At > at - (b - a) / n && k.At <= at)) Line(l, p, color, 1.6f); last = p; }
            foreach (var k in t.Cues) { var s = Stage.Spot(c.Path(t, k.At)); if (s.Z > .05f) Ui.Circle(new(s.X, s.Y), chosen.Contains(k) ? 5 : 3.2f, chosen.Contains(k) ? Color.White : color); }
        }
        if (!seen && c.Shoot(time) is { } lens)
        {
            float h = MathF.Tan(lens.Fov * .5f * Maths.Degrees), w = h * r.W / r.H; var ink = looks[TrackKind.Camera].color; Vector3 At(float x, float y) => lens.At + Vector3.Transform(new Vector3(x * w, y * h, 1) * .9f, lens.Turn); var corners = (Vector3[])[At(-1, -1), At(1, -1), At(1, 1), At(-1, 1)];
            for (int i = 0; i < 4; ++i) { Line(lens.At, corners[i], ink.Fade(.7f), 1.2f); Line(corners[i], corners[(i + 1) % 4], ink, 1.8f); } Line(At(-.4f, 1.12f), At(0, 1.6f), ink, 1.8f); Line(At(0, 1.6f), At(.4f, 1.12f), ink, 1.8f); Line(At(.4f, 1.12f), At(-.4f, 1.12f), ink, 1.8f);
        }
        float bar = seen && Film.Bars ? MathF.Max(0, (r.H - r.W / 2.39f) / 2) : 0; if (bar > 0) { Ui.Box(new(r.X, r.Y, r.W, bar), Color.Black); Ui.Box(new(r.X, r.Bottom - bar, r.W, bar), Color.Black); }
        if (seen && c.Black > 0) Ui.Box(r, Color.Black.Fade(c.Black * .92f)); if (seen && c.Line(time, out var who, out var shown) is { } words) { float size = Math.Clamp(r.W / 46, 13, 28); var line = (who != "" ? who + ":  " : "") + words; Ui.Text(line, new Rect(r.X, r.Bottom - MathF.Max(bar, 30) - size * 2 + 1.5f, r.W, size * 1.4f), size, Color.Black.Fade(shown), Align.Center, Font.Medium); Ui.Text(line, new Rect(r.X, r.Bottom - MathF.Max(bar, 30) - size * 2, r.W, size * 1.4f), size, Color.White.Fade(shown), Align.Center, Font.Medium); }
    }
    static void Line(Vector3 a, Vector3 b, Color color, float width) { Vector3 s = Stage.Spot(a), e = Stage.Spot(b); if (s.Z > .05f && e.Z > .05f) Ui.Line(new(s.X, s.Y), new(e.X, e.Y), color, width); }
}
