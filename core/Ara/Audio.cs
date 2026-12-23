using System.Runtime.CompilerServices;
namespace Ara;

/// <summary>A recording, or one made from code. Play it anywhere.</summary>
public sealed unsafe class Sound
{
    internal uint Id { get; }
    public string? Source { get; private init; }
    public float Seconds { get; }
    static readonly Dictionary<string, Sound> cache = []; static readonly Dictionary<string, Task<uint>> ahead = [];
    internal static void Ahead(string path) { var full = Assets.Full(path); ahead[path] = Task.Run(() => Native.ara_sound_load(full)); }
    internal Sound(uint id) { Id = id; Seconds = Native.ara_sound_length(id); }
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
    static readonly Dictionary<uint, string> made = [];
    sealed class Family { public required Sound[] all; public int last = -1; }
    static readonly Dictionary<string, Family> families = [];
    /// <summary>How many of it may play at the same time, loops aside. One more takes the place of the quietest.</summary>
    public int Copies { get; set { field = Math.Max(1, value); Native.ara_sound_limit(Id, field); } } = 16;
    /// <summary>One of several versions, never the same twice in a row: "engine/sounds/hit_wood" picks from hit_wood_0.ogg, hit_wood_1.ogg and so on. A single file works too.</summary>
    public static Sound? Pick(string name)
    {
        if (!families.TryGetValue(name, out var f))
        {
            var all = new List<Sound>();
            if (Assets.Exists(name)) { if (Load(name) is { } whole) all.Add(whole); }
            else foreach (var type in new[] { ".ogg", ".wav" }) if (Assets.Exists(name + type)) { if (Load(name + type) is { } one) all.Add(one); }
            else for (int i = 0; Assets.Exists($"{name}_{i}{type}") && Load($"{name}_{i}{type}") is { } s; ++i) all.Add(s);
            if (all.Count == 0) Log.Error($"No sound named {name}, neither {name}.ogg nor {name}_0.ogg.{Near(name)}");
            families[name] = f = new() { all = [.. all] };
        }
        if (f.all.Length == 0) return null;
        // Its own dice: sounds must not change what happens in the game.
        int i2 = Rng.Aside.Range(0, f.all.Length); if (i2 == f.last) i2 = (i2 + 1) % f.all.Length; f.last = i2; return f.all[i2];
    }
    /// <summary>What the folder has instead: those that share a word with the name, else all, for a message.</summary>
    static string Near(string name)
    {
        int cut = name.LastIndexOf('/'); string folder = cut < 0 ? "" : name[..cut]; var words = name[(cut + 1)..].ToLowerInvariant().Split('_', ' ', '-');
        var there = Assets.Files(folder, "*.*").Where(f => f.EndsWith(".ogg") || f.EndsWith(".wav")).Select(f => System.Text.RegularExpressions.Regex.Replace(Path.ChangeExtension(f, null)!, @"_\d+$", "")).Distinct().ToList();
        var close = there.Where(t => words.Any(w => w.Length > 2 && t[(folder.Length)..].Contains(w, StringComparison.OrdinalIgnoreCase))).ToList(); if (close.Count > 0) there = close;
        return (there.Count == 0 ? "" : $" {(close.Count > 0 ? "Close" : "There is")}: {string.Join(", ", there.Take(100).Select(t => t[(t.LastIndexOf('/') + 1)..]))}") + (folder == "engine/sounds" ? ". ara sounds says what each is" : "");
    }
    /// <summary>Play once by name, with or without the ending: Sound.Play("engine/sounds/reload"). Several versions take turns.</summary>
    public static Voice? Play(string name, float gain = 1, float pitch = 1, Bus bus = Bus.Interface) => Pick(name)?.Play(gain, pitch, bus);
    /// <summary>Play once at a place by name.</summary>
    public static Voice? Play(string name, Vector3 at, float gain = 1, float pitch = 1, float range = 60, float near = 1.5f) => Pick(name)?.Play(at, gain, pitch, range, Bus.Effects, near);
    /// <summary>Compute a sound: a function from seconds to -1..1. name is what "ara hear" calls it, the line of code that made it unless told otherwise.</summary>
    public static Sound Make(float seconds, Func<float, float> wave, int rate = 48000, string? name = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var data = new float[(int)(seconds * rate)];
        for (int i = 0; i < data.Length; ++i) data[i] = wave(i / (float)rate);
        fixed (float* d = data) { var s = new Sound(Native.ara_sound_create(d, data.Length, 1, rate)); made[s.Id] = name ?? $"{file[(file.LastIndexOfAny(['/', '\\']) + 1)..]}:{line}"; return s; }
    }
    /// <summary>Play once at a place. range is where it can no longer be heard, near the distance within which it does not get louder.</summary>
    public Voice Play(Vector3 at, float gain = 1, float pitch = 1, float range = 60, Bus bus = Bus.Effects, float near = 1.5f) => Start(new() { sound = Id, bus = (int)bus, spatial = 1, position = at, gain = gain, pitch = pitch, range = range, near_range = near, reverb = 1 });
    /// <summary>Play once without a place, for the interface and music.</summary>
    public Voice Play(float gain = 1, float pitch = 1, Bus bus = Bus.Interface, bool loop = false) => Start(new() { sound = Id, bus = (int)bus, gain = gain, pitch = pitch, loop = loop ? 1 : 0 });
    internal static Voice Start(AraVoice v)
    {
        // Words, music and the interface are the last to go when there are too many.
        if (v.priority == 0 && v.bus is (int)Bus.Music or (int)Bus.Voices or (int)Bus.Interface) v.priority = 4;
        uint id = Native.ara_voice_play(&v); Hearing.Saw(v, id); return new(id, v);
    }
    /// <summary>What a voice plays, for people: the file without its number, as Pick takes it.</summary>
    internal static string NameOf(uint id) => cache.FirstOrDefault(s => s.Value.Id == id).Key is { } path ? System.Text.RegularExpressions.Regex.Replace(Path.ChangeExtension(path, null).Replace("engine/sounds/", ""), @"_\d+$", "") : made.GetValueOrDefault(id, "made by code");
}
/// <summary>A sound that is playing.</summary>
public sealed unsafe class Voice
{
    readonly uint id; internal uint Id => id;
    internal AraVoice state;
    internal Voice(uint id, AraVoice state) { this.id = id; this.state = state; }
    public bool Playing => Native.ara_voice_active(id) != 0;
    internal void Send() { fixed (AraVoice* v = &state) Native.ara_voice_set(id, v); Hearing.Turned(id, state.gain); }
    public float Gain { get => state.gain; set { state.gain = value; Send(); } }
    public float Pitch { get => state.pitch; set { state.pitch = value; Send(); } }
    public Vector3 Position { get => state.position; set { state.position = value; Send(); } }
    /// <summary>0 clear, 1 heard through a wall.</summary>
    public float Muffle { get => state.lowpass; set { state.lowpass = value; Send(); } }
    /// <summary>Counts for more when there are too many sounds at once. Each step is worth 6 dB.</summary>
    public float Priority { get => state.priority; set { state.priority = value; Send(); } }
    /// <summary>Filters, echo, distortion and more for this one alone.</summary>
    public Effects? Effects { get; set { field = value; var raw = value?.Raw ?? Ara.Effects.Plain; Native.ara_voice_effects(id, &raw); } }
    /// <summary>How much stands between it and the listener, 0 in the open to 1 behind something thick.</summary>
    public float Behind => Native.ara_voice_wall(id);
    /// <summary>How loud the recording is at this moment, 0 to 1, whatever its volume. Moves lips and lights.</summary>
    public float Loud => Native.ara_voice_loud(id);
    public void Stop(float fade = .05f) => Native.ara_voice_stop(id, fade, 0);
    internal void StopAt(ulong when, float fade) => Native.ara_voice_stop(id, fade, when);
}
public enum Bus { Master, Effects, Music, Voices, Ambience, Interface, Engine }

