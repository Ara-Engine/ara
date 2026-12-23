namespace Ara;

/// <summary>Something with a file of its own that code and the editor both write, such as Moves and Film. Without a file it is saved inside the scene.</summary>
public abstract class Document
{
    /// <summary>The file it came from.</summary>
    [Hide] public string? Source { get; internal set; }
    static readonly Dictionary<string, Document> cache = [];
    internal static Document? Load(Type type, string path)
    {
        if (cache.TryGetValue(path, out var known) && known.GetType() == type) return known;
        if (Assets.Find(path) is not { } full) return null;
        try
        {
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(full)); var made = (Document)Activator.CreateInstance(type)!;
            Serial.Fill(made, json.RootElement); made.Source = path; return cache[path] = made;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException) { Log.Error($"Cannot read {path}: {e.Message}"); return null; }
    }
    /// <summary>Write it to a file, by its own name unless another is given.</summary>
    public void Save(string? path = null)
    {
        Source = path ?? Source ?? throw new InvalidOperationException("It needs a file name the first time"); cache[Source] = this;
        var full = Assets.Full(Source); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllText(full, Serial.Text(this));
    }
}

/// <summary>One movement of a state.</summary>
public sealed class Motion
{
    public string Clip = "";
    /// <summary>The values at which it is played alone: speed, or to the side and forward. Without a value to follow, X is how often it is picked compared with the others.</summary>
    public Vector2 At = Vector2.One;
    /// <summary>1 as recorded, -1 backwards.</summary>
    public float Speed = 1;
}

/// <summary>What a figure does until something makes it do something else: one movement, one of several, or a mixture that follows a value.</summary>
public sealed class State
{
    public string Name = "";
    public List<Motion> Motions = [];
    /// <summary>The value the mixture follows, such as speed, or side together with forward in Along. Empty picks one of the movements by chance.</summary>
    public string By = "", Along = "";
    public bool Loop = true;
    /// <summary>The movement moves the figure over the ground, instead of the code.</summary>
    public bool Travel;
    /// <summary>Its place in the graph of the editor.</summary>
    public Vector2 Spot;
    internal Func<float>? by, along;
}

/// <summary>A way from one state to another.</summary>
public sealed class Link
{
    /// <summary>Names of states, with commas between them. * is any.</summary>
    public string From = "*", To = "";
    /// <summary>When: such as "speed > .5 and not low". Empty as soon as After allows it.</summary>
    public string When = "";
    /// <summary>Seconds in which the old movement dies out.</summary>
    public float Fade = .2f;
    /// <summary>Not before this share of the movement is over, 1 being its end. 0 at any time.</summary>
    [Range(0, 1)] public float After;
    internal Func<bool>? when;
}

/// <summary>Something that happens at a moment of a movement: figure.Moment hears of it, and it may have a sound.</summary>
public sealed class Moment
{
    public string Clip = "", Name = "", Sound = "";
    /// <summary>Seconds after the start of the movement.</summary>
    public float At;
}

/// <summary>States for a part of the body, on top of the layers before it.</summary>
public sealed class Layer
{
    public string Name = "";
    /// <summary>Which bones: "upper body", "arms", "left arm", "head", "legs", or the name of a bone and all that hangs on it. Several with commas, a minus leaves some out. Empty is everything.</summary>
    public string Bones = "";
    /// <summary>How much of it shows, from 0 to 1, as a number or by values: "ready * .5". Empty is all.</summary>
    public string Weight = "";
    /// <summary>Adds how its movements differ from their first moment, instead of replacing what is below.</summary>
    public bool Additive;
    /// <summary>Holds the direction it has in its own movement, so that arms that aim do not sway with the hips that run.</summary>
    public bool Steady = true;
    public List<State> States = [];
    public List<Link> Links = [];

