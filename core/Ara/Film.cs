namespace Ara;

/// <summary>What a track of a film does with its cues.</summary>
public enum TrackKind
{
    /// <summary>Where the picture is taken from: cuts, moves, lens, focus, shake.</summary>
    Camera,
    /// <summary>Moves a node from place to place.</summary>
    Move,
    /// <summary>Changes a number, a colour or a switch of a component.</summary>
    Value,
    /// <summary>Plays movements of a figure.</summary>
    Act,
    /// <summary>Sounds and music.</summary>
    Sound,
    /// <summary>What somebody says, as subtitles and with moving lips.</summary>
    Say,
    /// <summary>Tells the game that a moment has come.</summary>
    Event
}

/// <summary>One moment on a track. Which fields count depends on the kind of the track.</summary>
public sealed class Cue
{
    /// <summary>Seconds from the start of the film.</summary>
    public float At;
    /// <summary>Seconds it lasts. 0 is as long as it takes: until the words are said, or until the next movement.</summary>
    public float Length;

    /// <summary>Metres from the node that plays the film, or from the one in On. Empty is where it was when the film began: for a camera, the view of the player.</summary>
    public Vector3? Place;
    /// <summary>How it is turned. Empty faces the way it goes, for whoever walks, and keeps what it had for everything else.</summary>
    public Quaternion? Turn;
    /// <summary>Path of a node that Place and Turn are measured from, such as a car that the camera rides on.</summary>
    public string On = "";

    /// <summary>A new shot begins here, without a way from the last one.</summary>
    public bool Cut;
    /// <summary>Path of a node the camera keeps in view. With a figure it is the head.</summary>
    public string Look = "";
    /// <summary>Where that is in the picture: 0, 0 is the middle, -.33 a third to the left, 1 the edge. A little up looks better than the middle.</summary>
    public Vector2 Frame;
    /// <summary>Degrees the picture leans.</summary>
    public float Roll;
    /// <summary>Degrees the lens sees from bottom to top: 60 is wide, 35 usual, 20 a close portrait from far away.</summary>
    [Range(5, 110)] public float Fov = 38;
    /// <summary>Metres to what is sharp. 0 is whatever it looks at.</summary>
    public float Focus;
    /// <summary>How blurred everything else is. 0 is sharp everywhere.</summary>
    [Range(0, 20)] public float Aperture;
    /// <summary>Held by hand: .2 breathes, 1 runs.</summary>
    [Range(0, 2)] public float Shake;

    /// <summary>The value: one number in X, or a point, or a colour. A switch is on above .5.</summary>
    public Vector4 Value;
    /// <summary>Name of the movement, the words that are said, or the name of the event.</summary>
    public string Text = "";
    /// <summary>Sound file: what is heard, or the voice that says the words.</summary>
    public string Sound = "";
    [Range(0, 2)] public float Gain = 1;
    /// <summary>How fast a movement or a sound plays.</summary>
    public float Speed = 1;
    /// <summary>Seconds into the movement at which it starts.</summary>
    public float From;
    /// <summary>Seconds in which it comes in over what was there before.</summary>
    public float Fade = .3f;
    /// <summary>Only this part of the body does it, such as "upper body" or "right arm". The rest goes on.</summary>
    public string Part = "";
    /// <summary>Starts over at its end. Off keeps the last pose.</summary>
    public bool Loop = true;

    /// <summary>How it gets from here to the next one. Smooth runs through without stopping, and starts and ends softly.</summary>
    public Ease Ease = Ease.Smooth;
    /// <summary>The two handles of a curve of your own, for Ease.Custom: x and y of the first, then of the second, from 0 to 1.</summary>
    public Vector4 Bend = new(.4f, 0, .6f, 1);
}

