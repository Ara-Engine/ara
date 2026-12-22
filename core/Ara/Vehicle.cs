namespace Ara;

public enum Drive { Front, Rear, All, Tracks }

/// <summary>What a tyre stands on. Water is the depth in metres above the texture of the surface.</summary>
public readonly record struct Ground(float Grip = 1, float Rolling = .013f, float Water = 0, float Rough = 0);

/// <summary>One corner of a vehicle: spring, tyre and brake.</summary>
public sealed class Wheel
{
    /// <summary>Centre of the wheel when the vehicle rests, relative to its node.</summary>
    public Vector3 Mount;
    public float Radius = .34f, Width = .24f;
    /// <summary>Friction on dry and wet road. A family car has 1, a race car 1.6.</summary>
    public float Grip = 1.05f, WetGrip = .78f;
    /// <summary>Slip at which the tyre pulls hardest: share of the speed forwards, degrees sideways. More forgives more.</summary>
    public float PeakSlip = .1f, PeakAngle = 8;
    public bool Steers, Driven;
    /// <summary>Share of the braking force, and whether the handbrake holds it.</summary>
    public float Brake = 1;
    public bool Handbrake;
    /// <summary>Metres the spring may move up and down.</summary>
    public float Travel = .1f;
    /// <summary>Bounces per second: 1.2 soft saloon, 2 sports car, 3 race car.</summary>
    public float Spring = 1.7f;
    /// <summary>0 keeps bouncing, .5 firm, 1 dead.</summary>
    public float Damping = .5f;
    /// <summary>A node with the wheel mesh, its axle along X. Or the name of a part of the ModelView on the vehicle.</summary>
    public Node? View;
    public string Part = "";

    // What it is doing now
    [Hide] public bool Grounded { get; internal set; }
    /// <summary>Radians per second.</summary>
    [Hide] public float Turning { get; internal set; }
    [Hide] public float SteerAngle { get; internal set; }
    /// <summary>Metres the spring is pressed in from rest.</summary>
    [Hide] public float Pressed { get; internal set; }
    /// <summary>Newtons on the ground.</summary>
    [Hide] public float Load { get; internal set; }
    [Hide] public Vector3 Point { get; internal set; }
    [Hide] public Vector3 Normal { get; internal set; }
    [Hide] public Ground Ground { get; internal set; }
    /// <summary>0 gripping, 1 fully sliding.</summary>
    [Hide] public float Sliding => !Grounded ? 0 : Maths.Clamp01((new Vector2(slip / PeakSlip, side / MathF.Tan(PeakAngle * Maths.Degrees)).Length() - 1) / 2.5f);
    /// <summary>Speed of the ground under it in m/s, forwards and to the right.</summary>
    [Hide] public Vector2 Speed { get; internal set; }

    internal float rest, stiffness, slip, side, abs = 1, helpBrake, angle, inertia, shown;
    internal Vector3 forward, right; internal Wheel? other; internal ModelView.Handle? part; internal Quaternion restTurn = Quaternion.Identity;
}

/// <summary>
/// Anything that drives: cars, trucks, tanks, bikes with side wheels, rovers. Set Power, TopSpeed and Wheels, give it a Body or let it make one,
/// then set Throttle, Brake and Steer each tick, or add a Driver. Weight shift, slides, wheelspin and aquaplaning come out of the tyre model.
/// </summary>
[Menu("Gameplay", "car")]
public sealed class Vehicle : Component
{
    const int Steps = 6;
    /// <summary>Kilograms.</summary>
    public float Mass { get; set; } = 1400;
    /// <summary>Kilowatts.</summary>
    public float Power { get; set; } = 180;
    /// <summary>Kilometres per hour in the last gear.</summary>
    public float TopSpeed { get; set; } = 230;
    public Drive Drive { get; set; } = Drive.Rear;
    [Range(1, 10)] public int Gears { get; set; } = 6;
    public float MaxRpm { get; set; } = 7000;
    /// <summary>Seconds without drive during a gear change.</summary>
    public float ShiftTime { get; set; } = .12f;
    /// <summary>Largest angle of the front wheels in degrees.</summary>
    public float SteerLock { get; set; } = 34;
    /// <summary>Metres above the bottom of the wheels. Lower corners flatter.</summary>
    public float CenterHeight { get; set; } = .48f;
    /// <summary>Share of the weight on the front wheels.</summary>
    [Range(.2f, .8f)] public float Balance { get; set; } = .52f;
    /// <summary>How strongly the two sides are tied together against leaning.</summary>
    [Range(0, 1)] public float AntiRoll { get; set; } = .45f;
    /// <summary>Drag area in m²: 0.65 car, 1 race car with wings, 6 truck.</summary>
    public float Drag { get; set; } = .68f;
    /// <summary>Wing area in m² that pushes it down at speed.</summary>
    public float Downforce { get; set; } = .15f;
    /// <summary>Stops the wheels from locking, spinning and the car from turning round.</summary>
    [Range(0, 1)] public float Help { get; set; } = 1;
    public bool Automatic { get; set; } = true;
    public List<Wheel> Wheels { get; set; } = [];

