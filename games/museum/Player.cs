/// <summary>The night guard: eyes, legs and a flashlight that fails when the armour is near.</summary>
sealed class Guard : Component
{
    public static Guard? Me { get; private set; }
    public FirstPerson View { get; private set; } = null!; Flashlight light = null!; Voice? heart; float fear;

    public override void Start()
    {
        Me = this; Node.Add<Character>(c => c.Radius = .28f); View = Node.Add<FirstPerson>(f => { f.WalkSpeed = 2.7f; f.RunSpeed = 4.7f; f.Fov = 68; }); light = Node.Add<Flashlight>(f => { f.Power = 80; f.Color = "#ffeccc"; });
    }
    public override void Stop() { if (Me == this) Me = null; heart?.Stop(); }
    public override void Tick()
    {
        View.Control = Game.Playing;
        if (Game.Stage == Stage.Caught) // round to the face of it
        {
            var to = Suit.Walking.Position + Vector3.UnitY * 1.72f - View.Camera.Node.Position; float turn = MathF.IEEERemainder(MathF.Atan2(to.X, to.Z) / Maths.Degrees - View.Yaw, 360);
            View.Yaw += turn * (1 - MathF.Exp(-9 * Time.Step)); View.Pitch = Maths.Damp(View.Pitch, -MathF.Atan2(to.Y, to.Flat().Length()) / Maths.Degrees, 9, Time.Step);
        }
        float near = Suit.Walking.Awake ? Maths.Smooth(9, 1.6f, Vector3.Distance(Suit.Walking.Position, Position)) : 0; fear = Maths.Damp(fear, near, near > fear ? 4 : .8f, Time.Step);
        light.Flicker = fear * .55f; heart ??= Sound.Pick("engine/sounds/heart")?.Play(0, 1, Bus.Effects, loop: true); if (heart != null) { heart.Gain = Game.Playing ? fear * .9f : 0; heart.Pitch = 1 + fear * .35f; }
    }

    /// <summary>A place is before the eyes and nothing solid is between. What is asked here decides whether things move.</summary>
    public static bool Sees(Vector3 point)
    {
        if (Me is not { } me) return false; var eye = me.View.Camera.Node; var to = point - eye.Position; float far = to.Length(); if (far < .1f) return true; to /= far;
        var at = Vector3.Transform(to, Quaternion.Conjugate(eye.Rotation)); float tall = MathF.Tan(me.View.Fov * .5f * Maths.Degrees); // where it is in the picture, a little beyond its edges
        if (at.Z <= 0 || MathF.Abs(at.Y / at.Z) > tall * 1.15f || MathF.Abs(at.X / at.Z) > tall * App.Width / App.Height * 1.08f) return false;
        return !Physics.Ray(eye.Position, to, out _, far - .35f, Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris));
    }
}
