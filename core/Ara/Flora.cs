namespace Ara;

/// <summary>Trees, bushes and grass grown from a seed. Every mesh has a name, so scene files can store it.</summary>
public static class Flora
{
    // ---- meshes
    /// <summary>A leafy tree with a real branch structure.</summary>
    public static Mesh Oak(int seed = 1, float height = 9) => Mesh.Named(FormattableString.Invariant($"oak {seed} {height}"))!;
    public static Mesh Birch(int seed = 1, float height = 11) => Mesh.Named(FormattableString.Invariant($"birch {seed} {height}"))!;
    public static Mesh Pine(int seed = 1, float height = 14) => Mesh.Named(FormattableString.Invariant($"pine {seed} {height}"))!;
    public static Mesh Palm(int seed = 1, float height = 8) => Mesh.Named(FormattableString.Invariant($"palm {seed} {height}"))!;
    /// <summary>Bare trunk and branches.</summary>
    public static Mesh Dead(int seed = 1, float height = 7) => Mesh.Named(FormattableString.Invariant($"dead {seed} {height}"))!;
    public static Mesh Bush(int seed = 1, float height = 1.2f) => Mesh.Named(FormattableString.Invariant($"bush {seed} {height}"))!;
    public static Mesh Fern(int seed = 1, float height = .6f) => Mesh.Named(FormattableString.Invariant($"fern {seed} {height}"))!;
    /// <summary>A square of grass blades, 2 metres wide. blades per square metre.</summary>
    public static Mesh Grass(int seed = 1, float height = .32f, int blades = 130) => Mesh.Named(FormattableString.Invariant($"grass {seed} {height} {blades}"))!;
    public static Mesh Flowers(int seed = 1, float height = .35f, int count = 5) => Mesh.Named(FormattableString.Invariant($"flowers {seed} {height} {count}"))!;

    internal static Mesh? Make(string kind, int seed, float a, float b) => kind switch
    {
        "oak" => Tree(seed, a, broad, OakLeaves, OakBark), "birch" => Tree(seed, a, slender, BirchLeaves, BirchBark), "dead" => Tree(seed, a, bare, null, OakBark),
        "pine" => Conifer(seed, a), "palm" => PalmTree(seed, a), "bush" => Shrub(seed, a), "fern" => FernPlant(seed, a), "grass" => Blades(seed, a, (int)b), "flowers" => Blossoms(seed, a, (int)b), _ => null
    };

    // ---- materials. Change their colours to change a whole landscape.
    // The photos were taken in warm light. The tints bring them to what foliage has on a colour chart: two thirds as much red as green, and a third as much blue
    static Material Leafy(Texture map, Texture normal, Color tint, float glow) => new(tint, .62f) { Map = map, NormalMap = normal, Cutout = .42f, TwoSided = true, Surface = "Foliage", Scatter = new(.47f, .62f, .2f), ScatterAmount = glow, Reflectance = .0015f };
    public static Material OakLeaves => field ??= Leaf("oak", new(.93f, .98f, 1.12f));
    public static Material BirchLeaves => field ??= Leaf("birch", new(.93f, .95f, 1.13f));
    public static Material BushLeaves => field ??= Leaf("bush", new(.92f, .95f, 1.14f));
    public static Material PineNeedles => field ??= Leaf("pine", new(1.05f, 1.03f, .85f));
    public static Material PalmLeaves => field ??= Palmate(new(.52f, .66f, .3f));
    public static Material FernLeaves => field ??= Leaf("fern");
    public static Material GrassBlades => field ??= Blades(new(.42f, .46f, .25f));
    /// <summary>Grass of another colour, for Crop.Material: dry steppe, moor, alien red.</summary>
    public static Material Blades(Color color) => new(color, .7f) { TwoSided = true, VertexColors = true, Surface = "Foliage", Scatter = new(.44f, .5f, .2f), ScatterAmount = .38f, Reflectance = .012f, [0] = new(0, 0, 0, 1) };
    public static Material Petals => field ??= new(Color.White, .6f) { TwoSided = true, VertexColors = true, Surface = "Foliage", ScatterAmount = .3f };
    public static Material OakBark => field ??= new(Color.White, .95f) { Surface = "Bark" };
    public static Material BirchBark => field ??= new Material(new Color(.82f, .8f, .75f), .8f) { Surface = "Bark" }.With(0, new Vector4(1, 0, 0, 0));
    public static Material PineBark => field ??= new Material(Color.White, .95f) { Surface = "Bark" }.With(0, Scan.Pine);
    static Material Palmate(Color tint) { var (map, normal) = PaintPalm(); return Leafy(map, normal, tint, .7f); }
    static Material Leaf(string kind, Color? tint = null) { var (map, normal) = Scan.Twig(kind); return Leafy(map, normal, tint ?? Color.White, .7f); }

