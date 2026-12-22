namespace Ara;

/// <summary>A recording, or one made from code. Play it anywhere.</summary>
public sealed unsafe class Sound
{
    internal uint Id { get; }
    public string? Source { get; private init; }
    public float Seconds { get; }
    static readonly Dictionary<string, Sound> cache = []; static readonly Dictionary<string, Task<uint>> ahead = [];
    internal static void Ahead(string path) { var full = Assets.Full(path); ahead[path] = Task.Run(() => Native.ara_sound_load(full)); }
    Sound(uint id) { Id = id; Seconds = Native.ara_sound_length(id); }
    /// <summary>Load WAV, OGG, MP3 or FLAC.</summary>
    public static Sound? Load(string path)
    {
        if (cache.TryGetValue(path, out var s)) return s;
        if (Assets.Find(path) is not { } full) return null;
        Late.Saw("sound", path);
        uint id = ahead.Remove(path, out var soon) ? soon.Result : Native.ara_sound_load(full);
        if (id == 0) { Log.Error($"Cannot read sound {path}"); return null; }
        return cache[path] = new(id) { Source = path };
    }
    sealed class Family { public required Sound[] all; public int last = -1; }
    static readonly Dictionary<string, Family> families = [];
    /// <summary>One of several versions, never the same twice in a row: "engine/sounds/hit_wood" picks from hit_wood_0.ogg, hit_wood_1.ogg and so on. A single file works too.</summary>
    public static Sound? Pick(string name)
    {
        if (!families.TryGetValue(name, out var f))
        {
            var all = new List<Sound>();
            if (Assets.Exists(name)) { if (Load(name) is { } whole) all.Add(whole); }
            else foreach (var type in new[] { ".ogg", ".wav" }) if (Assets.Exists(name + type)) { if (Load(name + type) is { } one) all.Add(one); }
            else for (int i = 0; Assets.Exists($"{name}_{i}{type}") && Load($"{name}_{i}{type}") is { } s; ++i) all.Add(s);
            if (all.Count == 0) Log.Error($"No sounds named {name}_0.ogg, {name}_1.ogg …");
            families[name] = f = new() { all = [.. all] };
        }
        if (f.all.Length == 0) return null;
        // Its own dice: sounds must not change what happens in the game.
        int i2 = Random.Shared.Next(f.all.Length); if (i2 == f.last) i2 = (i2 + 1) % f.all.Length; f.last = i2; return f.all[i2];
    }
    /// <summary>Play once by name, with or without the ending: Sound.Play("engine/sounds/reload"). Several versions take turns.</summary>
    public static Voice? Play(string name, float gain = 1, float pitch = 1, Bus bus = Bus.Interface) => Pick(name)?.Play(gain, pitch, bus);
    /// <summary>Play once at a place by name.</summary>
    public static Voice? Play(string name, Vector3 at, float gain = 1, float pitch = 1, float range = 60, float near = 1.5f) => Pick(name)?.Play(at, gain, pitch, range, Bus.Effects, near);
    /// <summary>Compute a sound: a function from seconds to -1..1.</summary>
    public static Sound Make(float seconds, Func<float, float> wave, int rate = 48000)
    {
        var data = new float[(int)(seconds * rate)];
        for (int i = 0; i < data.Length; ++i) data[i] = wave(i / (float)rate);
        fixed (float* d = data) return new(Native.ara_sound_create(d, data.Length, 1, rate));
    }
    /// <summary>Play once at a place. range is where it can no longer be heard, near the distance within which it does not get louder.</summary>
    public Voice Play(Vector3 at, float gain = 1, float pitch = 1, float range = 60, Bus bus = Bus.Effects, float near = 1.5f) => Start(new() { sound = Id, bus = (int)bus, spatial = 1, position = at, gain = gain, pitch = pitch, range = range, near_range = near, reverb = 1 });
    /// <summary>Play once without a place, for the interface and music.</summary>
    public Voice Play(float gain = 1, float pitch = 1, Bus bus = Bus.Interface, bool loop = false) => Start(new() { sound = Id, bus = (int)bus, gain = gain, pitch = pitch, loop = loop ? 1 : 0 });
    internal static Voice Start(AraVoice v) => new(Native.ara_voice_play(&v), v);
}
/// <summary>A sound that is playing.</summary>
public sealed unsafe class Voice
{
    readonly uint id;
    internal AraVoice state;
    internal Voice(uint id, AraVoice state) { this.id = id; this.state = state; }
    public bool Playing => Native.ara_voice_active(id) != 0;
    internal void Send() { fixed (AraVoice* v = &state) Native.ara_voice_set(id, v); }
    public float Gain { get => state.gain; set { state.gain = value; Send(); } }
    public float Pitch { get => state.pitch; set { state.pitch = value; Send(); } }
    public Vector3 Position { get => state.position; set { state.position = value; Send(); } }
    /// <summary>0 clear, 1 heard through a wall.</summary>
    public float Muffle { get => state.lowpass; set { state.lowpass = value; Send(); } }
    public void Stop(float fade = .05f) => Native.ara_voice_stop(id, fade);
}
public enum Bus { Master, Effects, Music, Voices, Ambience, Interface, Engine }

