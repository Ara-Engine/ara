namespace Ara;

/// <summary>Ready weapons and tools. Each is held at the origin with +Y out of the fist on the side of the thumb and +Z to the front, as ModelView.Hold expects:
/// view.Hold(Arms.Sword()). Shields face +Z and go on an arm: view.Strap(Arms.Shield()). The same call gives the same mesh, so an army costs no more than one soldier.</summary>
public static class Arms
{
    static readonly Dictionary<string, Mesh> made = [];
    static readonly Material steel = Surfaces.Metal(rust: .03f, brushed: .5f, polish: .5f, color: "#c4c8cd"), iron = Surfaces.Metal(rust: .16f, brushed: .2f, color: "#5d5f63"),
        brass = Surfaces.Metal(polish: .5f, color: "#b98f45"), leather = new("#38241a", .72f), ash = Surfaces.Wood(plank: -1, length: -1, varnish: .15f, color: "#c9b092"), oak = Surfaces.Wood(plank: -1, length: -1, weather: .35f, color: "#b09a86"),
        cord = new("#cdbd98", .85f), feather = new("#d9d4c8", .9f) { TwoSided = true }, pitch = new("#1b1512", .95f);
    static Mesh Once(string key, Action<MeshBuilder> build) { if (!made.TryGetValue(key, out var m)) made[key] = m = Mesh.Build(b => { b.Detail = false; build(b); }); return m; }

