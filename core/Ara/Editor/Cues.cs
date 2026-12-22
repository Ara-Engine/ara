namespace Ara.Editor;

/// <summary>What the inspector shows for the film panel and the graph of movements: the chosen cue, track, state or way, with the fields that count for it.</summary>
static partial class Inspector
{
    static readonly Dictionary<TrackKind, string[]> counts = new()
    {
        [TrackKind.Camera] = ["At", "Cut", "Look", "Frame", "Place", "Turn", "On", "Fov", "Focus", "Aperture", "Shake", "Roll", "Ease"], [TrackKind.Move] = ["At", "Place", "Turn", "On", "Ease"], [TrackKind.Value] = ["At", "Ease"],
        [TrackKind.Act] = ["At", "Length", "Text", "Part", "Fade", "Speed", "From", "Loop"], [TrackKind.Sound] = ["At", "Length", "Sound", "Gain", "Speed", "Fade"], [TrackKind.Say] = ["At", "Length", "Text", "Sound", "Gain"], [TrackKind.Event] = ["At", "Text"]
    };
    static readonly Dictionary<TrackKind, string[]> about = new() { [TrackKind.Camera] = ["Off"], [TrackKind.Move] = ["Target", "Ground", "Along", "Off"], [TrackKind.Value] = ["Target", "Field", "Off"], [TrackKind.Act] = ["Target", "Off"], [TrackKind.Sound] = ["Target", "Off"], [TrackKind.Say] = ["Target", "Name", "Off"], [TrackKind.Event] = ["Off"] };
    /// <summary>A line of text with a list to choose from.</summary>
    internal static bool Pick(Ref at, string name, string tip, string now, Func<IEnumerable<Finder.Entry>>? list, out string next, bool other = false)
    {
        next = now; using var g = Ui.Group(name); Label(at, name, tip, 0, other, out var f, out bool reset); if (reset) { next = ""; return true; } if (!Seen(f)) return false; var id = Ui.Id("pick"); if (answer.Remove(id, out var chosen)) { next = (string)chosen!; return true; }
        if (list != null && Skin.Tool(new(f.Right - 24, f.Y, 24, f.H), "list", "Choose from a list", size: 13)) Finder.Open(name, list().Select(e => e with { Pick = () => answer[id] = e.Name }), f);
        return Ui.Field(list != null ? new(f.X, f.Y, f.W - 27, f.H) : f, "v", ref next);
    }
    static IEnumerable<Finder.Entry> Nodes() => World.Everything().Where(n => !n.Helper).Select(n => new Finder.Entry(World.Find(n.Name) == n ? n.Name : n.Path, Tree.IconOf(n), () => { }, n.Parent?.Path ?? ""));
    static IEnumerable<Finder.Entry> Clips(Model? m) => m?.Clips.Select(c => new Finder.Entry(c.Name, "person-standing", () => { }, $"{c.Seconds:0.0} s")) ?? [];
    static IEnumerable<Finder.Entry> Parts() => ((string[])["upper body", "arms", "left arm", "right arm", "head", "legs", "lower body"]).Select(p => new Finder.Entry(p, "person-standing", () => { }));
    static IEnumerable<Finder.Entry> Sounds() => Files.All(Kind.Sound).Select(p => new Finder.Entry(p, "music", () => { })).Concat(Directory.EnumerateFiles(Path.Combine(App.EngineRoot, "sounds")).Select(p => new Finder.Entry("engine/sounds/" + Path.GetFileName(p), "music", () => { }, "of the engine")));

