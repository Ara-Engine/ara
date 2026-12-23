namespace Ara;

/// <summary>Halls and tunnels under a Terrain, with stone columns in them and ways in from the hillsides: Terrain.Caves = new() { Seed = 7 }. The same seed gives the same caves on
/// every machine, so nothing of them has to be saved or sent. Give the caves to the land before you dig in it.</summary>
public sealed class Caves
{
    public int Seed { get; set; } = 1;
    /// <summary>Number of halls. Tunnels connect all of them.</summary>
    [Range(1, 200)] public int Count { get; set; } = 10;
    /// <summary>Metres of ground over the floor of a hall, smallest and largest.</summary>
    public Vector2 Depth { get; set; } = new(14, 34);
    /// <summary>Radius of the halls, smallest and largest.</summary>
    public Vector2 Rooms { get; set; } = new(6, 13);
    /// <summary>Metres from one wall of a tunnel to the other.</summary>
    [Range(1.5f, 12)] public float Width { get; set; } = 4.4f;
    /// <summary>Tunnels that lead out into the open.</summary>
    [Range(0, 40)] public int Entrances { get; set; } = 3;
    /// <summary>Where they lie on the map, around the middle of the land when you say nothing.</summary>
    public Vector2 Middle { get; set; }
    /// <summary>How far they reach from there. 0 is the whole land.</summary>
    public float Radius { get; set; }

    /// <summary>The middle of the floor of every hall, and its radius. The first one lies closest to Middle.</summary>
    [Hide] public IReadOnlyList<(Vector3 At, float Radius)> Halls => halls;
    /// <summary>The entrances: a point on the ground in front of each, and the direction that leads in.</summary>
    [Hide] public IReadOnlyList<(Vector3 At, Vector3 In)> Mouths => mouths;
    /// <summary>The middle of the floor along every tunnel.</summary>
    [Hide] public IReadOnlyList<IReadOnlyList<Vector3>> Tunnels => tunnels;
    readonly List<(Vector3 At, float Radius)> halls = []; readonly List<(Vector3 At, Vector3 In)> mouths = []; readonly List<IReadOnlyList<Vector3>> tunnels = [];