/// <summary>Everything one thing does in a film.</summary>
public sealed class Track
{
    public TrackKind Kind;
    /// <summary>Path of the node it is about: below the node that plays the film, or anywhere in the world. Empty is that node itself.</summary>
    public string Target = "";
    /// <summary>What it changes: "Light.Power", "Scale", "Active", or without a target "Weather.Rain", "Picture.Exposure", "Time.Scale" and "Film.Black".</summary>
    public string Field = "";
    /// <summary>Who speaks, in the subtitles. Empty takes the name of the target.</summary>
    public string Name = "";
    /// <summary>Stands on whatever is below, for walking over uneven ground.</summary>
    public bool Ground;
    /// <summary>Points the way it goes, as cars and planes do. People always do.</summary>
    public bool Along;
    public bool Off;
    public List<Cue> Cues = [];

    /// <summary>The last cue that has come at this time, or -1.</summary>
    internal int Before(float time) { int i = Cues.Count - 1; while (i >= 0 && Cues[i].At > time + 1e-4f) --i; return i; }
    /// <summary>It goes on from this cue to the next, and does not stop or cut there.</summary>
    internal bool Runs(int i) => i >= 0 && i + 1 < Cues.Count && !Cues[i + 1].Cut && Cues[i + 1].At > Cues[i].At + 1e-4f;
    /// <summary>In the order of time. Those at the same moment stay as they were added.</summary>
    /// <summary>By time. Where one shot ends as the next begins, the cut comes last.</summary>
    internal void Sort() { for (int i = 1; i < Cues.Count; ++i) { var c = Cues[i]; int k = i; for (; k > 0 && (MathF.Abs(Cues[k - 1].At - c.At) < .001f ? Cues[k - 1].Cut && !c.Cut : Cues[k - 1].At > c.At); --k) Cues[k] = Cues[k - 1]; Cues[k] = c; } }
    internal Cue Add(Cue c) { Cues.Add(c); Sort(); return c; }

    /// <summary>The curve through four neighbours, at a time between a and b. Smooth runs through a and b without stopping, unless one is the end or stands still.
    /// Then it takes rest seconds to come up to speed and to stop, however long the way is. Fit never goes beyond the values themselves.</summary>
    internal Vector4 Curve(int i, float time, float rest, Vector4 before, Vector4 a, Vector4 b, Vector4 after, bool fit = false)
    {
        var from = Cues[i]; if (!Runs(i)) return a; var to = Cues[i + 1]; float d = to.At - from.At, k = Maths.Clamp01((time - from.At) / d);
        if (from.Ease != Ease.Smooth) return Vector4.Lerp(a, b, from.Ease == Ease.Custom ? Bezier(from.Bend, k) : from.Ease.At(k));
        static bool Same(Vector4 x, Vector4 y) => Vector4.DistanceSquared(x, y) < 1e-8f; if (Same(a, b)) return a;
        bool through = Runs(i - 1) && Cues[i - 1].Ease == Ease.Smooth && !Same(before, a), on = Runs(i + 1) && to.Ease == Ease.Smooth && !Same(b, after);
        // A shot already moves when it begins, and still moves when the next one cuts in
        bool running = !through && from.Cut, leaving = !on && i + 2 < Cues.Count && Cues[i + 2].Cut && Cues[i + 2].At - to.At < .12f;
        float soft = through || running ? 0 : MathF.Min(.5f, rest / d), stop = on || leaving ? 0 : MathF.Min(.5f, rest / d), all = 1 - (soft + stop) / 2;
        k = k < soft ? k * k / (2 * soft) / all : k > 1 - stop ? 1 - (1 - k) * (1 - k) / (2 * stop) / all : (k - soft / 2) / all;
        var way = b - a; Vector4 m = through ? Slope(before, a, b, from.At - Cues[i - 1].At, d, fit) * d * all : way, n = on ? Slope(a, b, after, d, Cues[i + 2].At - to.At, fit) * d * all : way;
        float k2 = k * k, k3 = k2 * k; return a * (2 * k3 - 3 * k2 + 1) + m * (k3 - 2 * k2 + k) + b * (3 * k2 - 2 * k3) + n * (k3 - k2);
    }
    static Vector4 Slope(Vector4 a, Vector4 b, Vector4 c, float before, float after, bool fit)
    {
        if (!fit) return (c - a) / (before + after); Vector4 p = (b - a) / before, q = (c - b) / after; static float One(float p, float q) => p * q <= 0 ? 0 : 2 * p * q / (p + q); return new(One(p.X, q.X), One(p.Y, q.Y), One(p.Z, q.Z), One(p.W, q.W));
    }
    /// <summary>The height of a curve with two handles at this x.</summary>
    internal static float Bezier(Vector4 h, float x)
    {
        static float At(float a, float b, float t) => ((1 - 3 * b + 3 * a) * t + 3 * b - 6 * a) * t * t + 3 * a * t; float low = 0, high = 1, t = x;
        for (int i = 0; i < 20; ++i) { float now = At(Maths.Clamp01(h.X), Maths.Clamp01(h.Z), t); if (MathF.Abs(now - x) < 1e-5f) break; if (now < x) low = t; else high = t; t = (low + high) / 2; }
        return At(h.Y, h.W, t);
    }
    internal Vector4 Now(float time)
    {
        int i = Math.Max(0, Before(time)); Vector4 V(int k) => Cues[Math.Clamp(k, 0, Cues.Count - 1)].Value; return Curve(i, time, .4f, V(i - 1), V(i), V(i + 1), V(i + 2), true);
    }
}