    [Hide, Synced] public float Throttle { get; set; }
    /// <summary>Also selects reverse once it stands still.</summary>
    [Hide, Synced] public float Brake { get; set; }
    /// <summary>-1 left to 1 right.</summary>
    [Hide, Synced] public float Steer { get; set; }
    [Hide, Synced] public bool Handbrake { get; set; }
    /// <summary>Held in place with the engine free to rev, for a starting grid.</summary>
    [Hide] public bool Held { get; set; }
    /// <summary>Extra push as a share of the engine, for boosts.</summary>
    [Hide] public float Boost { get; set; }
    /// <summary>What the wheels stand on. Return null to use the default: asphalt that gets wet with the weather, loose soil on terrain.</summary>
    [Hide] public Func<Hit, Ground?>? GroundAt { get; set; }

    [Hide] public Body Body => body!;
    /// <summary>Forward speed in m/s.</summary>
    [Hide] public float Speed { get; private set; }
    [Hide] public float Kph => Speed * 3.6f;
    /// <summary>-1 reverse, 0 neutral, then 1 and up.</summary>
    [Hide] public int Gear { get; private set; } = 1;
    [Hide] public float Rpm => engine * 60 / MathF.Tau;
    [Hide] public bool Shifting => shifting > 0;
    /// <summary>How hard the engine works, 0 to 1. For sound.</summary>
    [Hide] public float EngineLoad { get; private set; }
    /// <summary>Acceleration in m/s² in its own axes, smoothed. For cameras and dials.</summary>
    [Hide] public Vector3 Push { get; private set; }
    /// <summary>Angle in radians between where it points and where it goes.</summary>
    [Hide] public float SlideAngle { get; private set; }
    [Hide] public bool Airborne { get; private set; }

    Body? body;
    float engine = 100, shifting, shiftWait, cut = 1, engineInertia, peakTorque, spread, final, wantedYaw, baseLength = 2.6f;
    bool limiting, built;
    Vector3 lastVelocity, inertia = Vector3.One;

    /// <summary>Four wheels: distance between left and right, front and rear, and their size. Front steers.</summary>
    public Vehicle Axles(float track, float wheelbase, float radius = .34f, float width = .24f, float height = -1)
    {
        Wheels.Clear();
        for (int i = 0; i < 4; ++i) Wheels.Add(new() { Mount = new((i % 2 == 0 ? -.5f : .5f) * track, height < 0 ? radius : height, (i < 2 ? .5f : -.5f) * wheelbase), Radius = radius, Width = width, Steers = i < 2, Handbrake = i >= 2 });
        return this;
    }

