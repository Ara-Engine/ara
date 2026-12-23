using System.Runtime.CompilerServices;
namespace Ara;

/// <summary>
/// Drives the Vehicle on its node along a Spline by itself: rivals, traffic, convoys, police. It brakes for bends as late as its tyres allow,
/// keeps its distance and passes slower cars, with the same physics as the player.
/// </summary>
[Menu("Gameplay", "route")]
public sealed class Pilot : Component
{
    [Hide] public Spline? Route { get; set; }
    /// <summary>Metres of road it may use.</summary>
    public float Width { get; set; } = 8;
    /// <summary>Takes the fastest line across the whole road. Off keeps to Lane, like traffic.</summary>
    public bool Race { get; set; } = true;
    /// <summary>Metres to the right of the middle, when it does not race.</summary>
    public float Lane { get; set; }
    /// <summary>Share of the grip it dares to use: .5 a careful parent, .9 a racer, 1 perfect.</summary>
    [Range(.2f, 1.1f)] public float Skill { get; set; } = .88f;
    /// <summary>Never faster than this in km/h. 0 is no limit.</summary>
    public float Limit { get; set; }
    /// <summary>Off lets the car roll to a stop, on a starting grid or after the finish.</summary>
    [Hide] public bool Go { get; set; } = true;
    /// <summary>Metres along the route, metres to the right of its middle, and metres driven in all.</summary>
    [Hide] public float Along { get; private set; }
    [Hide] public float Aside { get; private set; }
    [Hide] public float Travelled { get; private set; }
    /// <summary>Seconds it has been unable to move. Put it back on the road when this gets long.</summary>
    [Hide] public float Stuck { get; private set; }
    float offset, steer, backing; bool placed; Plan? plan;

    /// <summary>The fastest way around a route: how far beside the middle to be, and how tight the bend is there.</summary>
    internal sealed class Plan
    {
        public readonly float Step; readonly float[] aside, bend; readonly float length; readonly bool closed;
        static readonly ConditionalWeakTable<Spline, Dictionary<(int, bool), Plan>> known = [];
        public static Plan Of(Spline s, float width, bool race) { var all = known.GetOrCreateValue(s); var key = ((int)(width * 10) ^ (int)s.Length << 8, race); return all.TryGetValue(key, out var p) ? p : all[key] = new(s, width, race); }
        float Read(float[] a, float s)
        {
            s /= Step; int n = a.Length; if (!closed) s = Math.Clamp(s, 0, n - 1.001f);
            int i = (int)MathF.Floor(s); float t = s - i; i = (i % n + n) % n; return a[i] + (a[(i + 1) % n] - a[i]) * t;
        }
        public float Aside(float s) => Read(aside, s);
        public float Bend(float s) => Read(bend, s);
        Plan(Spline spline, float width, bool race)
        {
            closed = spline.Closed; length = spline.Length; int n = Math.Max(8, (int)(length / 3)); Step = length / (closed ? n : n - 1);
            var mid = new Vector2[n]; var side = new Vector2[n]; aside = new float[n]; bend = new float[n]; float room = MathF.Max(0, width / 2 - 1.3f);
            for (int i = 0; i < n; ++i) { var p = spline.At(i * Step); var d = spline.Direction(i * Step); mid[i] = new(p.X, p.Z); side[i] = new Vector2(d.Z, -d.X); }
            int At(int i) => closed ? (i % n + n) % n : Math.Clamp(i, 0, n - 1);
            Vector2 P(int i) { i = At(i); return mid[i] + side[i] * aside[i]; }
            static float K(Vector2 a, Vector2 b, Vector2 c) { var u = b - a; var v = c - b; float d = u.Length() * v.Length() * (c - a).Length(); return d < 1e-6f ? 0 : 2 * (u.X * v.Y - u.Y * v.X) / d; }
            // Move each point sideways until its curvature is the mean of its neighbours', coarse to fine (Remi Coulom's K1999).
            if (race) for (int step = 32; step >= 1; step /= 2)
            {
                for (int round = 0; round < 30 * (int)MathF.Sqrt(step) + 30; ++round)
                    for (int i = 0; i < n; i += step)
                    {
                        Vector2 a = P(i - step), c = P(i), b = P(i + step), chord = b - a, dir = side[i]; float before = K(P(i - 2 * step), a, c), after = K(c, b, P(i + 2 * step)), la = (c - a).Length(), lb = (b - c).Length();
                        float want = (lb * before + la * after) / MathF.Max(1e-5f, la + lb), cross = dir.X * chord.Y - dir.Y * chord.X; if (MathF.Abs(cross) < 1e-4f) continue;
                        float at = ((a.X - mid[i].X) * chord.Y - (a.Y - mid[i].Y) * chord.X) / cross, slope = (K(a, mid[i] + dir * (at + .05f), b) - K(a, mid[i] + dir * at, b)) / .05f;
                        if (MathF.Abs(slope) > 1e-9f) at += want / slope;
                        aside[i] = Math.Clamp(aside[i] + (at - aside[i]) * .8f, -room, room);
                    }
                for (int i = 0; i < n; i += step) for (int k = 1; k < step && i + k < n; ++k) aside[i + k] = Maths.Lerp(aside[i], aside[At(i + step)], k / (float)step);
            }
            void Soften(float[] a, int times) { for (int t = 0; t < times; ++t) { var old = (float[])a.Clone(); for (int i = 0; i < n; ++i) a[i] = (old[At(i - 1)] + 2 * old[i] + old[At(i + 1)]) / 4; } }
            Soften(aside, 4); for (int i = 0; i < n; ++i) bend[i] = K(P(i - 2), P(i), P(i + 2)); Soften(bend, 3);
        }
    }