/// <summary>
/// A cutscene, or anything that moves by a plan: cameras, people, lights, sounds and words on tracks. Write it in C#, or build it in the editor and save it as a file.
/// Film.Play("intro.film") shows it. The names in it are those of nodes in the world, or below the node it is played at.
/// </summary>
public sealed class Film : Document
{
    /// <summary>Seconds until it ends. 0 is when the last cue has ended.</summary>
    public float Seconds;
    /// <summary>The player may leave it early by holding a key. Everything is then as it would be at the end.</summary>
    public bool Skippable = true;
    /// <summary>Black bars above and below while its camera is on.</summary>
    public bool Bars = true;
    /// <summary>Seconds in which the picture goes back to the camera of the game at the end. 0 cuts.</summary>
    public float Return;
    public List<Track> Tracks = [];

    /// <summary>Play a film from a file. It takes the picture if it has a camera, and gives it back at the end. Places in it are counted from a node, or from the middle of the world.</summary>
    public static Cinema Play(string path, Node? at = null) { var f = Load(typeof(Film), path) as Film; if (f == null) Log.Error($"There is no film {path}"); return (f ?? new()).Play(at); }
    /// <summary>Play it now.</summary>
    public Cinema Play(Node? at = null) { var n = at?.Spawn("Film") ?? World.Spawn("Film"); n.Helper = true; var c = n.Add<Cinema>(c => { c.Film = this; c.once = true; }); return c.Ready(); }
    /// <summary>A film has the picture now. The controls of the game answer nothing, and only films draw on the screen.</summary>
    public static bool Showing => Cinema.Main != null;

    /// <summary>How long it is.</summary>
    [Hide] public float Length { get { if (Seconds > 0) return Seconds; float end = 0; foreach (var t in Tracks) if (!t.Off) foreach (var c in t.Cues) end = MathF.Max(end, c.At + Lasts(t, c)); return end; } }
    internal static float Lasts(Track t, Cue c) => c.Length > 0 ? c.Length : t.Kind == TrackKind.Say ? c.Sound != "" && Ara.Sound.Pick(c.Sound) is { } s ? s.Seconds + .3f : Face.Length(c.Text) + .7f : 0;

