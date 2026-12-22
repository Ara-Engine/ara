/// <summary>A horse of your own. It grazes, comes when you whistle (H) and carries you faster than anything else on land.</summary>
public sealed class Horse : Component
{
    public static readonly Vector3 Seat = new(0, .86f, -.06f);
    [Hide] public Explorer? Rider;
    [Hide] public float Speed { get; private set; }
    [Hide] public Quaternion Tilt { get; private set; } = Quaternion.Identity;
    static Horse? own;
    Character body = null!; Node figure = null!; Gait gait = null!; ModelView.Handle spine = null!; float heading, bob, rest; Vector3? goal; double wander;
    /// <summary>The saddle, moving with the back.</summary>
    [Hide] public Vector3 SeatNow => Seat + new Vector3(0, bob, 0);
    public static void Whistle()
    {
        if (own is not { Alive: true, Rider: null } h || Explorer.Me is not { } me) return;
        me.Figure.Overlay("wave", "Bip01 Spine1", speed: 1.4f); Sound.Make(.7f, t => MathF.Sin(6.283f * (1500 + 700 * MathF.Sin(t * 9)) * t) * .22f * MathF.Sin(MathF.Min(1, t / .7f) * MathF.PI)).Play(me.Position, .5f);
        // Too far to gallop here: it was grazing just behind the next trees.
        if (Vector3.Distance(h.Position, me.Position) > 140) { var p = me.Position - Vector3.Transform(Vector3.UnitZ, Maths.Yaw(me.View.Yaw + 25)) * 45; h.Node.Teleport(Land.Ground.On(p.X, p.Z, .2f)); }
        h.goal = me.Position;
    }
    public override void Start()
    {
        own = this; body = Node.Add<Character>(c => { c.Height = 1.7f; c.Radius = .5f; c.StepHeight = .55f; c.MaxSlope = 46; c.JumpHeight = 1.5f; c.Grip = 60; c.Mass = 420; c.Push = 2500; });
        var v = World.Model("engine/models/horse.glb"); figure = v.Node.SetParent(Node, false); figure.Add<Animator>(); figure.Add<Steps>(s => { s.Weight = 1.9f; s.Sounds = "engine/sounds/hoof"; }); gait = figure.Add<Gait>(g => { g.Idle = "graze"; });
        spine = v.Part("horse Spine1")!; heading = Node.Angles.Y; rest = float.NaN;
        Node.Add<Spot>(s => { s.Verb = T("Ride"); s.Up = 1.5f; s.Reach = 3.4f; s.Ready = () => Rider == null; s.Use = () => Explorer.Me!.Ride(this); });
    }
    public override void Tick()
    {
        var me = Explorer.Me; float want = 0, turn = heading, top = 5.5f; bool jump = false;
        if (Rider is { Control: true } r)
        {
            var move = Input.Move; bool fast = Input.Down(Key.LeftShift) || Input.Down(Pad.LeftStick) || Input.Down(Pad.RightTrigger); top = fast ? 13 : 6;
            if (move.LengthSquared() > .02f) { var way = Vector3.Transform(new(move.X, 0, move.Y), Maths.Yaw(r.View.Yaw)); turn = MathF.Atan2(way.X, way.Z) / Maths.Degrees; want = MathF.Min(1, move.Length()) * top; }
            jump = Input.Pressed(Key.Space) || Input.Pressed(Pad.A); goal = null;
        }
        else if (goal is { } g && me != null)
        {
            var d = (g - Position).Flat(); if (d.Length() < 2.4f) { goal = null; wander = Time.Now + 25; } else { turn = MathF.Atan2(d.X, d.Z) / Maths.Degrees; want = Math.Clamp(d.Length() * .7f, 1.4f, 11); }
        }
        else if (Time.Now > wander) { wander = Time.Now + Rng.Game.Range(9f, 24f); var p = Position + Rng.Game.Direction.Flat() * 9; if (Land.River.Distance(p.X, p.Z, 40) > 20) goal = p; }
        // It does not walk into deep water, only over a deck. A ball does not slip through the gaps between the planks, as a ray would.
        var ahead = Position + Maths.Around(heading) * (1.6f + Speed * .35f); float wet = Water.Height(ahead.X, ahead.Z) - Land.Ground.Height(ahead.X, ahead.Z);
        if (wet > 1.1f && !(Physics.BallSweep(ahead + Vector3.UnitY * 1.5f, .3f, -Vector3.UnitY * 4, out var deck, Layers.Only(Layers.World)) && deck.Point.Y > Water.Height(ahead.X, ahead.Z))) want = 0;
        float steep = -Vector3.Dot(Land.Ground.Normal(Position.X, Position.Z).Flat(), Maths.Around(heading)); want *= Maths.Lerp(1, .55f, Maths.Clamp01(steep * 1.6f));
        float off = Maths.AngleDelta(heading * Maths.Degrees, turn * Maths.Degrees) / Maths.Degrees; heading += Math.Clamp(off * 4, -1, 1) * Maths.Lerp(190, 85, Maths.Clamp01(Speed / 12)) * Time.Step * (want > 0 || MathF.Abs(off) > 5 && Rider != null ? 1 : 0) * Maths.Clamp01(MathF.Abs(off) / 3);
        Speed = Maths.Toward(Speed, want * Maths.Lerp(1, .5f, Maths.Clamp01(MathF.Abs(off) / 120)), (want > Speed ? 5.5f : 9) * Time.Step);
        if (body.Velocity.Flat().Length() < Speed * .4f && Speed > 3) Speed = MathF.Max(2, Speed - 20 * Time.Step); // ran into something
        body.Speed = MathF.Max(.01f, Speed); body.Wish = Maths.Around(heading); if (Speed < .05f) body.Wish = default; if (jump) body.Jump();
        Node.Rotation = Maths.Yaw(heading); gait.Idle = Rider != null ? "idle" : "graze";
    }
    public override void Frame()
    {
        var n = body.Grounded ? Land.Ground.Normal(Position.X, Position.Z) : Vector3.UnitY; if (Position.Y - Land.Ground.Height(Position.X, Position.Z) > .6f) n = Vector3.UnitY;
        var local = Vector3.Transform(n, Quaternion.Conjugate(Node.Rotation)); Tilt = Maths.Damp(Tilt, Maths.Angles(MathF.Atan2(local.Z, local.Y) / Maths.Degrees * .8f, 0), 6, Time.Delta); figure.LocalRotation = Tilt;
        float y = Node.ToLocal(spine.World.Translation).Y; if (float.IsNaN(rest)) rest = y; rest = Maths.Damp(rest, y, .5f, Time.Delta); bob = Math.Clamp(y - rest, -.2f, .2f);
    }
}

