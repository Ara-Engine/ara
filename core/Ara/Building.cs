namespace Ara;

/// <summary>A side of a room. North is +Z and east is +X.</summary>
public enum Side { North, East, South, West }

/// <summary>A room of a Building: a rectangle of its floor plan. Sizes go from the middle of one wall to the middle of the other, so rooms that touch share the wall between them.</summary>
public sealed class RoomPlan
{
    public string Name = "Room";
    /// <summary>The south-west corner and the height of the floor, seen from the node of the building.</summary>
    public Vector3 Corner;
    /// <summary>Metres to the east and to the north.</summary>
    public Vector2 Size = new(4, 4);
    /// <summary>Metres from floor to ceiling. 0 takes the one of the building.</summary>
    public float Height;
    /// <summary>A yard, or a room that is looked into from above.</summary>
    public bool Open;
    /// <summary>Its own materials in place of those of the building. Lower covers the walls up to Building.Rail.</summary>
    public Material? Wall, Lower, Floor, Ceiling;
}
/// <summary>A hole in a wall: a door, a window or just a way through.</summary>
public sealed class Opening
{
    public string Room = "";
    /// <summary>The room on the other side. Without one, Side says which wall it is in.</summary>
    public string Other = "";
    public Side Side;
    /// <summary>Metres along the wall from its west or south end to the middle of the opening. Less than 0 is the middle of the wall.</summary>
    public float At = -1;
    /// <summary>0 takes the whole wall.</summary>
    public float Width = .95f, Height = 2.1f;
    /// <summary>Metres from the floor to its lower edge.</summary>
    public float Sill;
    public bool Glass;
    /// <summary>The kind of door in it, or none.</summary>
    public DoorKind? Leaves;
    public Material? Material;
    public bool Locked;
    internal Building? of; internal Door? door;
    /// <summary>The door in it, to lock, open or listen to. Windows and gaps have none, ask Leaves first when you go through all openings; or keep what Building.Door returns.</summary>
    public Door Door { get { of?.Need(); return door ?? throw new InvalidOperationException($"The opening between {Room} and {(Other != "" ? Other : $"the outside, {Side}")} is a {(Glass ? "window" : "gap")} and has no door. The doors are those with Leaves; Building.Door returns the one it makes"); } }
}
/// <summary>Lamps under the ceiling of a room, in rows.</summary>
public sealed class Lamps
{
    public string Room = ""; public int Across = 1, Along = 1; public FixtureKind Kind; public Color Color = "#ffe2bd";
    /// <summary>1 lights the room as people light theirs.</summary>
    public float Bright = 1;
    internal readonly List<Fixture> made = [];
}

/// <summary>Rooms from a floor plan. Say where the rooms are and what is between them, and it builds walls with thickness, floors, ceilings, skirting, door frames, windows with sills and glass, doors that work, lamps, and all that people and shots bump into.
/// var house = World.Building(at, b => { b.Room("hall", 0, 0, 8, 6); b.Room("study", 8, 0, 4, 6); b.Door("hall", "study"); b.Window("hall", Side.South); b.Light("hall", 2, 1); });</summary>
[Menu("World", "building-2")]
public sealed class Building : Component
{
    public List<RoomPlan> Rooms { get; set { field = value; Changed(); } } = [];
    public List<Opening> Openings { get; set { field = value; Changed(); } } = [];
    public List<Lamps> Lights { get; set { field = value; Changed(); } } = [];
    /// <summary>Metres from floor to ceiling, for rooms that say nothing else.</summary>
    public float Height { get; set { field = value; Changed(); } } = 2.8f;
    /// <summary>Metres that walls are thick.</summary>
    public float Thick { get; set { field = value; Changed(); } } = .2f;
    public Material? Wall { get; set { field = value; Changed(); } }
    public Material? Floor { get; set { field = value; Changed(); } }
    public Material? Ceiling { get; set { field = value; Changed(); } }
    /// <summary>Of the walls up to Rail, such as wood below and paper above.</summary>
    public Material? Lower { get; set { field = value; Changed(); } }
    /// <summary>Metres up to which Lower goes, with a moulding along its edge. 0 for none.</summary>
    public float Rail { get; set { field = value; Changed(); } }
    /// <summary>Skirting, frames and sills.</summary>
    public Material? Trim { get; set { field = value; Changed(); } }
    /// <summary>What passers-by see, and the flat roof.</summary>
    public Material? Outside { get; set { field = value; Changed(); } }
    public Material? Roof { get; set { field = value; Changed(); } }
    /// <summary>Metres that the skirting board is high, 0 for none.</summary>
    public float Skirting { get; set { field = value; Changed(); } } = .1f;
    /// <summary>A moulding between wall and ceiling, metres high. 0 for none.</summary>
    public float Cornice { get; set { field = value; Changed(); } }
    protected internal override bool InEditor => true;
    readonly List<Node> made = []; readonly List<Mesh> meshes = []; bool ready;
    const float Slab = .25f, Lift = .01f; // floors lie a little above the ground around them

