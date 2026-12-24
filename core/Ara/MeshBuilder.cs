namespace Ara;

/// <summary>Builds meshes from code. Triangles run counter-clockwise seen from outside. UVs of the ready-made shapes are in metres.</summary>
public sealed unsafe class MeshBuilder
{
    public readonly List<Vector3> Positions = [], Normals = [];
    public readonly List<Vector2> Uvs = [], Uvs2 = [];
    public readonly List<uint> Colors = [], Indices = [];
    public readonly List<byte> Sway = [];
    readonly List<(int first, Material? material)> parts = [(0, null)];
    /// <summary>Applied to everything added from now on.</summary>
    public Matrix4x4 Place { get; set; } = Matrix4x4.Identity;
    /// <summary>Colour of what is added from now on, on top of its material. A material with a surface function decides itself what it does with it.</summary>
    public Color Tint { get; set; } = Color.White;
    /// <summary>How much wind moves what is added from now on, 0..1.</summary>
    public float Wind { get; set; }
    bool colored, swaying;
    /// <summary>Build smaller versions for distant views.</summary>
    public bool Detail { get; set; } = true;
    /// <summary>Everything added from now on is the next lighter version of the whole mesh, for distant views. Add the same parts in the same order.</summary>
    public MeshBuilder Lighter() { levels.Add(parts.Count); parts.Add((Indices.Count, null)); return this; }
    readonly List<int> levels = [];
    /// <summary>Keep the outer edge in the smaller versions, so neighbouring tiles always meet.</summary>
    public bool Borders { get; set; }
    /// <summary>Allow Replace every frame.</summary>
    public bool Dynamic { get; set; }