    // ---- in code
    /// <summary>The track of this kind for this target. Made when there is none.</summary>
    public Track Track(TrackKind kind, string target = "", string field = "")
    {
        foreach (var t in Tracks) if (t.Kind == kind && t.Target == target && t.Field == field) return t;
        var made = new Track { Kind = kind, Target = target, Field = field }; Tracks.Add(made); return made;
    }
    /// <summary>One shot, from a cut until the next. It moves from one place to another if you give both, and can keep somebody in view, with a longer lens at the end than at the start.</summary>
    /// <remarks>look is the path of a node it looks at; without one, toward is a point to look at. frame says where that stands in the picture, from -1 to 1: 0, .2 leaves less room above a head.
    /// fov is how many degrees the lens sees from bottom to top, zoom what it has at the end. aperture blurs what is nearer or further than what it looks at.
    /// shake .2 breathes as if held by hand, 1 runs. on is the path of a node that the camera rides on.</remarks>
    public Film Shot(float at, float seconds, Vector3 from, Vector3? to = null, string look = "", Vector3? toward = null, Vector2 frame = default, float fov = 38, float zoom = 0, float focus = 0, float aperture = 0, float shake = .15f, float roll = 0, string on = "", Ease ease = Ease.Smooth)
    {
        Cue One(float when, Vector3 place, float lens) => new() { At = when, Place = place, Turn = look == "" && toward is { } p ? Maths.Look(p - place) : null, Look = look, Frame = frame, Fov = lens, Focus = focus, Aperture = aperture, Shake = shake, Roll = roll, On = on, Ease = ease };
        var t = Track(TrackKind.Camera); var first = One(at, from, fov); first.Cut = true; t.Add(first); t.Add(One(MathF.Round(at + seconds, 3), to ?? from, zoom > 0 ? zoom : fov)); return this;
    }
    /// <summary>Move something through places at their times. Whoever can walk does so by itself.</summary>
    public Film Move(string who, params ReadOnlySpan<(float at, Vector3 place)> way) { var t = Track(TrackKind.Move, who); foreach (var (at, place) in way) t.Add(new() { At = at, Place = place }); return this; }
    /// <summary>Be here at this time, and look this way: degrees from +Z towards +X.</summary>
    public Film Move(string who, float at, Vector3? place, float yaw, Ease ease = Ease.Smooth) { Track(TrackKind.Move, who).Add(new() { At = at, Place = place, Turn = Maths.Yaw(yaw), Ease = ease }); return this; }
    /// <summary>Play a movement of a figure. Empty gives it back to what it does by itself.</summary>
    public Film Act(string who, float at, string movement, float seconds = 0, string part = "", float fade = .3f, float speed = 1, float from = 0, bool loop = true) { Track(TrackKind.Act, who, part).Add(new() { At = at, Text = movement, Length = seconds, Part = part, Fade = fade, Speed = speed, From = from, Loop = loop }); return this; }
    /// <summary>Somebody says something: subtitles, moving lips, and a voice if there is a sound. Nobody in particular when who is empty.</summary>
    public Film Say(string who, float at, string words, float seconds = 0, string sound = "", string? name = null) { var t = Track(TrackKind.Say, who); if (name != null) t.Name = name; t.Add(new() { At = at, Text = words, Length = seconds, Sound = sound }); return this; }
    /// <summary>Play a sound, from a node or from everywhere.</summary>
    public Film Sound(float at, string sound, float gain = 1, string from = "", float pitch = 1, float seconds = 0, float fade = .3f) { Track(TrackKind.Sound, from).Add(new() { At = at, Sound = sound, Gain = gain, Speed = pitch, Length = seconds, Fade = fade }); return this; }
    /// <summary>Change a value over time: Set("Lamp", "Light.Power", (0, 0), (2, 40)).</summary>
    public Film Set(string who, string field, params ReadOnlySpan<(float at, float value)> way) { var t = Track(TrackKind.Value, who, field); foreach (var (at, v) in way) t.Add(new() { At = at, Value = new(v, v, v, 1) }); return this; }
    /// <summary>The same with a colour.</summary>
    public Film Set(string who, string field, float at, Color value, Ease ease = Ease.Smooth) { Track(TrackKind.Value, who, field).Add(new() { At = at, Value = new(value.R, value.G, value.B, value.A), Ease = ease }); return this; }
    /// <summary>Fade to black, or to the picture with 0.</summary>
    public Film Black(params ReadOnlySpan<(float at, float black)> way) => Set("", "Film.Black", way);
    /// <summary>Tell the game: Film.Play(...).On("door", () => ...).</summary>
    public Film Event(float at, string name) { Track(TrackKind.Event).Add(new() { At = at, Text = name }); return this; }
}