    public override void Start()
    {
        if (Wheels.Count == 0) Axles(1.6f, 2.6f);
        body = Get<Body>();
        if (body == null)
        {
            // The box of everything except the wheels
            Bounds box = default; bool any = false;
            if (Get<ModelView>()?.Model is { } m) { box = m.Bounds; any = true; }
            foreach (var v in Node.Below<MeshView>())
            {
                if (v.Mesh == null || Wheels.Any(w => w.View != null && (v.Node == w.View || v.Node.Parent == w.View))) continue;
                var b = v.Mesh.Bounds.Moved(v.Node == Node ? Matrix4x4.Identity : v.Node.Matrix * Inverse(Node.Matrix)); box = any ? box.With(b) : b; any = true;
            }
            float axle = Wheels.Min(w => w.Mount.Y), half = Wheels.Max(w => MathF.Abs(w.Mount.X)), nose = Wheels.Max(w => MathF.Abs(w.Mount.Z));
            if (!any) box = new(new(-half, axle, -nose - .6f), new(half, axle + 1.1f, nose + .6f));
            float floor = MathF.Max(box.Min.Y, axle - Wheels[0].Radius * .35f), roof = MathF.Max(floor + .3f, box.Max.Y), waist = Maths.Lerp(floor, roof, .55f);
            body = Node.Add<Body>(b =>
            {
                b.Kind = BodyKind.Dynamic; b.Layer = Layers.Vehicles; b.Fast = true; b.Friction = .35f;
                // A long lower half and a shorter cabin, so it rolls over like one
                b.Shapes = [Shape.Box(new(box.Size.X, waist - floor, box.Size.Z)).At(new(box.Center.X, (floor + waist) / 2, box.Center.Z)), Shape.Box(new(box.Size.X * .8f, roof - waist, box.Size.Z * .5f)).At(new(box.Center.X, (waist + roof) / 2, box.Center.Z - box.Size.Z * .05f))];
            });
        }
        body.Mass = Mass;
        World.After(0, Build, Node);
    }
    static Matrix4x4 Inverse(Matrix4x4 m) => Matrix4x4.Invert(m, out var i) ? i : Matrix4x4.Identity;

    unsafe void Build()
    {
        if (!Alive || body == null) return;
        // The body balances over the middle of the wheels at CenterHeight
        float bottom = Wheels.Average(w => w.Mount.Y - w.Radius);
        var local = Node.ToLocal(body.Center) - body.CenterOffset;
        float mid = Wheels.Average(w => w.Mount.Z), back = Wheels.Min(w => w.Mount.Z), nose = Wheels.Max(w => w.Mount.Z);
        body.CenterOffset = new Vector3(0, bottom + CenterHeight, mid + (nose - back) * (Balance - .5f)) - local;
        World.After(0, () =>
        {
            Vector3 c, i; Native.ara_body_mass(body.Handle, &c, &i); inertia = Vector3.One / Vector3.Max(i, new(1e-9f));
            var com = Node.ToLocal(c);
            // Static load of every wheel, for any number of them
            float n = Wheels.Count, mz = Wheels.Average(w => w.Mount.Z), sum = 0;
            foreach (var w in Wheels) { float d = w.Mount.Z - mz; sum += d * d; }
            float slope = sum > .01f ? (com.Z - mz) / sum : 0;
            foreach (var w in Wheels)
            {
                float share = MathF.Max(.02f, 1 / n + slope * (w.Mount.Z - mz)), kg = Mass * share;
                w.rest = kg * 9.81f; w.stiffness = kg * MathF.Pow(MathF.Tau * w.Spring, 2);
                w.inertia = 40 * w.Radius * w.Radius * w.Radius * w.Width / .24f * MathF.Max(1, kg / 800);
                w.other = Wheels.Where(o => o != w && MathF.Abs(o.Mount.Z - w.Mount.Z) < .3f && MathF.Sign(o.Mount.X) != MathF.Sign(w.Mount.X)).MinBy(o => MathF.Abs(o.Mount.X + w.Mount.X));
                w.Driven = Drive switch { Drive.All or Drive.Tracks => true, Drive.Front => w.Mount.Z >= mz, _ => w.Mount.Z < mz } || Wheels.Count == 1;
                if (w.View != null) w.restTurn = w.View.LocalRotation;
                if (w.Part != "" && Get<ModelView>()?.Part(w.Part) is { } p) { w.part = p; w.restTurn = p.Rotation; }
            }
            var steering = Wheels.Where(w => w.Steers).ToList(); var fixedWheels = Wheels.Where(w => !w.Steers).ToList();
            baseLength = steering.Count > 0 && fixedWheels.Count > 0 ? MathF.Max(.3f, MathF.Abs(steering.Average(w => w.Mount.Z) - fixedWheels.Average(w => w.Mount.Z))) : 2.6f;
            float limit = MaxRpm / 60 * MathF.Tau;
            peakTorque = Power * 1000 / (.79f * limit); engineInertia = MathF.Max(.05f, peakTorque * 1.7e-4f);
            // The last gear reaches TopSpeed near the limiter; the first pulls away at the edge of grip
            final = limit * .97f * Wheels.Where(w => w.Driven).Average(w => w.Radius) / MathF.Max(1, TopSpeed / 3.6f);
            spread = Math.Clamp(TopSpeed / 58f, 1.8f, 6);
            built = true;
        }, Node);
    }
    float Ratio(int gear) => gear == 0 ? 0 : gear < 0 ? -final * spread * .8f : Gears < 2 ? final : final * MathF.Pow(spread, MathF.Pow((Gears - gear) / (Gears - 1f), 1.12f));
    /// <summary>Set it down somewhere, standing still.</summary>
    public void Place(Vector3 at, Quaternion facing)
    {
        Node.Teleport(at, facing);
        if (body != null) { body.Velocity = default; body.Spin = default; }
        foreach (var w in Wheels) { w.Turning = w.slip = w.side = 0; w.abs = 1; }
        Gear = 1; engine = 100; lastVelocity = default; cut = 1;
    }
    public bool Shift(int to)
    {
        if (to == Gear || shifting > 0 || to < -1 || to > Gears) return false;
        Gear = to; shifting = ShiftTime; return true;
    }

