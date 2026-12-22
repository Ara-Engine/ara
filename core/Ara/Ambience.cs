namespace Ara;

/// <summary>What a place sounds like: a loop that is all around while the listener is inside, and fades over the edge into that of the next zone. The weather and the zones below get quieter by as much as Outside leaves of them.</summary>
[Menu("Sound", "waves")]
public sealed class AmbienceZone : Area
{
    static readonly List<AmbienceZone> all = []; Voice? voice; float share;
    /// <summary>A loop, such as engine/sounds/cave.ogg.</summary>
    public Sound? Sound { get; set { if (field == value) return; field = value; voice?.Stop(.5f); voice = null; } }
    [Range(0, 2)] public float Gain { get; set; } = .6f;
    /// <summary>What is left in here of the sounds outside: 1 all, 0 none.</summary>
    [Range(0, 1)] public float Outside { get; set; } = .35f;
    /// <summary>How long the place rings, in seconds. -1 lets the engine find out from the walls.</summary>
    [Range(-1, 10)] public float Rings { get; set; } = -1;
    /// <summary>How much of it one hears here right now.</summary>
    [Hide] public float Share => share;
    public override void Start() => all.Add(this);
    public override void Stop() { all.Remove(this); voice?.Stop(.5f); voice = null; }
    protected override void Toggled(bool on) { if (!on) { voice?.Stop(.5f); voice = null; } }

    /// <summary>What the zones leave of the weather.</summary>
    internal static float Rest { get; private set; } = 1;
    internal static void Update()
    {
        Rest = 1; Ringing = -1; if (all.Count == 0) return;
        all.Sort(static (a, b) => b.Priority.CompareTo(a.Priority)); float rings = -1, most = 0;
        for (int i = 0; i < all.Count;)
        {
            // Zones of the same priority share what the higher ones leave.
            int from = i; float sum = 0, left = 0; for (; i < all.Count && all[i].Priority == all[from].Priority; ++i) { var z = all[i]; z.share = z.Enabled && World.Playing ? z.At(Audio.Ears) : 0; sum += z.share; left += z.share * z.Outside; }
            if (sum <= 0) continue; float part = Rest / MathF.Max(1, sum); for (int k = from; k < i; ++k) all[k].share *= part; Rest *= 1 - MathF.Min(1, sum) * (1 - left / sum);
        }
        foreach (var z in all)
        {
            if (z.Rings >= 0 && z.share > most) { most = z.share; rings = z.Rings; }
            if (z.share < .004f || z.Sound == null) { z.voice?.Stop(.3f); z.voice = null; continue; }
            if (z.voice is not { Playing: true }) z.voice = Sound.Start(new() { sound = z.Sound.Id, bus = (int)Bus.Ambience, pitch = 1, loop = 1, start = z.Sound.Seconds * Random.Shared.NextSingle() });
            float gain = z.Gain * MathF.Sqrt(z.share); // equal power, so there is no dip where two cross
            if (MathF.Abs(z.voice.Gain - gain) > .0005f) z.voice.Gain = Maths.Damp(z.voice.Gain, gain, 8, App.FrameStep);
        }
        Ringing = most > .3f ? rings : -1;
    }
    /// <summary>What the strongest zone wants the room to ring like, -1 for as it is.</summary>
    internal static float Ringing { get; private set; } = -1;
}

/// <summary>Sounds that turn up around the listener now and then: drips in a cave, creaks in an old house, far shots. On the node of an AmbienceZone they stay inside it.
/// <code>node.Add&lt;StraySounds&gt;(s => s.Names = ["engine/sounds/drip"]);</code></summary>
[Menu("Sound", "sparkles")]
public sealed class StraySounds : Component
{
    /// <summary>One is picked each time. A name stands for all its versions: "drip" for drip_0.ogg, drip_1.ogg and so on.</summary>
    public List<string> Names { get; set; } = [];
    /// <summary>Seconds between two of them on average.</summary>
    [Range(.1f, 120)] public float Gap { get; set; } = 5;
    [Range(0, 2)] public float Gain { get; set; } = .6f;
    /// <summary>They come from between these two distances.</summary>
    public float Near { get; set; } = 4;
    public float Far { get; set; } = 25;
    /// <summary>Up to this much higher or lower than the listener.</summary>
    public float Height { get; set; } = 4;
    /// <summary>Each one is up to this much higher or deeper, .1 being a tenth.</summary>
    [Range(0, 1)] public float Vary { get; set; } = .12f;
    readonly Rng rng = new(31); double next;
    public override void Frame()
    {
        if (Names.Count == 0 || Camera.Main == null) return;
        if (next == 0) next = Time.Now + rng.Range(0, Gap); if (Time.Now < next) return;
        // Never evenly: short gaps are more likely than long ones, as with everything that happens by chance.
        next = Time.Now + MathF.Max(.05f, Gap * MathF.Min(4, -MathF.Log(1 - rng.Range(0f, .999f))));
        float here = Get<AmbienceZone>()?.Share ?? 1; if (here < .05f) return;
        var at = Audio.Ears + Maths.Around(rng.Range(0f, 360f)) * rng.Range(Near, MathF.Max(Near + .1f, Far)) + Vector3.UnitY * rng.Range(-Height, Height);
        Sound.Pick(rng.Pick(Names))?.Play(at, Gain * here * rng.Range(.5f, 1), 1 + rng.Range(-Vary, Vary), Far * 3, Bus.Ambience, Near);
    }
}