/// <summary>A number, colour or switch somewhere in the world that a film can turn.</summary>
sealed class Knob
{
    public Type Type = typeof(float); Func<object?> get = null!; Action<object> set = null!; Action<float>? quick; Vector4 last; bool sent;
    static readonly Type[] kinds = [typeof(float), typeof(double), typeof(int), typeof(bool), typeof(Vector2), typeof(Vector3), typeof(Vector4), typeof(Color)];
    internal static bool Fits(Type t) => Array.IndexOf(kinds, t) >= 0;
    /// <summary>Find "Light.Power" on a node, or "Weather.Rain" anywhere.</summary>
    public static Knob? Find(Node? node, string field, Cinema film)
    {
        var words = field.Split('.'); object? of; int k = 1;
        switch (words[0])
        {
            case "Film" when words.Length == 2: return words[1] == "Black" ? new() { get = () => film.Black, set = v => film.Black = (float)v, quick = v => film.Black = v } : null;
            case "Time" when words.Length == 2: return words[1] == "Scale" ? new() { get = () => Time.Scale, set = v => Time.Scale = (float)v, quick = v => Time.Scale = v } : null;
            case "Weather": of = World.Weather; break; case "Picture": of = World.Picture; break;
            case "Scale": return node == null ? null : new() { Type = typeof(Vector3), get = () => node.LocalScale, set = v => node.LocalScale = (Vector3)v };
            case "Active": return node == null ? null : new() { Type = typeof(bool), get = () => node.Active, set = v => node.Active = (bool)v };
            default: of = node == null ? null : Holder(node, words[0]); break;
        }
        for (; of != null && k < words.Length; ++k)
        {
            var p = Property.Of(of.GetType()).FirstOrDefault(p => p.Name == words[k]); if (p == null) return null;
            if (k + 1 < words.Length) { of = p.Get(of); continue; }
            if (!Fits(p.Type)) return null; var owner = of; return new() { Type = p.Type, get = () => p.Get(owner), set = v => p.Set(owner, v), quick = p.Type == typeof(float) ? p.Setter(owner) : null };
        }
        return null;
    }
    static Component? Holder(Node n, string type) { foreach (var c in n.Components) if (c.GetType().Name == type) return c; foreach (var k in n.Children) if (Holder(k, type) is { } found) return found; return null; }
    public Vector4 Value
    {
        get => Of(get());
        set
        {
            if (sent && value == last) return; last = value; sent = true; if (quick != null) { quick(value.X); return; }
            set(As(Type, value));
        }
    }
    public static Vector4 Of(object? v) => v switch { float f => new(f, f, f, 1), double d => new((float)d), int i => new(i), bool b => new(b ? 1 : 0), Vector2 a => new(a, 0, 0), Vector3 a => new(a, 0), Vector4 a => a, Color c => new(c.R, c.G, c.B, c.A), _ => default };
    public static object As(Type t, Vector4 v) => t == typeof(float) ? v.X : t == typeof(double) ? (double)v.X : t == typeof(int) ? (int)MathF.Round(v.X) : t == typeof(bool) ? v.X > .5f : t == typeof(Vector2) ? new Vector2(v.X, v.Y) : t == typeof(Vector3) ? v.XYZ() : t == typeof(Color) ? new Color(v.X, v.Y, v.Z, v.W) : v;
    /// <summary>Forget what was sent, after something else changed it.</summary>
    public void Again() => sent = false;
}