    public override void Tick()
    {
        if (!built || body == null) return;
        if (body.Sleeping && Throttle == 0 && Brake == 0 && Steer == 0) { Speed = 0; return; }
        float dt = Time.Step, h = dt / Steps;
        var place = Node.Matrix; var turn = Node.Rotation; var up = Node.Up; var center = body.Center;
        Vector3 Local(Vector3 v) => Vector3.Transform(v, Quaternion.Conjugate(turn));
        var v = body.Velocity; var spin = body.Spin; var lv = Local(v);
        Speed = lv.Z; SlideAngle = lv.Length() > 2 ? MathF.Atan2(lv.X, MathF.Abs(lv.Z)) : 0;
        Push = Maths.Damp(Push, Local((v - lastVelocity) / dt), 12, dt); lastVelocity = v;

        float lockAngle = Math.Clamp(Steer, -1, 1) * SteerLock * Maths.Degrees, radius = MathF.Abs(lockAngle) > 3e-4f ? baseLength / MathF.Tan(lockAngle) : 1e6f;
        float wet = MathF.Max(World.Weather.Wetness, World.Weather.Rain);
        Airborne = true;
        foreach (var w in Wheels)
        {
            // The inside wheel turns more
            w.SteerAngle = !w.Steers || Drive == Drive.Tracks ? 0 : MathF.Atan(baseLength / (radius - w.Mount.X)) * (w.Mount.Z >= 0 ? 1 : -1);
            var from = Vector3.Transform(w.Mount, place) + up * .6f; float reach = .6f + w.Radius + w.Travel;
            w.Grounded = Physics.Ray(from, -up, out var hit, reach, Layers.Except(Layers.Zones, Layers.Debris), body) && hit.Normal.Y > .2f;
            if (!w.Grounded) { w.Pressed = Maths.Toward(w.Pressed, -w.Travel, dt * 3); w.Load = 0; w.Speed = default; continue; }
            Airborne = false;
            w.Pressed = reach - w.Travel - hit.Distance; w.Point = hit.Point; w.Normal = hit.Normal;
            w.Ground = GroundAt?.Invoke(hit) ?? (hit.Node?.Parent?.Get<Terrain>() is { } land ? Soil(land, hit.Point, wet) : new(MathF.Min(1, hit.Body?.Friction * 1.5f ?? 1), .013f, wet * .0006f));
            w.forward = Vector3.Transform(Vector3.UnitZ, turn * Quaternion.CreateFromAxisAngle(Vector3.UnitY, w.SteerAngle)).Across(w.Normal).Unit();
            w.right = Vector3.Cross(w.Normal, w.forward);
        }

        Aids(dt, Local(spin).Y);
        float brake = Maths.Clamp01(Brake), throttle = Gearbox(dt, ref brake);
        if (throttle == 0 && brake < .02f && MathF.Abs(Speed) < 1.5f && (Drive != Drive.Tracks || MathF.Abs(Steer) < .02f)) brake = .35f; // holds itself on a slope

        // The tyres are stiff, so the vehicle is moved ahead in small steps here and the average force handed to the physics.
        Vector3 total = default, twist = default;
        var toLocal = Quaternion.Conjugate(turn);
        for (int s = 0; s < Steps; ++s)
        {
            Vector3 force = default, torque = default;
            foreach (var w in Wheels) if (w.Grounded)
            {
                var arm = w.Point - center; var ground = v + Vector3.Cross(spin, arm);
                float rate = -Vector3.Dot(ground, w.Normal);
                w.Pressed += rate * h;
                float press = MathF.Min(w.Pressed, w.Travel), damp = 2 * MathF.Sqrt(w.stiffness * w.rest / 9.81f) * w.Damping * (rate > 0 ? .85f : 1.3f);
                float load = w.rest + w.stiffness * press + damp * rate + MathF.Max(0, w.Pressed - w.Travel) * w.stiffness * 7;
                if (w.other is { Grounded: true } o) load += (w.Pressed - o.Pressed) * w.stiffness * AntiRoll * .6f;
                w.Load = MathF.Max(0, load);
                w.Speed = new(Vector3.Dot(ground, w.forward), Vector3.Dot(ground, w.right));
                var grip = Tyre(w, h); if (Drive == Drive.Tracks) grip.Y *= .5f; // tracks shuffle sideways as they turn
                var f = w.Normal * w.Load + w.forward * grip.X + w.right * grip.Y;
                force += f; torque += Vector3.Cross(arm, f);
            }
            else { w.slip = w.side = 0; }
            Driveline(throttle, h);
            foreach (var w in Wheels) BrakeWheel(w, brake, h);
            // Air
            float speed = v.Length(), q = .5f * 1.225f;
            var air = -v * (q * speed * Drag) - up * (q * Speed * Speed * Downforce) + (Boost > 0 ? Node.Forward * (Boost * Power * 1000 / MathF.Max(15, MathF.Abs(Speed))) : default);
            force += air;
            total += force; twist += torque;
            v += (force / Mass + new Vector3(0, -9.81f * body.Gravity, 0)) * h;
            spin += Vector3.Transform(Vector3.Transform(torque, toLocal) / inertia, turn) * h;
        }
        body.Force(total / Steps); body.Torque(twist / Steps);
        foreach (var w in Wheels) if (!w.Grounded) w.Load = 0;
    }
    static Ground Soil(Terrain land, Vector3 at, float wet)
    {
        float path = land.Cover(at.X, at.Z).R;
        return new(Maths.Lerp(.62f, .8f, path) * Maths.Lerp(1, .75f, wet), Maths.Lerp(.07f, .035f, path), 0, 1);
    }

