namespace Ara;

/// <summary>Finds ways through the world. It looks at the ground with rays, in squares, the first time an area is needed.</summary>
public static class Nav
{
    /// <summary>Metres per square. Half of the narrowest gap that should be used.</summary>
    public static float Cell { get; set { if (field == value) return; field = value; Clear(); } } = .5f;
    /// <summary>Size of whoever walks.</summary>
    public static float Radius { get; set; } = .35f;
    public static float Height { get; set; } = 1.7f;
    public static float Step { get; set; } = .45f;
    /// <summary>Steepest slope in degrees.</summary>
    public static float Slope { get; set; } = 45;
    /// <summary>What it walks on and around.</summary>
    public static uint Mask { get; set; } = Layers.Only(Layers.World, Layers.Doors);

    const int Side = 32; const float Storey = 3;
    /// <summary>32 by 32 squares of one storey: how high the ground is, NaN where nobody can stand. Searches write what they know of a square into the tile as well,
    /// with their number, so nothing has to be cleaned up between them.</summary>
    sealed class Tile(int x, int z, int floor)
    {
        public readonly int X = x * Side, Z = z * Side, Tx = x, Tz = z, Floor = floor; public readonly float[] Height = new float[Side * Side]; public long Used;
        public float[] Cost = null!; public (Tile tile, int i)[] Back = null!; public int[] Seen = null!, Done = null!, Flooded = null!;
        public void Open() { if (Cost != null) return; Cost = new float[Side * Side]; Back = new (Tile, int)[Side * Side]; Seen = new int[Side * Side]; Done = new int[Side * Side]; Flooded = new int[Side * Side]; }
    }
    static readonly Dictionary<(int, int, int), Tile> tiles = []; static readonly Tile?[] recent = new Tile?[256];
    /// <summary>Forget everything, after the level changed.</summary>
    public static void Clear() { tiles.Clear(); Array.Clear(recent); }
    /// <summary>Forget one area, after a door opened or a wall fell.</summary>
    public static void Clear(Vector3 at, float radius)
    {
        float size = Cell * Side; Array.Clear(recent);
        foreach (var k in tiles.Keys.ToArray()) { float x = (k.Item1 + .5f) * size - at.X, z = (k.Item2 + .5f) * size - at.Z; if (MathF.Max(MathF.Abs(x), MathF.Abs(z)) < radius + size) tiles.Remove(k); }
    }
    static (int x, int z) Square(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Z / Cell));
    static Vector3 Middle(int x, int z, float y) => new((x + .5f) * Cell, y, (z + .5f) * Cell);
    static Tile At(int tx, int tz, int floor)
    {
        ref var slot = ref recent[tx & 7 | (tz & 7) << 3 | (floor & 3) << 6];
        if (slot is { } t && t.Tx == tx && t.Tz == tz && t.Floor == floor) return t;
        if (!tiles.TryGetValue((tx, tz, floor), out var found))
        {
            // On a long journey, places nobody has walked for two minutes go
            if (tiles.Count > 4000) { Array.Clear(recent); foreach (var (k, old) in tiles.ToArray()) if (Time.Tick - old.Used > 7200) tiles.Remove(k); }
            tiles[(tx, tz, floor)] = found = Build(tx, tz, floor);
        }
        found.Used = Time.Tick; return slot = found;
    }
    /// <summary>A square of a tile and how high its ground is. Y is NaN where nobody can stand.</summary>
    readonly record struct Spot(Tile Tile, int I, float Y) { public int X => Tile.X + (I & Side - 1); public int Z => Tile.Z + (I >> 5); public bool Free => !float.IsNaN(Y); }
    /// <summary>The ground at a square, near a height.</summary>
    static Spot Ground(int x, int z, float near)
    {
        // Floors of a building are kept apart; look at the two storeys around the height
        int floor = (int)MathF.Floor(near / Storey + .5f), tx = x >> 5, tz = z >> 5, i = (z & Side - 1) * Side + (x & Side - 1);
        var a = At(tx, tz, floor); var b = At(tx, tz, near > floor * Storey ? floor + 1 : floor - 1); float p = a.Height[i], q = b.Height[i];
        return float.IsNaN(q) || MathF.Abs(p - near) <= MathF.Abs(q - near) ? new(a, i, p) : new(b, i, q);
    }
    /// <summary>Look around everyone who can walk, while the loading screen shows.</summary>
    internal static void Ahead()
    {
        int n = (int)MathF.Ceiling(24 / (Cell * Side));
        foreach (var w in World.All<Walker>()) { var (x, z) = Square(w.Position); for (int j = -n; j <= n; ++j) for (int i = -n; i <= n; ++i) Ground(x + i * Side, z + j * Side, w.Position.Y); App.Busy(); }
    }
    static Tile Build(int tx, int tz, int floor)
    {
        var t = new Tile(tx, tz, floor); float top = (floor + .5f) * Storey, limit = MathF.Cos(Slope * Maths.Degrees);
        var body = Shape.Capsule(Radius, MathF.Max(Radius * 2, Height - Step));
        using var clock = new App.Timed("Nav looks around"); Door.Aside(true);
        Parallel.For(0, Side * Side, i =>
        {
            t.Height[i] = float.NaN;
            var at = Middle(t.X + i % Side, t.Z + i / Side, top);
            // Start inside this storey, so a ceiling does not count as ground
            if (!Physics.Ray(at, -Vector3.UnitY, out var hit, Storey, Mask) || hit.Normal.Y < limit || hit.Distance < .001f) return;
            if (Physics.Touches(body, hit.Point + Vector3.UnitY * (Step + (Height - Step) / 2 + .02f), Mask)) return;
            t.Height[i] = hit.Point.Y;
        });
        Door.Aside(false);
        return t;
    }

    /// <summary>The closest place to stand within a few metres.</summary>
    public static bool Stand(Vector3 near, out Vector3 at, float reach = 4)
    {
        var (x, z) = Square(near); int n = (int)MathF.Ceiling(reach / Cell); float best = float.MaxValue; at = near;
        for (int r = 0; r <= n && best == float.MaxValue; ++r) for (int j = -r; j <= r; ++j) for (int i = -r; i <= r; ++i)
        {
            if (Math.Max(Math.Abs(i), Math.Abs(j)) != r) continue;
            float h = Ground(x + i, z + j, near.Y).Y; if (float.IsNaN(h) || MathF.Abs(h - near.Y) > Storey) continue;
            var p = r == 0 ? new(near.X, h, near.Z) : Middle(x + i, z + j, h); float d = Vector3.DistanceSquared(p, near); if (d < best) { best = d; at = p; }
        }
        return best < float.MaxValue;
    }
    static int search, spent; static long spentAt;
    /// <summary>True when enough squares were looked at in this tick. Whoever can wait asks again in the next one.</summary>
    internal static bool Tired => spentAt == Time.Tick && spent > 8000;
    static readonly PriorityQueue<Spot, float> open = new(); static readonly Queue<Spot> flood = new(); static readonly Spot[] around = new Spot[8];
    /// <summary>Where one can step from a square, into around. Returns which of the eight.</summary>
    static int Around(in Spot n)
    {
        int x = n.X, z = n.Z, can = 0; Span<bool> free = stackalloc bool[4];
        for (int k = 0; k < 4; ++k) { var m = around[k] = Ground(x + (k == 0 ? 1 : k == 1 ? -1 : 0), z + (k == 2 ? 1 : k == 3 ? -1 : 0), n.Y); free[k] = m.Free; if (m.Free && MathF.Abs(m.Y - n.Y) <= Step) can |= 1 << k; }
        // No squeezing through corners
        for (int k = 0; k < 4; ++k) if (free[k & 1] && free[2 + (k >> 1)]) { var m = around[4 + k] = Ground(x + ((k & 1) == 0 ? 1 : -1), z + (k < 2 ? 1 : -1), n.Y); if (m.Free && MathF.Abs(m.Y - n.Y) <= Step * 1.4f) can |= 16 << k; }
        return can;
    }
    /// <summary>Corners of the shortest way, without the start. When the goal itself is cut off, like the top of a table or the middle of a fire, the way ends beside it. Null when there is none within the budget of squares.</summary>
    public static List<Vector3>? Path(Vector3 from, Vector3 to, int budget = 40000) => Path(from, to, budget, false);
    /// <summary>The nearest square to a goal that the last flood did not reach.</summary>
    static bool Beside(Vector3 goal, out Vector3 at)
    {
        var (x, z) = Square(goal); int n = (int)MathF.Ceiling(2.5f / Cell); float best = float.MaxValue; at = goal;
        for (int j = -n; j <= n; ++j) for (int i = -n; i <= n; ++i)
        {
            var g = Ground(x + i, z + j, goal.Y); if (!g.Free || MathF.Abs(g.Y - goal.Y) > 2 || g.Tile.Flooded is { } f && f[g.I] == search) continue;
            var p = Middle(x + i, z + j, g.Y); float d = Vector3.DistanceSquared(p, goal); if (d < best) { best = d; at = p; }
        }
        return best < float.MaxValue;
    }
    static List<Vector3>? Path(Vector3 from, Vector3 to, int budget, bool beside)
    {
        if (!Stand(from, out from) || !Stand(to, out to)) return null;
        if (spentAt != Time.Tick) (spentAt, spent) = (Time.Tick, 0);
        var (sx, sz) = Square(from); var (gx, gz) = Square(to); var start = Ground(sx, sz, from.Y); var goal = Ground(gx, gz, to.Y); if (!start.Free || !goal.Free) return null;
        ++search; open.Clear(); flood.Clear(); bool found = false; int flooded = 0;
        start.Tile.Open(); start.Tile.Seen[start.I] = search; start.Tile.Cost[start.I] = 0; open.Enqueue(start, 0);
        goal.Tile.Open(); goal.Tile.Flooded[goal.I] = search; flood.Enqueue(goal);
        while (open.TryDequeue(out var n, out _))
        {
            var t = n.Tile; if (t.Done[n.I] == search) continue;
            t.Done[n.I] = search; ++spent; if (t == goal.Tile && n.I == goal.I) { found = true; break; }
            if (--budget < 0) break;
            float cost = t.Cost[n.I];
            for (int can = Around(n); can != 0; can &= can - 1)
            {
                int k = BitOperations.TrailingZeroCount(can); var m = around[k]; var s = m.Tile; s.Open(); if (s.Done[m.I] == search) continue;
                float c = cost + (k > 3 ? 1.4142f : 1) + MathF.Abs(m.Y - n.Y) * .5f; if (s.Seen[m.I] == search && s.Cost[m.I] <= c) continue;
                s.Seen[m.I] = search; s.Cost[m.I] = c; s.Back[m.I] = (t, n.I); int ax = Math.Abs(gx - m.X), az = Math.Abs(gz - m.Z);
                open.Enqueue(m, c + Math.Max(ax, az) + .4142f * Math.Min(ax, az));
            }
            // A few squares around the goal are looked at as well. When they end without a way out, nobody has to search the whole world for one.
            if (flooded > 3000) continue;
            if (!flood.TryDequeue(out var g)) return !beside && Beside(to, out var next) ? Path(from, next, budget, true) : null;
            ++flooded; if (g.Tile == start.Tile && g.I == start.I) { flooded = int.MaxValue; continue; }
            for (int can = Around(g); can != 0; can &= can - 1) { var m = around[BitOperations.TrailingZeroCount(can)]; m.Tile.Open(); if (m.Tile.Flooded[m.I] == search) continue; m.Tile.Flooded[m.I] = search; flood.Enqueue(m); }
        }
        if (!found) return null;
        var way = new List<Vector3> { to };
        for (var (t, i) = (goal.Tile, goal.I); t != start.Tile || i != start.I; (t, i) = t.Back[i]) way.Add(Middle(t.X + (i & Side - 1), t.Z + (i >> 5), t.Height[i]));
        way.Add(from); way.Reverse();
        // Pull it straight wherever the ground between two corners is free
        var result = new List<Vector3>(); int a = 0;
        while (a < way.Count - 1)
        {
            int b = Math.Min(way.Count - 1, a + 60); while (b > a + 1 && !Straight(way[a], way[b])) --b;
            result.Add(way[b]); a = b;
        }
        return result;
    }
    /// <summary>A place near someone that a threat cannot see when they duck, and can be shot over or around when they stand up. Closest first.</summary>
    public static bool Cover(Vector3 near, Vector3 threat, out Vector3 at, float reach = 14, Func<Vector3, bool>? free = null)
    {
        var eye = threat + Vector3.UnitY * 1.5f; float best = float.MaxValue; at = near;
        for (float r = 0; r <= reach && best > r * r; r += 1.25f) for (int i = 0, n = Math.Max(1, (int)(r * 4)); i < n; ++i)
        {
            var p = near + Maths.Around(i * 360f / n) * r; float d = Vector3.DistanceSquared(p, threat); if (d < 36) continue;
            if (!Stand(p, out var foot, .8f) || Physics.Clear(eye, foot + Vector3.UnitY * .75f, Mask)) continue;
            // Both shoulders too. Open when standing, or one step to the side: otherwise it is only a place to hide
            var side = Vector3.Cross(Vector3.UnitY, (threat - foot).Flat().Unit()); if (Physics.Clear(eye, foot + side * .35f + Vector3.UnitY * .75f, Mask) || Physics.Clear(eye, foot - side * .35f + Vector3.UnitY * .75f, Mask)) continue;
            bool open = Physics.Clear(eye, foot + Vector3.UnitY * 1.55f, Mask) || Physics.Clear(eye, foot + side + Vector3.UnitY * 1.4f, Mask) || Physics.Clear(eye, foot - side + Vector3.UnitY * 1.4f, Mask);
            float score = Vector3.DistanceSquared(foot, near) + (open ? 0 : 120); if (score < best && (free?.Invoke(foot) ?? true)) { best = score; at = foot; }
        }
        return best < float.MaxValue;
    }
    /// <summary>True when one can walk there in a line.</summary>
    public static bool Straight(Vector3 a, Vector3 b)
    {
        float l = Vector2.Distance(a.XZ(), b.XZ()); int n = (int)MathF.Ceiling(l / (Cell * .5f)); float y = a.Y;
        for (int i = 1; i <= n; ++i)
        {
            var p = Vector3.Lerp(a, b, i / (float)n); var (x, z) = Square(p); float h = Ground(x, z, y).Y;
            if (float.IsNaN(h) || MathF.Abs(h - y) > Step) return false;
            y = h;
        }
        return MathF.Abs(y - b.Y) < 1;
    }
}