    /// <summary>The movements of a state, and where each of them lies in the mixture.</summary>
    static void Motions(Ref at, State s)
    {
        int n = s.Motions.Count; bool one = s.By == "" && s.by == null, two = s.Along != "" || s.along != null;
        void Put(string label, int i, Action<Motion>? change) => Graph.SetState(label, Property.Of(typeof(State)).First(p => p.Name == "Motions"), s.Motions.Select((m, k) => { if (k != i) return m; if (change == null) return null; var c = new Motion { Clip = m.Clip, At = m.At, Speed = m.Speed }; change(c); return c; }).OfType<Motion>().ToList());
        for (int i = 0; i < n; ++i)
        {
            var m = s.Motions[i]; int k = i; using var _ = Ui.Group("motion" + i); if (Pick(at, n > 1 ? $"Movement {i + 1}" : "Movement", "", m.Clip, () => Clips(Graph.Model), out var clip, true)) { if (clip == "") { Put("take a movement away", k, null); break; } Put("choose a movement", k, c => c.Clip = clip); }
            if (n > 1 && Value(at, "At", one ? "How often" : two ? "At" : "At " + (s.By == "" ? "value" : s.By), one ? "Compared with the others" : "Here it is played alone", two ? typeof(Vector2) : typeof(float), two ? m.At : m.At.X, null, 12, false, out var v, out bool _)) Put("arrange movements", k, c => c.At = v is Vector2 both ? both : new((float)v!, c.At.Y));
            if (Value(at, "Speed", "Speed", "1 as recorded, -1 backwards", typeof(float), m.Speed, null, 12, m.Speed != 1, out var fast, out bool back)) Put("speed of a movement", k, c => c.Speed = back ? 1 : (float)fast!);
        }
        if (!two || n < 2) return;
        // All of them on a map, to be dragged
        var r = at.Take(170).Shrink(12, 6); r = Rect.Around(r.Center, r.H, r.H); float most = MathF.Max(.1f, s.Motions.Max(m => MathF.Max(MathF.Abs(m.At.X), MathF.Abs(m.At.Y)))) * 1.25f; Ui.Box(r, Skin.Well, 4); Ui.Box(new(r.X, r.Center.Y, r.W, 1), Skin.Line); Ui.Box(new(r.Center.X, r.Y, 1, r.H), Skin.Line); var id = Ui.Id("map"); var a = Ui.Press(id, r, false);
        Vector2 Of(Vector2 v) => r.Center + new Vector2(v.X, -v.Y) / most * r.W / 2; if (a.Pressed) held = Enumerable.Range(0, n).MinBy(i => (Of(s.Motions[i].At) - Ui.Mouse).Length()); if (a.Held && held < n && Ui.MouseDelta != default) { var to = (Ui.Mouse - r.Center) / (r.W / 2) * most; to = new(MathF.Round(to.X, 1), MathF.Round(-to.Y, 1)); if ((Of(s.Motions[held].At) - Ui.Mouse).Length() < 60) Put("arrange movements", held, c => c.At = to); }
        for (int i = 0; i < n; ++i) { var p = Of(s.Motions[i].At); bool on = (p - Ui.Mouse).Length() < 9; Ui.Circle(p, on ? 5 : 4, on ? Color.White : Skin.Accent); if (on || n < 6) Ui.Text(s.Motions[i].Clip, p.X + 8, p.Y - 7, 11, on ? Skin.Text : Skin.Dim); }
        if (Graph.At is { } now) Ui.Circle(Of(now), 5, Skin.Green);
    }
    static int held;

    /// <summary>A state, a way or a layer of the graph.</summary>
    static void States(Rect r) => Scrolled(r, "states", at =>
    {
        void Rows(string key, string title, string icon, object of, string[] skip, Action<string, Property, object?> set, Func<Property, (string, Func<IEnumerable<Finder.Entry>>?)?>? pick = null)
        {
            if (!Header(at, key, title, icon, out _)) return; at.Take(2); foreach (var p in Property.Of(of.GetType()).Where(p => !skip.Contains(p.Name)))
            {
                void Set(object? v) => set(Skin.Words(p.Name).ToLowerInvariant() + " of a " + key, p, v); if (p.Get(of) is string text && pick?.Invoke(p) is var (name, list)) { if (Pick(at, name, p.Tip, text, list, out var next)) Set(next); } else Properties(at, of, [p], (_, v) => Set(v));
                if (p.Name == "When" && of is Link l && Graph.Wrong(l.When) is { } wrong) { float w = r.W - 24, h = Ui.ParagraphHeight(wrong, w, 12); Ui.Paragraph(wrong, at.Take(h + 6).Shrink(12, 2), 12, Skin.Red); }
            }
            at.Take(6);
        }
        if (Graph.State is { } s)
        {
            Rows("state", s.Name, "square", s, ["Spot", "Motions"], Graph.SetState, p => (Skin.Words(p.Name), null)); Motions(at, s); var row = at.Take(28).Shrink(12, 2);
            if (Skin.Flat(row, "Add a movement", "plus", "Several movements are mixed by a value, or one is picked by chance")) Finder.Open("Which movement", Clips(Graph.Model).Select(e => e with { Pick = () => Graph.SetState("add a movement", Property.Of(typeof(State)).First(p => p.Name == "Motions"), new List<Motion>([.. s.Motions, new() { Clip = e.Name }])) }), row); at.Take(6);
        }
        if (Graph.Way is { } way) Rows("way", $"{way.From}  →  {way.To}", "arrow-right", way, [], Graph.SetWay, p => (Skin.Words(p.Name), p.Name is "From" or "To" ? () => Graph.Layer!.States.Select(s => new Finder.Entry(s.Name, "square", () => { })) : null));
        if (Graph.Layer is { } layer) Rows("layer", "Layer " + layer.Name, "layers", layer, ["States", "Links"], Graph.SetLayer, p => (Skin.Words(p.Name), p.Name == "Bones" ? Parts : null)); Rows("moves", "Movements", "workflow", Graph.Moves!, ["Layers"], Graph.SetAll);
    });

