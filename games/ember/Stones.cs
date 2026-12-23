/// <summary>Builds masonry out of single stones, each with its own size, tone and worn edges, so that a wall is broken where its stones are missing and not only in a picture on it.
/// Everything is added in the space of At; Make turns it into one solid thing.</summary>
sealed class Mason(uint seed)
{
    public static readonly Material Stone = new Material(Color.White, .9f) { Surface = "Masonry", Stuff = Stuff.Stone, VertexColors = true }.With(0, Scan.Rock).With(1, Scan.Concrete);
    readonly MeshBuilder look = new() { Detail = true }, solid = new(), snow = new() { Detail = true }, cast = new();
    /// <summary>Single stones that throw their own shadow. Walls throw one as a whole, which costs a hundredth.</summary>
    public bool Casts; readonly Rng dice = new(seed);
    public Color Tone = "#807a73"; public float Wear = 1;
    /// <summary>Where the next parts go: x along a wall, y up, z out of it.</summary>
    public Matrix4x4 At { get => look.Place; set { look.Place = value; solid.Place = value; snow.Place = value; cast.Place = value; } }
    public Mason Move(Vector3 to, float yaw = 0) { At = Matrix4x4.CreateFromQuaternion(Maths.Yaw(yaw)) * Matrix4x4.CreateTranslation(to); return this; }
    public Rng Dice => dice;

    // ---- one stone
    const int Bottom = 4, Inner = 16; // faces nobody sees
    /// <summary>Six-sided, with whatever corners: bit 1 of the number is x, 2 is y, 4 is z.</summary>
    void Hewn(Span<Vector3> c, float edge, int hidden = 0)
    {
        if (Casts) Hull(c);
        float tone = dice.Range(.66f, 1.22f) * (dice.Chance(.06f) ? 1.35f : 1); look.Tint = new Color(Tone.R * tone * dice.Range(.97f, 1.04f), Tone.G * tone, Tone.B * tone * dice.Range(.94f, 1.05f)); var middle = Vector3.Zero; foreach (var p in c) middle += p / 8; Span<int> at = stackalloc int[48];
        for (int f = 0; f < 6; ++f)
        {
            if ((hidden & 1 << f) != 0) continue; int axis = f >> 1, side = (f & 1) << axis, u = 1 << (axis + 1) % 3, v = 1 << (axis + 2) % 3; Vector3 a = c[side], b = c[side | u], d = c[side | v], e = c[side | u | v], n = Vector3.Cross(e - a, d - b).Unit(); if (Vector3.Dot(n, (a + e) / 2 - middle) < 0) n = -n;
            foreach (int k in (ReadOnlySpan<int>)[side, side | u, side | v, side | u | v]) at[f * 8 + k] = look.Vertex(c[k] + ((c[k ^ u] - c[k]).Unit() + (c[k ^ v] - c[k]).Unit()) * edge * (.7f + .6f * Hash(k)), n, default);
            Four(at[f * 8 + side], at[f * 8 + (side | u)], at[f * 8 + (side | u | v)], at[f * 8 + (side | v)], n);
        }
        // Broken edges and corners between the faces
        for (int axis = 0; axis < 3; ++axis) for (int k = 0; k < 4; ++k)
        {
            int u = (axis + 1) % 3, v = (axis + 2) % 3, i = (k & 1) << u | (k >> 1) << v, j = i | 1 << axis, f = u * 2 + (k & 1), g = v * 2 + (k >> 1); if ((hidden & (1 << f | 1 << g)) != 0) continue;
            Four(at[f * 8 + i], at[f * 8 + j], at[g * 8 + j], at[g * 8 + i], (c[i] + c[j]) / 2 - middle);
        }
        for (int k = 0; k < 8; ++k) { int f = k & 1, g = 2 + (k >> 1 & 1), h = 4 + (k >> 2); if ((hidden & (1 << f | 1 << g | 1 << h)) == 0) Three(at[f * 8 + k], at[g * 8 + k], at[h * 8 + k], c[k] - middle); }
    }
    void Hull(Span<Vector3> c)
    {
        var middle = Vector3.Zero; foreach (var p in c) middle += p / 8; int first = cast.Positions.Count; foreach (var p in c) cast.Vertex(Vector3.Lerp(p, middle, .05f), (p - middle).Unit(Vector3.UnitY), default);
        foreach (var (a, b, d, e) in ((int, int, int, int)[])[(0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)]) cast.Triangle(first + a, first + b, first + d).Triangle(first + a, first + d, first + e);
    }
    /// <summary>A box nobody walks through, with the shadow of what is seen there.</summary>
    void Firm(Vector3 at, Vector3 size, float slim = .09f) { solid.Box(at, size); cast.Box(at, size - new Vector3(slim, 0, slim)); }
    Color Dark(float k) => new(Tone.R * k, Tone.G * k, Tone.B * k);
    static float Hash(int i) => i * .37f % 1;
    Vector3 P(int i) => look.Positions[i];
    void Three(int a, int b, int c, Vector3 way) { way = Vector3.TransformNormal(way, look.Place); if (Vector3.Dot(Vector3.Cross(P(c) - P(a), P(b) - P(a)), way) > 0) look.Triangle(a, b, c); else look.Triangle(a, c, b); }
    void Four(int a, int b, int c, int d, Vector3 way) { Three(a, b, c, way); Three(a, c, d, way); }
    /// <summary>A block with its middle at a place.</summary>
    public void Block(Vector3 at, Vector3 size, float rough = 1, int hidden = 0, Quaternion? turn = null)
    {
        Span<Vector3> c = stackalloc Vector3[8]; var h = size / 2; float r = MathF.Min(.018f, size.Y * .06f) * rough * Wear; for (int i = 0; i < 8; ++i) { var p = new Vector3((i & 1) == 0 ? -h.X : h.X, (i & 2) == 0 ? -h.Y : h.Y, (i & 4) == 0 ? -h.Z : h.Z) + new Vector3(dice.Range(-r, r), dice.Range(-r, r), dice.Range(-r, r)); c[i] = at + (turn is { } q ? Vector3.Transform(p, q) : p); }
        Hewn(c, MathF.Min(dice.Range(.014f, .034f) * Wear, MathF.Min(size.X, MathF.Min(size.Y, size.Z)) * .2f), hidden);
    }
    /// <summary>Something one cannot walk through and that is not drawn.</summary>
    public void Solid(Vector3 at, Vector3 size, bool shade = true) { if (shade) Firm(at, size); else solid.Box(at, size); }

