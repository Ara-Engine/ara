namespace Ara;

/// <summary>Where a film is seen.</summary>
public enum FilmOn
{
    /// <summary>A panel of its own in the world: a television, a poster, a cinema.</summary>
    Panel,
    /// <summary>The material named Surface of the model on the same node.</summary>
    Model,
    /// <summary>The whole window. The game waits meanwhile.</summary>
    FullScreen,
    /// <summary>Nowhere by itself. Use Image, in a material or with Ui.Image.</summary>
    Image
}

/// <summary>Plays a film with its sound. Over the whole window, and then something else:
/// <code>Film.Show("films/intro.mp4", () => title.Show());</code>
/// Or on a screen in the world: <code>World.Spawn&lt;Film>(new(0, 2, 5), f => { f.File = "films/news.mp4"; f.Loop = true; });</code>
/// Films are MP4 files with H.264 pictures and AAC sound. Every computer plays them, whatever its graphics card. Subtitles lie beside them: intro.srt, intro.ar.srt.</summary>
[Menu("Visual", "clapperboard")]
public sealed unsafe class Film : Component
{
    /// <summary>The file in Assets, such as "films/intro.mp4".</summary>
    public string File { get; set { if (field == value) return; field = value; Changed(); } } = "";
    public FilmOn On { get; set { field = value; Changed(); } }
    /// <summary>Width and height of the panel in metres. A height of 0 follows the film.</summary>
    public Vector2 Size { get; set { field = value; Changed(); } } = new(1.6f, 0);
    /// <summary>The material of the model that shows it.</summary>
    public string Surface { get; set { field = value; Changed(); } } = "";
    [Range(0, 20)] public float Glow { get; set { field = value; Changed(); } } = 1.5f;
    [Section("Play")] public bool Playing { get; set; } = true;
    public bool Loop { get; set { if (field == value) return; field = value; Changed(); } }
    [Range(.1f, 4)] public float Speed { get; set; } = 1;
    [Section("Sound")][Range(0, 2)] public float Gain { get; set; } = 1;
    public Bus Bus { get; set; } = Bus.Effects;
    /// <summary>Metres within which it is heard. 0 is the same everywhere.</summary>
    public float Range { get; set; } = 25;
    /// <summary>On the whole window: pressing a key twice ends it.</summary>
    [Section("Full screen")] public bool Skip { get; set; } = true;
    /// <summary>Raised when the last picture was shown or the player skipped it. A film that loops never ends.</summary>
    public event Action? Ended;

    /// <summary>True while a film fills the window. Named controls answer nothing then.</summary>
    public static bool Showing => cover != null;
    static Film? cover;
    /// <summary>Play a film over the whole window while the game waits, then do something. That happens in any case, also when the player skips the film or the file is missing.</summary>
    public static Film Show(string file, Action? done = null)
    {
        var film = World.Spawn<Film>(default, f => { f.File = file; f.On = FilmOn.FullScreen; f.brief = true; if (done != null) f.Ended += done; }); film.Cover(); return film;
    }

    // What stays silent under a film on the whole window. Its own sound takes the one group that goes on.
    static readonly Mix alone = new() { [Bus.Music] = new() { Gain = -90 }, [Bus.Ambience] = new() { Gain = -90 }, [Bus.Effects] = new() { Gain = -90 }, [Bus.Voices] = new() { Gain = -90 }, [Bus.Engine] = new() { Gain = -90 }, Holds = [Bus.Effects, Bus.Voices, Bus.Engine, Bus.Ambience] };

    uint film; AraFilm about; string opened = ""; Texture? image; MeshView? view; Voice? voice; int shown = -1;
    double time; bool brief, ended, hushed, holds, lent; float leaving, before = 1, asked; List<(double from, double to, string text)> lines = []; string told = "", spoken = "";
    protected internal override bool InEditor => true;

    /// <summary>The picture right now, for any material and for Ui.Image: <code>lamp.GlowMap = film.Image;</code></summary>
    [Hide] public Texture? Image { get { Open(); lent = true; return image; } }
    /// <summary>Seconds into the film. Set it to jump.</summary>
    [Hide] public float Time { get => (float)(Loop && about.length > 0 ? time % about.length : time); set { Open(); time = Math.Max(0, value); ended = false; if (film != 0) Native.ara_film_seek(film, time); } }
    /// <summary>Seconds it lasts.</summary>
    [Hide] public float Length { get { Open(); return (float)about.length; } }
    /// <summary>Width by height, as it is seen.</summary>
    [Hide] public float Aspect { get { Open(); return about.aspect > 0 ? about.aspect : 16 / 9f; } }