    // ---- the plan
    /// <summary>A room whose south-west corner is at x, z and whose floor is at y.</summary>
    public RoomPlan Room(string name, float x, float z, float width, float length, float height = 0, Material? wall = null, Material? floor = null, Material? ceiling = null, float y = 0)
    {
        if (Rooms.Exists(r => r.Name == name)) throw new ArgumentException($"There are two rooms called {name}");
        var r = new RoomPlan { Name = name, Corner = new(x, y, z), Size = new(width, length), Height = height, Wall = wall, Floor = floor, Ceiling = ceiling }; Rooms.Add(r); Later(); return r;
    }
    /// <summary>A door between two rooms that touch. at counts metres along the shared wall from its west or south end; without it the door is in the middle.</summary>
    public Opening Door(string room, string other, float width = .95f, float height = 2.1f, float at = -1, DoorKind kind = DoorKind.Hinged, Material? material = null) => Hole(new() { Room = room, Other = other, Width = width, Height = height, At = at, Leaves = kind, Material = material });
    /// <summary>A door to the outside.</summary>
    public Opening Door(string room, Side side, float width = .95f, float height = 2.1f, float at = -1, DoorKind kind = DoorKind.Hinged, Material? material = null) => Hole(new() { Room = room, Side = side, Width = width, Height = height, At = at, Leaves = kind, Material = material });
    /// <summary>A way through without a door. Width 0 takes the wall away, which joins two rectangles to a room with a corner.</summary>
    public Opening Gap(string room, string other, float width = 0, float height = 0, float at = -1) => Hole(new() { Room = room, Other = other, Width = width, Height = height, At = at });
    public Opening Gap(string room, Side side, float width = 0, float height = 0, float at = -1) => Hole(new() { Room = room, Side = side, Width = width, Height = height, At = at });
    public Opening Window(string room, Side side, float width = 1.3f, float height = 1.4f, float sill = .85f, float at = -1) => Hole(new() { Room = room, Side = side, Width = width, Height = height, Sill = sill, At = at, Glass = true });
    /// <summary>A window between two rooms.</summary>
    public Opening Window(string room, string other, float width = 1.3f, float height = 1.4f, float sill = .85f, float at = -1) => Hole(new() { Room = room, Other = other, Width = width, Height = height, Sill = sill, At = at, Glass = true });
    /// <summary>Lamps under the ceiling, in so many columns and rows. bright 1 lights the room as people light theirs, .3 is gloomy.</summary>
    public Lamps Light(string room, int across = 1, int along = 1, FixtureKind kind = FixtureKind.Pendant, Color? color = null, float bright = 1) { var l = new Lamps { Room = room, Across = across, Along = along, Kind = kind, Color = color ?? "#ffe2bd", Bright = bright }; Lights.Add(l); Later(); return l; }
    Opening Hole(Opening o) { o.of = this; Openings.Add(o); Wall_(o); Later(); return o; }
    void Later() { ready = false; Changed(); }