    /// <summary>Force of one tyre, forwards and to the right: a combined slip curve with load sensitivity, wet grip and aquaplaning.</summary>
    static Vector2 Tyre(Wheel w, float h)
    {
        float vx = w.Speed.X, vy = w.Speed.Y, av = MathF.Abs(vx), rim = w.Turning * w.Radius - vx, longWay = .42f * w.Radius, sideWay = w.Radius;
        // Slip builds up over the distance the tyre rolls. Solved implicitly, so it holds still on a slope as well.
        w.slip = Math.Clamp((w.slip + rim * h / longWay) / (1 + av * h / longWay), -1.2f, 3);
        w.side = Math.Clamp((w.side - vy * h / sideWay) / (1 + av * h / sideWay), -1.5f, 1.5f);
        float damp = .02f * Maths.Clamp01(1 - av / 4), peak = MathF.Tan(w.PeakAngle * Maths.Degrees);
        var s = new Vector2((w.slip + damp * rim) / w.PeakSlip, (w.side - damp * vy) / peak);
        float rho = s.Length(), roll = w.Load * w.Ground.Rolling * w.Radius * Math.Clamp(w.Turning, -1, 1);
        var force = Vector2.Zero;
        if (rho > 1e-5f && w.Load > 0)
        {
            float b = 2.07f * rho, curve = MathF.Sin(1.45f * MathF.Atan(b - .2f * (b - MathF.Atan(b))));
            float mu = Maths.Lerp(w.Grip, w.WetGrip, Maths.Clamp01(w.Ground.Water / .0003f)) * w.Ground.Grip * (1 - .09f * MathF.Log2(MathF.Max(w.Load, w.rest * .1f) / MathF.Max(1, w.rest)));
            // Standing water lifts the tread once its pressure reaches that of the tyre
            float flood = Maths.Unlerp(.0007f, .0055f, w.Ground.Water), touching = 1 - MathF.Sqrt(flood) * Maths.Clamp01(320 * w.Speed.LengthSquared() / 200000);
            force = s * (mu * w.Load * touching * curve / rho);
            force.X -= 500 * vx * MathF.Abs(vx) * w.Width * MathF.Max(0, w.Ground.Water - .0007f) * .35f;
        }
        w.Turning += (-force.X * w.Radius - roll) * h / w.inertia;
        return force;
    }
    void BrakeWheel(Wheel w, float pedal, float h)
    {
        float torque = pedal * w.Brake * w.rest * w.Radius * w.Grip * 1.55f;
        if (Help > 0 && w.Grounded && w.Speed.X > 1.5f)
        {
            w.abs = Math.Clamp(w.abs + (w.slip < -w.PeakSlip * 1.05f ? -34 : 16) * h, 1 - .96f * Help, 1);
            torque *= w.abs;
        }
        else w.abs = 1;
        if (w.slip > -.12f) torque += w.helpBrake;
        if (Handbrake && w.Handbrake) torque = MathF.Max(torque, w.rest * w.Radius * w.Grip * 2);
        if (Held) torque = w.rest * w.Radius * 4;
        float d = torque * h / w.inertia;
        w.Turning = MathF.Abs(w.Turning) <= d ? 0 : w.Turning - MathF.Sign(w.Turning) * d;
    }