    /// <summary>Triangles added from now on use another material.</summary>
    public MeshBuilder Part(Material material)
    {
        if (parts[^1].first == Indices.Count) parts.RemoveAt(parts.Count - 1);
        if (parts.Count == 0 || parts[^1].material != material || levels.Count > 0) parts.Add((Indices.Count, material));
        return this;
    }
    public int Vertex(Vector3 position, Vector3 normal, Vector2 uv)
    {
        Positions.Add(Vector3.Transform(position, Place));
        Normals.Add(Vector3.TransformNormal(normal, Place).Unit(Vector3.UnitY));
        Uvs.Add(uv);
        Colors.Add(Tint.Bytes); if (Tint != Color.White) { colored = true; Tinted(parts[^1].material); }
        Sway.Add((byte)(Math.Clamp(Wind, 0, 1) * 255)); swaying |= Wind > 0;
        return Positions.Count - 1;
    }
    /// <summary>A plain material shows the colours of a mesh that has some.</summary>
    internal static void Tinted(Material? m) { if (m is { Surface: null, VertexColors: false }) m.VertexColors = true; }
    /// <summary>Points that are ready, for meshes made in bulk.</summary>
    internal void Take(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<uint> colors, List<uint> index, List<byte>? sway = null)
    {
        uint first = (uint)Positions.Count; Positions.AddRange(positions); Normals.AddRange(normals); Uvs.AddRange(uvs); Colors.AddRange(colors); colored = true;
        if (first == 0) Indices.AddRange(index); else foreach (var i in index) Indices.Add(i + first);
        if (sway != null) { Sway.AddRange(sway); swaying = true; } else Sway.AddRange(Enumerable.Repeat((byte)0, positions.Count));
    }
    public MeshBuilder Triangle(int a, int b, int c) { Indices.Add((uint)a); Indices.Add((uint)b); Indices.Add((uint)c); return this; }
    public MeshBuilder Triangle(Vector3 a, Vector3 b, Vector3 c)
    {
        var n = Vector3.Cross(c - a, b - a).Unit();
        return Triangle(Vertex(a, n, new(a.X, a.Z)), Vertex(b, n, new(b.X, b.Z)), Vertex(c, n, new(c.X, c.Z)));
    }
    /// <summary>A flat rectangle. right and up are its edges as the viewer sees them.</summary>
    public MeshBuilder Quad(Vector3 corner, Vector3 right, Vector3 up, Vector2? uv = null)
    {
        var n = Vector3.Cross(up, right).Unit();
        var size = uv ?? new(right.Length(), up.Length());
        int a = Vertex(corner, n, new(0, size.Y)), b = Vertex(corner + up, n, new(0, 0)), c = Vertex(corner + up + right, n, new(size.X, 0)), d = Vertex(corner + right, n, new(size.X, size.Y));
        return Triangle(a, d, c).Triangle(a, c, b);
    }
    public MeshBuilder Box(Vector3 center, Vector3 size)
    {
        var h = size / 2;
        Vector3 x = new(size.X, 0, 0), y = new(0, size.Y, 0), z = new(0, 0, size.Z);
        Quad(center + new Vector3(-h.X, -h.Y, -h.Z), x, y);
        Quad(center + new Vector3(h.X, -h.Y, h.Z), -x, y);
        Quad(center + new Vector3(h.X, -h.Y, -h.Z), z, y);
        Quad(center + new Vector3(-h.X, -h.Y, h.Z), -z, y);
        Quad(center + new Vector3(-h.X, h.Y, -h.Z), x, z);
        Quad(center + new Vector3(-h.X, -h.Y, h.Z), x, -z);
        return this;
    }
    public MeshBuilder RoundBox(Vector3 center, Vector3 size, float radius, int steps = 3)
    {
        radius = MathF.Min(radius, MathF.Min(size.X, MathF.Min(size.Y, size.Z)) / 2);
        var inner = size / 2 - new Vector3(radius);
        int n = steps * 2 + 2;
        // Each face is a grid whose outer cells wrap around the edge.
        void Face(Vector3 right, Vector3 up, Vector3 outward)
        {
            float hr = MathF.Abs(Vector3.Dot(size / 2, Vector3.Abs(right))), hu = MathF.Abs(Vector3.Dot(size / 2, Vector3.Abs(up)));
            int first = Positions.Count;
            (float flat, float bend) At(int i) => i <= steps ? (-1, -MathF.PI / 4 * (1 - i / (float)steps)) : (1, MathF.PI / 4 * ((i - steps - 1) / (float)steps));
            for (int j = 0; j < n; ++j) for (int i = 0; i < n; ++i)
            {
                var (sx, ax) = At(i); var (sy, ay) = At(j);
                var normal = (outward + right * MathF.Tan(ax) + up * MathF.Tan(ay)).Unit();
                var core = inner * (Vector3.Abs(right) * sx * Sign(right) + Vector3.Abs(up) * sy * Sign(up) + outward);
                var p = center + core + normal * radius;
                Vertex(p, normal, new(Vector3.Dot(p - center, right) + hr, hu - Vector3.Dot(p - center, up)));
            }
            for (int j = 0; j < n - 1; ++j) for (int i = 0; i < n - 1; ++i) { int a = first + j * n + i; Triangle(a, a + 1, a + n + 1).Triangle(a, a + n + 1, a + n); }
        }
        static float Sign(Vector3 v) => v.X + v.Y + v.Z;
        Face(Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ); Face(-Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        Face(Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX); Face(-Vector3.UnitZ, Vector3.UnitY, -Vector3.UnitX);
        Face(Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY); Face(Vector3.UnitX, -Vector3.UnitZ, -Vector3.UnitY);
        return this;
    }
    /// <summary>Connects rows of vertices. Row count and length must match what was just added.</summary>
    void Weave(int first, int rows, int columns)
    {
        for (int j = 0; j < rows - 1; ++j) for (int i = 0; i < columns - 1; ++i) { int a = first + j * columns + i; Triangle(a, a + columns + 1, a + 1).Triangle(a, a + columns, a + columns + 1); }
    }
    /// <summary>Spin a profile around the Y axis. Points are (radius, height) from the top down.</summary>
    public MeshBuilder Lathe(Vector3 center, IReadOnlyList<Vector2> profile, int sides = 32, bool smooth = true)
    {
        var points = new List<(Vector2 p, Vector2 n, float v)>();
        float along = 0;
        for (int i = 0; i < profile.Count - 1; ++i)
        {
            var (a, b) = (profile[i], profile[i + 1]);
            var d = b - a; float l = d.Length();
            if (l < 1e-6f) continue;
            var n = new Vector2(-d.Y, d.X) / l;
            points.Add((a, n, along)); points.Add((b, n, along += l));
        }
        if (smooth)
            for (int i = 1; i + 1 < points.Count; i += 2)
                if (Vector2.Dot(points[i].n, points[i + 1].n) > .7f) { var n = Vector2.Normalize(points[i].n + points[i + 1].n); points[i] = points[i] with { n = n }; points[i + 1] = points[i + 1] with { n = n }; }
        float around = profile.Max(p => p.X) * MathF.Tau;
        for (int s = 0; s < points.Count; s += 2)
        {
            int first = Positions.Count;
            for (int k = 0; k < 2; ++k)
                for (int i = 0; i <= sides; ++i)
                {
                    float a = i * MathF.Tau / sides, c = MathF.Cos(a), z = MathF.Sin(a);
                    var (p, n, v) = points[s + k];
                    Vertex(center + new Vector3(c * p.X, p.Y, z * p.X), new(c * n.X, n.Y, z * n.X), new(i * around / sides, v));
                }
            Weave(first, 2, sides + 1);
        }
        return this;
    }
    public MeshBuilder Cylinder(Vector3 center, float bottom, float top, float height, int sides = 24)
    {
        float h = height / 2;
        var profile = new List<Vector2>();
        if (top > 0) profile.Add(new(0, h));
        profile.Add(new(top, h)); profile.Add(new(bottom, -h)); profile.Add(new(0, -h));
        return Lathe(center, profile, sides);
    }
    public MeshBuilder Ball(Vector3 center, float radius, int detail = 24) => Lathe(center, [.. Enumerable.Range(0, detail / 2 + 1).Select(i => { float a = i * MathF.Tau / detail; return new Vector2(MathF.Sin(a), MathF.Cos(a)) * radius; })], detail);
    public MeshBuilder Capsule(Vector3 center, float radius, float height, int sides = 24)
    {
        float h = MathF.Max(0, height / 2 - radius);
        var p = new List<Vector2>();
        int q = Math.Max(4, sides / 4);
        for (int i = 0; i <= q; ++i) { float a = i * MathF.PI / 2 / q; p.Add(new(MathF.Sin(a) * radius, MathF.Cos(a) * radius + h)); }
        for (int i = 0; i <= q; ++i) { float a = i * MathF.PI / 2 / q; p.Add(new(MathF.Cos(a) * radius, -MathF.Sin(a) * radius - h)); }
        return Lathe(center, p, sides);
    }
    /// <summary>A natural stone: a ball split by random planes, then weathered. rough goes from 0 river pebble to 1 broken shard.</summary>
    public MeshBuilder Rock(Vector3 center, float size, int seed, float rough = .5f, int detail = 16)
    {
        var rng = new Rng((ulong)seed * 7919 + 13);
        var cuts = Enumerable.Range(0, 11 + rng.Range(0, 5)).Select(_ => (n: rng.Direction, d: rng.Range(.55f, 1f))).ToArray();
        Vector3 squash = new(rng.Range(.8f, 1.2f), rng.Range(.6f, .95f), rng.Range(.75f, 1.1f));
        Vector3 At(Vector3 way)
        {
            // Soft minimum over the planes rounds the edges between them.
            float sum = 1, sharp = Maths.Lerp(5, 26, rough);
            foreach (var (n, d) in cuts) { float k = Vector3.Dot(way, n) / d; if (k > .2f) sum += MathF.Pow(k, sharp); }
            float r = MathF.Pow(sum, -1 / sharp);
            r *= 1 + (Noise.At(way * 2.3f, seed) * .10f + Noise.At(way * 5.7f, seed + 5) * .045f + Noise.At(way * 13, seed + 9) * .02f) * (.35f + rough);
            return way * squash * r * size * .5f;
        }
        // Six faces of a cube blown up to a ball: even triangles and no poles
        Vector3[] sides = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
        foreach (var side in sides)
        {
            var a = new Vector3(side.Y, side.Z, side.X); var b = Vector3.Cross(side, a);
            int first = Positions.Count;
            for (int y = 0; y <= detail; ++y) for (int x = 0; x <= detail; ++x)
            {
                Vector3 On(float u, float v) => At(Vector3.Normalize(side + a * MathF.Tan((u / detail - .5f) * MathF.PI / 2) + b * MathF.Tan((v / detail - .5f) * MathF.PI / 2)));
                var p = On(x, y);
                var n = Vector3.Cross(On(x + .5f, y) - On(x - .5f, y), On(x, y + .5f) - On(x, y - .5f)).Unit(side);
                Vertex(center + p, n, new(x * size / detail, y * size / detail));
            }
            for (int y = 0; y < detail; ++y) for (int x = 0; x < detail; ++x)
            {
                int i = first + y * (detail + 1) + x;
                Triangle(i, i + detail + 2, i + 1); Triangle(i, i + detail + 1, i + detail + 2);
            }
        }
        return this;
    }
    /// <summary>A ring around the Y axis.</summary>
    public MeshBuilder Torus(Vector3 center, float radius, float thickness, int sides = 32)
    {
        int ring = Math.Max(8, sides / 2), first = Positions.Count;
        for (int j = 0; j <= ring; ++j)
        {
            float b = -j * MathF.Tau / ring;
            for (int i = 0; i <= sides; ++i)
            {
                float a = i * MathF.Tau / sides;
                Vector3 outward = new(MathF.Cos(a), 0, MathF.Sin(a)), n = outward * MathF.Cos(b) + Vector3.UnitY * MathF.Sin(b);
                Vertex(center + outward * radius + n * thickness, n, new(a * radius, -b * thickness));
            }
        }
        Weave(first, ring + 1, sides + 1);
        return this;
    }
    public MeshBuilder Plane(float width, float depth, int cells = 1) => Grid(cells, cells, (x, z) => new((x / (float)cells - .5f) * width, 0, (z / (float)cells - .5f) * depth));
    /// <summary>A sheet of this many squares each way, seen from above. The function gives its corners, with x from 0 to columns and z from 0 to rows, both included. Normals follow the shape.</summary>
    public MeshBuilder Grid(int columns, int rows, Func<int, int, Vector3> point, Func<int, int, Vector2>? uv = null)
    {
        ++columns; ++rows; var p = new Vector3[columns * rows];
        for (int z = 0; z < rows; ++z) for (int x = 0; x < columns; ++x) p[z * columns + x] = point(x, z);
        int first = Positions.Count;
        for (int z = 0; z < rows; ++z) for (int x = 0; x < columns; ++x)
        {
            var dx = p[z * columns + Math.Min(x + 1, columns - 1)] - p[z * columns + Math.Max(x - 1, 0)];
            var dz = p[Math.Min(z + 1, rows - 1) * columns + x] - p[Math.Max(z - 1, 0) * columns + x];
            var at = p[z * columns + x];
            Vertex(at, Vector3.Cross(dz, dx).Unit(Vector3.UnitY), uv?.Invoke(x, z) ?? new(at.X, -at.Z));
        }
        for (int z = 0; z < rows - 1; ++z) for (int x = 0; x < columns - 1; ++x) { int a = first + z * columns + x; Triangle(a, a + 1, a + columns + 1).Triangle(a, a + columns + 1, a + columns); }
        return this;
    }
    /// <summary>A round pipe along a path, with a radius per point.</summary>
    public MeshBuilder Tube(IReadOnlyList<Vector3> path, Func<int, float> radius, int sides = 12, bool caps = true)
    {
        int first = Positions.Count;
        var up = Vector3.UnitY; float along = 0;
        Vector3 Direction(int i) => (path[Math.Min(i + 1, path.Count - 1)] - path[Math.Max(i - 1, 0)]).Unit(Vector3.UnitZ);
        for (int i = 0; i < path.Count; ++i)
        {
            var d = Direction(i);
            if (i == 0) up = MathF.Abs(d.Y) > .9f ? Vector3.UnitX : Vector3.UnitY; else along += Vector3.Distance(path[i], path[i - 1]);
            up = up.Across(d).Unit(Vector3.UnitX); // carried along, so the pipe never twists
            var side = Vector3.Cross(up, d);
            float r = radius(i);
            for (int k = 0; k <= sides; ++k)
            {
                float a = k * MathF.Tau / sides;
                var n = side * MathF.Cos(a) + up * MathF.Sin(a);
                Vertex(path[i] + n * r, n, new(a * MathF.Max(r, .001f), along));
            }
        }
        for (int j = 0; j < path.Count - 1; ++j) for (int i = 0; i < sides; ++i) { int a = first + j * (sides + 1) + i; Triangle(a, a + sides + 1, a + sides + 2).Triangle(a, a + sides + 2, a + 1); }
        if (caps) { Cap(first, sides, path[0], -Direction(0), false); Cap(first + (path.Count - 1) * (sides + 1), sides, path[^1], Direction(path.Count - 1), true); }
        return this;
    }
    void Cap(int ring, int sides, Vector3 center, Vector3 normal, bool end)
    {
        int c = Vertex(center, normal, default);
        int first = Positions.Count;
        for (int i = 0; i <= sides; ++i) { var p = Positions[ring + i]; Positions.Add(p); Normals.Add(Normals[c]); Uvs.Add(new((p - Positions[c]).X, (p - Positions[c]).Y)); Colors.Add(Tint.Bytes); Sway.Add(Sway[ring + i]); }
        for (int i = 0; i < sides; ++i) if (end) Triangle(c, first + i + 1, first + i); else Triangle(c, first + i, first + i + 1);
    }
    /// <summary>Skin over a row of outlines with the same number of corners, for hulls, wings and blades. Faces are flat, so its edges stay sharp, and both ends are closed.
    /// The outlines may turn either way.</summary>
    public MeshBuilder Loft(params IReadOnlyList<Vector3>[] outlines)
    {
        int n = outlines[0].Count; var faces = new List<(Vector3, Vector3, Vector3)>();
        void Face(Vector3 a, Vector3 b, Vector3 c) { if (Vector3.Cross(b - a, c - a).LengthSquared() > 1e-12f) faces.Add((a, b, c)); }
        for (int r = 0; r + 1 < outlines.Length; ++r) for (int i = 0; i < n; ++i)
        {
            Vector3 a = outlines[r][i], b = outlines[r][(i + 1) % n], c = outlines[r + 1][(i + 1) % n], d = outlines[r + 1][i];
            if (Vector3.DistanceSquared(a, c) <= Vector3.DistanceSquared(b, d)) { Face(a, b, c); Face(a, c, d); } else { Face(a, b, d); Face(b, c, d); } // the shorter diagonal bends less
        }
        foreach (int r in (int[])[0, outlines.Length - 1])
        {
            var middle = outlines[r].Aggregate((x, y) => x + y) / n;
            for (int i = 0; i < n; ++i) { var (a, b) = (outlines[r][i], outlines[r][(i + 1) % n]); if (r == 0) Face(middle, b, a); else Face(middle, a, b); }
        }
        float volume = faces.Sum(f => Vector3.Dot(f.Item1, Vector3.Cross(f.Item2, f.Item3)));
        foreach (var (a, b, c) in faces) if (volume < 0) Triangle(a, b, c); else Triangle(a, c, b);
        return this;
    }
    /// <summary>Pull a flat outline in XY, counter-clockwise, along +Z. Corners sharper than 40 degrees stay sharp. Holes go right through: the windows of a wall, the middle of a ring.</summary>
    public MeshBuilder Extrude(IReadOnlyList<Vector2> outline, float depth, params IReadOnlyList<Vector2>[] holes)
    {
        var fill = Triangulate(outline, holes);
        for (int side = 0; side < 2; ++side)
        {
            float z = side == 0 ? 0 : depth;
            var normal = new Vector3(0, 0, side == 0 ? -1 : 1);
            int first = Positions.Count;
            foreach (var p in outline.Concat(holes.SelectMany(h => h))) Vertex(new(p, z), normal, new(p.X, -p.Y));
            for (int i = 0; i < fill.Count; i += 3) if (side == 1) Triangle(first + fill[i], first + fill[i + 2], first + fill[i + 1]); else Triangle(first + fill[i], first + fill[i + 1], first + fill[i + 2]);
        }
        Rim(outline);
        foreach (var h in holes) Rim(Area(h) > 0 ? [.. h.Reverse()] : h);
        return this;

        void Rim(IReadOnlyList<Vector2> edge)
        {
            int n = edge.Count; float along = 0;
            Vector2 Normal(int i) { var d = edge[(i + 1) % n] - edge[i % n]; return Vector2.Normalize(new(d.Y, -d.X)); }
            for (int i = 0; i < n; ++i)
            {
                Vector2 a = edge[i], b = edge[(i + 1) % n], m = Normal(i), before = Normal(i - 1 + n), after = Normal(i + 1);
                Vector2 na = Vector2.Dot(m, before) > .77f ? Vector2.Normalize(m + before) : m, nb = Vector2.Dot(m, after) > .77f ? Vector2.Normalize(m + after) : m;
                float l = Vector2.Distance(a, b);
                int p = Vertex(new(a, 0), new(na, 0), new(along, 0)), q = Vertex(new(b, 0), new(nb, 0), new(along + l, 0)), r = Vertex(new(b, depth), new(nb, 0), new(along + l, depth)), s = Vertex(new(a, depth), new(na, 0), new(along, depth));
                Triangle(p, r, q).Triangle(p, s, r);
                along += l;
            }
        }
    }
    /// <summary>Solid letters for signs, shop fronts, monuments and titles, in any language. They are read from the front (+Z), stand on Y 0 around the middle, with their backs at Z 0.
    /// height is that of a capital letter in metres. Returns how wide the line came out.</summary>
    public float Letters(string text, float height, float depth = .1f, Font? font = null)
    {
        const float px = 64;
        var f = font ?? Font.Bold; var line = Writing.Of(text, f, px);
        var capital = f.Shape('H'); float size = height / (capital.Count > 0 ? capital.Max(r => r.Max(p => p.Y)) : .7f), wide = line.Width / px * size, pen = 0;
        foreach (var l in line.Letters)
        {
            var from = new Vector2((pen + l.x) / px * size - wide / 2, -l.y / px * size); pen += l.advance;
            // It turns to the front with its left side on +X, so outlines run the other way round
            var rings = Font.Shape(l.font, unchecked((uint)l.glyph) | 0x80000000u).Select(r => { List<Vector2> to = [.. r.Select(p => from + p * size).Select(p => new Vector2(-p.X, p.Y))]; if (Area(to) < 0) to.Reverse(); return to; }).Where(r => r.Count > 2 && Area(r) > 1e-9f).ToList();
            // A ring inside of an odd number of others is a hole in the smallest of them
            var around = rings.Select(r => rings.Where(o => o != r && Inside(o, r[0])).ToList()).ToList();
            for (int i = 0; i < rings.Count; ++i) if (around[i].Count % 2 == 0)
                Extrude(rings[i], depth, [.. rings.Where((_, k) => around[k].Count % 2 == 1 && around[k].MinBy(Area) == rings[i])]);
        }
        return wide;
    }
    /// <summary>Square metres, less than 0 when the points run clockwise.</summary>
    static float Area(IReadOnlyList<Vector2> ring) { float a = 0; for (int i = 0; i < ring.Count; ++i) a += Cross(default, ring[i], ring[(i + 1) % ring.Count]); return a / 2; }
    static bool Inside(IReadOnlyList<Vector2> ring, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++) if (ring[i].Y > p.Y != ring[j].Y > p.Y && p.X < (ring[j].X - ring[i].X) * (p.Y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X) inside = !inside;
        return inside;
    }
    static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
    /// <summary>Fill a counter-clockwise outline with triangles, and leave the holes open. The numbers count through the outline and then through the holes, one after the other.</summary>
    public static List<int> Triangulate(IReadOnlyList<Vector2> outline, params IReadOnlyList<Vector2>[] holes)
    {
        Vector2[] at = [.. outline, .. holes.SelectMany(h => h)];
        var left = Enumerable.Range(0, outline.Count).ToList();
        // Cut from every hole to the edge around it, the rightmost first, so that one line runs around everything
        var open = new List<List<int>>(); int start = outline.Count;
        foreach (var h in holes) { var ring = Enumerable.Range(start, h.Count).ToList(); if (Area(h) > 0) ring.Reverse(); open.Add(ring); start += h.Count; }
        open.Sort((a, b) => b.Max(i => at[i].X).CompareTo(a.Max(i => at[i].X)));
        while (open.Count > 0)
        {
            var hole = open[0]; int from = hole.IndexOf(hole.MaxBy(i => at[i].X)); var p = at[hole[from]];
            bool Crosses(List<int> ring, Vector2 q) { for (int i = 0; i < ring.Count; ++i) { Vector2 a = at[ring[i]], b = at[ring[(i + 1) % ring.Count]]; if (a != p && b != p && a != q && b != q && Cross(p, q, a) > 0 != Cross(p, q, b) > 0 && Cross(a, b, p) > 0 != Cross(a, b, q) > 0) return true; } return false; }
            // The corner must be open towards the hole, which matters where an earlier cut passes it twice
            bool Faces(int i) { Vector2 a = at[left[(i + left.Count - 1) % left.Count]], b = at[left[i]], c = at[left[(i + 1) % left.Count]]; return Cross(a, b, c) > 0 ? Cross(a, b, p) >= 0 && Cross(b, c, p) >= 0 : Cross(a, b, p) >= 0 || Cross(b, c, p) >= 0; }
            int to = Enumerable.Range(0, left.Count).OrderBy(i => Vector2.DistanceSquared(at[left[i]], p)).Cast<int?>().FirstOrDefault(i => Faces(i!.Value) && !Crosses(left, at[left[i.Value]]) && !open.Exists(o => Crosses(o, at[left[i.Value]]))) ?? 0;
            left.InsertRange(to + 1, [.. hole[from..], .. hole[..(from + 1)], left[to]]);
            open.RemoveAt(0);
        }
        var result = new List<int>();
        int guard = left.Count * left.Count;
        while (left.Count > 3 && guard-- > 0)
            for (int i = 0; i < left.Count; ++i)
            {
                int ia = left[(i + left.Count - 1) % left.Count], ib = left[i], ic = left[(i + 1) % left.Count]; Vector2 a = at[ia], b = at[ib], c = at[ic];
                if (Cross(a, b, c) <= 0) continue;
                bool clear = true;
                foreach (int k in left) { var p = at[k]; if (p != a && p != b && p != c && Cross(a, b, p) >= 0 && Cross(b, c, p) >= 0 && Cross(c, a, p) >= 0) { clear = false; break; } }
                if (!clear) continue;
                result.AddRange([ia, ib, ic]); left.RemoveAt(i); break;
            }
        if (left.Count == 3) result.AddRange(left);
        return result;
    }
    /// <summary>Add another mesh at a place, in the current material or else in its own. Joining many small meshes into one makes them cheap to draw.</summary>
    public unsafe MeshBuilder Add(Mesh mesh, Matrix4x4 at)
    {
        var (p, n, u, x) = mesh.Read();
        int first = Positions.Count;
        var old = Place; Place = at * old;
        for (int i = 0; i < p.Length; ++i) Vertex(p[i], n[i], u[i]);
        Place = old;
        // Without a material of its own it brings the ones of the mesh
        int count = 0; if (parts[^1].material == null && levels.Count == 0) Native.ara_mesh_parts(mesh.Id, &count, null);
        if (count == 0) { foreach (var i in x) Indices.Add((uint)first + i); return this; }
        var its = new AraMeshPart[count]; fixed (AraMeshPart* l = its) Native.ara_mesh_parts(mesh.Id, &count, l);
        foreach (var part in its) { if ((Material.Of(part.material) ?? mesh.MainMaterial) is { } m) { Part(m); if (Tint != Color.White) Tinted(m); } for (int i = part.first; i < part.first + part.count; ++i) Indices.Add((uint)first + x[i]); }
        parts.Add((Indices.Count, null)); return this;
    }

    public Mesh Create() { ulong id = 0; Send(d => id = Native.ara_mesh_create((AraMeshData*)d)); return new(id, Measure(), levels.Count > 0 ? levels[0] : parts.Count, 64 + Positions.Count * 60L + Indices.Count * 8L) { MainMaterial = parts[0].material, Painted = colored }; }
    /// <summary>Give an existing mesh new triangles.</summary>
    public void Replace(Mesh mesh) { Send(d => Native.ara_mesh_replace(mesh.Id, (AraMeshData*)d)); mesh.Bounds = Measure(); mesh.Painted = colored; }
    /// <summary>Continue from the triangles and materials of a finished mesh.</summary>
    public static unsafe MeshBuilder From(Mesh mesh, Material? material = null)
    {
        var (p, n, u, x) = mesh.Read(); var b = new MeshBuilder { Detail = false };
        b.Positions.AddRange(p); b.Normals.AddRange(n); b.Uvs.AddRange(u); b.Indices.AddRange(x);
        int count = 0; Native.ara_mesh_parts(mesh.Id, &count, null); var parts = new AraMeshPart[Math.Max(1, count)];
        fixed (AraMeshPart* l = parts) Native.ara_mesh_parts(mesh.Id, &count, l);
        b.parts.Clear(); foreach (var part in parts) b.parts.Add((part.first, material ?? Material.Of(part.material) ?? mesh.MainMaterial));
        return b;
    }
    public Bounds Measure() { if (Positions.Count == 0) return default; Vector3 a = Positions[0], b = a; foreach (var p in Positions) { a = Vector3.Min(a, p); b = Vector3.Max(b, p); } return new(a, b); }
    public void Clear() { Positions.Clear(); Normals.Clear(); Uvs.Clear(); Uvs2.Clear(); Colors.Clear(); Indices.Clear(); Sway.Clear(); levels.Clear(); parts.Clear(); parts.Add((0, null)); }
    void Send(Action<nint> use)
    {
        if (levels.Count == 0 && parts.Count > 1 && parts[^1].first == Indices.Count) parts.RemoveAt(parts.Count - 1);
        if (levels.Count > 0 && parts.Count != levels[0] * (levels.Count + 1)) throw new InvalidOperationException("Every lighter version needs the same parts as the first");
        var list = new AraMeshPart[parts.Count];
        for (int i = 0; i < list.Length; ++i)
        {
            if (parts[i].material is { } m) _ = m.Ready;
            list[i] = new() { first = parts[i].first, count = (i + 1 < parts.Count ? parts[i + 1].first : Indices.Count) - parts[i].first, material = parts[i].material?.Id ?? 0 };
        }
        fixed (Vector3* p = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Positions)) fixed (Vector3* n = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Normals))
        fixed (Vector2* u = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Uvs)) fixed (Vector2* u2 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Uvs2))
        fixed (uint* c = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Colors)) fixed (byte* w = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Sway))
        fixed (uint* x = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Indices)) fixed (AraMeshPart* l = list)
        {
            var d = new AraMeshData
            {
                vertices = Positions.Count, indices = Indices.Count, parts = list.Length, levels = levels.Count + 1, flags = (Dynamic ? 1u : 0) | (Detail && !Dynamic && levels.Count == 0 ? 4u : 0) | (Borders ? 32u : 0),
                position = p, normal = n, uv = u, uv2 = Uvs2.Count == Positions.Count ? u2 : null, color = colored ? c : null, wind = swaying ? w : null, index = x, part = l
            };
            use((nint)(&d));
        }
    }
}