    // ---- questions
    RoomPlan Get(string name) => Rooms.Find(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"There is no room {name}. There are: {string.Join(", ", Rooms.Select(r => r.Name))}");
    float High(RoomPlan r) => r.Height > 0 ? r.Height : Height;
    /// <summary>The middle of the floor of a room in the world, or a place in it: right and ahead go from -1 at one wall to 1 at the other, east and north.</summary>
    public Vector3 Place(string room, float right = 0, float ahead = 0, float up = 0) { var r = Get(room); return Node.ToWorld(r.Corner + new Vector3(r.Size.X / 2 + right * (r.Size.X - Thick) / 2, up + Lift, r.Size.Y / 2 + ahead * (r.Size.Y - Thick) / 2)); }
    /// <summary>The room somebody is in, or null outside.</summary>
    public string? Where(Vector3 place) { var p = Node.ToLocal(place); return Rooms.Find(r => p.X >= r.Corner.X && p.Z >= r.Corner.Z && p.X <= r.Corner.X + r.Size.X && p.Z <= r.Corner.Z + r.Size.Y && p.Y > r.Corner.Y - .5f && p.Y < r.Corner.Y + High(r))?.Name; }
    /// <summary>All lamps, or those of a room, to switch or to let flicker.</summary>
    public IEnumerable<Fixture> Fixtures(string? room = null) { Need(); if (room != null) Get(room); return Lights.Where(l => room == null || l.Room.Equals(room, StringComparison.OrdinalIgnoreCase)).SelectMany(l => l.made); }
    public void Switch(bool on, string? room = null) { foreach (var f in Fixtures(room)) f.On = on; }

    public override void Start() => Need();
    protected override void Apply() { if (!First) { ready = false; Need(); } }
    public override void Stop() => Clear();
    void Clear() { foreach (var n in made) n.Destroy(); made.Clear(); foreach (var m in meshes) m.Free(); meshes.Clear(); foreach (var o in Openings) o.door = null; foreach (var l in Lights) l.made.Clear(); }
    internal void Need() { if (ready) return; ready = true; Clear(); if (Rooms.Count > 0) Build(); }

    /// <summary>Where an opening is: the wall it is in, along X or Z, the line of that wall, and from where to where.</summary>
    readonly record struct Cut(bool AlongX, float Line, float From, float To, float Low, float High, RoomPlan Of, RoomPlan? Other)
    {
        public float Middle => (From + To) / 2; public float Wide => To - From; public float Tall => High - Low;
        /// <summary>A point of the wall: along it, up, and out of its line towards north or east.</summary>
        public Vector3 At(float along, float up, float off) => AlongX ? new(along, up, Line + off) : new(Line + off, up, along);
    }
    static float X1(RoomPlan r) => r.Corner.X + r.Size.X; static float Z1(RoomPlan r) => r.Corner.Z + r.Size.Y;
    Cut Wall_(Opening o)
    {
        var r = Get(o.Room); bool x; float line, from, to; RoomPlan? other = null;
        if (o.Other != "")
        {
            other = Get(o.Other); static bool Same(float a, float b) => MathF.Abs(a - b) < .02f; float x0 = MathF.Max(r.Corner.X, other.Corner.X), x1 = MathF.Min(X1(r), X1(other)), z0 = MathF.Max(r.Corner.Z, other.Corner.Z), z1 = MathF.Min(Z1(r), Z1(other));
            if (x1 - x0 > Thick && (Same(Z1(r), other.Corner.Z) || Same(Z1(other), r.Corner.Z))) (x, line, from, to) = (true, Same(Z1(r), other.Corner.Z) ? Z1(r) : r.Corner.Z, x0, x1);
            else if (z1 - z0 > Thick && (Same(X1(r), other.Corner.X) || Same(X1(other), r.Corner.X))) (x, line, from, to) = (false, Same(X1(r), other.Corner.X) ? X1(r) : r.Corner.X, z0, z1);
            else throw new ArgumentException(FormattableString.Invariant($"{r.Name} and {other.Name} share no wall: {r.Name} goes from {r.Corner.X:0.##},{r.Corner.Z:0.##} to {X1(r):0.##},{Z1(r):0.##} and {other.Name} from {other.Corner.X:0.##},{other.Corner.Z:0.##} to {X1(other):0.##},{Z1(other):0.##}"));
        }
        else (x, line, from, to) = o.Side switch { Side.North => (true, Z1(r), r.Corner.X, X1(r)), Side.South => (true, r.Corner.Z, r.Corner.X, X1(r)), Side.East => (false, X1(r), r.Corner.Z, Z1(r)), _ => (false, r.Corner.X, r.Corner.Z, Z1(r)) };
        float floor = MathF.Max(r.Corner.Y, other?.Corner.Y ?? r.Corner.Y), room = MathF.Min(r.Corner.Y + High(r), other != null ? other.Corner.Y + High(other) : float.MaxValue) - floor, start = from; from += Thick / 2; to -= Thick / 2;
        float wide = o.Width > 0 ? o.Width : to - from, tall = o.Height > 0 ? o.Height : room - o.Sill, middle = o.At >= 0 ? start + o.At : (from + to) / 2;
        if (wide > to - from + .01f || middle - wide / 2 < from - .01f || middle + wide / 2 > to + .01f || o.Sill + tall > room + .01f)
            throw new ArgumentException(FormattableString.Invariant($"An opening {wide:0.##} wide and {o.Sill + tall:0.##} high at {middle - start:0.##} does not fit into the wall between {r.Name} and {other?.Name ?? o.Side.ToString().ToLowerInvariant()}, which has {to - from:0.##} by {room:0.##} m, from {from - start:0.##} to {to - start:0.##}"));
        return new(x, line, middle - wide / 2, middle + wide / 2, floor + o.Sill, floor + o.Sill + tall, r, other);
    }