    float Gearbox(float dt, ref float brake)
    {
        float throttle = Maths.Clamp01(Throttle);
        shiftWait = MathF.Max(0, shiftWait - dt); shifting = MathF.Max(0, shifting - dt);
        if (Drive == Drive.Tracks) { float want = throttle - brake; brake = MathF.Abs(want) < .02f && MathF.Abs(Steer) < .02f ? .5f : 0; return want; }
        if (Held) { Gear = 0; return throttle; }
        if (Gear == 0) Gear = 1;
        // The brake selects reverse once it stands, the throttle selects first again
        if (Gear > 0 && Brake > .3f && Throttle < .1f && MathF.Abs(Speed) < .6f) Shift(-1);
        else if (Gear < 0 && Throttle > .1f && Speed > -1) Shift(1);
        if (Gear < 0) { throttle = Maths.Clamp01(Brake) * (Speed < -9 ? 0 : .6f); brake = Maths.Clamp01(Throttle); return throttle; }
        if (!Automatic || Gears < 2) return throttle;
        float r = Wheels.First(w => w.Driven).Radius;
        float At(int g) => MathF.Abs(Speed) / r * Ratio(g) * 60 / MathF.Tau;
        int to = Gear;
        if (Gear < Gears && At(Gear) > Maths.Lerp(.48f, .965f, throttle * throttle) * MaxRpm) to = Gear + 1;
        else if (Gear > 1 && At(Gear - 1) < Maths.Lerp(.33f, .8f, throttle) * MaxRpm) to = Gear - 1;
        if (to != Gear && shiftWait <= 0 && Shift(to)) shiftWait = .25f;
        return throttle;
    }
    static float Curve(float x) => x < .4f ? Maths.Lerp(.45f, .85f, Maths.Clamp01((x - .05f) / .35f)) : x < .6f ? Maths.Lerp(.85f, 1, (x - .4f) / .2f) : x < .88f ? Maths.Lerp(1, .9f, (x - .6f) / .28f) : Maths.Lerp(.9f, .75f, (x - .88f) / .12f);