    /// <summary>Set the car down on its route, standing still.</summary>
    public void Place(float along, float aside = 0)
    {
        if (Route == null || Node.Get<Vehicle>() is not { } v) return;
        var (at, turn) = Route.Pose(along, aside); if (Terrain.Main is { } land && Get<Pilot>() != null) at.Y = MathF.Max(at.Y, land.Height(at.X, at.Z));
        v.Place(at + Vector3.UnitY * .08f, turn); Along = along; Aside = aside; Stuck = 0; steer = 0; placed = true; offset = aside - (plan ??= Plan.Of(Route, Width, Race)).Aside(along);
    }
    public override void Tick()
    {
        if (Route == null || Node.Get<Vehicle>() is not { } v || v.Wheels.Count == 0) return;
        plan ??= Plan.Of(Route, Width, Race); float last = Along, speed = MathF.Max(0, v.Speed), dt = Time.Delta;
        Along = placed ? Route.Nearest(Position, Along, 30) : Route.Nearest(Position); float moved = Along - last;
        if (Route.Closed) moved -= MathF.Round(moved / Route.Length) * Route.Length; if (placed) Travelled += moved; placed = true;
        var (middle, turn) = Route.Pose(Along); Aside = Vector3.Dot(Position - middle, Vector3.Transform(Vector3.UnitX, turn));
        if (!Go) { v.Throttle = v.Held ? .5f : 0; v.Brake = v.Held ? 0 : .4f; v.Steer = 0; return; }

        float wet = Maths.Clamp01(World.Weather.Wetness * 1.2f), grip = 0; foreach (var w in v.Wheels) grip += Maths.Lerp(w.Grip, w.WetGrip, wet) / v.Wheels.Count;
        float most = Traffic(v, speed, dt), room = MathF.Max(0, Width / 2 - 1.1f);
        float Want(float s) => Math.Clamp((Race ? plan.Aside(s) : Lane) + offset, -room, room);
        // How fast it may go now, so that it can slow down in time for every bend it can see.
        float hold = grip * 9.81f * Skill * (Maths.Lerp(.94f, .87f, wet) - MathF.Min(.14f, MathF.Abs(offset) * .04f)), slow = hold * .68f, see = speed * speed / (2 * slow) + 24; if (Limit > 0) most = MathF.Min(most, Limit / 3.6f);
        for (float s = 0; s < see; s += plan.Step * 1.5f)
        {
            float k = MathF.Abs(plan.Bend(Along + s + 2)), lift = v.Downforce * .6f * 1.2f / v.Mass; // wings press it down, so fast bends take more speed
            float corner = k < 1e-4f ? 999 : MathF.Sqrt(hold / MathF.Max(1e-4f, k - lift * grip * Skill)); most = MathF.Min(most, MathF.Sqrt(corner * corner + 2 * slow * MathF.Max(0, s - speed * .12f)));
        }
        // Aim at a point ahead on the line, and turn the wheels onto the arc that leads through it.
        float ahead = 4.5f + speed * .38f; var (target, facing) = Route.Pose(Along + ahead, Want(Along + ahead)); var to = Node.ToLocal(target); to.Y = 0;
        float curve = 2 * to.X / MathF.Max(1, to.LengthSquared()), arc = MathF.Atan(curve * (v.Wheels[0].Mount.Z - v.Wheels[^1].Mount.Z)) / Maths.Degrees + curve * speed * speed * .11f;
        float slip = MathF.Abs(v.SlideAngle) - Maths.Lerp(.11f, .05f, wet); if (slip > 0) arc += MathF.CopySign(slip, v.SlideAngle) / Maths.Degrees * .7f; // a few degrees are normal in a fast bend, fewer when it is wet
        steer = Maths.Toward(steer, Math.Clamp(arc / v.SteerLock, -1, 1), dt * 4.5f); v.Steer = steer;
        float error = most - speed; v.Brake = error < -.6f ? Maths.Clamp01(-error * .3f) : 0;
        v.Throttle = v.Brake > 0 ? 0 : Maths.Clamp01(error * .45f + .22f) * Maths.Lerp(1, .5f, Maths.Smooth(.3f, 1, MathF.Abs(steer) * speed / 14)); v.Handbrake = false;
        Stuck = speed < 1.5f && error > 3 ? Stuck + dt : MathF.Max(0, Stuck - dt * (backing > 0 ? 0 : 3));
        // Nose against something: back out with the wheels turned the other way, and try again.
        if (backing <= 0 && Stuck > .9f && Stuck % 3 < 1.2f) backing = 1.6f;
        if (backing > 0) { backing -= dt; (v.Throttle, v.Brake, v.Steer) = (0, 1, -MathF.Sign(steer) * .8f); steer = 0; }
    }
    /// <summary>Chooses a side to pass on, and how fast it may go behind something it cannot pass.</summary>
    float Traffic(Vehicle me, float speed, float dt)
    {
        float most = 200, wish = 0, line = Race ? plan!.Aside(Along) : Lane, edge = Width / 2 - 1.1f;
        foreach (var o in World.All<Vehicle>())
        {
            if (o == me) continue;
            var there = Node.ToLocal(o.Position); if (there.Z is < -6 or > 90 || MathF.Abs(there.X) > Width + 4 || MathF.Abs(there.Y) > 5) continue;
            float gap = there.Z, side = there.X, closing = speed - Vector3.Dot(o.Body.Velocity, Node.Forward), need = 2.7f;
            if (gap < 5.6f) // alongside, leave room. Who has run out of road there gives in and drops back
            {
                if (gap > -4.6f && MathF.Abs(side) < need) wish -= MathF.Sign(side) * (need - MathF.Abs(side)) * 1.4f;
                if (gap > -2 && MathF.Abs(Aside) > edge - .2f && side * Aside < 0 && MathF.Abs(side) < Width) most = MathF.Min(most, speed - closing - 3);
                continue;
            }
            if (gap > 12 + MathF.Max(0, closing) * 2.4f || MathF.Abs(side) > 2.5f && MathF.Abs(Aside + side - line - offset) > 2.5f) continue;
            float at = Aside + side, left = at - need, right = at + need, pass = left < -edge ? right : right > edge ? left : MathF.Abs(left - Aside) < MathF.Abs(right - Aside) ? left : right;
            if (Race || closing > 3) wish += pass - line;
            if (MathF.Abs(side) < 2.1f) most = MathF.Min(most, MathF.Max(0, speed - closing) + MathF.Max(0, gap - 6.5f) * .55f);
        }
        offset = Maths.Toward(offset, Math.Clamp(wish, -Width, Width), dt * (MathF.Abs(wish) > .1f ? 3.4f : 1.3f));
        return most;
    }
}