    // ---- the walls. Space is divided where anything begins or ends, every cell is either solid or air of somebody, and a face goes between the two.
    void Build()
    {
        float h = Thick / 2; var cuts = Openings.Select(Wall_).ToList(); foreach (var o in Openings) o.of = this;
        static float[] Lines(IEnumerable<float> all) { var l = new List<float>(); foreach (var v in all.Order()) if (l.Count == 0 || v - l[^1] > 2e-3f) l.Add(v); return [l[0] - 1, .. l, l[^1] + 1]; }
        var xs = Lines(Rooms.SelectMany(r => (float[])[r.Corner.X - h, r.Corner.X + h, X1(r) - h, X1(r) + h]).Concat(cuts.Where(c => c.AlongX).SelectMany(c => (float[])[c.From, c.To])));
        var zs = Lines(Rooms.SelectMany(r => (float[])[r.Corner.Z - h, r.Corner.Z + h, Z1(r) - h, Z1(r) + h]).Concat(cuts.Where(c => !c.AlongX).SelectMany(c => (float[])[c.From, c.To])));
        var ys = Lines(Rooms.SelectMany(r => (float[])[r.Corner.Y - Slab, r.Corner.Y, r.Corner.Y + High(r), r.Corner.Y + High(r) + Slab, .. Rail > 0 ? (float[])[r.Corner.Y + Rail] : []]).Concat(cuts.SelectMany(c => (float[])[c.Low, c.High])));
        int nx = xs.Length - 1, ny = ys.Length - 1, nz = zs.Length - 1; var cells = new int[nx * ny * nz]; const int outside = -1, solid = -2, through = 1000;
        ref int Cell(int x, int y, int z) => ref cells[(z * ny + y) * nx + x];
        for (int z = 0; z < nz; ++z) for (int y = 0; y < ny; ++y) for (int x = 0; x < nx; ++x)
        {
            float px = (xs[x] + xs[x + 1]) / 2, py = (ys[y] + ys[y + 1]) / 2, pz = (zs[z] + zs[z + 1]) / 2; int what = outside;
            for (int i = 0; i < Rooms.Count && what is outside or solid; ++i)
            {
                var r = Rooms[i]; float top = r.Corner.Y + High(r);
                if (px < r.Corner.X - h || px > X1(r) + h || pz < r.Corner.Z - h || pz > Z1(r) + h || py < r.Corner.Y - Slab || py > top + (r.Open ? 0 : Slab)) continue;
                what = px > r.Corner.X + h && px < X1(r) - h && pz > r.Corner.Z + h && pz < Z1(r) - h && py > r.Corner.Y && py < top ? i : solid;
            }
            if (what == solid) for (int i = 0; i < cuts.Count; ++i) { var c = cuts[i]; float along = c.AlongX ? px : pz, off = (c.AlongX ? pz : px) - c.Line; if (along > c.From && along < c.To && py > c.Low && py < c.High && MathF.Abs(off) < h + .01f) { what = through + i; break; } }
            Cell(x, y, z) = what;
        }
        Material plaster = Surfaces.Plaster("#cfc8ba"), wood = Surfaces.Wood(varnish: .35f), white = Surfaces.Plaster("#e4e1da", rough: .2f, wear: .02f), paint = new("#ded9ce", .42f) { Name = "Trim" }, render = Surfaces.Plaster("#b9b2a4", rough: 1, wear: .3f), felt = Surfaces.Concrete(wear: .8f);
        Material OfWall(RoomPlan r, float y) => Rail > 0 && y < r.Corner.Y + Rail ? r.Lower ?? Lower ?? r.Wall ?? Wall ?? plaster : r.Wall ?? Wall ?? plaster; var trim = Trim ?? paint;
        var faces = new Dictionary<Material, List<(Vector3 corner, Vector3 right, Vector3 up)>>(); void Face(Material m, Vector3 corner, Vector3 right, Vector3 up) { if (!faces.TryGetValue(m, out var l)) faces[m] = l = []; l.Add((corner, right, up)); }
        for (int z = 1; z < nz - 1; ++z) for (int y = 1; y < ny - 1; ++y) for (int x = 1; x < nx - 1; ++x)
        {
            if (Cell(x, y, z) != solid) continue; float x0 = xs[x], x1 = xs[x + 1], y0 = ys[y], y1 = ys[y + 1], z0 = zs[z], z1 = zs[z + 1]; Vector3 dx = new(x1 - x0, 0, 0), dy = new(0, y1 - y0, 0), dz = new(0, 0, z1 - z0);
            Material Side(int air) => air >= through ? trim : air >= 0 ? OfWall(Rooms[air], (y0 + y1) / 2) : Outside ?? render;
            int n = Cell(x + 1, y, z); if (n != solid) Face(Side(n), new(x1, y0, z0), dz, dy); n = Cell(x - 1, y, z); if (n != solid) Face(Side(n), new(x0, y0, z1), -dz, dy);
            n = Cell(x, y, z + 1); if (n != solid) Face(Side(n), new(x1, y0, z1), -dx, dy); n = Cell(x, y, z - 1); if (n != solid) Face(Side(n), new(x0, y0, z0), dx, dy);
            n = Cell(x, y + 1, z); if (n != solid) Face(n >= through ? cuts[n - through].Low > cuts[n - through].Of.Corner.Y + .01f ? trim : cuts[n - through].Of.Floor ?? Floor ?? wood : n >= 0 ? Rooms[n].Floor ?? Floor ?? wood : Roof ?? felt, new(x0, y1, z0), dx, dz);
            n = Cell(x, y - 1, z); if (n != solid && (n >= 0 || y > 1)) Face(n >= through ? trim : n >= 0 ? Rooms[n].Ceiling ?? Ceiling ?? white : Outside ?? render, new(x0, y0, z1), dx, -dz);
        }
        var up = Vector3.UnitY * Lift; var shell = new MeshBuilder { Detail = false }; float Along(Vector3 p, Vector3 way) => Vector3.Dot(p, way);
        foreach (var (m, all) in faces)
        {
            shell.Part(m);
            foreach (var (corner, right, high) in all)
            {
                Vector3 r = Vector3.Normalize(right), v = Vector3.Normalize(high), nrm = Vector3.Cross(v, r); Vector2 Uv(Vector3 p) => new(Along(p, r), -Along(p, v));
                int a = shell.Vertex(corner + up, nrm, Uv(corner)), b = shell.Vertex(corner + high + up, nrm, Uv(corner + high)), c = shell.Vertex(corner + high + right + up, nrm, Uv(corner + high + right)), d = shell.Vertex(corner + right + up, nrm, Uv(corner + right)); shell.Triangle(a, d, c).Triangle(a, c, b);
            }
        }
        var walls = shell.Create(); Show("Walls", walls, null, n => n.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [Shape.Exact(walls)]; }));

        // ---- joinery
        var fine = new MeshBuilder { Detail = false, Place = Matrix4x4.CreateTranslation(up) }; fine.Part(trim);
        for (int side = 0; side < 4; ++side)
        {
            bool alongX = side < 2; int to = side % 2 == 0 ? 1 : -1; int outer = alongX ? nz : nx, inner = alongX ? nx : nz; var line = alongX ? zs : xs; var steps = alongX ? xs : zs;
            for (int y = 1; y < ny - 1; ++y) for (int o = 1; o < outer - 1; ++o) for (int i = 1, from = -1; i < inner; ++i)
            {
                int At(int k, int high = 0) => alongX ? Cell(k, y + high, o) : Cell(o, y + high, k); int Behind(int k) => alongX ? Cell(k, y, o + to) : Cell(o + to, y, k);
                bool wall = i < inner - 1 && At(i) is >= 0 and < through && Behind(i) == solid; if (wall && from < 0) from = i; if (from < 0 || wall && At(i) == At(from)) continue;
                var r = Rooms[At(from)]; float at = line[to > 0 ? o + 1 : o], a = steps[from], b = steps[i], floor = r.Corner.Y, top = floor + High(r); from = wall ? i : -1;
                Vector3 P(float along, float off) => alongX ? new(along, 0, at - to * off) : new(at - to * off, 0, along);
                // Profiles go from the wall outwards and round again, as (off the wall, up)
                void Strip(params ReadOnlySpan<Vector2> profile) { for (int k = 0; k < profile.Length - 1; ++k) { Vector2 p = profile[k], q = profile[k + 1]; Vector3 A = P(a, p.X) + Vector3.UnitY * p.Y, B = P(b, p.X) + Vector3.UnitY * p.Y, C = P(b, q.X) + Vector3.UnitY * q.Y, D = P(a, q.X) + Vector3.UnitY * q.Y; bool turn = alongX == to > 0; if (turn) fine.Quad(A, B - A, D - A); else fine.Quad(B, A - B, C - B); } }
                if (MathF.Abs(ys[y] - floor) < 1e-3f && Skirting > 0) Strip(new(.016f, floor), new(.016f, floor + Skirting * .8f), new(.011f, floor + Skirting * .92f), new(0, floor + Skirting));
                if (Rail > 0 && MathF.Abs(ys[y + 1] - floor - Rail) < 1e-3f) Strip(new(0, floor + Rail - .035f), new(.022f, floor + Rail - .02f), new(.028f, floor + Rail + .01f), new(.02f, floor + Rail + .028f), new(0, floor + Rail + .03f));
                if (Cornice > 0 && MathF.Abs(ys[y + 1] - top) < 1e-3f && !r.Open) Strip(new(0, top - Cornice), new(Cornice * .15f, top - Cornice * .95f), new(Cornice * .3f, top - Cornice * .5f), new(Cornice * .75f, top - Cornice * .18f), new(Cornice * .8f, top));
            }
        }
        var panes = new MeshBuilder { Detail = false, Place = fine.Place }; List<Shape> glass = [];
        for (int i = 0; i < cuts.Count; ++i)
        {
            var (c, o) = (cuts[i], Openings[i]); if (!o.Glass && o.Leaves == null) continue; float sill = c.Low;
            void Bar(float a0, float a1, float y0, float y1, float off, float deep, float round = .004f) { Vector3 p = c.At(a0, y0, off - deep / 2), q = c.At(a1, y1, off + deep / 2); fine.RoundBox((p + q) / 2, Vector3.Abs(q - p), round, 1); }
            foreach (int f in (int[])[-1, 1])
            {
                const float wide = .07f; float off = f * (h + .008f); Bar(c.From - wide, c.From + .004f, o.Glass ? sill : c.Low, c.High + wide, off, .024f); Bar(c.To - .004f, c.To + wide, o.Glass ? sill : c.Low, c.High + wide, off, .024f); Bar(c.From - .003f, c.To + .003f, c.High - .004f, c.High + wide, off, .024f);
                if (o.Glass) { Bar(c.From - wide - .03f, c.To + wide + .03f, sill - .035f, sill + .003f, f * (h + .035f), .1f, .008f); Bar(c.From - wide, c.To + wide, sill - .095f, sill - .033f, f * (h + .006f), .02f); }
            }
            if (o.Glass)
            {
                Bar(c.From, c.To, c.Low, c.Low + .055f, 0, .06f); Bar(c.From, c.To, c.High - .055f, c.High, 0, .06f); Bar(c.From, c.From + .055f, c.Low, c.High, 0, .06f); Bar(c.To - .055f, c.To, c.Low, c.High, 0, .06f);
                int across = Math.Max(1, (int)MathF.Round(c.Wide / .65f)), high = Math.Max(1, (int)MathF.Round(c.Tall / .8f)); for (int k = 1; k < across; ++k) { float a = c.From + c.Wide * k / across; Bar(a - .018f, a + .018f, c.Low, c.High, 0, .045f); } for (int k = 1; k < high; ++k) { float y = c.Low + c.Tall * k / high; Bar(c.From, c.To, y - .014f, y + .014f, 0, .04f); }
                Vector3 p = c.At(c.From, c.Low, -.004f), q = c.At(c.To, c.High, .004f); panes.Box((p + q) / 2, Vector3.Abs(q - p)); glass.Add(Shape.Box(Vector3.Abs(q - p) + new Vector3(.01f)).At((p + q) / 2 + up));
            }
            else
            {
                // A stop that the leaf shuts against, and the door itself
                var n = Node.Spawn($"Door {o.Room} {(o.Other != "" ? o.Other : o.Side)}", c.At(c.Middle, c.Low, 0) + up); n.LocalRotation = Maths.Yaw(c.AlongX ? 0 : 90); n.Helper = true; made.Add(n);
                o.door = n.Add<Door>(d => { d.Kind = o.Leaves!.Value; d.Size = new(c.Wide, c.Tall); d.Material = o.Material; d.Locked = o.Locked; });
            }
        }
        if (fine.Indices.Count > 0) Show("Joinery", fine.Create(), null);
        if (glass.Count > 0) Show("Windows", panes.Create(), Material.Glass(), n => n.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = glass; }));
        foreach (var l in Lights)
        {
            var r = Get(l.Room); for (int j = 0; j < l.Along; ++j) for (int i = 0; i < l.Across; ++i)
            {
                float w = r.Size.X / l.Across, d = r.Size.Y / l.Along; var n = Node.Spawn($"Lamp {l.Room}", r.Corner + new Vector3((i + .5f) * w, High(r) + Lift, (j + .5f) * d)); n.Helper = true; made.Add(n); if (d > w) n.LocalRotation = Maths.Yaw(90);
                l.made.Add(n.Add<Fixture>(f => { f.Kind = l.Kind; f.Color = l.Color; f.Bright = l.Bright; f.Height = High(r); f.Range = MathF.Max(4, new Vector2(w, d).Length() * 1.1f + 1.5f); f.Hang = MathF.Min(f.Hang, High(r) - 2.05f) is var hang && hang > .15f ? hang : .15f; }));
            }
        }
        // Doors are narrow, so whoever walks has to look closely
        Nav.Cell = MathF.Min(Nav.Cell, .3f); Nav.Radius = MathF.Min(Nav.Radius, .3f); Nav.Clear();
        void Show(string name, Mesh mesh, Material? m, Action<Node>? then = null) { meshes.Add(mesh); var n = Node.Spawn(name); n.Helper = true; made.Add(n); n.Add<MeshView>(v => { v.Mesh = mesh; v.Material = m; }); then?.Invoke(n); }
    }
}