    // ---- trees
    /// <summary>How a kind of tree grows, in shares of its height. Crowns are made of leafy masses at the ends of the limbs, with air between them: that, more than the leaves, is what makes a tree look like one.</summary>
    /// <param name="Clear">Where the crown begins.</param><param name="Wide">How far it reaches out.</param><param name="Widest">Where, from its foot to its top.</param><param name="Lead">Up to where the trunk goes on as one.</param>
    /// <param name="Rise">How steeply limbs leave: metres up for a metre out.</param><param name="Mass">The size of a leafy mass.</param><param name="Masses">How many there are.</param><param name="Droop">1 lets the twigs hang, 0 lets them stand.</param><param name="Leaf">Metres from the middle of a twig to its side.</param><param name="Stout">How thick the wood is.</param>
    readonly record struct Habit(float Clear, float Wide, float Widest, float Lead, float Rise, float Mass, int Masses, float Droop, float Leaf, float Stout);
    static readonly Habit broad = new(.2f, .43f, .42f, .6f, .5f, .125f, 34, .2f, .4f, 1), slender = new(.2f, .23f, .38f, .93f, 1.05f, .082f, 38, .75f, .34f, .5f), bare = new(.24f, .36f, .5f, .7f, .6f, .1f, 26, 0, 0, .85f);