    static void Cues(Rect r)
    {
        var film = Timeline.Film!; var track = Timeline.Picked; var cues = Timeline.Chosen;
        Scrolled(r, "cues", at =>
        {
            if (cues.Count > 0 && film.Tracks.Find(t => t.Cues.Contains(cues[^1])) is { } t)
            {
                var c = cues[^1]; if (Header(at, "cue", cues.Count > 1 ? $"{cues.Count} cues" : t.Kind switch { TrackKind.Camera => "Camera", TrackKind.Move => "Place of " + t.Target, TrackKind.Value => t.Field, TrackKind.Act => "Movement of " + t.Target, TrackKind.Sound => "Sound", TrackKind.Say => "Words", _ => "Event" }, "diamond", out _))
                {
                    var plain = (Cue)Plain(typeof(Cue))!; var who = t.Target == "" ? null : World.Find(t.Target); at.Take(2);
                    foreach (var name in counts[t.Kind])
                    {
                        var p = Property.Of(typeof(Cue)).First(p => p.Name == name); var now = p.Get(c); void Set(object? v) => Timeline.Set(Skin.Words(name).ToLowerInvariant() + " of a cue", p, v);
                        if (now is string text)
                        {
                            var (label, list) = (t.Kind, name) switch { (_, "Look") => ("Looks at", (Func<IEnumerable<Finder.Entry>>?)Nodes), (_, "On") => ("Rides on", Nodes), (TrackKind.Act, "Text") => ("Movement", () => Clips(who?.Below<ModelView>().FirstOrDefault(v => v.Model != null)?.Model)), (TrackKind.Say, "Text") => ("Words", null), (_, "Text") => ("Name", null), (_, "Part") => ("Part of the body", Parts), (TrackKind.Say, "Sound") => ("Voice", Sounds), _ => ("Sound", Sounds) };
                            if (Pick(at, label, p.Tip, text, list, out var next, text != "" && name != "Text")) Set(next); continue;
                        }
                        // A value that may be missing can be given and taken away
                        if (name is "Place" or "Turn" && now == null) { var row = Label(at, name, p.Tip, 0, false, out var f, out _, true); if (Skin.Flat(f, name == "Turn" ? c.Look != "" ? "looks at it" : "by itself" : "where it was", "plus", "Give it one")) Set(name == "Place" ? Vector3.Zero : Quaternion.Identity); continue; }
                        Properties(at, c, [p], (_, v) => Set(v));
                    }
                    if (t.Kind == TrackKind.Value) { var type = Knob.Find(who, t.Field, new() { Film = film })?.Type ?? typeof(float); if (Value(at, "Value", Skin.Words(t.Field.Split('.')[^1]), "", type, Knob.As(type, c.Value), null, 0, false, out var v, out _)) Timeline.Set("value of a cue", Property.Of(typeof(Cue)).First(p => p.Name == "Value"), Knob.Of(v)); }
                    if (c.Ease == Ease.Custom && t.Kind is TrackKind.Camera or TrackKind.Move or TrackKind.Value) Properties(at, c, Property.Of(typeof(Cue)).Where(p => p.Name == "Bend"), (p, v) => Timeline.Set("bend a curve", p, v)); at.Take(6);
                }
                track = t;
            }
            if (track != null && film.Tracks.Contains(track) && Header(at, "track", "Track", "rows-3", out _))
            {
                at.Take(2); foreach (var name in about[track.Kind])
                {
                    var p = Property.Of(typeof(Track)).First(p => p.Name == name); void Set(object? v) => Timeline.SetTrack(Skin.Words(name).ToLowerInvariant() + " of a track", p, v);
                    if (p.Get(track) is string text) { if (Pick(at, name == "Target" ? "Node" : name == "Name" ? "Who speaks" : name, p.Tip, text, name == "Target" ? Nodes : null, out var next)) Set(next); } else Properties(at, track, [p], (_, v) => Set(v));
                }
                at.Take(6);
            }
            if (Header(at, "film", "Film", "film", out _)) { at.Take(2); Properties(at, film, Property.Of(typeof(Film)).Where(p => p.Name != "Tracks"), (p, v) => Timeline.SetFilm(Skin.Words(p.Name).ToLowerInvariant() + " of the film", p, v)); }
        });
    }
}
