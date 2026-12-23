namespace Ara;

/// <summary>A torch in the hand of a player: add it to the node with the FirstPerson, or to any camera, figure or vehicle, where it shines ahead. It has a bright middle and a soft ring around it,
/// follows the view a little late as a hand does, and F, or the pad upwards, switches it. That control is named "Flashlight".</summary>
[Menu("Gameplay", "flashlight")]
public sealed class Flashlight : Component
{
    /// <summary>Shining. Others in a network game see it too.</summary>
    [Synced] public bool On { get; set { if (field != value) Switched?.Invoke(value); field = value; } } = true;
    [Range(1, 400)] public float Power { get; set; } = 45;
    /// <summary>Degrees from one edge of its light to the other.</summary>
    [Range(10, 120)] public float Angle { get; set; } = 58;
    public float Range { get; set; } = 30;
    public Color Color { get; set; } = "#fff1da";
    /// <summary>Where it is held, seen from the eyes: right, up and ahead in metres.</summary>
    public Vector3 Hand { get; set; } = new(.2f, -.22f, .1f);
    /// <summary>How late it follows the view. 0 is fixed to the head.</summary>
    [Range(0, 3)] public float Lag { get; set; } = 1;
    /// <summary>Its battery is low or something is near: 0 shines steadily, 1 hardly at all.</summary>
    [Range(0, 1)] public float Flicker { get; set; }
    /// <summary>Raised with true or false when it is switched.</summary>
    public event Action<bool>? Switched;
    /// <summary>The lamp itself, for its shadows, its beam in fog or another Mask.</summary>
    [Hide] public Light Lamp => lamp ??= Make(); Light? lamp;

    static Texture? beam; Quaternion turn; bool aimed;
    static Texture Beam => beam ??= Texture.Paint(256, 256, (u, v) =>
    {
        float d = new Vector2(u - .5f, v - .5f).Length() * 2, ring = MathF.Exp(-MathF.Pow((d - .62f) / .05f, 2)) * .05f, l = .16f + .84f * MathF.Exp(-d * d * 9) + ring;
        l *= 1 - Maths.Smooth(.8f, .98f, d); return Color.FromLinear(new(l, l, l * (1 - d * .06f), 1));
    });
    Light Make() { var n = World.Spawn("Flashlight"); n.Helper = true; return n.Add<Light>(l => { l.Kind = LightKind.Spot; l.Edge = .9f; l.Shadows = true; l.Radius = .03f; l.Mask = Beam; }); }
    public override void Start() { if (!Input.Has("Flashlight")) Input.Bind("Flashlight", Pad.Up, Key.F); }
    public override void Tick()
    {
        if (!Mine || Get<FirstPerson>()?.Control == false || !Input.Pressed("Flashlight")) return;
        On = !On; Sound.Play("engine/sounds/ui_click", .4f, .8f);
    }
    public override void Frame()
    {
        var eyes = Get<FirstPerson>()?.Camera.Node ?? Node; var to = eyes.Rotation; if (!aimed || Lag <= 0) { turn = to; aimed = true; }
        turn = Quaternion.Slerp(turn, to, 1 - MathF.Exp(-App.FrameStep * 16 / MathF.Max(.01f, Lag)));
        float dim = Flicker <= 0 ? 1 : MathF.Max(0, 1 - Flicker * (.55f + 1.4f * MathF.Max(0, Noise.At((float)Time.Now * 9, 3) + Noise.At((float)Time.Now * 23, 8) * .6f)));
        Lamp.Node.Position = eyes.Position + Vector3.Transform(Hand, to); Lamp.Node.Rotation = turn; Lamp.Power = On && Enabled && Node.ActiveInWorld ? Power * dim : 0; (Lamp.Angle, Lamp.Range, Lamp.Color) = (Angle, Range, Color);
    }
    public override void Stop() { lamp?.Node.Destroy(); lamp = null; aimed = false; }
}