    void Driveline(float throttle, float h)
    {
        if (Drive == Drive.Tracks) { Tracks(throttle, h); return; }
        const float ToRpm = 60 / MathF.Tau;
        float rpm = engine * ToRpm, idle = MaxRpm * .13f, limit = Gear == 0 ? MaxRpm * .55f : MaxRpm;
        if (rpm > limit) limiting = true; else if (rpm < limit * .985f) limiting = false;
        float fuel = limiting || Shifting ? 0 : throttle * cut;
        if (rpm < idle) fuel = MathF.Max(fuel, .25f + (idle - rpm) * .002f);
        EngineLoad = Maths.Damp(EngineLoad, fuel, 12, h);
        float friction = peakTorque * (.03f + .11f * rpm / MaxRpm);
        engine = MathF.Max(0, engine + (peakTorque * Curve(rpm / MaxRpm) * fuel - friction * (1 - Maths.Clamp01(fuel))) * h / engineInertia);
        float ratio = Ratio(Gear);
        if (ratio == 0) return;
        float omega = 0, mass = 0; int n = 0;
        foreach (var w in Wheels) if (w.Driven) { omega += w.Turning; mass += w.inertia; ++n; }
        omega /= n;
        float shaft = omega * ratio;
        // The clutch slips until the wheels keep up, then locks. A clamped impulse stays stable at any stiffness.
        float bite = MathF.Max(Maths.Unlerp(.15f, .5f, engine * ToRpm / MaxRpm), Maths.Unlerp(.12f, .2f, shaft * ToRpm / MaxRpm)), cap = peakTorque * 1.7f * bite * h;
        float j = Math.Clamp((engine - shaft) / (1 / engineInertia + ratio * ratio / mass), -cap, cap);
        engine -= j / engineInertia;
        float each = j * ratio * (j > 0 == ratio > 0 ? .92f : 1.08f) / mass, tie = (peakTorque * .09f + MathF.Abs(j * ratio / h) * .28f) * h;
        foreach (var w in Wheels) if (w.Driven)
        {
            w.Turning += each;
            // A limited differential: the wheels of an axle may differ, but not freely
            w.Turning -= Math.Clamp((w.Turning - omega - each) * w.inertia * .5f, -tie, tie) / w.inertia;
        }
    }
    /// <summary>Both sides driven on their own, so it turns by running one faster than the other.</summary>
    void Tracks(float throttle, float h)
    {
        float top = TopSpeed / 3.6f, pushed = 0;
        for (int side = -1; side <= 1; side += 2)
        {
            float mean = 0, load = 0; int n = 0;
            foreach (var w in Wheels) if (MathF.Sign(w.Mount.X) == side) { mean += w.Turning * w.Radius; load += w.rest; ++n; }
            if (n == 0) continue;
            mean /= n;
            float wish = Math.Clamp(throttle + Steer * -side * .55f, -1, 1) * top, most = MathF.Min(load * 1.1f, Power * 500 / MathF.Max(1.5f, MathF.Abs(mean)));
            if (MathF.Abs(Steer) > .02f && MathF.Abs(throttle) < .05f) wish = Steer * -side * MathF.Min(top, 4.5f);
            float push = MathF.Abs(throttle) < .02f && MathF.Abs(Steer) < .02f ? 0 : Math.Clamp((wish - mean) * load, -most, most);
            pushed += MathF.Abs(push) / most;
            foreach (var w in Wheels) if (MathF.Sign(w.Mount.X) == side) w.Turning = mean / w.Radius + push / n * w.Radius * h / w.inertia;
        }
        EngineLoad = Maths.Damp(EngineLoad, pushed / 2, 6, h);
        float rpm = MaxRpm * Maths.Lerp(.2f, .95f, MathF.Max(MathF.Abs(Speed) / top, EngineLoad * .7f));
        engine = Maths.Damp(engine, rpm / 60 * MathF.Tau, 4, h);
    }