/// <summary>What wheels do to the world: smoke from sliding tyres, spray from a wet road, dust from soil, and skid marks. Put it next to a Vehicle.</summary>
[Menu("Effects", "wind")]
public sealed class WheelFx : Component
{
    [Range(0, 3)] public float Smoke { get; set; } = 1;
    [Range(0, 3)] public float Spray { get; set; } = 1;
    [Range(0, 3)] public float Dust { get; set; } = 1;
    public bool Marks { get; set; } = true;
    float[] owed = [];
    static Particles Puffs(string name, Action<Particles> more) => Fx.Shared(name, p => { Fx.Gas(p, "smoke", Color.White); p.Max = 3000; p.Drag = .95f; p.Random = .5f; more(p); });
    /// <summary>Torn-up water is a thin haze: many soft, almost clear puffs instead of clouds with a surface.</summary>
    static Particles Mist => Fx.Shared("spray", p =>
    {
        p.Material = new Material(Color.White) { Map = Fx.Wisp, Blend = Blend.Alpha, Roughness = 1, Reflectance = 0 }; p.Look = ParticleLook.Lit; p.Max = 6000; p.Drag = .94f; p.Random = .5f;
        p.Life = .95f; p.LifeRandom = .5f; p.Size = .5f; p.Grow = 3.6f; p.Spread = .9f; p.Velocity = new(0, 0, 4); p.Spin = .4f; p.FadeIn = .16f; p.FadeOut = .1f;
    });
    static Particles Burn => Puffs("tyresmoke", p => { p.Life = 2.2f; p.LifeRandom = .4f; p.Size = .45f; p.Grow = 4.2f; p.Spread = .4f; p.Velocity = new(0, .5f, 1); p.FadeIn = .05f; p.FadeOut = .15f; });
    static Particles Soil => Puffs("soil", p => { p.Life = 1.9f; p.LifeRandom = .4f; p.Size = .5f; p.Grow = 4; p.Spread = .7f; p.Velocity = new(0, .7f, 2); p.FadeIn = .04f; p.FadeOut = .15f; });
    static Particles Drops => Fx.Shared("drops", p =>
    {
        p.Material = new Material(new Color(.8f, .85f, .9f, .5f)) { Map = Fx.Dot, Blend = Blend.Alpha }; p.Look = ParticleLook.Lit; p.Max = 4000; p.Life = .5f; p.LifeRandom = .5f; p.Size = .02f; p.Random = .8f; p.Spread = 1.6f; p.Velocity = new(0, 1.4f, 4);
        p.Gravity = Vector3.UnitY * -9.8f; p.Streak = .06f; p.Turn = 0; p.FadeIn = 0; p.FadeOut = .6f;
    });
    public override void Frame()
    {
        if (Get<Vehicle>() is not { } v || Camera.Main is not { } eye) return;
        float far = Vector3.Distance(eye.Position, Position); if (far > 260) return;
        if (owed.Length != v.Wheels.Count * 4) owed = new float[v.Wheels.Count * 4];
        for (int i = 0; i < v.Wheels.Count; ++i)
        {
            var w = v.Wheels[i]; if (!w.Grounded) { continue; }
            var g = w.Ground; float speed = v.Body.Velocity.Length(), slide = w.Sliding, water = Maths.Clamp01(g.Water / .0015f); bool soil = g.Rolling > .03f; var back = -v.Node.Forward; int k = i * 4;
            var at = w.Point + Vector3.UnitY * .14f + back * w.Radius * .7f;
            // Each effect owes a number of puffs per second, more with speed, fewer far away.
            void Puff(int slot, Particles p, float rate, Color c, float size, Vector3 toward)
            {
                float many = far > 60 ? 60 / far : 1; owed[k + slot] += rate * many * Time.Delta; int n = Math.Min(6, (int)owed[k + slot]); if (n <= 0) return;
                owed[k + slot] -= (int)owed[k + slot];
                // A fast wheel is metres further on in every frame. Leave the puffs all along the way, not in heaps.
                var step = v.Body.Velocity * Time.Delta; for (int j = 0; j < n; ++j) p.Burst(1, at - step * ((j + .5f) / n), toward, c, size * MathF.Sqrt(1 / many));
            }
            var trail = (back * .75f + Vector3.UnitY * .35f).Unit();
            if (water > .05f && speed > 6 && Spray > 0)
            {
                float hard = Maths.Clamp01((speed - 6) / 55) * water; bool rear = !w.Steers;
                Puff(0, Mist, (rear ? 110 : 40) * (.25f + hard) * Spray, new Color(.66f, .69f, .72f, (.022f + .045f * hard) * (rear ? 1 : .6f)), .8f + 1.6f * hard, trail);
                if (far < 40) Puff(1, Drops, 90 * hard * Spray, Color.White, 1 + hard, trail);
            }
            else if (!soil && water < .05f && slide > .25f && speed + MathF.Abs(w.Turning * w.Radius) > 5 && Smoke > 0)
                Puff(2, Burn, 30 * slide * Smoke, new Color(.8f, .8f, .82f, .5f * slide), .6f + slide, trail);
            if (soil && speed > 3 && Dust > 0 && World.Weather.Wetness < .6f)
                Puff(3, Soil, 16 * Maths.Clamp01(speed / 25 + slide) * Dust, new Color(.55f, .47f, .37f, .34f), .7f + speed / 60, trail);
            if (Marks && far < 120 && !soil && water < .4f && slide > .2f) Skids.Add(this, i, w.Point + w.Normal * .012f, w.Normal, w.Width * .42f, Maths.Clamp01(slide * .8f)); else Skids.Lift(this, i);
        }
    }

