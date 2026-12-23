/// <summary>A grandfather clock. One that stands still has to be wound: hold the key, and hope for quiet.</summary>
sealed class Clock : Component
{
    public string Room = ""; public bool Running { get; private set; } SoundSource tick = null!;
    static Sound? bell; static Sound Bell => bell ??= Sound.Make(3.5f, t => { float sum = 0; foreach (var (tone, loud, fade) in ((float, float, float)[])[(1, .5f, 1.1f), (2.01f, .3f, 1.8f), (2.76f, .22f, 2.6f), (5.4f, .1f, 5)]) sum += MathF.Sin(t * MathF.Tau * 196 * tone) * loud * MathF.Exp(-t * fade); return sum * MathF.Min(1, t * 400) * .8f; }, name: "bell");

    /// <summary>Against a wall. A broken one is only for show.</summary>
    public static void Stand(string room, Side side, float along, bool broken = false)
    {
        var (at, turn) = Museum.Wall(room, side, along); at += Vector3.Transform(Vector3.UnitZ, turn) * .24f; var n = World.Model("Models/vintage_grandfather_clock_01/vintage_grandfather_clock_01.gltf", at, 1, turn).Node; n.Name = "Clock"; n.Add<Body>(b => b.Kind = BodyKind.Static); if (!broken) n.Add<Clock>(c => c.Room = room);
    }
    public override void Start()
    {
        tick = Node.Add<SoundSource>(s => { s.Sound = Sound.Pick("engine/sounds/tick"); s.Gain = 0; s.Near = 1; s.Range = 12; s.Bus = Bus.Ambience; });
        Node.Add<Usable>(u => { u.Text = "Wind the clock"; u.Reach = 2; u.Hold = 2.2f; u.Ready = () => !Running && Game.Playing; u.Used += _ => Wind(); });
    }
    public void Wind() { if (Running) return; Running = true; tick.Gain = .8f; Sound.Play("engine/sounds/reload", Position, .7f, .6f); World.After(.7f, () => Strike(1)); Game.Wind(Room); }
    public void Strike(int hours) { for (int i = 0; i < hours; ++i) World.After(i * 1.7f, () => Bell.Play(Position + Vector3.UnitY * 1.6f, .55f, 1, 45), Node); }
}
