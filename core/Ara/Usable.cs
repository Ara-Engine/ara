namespace Ara;

/// <summary>Something to walk up to and use: a switch, a chest, a letter, a person to talk to. Whoever plays with a FirstPerson or ThirdPerson rig sees its Text beside the key when they look at it from near by,
/// and pressing "Use" raises Used. That is E, or X on a gamepad, unless you Bind "Use" yourself. Of several the one in the middle of the view counts, and nothing works through a wall.</summary>
[Menu("Gameplay", "hand")]
public sealed class Usable : Component
{
    /// <summary>What pressing does: "Open the chest".</summary>
    public string Text { get; set; } = "Use";
    /// <summary>Metres from which it can be used.</summary>
    [Range(.5f, 10)] public float Reach { get; set; } = 2.2f;
    /// <summary>Seconds to hold the key, for what nobody should do by accident. 0 for a short press.</summary>
    [Range(0, 5)] public float Hold { get; set; }
    /// <summary>It can be used now. Without one it always can.</summary>
    [Hide] public Func<bool>? Ready { get; set; }
    /// <summary>Somebody used it. Gives who, the node of their rig.</summary>
    public event Action<Node>? Used;
    /// <summary>What the player whose code runs could use now.</summary>
    public static Usable? Now => offers[Seats.Now] is { Alive: true } u ? u : null;
    /// <summary>Off when your own interface says it, from Now.</summary>
    public static bool Prompts { get; set; } = true;

    static readonly Usable?[] offers = new Usable?[Seats.Most + 1]; static readonly float[] held = new float[Seats.Most + 1], shown = new float[Seats.Most + 1];
    internal static void Fresh() { Array.Clear(offers); Array.Clear(held); Array.Clear(shown); Prompts = true; }
    /// <summary>Use it, as if a player had.</summary>
    public void Use(Node who) { if (Enabled && Ready?.Invoke() != false) Used?.Invoke(who); }

    /// <summary>For a rig of your own, every Tick: what who can use from these eyes, and using it when they press the key. FirstPerson and ThirdPerson do it by themselves.</summary>
    public static void Offer(Node who, Vector3 eyes, Vector3 look, bool wide = false)
    {
        Usable? best = null; float most = 0; int seat = Seats.Now;
        foreach (var u in World.All<Usable>())
        {
            var away = u.Position - eyes; if (away.LengthSquared() > (u.Reach + 6) * (u.Reach + 6) || !u.Enabled || !u.Node.ActiveInWorld || u.Used == null || u.Node == who) continue;
            // Large things are looked at anywhere on them
            var place = u.Position; if (Editor.Stage.Extent(u.Node) is { } box) place = Vector3.Clamp(eyes + look * Vector3.Dot(box.Center - eyes, look), box.Min, box.Max);
            var to = place - eyes; float far = wide ? MathF.Min(to.Length(), to.Flat().Length() + .4f) : to.Length(); if (far > u.Reach) continue;
            float straight = far < .3f ? 1 : Vector3.Dot(Vector3.Normalize(to), look); if (straight < (wide ? -.1f : .8f)) continue;
            float worth = (wide ? .6f + .4f * straight : MathF.Pow(straight, 6)) / (1 + far * (wide ? 1 : .3f)); if (worth <= most || u.Ready?.Invoke() == false) continue;
            if (to.Length() > .3f && Physics.Ray(eyes, Vector3.Normalize(to), out var hit, to.Length() - .05f, Layers.Except(Layers.Zones, Layers.Characters, Layers.Debris)) && !Same(hit.Node, u.Node)) continue;
            best = u; most = worth;
        }
        if (offers[seat] != best) { offers[seat] = best; held[seat] = 0; }
        if (best == null) return;
        if (best.Hold <= 0) { if (Input.Pressed("Use")) best.Used?.Invoke(who); return; }
        if (Input.Pressed("Use")) held[seat] = 1e-3f; else if (!Input.Down("Use")) held[seat] = 0; else if (held[seat] > 0 && (held[seat] += Time.Step) >= best.Hold) { held[seat] = 0; best.Used?.Invoke(who); }
        static bool Same(Node? hit, Node of) { for (var n = hit; n != null; n = n.Parent) if (n == of) return true; for (Node? n = of; n != null; n = n.Parent) if (n == hit) return true; return false; }
    }
    static string last = "Use";
    internal static void Prompt(bool on)
    {
        int seat = Seats.Now; var u = on && Prompts ? Now : null; shown[seat] = Maths.Damp(shown[seat], u != null ? 1 : 0, 18, App.FrameStep); if (u != null) last = u.Text; if (shown[seat] < .02f) return;
        float x = Ui.Width / 2, y = Ui.Height * .64f, wide = Hud.Prompt("Use", last, x, y, shown: shown[seat]);
        if (u is { Hold: > 0 } && held[seat] > 0) Ui.Box(new(x - wide / 2, y + 48, wide * Maths.Clamp01(held[seat] / u.Hold), 4), Ui.Theme.Accent, 2);
    }
    public override void Guide() => Sketch.Ball(Position, Reach, new(.5f, .85f, 1), 1);
}
