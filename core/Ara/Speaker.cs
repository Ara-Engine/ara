namespace Ara;

/// <summary>Somebody with a voice. Say a line and it is heard from the mouth, the lips move, the hands talk along and it can be read below, with an arrow when the speaker is out of sight:
/// <code>node.Add&lt;Speaker&gt;(s => s.Script = "dialogue/runa.txt").Say("Over here!");</code>
/// Without a recording a voice of syllables speaks. Dialogue finds speakers by their name.</summary>
[Menu("Gameplay", "message-circle")]
public sealed class Speaker : Component
{
    /// <summary>The name used in dialogue files, such as "Runa". Empty takes the name of the node.</summary>
    public string Called = "";
    /// <summary>The name players read. Empty shows Called.</summary>
    public string Title = "";
    public Color Color = "#ffc873";
    /// <summary>Below 1 for a deep voice, above for a high one.</summary>
    [Range(.5f, 2)] public float Pitch = 1;
    /// <summary>A picture for conversations. "runa.png" also shows "runa_happy.png" and so on when those exist. Without one the face itself is shown.</summary>
    public Texture? Portrait { get; set; }
    /// <summary>The conversation that Talk starts, such as "dialogue/runa.txt".</summary>
    public string Script = "";

    static readonly List<Speaker> all = []; static readonly Vector3 usual = new(0, 1.62f, 0);
    ModelView? view; Animator? figure; Face? face; ModelView.Handle? head; Voice? voice; Rng rng = null!;
    double until; Typing? words; string text = ""; float mouth, wide, hush, looks; bool gesturing;
    /// <summary>Whom it speaks to: head and eyes turn there.</summary>
    internal Vector3? Listener;