public static unsafe class Audio
{
    static readonly (float game, float muffle, float player)[] buses = [.. Enumerable.Repeat((1f, 0f, 1f), 7)];
    /// <summary>Volume of a group of sounds, 0 to 1. The player's own choice from the settings comes on top.</summary>
    public static void Volume(Bus bus, float gain, float muffle = 0) { ref var b = ref buses[(int)bus]; b.game = gain; b.muffle = muffle; Native.ara_bus((int)bus, b.game * b.player, muffle); }
    internal static void Chosen(Bus bus, float gain) { ref var b = ref buses[(int)bus]; b.player = gain; Native.ara_bus((int)bus, b.game * b.player, b.muffle); }
    /// <summary>The room everything is heard in. Size 0 is outdoors, 1 a cathedral.</summary>
    public static void Room(float size, float wet, float damping = .5f) => Native.ara_reverb(size, damping, wet);
    /// <summary>Where the listener is.</summary>
    public static Vector3 Ears => at;
    public static void StopAll(float fade = .3f) => Native.ara_voice_stop(0, fade);
    public static bool Paused { set => Native.ara_audio_pause(value ? 1 : 0); }
    static Vector3 at, before; static Quaternion turn = Quaternion.Identity;
    internal static void Listener(Vector3 p, Quaternion r) { at = p; turn = r; }
    internal static void Update()
    {
        var v = Time.Delta > 1e-5f ? (at - before) / Time.Delta : default;
        if (v.Length() > 200) v = default; // a cut, not a movement
        before = at;
        Native.ara_listener(at, turn, v);
    }
    /// <summary>Save samples as a WAV file.</summary>
    public static void WriteWav(string path, short[] samples, int channels, int rate)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes); w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()));
    }
}

/// <summary>A sound that belongs to a node: engines, rivers, radios.</summary>
[Menu("Sound", "volume-2")]
public sealed class SoundSource : Component
{
    Voice? voice;
    public Sound? Sound { get; set { field = value; Changed(); } }
    [Range(0, 2)] public float Gain { get; set; } = 1;
    [Range(.1f, 4)] public float Pitch { get; set; } = 1;
    public float Range { get; set; } = 60;
    /// <summary>Distance within which it does not get louder.</summary>
    public float Near { get; set; } = 1.5f;
    [Range(0, 1)] public float Muffle { get; set; }
    public bool Loop { get; set; } = true;
    public Bus Bus { get; set; } = Bus.Effects;
    /// <summary>Off plays it the same everywhere.</summary>
    public bool Spatial { get; set; } = true;
    Vector3 last;
    public override void Start() { last = Position; Begin(); }
    protected override void Apply() { voice?.Stop(); voice = null; Begin(); }
    void Begin()
    {
        if (Sound == null || !running || voice != null) return;
        voice = Sound.Start(State(default));
    }
    AraVoice State(Vector3 v) => new() { sound = Sound!.Id, bus = (int)Bus, loop = Loop ? 1 : 0, spatial = Spatial ? 1 : 0, position = Position, velocity = v, gain = Gain, pitch = Pitch, range = Range, near_range = Near, lowpass = Muffle, reverb = 1 };
    public override void Frame()
    {
        if (voice == null) return;
        var v = Time.Delta > 1e-5f ? (Position - last) / Time.Delta : default;
        last = Position;
        voice.state = State(v.Length() < 300 ? v : default); voice.Send();
    }
    protected override void Toggled(bool on) { if (on) Begin(); else { voice?.Stop(); voice = null; } }
    public override void Stop() => voice?.Stop();
}
