namespace Ara;

/// <summary>When a change in the music happens.</summary>
public enum When { Now, Beat, Bar, End }

/// <summary>Music that follows the game. It has sections, such as calm and fight, and each is a stack of layers that play in step. Intensity brings the layers in one after another, and Go changes the section on the beat.
/// <code>
/// static readonly Song song = new(100) { ["calm"] = ["pads", "harp"], ["fight"] = ["pads", "bass", "drums", "brass"] };
/// song.Play("calm");  song.Intensity = danger;  song.Go("fight");
/// </code>
/// Layers are recordings in the Assets of the game or full paths, all at the same speed. Long ones are read from the file while they play.</summary>
public sealed class Song(float bpm, int beats = 4)
{
    sealed class Layer { public required string name; public Voice? voice; public float level, want = 1, speed = 1, shown; }
    readonly Dictionary<string, string[]> sections = []; readonly Dictionary<string, Layer> layers = []; readonly List<(ulong when, Action act)> due = [];
    static readonly List<Song> live = []; ulong began; int last = -1; bool on;
    static ulong Clock => Native.ara_audio_clock();
    double Length => 60.0 / bpm * 48000;
    /// <summary>The layers of a section, the quiet ones first.</summary>
    public string[] this[string section] { get => sections[section]; set => sections[section] = value; }
    /// <summary>Loudness of all of it.</summary>
    public float Gain { get; set; } = .5f;
    /// <summary>0 plays the first layer alone, 1 plays all. The ones between fade in as it rises.</summary>
    public float Intensity { get; set; } = 1;
    /// <summary>The section that plays.</summary>
    public string Section { get; private set; } = "";
    /// <summary>Beats since it began, with the fraction.</summary>
    public double Beat => on && Clock > began ? (Clock - began) / Length : 0;
    /// <summary>Raised on every beat with its number in the bar, 0 first. Lights and enemies can move to it.</summary>
    public event Action<int>? Beats;
    static string Path(string name) => Assets.Exists(name) ? name : Assets.Exists(name + ".ogg") ? name + ".ogg" : Assets.Exists(name + ".wav") ? name + ".wav" : $"engine/sounds/{name}.ogg";

    /// <summary>Begin with a section.</summary>
    public void Play(string section, float fade = 1)
    {
        if (on) { Go(section, When.Bar); return; }
        on = true; began = Clock + 2400; last = -1; if (!live.Contains(this)) live.Add(this);
        foreach (var name in sections[section]) Begin(name, began, fade);
        Section = section;
    }
    /// <summary>Change to another section at the next beat, bar or end of the longest layer. A layer that both have plays on without a break.</summary>
    public void Go(string section, When on = When.Bar, float fade = .08f)
    {
        if (!this.on) { Play(section); return; }
        if (section == Section) return;
        var old = Section; Section = section; ulong when = Next(on); due.Clear();
        foreach (var name in sections[old]) if (!sections[section].Contains(name) && layers.Remove(name, out var gone)) gone.voice?.StopAt(when, on == When.Now ? MathF.Max(fade, .4f) : fade);
        foreach (var name in sections[section]) if (!layers.ContainsKey(name)) Begin(name, when, on == When.Now ? .4f : 0);
    }
    /// <summary>Loudness of one layer by hand, on top of what Intensity does.</summary>
    public void Level(string layer, float gain, float seconds = 1) { if (layers.TryGetValue(layer, out var l)) { l.want = gain; l.speed = 1 / MathF.Max(.02f, seconds); } }
    /// <summary>A single sound in step with the music: a hit, a cymbal, a fanfare.</summary>
    public void Sting(string sound, When on = When.Beat, float gain = 1)
    {
        if (Sound.Load(Path(sound)) is { } s) Sound.Start(new() { sound = s.Id, bus = (int)Bus.Music, gain = gain * Gain * 2, pitch = 1, when = this.on ? Next(on) : 0 });
    }
    public void Stop(float fade = 2) { foreach (var l in layers.Values) l.voice?.Stop(fade); layers.Clear(); live.Remove(this); on = false; Section = ""; }

    void Begin(string name, ulong when, float fade)
    {
        if (Sound.Load(Path(name)) is not { } sound) { Log.Error($"No music layer {name}"); return; }
        int i = Array.IndexOf(sections[Section == "" ? sections.First(s => s.Value.Contains(name)).Key : Section], name);
        var l = layers[name] = new() { name = name, level = 1, shown = fade > 0 ? 0 : Loud(name) };
        l.voice = Sound.Start(new() { sound = sound.Id, bus = (int)Bus.Music, gain = l.shown * Gain, pitch = 1, loop = 1, when = when });
    }
    // The first layer is always there. The others share the way up.
    float Loud(string name)
    {
        var all = Section != "" ? sections[Section] : []; int i = Array.IndexOf(all, name); if (i <= 0 || all.Length < 2) return 1;
        float step = 1f / (all.Length - 1); return Maths.Smooth((i - 1) * step + step * .15f, i * step - step * .15f + .001f, Intensity);
    }
    ulong Next(When on)
    {
        ulong now = Clock; if (on == When.Now || now < began) return Math.Max(now, began);
        double unit = Length * (on == When.Beat ? 1 : on == When.Bar ? beats : Math.Max(1, Math.Round(Sections(Section) * 48000 / Length)));
        double n = Math.Floor((now - began + 1200) / unit) + 1; return began + (ulong)Math.Round(n * unit); // nothing can start in what already went to the loudspeakers
    }
    float Sections(string section) { float most = 0; foreach (var name in sections.GetValueOrDefault(section) ?? []) if (Sound.Load(Path(name)) is { } s) most = MathF.Max(most, s.Seconds); return most; }

    internal static void Update()
    {
        for (int i = live.Count - 1; i >= 0; --i) live[i].Step();
    }
    void Step()
    {
        float dt = App.FrameStep;
        foreach (var l in layers.Values)
        {
            l.level = Maths.Toward(l.level, l.want, dt * l.speed); float want = l.level * Loud(l.name); l.shown = MathF.Abs(want - l.shown) < .002f ? want : Maths.Damp(l.shown, want, 2.5f, dt);
            if (l.voice != null && MathF.Abs(l.voice.Gain - l.shown * Gain) > .0005f) l.voice.Gain = l.shown * Gain;
        }
        if (Beats == null || Clock < began) return;
        for (int beat = (int)Beat; last < beat;) { last = Math.Max(last + 1, beat - 1); Beats(last % beats); }
    }
    internal static void Reset() { foreach (var s in live.ToArray()) s.Stop(.3f); }
}
