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
        "oak" => Tree(seed, a, .34f, 1, OakLeaves, OakBark), "birch" => Tree(seed, a, .42f, .55f, BirchLeaves, BirchBark), "dead" => Tree(seed, a, .2f, 1, null, OakBark),
        "pine" => Conifer(seed, a), "palm" => PalmTree(seed, a), "bush" => Shrub(seed, a), "fern" => FernPlant(seed, a), "grass" => Blades(seed, a, (int)b), "flowers" => Blossoms(seed, a, (int)b), _ => null
    };

    // ---- materials. Change their colours to change a whole landscape.
    static Material Leafy(Texture map, Texture normal, Color tint, float glow) => new(tint, .62f) { Map = map, NormalMap = normal, Cutout = .42f, TwoSided = true, Surface = "Foliage", Scatter = new(.5f, .62f, .14f), ScatterAmount = glow, Reflectance = .0015f };
    public static Material OakLeaves => field ??= Leaf("oak");
    public static Material BirchLeaves => field ??= Leaf("birch");
    public static Material BushLeaves => field ??= Leaf("bush");
    public static Material PineNeedles => field ??= Leaf("pine", new(1.15f, 1.05f, .72f));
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
    static Mesh Tree(int seed, float height, float spread, float bend, Material? leaves, Material bark)
    {
        var rng = new Rng((ulong)seed * 977 + 5);
        var wood = new List<(Vector3[] path, float radius, float end, int level, float give)>();
        var tips = new List<(Vector3 at, Vector3 way)>();
        void Branch(Vector3 from, Vector3 way, float length, float radius, int level, float give)
        {
            int n = level == 0 ? 9 : level == 1 ? 6 : 4;
            var path = new Vector3[n + 1]; var at = from; var d = way;
            path[0] = from;
            for (int i = 1; i <= n; ++i)
            {
                d = (d + rng.Direction * (level == 0 ? .10f : .22f) * bend + Vector3.UnitY * (level == 0 ? .06f : level == 1 ? .10f : .04f)).Unit();
                at += d * (length / n); path[i] = at;
            }
            float end = level == 0 ? .32f : .25f;
            wood.Add((path, radius, end, level, give));
            if (level >= 2 || (level == 1 && length < height * .1f))
            {
                for (int i = n - 2; i <= n; ++i) tips.Add((path[i], (path[i] - path[i - 1]).Unit()));
                return;
            }
            int kids = level == 0 ? 9 + rng.Range(0, 4) : 5 + rng.Range(0, 2);
            for (int k = 0; k < kids; ++k)
            {
                float t = level == 0 ? Maths.Lerp(spread, .98f, (k + rng.Value * .7f) / kids) : Maths.Lerp(.28f, 1, (k + rng.Value * .5f) / kids);
                float f = t * n; int i = Math.Min(n - 1, (int)f); var p = Vector3.Lerp(path[i], path[i + 1], f - i);
                var axis = (path[i + 1] - path[i]).Unit();
                float around = k * 2.4f + rng.Range(-.4f, .4f), open = level == 0 ? Maths.Lerp(1.25f, .55f, t) : rng.Range(.6f, 1.0f);
                var side = Vector3.Transform(Vector3.Cross(axis, MathF.Abs(axis.Y) > .9f ? Vector3.UnitX : Vector3.UnitY).Unit(), Quaternion.CreateFromAxisAngle(axis, around));
                var go = (axis * MathF.Cos(open) + side * MathF.Sin(open)).Unit();
                float l = level == 0 ? height * Maths.Lerp(.42f, .2f, (t - spread) / (1 - spread)) * rng.Range(.8f, 1.15f) : length * Maths.Lerp(.55f, .35f, t) * rng.Range(.8f, 1.2f);
                Branch(p, go, l, radius * Maths.Lerp(1, end, t) * (level == 0 ? .46f : .5f), level + 1, give + (level == 0 ? .03f : .05f));
            }
        }
        Branch(-Vector3.UnitY * .3f, Vector3.UnitY, height * .82f, height * .028f, 0, 0);

        var b = new MeshBuilder();
        // Shading as one soft crown: normals lean away from its middle, and the inside is darker.
        var middle = tips.Aggregate(Vector3.Zero, (s, t) => s + t.at) / Math.Max(1, tips.Count);
        float far = tips.Max(t => Vector3.Distance(t.at, middle));
        for (int lod = 0; lod < 4; ++lod)
        {
            // Further away: fewer, larger leaf cards and only the thick wood
            if (lod > 0) b.Lighter();
            b.Part(bark);
            foreach (var (path, radius, end, level, give) in wood)
            {
                if (level > 2 - Math.Min(lod, leaves == null ? 1 : 2) && level > 0) continue;
                b.Wind = give;
                b.Tube(path, i => radius * Maths.Lerp(level == 0 && i == 0 ? 1.55f : 1, end, i / (float)(path.Length - 1)), Math.Max(3, (level == 0 ? 12 : level == 1 ? 7 : 4) - lod * 3), false);
            }
            if (leaves == null) continue;
            b.Part(leaves);
            var pick = new Rng((ulong)seed * 13 + 1);
            int skip = lod switch { 0 => 1, 1 => 2, 2 => 4, _ => 9 }; float larger = lod switch { 0 => 1, 1 => 1.32f, 2 => 1.75f, _ => 2.4f };
            for (int i = 0; i < tips.Count; i += skip) Cluster(b, tips[i].at, tips[i].way, (height * pick.Range(.07f, .1f) + .2f) * larger, middle, far, pick, .22f, lod < 2 ? 2 : 1 + lod % 2);
        }
        b.Wind = 0;
        return b.Create();
    }

    static void Cluster(MeshBuilder b, Vector3 at, Vector3 way, float size, Vector3 middle, float far, Rng rng, float give, int planes = 2)
    {
        var outward = (at - middle).Unit(Vector3.UnitY);
        float deep = Maths.Clamp01(Vector3.Distance(at, middle) / far);
        b.Tint = new Color(1, 1, 1) * Maths.Lerp(.62f, 1.02f, deep * deep);
        var up = (way + outward * .7f + rng.Direction * .55f).Unit();
        var side = Vector3.Cross(up, rng.Direction).Unit(Vector3.UnitX);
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
            b.Tube([.. Enumerable.Range(0, 9).Select(i => On(height * i / 8f))], i => height * .021f * MathF.Pow(1 - i / 8.6f, .8f) * (i == 0 ? 1.4f : 1), 10 - lod * 2, false);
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
            Cluster(b, On(height * .97f), Vector3.UnitY, height * .035f + .1f, On(height * .8f), height * .2f, rng, .2f); // the leader at the top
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