/// <summary>A wild or tame animal that lives in a herd: grazes, strolls after the others and runs from what scares it.</summary>
public sealed class Grazer : Component
{
    public string Kind = "deer"; public float Fear = 26, Flight = 10, Roam = 30; public Vector3 Home;
    enum Mood { Graze, Stroll, Flee }
    Mood mood; double until, call; Vector3 goal; float heading; Character body = null!; Gait gait = null!; readonly Rng rng = new(1); Node figure = null!;
    static readonly List<Grazer> all = [];
    Rng dice = null!;
    public static void Herd(string kind, Vector3 at, int count, float spread, float fear, float flight)
    {
        for (int i = 0; i < count; ++i)
        {
            var r = new Rng((ulong)(i * 77 + kind.Length + (int)at.X)); var p = at + Maths.Around(r.Range(0f, 360f)) * spread * MathF.Sqrt(r.Range(.02f, 1f));
            World.Spawn<Grazer>(Land.Ground.On(p.X, p.Z, .1f), g => { g.Kind = kind; g.Home = at; g.Roam = spread; g.Fear = fear; g.Flight = flight; g.dice = r; g.heading = r.Range(0f, 360f); });
        }
    }
    public override void Start()
    {
        all.Add(this); float s = dice.Range(.88f, 1.08f); bool big = Kind == "deer";
        body = Node.Add<Character>(c => { c.Height = big ? 1.2f : .9f; c.Radius = big ? .3f : .28f; c.StepHeight = .4f; c.MaxSlope = 55; c.Grip = 30; c.Mass = 60; });
        var v = World.Model($"engine/models/{Kind}.glb", default, s); figure = v.Node.SetParent(Node, false); v.DrawDistance = 380; figure.Add<Animator>(); figure.Add<Steps>(x => { x.Weight = .5f; x.Gain = .5f; }); gait = figure.Add<Gait>(); until = dice.Range(0f, 9f);
    }
    public override void Stop() => all.Remove(this);
    public override void Tick()
    {
        if (Explorer.Me is not { } me) return;
        var from = (Position - me.Position).Flat(); float far = from.Length(); if (far > 420) { body.Wish = default; return; }
        if (Kind is "sheep" or "goat" && far < 90 && Time.Now > call) { if (call > 0) Sound.Pick("engine/sounds/bleat")?.Play(Position + Vector3.UnitY, .45f, Kind == "goat" ? 1.25f : dice.Range(.85f, 1.1f), 90, Bus.Effects, 3); call = Time.Now + dice.Range(6f, 40f); }
        float loud = me.Now == Explorer.Way.Ride ? 1.35f : me.Body.Velocity.Flat().Length() < 2.2f ? .5f : 1; bool scared = far < Fear * loud;
        if (scared && mood != Mood.Flee) foreach (var o in all) if (o.Kind == Kind && Vector3.Distance(o.Position, Position) < 24) o.Run(from.Unit(Vector3.UnitX));
        if (mood == Mood.Flee) { if (scared) Run(from.Unit(Vector3.UnitX)); if (Time.Now > until) { mood = Mood.Graze; until = Time.Now + dice.Range(2f, 6f); Home = Vector3.Lerp(Home, Position, .5f); } }
        else if (Time.Now > until)
        {
            if (mood == Mood.Graze) { mood = Mood.Stroll; var p = Home + Maths.Around(dice.Range(0f, 360f)) * Roam * dice.Range(.2f, 1f); goal = Vector3.Lerp(Position, p, .4f); until = Time.Now + 12; }
            else { mood = Mood.Graze; until = Time.Now + dice.Range(4f, 16f); gait.Idle = dice.Value < .75f ? "graze" : "idle"; }
        }
        var way = mood == Mood.Graze ? default : (goal - Position).Flat(); if (mood == Mood.Stroll && way.Length() < 1) until = 0;
        // Keep off each other and out of the water
        Vector3 push = default; foreach (var o in all) if (o != this && (Position - o.Position).Flat() is var d && d.LengthSquared() < 2.4f) push += d.Unit(Vector3.UnitX) * .6f;
        way = way.Unit() + push; float speed = mood switch { Mood.Flee => Flight, Mood.Stroll => 1.1f, _ => push != default ? .6f : 0 };
        if (way.LengthSquared() > .01f)
        {
            var to = Position + way.Unit() * 4; if (Water.Height(to.X, to.Z) > Land.Ground.Height(to.X, to.Z) + .3f) { goal = Position + Vector3.Cross(way.Unit(), Vector3.UnitY) * 20; way = goal - Position; }
            float want = MathF.Atan2(way.X, way.Z) / Maths.Degrees, off = Maths.AngleDelta(heading * Maths.Degrees, want * Maths.Degrees) / Maths.Degrees; heading += Math.Clamp(off, -1, 1) * MathF.Min(MathF.Abs(off), (mood == Mood.Flee ? 320 : 130) * Time.Step);
        }
        body.Speed = MathF.Max(.05f, speed); body.Grip = mood == Mood.Flee ? 22 : 8; body.Wish = speed > 0 ? Maths.Around(heading) : default; Node.Rotation = Maths.Yaw(heading);
        if (mood == Mood.Flee && body.Grounded && Kind == "deer" && dice.Value < .012f) body.Jump();
    }
    void Run(Vector3 away) { mood = Mood.Flee; until = Time.Now + dice.Range(3.5f, 6.5f); goal = Position + (away + Maths.Around(dice.Range(0f, 360f)) * .35f).Unit() * 40; }
    public override void Frame()
    {
        if (Explorer.Me is { } me && Vector3.DistanceSquared(me.Position, Position) > 120 * 120) return;
        var n = Vector3.Transform(Land.Ground.Normal(Position.X, Position.Z), Quaternion.Conjugate(Node.Rotation)); figure.LocalRotation = Maths.Damp(figure.LocalRotation, body.Grounded ? Maths.Angles(MathF.Atan2(n.Z, n.Y) / Maths.Degrees * .8f, 0) : Quaternion.Identity, 6, Time.Delta);
    }
}