    static Mesh Tree(int seed, float height, Habit habit, Material? leaves, Material bark)
    {
        var rng = new Rng((ulong)seed * 977 + 5); float lobes = rng.Range(0, 60f), scale = MathF.Sqrt(height / 9);
        // The trunk, and every limb after it, as points that know where they come from and how much they carry
        var points = new List<(Vector3 at, int from)>(); var weight = new List<float>(); int Point(Vector3 at, int from) { points.Add((at, from)); weight.Add(0); return points.Count - 1; }
        const int steps = 12; float turn = rng.Range(0, 6.28f), bend = height * habit.Wide * .14f; Vector3 Trunk(float t) => new(MathF.Sin(turn + t * 4.1f) * bend * t, t * height * habit.Lead, MathF.Cos(turn * 1.7f + t * 3.3f) * bend * t);
        for (int i = 0; i <= steps; ++i) Point(i == 0 ? new(0, -.3f, 0) : Trunk(i / (float)steps), i - 1);
        // Where the leaves are: all over the outside of the crown, which is no perfect shape, and a few inside
        var masses = new List<(Vector3 at, float size)>();
        for (int i = 0; i < habit.Masses; ++i)
        {
            float u = (i + rng.Value * .8f) / habit.Masses, around = i * 2.4f + rng.Range(-.35f, .35f), side = u < habit.Widest ? (habit.Widest - u) / habit.Widest * .9f : (u - habit.Widest) / (1 - habit.Widest);
            float size = height * habit.Mass * rng.Range(.78f, 1.25f) * Maths.Lerp(1.05f, .8f, u), reach = height * habit.Wide * MathF.Sqrt(MathF.Max(0, 1 - side * side)) * (1 + .5f * (Noise.At(MathF.Cos(around) * 1.3f + lobes + u * 2.2f, MathF.Sin(around) * 1.3f + u, seed) - .1f));
            float far = MathF.Max(0, reach - size * .7f) * (i % 5 == 2 ? rng.Range(.2f, .5f) : rng.Range(.85f, 1.05f)), y = Maths.Lerp(habit.Clear * height + size * .6f, height - size * .6f, u); var middle = Trunk(MathF.Min(1, y / (height * habit.Lead)));
            masses.Add((new(middle.X + MathF.Cos(around) * far, y, middle.Z + MathF.Sin(around) * far), size));
        }
        // Each of them grows out of the nearest wood that lies far enough below it. What is near the trunk comes first, so limbs fork by themselves
        var limbs = new List<int[]>(); var order = new int[masses.Count];
        foreach (int m in Enumerable.Range(0, masses.Count).OrderBy(m => new Vector2(masses[m].at.X, masses[m].at.Z).Length() + masses[m].at.Y * .25f))
        {
            var (to, size) = masses[m]; to.Y -= size * .35f; int best = 2; float least = 1e9f;
            for (int i = 0; i < points.Count; ++i)
            {
                var p = points[i].at; if (p.Y < habit.Clear * height * .8f) continue; float out_ = new Vector2(to.X - p.X, to.Z - p.Z).Length(), cost = Vector3.Distance(p, to) + 2.2f * MathF.Max(0, p.Y - (to.Y - habit.Rise * out_)) + (i <= steps ? 0 : height * .025f); if (cost < least) (least, best) = (cost, i);
            }
            var from = points[best].at; var way = to - from; float length = way.Length(); int n = Math.Clamp((int)(length / (height * .06f)), 2, 6); var across = new Vector3(way.X, 0, way.Z); // first outwards, then up
            var elbow = from + across * .55f + Vector3.UnitY * way.Y * (habit.Droop > .5f ? .62f : .3f) + rng.Direction * length * .1f; elbow -= new Vector3(elbow.X, 0, elbow.Z) * .22f; var limb = new int[n + 1]; limb[0] = best;
            for (int k = 1; k <= n; ++k) { float t = k / (float)n; limb[k] = Point(Vector3.Lerp(Vector3.Lerp(from, elbow, t), Vector3.Lerp(elbow, to, t), t) + (k < n ? rng.Direction * length * .035f : default), limb[k - 1]); }
            limbs.Add(limb); order[m] = limbs.Count - 1; for (int i = limb[^1]; i >= 0; i = points[i].from) weight[i] += size / (height * habit.Mass);
        }
        float thin = height * .0062f * habit.Stout; float Thick(int i) => thin * MathF.Pow(MathF.Max(.6f, weight[i]), .47f); // a limb is as thick as all that grows from it together
        var heart = masses.Aggregate(Vector3.Zero, (s, x) => s + x.at) / masses.Count; float crown = masses.Max(x => Vector3.Distance(x.at, heart) + x.size);

        var b = new MeshBuilder();
        for (int lod = 0; lod < 4; ++lod)
        {
            // Further away: fewer, larger twigs and only the thick wood
            if (lod > 0) b.Lighter();
            b.Part(bark); b.Wind = 0; b.Tint = Color.White; var pick = new Rng((ulong)seed * 13 + 1);
            var foot = new List<Vector3> { points[0].at, new(0, height * .012f, 0), new(0, height * .035f, 0) }; for (int i = 1; i <= steps; ++i) if (points[i].at.Y > height * .05f && weight[i] > 0) foot.Add(points[i].at); int First(int i) => Math.Clamp(steps - (foot.Count - 1 - i), 1, steps);
            int top = 0; for (int i = 0; i <= steps; ++i) if (weight[i] > 0) top = i; float Trunky(int i) => Thick(Math.Min(top, First(i))) * (i == 0 ? 1.75f : i == 1 ? 1.4f : i == 2 ? 1.12f : i == foot.Count - 1 ? .7f : 1);
            b.Tube(foot, Trunky, Math.Max(4, 14 - lod * 3), false); var gloom = leaves == null ? Color.White : new Color(1, 1, 1) * .5f; // wood inside the crown lies in its shade
            foreach (var limb in limbs)
            {
                float heavy = weight[limb[1]]; if (heavy < lod switch { 0 => 0, 1 => .5f, 2 => 2.5f, _ => 6 }) continue; float start = MathF.Min(Thick(limb[1]) * 1.15f, Thick(limb[0]) * .9f);
                b.Tint = gloom; b.Wind = .03f + .12f / (1 + heavy); b.Tube([.. limb.Select(i => points[i].at)], i => i == 0 ? start : Thick(limb[i]) * (i == limb.Length - 1 ? .75f : 1), Math.Max(3, (heavy > 3 ? 8 : 5) - lod * 2), false);
            }
            if (lod == 0 || leaves == null && lod == 1) // the twigs one sees through the gaps
            {
                b.Wind = .16f; b.Tint = gloom;
                for (int m = 0; m < masses.Count; ++m) for (int k = 0; k < (leaves == null ? 11 : 4); ++k)
                {
                    // They leave the outer part of a limb forwards and to the side, and split once
                    var limb = limbs[order[m]]; float size = masses[m].size, t = (limb.Length - 1) * (1 - .55f * k / 11f); int i = Math.Min((int)t, limb.Length - 2); Vector3 p = points[limb[i]].at, q = points[limb[i + 1]].at, on = Vector3.Lerp(p, q, t - i), ahead = (q - p).Unit();
                    var way = (ahead * (k == 0 ? 2 : .7f) + pick.Direction * .8f + Vector3.UnitY * .35f).Unit(); if (way.Y < 0) way.Y *= .3f; float reach = size * pick.Range(.45f, 1) * (k == 0 ? 1.1f : .85f); var fork = on + way * reach * .5f; var tip = fork + (way + pick.Direction * .35f + Vector3.UnitY * .15f).Unit() * reach * .6f;
                    b.Tube([on, fork, tip], j => thin * (j == 0 ? .42f : j == 1 ? .26f : .08f), 3, false);
                    if (leaves == null) for (int z = 0; z < 2; ++z) { var off = (way + pick.Direction * .9f + Vector3.UnitY * .2f).Unit(); var start = Vector3.Lerp(on, fork, .45f + z * .5f); b.Tube([start, start + off * reach * .45f], j => thin * (j == 0 ? .2f : .06f), 3, false); }
                }
            }
            if (leaves == null) continue; b.Part(leaves); b.Tint = Color.White;
            int skip = lod switch { 0 => 1, 1 => 2, 2 => 4, _ => 9 }, count = 0; float larger = lod switch { 0 => 1, 1 => 1.36f, 2 => 1.9f, _ => 2.7f };
            for (int m = 0; m < masses.Count; ++m)
            {
                var (at, size) = masses[m]; var away = (at - heart).Unit(Vector3.UnitY); float shade = .9f + .18f * (m * .618f % 1), deep = Maths.Clamp01(Vector3.Distance(at, heart) / crown);
                int twigs = Math.Max(6, (int)(1.35f * MathF.Pow(size / (habit.Leaf * scale), 2) * 3.2f));
                for (int k = 0; k < twigs; ++k)
                {
                    if (count++ % skip != 0) continue; var own = new Rng((ulong)(seed * 7919 + m * 613 + k)); // the same twig in every version
                    float y = 1 - (k + .5f) / twigs * 1.62f, a = k * 2.4f + m; var d = new Vector3(MathF.Cos(a) * MathF.Sqrt(MathF.Max(0, 1 - y * y)), y, MathF.Sin(a) * MathF.Sqrt(MathF.Max(0, 1 - y * y))); float leaf = habit.Leaf * scale * own.Range(.8f, 1.2f);
                    var place = at + d * new Vector3(size, size * .78f, size) * own.Range(.6f, 1); var up = (d + away * .3f + own.Direction * .45f + Vector3.UnitY * (.3f - habit.Droop * 1.1f)).Unit();
                    // Lit as a ball of its own that is part of a larger one, dark below and where it leans on the others
                    Card(b, place, up, leaf * larger, (d + away * .55f + Vector3.UnitY * .2f).Unit(), shade * Maths.Lerp(.5f, 1.04f, Maths.Clamp01(.5f + .55f * d.Y + .25f * Vector3.Dot(d, away))) * Maths.Lerp(.72f, 1, deep), own, .2f, lod < 2 ? 2 : 1);
                }
            }
        }
        b.Wind = 0; b.Tint = Color.White;
        return b.Create();
    }