    /// <summary>Black lines on the road, all in one mesh. The oldest disappear.</summary>
    static class Skids
    {
        const int Most = 1600;
        struct Mark { public Vector3 a, b, c, d, n; public float from, to; }
        static readonly Mark[] marks = new Mark[Most]; static int next; static Node? node; static Mesh? mesh; static double sent; static bool dirty;
        static readonly Dictionary<(WheelFx, int), (Vector3 at, Vector3 left, Vector3 right, float dark)> open = [];
        public static void Lift(WheelFx who, int wheel) => open.Remove((who, wheel));
        public static void Add(WheelFx who, int wheel, Vector3 at, Vector3 normal, float half, float dark)
        {
            if (node is not { Alive: true }) { Array.Clear(marks); open.Clear(); mesh = null; node = World.Spawn("Skid marks"); node.Helper = true; }
            var key = (who, wheel);
            if (open.TryGetValue(key, out var last))
            {
                var way = at - last.at; float step = way.Length(); if (step < .28f) return; if (step > 6) { open.Remove(key); return; }
                var side = Vector3.Cross(normal, way / step).Unit(Vector3.UnitX) * half; var left = at - side; var right = at + side;
                marks[next++ % Most] = new() { a = last.left == default ? last.at - side : last.left, b = last.right == default ? last.at + side : last.right, c = left, d = right, n = normal, from = last.dark, to = dark };
                open[key] = (at, left, right, dark); dirty = true;
            }
            else open[key] = (at, default, default, 0);
            if (!dirty || Time.Now - sent < .05 && sent <= Time.Now) return;
            sent = Time.Now; dirty = false;
            var m = new MeshBuilder { Dynamic = true, Detail = false }; m.Part(Look);
            for (int i = 0; i < Math.Min(next, Most); ++i)
            {
                ref var k = ref marks[i]; m.Tint = new Color(1, 1, 1, k.from); int v = m.Vertex(k.a, k.n, new(0, 0)); m.Vertex(k.b, k.n, new(1, 0)); m.Tint = new Color(1, 1, 1, k.to); m.Vertex(k.c, k.n, new(0, 1)); m.Vertex(k.d, k.n, new(1, 1));
                m.Triangle(v, v + 1, v + 2).Triangle(v + 1, v + 3, v + 2).Triangle(v, v + 2, v + 1).Triangle(v + 1, v + 2, v + 3);
            }
            if (mesh == null) { mesh = m.Create(); node.Add<MeshView>(x => { x.Mesh = mesh; x.Shadows = false; }); } else m.Replace(mesh);
        }
        static Material Look => field ??= new Material(new Color(.012f, .012f, .013f, .7f), .75f) { Blend = Blend.Alpha, VertexColors = true, NoShadow = true };
    }
}