    // ---- walls
    /// <summary>A wall in x from 0 to length, centred on z = 0. top says how high it still stands at a place, open where its doors and windows are.</summary>
    public void Wall(float length, float thick, Func<float, float> top, Func<float, float, bool>? open = null, float course = .34f, float stone = .66f, float from = 0)
    {
        Casts = false;
        float most = 0; for (float x = 0; x <= length; x += .25f) most = MathF.Max(most, top(x)); float leaf = MathF.Min(thick * .5f, .3f); bool single = thick <= .5f; if (single) leaf = thick; int row = 0; List<Vector2> below = [], now = []; float level = from;
        for (float y = from; y < most;)
        {
            float h = course * dice.Range(.82f, 1.2f), middle = y + h / 2; float start = -1;
            for (float x = 0; ; x += .08f)
            {
                bool stands = x <= length && middle < top(x) && !(open?.Invoke(x, middle) ?? false);
                if (stands && start < 0) start = x; if (stands || start < 0) { if (x > length) break; continue; }
                float end = MathF.Min(x, length), wide = end - start; if (wide > .15f) Row(start, end, y, h, row); start = -1; if (x > length) break;
            }
            Cover(); (below, now) = (now, below); now.Clear(); y += h; level = y; ++row;
        }
        Cover();
        // Snow lies wherever no stone lies on the row below
        void Cover()
        {
            foreach (var r in below) { float x = r.X; foreach (var n in now) { if (n.Y < x || n.X > r.Y) continue; Snow(x, n.X, level, thick); x = MathF.Max(x, n.Y); } Snow(x, r.Y, level, thick); }
        }
        void Row(float a, float b, float y, float h, int row)
        {
            now.Add(new(a, b)); look.Tint = Dark(.42f); look.Box(new((a + b) / 2, y + h / 2, 0), new(b - a - .1f, h, thick - .09f)); Firm(new((a + b) / 2, y + h / 2, 0), new(b - a, h, thick));
            foreach (int side in single ? (ReadOnlySpan<int>)[1] : [1, -1]) for (float x = a; x < b - .01f;)
            {
                float w = stone * dice.Range(.6f, 1.45f); if (x == a && (row & 1) == 1) w *= .55f; if (b - x - w < stone * .4f) w = b - x; float bulge = dice.Range(-.012f, .022f) * Wear;
                Block(new(x + w / 2, y + h / 2, single ? 0 : side * (thick / 2 - leaf / 2 + bulge)), new(w - .012f, h - .012f, leaf), 1, 1 << 2 | (single ? 0 : side > 0 ? 1 << 4 : 1 << 5)); x += w;
            }
        }
    }
    /// <summary>A cushion of snow on top of a wall, round at its ends and hanging over a little.</summary>
    void Snow(float a, float b, float y, float thick)
    {
        float wide = b - a; if (wide < .14f) return; const int across = 7; int n = Math.Max(4, (int)(wide / .13f)); float most = MathF.Min(.2f, wide * .3f) * dice.Range(.75f, 1.15f), half = thick / 2 + .035f, seed = dice.Range(0f, 90f); int first = snow.Positions.Count;
        for (int i = 0; i <= n; ++i) for (int j = 0; j <= across; ++j)
        {
            float u = i / (float)n * 2 - 1, v = j / (float)across * 2 - 1, x = a + (u + 1) / 2 * wide, ends = MathF.Min(1, MathF.Min(x - a, b - x) / .22f), end = MathF.Sqrt(1 - (1 - ends) * (1 - ends)), side = MathF.Sqrt(MathF.Max(0, 1 - v * v * v * v)), rough = Noise.Fbm(x * 1.6f + seed, v * .6f + seed, 3);
            float h = most * end * side * (1 + rough * .8f) - .035f * (1 - side * end); snow.Vertex(new(x + u * .02f, y + h, v * (half + .03f * Noise.Fbm(x * 2.3f, seed + v, 2))), Vector3.UnitY, new(x, v));
        }
        Sheet(first, n, across + 1);
    }
    /// <summary>Snow the wind has left at the foot of a wall: high at the wall, running out over the ground.</summary>
    public void Drift(Vector3 from, Vector3 to, float high = .5f, float reach = 1.5f)
    {
        var way = to - from; float length = way.Length(); way /= length; var away = new Vector3(-way.Z, 0, way.X); const int across = 9; int n = Math.Max(4, (int)(length / .25f)), first = snow.Positions.Count; float seed = dice.Range(0f, 90f);
        for (int i = 0; i <= n; ++i) for (int j = 0; j <= across; ++j)
        {
            float x = length * i / n, v = j / (float)across, amount = Maths.Clamp01(.55f + Noise.Fbm(x * .33f + seed, seed, 3) * 1.1f) * MathF.Min(1, MathF.Min(x, length - x) / .9f), out_ = v * reach * (.5f + amount * .7f);
            snow.Vertex(from + way * x + away * out_ + Vector3.UnitY * (high * amount * MathF.Pow(1 - v, 2.1f) * (1 + .25f * Noise.Fbm(x * 1.1f, v * 3 + seed, 2)) - .05f * v), Vector3.UnitY, new(x, v));
        }
        Sheet(first, n, across + 1);
    }
    /// <summary>Joins rows of points to a smooth sheet that looks up.</summary>
    void Sheet(int first, int rows, int wide)
    {
        for (int i = 0; i <= rows; ++i) for (int j = 0; j < wide; ++j) { Vector3 At(int r, int c) => snow.Positions[first + Math.Clamp(r, 0, rows) * wide + Math.Clamp(c, 0, wide - 1)]; var n = Vector3.Cross(At(i, j + 1) - At(i, j - 1), At(i + 1, j) - At(i - 1, j)).Unit(Vector3.UnitY); snow.Normals[first + i * wide + j] = n.Y < 0 ? -n : n; }
        bool turn = Vector3.Cross(snow.Positions[first + 1] - snow.Positions[first], snow.Positions[first + wide] - snow.Positions[first]).Y > 0;
        for (int i = 0; i < rows; ++i) for (int j = 0; j < wide - 1; ++j) { int a = first + i * wide + j, b = a + 1, c = a + wide, d = c + 1; if (turn) snow.Triangle(a, c, b).Triangle(b, c, d); else snow.Triangle(a, b, c).Triangle(b, d, c); }
    }
    static readonly Material White = Surfaces.Snow(), Plain = new("#808080") { TwoSided = true };
    /// <summary>The upper edge of a wall that has fallen in: from one height to another, with teeth.</summary>
    public Func<float, float> Ruin(float length, params float[] heights) { float a = dice.Range(0f, 99f); return x => { float k = Maths.Clamp01(x / length) * (heights.Length - 1); int i = Math.Min((int)k, heights.Length - 2); float h = Maths.Lerp(heights[i], heights[i + 1], Maths.Smooth(0, 1, k - i)); return h + Noise.Fbm(x * .4f + a, a, 3) * 1.1f + Noise.Fbm(x * 1.7f, a + 7, 2) * .5f; }; }