/// <summary>The village dog. It trots after you for a while, then goes home.</summary>
public sealed class Dog : Component
{
    Character body = null!; Gait gait = null!; float heading; Vector3 home, goal; double until;
    public override void Start()
    {
        home = goal = Position; body = Node.Add<Character>(c => { c.Height = .7f; c.Radius = .22f; c.StepHeight = .35f; c.Mass = 25; c.Grip = 25; });
        var v = World.Model("engine/models/dog.glb"); v.Node.SetParent(Node, false); v.Node.Add<Animator>(); v.Node.Add<Steps>(s => { s.Weight = .35f; s.Gain = .45f; }); gait = v.Node.Add<Gait>();
    }
    public override void Tick()
    {
        var me = Explorer.Me; float far = me == null ? 999 : Vector3.Distance(me.Position, Position); bool friend = far < 22 && Vector3.Distance(Position, home) < 90 && me!.Now == Explorer.Way.Foot;
        if (friend) goal = me!.Position; else if (Time.Now > until) { until = Time.Now + Rng.Game.Range(4f, 12f); goal = home + Rng.Game.Direction.Flat() * 11; }
        var d = (goal - Position).Flat(); float gap = d.Length() - (friend ? 1.9f : .6f), speed = gap < 0 ? 0 : Math.Clamp(gap * 1.4f, 1.1f, friend ? 7 : 1.6f);
        if (speed > 0 || friend) heading += Maths.AngleDelta(heading * Maths.Degrees, MathF.Atan2(d.X, d.Z)) / Maths.Degrees * (1 - MathF.Exp(-7 * Time.Step));
        body.Speed = MathF.Max(.05f, speed); body.Wish = speed > 0 ? d.Unit() : default; Node.Rotation = Maths.Yaw(heading);
    }
}