    void Open()
    {
        string want = File == "" ? "" : File + (Loop ? " loop" : ""); if (opened == want) return;
        Close(); opened = want; if (File == "" || Assets.Find(File) is not { } full) return;
        AraFilm a; film = Native.ara_film_open(full, Loop ? 1 : 0, App.Headless ? 1 : 0, &a); about = a;
        if (film == 0) { Log.Error(System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)Native.ara_error()) ?? ""); return; }
        image = (about.turn & 1) != 0 ? Texture.Canvas(about.height, about.width) : Texture.Canvas(about.width, about.height);
        if (time > 0) Native.ara_film_seek(film, time);
    }
    void Close()
    {
        voice?.Stop(); voice = null; if (film != 0) Native.ara_film_close(film); film = 0; image?.Free(); image = null; about = default; shown = -1; hushed = ended = false; told = ""; lines = [];
    }
    protected override void Apply()
    {
        if (opened != "" && !opened.StartsWith(File)) time = 0;
        Open();
        if (On is FilmOn.Panel or FilmOn.Model && image != null)
        {
            var face = new Material(Color.Black, .12f) { GlowMap = image, Glow = Color.White, GlowPower = Glow, Weathering = 0 };
            if (On == FilmOn.Panel) { view ??= Flat.Make(this, "Film"); view.Mesh = Mesh.Panel(Size.X, Tall); view.Material = face; view.Enabled = running; }
            else if (Node.Get<ModelView>() is { } model) model.Dress(Surface, face); else Log.Warn($"{Node.Name}: a film on a model needs the model on the same node");
        }
        if (On != FilmOn.Panel) { view?.Node.Destroy(); view = null; }
        if (On == FilmOn.FullScreen && World.Playing) Cover(); else Uncover();
    }
    float Tall => Size.Y > 0 ? Size.Y : Size.X / Aspect;

    void Cover()
    {
        if (cover == this) return;
        cover?.End(); cover = this; alone.Blend(1, .1f); if (!Net.On) { before = Ara.Time.Scale; Ara.Time.Scale = 0; holds = true; } // others play on
    }
    void Uncover() { if (cover != this) return; cover = null; Subtitles.FilmOver(); alone.Blend(0, .4f); if (holds) Ara.Time.Scale = before; holds = false; }

    public override void Frame()
    {
        bool full = On == FilmOn.FullScreen; if (full && leaving > 0) { if ((leaving -= App.FrameStep) <= 0 && brief) Node.Destroy(); return; }
        if (film == 0) { if (full && World.Playing && !ended && File != "") End(); return; }
        float dt = full ? App.FrameStep : Ara.Time.Delta, pitch = full ? Speed : Speed * Ara.Time.Scale; bool run = Playing && World.Playing && !ended && dt > 0;
        if (run)
        {
            time += dt * Speed; if (voice is { Playing: false }) { voice = null; hushed = true; }
            if (about.sound != 0)
            {
                if (hushed) { Native.ara_film_seek(film, time); hushed = false; }
                var state = new AraVoice { bus = (int)(full ? Bus.Interface : Bus), loop = 1, spatial = Range > 0 && !full ? 1 : 0, position = Position, gain = Gain, pitch = pitch, range = Range, near_range = MathF.Max(1.5f, Size.X), reverb = full ? 0 : 1, priority = full ? 4 : 1 };
                if (voice == null) { if (Native.ara_film_play(film, &state) is not 0 and var id) voice = new(id, state); else hushed = true; }
                else { voice.state = state; voice.Send(); double heard = Native.ara_film_heard(film, voice.Id); if (heard >= 0) time = Math.Abs(heard - time) > .25 ? heard : time + (heard - time) * MathF.Min(1, dt * 3); } // eyes follow the ears: a jump in the sound is noticed, in the pictures hardly
            }
            if (!Loop && time >= about.length) { time = about.length; if (full) { End(); return; } ended = true; Hush(); Ended?.Invoke(); }
        }
        else Hush();
        shown = Native.ara_film_show(film, time, image != null && (full || lent || On != FilmOn.Panel || Flat.Seen(Node, new(Size.X, Tall))) ? image.Id : 0);
        Read();
    }
    void Hush() { if (voice == null) return; voice.Stop(.06f); voice = null; hushed = true; }
    /// <summary>Over, or skipped.</summary>
    void End() { ended = true; Hush(); Uncover(); leaving = .4f; Ended?.Invoke(); }

    /// <summary>Before anything else sees the keys.</summary>
    internal static void Keys()
    {
        if (cover is not { } f) return;
        bool key = Input.Pressed(Key.Escape) || Input.Pressed(Key.Space) || Input.Pressed(Key.Enter) || Input.Pressed(Key.E) || Input.Pressed(Key.Mouse1) || Input.Pressed(Pad.A) || Input.Pressed(Pad.B) || Input.Pressed(Pad.Start);
        f.asked -= App.FrameStep; if (!key) return;
        Input.Taken(); if (!f.Skip) return; if (f.asked > 0) f.End(); else f.asked = 3;
    }
    public override void Draw()
    {
        if (On != FilmOn.FullScreen || cover != this && leaving <= 0) return;
        int layer = Ui.Layer; Ui.Layer = 3;
        using (Ui.AsIs(Ui.Screen)) using (Ui.Fade(ended ? leaving / .4f : 1))
        {
            Ui.Box(Ui.Screen, Color.Black); float w = MathF.Min(Ui.Width, Ui.Height * Aspect), h = w / Aspect;
            if (shown >= 0 && image != null) Ui.Image(new((Ui.Width - w) / 2, (Ui.Height - h) / 2, w, h), image);
        }
        if (asked > 0 && !ended) using (Ui.Fade(Maths.Clamp01(MathF.Min((3 - asked) / .15f, asked / .3f))))
        {
            var t = Ui.Theme; var say = Language.Say("Press again to skip"); float wide = Ui.Measure(say, 26, t.Strong) + 48; var r = new Rect(Ui.Width - wide - 48, Ui.Height - 104, wide, 56);
            Ui.Box(r, new(.01f, .013f, .018f, .72f), 28); Ui.Text(say, r, 26, t.Text, Align.Center, font: t.Strong);
        }
        Ui.Layer = layer;
    }

    // ---- what is said in it, from intro.srt or intro.ar.srt beside the film
    void Read()
    {
        if (told != Language.Now)
        {
            told = Language.Now; var name = Path.ChangeExtension(File, null);
            lines = new[] { $"{name}.{told}.srt", name + ".srt" }.FirstOrDefault(Assets.Exists) is { } file ? Lines(System.IO.File.ReadAllText(Assets.Full(file))) : []; if (lines.Count > 0) Subtitles.Used = true;
        }
        if (lines.Count == 0 || !Playing || ended || On != FilmOn.FullScreen && Range > 0 && Vector3.Distance(Audio.Ears, Position) > Range * .6f) return;
        double at = Time; var line = lines.Find(l => at >= l.from && at < l.to); if (line.text == spoken) return;
        spoken = line.text; if (spoken != null) Subtitles.Show("", spoken, (float)(line.to - at), null, null, On == FilmOn.FullScreen || Range <= 0 ? null : Position, On == FilmOn.FullScreen);
    }
    static List<(double, double, string)> Lines(string text)
    {
        var all = new List<(double, double, string)>();
        foreach (var block in text.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var rows = block.Trim().Split('\n'); int k = Array.FindIndex(rows, r => r.Contains("-->")); if (k < 0) continue;
            var (from, to) = (rows[k].Split("-->")[0], rows[k].Split("-->")[1]);
            all.Add((Seconds(from), Seconds(to), System.Text.RegularExpressions.Regex.Replace(string.Join(' ', rows[(k + 1)..]), "<[^>]*>", "").Trim()));
        }
        return all;
        static double Seconds(string s) => s.Trim().Split(' ')[0].Replace(',', '.').Split(':').Aggregate(0d, (sum, part) => sum * 60 + (double.TryParse(part, out var v) ? v : 0));
    }

    protected override void Toggled(bool on) { if (view != null) view.Enabled = on; if (!on) { Hush(); Uncover(); } else if (On == FilmOn.FullScreen && World.Playing && !ended) Cover(); }
    public override void Stop() { Uncover(); Close(); opened = ""; view?.Node.Destroy(); view = null; }
}