    /// <summary>The speaker with this name, or null.</summary>
    public static Speaker? Find(string name) => all.Find(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? all.Find(s => s.Title.Equals(name, StringComparison.OrdinalIgnoreCase));
    internal string Name => Called != "" ? Called : Node.Name;
    internal string Shown => Language.Quiet(Title != "" ? Title : Name).ToString();
    internal ModelView? View => view;
    public override void Start()
    {
        all.Add(this); Subtitles.Used = true; rng = new((uint)Name.GetHashCode()); view = Node.Below<ModelView>().FirstOrDefault(); figure = view?.Get<Animator>(); head = view?.Part("Bip01 Head");
        if (head != null) { face = view!.Get<Face>() ?? view.Node.Add<Face>(); Mood = Mood; }
    }
    public override void Stop() { all.Remove(this); voice?.Stop(.1f); }
    /// <summary>True while a line is being said.</summary>
    [Hide] public bool Talking => Time.Now < until;
    /// <summary>True while a line is being said or a conversation with this one goes on.</summary>
    [Hide] public bool Busy => Talking || Listener != null;
    /// <summary>calm, happy, sad, angry, afraid or surprised.</summary>
    public string Mood { get; set { field = value == "" ? "calm" : value; if (face != null) face.Mood = field; } } = "calm";
    /// <summary>The middle of the face, and where it looks.</summary>
    internal (Vector3 at, Vector3 ahead) Head
    {
        get
        {
            if (head == null) return (Position + Vector3.Transform(usual, Node.Rotation), Node.Forward);
            var m = head.World; return (m.Translation + Vector3.TransformNormal(-Vector3.UnitX, m).Unit(Vector3.UnitY) * .08f, Vector3.TransformNormal(Vector3.UnitY, m).Unit(Vector3.UnitZ));
        }
    }
    /// <summary>Start the conversation in Script.</summary>
    public Dialogue? Talk(object? with = null) => Script == "" ? null : Dialogue.Open(Script, with);

    /// <summary>Say something that can be read below. A recording is played if there is one, otherwise the voice of syllables. Returns the seconds it takes.</summary>
    public float Say(string words, Sound? recording = null, string mood = "")
    {
        words = Language.Quiet(words).ToString(); float seconds = Speak(words, recording, mood); Subtitles.Show(Shown, words, MathF.Max(seconds + .4f, Subtitles.Time(words)), Color, this); return seconds;
    }
    /// <summary>The same without anything to read.</summary>
    internal float Speak(string words, Sound? recording, string mood)
    {
        float seconds = Begin(words, recording, mood); this.words = recording == null ? new(words, 17) : null; if (recording == null) until = Time.Now + (seconds = this.words!.Seconds); return seconds;
    }
    /// <summary>Get ready to say these words. Without a recording, Letters makes the sound of each as it appears.</summary>
    internal float Begin(string words, Sound? recording, string mood)
    {
        Hush(); Mood = mood; text = words; float seconds = recording?.Seconds ?? 1e6f; voice = recording?.Play(Head.at, 1, 1, 60, Bus.Voices, 3); until = Time.Now + seconds; Gesture(); return seconds;
    }
    internal void Hush() { voice?.Stop(.08f); voice = null; words = null; until = Math.Min(until, Time.Now); }
    internal void Letters(int from, int to)
    {
        for (int i = from; i < to && i < text.Length; ++i)
            if (Syllables.Voiced(text[i])) { if (hush <= 0) { hush = Syllables.Gap; Syllables.Speak(text, i, Pitch, rng, Head.at); } mouth = Syllables.Open(text[i]); wide = Syllables.Wide(text[i]); }
            else if (char.IsPunctuation(text[i])) mouth = 0;
    }
    /// <summary>Hands move while there is something to say.</summary>
    void Gesture()
    {
        if (gesturing || figure == null || view?.Model?.Clips.Any(c => c.Name == "talk") != true || view.Model.Find("Bip01 Spine1") == null) return;
        gesturing = true; figure.Overlay("talk", "Bip01 Spine1", .35f, rng.Range(.9f, 1.1f), done: () => { gesturing = false; if (Talking) Gesture(); });
    }
    public override void Tick() { if (words != null && Talking) { var (from, to) = words.Step(Time.Step); Letters(from, to); } hush -= Time.Step; }
    public override void Frame()
    {
        if (voice != null) { voice.Position = Head.at; mouth = voice.Loud; } else mouth = MathF.Max(0, mouth - Time.Delta * 4.5f);
        if (!Talking) { mouth = 0; if (gesturing) { gesturing = false; figure!.StopOverlay(.4f); } }
        if (face != null) { face.Lips = Talking ? new(mouth, -wide * MathF.Min(1, mouth * 2), 0) : null; face.Eyes = Listener; }
        looks = Maths.Damp(looks, Listener != null ? .75f : 0, 5, Time.Delta); if (looks > .01f && figure != null && Listener is { } to) figure.LookAt("Bip01 Head", to, looks, 60); else if (looks is > 0 and < .01f) { looks = 0; figure?.LookAt("Bip01 Head", default, 0, 0); }
    }
}

/// <summary>Words that appear letter by letter, with a breath at commas and full stops.</summary>
sealed class Typing(string text, float speed)
{
    float at, breath; readonly float rate = text.AsSpan().IndexOfAnyInRange('\u2e80', '\uffef') >= 0 ? speed * .42f : speed; // one sign there says as much as several letters
    public float At => at; public bool Done => at >= text.Length + 3; // the last ones fade in
    static float Breath(char c) => c switch { '.' or '!' or '?' or '؟' or '…' or '—' or ':' => .3f, ',' or ';' or '،' or '؛' => .13f, '。' or '！' or '？' => .3f, '、' or '，' => .13f, '\n' => .2f, _ => 0 };
    float After(int i) => i + 1 < text.Length && (char.IsWhiteSpace(text[i + 1]) || text[i] >= '\u2e80') ? Breath(text[i]) : 0;
    public float Seconds { get { float t = text.Length / rate; for (int i = 0; i < text.Length; ++i) t += After(i); return t; } }
    /// <summary>The letters that appeared in this step.</summary>
    public (int from, int to) Step(float dt)
    {
        int from = (int)at; if ((breath -= dt) > 0) return (from, from);
        at += rate * dt; for (int i = from; i < (int)at && i < text.Length; ++i) if (After(i) is > 0 and var b) { breath = b; at = i + 1; break; }
        return (from, (int)at);
    }
    public void Finish() => at = text.Length + 3;
}

/// <summary>What a line of text sounds and looks like when nobody recorded it.</summary>
static class Syllables
{
    public const float Gap = .105f;
    /// <summary>One syllable, in the melody that a sentence has: down towards a full stop, up towards a question mark.</summary>
    public static void Speak(string text, int i, float pitch, Rng rng, Vector3? at, float gain = .5f)
    {
        int end = text.AsSpan(i).IndexOfAny(".!?؟") is >= 0 and var e ? e : text.Length - i; char mark = i + end < text.Length ? text[i + end] : '.';
        float near = Maths.Clamp01(1 - end / 14f), p = pitch * (1 + (mark is '?' or '؟' ? .16f : -.11f) * near + rng.Range(-.05f, .05f)); if (mark == '!') gain *= 1.25f;
        if (at is { } a) Sound.Pick("engine/sounds/speech")?.Play(a, gain, p, 40, Bus.Voices, 3); else Sound.Pick("engine/sounds/speech")?.Play(gain, p, Bus.Voices);
    }
    /// <summary>Letters the mouth opens for: vowels where a script has them, any letter elsewhere.</summary>
    public static bool Voiced(char c) => c < 0x250 ? char.ToLowerInvariant(c) is 'a' or 'e' or 'i' or 'o' or 'u' or 'y' || c >= 0xc0 : char.IsLetter(c);
    public static float Open(char c) => char.ToLowerInvariant(c) switch { 'a' or 'á' or 'ä' or 'à' or 'ا' or 'а' or 'я' => 1, 'e' or 'é' or 'è' or 'е' or 'ى' => .62f, 'o' or 'ö' or 'ó' or 'о' or 'و' => .75f, 'i' or 'í' or 'и' or 'ي' => .4f, 'u' or 'ü' or 'у' => .38f, var o => .35f + o * 7 % 11 * .055f };
    public static float Wide(char c) => char.ToLowerInvariant(c) switch { 'e' or 'i' or 'é' or 'í' or 'y' or 'и' or 'е' or 'ي' => .8f, 'o' or 'u' or 'ö' or 'ü' or 'о' or 'у' or 'و' => -.9f, _ => 0 };
}

/// <summary>What is said, to read along: Subtitles.Show("Radio", "Two of them, north side."). Speakers do it by themselves. Players switch them off or make them larger in the settings.</summary>
public static class Subtitles
{
    /// <summary>The game has speech, so the settings offer subtitles. Set by itself with the first speaker or line.</summary>
    public static bool Used { get; set; }
    sealed class Item { public string who = "", text = ""; public Color color; public double from, to; public Node? node; public Speaker? speaker; public Vector3? at; public float up = -1; public bool always; public double Now => always ? App.Clock : Ara.Time.Now; }
    static readonly List<Item> items = [];
    /// <summary>Seconds in which a text can be read in comfort.</summary>
    public static float Time(string text) => 1.4f + text.Length * (text.AsSpan().IndexOfAnyInRange('\u2e80', '\uffef') >= 0 ? .17f : .058f);
    /// <summary>Show a line for some seconds, 0 for as long as reading takes. Sounds that matter can be told too: Show("", "[thunder]", at: place).</summary>
    public static void Show(string who, string text, float seconds = 0, Color? color = null, Speaker? speaker = null, Vector3? at = null) => Show(who, text, seconds, color, speaker, at, false);
    /// <summary>always: also while the game stands still, for videos.</summary>
    internal static void Show(string who, string text, float seconds, Color? color, Speaker? speaker, Vector3? at, bool always)
    {
        Used = true; who = Language.Quiet(who).ToString(); text = Language.Quiet(text).ToString();
        items.RemoveAll(i => i.who == who && who != ""); items.Add(new() { who = who, text = text, color = color ?? Ui.Theme.Accent, from = always ? App.Clock : Ara.Time.Now, to = (always ? App.Clock : Ara.Time.Now) + (seconds > 0 ? seconds : Time(text)), speaker = speaker, at = at, always = always });
        if (items.Count > 3) items.RemoveAt(0);
    }
    public static void Clear() => items.Clear();
    internal static void VideoOver() => items.RemoveAll(i => i.always);
    /// <summary>What can be read right now, for tests: "Runa: Over here!".</summary>
    public static IEnumerable<string> Showing => items.Where(i => i.Now < i.to).Select(i => i.who == "" ? i.text : i.who + ": " + i.text);
    /// <summary>How large players want what is said, 0 for not at all.</summary>
    internal static float Size => Settings.Now.Subtitles switch { 0 => 0, 1 => .84f, 3 => 1.3f, _ => 1 };