    /// <summary>A twig with leaves that belongs to a bush or a crown around a middle.</summary>
    static void Cluster(MeshBuilder b, Vector3 at, Vector3 way, float size, Vector3 middle, float far, Rng rng, float give, int planes = 2)
    {
        var outward = (at - middle).Unit(Vector3.UnitY); float deep = Maths.Clamp01(Vector3.Distance(at, middle) / far);
        Card(b, at, (way + outward * .7f + rng.Direction * .55f).Unit(), size, outward, Maths.Lerp(.62f, 1.02f, deep * deep), rng, give, planes);
    }
    /// <summary>A twig as folded cards that cross each other. outward: where the light on it comes from, as if it were part of a ball.</summary>
    static void Card(MeshBuilder b, Vector3 at, Vector3 up, float size, Vector3 outward, float shade, Rng rng, float give, int planes)
    {
        b.Tint = new Color(1, 1, 1) * shade; var side = Vector3.Cross(up, rng.Direction).Unit(Vector3.UnitX);
        for (int p = 0; p < planes; ++p)
        {
            var face = Vector3.Cross(up, side).Unit();
            Vector3 w = side * size, h = up * size * 1.9f, c = at - up * size * .35f;
            var bow = face * size * .28f;
            // A slightly folded card: four corners and a raised middle line
            int V(float u, float v, float lift, float sway) { b.Wind = sway; return b.Vertex(c + w * (u * 2 - 1) + h * (1 - v) + bow * lift, (outward * 1.5f + up * .5f + (u - .5f) * side + face * .25f).Unit(), new(u, v)); }
            int a0 = V(0, 1, 0, give), a1 = V(.5f, 1, 1, give), a2 = V(1, 1, 0, give), b0 = V(0, 0, 0, give + .25f), b1 = V(.5f, 0, 1, give + .25f), b2 = V(1, 0, 0, give + .25f);
            b.Triangle(a0, a1, b1).Triangle(a0, b1, b0).Triangle(a1, a2, b2).Triangle(a1, b2, b1);
            side = Vector3.Transform(side, Quaternion.CreateFromAxisAngle(up, MathF.PI / planes * rng.Range(.85f, 1.15f)));
        }
        b.Tint = Color.White;
    }

