namespace Ara;

/// <summary>
/// Several people at one screen. Say how many there are with Seats.Count, and give the node of each player a Seat from 1 on. Whatever hangs below it, and whatever its components make, belongs to that player:
/// their Input is what this one player does, their camera shows in this player's part of the window, and Ui and Camera.ToScreen mean that part. So code that was written for one player works for four.
/// Everyone gets a gamepad. When there is one too few, the first plays with keyboard and mouse. Two without any gamepad share the keyboard: of every control's keys, the first belongs to the one and the second to the other.
/// </summary>
public static unsafe class Seats
{
    public const int Most = 4;
    /// <summary>How many people play here, 1 to 4.</summary>
    public static int Count { get; set => field = Math.Clamp(value, 1, Most); } = 1;
    /// <summary>Two people one above the other, which suits driving, instead of side by side.</summary>
    public static bool Stacked { get; set; }
    /// <summary>Whose code runs right now, 1 to 4. 0 is nobody's, such as the rules of the game or a menu: it hears every gamepad and draws on the whole window.</summary>
    public static int Now { get; private set; }
    /// <summary>The window is divided. It is as soon as each of them has a camera, and not while a camera without a seat has a higher Priority, as for a menu, a film or one picture that all share.</summary>
    public static bool Divided { get; private set; }
    /// <summary>What somebody plays with, for the screen where people join: "Keyboard", "Gamepad", "Gamepad 2", or nothing as long as there is no device for them.</summary>
    public static string Device(int seat) => PadOf(seat) is var p and >= 0 ? Language.Say("Gamepad") + (Input.Pads > 1 ? $" {p + 1}" : "") : seat == 1 || seat == 2 && Together ? Language.Say("Keyboard") : "";
    /// <summary>Do something as one of the players: using (Seats.As(2)) Input.Pressed("Jump"). For code that belongs to nobody.</summary>
    public static Turn As(int seat) { var t = new Turn(Now); Act(seat); return t; }
    /// <summary>Goes back to whoever it was before when it is disposed.</summary>
    public readonly struct Turn : IDisposable { readonly int before; internal Turn(int before) => this.before = before; public void Dispose() => Act(before); }

    internal static void Act(int seat) { if (seat == Now) return; Now = seat; if (Divided) Ui.Sit(seat); }
    /// <summary>The number of somebody's gamepad, or -1.</summary>
    internal static int PadOf(int seat)
    {
        if (Count == 1 || seat == 0) return seat <= 1 ? 0 : -1;
        int want = Input.Pads >= Count ? seat : seat - 1; if (want == 0) return -1;
        for (int i = 0; i < Most; ++i) if (Input.HasPad(i) && --want == 0) return i;
        return -1;
    }
    /// <summary>The first two sit at the same keyboard.</summary>
    internal static bool Together => Count > 1 && PadOf(2) < 0;

    static readonly Vector4[] parts = new Vector4[Most]; static int told = 1;
    /// <summary>The part of the game's picture that somebody sees, in shares of it.</summary>
    static Vector4 Part(int seat) => (Count, seat) switch
    {
        (2, _) when Stacked => new(0, (seat - 1) * .5f, 1, .5f), (2, _) => new((seat - 1) * .5f, 0, .5f, 1),
        (3, 3) => new(0, .5f, 1, .5f), (3 or 4, _) => new((seat - 1) % 2 * .5f, (seat - 1) / 2 * .5f, .5f, .5f), _ => new(0, 0, 1, 1)
    };
    /// <summary>Somebody's part in pixels of the window.</summary>
    internal static Rect Pixels(int seat)
    {
        var d = Ui.Dock ?? new Rect(0, 0, App.Width, App.Height); if (!Divided || seat == 0) return d; var p = Part(seat);
        float x = MathF.Round(p.X * d.W), y = MathF.Round(p.Y * d.H); return new(d.X + x, d.Y + y, MathF.Round((p.X + p.Z) * d.W) - x, MathF.Round((p.Y + p.W) * d.H) - y);
    }
    internal static void Divide(bool on)
    {
        Divided = on; int n = on ? Count : 1; bool same = n == told; for (int i = 0; i < n; ++i) { var p = on ? Part(i + 1) : new(0, 0, 1, 1); same &= p == parts[i]; parts[i] = p; }
        if (same) return; told = n; fixed (Vector4* p = parts) Native.ara_seats(n, p);
    }
    /// <summary>A wide, low part shows more at the sides and less above and below, a tall one the other way round.</summary>
    internal static float Fov(float fov, int seat) { var d = Pixels(seat); return 2 * MathF.Atan(MathF.Tan(fov * Maths.Degrees / 2) * MathF.Sqrt(16 / 9f / (d.W / MathF.Max(1, d.H)))) / Maths.Degrees; }
    /// <summary>The lines between the parts.</summary>
    internal static void Lines()
    {
        if (!Divided) return; float w = 3 / Ui.Scale * MathF.Max(1, App.Height / 1080f), x = Ui.Width / 2 - w / 2, y = Ui.Height / 2 - w / 2; var c = new Color(.02f, .02f, .022f);
        if (Count == 2) { Ui.Box(Stacked ? new(0, y, Ui.Width, w) : new(x, 0, w, Ui.Height), c); return; }
        Ui.Box(new(0, y, Ui.Width, w), c); Ui.Box(new(x, 0, w, Count == 3 ? y : Ui.Height), c);
    }
    internal static void Fresh() { Act(0); Count = 1; Stacked = false; }
}
