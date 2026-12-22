namespace Ara;

/// <summary>What a sound, or a whole group of them, goes through on its way to the ear. The values it starts with change nothing.</summary>
public sealed class Effects
{
    /// <summary>Louder or quieter, in dB. 6 is twice as strong.</summary>
    [Range(-60, 24)] public float Gain { get; set; }
    /// <summary>Tones above this many Hz are taken away. 800 is through a wall, 20000 is open.</summary>
    [Range(20, 20000)] public float LowPass { get; set; } = 20000;
    /// <summary>Tones below this many Hz are taken away. 400 is a small loudspeaker, 10 is open.</summary>
    [Range(10, 8000)] public float HighPass { get; set; } = 10;
    /// <summary>In dB, around 220 Hz and below.</summary>
    [Range(-24, 24)] public float Bass { get; set; }
    /// <summary>In dB, around 1100 Hz.</summary>
    [Range(-24, 24)] public float Middle { get; set; }
    /// <summary>In dB, around 4200 Hz and above.</summary>
    [Range(-24, 24)] public float Treble { get; set; }
    /// <summary>A compressor: loud and quiet move closer together. 1 is as dense as a voice on the radio.</summary>
    [Range(0, 1)] public float Squeeze { get; set; }
    /// <summary>Distortion, from warm to torn.</summary>
    [Range(0, 1)] public float Drive { get; set; }
    /// <summary>How loud the first repeat is.</summary>
    [Range(0, 1)] public float Echo { get; set; }
    /// <summary>Seconds between repeats, up to 2.7.</summary>
    [Range(.02f, 2.7f)] public float EchoTime { get; set; } = .35f;
    /// <summary>How much of each repeat is left in the next.</summary>
    [Range(0, .95f)] public float EchoRepeat { get; set; } = .4f;
    /// <summary>More of it goes into the room.</summary>
    [Range(0, 1)] public float Reverb { get; set; }
    /// <summary>Half tones up or down. It does not get faster or slower, as Voice.Pitch would.</summary>
    [Range(-24, 24)] public float Pitch { get; set; }

    /// <summary>A voice over the radio.</summary>
    public static Effects Radio => new() { HighPass = 420, LowPass = 3200, Middle = 5, Squeeze = .8f, Drive = .28f };
    /// <summary>Loudspeakers across a square.</summary>
    public static Effects Megaphone => new() { HighPass = 500, LowPass = 4500, Middle = 7, Squeeze = .6f, Drive = .45f, Echo = .3f, EchoTime = .19f, EchoRepeat = .35f };
    /// <summary>Something large that speaks.</summary>
    public static Effects Monster => new() { Pitch = -6, Bass = 6, Drive = .12f, Reverb = .3f };

    internal AraEffects Raw => new() { gain = Gain, low = LowPass, high = HighPass, bass = Bass, middle = Middle, treble = Treble, squeeze = Squeeze, drive = Drive, echo = Echo, echo_time = EchoTime, echo_repeat = EchoRepeat, reverb = Reverb, pitch = Pitch };
    internal static readonly AraEffects Plain = new Effects().Raw;
    // Several at once: gains add up, and the tightest filter wins.
    internal void Onto(ref AraEffects to, float w)
    {
        to.gain += Gain * w; to.bass += Bass * w; to.middle += Middle * w; to.treble += Treble * w; to.pitch += Pitch * w; to.reverb += Reverb * w;
        to.low = MathF.Min(to.low, 20000 * MathF.Pow(LowPass / 20000, w)); to.high = MathF.Max(to.high, 10 * MathF.Pow(HighPass / 10, w));
        to.squeeze = MathF.Max(to.squeeze, Squeeze * w); to.drive = MathF.Max(to.drive, Drive * w);
        if (Echo * w > to.echo) { to.echo = Echo * w; to.echo_time = EchoTime; to.echo_repeat = EchoRepeat; }
    }
}

/// <summary>A way everything sounds for a while: paused, under water, badly hurt. Several can be on at once, each as strongly as you say.
/// <code>Mix.LowHealth.Blend(1 - health.Share);</code>
/// Make your own: <code>static readonly Mix Dream = new() { World = new() { LowPass = 1500, Echo = .4f }, [Bus.Music] = new() { Pitch = -3 } };</code></summary>
public sealed class Mix
{
    readonly Effects?[] groups = new Effects?[7]; Voice? loop; float from, to, time, length;
    static readonly List<Mix> live = [];
    /// <summary>What one group goes through.</summary>
    public Effects? this[Bus bus] { get => groups[(int)bus]; set => groups[(int)bus] = value; }
    /// <summary>The four groups that belong to the place: effects, voices, ambience and engines.</summary>
    public Effects? World { set => groups[(int)Bus.Effects] = groups[(int)Bus.Voices] = groups[(int)Bus.Ambience] = groups[(int)Bus.Engine] = value; }
    /// <summary>A sound that runs while it is on, such as a heartbeat.</summary>
    public string Loop { get; set; } = "";
    [Range(0, 2)] public float LoopGain { get; set; } = .5f;
    /// <summary>These stop where they are while it is fully on, and go on afterwards.</summary>
    public Bus[] Holds { get; set; } = [];
    /// <summary>How strongly it is on right now, 0 to 1.</summary>
    public float Weight { get; private set; }