/// <summary>How loud the game may stay. Comfortable turns down what is loud for long. Night also brings up what is quiet.</summary>
public enum Comfort { Full, Comfortable, Night }
/// <summary>How loud a group is right now, in dB below the loudest there can be. LUFS is loudness as people hear it; films stream at -14 to -24.</summary>
public readonly record struct Level(float Peak, float Now, float Lufs, float LufsRecent, float LufsWhole, float Limited, float Lowered, float Ducked, int Voices, int Heard, int Rays);

/// <summary>Everything that is heard: groups with their volume and effects, the room, and what stands in the way.</summary>
public static unsafe class Audio
{
    static readonly (float game, float muffle, float player)[] buses = [.. Enumerable.Repeat((1f, 0f, 1f), 7)];
    /// <summary>Volume of a group of sounds, 0 to 1. The player's own choice from the settings comes on top.</summary>
    public static void Volume(Bus bus, float gain, float muffle = 0) { ref var b = ref buses[(int)bus]; b.game = gain; b.muffle = muffle; Native.ara_bus((int)bus, b.game * b.player, muffle); }
    internal static void Chosen(Bus bus, float gain) { ref var b = ref buses[(int)bus]; b.player = gain; Native.ara_bus((int)bus, b.game * b.player, b.muffle); }
    /// <summary>What a whole group goes through, null for nothing. Mix puts passing moods on top of it.</summary>
    public static void Effects(Bus bus, Effects? effects) => Mix.Own[(int)bus] = effects;
    /// <summary>One group makes room for another: it gets this many dB quieter while the other is louder than above. Music and ambience do that for voices, and music for explosions, from the start. 0 ends it.</summary>
    public static void Duck(Bus quieter, Bus under, float by = 9, float above = -42) => Native.ara_duck((int)quieter, (int)under, by, above);
    /// <summary>How loud a group is right now.</summary>
    public static Level Level(Bus bus = Bus.Master) { AraMeter m; Native.ara_audio_meter((int)bus, &m); return new(m.peak, m.level, m.loudness, m.recent, m.whole, m.reduction, m.leveled, m.ducked, m.voices, m.heard, m.rays); }
    /// <summary>The room everything is heard in, from now on. Size 0 is outdoors, 1 a cathedral. Without it the engine listens to the walls around the camera and finds the room by itself; RoomByItself turns that on again.</summary>
    public static void Room(float size, float wet, float damping = .5f) { RoomByItself = false; Native.ara_reverb(.35f * MathF.Exp(2.9f * size), size, damping, wet); }
    /// <summary>On: rays look for walls and roofs around the listener, and rooms, halls and caves sound like what they are.</summary>
    public static bool RoomByItself { get; set; } = true;
    /// <summary>On: what stands between a sound and the listener muffles it.</summary>
    public static bool Walls { get; set; } = true;
    /// <summary>How closed in the listener is: 0 under the open sky, 1 in a cave.</summary>
    public static float Enclosed => Acoustics.Enclosed;
    public static Comfort Comfort { get; set { field = value; Native.ara_audio_comfort((int)value); } } = Comfort.Comfortable;
    /// <summary>Where the listener is.</summary>
    public static Vector3 Ears => at;
    public static void StopAll(float fade = .3f) => Native.ara_voice_stop(0, fade, 0);
    public static bool Paused { set => Native.ara_audio_pause(value ? 1 : 0); }
    // One for each player at this screen
    static readonly (Vector3 at, Vector3 before, Quaternion turn)[] ears = [.. Enumerable.Repeat((default(Vector3), default(Vector3), Quaternion.Identity), Seats.Most)];
    static Vector3 at => ears[0].at;
    internal static void Listener(Vector3 p, Quaternion r, int seat = 0) { ref var e = ref ears[Math.Max(0, seat - 1)]; e.at = p; e.turn = r; }
    /// <summary>How far something is from the nearest listener.</summary>
    internal static float Far(Vector3 from) { float d = Vector3.Distance(from, at); for (int i = 1; i < Listeners; ++i) d = MathF.Min(d, Vector3.Distance(from, ears[i].at)); return d; }
    static int Listeners => Seats.Divided ? Seats.Count : 1;
    static bool set;
    // What stands in the way of a sound. People and flying things do not.
    static readonly uint solid = Layers.Only(Layers.World, Layers.Props, Layers.Doors);
    internal static void Update()
    {
        if (!set) { set = true; Duck(Bus.Music, Bus.Voices, 9, -44); Duck(Bus.Ambience, Bus.Voices, 5, -44); Duck(Bus.Music, Bus.Effects, 7, -21); }
        for (int i = 0; i < Listeners; ++i)
        {
            ref var e = ref ears[i]; var v = Time.Delta > 1e-5f ? (e.at - e.before) / Time.Delta : default;
            if (v.Length() > 200) v = default; // a cut, not a movement
            e.before = e.at; Native.ara_listener(i, Listeners, e.at, e.turn, v);
        }
        Native.ara_walls(Walls ? solid : 0);
        if (Camera.Main != null) Mix.Underwater.Blend(World.Playing && Water.Over(at) > .04f ? 1 : 0, .12f);
        AmbienceZone.Update(); Acoustics.Update(); Song.Update(); Mix.Update();
    }
    /// <summary>As at the start of a program.</summary>
    internal static void Fresh() { StopAll(); Song.Reset(); Mix.Reset(); Acoustics.Reset(); RoomByItself = Walls = true; for (int i = 0; i < buses.Length; ++i) Volume((Bus)i, 1); }
    /// <summary>The next seconds of sound, when no device plays them: left and right in turns, 48000 of each per second. For films and tests.</summary>
    internal static float[] Render(float seconds) { var mix = new float[(int)(seconds * 48000) * 2]; fixed (float* m = mix) Native.ara_audio_render(m, mix.Length / 2); return mix; }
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
    /// <summary>Counts for more when there are too many sounds at once. Each step is worth 6 dB.</summary>
    public float Priority { get; set; }
    /// <summary>Filters, echo, distortion and more for this one alone.</summary>
    public Effects? Effects { get; set { field = value; if (voice != null) voice.Effects = value; } }
    /// <summary>Off plays it the same everywhere.</summary>
    public bool Spatial { get; set; } = true;
    Vector3 last; uint carrier; Sound? playing;
    public override void Start() { last = Position; carrier = Node.Above<Body>()?.id ?? 0; Begin(); }
    protected override void Apply() { if (voice != null && playing == Sound && (Loop || voice.Playing)) return; voice?.Stop(); voice = null; Begin(); }
    void Begin()
    {
        if (Sound == null || !running || voice != null) return;
        playing = Sound; voice = Sound.Start(State(default)); if (Effects != null) voice.Effects = Effects;
    }
    AraVoice State(Vector3 v) => new() { sound = Sound!.Id, bus = (int)Bus, loop = Loop ? 1 : 0, spatial = Spatial ? 1 : 0, position = Position, velocity = v, gain = Gain, pitch = Pitch, range = Range, near_range = Near, lowpass = Muffle, reverb = 1, priority = Priority, ignore = carrier };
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