/// <summary>Walks a Character to places on its own and keeps clear of others: enemies, crowds, units.</summary>
[Menu("Gameplay", "footprints"), OwnerOnly]
public sealed class Walker : Component
{
    /// <summary>Metres from the goal at which it is satisfied.</summary>
    public float Near { get; set; } = .6f;
    /// <summary>Degrees per second it turns to face its way. 0 leaves turning to you.</summary>
    public float Turn { get; set; } = 540;
    /// <summary>Metres it keeps from other walkers.</summary>
    public float Space { get; set; } = .9f;
    [Hide] public Vector3? Goal { get; private set; }
    [Hide] public bool Arrived => Goal == null;
    /// <summary>The corners still ahead.</summary>
    [Hide] public IReadOnlyList<Vector3> Way => way;
    /// <summary>Raised when it gets there, or false when there is no way.</summary>
    public event Action<bool>? Done;
    readonly List<Vector3> way = []; double next, renew, moved; Vector3 stuckAt, planned;
    static readonly List<Walker> all = [];
    public override void Start() { all.Add(this); arranged = -1; }
    public override void Stop() { all.Remove(this); arranged = -1; }

    // Where everyone stands, once a tick, listed by squares: a walker looks at its neighbours, not at the whole crowd.
    const float Square = 2; static long arranged = -1; static Vector3[] spots = []; static int[] others = []; static readonly int[] first = new int[8192];
    static int At(int x, int z) => (x * 73856093 ^ z * 19349663) & first.Length - 1;
    static void Arrange()
    {
        if (arranged == Time.Tick) return;
        arranged = Time.Tick; Array.Fill(first, -1); if (spots.Length < all.Count) { spots = new Vector3[all.Count * 2]; others = new int[all.Count * 2]; }
        for (int i = 0; i < all.Count; ++i)
        {
            var p = spots[i] = all[i].Position; ref int head = ref first[At((int)MathF.Floor(p.X / Square), (int)MathF.Floor(p.Z / Square))];
            others[i] = head; head = i;
        }
    }
    /// <summary>The push of everyone too close, sideways as well, always to the same side, so two that meet do not dance.</summary>
    Vector3 Room(Vector3 at)
    {
        Arrange(); float reach = Space * 1.6f; var push = Vector3.Zero;
        int x0 = (int)MathF.Floor((at.X - reach) / Square), x1 = (int)MathF.Floor((at.X + reach) / Square), z0 = (int)MathF.Floor((at.Z - reach) / Square), z1 = (int)MathF.Floor((at.Z + reach) / Square);
        for (int x = x0; x <= x1; ++x) for (int z = z0; z <= z1; ++z) for (int i = first[At(x, z)]; i >= 0; i = others[i])
        {
            var p = spots[i]; if ((int)MathF.Floor(p.X / Square) != x || (int)MathF.Floor(p.Z / Square) != z) continue; // another square with the same number
            var away = (at - p).Flat(); float gap = away.Length(); if (gap > reach || gap < 1e-3f || all[i] == this) continue;
            push += (away / gap + Vector3.Cross(Vector3.UnitY, away / gap) * .5f) * MathF.Pow(1 - gap / reach, 2) * 2.2f;
        }
        return push;
    }
    /// <summary>Go there. Call as often as you like for a moving goal.</summary>
    public void Go(Vector3 to)
    {
        bool same = Goal is { } g && Vector3.Distance(g, to) < 1;
        Goal = to; if (!same || way.Count == 0) next = MathF.Max(0, (float)next - .4f);
    }
    public void Halt() { Goal = null; way.Clear(); if (Get<Character>() is { } c) c.Wish = default; }
    public override void Tick()
    {
        if (Get<Character>() is not { } body) return;
        if (Goal is not { } goal) { body.Wish = default; return; }
        if (Time.Now >= next && (Time.Now >= renew || way.Count == 0 || Vector3.DistanceSquared(planned, goal) > .1f) && !Nav.Tired)
        {
            // Spread out over time, so a crowd does not think all at once. While the goal stays the way does too, but for doors and falling walls
            float luck = Rng.Game.Value; next = Time.Now + .5 + luck * .3f; renew = Time.Now + 2 + luck; planned = goal;
            bool straight = Nav.Straight(Position, goal); var found = straight ? null : Nav.Path(Position, goal);
            way.Clear();
            if (straight) way.Add(goal); else if (found != null) way.AddRange(found); else { Goal = null; body.Wish = default; Done?.Invoke(false); return; }
        }
        while (way.Count > 1 && Vector2.Distance(way[0].XZ(), Position.XZ()) < .45f) way.RemoveAt(0);
        if (way.Count == 0) return;
        var d = (way[0] - Position).Flat(); float left = d.Length();
        if (way.Count == 1 && left < Near) { Halt(); Done?.Invoke(true); return; }
        var wish = d.Unit();
        wish += Room(Position);
        body.Wish = wish.ClampLength(1) * (way.Count == 1 ? MathF.Min(1, .35f + left / 1.5f) : 1);
        if (Vector3.Distance(stuckAt, Position) > .4f) { stuckAt = Position; moved = Time.Now; }
        else if (Time.Now - moved > 1.2) { moved = Time.Now; next = renew = 0; body.Wish = Rng.Game.Direction.Flat().Unit(); }
        if (Turn > 0 && body.Wish.LengthSquared() > .01f)
        {
            float to = Maths.AngleDelta(MathF.Atan2(Node.Forward.X, Node.Forward.Z), MathF.Atan2(body.Wish.X, body.Wish.Z)) / Maths.Degrees, step = Turn * Time.Step;
            Node.Rotation = Maths.Yaw(MathF.Atan2(Node.Forward.X, Node.Forward.Z) / Maths.Degrees + Math.Clamp(to, -step, step));
        }
    }
}