    /// <summary>What has to be taken away and put there, in this order.</summary>
    internal List<(Form form, bool fill)> Plan(Terrain land)
    {
        halls.Clear(); mouths.Clear(); tunnels.Clear(); var plan = new List<(Form, bool)>(); var stones = new List<(Form, bool)>(); var rng = new Rng((ulong)Seed * 7919 + 17);
        Vector2 middle = new Vector2(land.Position.X, land.Position.Z) + Middle; float half = land.Size / 2 - 30, all = Radius > 0 ? MathF.Min(Radius, half) : half, gap = MathF.Max(Rooms.Y * 2.4f, MathF.Min(75, MathF.Sqrt(all * all * 3 / Math.Max(1, Count)))), slim = Width / 2;
        float Land(Vector2 p) => land.Untouched(p.X, p.Y);
        float Lowest(Vector2 p, float r) { float y = Land(p); for (int i = 0; i < 8; ++i) y = MathF.Min(y, Land(p + Around(i * MathF.PI / 4) * r)); return y; }
        bool Fits(Vector2 p) => Radius > 0 ? (p - middle).Length() <= Radius : MathF.Abs(p.X - land.Position.X) < half && MathF.Abs(p.Y - land.Position.Z) < half;
        static Vector2 Around(float a) => new(MathF.Cos(a), MathF.Sin(a));

        for (int i = 0; i < Count; ++i)
        {
            float r = rng.Range(Rooms.X, Rooms.Y); int from = -1; Vector2 p = middle; bool found = i == 0;
            for (int k = 0; k < 60 && !found; ++k)
            {
                from = rng.Range(0, halls.Count); p = Map(halls[from].At) + Around(rng.Range(0, MathF.Tau)) * gap * rng.Range(.8f, 1.35f);
                found = Fits(p) && halls.All(h => (Map(h.At) - p).Length() > h.Radius + r + Width * 1.5f && (Map(h.At) - p).Length() > gap * .7f);
            }
            if (!found) break;
            float ground = Lowest(p, r), y = ground - MathF.Max(r * 1.5f + 4, rng.Range(Depth.X, Depth.Y));
            if (from >= 0) { float way = (Map(halls[from].At) - p).Length() * .32f; y = MathF.Min(ground - r * 1.5f - 4, Math.Clamp(y, halls[from].At.Y - way, halls[from].At.Y + way)); }
            var at = new Vector3(p.X, y, p.Y); halls.Add((at, r)); Room(at, r); if (from >= 0) Way(from, i);
        }
        // A few more, so that one can walk in circles
        for (int a = 0; a < halls.Count; ++a) for (int b = a + 1; b < halls.Count; ++b)
            if ((halls[a].At - halls[b].At).Length() < gap * 1.25f && !joined.Contains((a, b)) && rng.Chance(.3f) && MathF.Abs(halls[a].At.Y - halls[b].At.Y) < (Map(halls[a].At) - Map(halls[b].At)).Length() * .4f) Way(a, b);
        joined.Clear();
        for (int i = 0; i < Entrances && halls.Count > 0; ++i) Mouth(i);
        plan.AddRange(stones); return plan;

        void Room(Vector3 floor, float r)
        {
            // Two flat blobs across each other, cut off at the floor
            float turn = rng.Range(0, MathF.Tau); var a = Flat(Around(turn)) * r * .45f; var b = Flat(Around(turn + rng.Range(1f, 2.1f))) * r * .4f; float h = r * .72f, sink = h * .42f; var up = new Vector3(0, sink, 0);
            plan.Add((Form.Tunnel([floor + up - a, floor + up + a], h, sink).Rough(MathF.Min(1, h * .13f), h * .7f, Seed + halls.Count), false)); plan.Add((Form.Tunnel([floor + up - b, floor + up + b * 1.3f], h * .86f, sink).Rough(MathF.Min(1, h * .13f), h * .6f, Seed + halls.Count + 50), false));
            int n = (int)(r * rng.Range(.5f, 1f));
            for (int i = 0; i < n; ++i)
            {
                // Dripstone grows from the floor and from the ceiling, and some of it met
                var at = floor + Flat(Around(rng.Range(0, MathF.Tau))) * r * rng.Range(.35f, .85f); float thick = rng.Range(.5f, 1.1f) * MathF.Min(1.3f, r / 8), top = h * 1.5f; bool met = rng.Chance(.25f);
                float grown = met ? top * .55f : rng.Range(1.2f, 3f) * MathF.Min(1.2f, r / 8);
                stones.Add((Form.Cone(at - new Vector3(0, .5f, 0), at + new Vector3(0, grown, 0), thick * 1.25f, met ? thick * .55f : .22f).Rough(.16f, 1.1f, i), true));
                stones.Add((Form.Cone(at + new Vector3(0, top + 1, 0), at + new Vector3(0, met ? top * .5f : top - grown * rng.Range(.7f, 1.3f), 0), thick * 1.35f, met ? thick * .55f : .2f).Rough(.16f, 1.1f, i + 40), true));
            }
        }
        void Way(int a, int b)
        {
            joined.Add((Math.Min(a, b), Math.Max(a, b))); Bore(halls[a].At, halls[b].At, default);
        }
        void Bore(Vector3 a, Vector3 b, Vector3 start)
        {
            float far = (Map(a) - Map(b)).Length(), bend = far * rng.Range(.1f, .2f), r = slim * rng.Range(.85f, 1.25f); int n = Math.Max(3, (int)(far / 4)), seed = rng.Range(0, 100000); var side = Flat(Vector2.Normalize(new Vector2(-(b - a).Z, (b - a).X))); var path = new Vector3[n + 1];
            for (int i = 0; i <= n; ++i)
            {
                float t = i / (float)n, free = MathF.Sin(t * MathF.PI); var p = Vector3.Lerp(a, b, t) + side * Noise.At(t * far / 26, 3.3f, seed) * bend * 2 * free; p.Y += Noise.At(t * far / 20, 9.1f, seed) * 1.6f * free;
                if (start != default) p += start * MathF.Sin(MathF.Min(1, t * 2) * MathF.PI) * far * .12f; else p.Y = MathF.Min(p.Y, Land(Map(p)) - r * 2 - 3);
                path[i] = p;
            }
            tunnels.Add(path); plan.Add((Form.Tunnel([.. path.Select(p => p + new Vector3(0, r * .62f, 0))], r, r * .62f).Rough(MathF.Min(.7f, r * .2f), r * 1.5f, seed), false));
        }
        void Mouth(int i)
        {
            // Steep slopes near a hall are the best places: there one walks in without going down first
            float best = float.MinValue; int hall = 0; Vector2 where = default, into = default;
            for (int k = 0; k < 400; ++k)
            {
                int h = rng.Range(0, halls.Count); var p = Map(halls[h].At) + Around(rng.Range(0, MathF.Tau)) * rng.Range(18f, 85f); if (MathF.Abs(p.X - land.Position.X) > half || MathF.Abs(p.Y - land.Position.Z) > half) continue;
                var way = Map(halls[h].At) - p; float far = way.Length(), drop = Land(p) - halls[h].At.Y; way /= far; if (drop < -4 || drop > far * .5f) continue;
                float rise = (Land(p + way * 5) - Land(p - way * 3)) / 8, near = mouths.Count == 0 ? 60 : mouths.Min(m => (Map(m.At) - p).Length());
                float good = MathF.Min(rise, 1.2f) * 2 - drop / far * 1.6f - far / 90 + MathF.Min(near, 60) / 40 + rng.Value * .2f; if (good > best) { best = good; hall = h; where = p; into = way; }
            }
            if (best == float.MinValue) return;
            Vector3 a = new Vector3(where.X, Land(where), where.Y), way3 = Flat(into), outside = a - way3 * Width * .9f; outside.Y = MathF.Min(a.Y, Land(Map(outside))) + .1f;
            mouths.Add((outside, way3)); Bore(outside, halls[hall].At, default(Vector3) + new Vector3(0, 1e-6f, 0));
        }
    }
    readonly HashSet<(int, int)> joined = [];
    static Vector2 Map(Vector3 p) => new(p.X, p.Z);
    static Vector3 Flat(Vector2 p) => new(p.X, 0, p.Y);
}