/// <summary>Gulls over the fjord. Each one circles, all of them drift together.</summary>
public sealed class Gulls : Component
{
    public int Count = 26; readonly List<(Node node, float phase, float radius, float height, float speed)> birds = []; double cry;
    public override void Start()
    {
        var rng = new Rng(5); var meshes = Enumerable.Range(0, 5).Select(Kit.Gull).ToArray();
        for (int i = 0; i < Count; ++i) { var n = World.Show(rng.Pick(meshes)); n.SetParent(Node); birds.Add((n, rng.Range(0f, 6.28f), rng.Range(14f, 90f), rng.Range(9f, 42f), rng.Range(.07f, .2f) * (rng.Value < .5f ? -1 : 1))); }
    }
    public override void Frame()
    {
        float t = (float)Time.Now; var middle = Position + new Vector3(MathF.Sin(t * .021f) * 120, 0, MathF.Cos(t * .017f) * 60);
        foreach (var (n, phase, radius, height, speed) in birds)
        {
            float a = phase + t * speed; var at = middle + new Vector3(MathF.Cos(a) * radius, height + MathF.Sin(t * .31f + phase * 5) * 4, MathF.Sin(a) * radius * .8f); var way = new Vector3(-MathF.Sin(a) * radius, 0, MathF.Cos(a) * radius * .8f) * MathF.Sign(speed);
            n.Position = at; n.Rotation = Maths.Look(way.Unit(Vector3.UnitZ)) * Maths.Angles(0, 0, -MathF.Sign(speed) * 24);
        }
        if (Time.Now < cry || Game.Sky is { Day: < .4f }) return;
        cry = Time.Now + Random.Shared.NextSingle() * 7 + 2; var b = birds[Random.Shared.Next(birds.Count)]; float pitch = Random.Shared.NextSingle() * .2f + .9f;
        Sound.Pick("engine/sounds/gull")?.Play(b.node.Position, .7f, pitch, 260, Bus.Ambience, 12);
    }
}