    /// <summary>A straight sword with two edges. About .35 long it is a dagger, over 1.1 a greatsword with room for both hands.</summary>
    public static Mesh Sword(float length = .92f, Color? handle = null) => Once($"sword {length} {handle}", b =>
    {
        float grip = length > 1.1f ? .24f : .115f, low = .045f - grip, blade = length - .06f, wide = .019f + .0065f * length, guard = .05f + .06f * MathF.Min(1.2f, length), size = length < .5f ? .8f : 1;
        // Edges, bevels and a shallow groove down the middle
        Vector3[] Cut(float y, float w, float t) => [new(0, y, w), new(t, y, w * .42f), new(t * .55f, y, 0), new(t, y, -w * .42f), new(0, y, -w), new(-t, y, -w * .42f), new(-t * .55f, y, 0), new(-t, y, w * .42f)];
        b.Part(steel).Loft(Cut(.05f, wide, .0034f), Cut(.05f + blade * .5f, wide * .9f, .003f), Cut(.05f + blade * .86f, wide * .74f, .0024f), Cut(.05f + blade * .96f, wide * .36f, .0016f), Cut(.05f + blade, .0008f, .0004f));
        b.Part(brass);
        Vector3[] Bar(float z) { float k = MathF.Abs(z) / guard, y = .055f + k * k * .02f, h = .0085f * (1 - k * .15f), w = .0095f * (1 - k * .35f); return [new(w, y - h, z), new(w, y + h, z), new(-w, y + h, z), new(-w, y - h, z)]; }
        b.Loft([.. Enumerable.Range(0, 9).Select(i => Bar((i / 4f - 1) * guard))]);
        foreach (int s in (int[])[-1, 1]) b.Ball(new(0, .076f, s * guard), .0115f * size, 10);
        b.Lathe(new(0, low - .018f, 0), [new(0, .024f), new(.009f, .022f), new(.0205f * size, .010f), new(.0225f * size, 0), new(.0205f * size, -.010f), new(.007f, -.021f), new(0, -.022f)], 14);
        b.Part(handle is { } c ? new Material(c, .72f) : leather); Wrap(b, low, .046f, .0145f, .0125f);
    });
    /// <summary>An axe. With twin it has a second blade behind.</summary>
    public static Mesh Axe(float length = .8f, float blade = .17f, bool twin = false) => Once($"axe {length} {blade} {twin}", b =>
    {
        float top = length * .68f, low = top - length, y = top - blade * .36f;
        b.Part(ash); Shaft(b, low, top + .012f, .0165f); b.Part(leather); Wrap(b, low + .03f, .07f, .0193f, .0193f);
        b.Part(steel);
        foreach (int s in twin ? (int[])[1, -1] : [1])
        {
            // From the socket out to the edge: thinner and taller, more so below
            Vector3[] Slice(float z, float t, float up, float down) => [new(t, y - down * blade, z * s), new(t, y + up * blade, z * s), new(-t, y + up * blade, z * s), new(-t, y - down * blade, z * s)];
            b.Loft(Slice(.012f, .021f, .2f, .22f), Slice(blade * .3f, .013f, .19f, .24f), Slice(blade * .6f, .008f, .27f, .42f), Slice(blade * .84f, .005f, .4f, .68f), Slice(blade * .97f, .0008f, .42f, .74f));
        }
        b.Part(iron).Lathe(new(0, y, 0), [new(.017f, blade * .27f), new(.0235f, blade * .24f), new(.0245f, -blade * .24f), new(.017f, -blade * .28f)], 14);
        if (!twin) { Vector3[] Poll(float z, float t) => [new(t, y - blade * .17f, z), new(t, y + blade * .16f, z), new(-t, y + blade * .16f, z), new(-t, y - blade * .17f, z)]; b.Loft(Poll(-.012f, .019f), Poll(-.04f, .017f), Poll(-.052f, .012f)); }
    });
    /// <summary>A spear with a leaf-shaped blade, held a little below its middle.</summary>
    public static Mesh Spear(float length = 2.1f) => Once($"spear {length}", b =>
    {
        float top = length * .5f, low = top - length + .24f;
        b.Part(ash); Shaft(b, low, top, .0145f);
        b.Part(leather); Wrap(b, -.12f, .12f, .0162f, .0162f);
        Vector3[] Cut(float y, float w, float t) => [new(0, y, w), new(t, y, 0), new(0, y, -w), new(-t, y, 0)];
        b.Part(steel).Loft(Cut(top + .035f, .008f, .008f), Cut(top + .085f, .026f, .0065f), Cut(top + .13f, .029f, .0055f), Cut(top + .2f, .017f, .004f), Cut(top + .25f, .0006f, .0006f));
        b.Lathe(new(0, top, 0), [new(.006f, .05f), new(.0095f, .035f), new(.0175f, -.06f), new(.015f, -.062f)], 12);
        b.Part(iron).Lathe(new(0, low, 0), [new(.0155f, .055f), new(.0172f, .05f), new(.0165f, 0), new(.004f, -.05f), new(0, -.052f)], 10);
    });
    /// <summary>A knotted club, with iron spikes if you like. An ogre swings one 1.6 long.</summary>
    public static Mesh Club(float length = .75f, bool spikes = false) => Once($"club {length} {spikes}", b =>
    {
        float k = length / .75f, top = length * .8f, low = top - length, head = .058f * k, grip = MathF.Min(.019f * k, .034f);
        float Thick(float t) => Maths.Lerp(grip, head, Maths.Smooth(.28f, .78f, t)) * (t > .9f ? MathF.Sqrt(Math.Max(.05f, 1 - (t - .9f) * (t - .9f) * 80)) : 1);
        // Not round and not straight: it was a branch once
        b.Part(oak); b.Grid(14, 26, (x, y) => { float t = y / 26f, a = x * MathF.Tau / 14, r = Thick(t) * (1 + .09f * MathF.Sin(a * 2 + t * 5) + .07f * MathF.Sin(a * 3 - t * 11) * Math.Clamp(t * 3 - .8f, 0, 1)); float bow = MathF.Sin(t * 5) * .012f * k * t; return new(MathF.Cos(a) * r + bow, low + t * length, MathF.Sin(a) * r); }, (x, y) => new(x * grip * .6f, y / 26f * length));
        b.Ball(new(MathF.Sin(5) * .012f * k, top - .004f * k, 0), Thick(1) * 1.06f, 14); b.Ball(new(0, low, 0), grip * 1.3f, 12);
        b.Part(leather); Wrap(b, low + .05f * k, low + .3f * k, grip * 1.2f, grip * 1.16f);
        if (!spikes) return;
        b.Part(iron); foreach (float t in (float[])[.66f, .9f]) b.Lathe(new(MathF.Sin(t * 5) * .012f * k * t, low + t * length, 0), [new(Thick(t), .014f * k), new(Thick(t) * 1.13f, .012f * k), new(Thick(t) * 1.13f, -.012f * k), new(Thick(t), -.014f * k)], 16);
        for (int i = 0; i < 12; ++i)
        {
            float t = .7f + i % 3 * .075f, a = i * 2.4f; var way = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
            b.Place = Matrix4x4.CreateFromQuaternion(Maths.Arc(Vector3.UnitY, way)) * Matrix4x4.CreateTranslation(way * Thick(t) * .9f + new Vector3(0, low + t * length, 0)); b.Lathe(default, [new(0, .045f * k), new(.0105f * k, 0)], 8);
        }
        b.Place = Matrix4x4.Identity;
    });
    /// <summary>A heavy hammer with a square head, for war or for a forge.</summary>
    public static Mesh Hammer(float length = .8f, float head = .16f) => Once($"hammer {length} {head}", b =>
    {
        float top = length * .7f, low = top - length, t = head * .3f, y = top - t * 1.2f;
        b.Part(ash); Shaft(b, low, top, .0175f); b.Part(leather); Wrap(b, low + .03f, .08f, .0203f, .0203f);
        Vector3[] Block(float z, float r) => [new(r, y - r, z), new(r, y + r, z), new(-r, y + r, z), new(-r, y - r, z)];
        b.Part(steel).Loft(Block(-head * .5f, t * .84f), Block(-head * .46f, t), Block(-head * .26f, t), Block(-head * .22f, t * .78f), Block(head * .22f, t * .78f), Block(head * .26f, t), Block(head * .46f, t), Block(head * .5f, t * .84f));
        b.Part(brass).Lathe(new(0, y, 0), [new(0, t * 1.12f), new(t * .3f, t * 1.05f), new(t * .42f, t * .78f)], 12).Lathe(new(0, y, 0), [new(t * .44f, -t * .78f), new(t * .5f, -t * .9f), new(.018f, -t * 1.6f)], 12);
    });
    /// <summary>A traveller's staff, or a wizard's when it gets a glowing stone.</summary>
    public static Mesh Staff(float length = 1.75f, Color? stone = null) => Once($"staff {length} {stone}", b =>
    {
        float top = length * .42f, low = top - length;
        b.Part(oak); b.Tube([.. Enumerable.Range(0, 15).Select(i => { float t = i / 14f; return new Vector3(MathF.Sin(t * 9) * .008f, low + t * length, MathF.Cos(t * 7) * .007f); })], i => .0145f + .006f * MathF.Pow(i / 14f, 3) + .0016f * MathF.Sin(i * 2.3f), 12);
        b.Part(leather); Wrap(b, -.13f, .13f, .02f, .02f); b.Part(iron).Lathe(new(0, low, 0), [new(.0165f, .06f), new(.018f, .055f), new(.016f, -.012f), new(0, -.014f)], 10);
        if (stone is not { } c) { b.Part(oak).Ball(new(0, top, .005f), .032f, 14); return; }
        b.Part(oak); for (int i = 0; i < 4; ++i) { float a = i * MathF.PI / 2 + .4f; var way = new Vector3(MathF.Cos(a), 0, MathF.Sin(a)); b.Tube([.. Enumerable.Range(0, 7).Select(j => { float t = j / 6f; return way * (.012f + MathF.Sin(t * 2.5f) * .04f) + new Vector3(0, top - .02f + t * .13f, 0); })], j => .0085f * (1 - j / 8f), 8); }
        b.Part(new(c, .15f) { Glow = c, GlowPower = 5 }).Lathe(new(0, top + .062f, 0), [new(0, .05f), new(.026f, .012f), new(.028f, -.008f), new(0, -.04f)], 6, false);
    });
    /// <summary>A torch. Put Fx.Fire at (0, .42, 0) to light it.</summary>
    public static Mesh Torch() => Once("torch", b =>
    {
        b.Part(ash); b.Cylinder(new(0, .08f, 0), .0155f, .021f, .52f, 12); b.Part(iron).Lathe(new(0, .3f, 0), [new(.021f, .02f), new(.037f, .018f), new(.034f, -.012f), new(.02f, -.03f)], 14);
        b.Part(pitch).Lathe(new(0, .37f, 0), [new(0, .068f), new(.024f, .058f), new(.041f, .02f), new(.043f, -.02f), new(.032f, -.055f)], 12);
        for (int i = 0; i < 5; ++i) b.Torus(new(0, .33f + i * .02f, 0), .039f + .004f * MathF.Sin(i * .8f), .0045f, 14);
    });
    /// <summary>A longbow for the left hand, its arrow flying towards +Z. The string is pulled back this far, up to about .5; it goes in steps of 2 cm, so ask again every frame while it is drawn.</summary>
    public static Mesh Bow(float drawn = 0, float length = 1.5f)
    {
        int step = (int)MathF.Round(Math.Clamp(drawn, 0, .62f) * 50);
        return Once($"bow {step} {length}", b =>
        {
            float pull = step / 50f, half = length / 2, brace = .15f; var limbs = new Vector3[2][];
            for (int s = 0; s < 2; ++s)
            {
                // The limbs bend more towards their ends, and further when it is drawn
                float bend = 1.05f + pull * 1.9f, angle = -.12f * bend; var p = new Vector3(0, 0, 0); var path = new List<Vector3> { p }; const int n = 14;
                for (int i = 0; i < n; ++i) { float t = i / (float)n; angle += t < .12f ? 0 : bend * .078f * (.45f + t); if (t > .82f) angle -= .13f; p += new Vector3(0, MathF.Cos(angle), -MathF.Sin(angle)) * half / n; path.Add(p); }
                limbs[s] = [.. path.Select(v => v with { Y = s == 0 ? v.Y : -v.Y })];
                b.Part(ash); b.Tube(limbs[s], i => .0145f * (1 - .62f * i / n), 10); b.Part(leather).Ball(limbs[s][^1], .0072f, 8);
            }
            b.Part(leather); Wrap(b, -.065f, .065f, .0175f, .0175f);
            var nock = new Vector3(0, .02f, MathF.Min(limbs[0][^1].Z - .001f, -pull - brace)); b.Part(cord);
            foreach (var l in limbs) b.Tube([l[^1], nock], _ => .0016f, 5);
        });
    }
    /// <summary>Where the string of a Bow is held, seen from its grip: for the other hand, and for the arrow.</summary>
    public static Vector3 Nock(float drawn = 0) => new(0, .02f, -.15f - drawn);
    /// <summary>An arrow along +Z with its end at the origin.</summary>
    public static Mesh Arrow(float length = .78f, Color? feathers = null) => Once($"arrow {length} {feathers}", b =>
    {
        b.Part(ash).Tube([default, new(0, 0, length - .03f)], _ => .0042f, 7);
        Vector3[] Cut(float z, float w, float t) => [new(w, 0, z), new(0, t, z), new(-w, 0, z), new(0, -t, z)];
        b.Part(steel).Loft(Cut(length - .055f, .005f, .005f), Cut(length - .035f, .0125f, .004f), Cut(length, .0004f, .0004f));
        b.Part(feathers is { } c ? new Material(c, .9f) { TwoSided = true } : feather);
        for (int i = 0; i < 3; ++i) { float a = i * MathF.Tau / 3 + .52f; var up = new Vector3(MathF.Cos(a), MathF.Sin(a), 0); b.Triangle(up * .004f + new Vector3(0, 0, .02f), up * .021f + new Vector3(0, 0, .025f), up * .021f + new Vector3(0, 0, .055f)).Triangle(up * .004f + new Vector3(0, 0, .02f), up * .021f + new Vector3(0, 0, .055f), up * .004f + new Vector3(0, 0, .13f)); }
    });
    /// <summary>A shield, round or in the long shape of a rider. Paint it in one colour, or in two with a cross.</summary>
    public static Mesh Shield(Color? color = null, bool round = false, Color? cross = null, float size = 1) => Once($"shield {color} {round} {cross} {size}", b =>
    {
        var paint = Surfaces.Paint(color ?? "#7d2323", wear: .35f, dirt: .25f); var second = cross is { } c ? Surfaces.Paint(c, wear: .35f, dirt: .25f) : paint; b.Place = Matrix4x4.CreateScale(size);
        // Half its width at a height, and how far it bows back towards its sides
        float high = round ? .39f : .36f, low = round ? -.39f : -.62f;
        float Wide(float y) => round ? MathF.Sqrt(Math.Max(0, .39f * .39f - y * y)) : y > .3f ? .285f * MathF.Sqrt(Math.Max(0, 1 - (y - .3f) * (y - .3f) / .0144f * .3f)) : .285f * MathF.Sqrt(Math.Max(0, 1 - MathF.Pow((.3f - y) / .92f, 2.2f)));
        Vector3 At(float x, float y) => new(x, y, round ? .055f * (1 - (x * x + y * y) / .152f) : .075f - x * x * 1.1f - (y + .1f) * (y + .1f) * .06f);
        const int cols = 16, rows = 24; float band = .034f;
        void Face(Material m, float from, float to, float y0, float y1, float lift)
        {
            b.Part(m); int nx = Math.Max(2, (int)((to - from) / 2 * cols)), ny = Math.Max(3, (int)((y1 - y0) / (high - low) * rows));
            for (int s = 0; s < 2; ++s) b.Grid(nx, ny, (x, y) => { float yy = Maths.Lerp(y0, y1, y / (float)ny), w = Wide(yy) - .004f, xx = Math.Clamp(Maths.Lerp(from, to, x / (float)nx), -1, 1); var p = At(Math.Abs(to - from) < 1 ? Math.Clamp(xx, -w, w) : xx * w, yy); return s == 0 ? (p with { X = -p.X } + new Vector3(0, 0, lift)) : p - new Vector3(0, 0, .011f + lift); });
        }
        Face(paint, -1, 1, low + .002f, high - .002f, 0);
        if (cross != null) { Face(second, -band, band, low + .004f, high - .004f, .0016f); b.Part(second); for (int s = 0; s < 1; ++s) b.Grid(cols, 3, (x, y) => { float yy = Maths.Lerp(-band, band, y / 3f) + .06f, w = Wide(yy) - .004f; var p = At((1 - x * 2f / cols) * w, yy); return p + new Vector3(0, 0, .0022f); }); }
        var edge = new List<Vector3>(); for (int i = 0; i <= 56; ++i) { float a = i * MathF.Tau / 56, y = (high + low) / 2 + MathF.Cos(a) * (high - low) / 2; edge.Add(At(MathF.Sin(a) >= 0 ? Wide(y) : -Wide(y), y) - new Vector3(0, 0, .005f)); }
        b.Part(iron).Tube(edge, _ => .0105f, 8, false);
        var middle = At(0, round ? 0 : .06f); b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(middle) * Matrix4x4.CreateScale(size);
        float boss = round ? .085f : .06f; b.Lathe(default, [new(0, boss * .75f), new(boss * .35f, boss * .7f), new(boss * .7f, boss * .42f), new(boss * .86f, boss * .1f), new(boss * 1.25f, boss * .06f), new(boss * 1.3f, -.004f)], 20);
        for (int i = 0; i < 6; ++i) b.Ball(new Vector3(MathF.Cos(i * MathF.PI / 3), 0, MathF.Sin(i * MathF.PI / 3)) * boss * 1.1f + new Vector3(0, boss * .06f, 0), .006f, 6);
        b.Place = Matrix4x4.Identity;
    });

    static void Shaft(MeshBuilder b, float low, float top, float radius) => b.Lathe(default, [new(0, top + radius * .3f), new(radius * .8f, top + radius * .15f), new(radius, top - radius * .4f), new(radius * 1.06f, (low + top) / 2), new(radius * 1.04f, low + radius), new(radius * .8f, low), new(0, low)], 12);
    /// <summary>A strip wound around a handle, so it has ridges to catch the light.</summary>
    static void Wrap(MeshBuilder b, float low, float top, float under, float over)
    {
        int turns = Math.Max(3, (int)((top - low) / .0105f)); var p = new List<Vector2> { new(0, top) };
        for (int i = 0; i < turns; ++i) { float a = 1 - i / (float)turns, y0 = Maths.Lerp(low, top, a), y1 = Maths.Lerp(low, top, a - 1f / turns), r = Maths.Lerp(under, over, a); p.Add(new(r * .93f, y0)); p.Add(new(r, Maths.Lerp(y0, y1, .3f))); p.Add(new(r, Maths.Lerp(y0, y1, .75f))); }
        p.Add(new(under * .93f, low)); p.Add(new(0, low)); b.Lathe(default, p, 12);
    }
}