    /// <summary>What PauseMenu uses. The game stands still, and its music plays on behind a door.</summary>
    public static readonly Mix Paused = new() { [Bus.Ambience] = new() { Gain = -14, LowPass = 700 }, [Bus.Music] = new() { Gain = -5, LowPass = 1100 }, [Bus.Effects] = new() { Gain = -30 }, [Bus.Voices] = new() { Gain = -30 }, [Bus.Engine] = new() { Gain = -30 }, Holds = [Bus.Effects, Bus.Voices, Bus.Engine] };
    /// <summary>Comes by itself when the camera dips into the sea, a lake or a river.</summary>
    public static readonly Mix Underwater = new() { World = new() { LowPass = 520, Bass = 3, Gain = -3 }, [Bus.Ambience] = new() { LowPass = 300, Gain = -12 }, [Bus.Music] = new() { LowPass = 900, Gain = -4 }, Loop = "engine/sounds/underwater.ogg", LoopGain = .5f };
    /// <summary>The world goes dull and the heart pounds. Hud.Wounds turns it on when little life is left.</summary>
    public static readonly Mix LowHealth = new() { World = new() { LowPass = 1400, Gain = -5, Reverb = .12f }, [Bus.Music] = new() { LowPass = 700, Gain = -8 }, Loop = "engine/sounds/heart.ogg", LoopGain = .8f };
    /// <summary>Comes by itself under a roof and between walls: what plays outside gets duller.</summary>
    public static readonly Mix Indoors = new() { [Bus.Ambience] = new() { LowPass = 5000, Gain = -3 } };

    /// <summary>Turn it on or off over some seconds of real time. 0 is off.</summary>
    public void Blend(float weight, float seconds = .4f)
    {
        weight = Maths.Clamp01(weight); if (weight == to) return;
        from = Weight; to = weight; time = 0; length = seconds; if (seconds <= 0) Weight = to;
        if (!live.Contains(this)) live.Add(this);
    }

    static readonly AraEffects[] sent = new AraEffects[7]; internal static readonly Effects?[] Own = new Effects?[7];
    internal static void Reset() { foreach (var m in live) { m.loop?.Stop(); m.loop = null; m.Weight = m.to = 0; } live.Clear(); Array.Clear(Own); }
    internal static unsafe void Update()
    {
        for (int i = live.Count - 1; i >= 0; --i)
        {
            var m = live[i];
            if (m.Weight != m.to) { m.time += App.FrameStep; m.Weight = m.time >= m.length ? m.to : Maths.Lerp(m.from, m.to, Maths.Smooth(0, 1, m.time / m.length)); }
            if (m.Loop != "" && m.Weight > .01f)
            {
                if (m.loop is not { Playing: true }) m.loop = Sound.Load(m.Loop)?.Play(0, 1, Bus.Interface, true);
                if (m.loop != null && MathF.Abs(m.loop.Gain - m.Weight * m.LoopGain) > .001f) m.loop.Gain = m.Weight * m.LoopGain;
            }
            else if (m.loop != null) { m.loop.Stop(.1f); m.loop = null; }
            if (m.Weight == 0 && m.to == 0) live.RemoveAt(i);
        }
        uint held = 0;
        for (int b = 0; b < 7; ++b)
        {
            var sum = Effects.Plain; Own[b]?.Onto(ref sum, 1);
            foreach (var m in live) m.groups[b]?.Onto(ref sum, m.Weight);
            if (Same(sum, sent[b])) continue;
            sent[b] = sum; Native.ara_bus_effects(b, &sum);
        }
        foreach (var m in live) if (m.Weight >= .99f) foreach (var b in m.Holds) held |= 1u << (int)b;
        if (held != holding) Native.ara_audio_hold(holding = held);
    }
    static uint holding;
    static bool Same(in AraEffects a, in AraEffects b) => System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<AraEffects>(in a)).SequenceEqual(System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<AraEffects>(in b)));
}