    /// <summary>Traction and stability control.</summary>
    void Aids(float dt, float yaw)
    {
        foreach (var w in Wheels) w.helpBrake = 0;
        if (Drive == Drive.Tracks) return;
        float spin = 0, limit = .1f; foreach (var w in Wheels) if (w.Driven) { spin = MathF.Max(spin, w.slip); limit = w.PeakSlip * 1.05f; }
        float over = Gear > 0 ? Math.Clamp((spin - limit) / (1.6f * limit), 0, .8f) * Help : 0;
        cut = Maths.Toward(cut, 1 - over, (over > 1 - cut ? 26 : 6) * dt);
        if (Help <= 0 || Speed < 8 || Handbrake) { wantedYaw = yaw; return; }
        var front = Wheels.FirstOrDefault(w => w.Steers); if (front == null) return;
        float grip = front.Grip * front.Ground.Grip * 8.5f, want = Math.Clamp(Speed * front.SteerAngle / (baseLength + .0022f * Speed * Speed), -grip / Speed, grip / Speed);
        wantedYaw = Maths.Damp(wantedYaw, want, 8, dt);
        float error = yaw - wantedYaw; error = MathF.Sign(error) * MathF.Max(0, MathF.Abs(error) - .18f);
        float correct = Math.Clamp(error * 2.4f + (MathF.Abs(SlideAngle) > .1f ? -SlideAngle * 1.6f : 0), -1, 1) * Help, k = MathF.Abs(correct);
        if (k < .05f) return;
        bool round = MathF.Sign(correct) == MathF.Sign(yaw);
        // Too much: brake the outer front wheel. Pushing wide: the inner rear one.
        foreach (var w in Wheels) if (w.Mount.Z > 0 == round && (w.Mount.X < 0) == correct > 0) w.helpBrake = k * w.rest * w.Radius * (round ? 1.1f : .55f);
        cut = MathF.Min(cut, 1 - (round ? .7f : .3f) * k);
    }

    public override void Frame()
    {
        if (!built) return;
        foreach (var w in Wheels)
        {
            w.angle = (w.angle + w.Turning * Time.Delta) % MathF.Tau; w.shown = Maths.Damp(w.shown, w.Pressed, 30, Time.Delta);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, w.SteerAngle) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, w.angle) * w.restTurn;
            var at = w.Mount + new Vector3(0, MathF.Min(w.shown, w.Travel), 0);
            if (w.View is { Alive: true } v) { v.LocalPosition = at; v.LocalRotation = turn; }
            if (w.part is { } p) { p.Position = p.Rest.Position + at - w.Mount; p.Rotation = turn; }
        }
    }
}

/// <summary>Drives the Vehicle on its node with keyboard or gamepad: WASD or triggers, Space is the handbrake, E and Q change gears.</summary>
[Menu("Gameplay", "gamepad-2"), OwnerOnly]
public sealed class Driver : Component
{
    float steer;
    public override void Tick()
    {
        if (Get<Vehicle>() is not { } v) return;
        var move = Input.Move; var triggers = Input.Triggers();
        v.Throttle = MathF.Max(triggers.Y, Input.LeftStick().Y != 0 && triggers.Y == 0 && Input.UsingPad ? 0 : MathF.Max(0, move.Y)); v.Brake = MathF.Max(triggers.X, Input.UsingPad ? 0 : MathF.Max(0, -move.Y));
        v.Handbrake = Input.Down(Key.Space) || Input.Down(Pad.A);
        // Keys are all or nothing, so the wheel follows them at the pace of a hand and turns less at speed
        float most = v.Drive == Drive.Tracks || Input.UsingPad ? 1 : 1 / (1 + MathF.Pow(MathF.Max(0, v.Speed) / 26, 1.6f)), want = move.X * MathF.Max(.12f, most);
        steer = Maths.Toward(steer, want, (MathF.Abs(want) < MathF.Abs(steer) ? 5.5f : 3.2f) * Time.Delta); v.Steer = steer;
        if (Input.Pressed(Key.E) || Input.Pressed(Pad.RightShoulder)) v.Shift(v.Gear + 1);
        if (Input.Pressed(Key.Q) || Input.Pressed(Pad.LeftShoulder)) v.Shift(Math.Max(1, v.Gear - 1));
    }
}
