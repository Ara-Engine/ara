// Shows a Factory: a node for every building, swarms for belts and the things on them.
using Ara;
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class FactoryView : Component
{
    const int N = Factory.N;
    Factory f = null!;
    sealed class Shown { public Node Node = null!; public MeshView Body = null!; public Node? Part; public Node? Cargo; public MeshView[]? Stages; public float Spin; public float Stuck; }
    readonly Dictionary<int, Shown> shown = [];
    Swarm straight = null!, right = null!, left = null!, splitters = null!, crossings = null!;
    readonly Swarm[] goods = new Swarm[14];
    readonly int[] counts = new int[14];
    readonly Swarm[] lumps = new Swarm[4];
    int layout = -1; float dust;
    /// <summary>Seconds a building has been unable to work, for the signs over it.</summary>
    public float StuckFor(Machine m) => shown.TryGetValue(m.Id, out var s) ? s.Stuck : 0;
    /// <summary>Factory ticks per engine tick, so that items are smoothed over all of them.</summary>
    public int Speed = 1;
    /// <summary>How far the rocket has climbed, set by the launch.</summary>
    public float Lift;

    public static Vector3 Center(int x, int z, int size = 1) => new((x - N / 2 + size * .5f) * 2, 0, (z - N / 2 + size * .5f) * 2);
    public static Vector3 Center(Machine m) => Center(m.X, m.Z, m.Size);

    Swarm Make(string name, Mesh mesh, bool shadows)
    {
        var s = World.Spawn(name).Add<Swarm>(s => { s.Mesh = mesh; s.Shadows = shadows; });
        World.Ready(s); return s;
    }

    /// <summary>Show this factory from now on.</summary>
    public void Use(Factory factory)
    {
        f = factory; layout = -1; Lift = 0;
        foreach (var s in shown.Values) s.Node.Destroy();
        shown.Clear();
        if (straight == null)
        {
            straight = Make("Belts", Models.Straight, false); right = Make("Belts right", Models.CurveRight, false); left = Make("Belts left", Models.CurveLeft, false);
            splitters = Make("Splitters", Models.Splitter, true); crossings = Make("Crossings", Models.Crossing, false);
            for (int i = 1; i < 14; ++i) goods[i] = Make("Items " + (Item)i, Models.Of((Item)i), false);
            for (int i = 1; i < 4; ++i) lumps[i] = Make("Lumps " + (Item)i, Models.Lumps((Item)i), true);
        }
        Sync(); Goods();
    }

    /// <summary>Call after the factory ticked.</summary>
    public void Sync()
    {
        if (layout != f.Layout) Rebuild();
        Goods();
    }

    /// <summary>Which way items come into a belt cell: its own way, or from the side where it bends.</summary>
    int Entry(int c)
    {
        int d = f.Dir[c];
        if (f.At[c] != Kind.Belt || f.FedFromBehind(c)) return d;
        int found = -1, feeders = 0;
        foreach (int side in (ReadOnlySpan<int>)[1, 3])
        {
            int from = (d + side) & 3, x = c % N + Factory.StepX(from), z = c / N + Factory.StepZ(from);
            if (!Factory.Inside(x, z)) continue;
            int n = Factory.Index(x, z), into = (from + 2) & 3;
            if (Factory.IsBelt(f.At[n]) && (f.Dir[n] == into || f.At[n] == Kind.Splitter && f.Dir[n] != from)) { ++feeders; found = into; }
        }
        return feeders == 1 ? found : d;
    }

    void Rebuild()
    {
        layout = f.Layout;
        int a = 0, b = 0, c2 = 0, s = 0, x = 0;
        for (int c = 0; c < Factory.Cell; ++c)
        {
            var k = f.At[c]; if (!Factory.IsBelt(k)) continue;
            var at = Center(c % N, c / N);
            int d = f.Dir[c], e = k == Kind.Belt ? Entry(c) : d;
            var swarm = straight; int i; int yaw = d;
            if (k == Kind.Splitter) { swarm = splitters; i = s++; }
            else if (k == Kind.Crossing) { swarm = crossings; i = x++; }
            else if (e == d) i = a++;
            else { yaw = e; if (d == ((e + 1) & 3)) { swarm = right; i = b++; } else { swarm = left; i = c2++; } }
            if (swarm.Count <= i) swarm.Count = i + 1;
            swarm.Jump(i, Matrix4x4.CreateRotationY(yaw * MathF.PI / 2) * Matrix4x4.CreateTranslation(at));
        }
        straight.Count = a; right.Count = b; left.Count = c2; splitters.Count = s; crossings.Count = x;

        // Lumps of ore wherever nothing is built on it.
        Span<int> lying = stackalloc int[4];
        for (int c = 0; c < Factory.Cell; ++c)
        {
            int ore = (int)f.Ore[c];
            if (ore == 0 || f.At[c] != Kind.None || (c * 7 + c / N * 3) % 5 > 2) continue;
            var swarm = lumps[ore]; int i = lying[ore]++;
            if (swarm.Count <= i) swarm.Count = i + 64;
            float size = .55f + (c * 37 % 17) / 24f;
            swarm.Jump(i, Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationY(c * 2.4f) * Matrix4x4.CreateTranslation(Center(c % N, c / N) + new Vector3((c * 13 % 9 - 4) * .12f, 0, (c * 29 % 9 - 4) * .12f)));
        }
        for (int i = 1; i < 4; ++i) lumps[i].Count = lying[i];

        var alive = new HashSet<int>();
        foreach (var m in f.Machines)
        {
            alive.Add(m.Id);
            if (!shown.TryGetValue(m.Id, out var v)) shown[m.Id] = v = Build(m);
            if (m.Kind == Kind.Assembler && v.Cargo!.Get<MeshView>() is { } icon) icon.Mesh = Models.Of(Rules.Assembling[m.Recipe].Out);
        }
        List<int>? gone = null;
        foreach (var id in shown.Keys) if (!alive.Contains(id)) (gone ??= []).Add(id);
        if (gone != null) foreach (var id in gone) { shown[id].Node.Destroy(); shown.Remove(id); }
    }

    Shown Build(Machine m)
    {
        var v = new Shown { Node = World.Spawn(Rules.Of(m.Kind).Name, Center(m)) };
        v.Body = v.Node.Add<MeshView>(x => x.Mesh = Models.Body(m.Kind));
        if (Models.Part(m.Kind) is { } part)
        {
            var at = m.Kind switch { Kind.Turbine => new Vector3(0, 6.2f, .85f), Kind.Battery => new Vector3(0, .5f, 0), Kind.Assembler => new Vector3(0, .15f, 0), _ => default };
            v.Part = v.Node.Spawn("Part", at);
            v.Part.Add<MeshView>(x => { x.Mesh = part; x.Shadows = m.Kind is Kind.Turbine or Kind.Assembler or Kind.Miner; });
        }
        if (m.Kind == Kind.Assembler)
        {
            v.Cargo = v.Node.Spawn("Product", new(0, 3.15f, 0)); v.Cargo.LocalScale = new(1.9f);
            v.Cargo.Add<MeshView>(x => { x.Mesh = Models.Of(Rules.Assembling[m.Recipe].Out); x.Shadows = false; });
        }
        if (m.Kind == Kind.Pad)
        {
            var rocket = v.Node.Spawn("Rocket", new(0, .3f, 0)); v.Cargo = rocket;
            v.Stages = [.. new[] { Models.RocketBase, Models.RocketMiddle, Models.RocketNose }.Select(mesh => { var n = rocket.Spawn("Stage"); n.Active = false; return n.Add<MeshView>(x => x.Mesh = mesh); })];
        }
        if (m.Kind is Kind.Lander or Kind.Pad) World.Lamp(Center(m) + new Vector3(0, 7, -4), "#ffd9a8", m.Kind == Kind.Pad ? 35 : 90, 22).Node.SetParent(v.Node);
        return v;
    }

    /// <summary>Where an item is: along its cell, round the corner where the belt bends.</summary>
    static Vector3 Place(Vector3 center, int from, int to, float t)
    {
        var a = new Vector3(Factory.StepX(from), 0, Factory.StepZ(from));
        if (from == to) return center + a * (t * 2 - 1);
        var b = new Vector3(Factory.StepX(to), 0, Factory.StepZ(to));
        var corner = center - a + b;
        float angle = Math.Clamp(t, 0, 1) * MathF.PI / 2;
        var p = corner - b * MathF.Cos(angle) + a * MathF.Sin(angle);
        return t < 0 ? p + a * t * 2 : p;
    }

    void Goods()
    {
        Array.Clear(counts);
        for (int c = 0; c < Factory.Cell; ++c)
        {
            int n = f.Count[c]; if (n == 0) continue;
            var center = Center(c % N, c / N); center.Y = .23f;
            for (int i = 0; i < n; ++i)
            {
                int k = c * Factory.Slots + i, item = (int)f.Items[k];
                int from = f.In[k], to = f.Out[k];
                if (((from + 2) & 3) == to) from = to;
                float now = f.Pos[k] / (float)Factory.Unit, before = (f.Pos[k] - f.Moved[k] * Speed) / (float)Factory.Unit;
                var swarm = goods[item]; int slot = counts[item]++;
                if (swarm.Count <= slot) swarm.Count = slot + 32;
                swarm.Move(slot, Matrix4x4.CreateTranslation(Place(center, from, to, before)), Matrix4x4.CreateTranslation(Place(center, from, to, now)));
            }
        }
        for (int i = 1; i < 14; ++i) goods[i].Count = counts[i];
    }

    public override void Frame()
    {
        if (f == null) return;
        float dt = Time.Delta, storm = f.Dust / 1000f, power = f.Satisfaction / 1000f, sun = f.Sun / 1000f;
        foreach (var m in f.Machines)
        {
            if (!shown.TryGetValue(m.Id, out var v)) continue;
            bool stuck = m.Status is Status.NoInput or Status.NoOre or Status.NoBelt or Status.NoPower;
            v.Stuck = stuck ? v.Stuck + dt : MathF.Max(0, v.Stuck - dt * 4);
            bool working = m.Status is Status.Working or Status.NoPower && m.Busy;
            switch (m.Kind)
            {
                case Kind.Miner:
                    if (working) v.Spin += dt * 420 * power;
                    if (working && (Time.Frame + m.Id * 13) % 90 == 0 && Vector3.DistanceSquared(Camera.Main?.Node.Position ?? default, v.Node.Position) < 70 * 70)
                        Fx.Dust(v.Node.Position, .5f);
                    v.Part!.LocalRotation = Maths.Yaw(v.Spin);
                    v.Part.LocalPosition = new(0, working ? .12f * MathF.Sin(v.Spin * .05f) : .25f, 0);
                    break;
                case Kind.Smelter:
                    v.Part!.Get<MeshView>()!.Glow = new Color(1, 1, 1) is var w && m.Crafting && working ? w : new Color(.04f, .04f, .04f);
                    if (working && Rng.Game != null && (Time.Frame + m.Id * 7) % 50 == 0 && Vector3.DistanceSquared(Camera.Main?.Node.Position ?? default, v.Node.Position) < 90 * 90)
                        Fx.Smoke(v.Node.Position + new Vector3(.8f, 4.2f, -.8f), .5f);
                    break;
                case Kind.Assembler:
                    if (working) v.Spin += dt * 150 * power;
                    v.Part!.LocalRotation = Maths.Yaw(v.Spin);
                    v.Cargo!.LocalRotation = Maths.Yaw(-v.Spin * .4f);
                    break;
                case Kind.Turbine:
                    v.Spin = (v.Spin + dt * (70 + 520 * storm)) % 360;
                    v.Part!.LocalRotation = Maths.Angles(new Vector3(0, 0, v.Spin + m.Id * 41));
                    break;
                case Kind.Battery:
                    float fill = f.CountOf(Kind.Battery) is var n and > 0 ? f.Battery / (float)(n * Factory.BatteryCap) : 0;
                    v.Part!.LocalScale = new(1, MathF.Max(.05f, fill * 2.2f), 1);
                    break;
                case Kind.Solar:
                    v.Body.Tint = Color.Mix(Color.White, new Color(.85f, .5f, .32f), storm);
                    break;
                case Kind.Pad:
                    float share = f.PadTotal / (float)f.PadNeed;
                    for (int i = 0; i < 3; ++i) v.Stages![i].Node.Active = share >= (i == 0 ? .25f : i == 1 ? .6f : 1);
                    v.Cargo!.LocalPosition = new(0, .3f + Lift, 0);
                    break;
            }
        }
    }
}