    internal static void Draw()
    {
        if (items.Count == 0) return; items.RemoveAll(i => i.Now > i.to + .3); if (Size == 0 || Dialogue.Now != null) return;
        var t = Ui.Theme; float size = 29 * Size, bottom = Ui.Height - 74, most = MathF.Min(860 * MathF.Max(1, Size), Ui.Width - 260); int layer = Ui.Layer; Ui.Layer = Video.Showing ? 3 : 1;
        for (int k = items.Count - 1; k >= 0; --k)
        {
            var i = items[k]; double now = i.Now; float name = i.who == "" ? 0 : Ui.Measure(i.who, size, t.Strong) + size * .55f, inner = MathF.Min(most, name + Ui.Measure(i.text, size, t.Font)); float text = inner - name; float h = Ui.ParagraphHeight(i.text, text + 1, size, t.Font, 1.34f);
            bottom -= h; i.up = i.up < 0 ? bottom : Maths.Damp(i.up, bottom, 14, App.FrameStep); float alpha = Maths.Clamp01((float)Math.Min((now - i.from) / .12, (i.to + .3 - now) / .3));
            using (Ui.Fade(alpha))
            {
                var r = new Rect((Ui.Width - inner) / 2, i.up, inner, h); var back = r.Shrink(-20, -7); Ui.Box(back, new(.01f, .013f, .018f, .62f), 9);
                if (Way(i) is { } way) using (Ui.AsIs(Ui.Screen)) { bool left = way < 0; float x = left ? (Ui.Width - back.W) / 2 - 34 : (Ui.Width + back.W) / 2 + 34; Ui.Icon(MathF.Abs(way) > 2.4f ? "chevron-down" : left ? "chevron-left" : "chevron-right", Rect.Around(new(x, r.Y + size * .62f), 34, 34), 34 * Size, i.color); }
                if (i.who != "") Ui.Text(i.who, r.X, r.Y, size, i.color, font: t.Strong); Ui.Paragraph(i.text, new(r.X + name, r.Y, text + 1, h), size, t.Text, leading: 1.34f);
            }
            bottom -= 20;
        }
        Ui.Layer = layer;
    }
    /// <summary>The way to turn to somebody who is out of sight: radians, to the left below 0.</summary>
    static float? Way(Item i)
    {
        if ((i.speaker is { Alive: true } s ? s.Head.at : i.at) is not { } at) return null;
        var p = Camera.ToScreen(at); if (p.Z > 0 && p.X > 0 && p.X < Ui.Width && p.Y > 0 && p.Y < Ui.Height) return null;
        var (eye, turn) = Camera.Eye; var d = Vector3.Transform(at - eye, Quaternion.Conjugate(turn)); return MathF.Atan2(d.X, d.Z);
    }
}