/// <summary>The sound of a Vehicle: engine, tyres, wind, spray and gear changes. The recordings that come with the engine are used unless you give others.</summary>
[Menu("Effects", "volume-2")]
public sealed class EngineSound : Component
{
    /// <summary>Loops under load and off the throttle, with the revolutions each was recorded at, lowest first.</summary>
    [Hide] public (Sound sound, float rpm)[] On { get; set; } = []; [Hide] public (Sound sound, float rpm)[] Off { get; set; } = [];
    /// <summary>Pitch of the whole engine: .6 a truck, 1 a sports car, 1.3 a bike.</summary>
    [Range(.3f, 2)] public float Pitch { get; set; } = 1;
    [Range(0, 2)] public float Gain { get; set; } = 1;
    /// <summary>Heard the same everywhere, for the car the player sits in.</summary>
    public bool Player { get; set; }
    [Hide] public bool Wastegate { get; set; } = true;
    SoundSource[] on = [], off = []; SoundSource? road, slide, spray, gravel, wind; float load, lastThrottle; int gear;
    static Sound Engine(string name) => Sound.Load($"engine/sounds/{name}.ogg")!;
    static (Sound, float)[] Set(string kind, params int[] rpm) => [.. rpm.Select(r => (Engine($"engine_{kind}_{r}"), (float)r))];
    SoundSource Loop(Sound s) => Node.Add<SoundSource>(x => { x.Sound = s; x.Loop = true; x.Gain = 0; x.Bus = Bus.Engine; x.Spatial = !Player; x.Near = 5; x.Range = 260; });
    public override void Start()
    {
        if (On.Length == 0) On = Set("on", 1000, 2000, 3200, 4600, 6200, 8000); if (Off.Length == 0) Off = Set("off", 1000, 2500, 4500, 7000);
        on = [.. On.Select(x => Loop(x.sound))]; off = [.. Off.Select(x => Loop(x.sound))]; road = Loop(Engine("road")); slide = Loop(Engine("slide")); spray = Loop(Engine("spray")); gravel = Loop(Engine("gravel")); if (Player) wind = Loop(Engine("wind"));
    }
    public override void Stop() { foreach (var s in (SoundSource?[])[.. on, .. off, road, slide, spray, gravel, wind]) if (s is { Alive: true }) s.Remove(); }
    public override void Frame()
    {
        if (Get<Vehicle>() is not { } v || on.Length == 0) return;
        float dt = Time.Delta, rpm = v.Rpm * 8000 / v.MaxRpm; load = Maths.Toward(load, v.Shifting ? 0 : v.Throttle, dt * 9); float volume = Gain * (Player ? .55f : .7f);
        Mix(on, On, rpm, volume * MathF.Sqrt(load)); Mix(off, Off, rpm, volume * MathF.Sqrt(1 - load) * .8f);
        float speed = MathF.Abs(v.Speed), wet = 0, slip = 0, dirt = 0, firm = 0; int n = Math.Max(1, v.Wheels.Count);
        foreach (var w in v.Wheels) if (w.Grounded) { if (w.Ground.Rolling > .03f) dirt += 1f / n; else { firm += 1f / n; wet += Maths.Clamp01(w.Ground.Water / .002f) / n; slip = MathF.Max(slip, w.Sliding); } }
        float f = Maths.Clamp01(speed / 70);
        void Give(SoundSource? s, float gain, float pitch) { if (s != null) (s.Gain, s.Pitch) = (gain * Gain, pitch); }
        Give(spray, wet * MathF.Pow(f, 1.2f) * .6f, .7f + f * .5f); Give(road, firm * f * .5f, .6f + f * .8f); Give(slide, slip * Maths.Clamp01(speed / 12) * .55f, .8f + f * .5f); Give(gravel, dirt * Maths.Clamp01(speed / 18) * .7f, .7f + f * .6f); Give(wind, f * f * .6f, .7f + f * .7f);
        if (v.Gear != gear) { if (gear > 0 && v.Gear > 0) Once("shift", .4f); gear = v.Gear; }
        if (Wastegate && lastThrottle > .7f && v.Throttle < .3f && rpm > 3500) Once("wastegate", .25f);
        lastThrottle = Maths.Toward(lastThrottle, v.Throttle, dt * 6);
    }
    void Once(string name, float gain) { if (Player) Engine(name).Play(gain * Gain, Pitch, Bus.Engine); else Engine(name).Play(Position, gain * Gain, Pitch, 90, Bus.Engine); }
    /// <summary>Crossfades between the two loops around the current revolutions, each pitched to match them.</summary>
    void Mix(SoundSource[] a, (Sound sound, float rpm)[] l, float rpm, float volume)
    {
        for (int i = 0; i < a.Length; ++i)
        {
            float up = i == 0 ? 1 : Maths.Clamp01((rpm - l[i - 1].rpm) / (l[i].rpm - l[i - 1].rpm)), down = i == a.Length - 1 ? 1 : Maths.Clamp01((l[i + 1].rpm - rpm) / (l[i + 1].rpm - l[i].rpm));
            a[i].Gain = volume * MathF.Sqrt(MathF.Min(up, down)); a[i].Pitch = Math.Clamp(rpm / l[i].rpm, .3f, 2.2f) * Pitch;
        }
    }
}