    // ---- arches. rise is as much as half the width for a round one, more for a pointed one
    /// <summary>What a wall leaves free. under is how far its edge lies beneath the stones of the arch.</summary>
    public static Func<float, float, bool> Opening(float x, float width, float spring, float rise, float under = 0) { float w = width / 2, r = (w * w + rise * rise) / (2 * w) + under; w += under; return (px, y) => { float d = MathF.Abs(px - x); if (d >= w || y < 0) return false; if (y < spring) return true; float dx = d + r - w, dy = y - spring; return dx * dx + dy * dy < r * r; }; }
    /// <summary>The ring of wedges over an opening of a wall, and with legs its frame down to the ground.</summary>
    public void Arch(float x, float width, float spring, float rise, float thick, float ring = .38f, bool legs = true, float from = 0, float to = 1)
    { Casts = true;
        float w = width / 2, r = (w * w + rise * rise) / (2 * w), full = MathF.Atan2(rise, r - w); int n = Math.Max(2, (int)(full * r / .34f)); Span<Vector3> c = stackalloc Vector3[8]; if (full <= 0) full = MathF.PI / 2;
        for (int side = -1; side <= 1; side += 2) for (int i = 0; i < n; ++i)
        {
            float share = side < 0 ? (i + .5f) / n / 2 : 1 - (i + .5f) / n / 2; if (share < from || share > to) continue; float a0 = full * i / n + .003f, a1 = full * (i + 1) / n - .003f, z = thick / 2 + dice.Range(.03f, .06f), outer = r + ring * dice.Range(.96f, 1.05f);
            for (int k = 0; k < 8; ++k) { float a = (k & 1) == 0 ? a0 : a1, q = (k & 2) == 0 ? r : outer, px = q * MathF.Cos(a) - (r - w), py = q * MathF.Sin(a); if (px < 0) { py += px * MathF.Tan(MathF.PI / 2 - a) * 0; px = 0; } c[k] = new(x + side * px, spring + py, (k & 4) == 0 ? -z : z); }
            Hewn(c, .022f); var mid = (c[0] + c[7]) / 2; solid.Box(mid, new(MathF.Abs(c[0].X - c[7].X) + .05f, MathF.Abs(c[0].Y - c[7].Y) + .05f, thick));
        }
        if (!legs) return; for (int side = -1; side <= 1; side += 2) for (float y = 0; y < spring - .05f;) { float h = MathF.Min(spring - y, .42f * dice.Range(.85f, 1.2f)); if (spring - y - h < .12f) h = spring - y; Block(new(x + side * (w + ring / 2), y + h / 2, 0), new(ring + .01f, h - .01f, thick + .1f)); y += h; }
    }
    /// <summary>Stones on top of each other: the side of a window, or the bar in the middle of it.</summary>
    public void Post(float x, float from, float to, float wide, float deep) { Casts = true; for (float y = from; y < to - .05f;) { float h = MathF.Min(to - y, .44f * dice.Range(.85f, 1.25f)); if (to - y - h < .14f) h = to - y; Block(new(x, y + h / 2, 0), new(wide, h - .01f, deep), .6f); y += h; } }
    /// <summary>A full circle of wedges that stands upright, for a round window.</summary>
    public void Ring(float radius, float wide, float deep, int count, Vector3 middle = default)
    { Casts = true;
        Span<Vector3> c = stackalloc Vector3[8]; for (int i = 0; i < count; ++i) { float a0 = i * 6.2832f / count, a1 = (i + 1) * 6.2832f / count - .004f / radius; for (int k = 0; k < 8; ++k) { float a = (k & 1) == 0 ? a0 : a1, r = (k & 2) == 0 ? radius - wide / 2 : radius + wide / 2; c[k] = middle + new Vector3(MathF.Cos(a) * r, MathF.Sin(a) * r, (k & 4) == 0 ? -deep / 2 : deep / 2); } Hewn(c, MathF.Min(.02f, wide * .16f)); }
    }
    public void Spoke(Vector3 from, Vector3 to, float wide, float deep) { Casts = true; var way = (to - from).Unit(); Block((from + to) / 2, new(Vector3.Distance(from, to), wide, deep), .5f, 0, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(way.Y, way.X))); }
    /// <summary>A round shaft with a base and a capital that spreads to a square.</summary>
    public void Column(Vector3 at, float radius, float height, bool broken = false)
    {
        Casts = false;
        float tone = dice.Range(.9f, 1.1f); look.Tint = Dark(tone); var foot = at + Vector3.UnitY * .1f; Block(at + Vector3.UnitY * .09f, new(radius * 2.9f, .18f, radius * 2.9f)); look.Tint = Dark(tone);
        float r = radius, top = broken ? height : height - r * 2.1f; var line = new List<Vector2>(); if (broken) line.Add(new(0, top - .08f)); line.Add(new(broken ? r * .9f : r, top));
        for (float y = top - .7f; y > r * 1.4f + .3f; y -= .7f) { line.Add(new(r * 1.004f, y + .012f)); line.Add(new(r * .965f, y)); line.Add(new(r * 1.004f, y - .012f)); }
        line.AddRange([new(r, r + .2f), new(r * 1.12f, r * .8f + .18f), new(r * 1.12f, r * .66f + .18f), new(r * 1.02f, r * .5f + .18f), new(r * 1.34f, r * .3f + .18f), new(r * 1.38f, .18f)]); look.Lathe(at, line, 22); solid.Cylinder(at + Vector3.UnitY * height / 2, r * 1.1f, r * 1.1f, height, 10); cast.Cylinder(at + Vector3.UnitY * height / 2, r * .92f, r * .92f, height, 10);
        if (broken) return; look.Lathe(at, [new(r * 1.5f, height - .2f), new(r * 1.42f, height - r * .7f), new(r * 1.12f, height - r * 1.5f), new(r * 1.2f, height - r * 1.85f), new(r * 1.16f, height - r * 2f), new(r * .98f, height - r * 2.12f)], 22); Block(at + Vector3.UnitY * (height - .1f), new(r * 3.2f, .2f, r * 3.2f));
    }
    /// <summary>Stones one after the other along a curve: the ribs of a vault, a sill, a string course.</summary>
    public void Rib(Vector3 a, Vector3 b, Vector3 c, float size, float from = 0, float to = 1)
    { Casts = true;
        Vector3 On(float t) => Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t); int n = Math.Max(2, (int)((Vector3.Distance(a, b) + Vector3.Distance(b, c)) * .9f / (size * 1.5f)));
        for (int i = 0; i < n; ++i) { float t0 = (float)i / n, t1 = (i + 1f) / n; if (t0 < from || t1 > to) continue; var (p, q) = (On(t0), On(t1)); Block((p + q) / 2, new(size, size * 1.2f, Vector3.Distance(p, q) + size * .12f), 1, 0, Maths.Look((q - p).Unit())); }
    }

    // ---- under foot
    /// <summary>Slabs between two corners, a little uneven, with some missing.</summary>
    public void Floor(Vector2 from, Vector2 to, float y, Func<float, float, bool>? skip = null, float slab = .95f, float gone = .05f)
    {
        Casts = false;
        for (float z = from.Y; z < to.Y - .05f;)
        {
            float d = MathF.Min(to.Y - z, slab * dice.Range(.7f, 1.05f)); if (to.Y - z - d < .3f) d = to.Y - z; for (float x = from.X; x < to.X - .05f;) { float w = MathF.Min(to.X - x, slab * dice.Range(.8f, 1.7f)); if (to.X - x - w < .35f) w = to.X - x; if (dice.Value > gone && !(skip?.Invoke(x + w / 2, z + d / 2) ?? false)) Block(new(x + w / 2, y - .09f + dice.Range(-.014f, .012f), z + d / 2), new(w - .025f, .18f, d - .025f), .8f, 1 << 2, Maths.Angles(dice.Range(-.5f, .5f), dice.Range(-.6f, .6f), dice.Range(-.5f, .5f))); x += w; }
            z += d;
        }
    }
    /// <summary>Steps up along +z from a place, as many as the height needs. Returns how far they reach.</summary>
    public float Steps(Vector3 at, float width, float height, float deep = .36f)
    {
        Casts = false;
        int n = Math.Max(1, (int)MathF.Round(height / .17f)); float h = height / n; for (int i = 0; i < n; ++i) for (float x = -width / 2; x < width / 2 - .05f;) { float w = MathF.Min(width / 2 - x, 1.5f * dice.Range(.7f, 1.3f)); if (width / 2 - x - w < .4f) w = width / 2 - x; Block(at + new Vector3(x + w / 2, h * (i + 1) - .25f, deep * (i + .5f) + .1f), new(w - .012f, .5f, deep + .2f), .7f, 1 << 2); x += w; }
        for (int i = 0; i < n; ++i) Firm(at + new Vector3(0, h * (i + 1) - .4f, deep * (i + .5f)), new(width, .8f, deep), 0); return n * deep;
    }
    /// <summary>What fell down: stones lying about, more of them near the middle.</summary>
    public void Rubble(Vector3 at, float reach, int count, Func<Vector3, float>? ground = null, float size = 1)
    { Casts = true;
        for (int i = 0; i < count; ++i) { float far = MathF.Pow(dice.Value, .8f), turn = dice.Range(0f, 6.28f), big = Maths.Lerp(1.1f, .45f, far) * dice.Range(.6f, 1.2f) * size; var p = at + new Vector3(MathF.Sin(turn), 0, MathF.Cos(turn)) * far * reach; if (ground != null) p.Y = ground(p); p.Y += (1 - far) * dice.Range(0f, .5f) * size + big * .08f; var s = new Vector3(.62f, .34f, .36f) * big; Block(p, s, 1.6f, 0, Maths.Angles(dice.Range(-26f, 26f), dice.Range(0f, 360f), dice.Range(-26f, 26f))); if (big > .8f) solid.Box(p, new(s.X * .7f, s.Y, s.X * .7f)); }
    }

    public Node Make(string name)
    {
        var n = World.Spawn(name); if (look.Positions.Count > 0) { var mesh = look.Create(); mesh.SetMaterial(Stone); n.Add<MeshView>(v => { v.Mesh = mesh; v.Shadows = false; }); if (cast.Positions.Count > 0) { var hull = cast.Create(); hull.SetMaterial(Plain); n.Spawn("Shadow").Add<MeshView>(v => { v.Mesh = hull; v.OnlyShadow = true; }); } } if (snow.Positions.Count > 0) { var white = snow.Create(); white.SetMaterial(White); n.Spawn("Snow").Add<MeshView>(v => v.Mesh = white); } if (solid.Positions.Count > 0) { var points = solid.Positions.ToArray(); var index = solid.Indices.ToArray(); n.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes.Add(Shape.Exact(points, index).Material((int)Stuff.Stone)); }); }
        return n;
    }
}