    static Mesh Conifer(int seed, float height)
    {
        var rng = new Rng((ulong)seed * 611 + 9);
        var lean = new Vector3(rng.Range(-.03f, .03f), 1, rng.Range(-.03f, .03f));
        Vector3 On(float y) => lean * y + new Vector3(MathF.Sin(y * .5f + seed) * .06f, -.3f, MathF.Cos(y * .43f + seed) * .06f);
        var boughs = new List<(Vector3 root, Vector3 mid, Vector3 tip, Vector3 side, Vector3 way, float shade)>();
        float start = height * rng.Range(.1f, .2f), y0 = start; int ring = 0;
        while (y0 < height * .985f)
        {
            float t = (y0 - start) / (height - start), reach = height * .235f * MathF.Pow(1 - t, .82f) + .22f;
            int n = (int)Maths.Lerp(8, 5, t);
            for (int k = 0; k < n; ++k)
            {
                float a = k * MathF.Tau / n + ring * 1.7f + rng.Range(-.25f, .25f), l = reach * rng.Range(.75f, 1.12f), droop = Maths.Lerp(.42f, -.55f, t) + rng.Range(-.08f, .08f);
                var o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a)); var root = On(y0 + rng.Range(-.1f, .1f));
                boughs.Add((root, root + o * l * .55f - Vector3.UnitY * droop * l * .3f, root + o * l - Vector3.UnitY * droop * l * .85f, Vector3.Cross(Vector3.UnitY, o) * MathF.Max(.16f, l * .3f), o, rng.Range(.75f, 1.05f)));
            }
            y0 += Maths.Lerp(height * .036f, height * .021f, t) * rng.Range(.8f, 1.2f); ++ring;
        }
        var b = new MeshBuilder();
        for (int lod = 0; lod < 4; ++lod)
        {
            if (lod > 0) b.Lighter();
            b.Part(PineBark); b.Wind = 0; b.Tint = Color.White;
            b.Tube([.. Enumerable.Range(0, 9).Select(i => On(height * i / 8f))], i => height * .0175f * MathF.Pow(1 - i / 8.1f, .9f) * (i == 0 ? 1.45f : 1), 10 - lod * 2, false);
            b.Part(PineNeedles);
            int skip = lod switch { 0 or 1 => 1, 2 => 2, _ => 4 }; float wider = lod switch { 0 => 1, 1 => 1.25f, 2 => 1.9f, _ => 3 };
            float[] rolls = lod == 0 ? [-.45f, .5f] : [.12f];
            for (int q = 0; q < boughs.Count; q += skip)
            {
                var (root, mid, tip, side0, o, shade) = boughs[q]; var side = side0 * wider;
                foreach (float roll in rolls)
                {
                    var s = side * MathF.Cos(roll) + Vector3.UnitY * MathF.Sin(roll) * side.Length();
                    var nn = (Vector3.UnitY * 1.1f + o * .8f + s.Unit() * .2f).Unit();
                    int V(Vector3 p, float u, float v, float sway, float dark) { b.Wind = sway; b.Tint = Color.White * (shade * dark); return b.Vertex(p, nn, new(u, v)); }
                    int a0 = V(root - s * .55f, 0, 1, 0, .55f), a1 = V(root + s * .55f, 1, 1, 0, .55f), b0 = V(mid - s, 0, .45f, .1f, .9f), b1 = V(mid + s, 1, .45f, .1f, .9f), c0 = V(tip - s * .7f, 0, 0, .3f, 1.1f), c1 = V(tip + s * .7f, 1, 0, .3f, 1.1f);
                    b.Triangle(a0, a1, b1).Triangle(a0, b1, b0).Triangle(b0, b1, c1).Triangle(b0, c1, c0);
                }
            }
            // Short twigs close to the trunk, which one would see bare between the boughs otherwise, and the leader at the top
            for (int q = 0; q < boughs.Count; q += skip) if (lod < 3 || q % 8 == 0)
            {
                var (root, _, tip, _, o, shade) = boughs[q]; var own = new Rng((ulong)(seed * 7919 + q)); float reach = new Vector2(tip.X - root.X, tip.Z - root.Z).Length();
                Card(b, root + o * reach * own.Range(.16f, .4f) - Vector3.UnitY * reach * .08f, (o * .7f - Vector3.UnitY * .55f + own.Direction * .4f).Unit(), MathF.Min(reach * .3f, height * .045f) * wider, (o + Vector3.UnitY * .5f).Unit(), shade * .62f, own, .08f, 1);
            }
            Card(b, On(height * .975f), Vector3.UnitY, height * .016f + .05f, Vector3.UnitY, 1, new Rng((ulong)seed), .2f, 2);
        }
        b.Wind = 0;
        return b.Create();
    }

    static Mesh PalmTree(int seed, float height)
    {
        var rng = new Rng((ulong)seed * 419 + 3);
        var b = new MeshBuilder(); b.Part(PineBark);
        var lean = rng.InCircle * height * .22f;
        Vector3 On(float t) => new(lean.X * t * t, height * t - .3f, lean.Y * t * t);
        b.Tube([.. Enumerable.Range(0, 25).Select(i => On(i / 24f))], i => height * .021f * (1 - .35f * i / 24f) * (i % 2 == 0 ? 1.07f : .95f) * (i == 0 ? 1.5f : 1), 10, false);
        b.Part(PalmLeaves);
        var top = On(1);
        for (int k = 0; k < 22; ++k)
        {
            float a = k * 2.4f, t = k / 21f, l = height * rng.Range(.36f, .46f), rise = Maths.Lerp(1.15f, -.45f, t);
            var o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a)); var side = Vector3.Cross(Vector3.UnitY, o) * l * .17f;
            b.Tint = new Color(1, 1, 1) * Maths.Lerp(1.1f, .7f, t);
            int first = b.Positions.Count;
            for (int i = 0; i <= 6; ++i)
            {
                float u = i / 6f; var p = top + o * l * u * MathF.Cos(rise * .8f) + Vector3.UnitY * (l * u * MathF.Sin(rise) - l * u * u * .75f); var n = (Vector3.UnitY + o * u).Unit();
                b.Wind = u * .5f;
                b.Vertex(p - side - Vector3.UnitY * l * .05f, n, new(0, 1 - u)); b.Vertex(p, n, new(.5f, 1 - u)); b.Vertex(p + side - Vector3.UnitY * l * .05f, n, new(1, 1 - u));
            }
            for (int i = 0; i < 6; ++i) for (int s = 0; s < 2; ++s) { int q = first + i * 3 + s; b.Triangle(q, q + 1, q + 4).Triangle(q, q + 4, q + 3); }
        }
        b.Tint = Color.White;
        return b.Create();
    }

    static Mesh Shrub(int seed, float height)
    {
        var rng = new Rng((ulong)seed * 283 + 1);
        var b = new MeshBuilder(); b.Part(BushLeaves);
        for (int i = 0; i < 46; ++i)
        {
            var d = rng.Direction; d.Y = MathF.Abs(d.Y); float r = MathF.Cbrt(rng.Range(.2f, 1f));
            var at = new Vector3(d.X * .62f, d.Y * .72f + .05f, d.Z * .62f) * height * r;
            Cluster(b, at, d, height * rng.Range(.16f, .24f), new(0, height * .1f, 0), height * .75f, rng, .1f + .2f * r);
        }
        return b.Create();
    }

    static Mesh FernPlant(int seed, float height)
    {
        var rng = new Rng((ulong)seed * 197 + 1);
        var b = new MeshBuilder(); b.Part(FernLeaves);
        for (int k = 0; k < 11; ++k)
        {
            float a = k * 2.4f + rng.Range(-.2f, .2f), l = height * rng.Range(1.1f, 1.7f); var o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a)); var side = Vector3.Cross(Vector3.UnitY, o) * l * .17f; int frond = k % 3;
            int first = b.Positions.Count;
            for (int i = 0; i <= 4; ++i)
            {
                float u = i / 4f; var p = o * l * u * .8f + Vector3.UnitY * (l * u * .85f - l * u * u * .75f); b.Wind = u * .4f; b.Tint = new Color(1, 1, 1) * Maths.Lerp(.5f, 1, u);
                var n = (Vector3.UnitY + o * .4f).Unit();
                b.Vertex(p - side, n, new(frond / 3f, 1 - u)); b.Vertex(p + side, n, new((frond + 1) / 3f, 1 - u));
            }
            for (int i = 0; i < 4; ++i) { int q = first + i * 2; b.Triangle(q, q + 1, q + 3).Triangle(q, q + 3, q + 2); }
        }
        b.Tint = Color.White;
        return b.Create();
    }

    // ---- ground cover
    static Mesh Blades(int seed, float height, int density)
    {
        var rng = new Rng((ulong)seed * 131 + 7);
        var b = new MeshBuilder { Detail = false }; b.Part(GrassBlades);
        int count = density * 4; float thin = density > 60 ? 1 : MathF.Pow(75f / density, .8f); // fewer blades are wider, so far patches keep their colour
        for (int i = 0; i < count; ++i)
        {
            var c = rng.InCircle * .16f; var clump = new Rng((ulong)(i / 5) * 31 + (ulong)seed); // blades stand in tufts
            float x = clump.Range(-1f, 1f) + c.X, z = clump.Range(-1f, 1f) + c.Y, a = rng.Range(0, MathF.Tau), h = height * rng.Range(.55f, 1.25f) * clump.Range(.75f, 1.2f), w = rng.Range(.0045f, .0085f) * thin, lean = rng.Range(.15f, .75f) * h;
            Vector3 root = new(x, -.03f, z), side = new(MathF.Cos(a), 0, MathF.Sin(a)), o = new(-side.Z, 0, side.X);
            float hue = rng.Range(.8f, 1.15f); int first = b.Positions.Count, joints = density > 60 ? 3 : 2;
            for (int j = 0; j <= joints; ++j)
            {
                float t = j / (float)joints; var p = root + Vector3.UnitY * h * (t - .12f * t * t) + o * lean * t * t;
                var n = (Vector3.UnitY * 1.0f + o * -.35f + side * .0f).Unit();
                b.Tint = new Color(1, 1, .9f) * (hue * Maths.Lerp(.55f, 1.12f, t)); b.Wind = t * t;
                if (j == joints) { b.Vertex(p, n, new(.5f, 1)); break; }
                float half = w * (1 - t * .55f);
                b.Vertex(p - side * half, (n - side * .35f).Unit(), new(0, t)); b.Vertex(p + side * half, (n + side * .35f).Unit(), new(1, t));
            }
            for (int j = 0; j < joints - 1; ++j) { int q = first + j * 2; b.Triangle(q, q + 1, q + 3).Triangle(q, q + 3, q + 2); }
            int e = first + (joints - 1) * 2; b.Triangle(e, e + 1, e + 2);
        }
        return b.Create();
    }

    static Mesh Blossoms(int seed, float height, int count)
    {
        var rng = new Rng((ulong)seed * 73 + 2);
        var b = new MeshBuilder { Detail = false }; b.Part(Petals);
        Color[] colors = [new(.95f, .92f, .85f), new(.96f, .78f, .2f), new(.62f, .42f, .85f), new(.86f, .22f, .2f)];
        var color = colors[seed & 3];
        for (int i = 0; i < count; ++i)
        {
            var c = rng.InCircle * .8f; float h = height * rng.Range(.7f, 1.2f), r = rng.Range(.014f, .024f); var top = new Vector3(c.X + rng.Range(-.04f, .04f), h, c.Y + rng.Range(-.04f, .04f)); Vector3 root = new(c.X, -.02f, c.Y);
            b.Tint = new(.3f, .42f, .16f); var s = Vector3.UnitX * .003f;
            b.Wind = 0; int q = b.Vertex(root - s, Vector3.UnitY, default); b.Vertex(root + s, Vector3.UnitY, default); b.Wind = 1; b.Vertex(top + s, Vector3.UnitY, default); b.Vertex(top - s, Vector3.UnitY, default); b.Triangle(q, q + 1, q + 2).Triangle(q, q + 2, q + 3);
            var face = (Vector3.UnitY + rng.Direction * .5f).Unit(); var u = Vector3.Cross(face, Vector3.UnitX).Unit(); var v = Vector3.Cross(face, u);
            for (int k = 0; k < 6; ++k)
            {
                float a = k * MathF.Tau / 6; Vector3 d = u * MathF.Cos(a) + v * MathF.Sin(a), e = u * MathF.Cos(a + .5f) + v * MathF.Sin(a + .5f), g = u * MathF.Cos(a - .5f) + v * MathF.Sin(a - .5f);
                b.Tint = color * .8f; int m = b.Vertex(top, face, default); b.Tint = color; int x = b.Vertex(top + e * r * .8f + face * r * .2f, face, default), y = b.Vertex(top + d * r * 1.5f + face * r * .1f, face, default), z = b.Vertex(top + g * r * .8f + face * r * .2f, face, default);
                b.Triangle(m, x, y).Triangle(m, y, z);
            }
        }
        b.Tint = Color.White;
        return b.Create();
    }

    // ---- leaf pictures
    /// <summary>Paints a palm frond with opacity and a normal map: leaflets left and right of a stem.</summary>
    static (Texture map, Texture normal) PaintPalm()
    {
        const int S = 512;
        var color = new Vector4[S * S]; var normal = new Vector2[S * S]; var rng = new Rng(11);
        Vector2 root = new(S * .5f, S * .995f), top = new(S * .5f, S * .02f);
        void Leaflet(Vector2 at, Vector2 way, float length, float shade)
        {
            const float Wide = .052f;
            var side = new Vector2(-way.Y, way.X); float r = length * (Wide + .1f), a = rng.Range(-1f, 1f); var end = at + way * length;
            var tone = new Vector3(.86f + a * .10f, .9f + a * .05f, .8f - a * .12f) * shade; var tilt = new Vector2(rng.Range(-.35f, .35f), rng.Range(-.35f, .35f));
            int x0 = (int)MathF.Max(1, MathF.Min(at.X, end.X) - r), x1 = (int)MathF.Min(S - 2, MathF.Max(at.X, end.X) + r), y0 = (int)MathF.Max(1, MathF.Min(at.Y, end.Y) - r), y1 = (int)MathF.Min(S - 2, MathF.Max(at.Y, end.Y) + r);
            for (int y = y0; y <= y1; ++y) for (int x = x0; x <= x1; ++x)
            {
                var o = new Vector2(x + .5f, y + .5f) - at; float u = Vector2.Dot(o, way) / length, v = Vector2.Dot(o, side) / length;
                if (u <= 0 || u >= 1) continue;
                float w = Wide * MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(u, .7f)), .8f), k = Maths.Clamp01((w - MathF.Abs(v)) * length + .5f);
                if (k <= 0) continue;
                var c = tone * (.86f + .2f * u + MathF.Exp(-MathF.Abs(v) * length * .55f) * .35f);
                ref var q = ref color[y * S + x]; q = Vector4.Lerp(q, new(c, 1), k);
                normal[y * S + x] = Vector2.Lerp(normal[y * S + x], tilt + side * (v / Wide) * .45f, k);
            }
        }
        for (int i = 0; i < 68; ++i)
        {
            float t = .06f + i / 68f * .92f, a = Maths.Lerp(1.25f, .45f, t) + rng.Range(-.05f, .05f), l = .47f * S * MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(t * .93f + .05f, .7f)), .7f);
            Leaflet(Vector2.Lerp(root, top, t), new((i % 2 * 2 - 1) * MathF.Sin(a), -MathF.Cos(a)), MathF.Max(6, l), rng.Range(.75f, 1.05f));
        }
        for (int y = (int)top.Y; y < S; ++y) for (int x = S / 2 - 3; x < S / 2 + 3; ++x) color[y * S + x] = new(.72f, .74f, .55f, 1);
        // Spread colour under the transparent parts, so edges never show a dark fringe.
        var mean = Vector3.Zero; float sum = 0; foreach (var q in color) { mean += q.XYZ() * q.W; sum += q.W; } mean /= sum;
        var pixels = new uint[S * S]; var bumps = new uint[S * S];
        for (int i = 0; i < pixels.Length; ++i)
        {
            var q = color[i]; var c = Vector3.Lerp(mean * .85f, q.XYZ(), MathF.Min(1, q.W * 1.5f));
            pixels[i] = new Color(c.X, c.Y, c.Z, q.W).Bytes; bumps[i] = new Color(normal[i].X * .5f + .5f, .5f - normal[i].Y * .5f, 1).Bytes;
        }
        return (Texture.Create(S, S, pixels, true, cutout: true), Texture.Create(S, S, bumps, false));
    }
}