    /// <summary>A movement that repeats. No clip is a state in which the layer does nothing.</summary>
    public State State(string name, string clip = "", float speed = 1, bool travel = false) => Add(new() { Name = name, Motions = clip == "" ? [] : [new() { Clip = clip, Speed = speed }], Travel = travel });
    /// <summary>A movement that plays once and then goes on to another state, or stays as it ends.</summary>
    public State Once(string name, string clip, string then = "", float speed = 1, bool travel = false, float fade = .2f)
    {
        if (then != "") Links.Add(new() { From = name, To = then, After = 1, Fade = fade });
        return Add(new() { Name = name, Motions = [new() { Clip = clip, Speed = speed }], Loop = false, Travel = travel });
    }
    /// <summary>Another one of these each time, those with a higher number more often.</summary>
    public State Any(string name, params (string clip, float often)[] clips) => Add(new() { Name = name, Motions = [.. clips.Select(c => new Motion { Clip = c.clip, At = new(c.often, 1) })] });
    /// <summary>A mixture by one value: each movement comes with the value at which it is played alone. By speed, steps stay in time with each other and with the ground.</summary>
    public State Blend(string name, string by, params (string clip, float at)[] clips) => Add(new() { Name = name, By = by, Motions = [.. clips.Select(c => new Motion { Clip = c.clip, At = new(c.at, 0) })] });
    public State Blend(string name, Func<float> by, params (string clip, float at)[] clips) { var s = Blend(name, "", clips); s.by = by; return s; }
    /// <summary>A mixture by two values, such as "side" and "forward": each movement comes with both. A clip is played backwards when it stands for the opposite of the way it walks.</summary>
    public State Blend(string name, string side, string forward, params (string clip, float side, float forward)[] clips) => Add(new() { Name = name, By = side, Along = forward, Motions = [.. clips.Select(c => new Motion { Clip = c.clip, At = new(c.side, c.forward) })] });
    /// <summary>Change from one state to another when something is so, such as "speed > .5 and not low". From * is from any. After is the share of the movement that has to be over first.</summary>
    public Link Go(string from, string to, string when = "", float fade = .2f, float after = 0) { var l = new Link { From = from, To = to, When = when, Fade = fade, After = after }; Links.Add(l); return l; }
    public Link Go(string from, string to, Func<bool> when, float fade = .2f, float after = 0) { var l = Go(from, to, "", fade, after); l.when = when; return l; }
    State Add(State s) { States.Add(s); return s; }
    public State? Find(string name) => States.Find(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// How a figure gets from one movement to the next: states, and what leads from one to another. Give it to Animator.Moves.
/// It knows speed, forward, side, up (in m/s), turn (in degrees per second), grounded, swimming, time and done by itself; the game adds its own with figure["low"] = true and figure.Fire("hit").
/// </summary>
public sealed class Moves : Document
{
    /// <summary>The first one is the whole body.</summary>
    public List<Layer> Layers = [new() { Name = "body" }];
    public List<Moment> Moments = [];
    /// <summary>Load a file made in the editor. The same file is shared by every figure that uses it.</summary>
    public static Moves? Load(string path) => Load(typeof(Moves), path) as Moves;
    internal int Version; // counted up by the editor, so that figures follow a change while they play

    Layer Body { get { if (Layers.Count == 0) Layers.Add(new() { Name = "body" }); return Layers[0]; } }
    /// <inheritdoc cref="Layer.State"/>
    public State State(string name, string clip = "", float speed = 1, bool travel = false) => Body.State(name, clip, speed, travel);
    /// <inheritdoc cref="Layer.Once"/>
    public State Once(string name, string clip, string then = "", float speed = 1, bool travel = false, float fade = .2f) => Body.Once(name, clip, then, speed, travel, fade);
    /// <inheritdoc cref="Layer.Any"/>
    public State Any(string name, params (string clip, float often)[] clips) => Body.Any(name, clips);
    /// <summary>A mixture by one value: each movement comes with the value at which it is played alone. By speed, steps stay in time with each other and with the ground.</summary>
    public State Blend(string name, string by, params (string clip, float at)[] clips) => Body.Blend(name, by, clips);
    public State Blend(string name, Func<float> by, params (string clip, float at)[] clips) => Body.Blend(name, by, clips);
    /// <summary>A mixture by two values, such as "side" and "forward".</summary>
    public State Blend(string name, string side, string forward, params (string clip, float side, float forward)[] clips) => Body.Blend(name, side, forward, clips);
    /// <summary>Change from one state to another when something is so, such as "speed > .5 and not low". From * is from any. After is the share of the movement that has to be over first.</summary>
    public Link Go(string from, string to, string when = "", float fade = .2f, float after = 0) => Body.Go(from, to, when, fade, after);
    public Link Go(string from, string to, Func<bool> when, float fade = .2f, float after = 0) => Body.Go(from, to, when, fade, after);
    /// <summary>States of their own for a part of the body: "upper body", "arms", "head" or a bone and all that hangs on it.</summary>
    public Layer Layer(string name, string bones, bool additive = false, string weight = "") { _ = Body; var l = new Layer { Name = name, Bones = bones, Additive = additive, Steady = !additive, Weight = weight }; Layers.Add(l); return l; }
    /// <summary>Something happens this many seconds into a movement: figure.Moment is told the name, and a sound is heard.</summary>
    public Moment On(string clip, float at, string name, string sound = "") { var m = new Moment { Clip = clip, At = at, Name = name, Sound = sound }; Moments.Add(m); return m; }
}

/// <summary>A number or a yes or no that Moves look at.</summary>
public readonly record struct Value(float Number)
{
    public static implicit operator Value(float v) => new(v);
    public static implicit operator Value(bool v) => new(v ? 1 : 0);
    public static implicit operator float(Value v) => v.Number;
    public static implicit operator bool(Value v) => v.Number != 0;
}

/// <summary>A condition in words: "speed > .5 and not low". Read once, then only looked up.</summary>
sealed class Rule
{
    enum Do : byte { Number, Name, Or, And, Not, Less, More, AtMost, AtLeast, Equal, Differ, Plus, Minus, Times, Over, Negative }
    readonly List<(Do what, float number)> steps = [];
    /// <summary>What it asks for, by place in the values.</summary>
    public readonly List<int> Names = [];
    public readonly string? Error;
    readonly string[] words; int at; readonly Func<string, int> place;
    static readonly System.Text.RegularExpressions.Regex split = new(@"\s*(\d*\.?\d+|[A-Za-z_][\w]*|<=|>=|==|!=|&&|\|\||[-+*/()<>!&|=]|\S)");
    public Rule(string text, Func<string, int> place)
    {
        this.place = place; words = [.. split.Matches(text).Select(m => m.Groups[1].Value)];
        try { if (words.Length > 0) { Either(); if (at < words.Length) throw new FormatException($"'{words[at]}' is not expected"); } } catch (FormatException e) { Error = $"\"{text}\": {e.Message}"; steps.Clear(); }
        words = [];
    }
    bool Take(params ReadOnlySpan<string> any) { if (at < words.Length) foreach (var a in any) if (words[at].Equals(a, StringComparison.OrdinalIgnoreCase)) { ++at; return true; } return false; }
    void Add(Do what, float number = 0) => steps.Add((what, number));
    void Either() { Both(); while (Take("or", "|", "||")) { Both(); Add(Do.Or); } }
    void Both() { Not(); while (Take("and", "&", "&&")) { Not(); Add(Do.And); } }
    void Not() { if (Take("not", "!")) { Not(); Add(Do.Not); } else Compare(); }
    void Compare()
    {
        Sum(); if (at >= words.Length) return;
        Do? what = words[at] switch { "<" => Do.Less, ">" => Do.More, "<=" => Do.AtMost, ">=" => Do.AtLeast, "=" or "==" => Do.Equal, "!=" => Do.Differ, _ => null };
        if (what is { } d) { ++at; Sum(); Add(d); }
    }
    void Sum() { Product(); while (true) if (Take("+")) { Product(); Add(Do.Plus); } else if (Take("-")) { Product(); Add(Do.Minus); } else return; }
    void Product() { One(); while (true) if (Take("*")) { One(); Add(Do.Times); } else if (Take("/")) { One(); Add(Do.Over); } else return; }
    void One()
    {
        if (at >= words.Length) throw new FormatException("something is missing at the end");
        if (Take("-")) { One(); Add(Do.Negative); return; }
        if (Take("(")) { Either(); if (!Take(")")) throw new FormatException("a ) is missing"); return; }
        var w = words[at++];
        if (float.TryParse(w, System.Globalization.CultureInfo.InvariantCulture, out var number)) Add(Do.Number, number);
        else if (w is "true" or "false") Add(Do.Number, w == "true" ? 1 : 0);
        else if (char.IsLetter(w[0]) || w[0] == '_') { int slot = place(w); Names.Add(slot); Add(Do.Name, slot); }
        else throw new FormatException($"'{w}' is not expected");
    }
    public bool Empty => steps.Count == 0;
    public float Of(List<float> values)
    {
        Span<float> s = stackalloc float[steps.Count + 1]; int n = 0;
        foreach (var (what, number) in steps)
        {
            if (what == Do.Number) { s[n++] = number; continue; }
            if (what == Do.Name) { s[n++] = values[(int)number]; continue; }
            if (what is Do.Not or Do.Negative) { s[n - 1] = what == Do.Not ? s[n - 1] == 0 ? 1 : 0 : -s[n - 1]; continue; }
            float b = s[--n], a = s[n - 1];
            s[n - 1] = what switch
            {
                Do.Or => a != 0 || b != 0 ? 1 : 0, Do.And => a != 0 && b != 0 ? 1 : 0, Do.Less => a < b ? 1 : 0, Do.More => a > b ? 1 : 0, Do.AtMost => a <= b ? 1 : 0, Do.AtLeast => a >= b ? 1 : 0,
                Do.Equal => MathF.Abs(a - b) < 1e-4f ? 1 : 0, Do.Differ => MathF.Abs(a - b) < 1e-4f ? 0 : 1, Do.Plus => a + b, Do.Minus => a - b, Do.Times => a * b, _ => b == 0 ? 0 : a / b
            };
        }
        return n > 0 ? s[0] : 1;
    }
}

/// <summary>Several movements at once, each with its share. Those that walk go through their steps together, foot by foot.</summary>
sealed unsafe class Medley
{
    public readonly record struct Part(int Clip, Vector2 At, float Speed);
    public readonly Part[] Parts; readonly float[] share, stride; readonly bool two, follows, paced, loop;
    /// <summary>In pairs of steps, counted on through every change between gaits. And seconds for those that do not walk.</summary>
    public float Phase; public double Rest; float rate, speed = 1; bool backwards;
    readonly Model model;
    public Medley(Model model, Part[] parts, bool follows, bool two, bool loop)
    {
        this.model = model; Parts = parts; this.follows = follows; this.two = two; this.loop = loop; share = new float[parts.Length]; stride = new float[parts.Length];
        paced = follows;
        for (int i = 0; i < parts.Length; ++i)
        {
            var c = model.Clips[parts[i].Clip]; float at = parts[i].At.Length(); share[i] = i == 0 ? 1 : 0;
            if (Walks(i)) { stride[i] = (c.Stride > 0 ? c.Stride : at) * c.Seconds / Math.Max(1, c.Cycles); if (c.Stride > 0 && at / c.Stride is < .4f or > 2.5f) paced = false; }
        }
    }
    /// <summary>Goes through steps, instead of standing or doing something else.</summary>
    public bool Walks(int i) => loop && (follows ? Parts[i].At != default && model.Clips[Parts[i].Clip].Seconds < 6 : model.Clips[Parts[i].Clip].Cycles > 0);
    public bool Steps { get { for (int i = 0; i < Parts.Length; ++i) if (share[i] > 0 && Walks(i)) return true; return false; } }
    /// <summary>The one that shows most.</summary>
    public int Main { get { int best = 0; for (int i = 1; i < share.Length; ++i) if (share[i] > share[best]) best = i; return best; } }
    public float Seconds => Parts.Length == 0 ? 0 : model.Clips[Parts[Main].Clip].Seconds;

    void Shares(Vector2 v)
    {
        int n = Parts.Length; if (!follows || n < 2) return;
        if (!two)
        {
            Array.Clear(share); int hi = 0; while (hi < n - 1 && Parts[hi].At.X < v.X) ++hi; int lo = Math.Max(0, hi - 1);
            float t = hi == lo ? 1 : Maths.Unlerp(Parts[lo].At.X, Parts[hi].At.X, v.X); share[lo] = 1 - t; share[hi] += t;
        }
        else
        {
            // Each reaches as far as the line half way to every other one
            float sum = 0;
            for (int i = 0; i < n; ++i)
            {
                float w = 1; var from = Parts[i].At;
                for (int k = 0; k < n; ++k) if (k != i) { var to = Parts[k].At - from; w = MathF.Min(w, 1 - Vector2.Dot(v - from, to) / MathF.Max(1e-6f, to.LengthSquared())); }
                share[i] = MathF.Max(0, w); sum += share[i];
            }
            if (sum > 0) for (int i = 0; i < n; ++i) share[i] /= sum; else share[0] = 1;
        }
    }
    public void Tick(Vector2 value, float dt)
    {
        // Less than nothing by one value is the same walk backwards. Its steps go on from where they are
        if (follows && !two && paced) { if (value.X < 0 != backwards) { backwards = !backwards; Phase = 60 - Phase; } value.X = MathF.Abs(value.X); }
        Shares(value); float walking = 0, length = 0, pace = 0, natural = 0; speed = 0;
        for (int i = 0; i < Parts.Length; ++i)
        {
            if (!Walks(i)) { speed += share[i] * Parts[i].Speed; continue; }
            var c = model.Clips[Parts[i].Clip]; walking += share[i]; length += share[i] * stride[i]; pace += share[i] * Parts[i].At.Length(); natural += share[i] * c.Seconds / Math.Max(1, c.Cycles) / MathF.Max(.01f, MathF.Abs(Parts[i].Speed));
        }
        if (walking > 0 && walking < 1)
        {
            // From standing, the first steps are slow ones, not half ones
            float more = Maths.Smooth(0, .3f, walking) / walking; bool all = more * walking > .999f;
            for (int i = 0; i < Parts.Length; ++i) if (Walks(i)) share[i] *= more; else share[i] *= all ? 0 : (1 - more * walking) / (1 - walking);
        }
        Rest += dt * (speed == 0 ? 1 : speed / MathF.Max(.001f, 1 - walking)); rate = 0; if (walking <= 0) return;
        length /= walking; pace /= walking; natural /= walking;
        rate = paced && length > .01f ? MathF.Max(value.Length(), pace * .4f) / length : 1 / MathF.Max(.05f, natural);
        Phase = (Phase + dt * rate) % 60;
    }
    float When(int i, float back)
    {
        var c = model.Clips[Parts[i].Clip]; if (c.Seconds <= 0) return 0;
        if (!Walks(i)) { double t = Rest - back * Parts[i].Speed; if (!loop) return (float)Math.Clamp(t, 0, c.Seconds); return Parts[i].Speed < 0 ? c.Seconds - (float)(-t % c.Seconds) : (float)(Math.Max(0, t) % c.Seconds); }
        // Forward is the way its own steps go. Something that stands for the opposite walks backwards.
        float p = Phase - back * rate, at = ((Parts[i].Speed < 0 != backwards ? -p : p) - c.Phase) / Math.Max(1, c.Cycles); return (at - MathF.Floor(at)) * c.Seconds;
    }
    /// <summary>Where the main one is, and where it was a tick ago.</summary>
    public (int clip, float from, float to) Span(float dt) { int i = Main; return (Parts[i].Clip, When(i, dt), When(i, 0)); }
    /// <summary>How the shares move the figure over the ground in a tick, seen from where it stands.</summary>
    public (Vector3 move, float turn) Travel(float dt)
    {
        Vector3 move = default; float turn = 0;
        for (int i = 0; i < Parts.Length; ++i)
        {
            if (share[i] <= .001f) continue; var c = model.Clips[Parts[i].Clip]; Vector3 m; float from = When(i, dt), to = When(i, 0);
            if (loop) { float went = Walks(i) ? rate / Math.Max(1, c.Cycles) * c.Seconds * dt * (Parts[i].Speed < 0 != backwards ? -1 : 1) : dt * Parts[i].Speed; from = to - went; }
            float a = Native.ara_model_travel(model.Id, Parts[i].Clip, loop ? 1 : 0, from, to, &m); move += m * share[i]; turn += a * share[i];
        }
        return (move, turn);
    }
    public void Fill(ref Frames f, float weight, float[]? bones, bool additive, bool steady, bool travel, float back)
    {
        float sum = 0;
        for (int i = 0; i < Parts.Length; ++i)
        {
            if (share[i] <= .001f || f.Count >= 16) continue; sum += share[i]; var c = model.Clips[Parts[i].Clip];
            // Each covers what the ones before it have left, so that in the end everyone has its share
            float w = additive ? weight * share[i] : weight * share[i] / (1 - weight + weight * sum);
            f.Add(Parts[i].Clip, When(i, back), w, bones, additive, steady, loop ? 1 : travel || c.Travel > model.Bounds.Size.Y * .35f ? 2 : 0);
        }
    }
}

/// <summary>What is sent to the skeleton in one frame.</summary>
unsafe ref struct Frames(Span<AraClipState> list)
{
    public readonly Span<AraClipState> List = list; public int Count;
    public void Add(int clip, float time, float weight, float[]? bones = null, bool additive = false, bool steady = false, int path = 0)
    {
        if (Count >= List.Length) return;
        List[Count++] = new() { clip = clip, time = time, weight = weight, mask = -1, additive = additive ? 1 : 0, steady = steady ? 1 : 0, path = path, bones = bones == null ? null : (float*)System.Runtime.CompilerServices.Unsafe.AsPointer(ref bones[0]) };
    }
}

/// <summary>Moves at work on one figure.</summary>
sealed class Player
{
    public readonly Moves Of; public readonly int Version; readonly Animator on; readonly Model model;
    readonly Dictionary<string, int> places = new(StringComparer.OrdinalIgnoreCase); public readonly List<float> Values = []; public IReadOnlyDictionary<string, int> Names => places; readonly List<double> fired = [];
    public readonly Part[] Parts;
    static readonly string[] known = ["speed", "forward", "side", "up", "turn", "grounded", "swimming", "time", "done"];

    public sealed class Part
    {
        public Layer Of = null!; public float[]? Bones; public Rule? Weight; public State[] States = []; public Way[] Ways = []; public int[] By = [], Along = [];
        public int Now = -1; public Medley? Mix; public float Time, Share = 1; public Link? Last; public double Changed;
    }
    public readonly record struct Way(Link Link, bool Any, int[] From, int To, Rule When);

    public Player(Moves of, Animator on, Model model)
    {
        Of = of; Version = of.Version; this.on = on; this.model = model; foreach (var k in known) Place(k);
        Parts = [.. of.Layers.Select((l, i) =>
        {
            int Index(string name) { int k = l.States.FindIndex(s => s.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)); if (k < 0) Log.Error($"{on.Node.Path}: {l.Name} has no state named {name}. It has: {string.Join(", ", l.States.Select(s => s.Name))}"); return k; }
            Rule Read(string text) { var r = new Rule(text, Place); if (r.Error != null) Log.Error($"{on.Node.Path}: {l.Name}: {r.Error}"); return r; }
            return new Part
            {
                Of = l, Bones = l.Bones == "" ? null : model.Mask(l.Bones), Weight = l.Weight == "" ? null : Read(l.Weight), States = [.. l.States], By = [.. l.States.Select(s => s.By == "" ? -1 : Place(s.By))], Along = [.. l.States.Select(s => s.Along == "" ? -1 : Place(s.Along))],
                Ways = [.. l.Links.Select(k => new Way(k, k.From.Trim() == "*", k.From.Trim() == "*" ? [] : [.. k.From.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Index)], Index(k.To), Read(k.When))).Where(w => w.To >= 0)]
            };
        })];
        foreach (var p in Parts) if (p.States.Length > 0) Enter(p, 0, 0);
    }
    public int Place(string name) { if (!places.TryGetValue(name, out int i)) { places[name] = i = Values.Count; Values.Add(0); fired.Add(double.NegativeInfinity); } return i; }
    /// <summary>For a moment only. Whoever takes a way because of it uses it up.</summary>
    public void Fire(string name) { int i = Place(name); Values[i] = 1; fired[i] = Time.Now + .3; }
    public bool Fired(int i) => fired[i] > 0;
    bool Happened(List<int> any) { foreach (int i in any) if (Fired(i)) return true; return false; }
    public bool Is(string name) { foreach (var p in Parts) if (p.Now >= 0 && p.States[p.Now].Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return true; return false; }
    public bool Enter(string name, float fade)
    {
        foreach (var p in Parts) { int i = Array.FindIndex(p.States, s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); if (i >= 0) { Enter(p, i, fade); return true; } }
        Log.Error($"{on.Node.Path}: no state named {name}. There are: {string.Join(", ", Parts.SelectMany(p => p.States).Select(s => s.Name))}"); return false;
    }
    void Enter(Part p, int to, float fade)
    {
        var s = p.States[to]; var before = p.Mix; p.Now = to; p.Time = 0; p.Mix = null; p.Changed = Time.Now; on.Ease(fade, p.Bones);
        bool follows = s.By != "" || s.by != null;
        if (s.Motions.Count > 0)
        {
            Medley.Part[] parts = follows ? [.. s.Motions.Select(One).Where(m => m.Clip >= 0)] : [One(Pick(s))];
            if (parts.Length > 0 && parts[0].Clip >= 0) p.Mix = new(model, follows && s.Along == "" && s.along == null ? [.. parts.OrderBy(m => m.At.X)] : parts, follows, s.Along != "" || s.along != null, s.Loop);
        }
        // A walk that becomes another walk goes on with the same foot
        if (p.Mix != null && before != null) p.Mix.Phase = before.Phase;
        p.Mix?.Tick(Aim(p), 0);
    }
    Medley.Part One(Motion m) => new(on.Index(m.Clip), m.At, m.Speed);
    static Motion Pick(State s)
    {
        if (s.Motions.Count == 1) return s.Motions[0]; float all = 0; foreach (var m in s.Motions) all += MathF.Max(0, m.At.X); float at = Rng.Game.Range(0f, all);
        foreach (var m in s.Motions) if ((at -= MathF.Max(0, m.At.X)) < 0) return m; return s.Motions[^1];
    }
    public Vector2 Aim(Part p)
    {
        var s = p.States[p.Now]; int by = p.By[p.Now], along = p.Along[p.Now];
        float x = s.by?.Invoke() ?? (by >= 0 ? Values[by] : 0); if (by == 0 && on.feet?.Backwards(on.Going) == true) x = -x; // a mixture by speed walks backwards by itself
        return new(x, s.along?.Invoke() ?? (along >= 0 ? Values[along] : 0));
    }

    /// <summary>Values the player knows by itself, in the order of known.</summary>
    public void Know(float speed, float forward, float side, float up, float turn, bool grounded, bool swimming) { Values[0] = speed; Values[1] = forward; Values[2] = side; Values[3] = up; Values[4] = turn; Values[5] = grounded ? 1 : 0; Values[6] = swimming ? 1 : 0; }
    public (Vector3 move, float turn)? Tick(float dt)
    {
        (Vector3, float)? travel = null;
        foreach (var p in Parts)
        {
            if (p.Now < 0) continue;
            var s = p.States[p.Now]; p.Time += dt; p.Mix?.Tick(Aim(p), dt); float length = p.Mix?.Seconds ?? 0, share = length > 0 && !s.Loop ? Maths.Clamp01((float)(p.Mix!.Rest / length)) : length > 0 ? p.Time / length : 1;
            if (p.Mix != null) { if (s.Travel) travel = p.Mix.Travel(dt); var (clip, from, to) = p.Mix.Span(dt); Pass(clip, from, to, s.Loop); }
            Values[7] = p.Time; Values[8] = share >= 1 ? 1 : 0; p.Share = p.Weight == null ? 1 : Maths.Clamp01(p.Weight.Of(Values));
            bool gone = false;
            foreach (var w in p.Ways)
            {
                bool wanted = w.Any ? w.To != p.Now || Happened(w.When.Names) : Array.IndexOf(w.From, p.Now) >= 0;
                // The end of a movement that plays once is where the next one can still begin without a stop
                float after = w.Link.After * (s.Loop || length <= 0 ? 1 : MathF.Max(.5f, 1 - w.Link.Fade * .5f / length));
                if (!wanted || share < after || !(w.Link.when?.Invoke() ?? w.When.Of(Values) != 0)) continue;
                foreach (int i in w.When.Names) if (Fired(i)) { fired[i] = double.NegativeInfinity; Values[i] = 0; }
                Enter(p, w.To, w.Link.Fade); p.Last = w.Link; gone = true; break;
            }
            // Something else for a change, once this one is through
            if (!gone && s.Loop && s.Motions.Count > 1 && s.By == "" && s.by == null && p.Time >= length - .1f) Enter(p, p.Now, .3f);
        }
        for (int i = 0; i < fired.Count; ++i) if (fired[i] > 0 && Time.Now > fired[i]) { fired[i] = double.NegativeInfinity; Values[i] = 0; }
        return travel;
    }
    /// <summary>Tell of everything that lies between two moments of a movement.</summary>
    public void Pass(int clip, float from, float to, bool loop)
    {
        if (Of.Moments.Count == 0) return; var name = model.Clips[clip].Name;
        foreach (var m in Of.Moments) if (m.Clip.Equals(name, StringComparison.OrdinalIgnoreCase) && (from <= to ? m.At >= from && m.At < to : loop && (m.At >= from || m.At < to))) on.Tell(m);
    }
    public void Fill(ref Frames f, float back, int from, int count)
    {
        for (int i = from; i < Math.Min(Parts.Length, from + count); ++i) { var p = Parts[i]; if (p.Share > 0) p.Mix?.Fill(ref f, p.Share, p.Bones, p.Of.Additive, i > 0 && p.Of.Steady && !p.Of.Additive, p.States[p.Now].Travel, back); }
    }
}
