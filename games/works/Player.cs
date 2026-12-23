// The player's hand: the camera, the ghost of what is about to be built, dragging lines, taking away and undo.
using Ara;
using System;
using System.Collections.Generic;
using System.Numerics;

public record struct Plan(int X, int Z, int Dir, Kind Kind, string? Problem);

public sealed class Player : Component
{
    public static readonly Kind[] Tools = [Kind.Belt, Kind.Miner, Kind.Smelter, Kind.Assembler, Kind.Solar, Kind.Turbine, Kind.Battery, Kind.Splitter, Kind.Crossing, Kind.Pad];
    public Kind Tool;
    public bool Removing;
    public int Dir = 1, Recipe;
    public Machine? Picked;
    /// <summary>The cell under the pointer, if it is over the land.</summary>
    public (int X, int Z)? Over;
    public readonly List<Plan> Plans = [];
    public readonly List<Rect> Covered = [];
    public MapCamera Map = null!;
    /// <summary>True while a gamepad is in use: the pointer is then the middle of the screen.</summary>
    public bool Gamepad;
    Vector2 mouseWas;
    void Watch()
    {
        foreach (var b in Enum.GetValues<Pad>()) if (Input.Pressed(b)) Gamepad = true;
        if (Input.LeftStick().LengthSquared() > .1f || Input.RightStick().LengthSquared() > .1f) Gamepad = true;
        if (Input.Pressed(Key.Mouse1) || Input.Pressed(Key.Mouse2) || Vector2.DistanceSquared(Ui.Mouse, mouseWas) > 4) Gamepad = false;
        mouseWas = Ui.Mouse;
    }
    Works works = null!;
    Camera eye = null!;
    (int X, int Z)? from; bool? wide; (int, int)? removed; bool removing;
    Swarm ghostBelts = null!, ghostRight = null!, ghostLeft = null!; readonly List<Node> ghosts = []; Ring cursor = null!; Node arrow = null!;
    static readonly Material okay = Ghost("#7dffb0"), not = Ghost("#ff4a38"), red = Ghost("#ff5040");
    static Material Ghost(Color c) => new(c.Fade(.42f), .8f) { Blend = Blend.Alpha, Glow = c, GlowPower = .5f, NoShadow = true };

    protected override bool InEditor => true;

    public override void Start()
    {
        works = Get<Works>()!;
        Input.Bind("Rotate", Pad.Y, Key.R); Input.Bind("Undo", Pad.Back, Key.Z); Input.Bind("Demolish", Key.X);
        Input.Bind("Fast forward", Pad.RightStick, Key.F); Input.Bind("Next tool", Pad.RightShoulder); Input.Bind("Previous tool", Pad.LeftShoulder);
        Input.Bind("Next recipe", Pad.Right, Key.Tab); Input.Bind("Tips", Pad.Left, Key.H); Input.Bind("Launch", Pad.Up, Key.L); Input.Bind("Copy building", Pad.Down, Key.C);
        var node = World.Spawn("Eye", new(-29, 53, -31), Maths.Angles(new Vector3(47, 20, 0)));
        eye = node.Add<Camera>(c => { c.Fov = 38; c.Priority = 2; c.Far = 1800; });
        Map = node.Add<MapCamera>(m => { m.Nearest = 14; m.Farthest = 120; m.Tilt = new(36, 58); m.Limit = new(128, 128); });
        Swarm Ghosts(Mesh mesh) { var s = World.Spawn("Ghost belts").Add<Swarm>(s => { s.Mesh = mesh; s.Material = okay; s.Shadows = false; }); World.Ready(s); return s; }
        ghostBelts = Ghosts(Models.Straight); ghostRight = Ghosts(Models.CurveRight); ghostLeft = Ghosts(Models.CurveLeft);
        cursor = World.Spawn("Cursor").Add<Ring>(r => { r.Line = .14f; r.Fill = .08f; r.Glow = .8f; r.Color = "#ffe2a8"; r.Radius = 1.2f; });
        arrow = World.Spawn("Arrow");
        arrow.Add<MeshView>(v => { v.Mesh = Mesh.Build(b => { b.Part(Ghost("#ffe27a")); b.Box(new(0, 0, -.2f), new(.24f, .1f, 1.1f)); b.Loft([new(-.55f, -.05f, .35f), new(.55f, -.05f, .35f), new(.55f, .05f, .35f), new(-.55f, .05f, .35f)], [new(-.02f, -.05f, 1.1f), new(.02f, -.05f, 1.1f), new(.02f, .05f, 1.1f), new(-.02f, .05f, 1.1f)]); }); v.Shadows = false; });
    }

    public void TitleView() { Map.Control = false; Map.Focus = new(-8, 0, 2); Map.Distance = 62; Map.Yaw = 20; Drop(); }
    public void GameView() { Map.Control = true; Map.Focus = new(-10, 0, 2); Map.Distance = 52; Map.Yaw = 0; Drop(); }
    public void Watch(Vector3 at) { Map.Control = false; Map.Focus = at; Map.Distance = 75; }
    public void Reset() { Drop(); Dir = 1; Recipe = 0; }
    public void Drop()
    {
        Tool = Kind.None; Removing = false; Picked = null; from = null; Plans.Clear(); Commit(false);
        if (ghostBelts != null) { ghostBelts.Count = ghostRight.Count = ghostLeft.Count = 0; foreach (var g in ghosts) g.Active = false; cursor.Node.Active = false; arrow.Active = false; }
        if (Land() is { }) World.ShaderValues[0] = default;
    }
    static Terrain? Land() => Works.Land;
    void Commit(bool sound) { if (removing) { works.F.End(); removing = false; } removed = null; }

    public void Choose(Kind k)
    {
        Tool = Tool == k ? Kind.None : k; Removing = false; Picked = null; from = null;
        Sound.Play("engine/sounds/ui_click", .5f);
    }

    public override void Frame()
    {
        if (works.Mode == Mode.Title) { Map.Yaw = 20 + MathF.Sin((float)Time.Now * .05f) * 25; Map.Focus = new(-6, 0, 4); }
        works.Sky.Around = Map.Focus;
        Watch();
        bool live = works.Mode == Mode.Playing && !PauseMenu.Showing && works.Launching == 0;
        if (works.Mode == Mode.Playing && works.Launching == 0) Map.Control = !PauseMenu.Showing;
        Over = null; Plans.Clear(); ghostBelts.Count = ghostRight.Count = ghostLeft.Count = 0;
        foreach (var g in ghosts) g.Active = false;
        cursor.Node.Active = false; arrow.Active = false;
        if (!live) { works.Menu.Allowed = works.Mode == Mode.Playing && works.Launching == 0; return; }
        var f = works.F;
        if (Picked != null && f.MachineAt(Factory.Index(Picked.X, Picked.Z)) != Picked) Picked = null;

        // Escape first puts away what is in the hand, and only then opens the menu.
        bool holding = Tool != Kind.None || Removing || Picked != null;
        if (holding && (Input.Pressed(Key.Escape) || Input.Pressed(Pad.B))) { Tool = Kind.None; Removing = false; Picked = null; from = null; Sound.Play("engine/sounds/ui_back", .5f); }
        works.Menu.Allowed = !holding;

        for (int i = 0; i < Tools.Length; ++i) if (Input.Pressed(Key.D1 + i)) Choose(Tools[i]);
        if (Input.Pressed("Next tool")) Cycle(1);
        if (Input.Pressed("Previous tool")) Cycle(-1);
        if (Input.Pressed("Demolish")) { Removing = !Removing; Tool = Kind.None; Picked = null; }
        if (Input.Pressed("Rotate")) { if (from != null && wide != null) wide = !wide; else Dir = (Dir + 1) & 3; Sound.Play("engine/sounds/ui_move", .5f); }
        if (Input.Pressed("Undo")) { Commit(false); if (f.Undo()) { works.View.Sync(); Sound.Play("engine/sounds/ui_back", .7f); } else Sound.Play("engine/sounds/ui_error", .4f); }
        if (Input.Pressed("Fast forward")) works.Speed = works.Speed == 1 ? 3 : 1;
        if (Input.Pressed("Launch") && f.Ready) works.Launch();
        float zoom = Input.Triggers().Y - Input.Triggers().X;
        if (zoom != 0) Map.Distance = Math.Clamp(Map.Distance * MathF.Exp(-zoom * 1.4f * Time.Delta), Map.Nearest, Map.Farthest);
        if (Input.Pressed("Next recipe"))
        {
            if (Picked is { Kind: Kind.Assembler } a) { f.SetRecipe(a, (a.Recipe + 1) % Rules.Assembling.Length); Recipe = a.Recipe; works.View.Sync(); }
            else Recipe = (Recipe + 1) % Rules.Assembling.Length;
        }

        var pointer = Gamepad ? new Vector2(Ui.Width / 2, 540) : Ui.Mouse;
        bool overUi = !Gamepad && (Input.MouseTaken || Covered.Exists(r => r.Contains(Ui.Mouse)));
        if (!overUi && Works.Land.Pick(pointer, out var point))
        {
            int cx = (int)MathF.Floor(point.X / 2) + Factory.N / 2, cz = (int)MathF.Floor(point.Z / 2) + Factory.N / 2;
            if (Factory.Inside(cx, cz)) Over = (cx, cz);
        }
        World.ShaderValues[0] = new(Tool != Kind.None || Removing ? 1 : 0, 0, 0, 0);
        bool down = Input.Down(Key.Mouse1) || Input.Down(Pad.A), pressed = Input.Pressed(Key.Mouse1) || Input.Pressed(Pad.A), released = Input.Released(Key.Mouse1) || Input.Released(Pad.A);
        if (Input.Pressed(Key.Mouse2) && (Tool != Kind.None) && from == null) { Tool = Kind.None; return; }
        bool erase = Removing && down || Input.Down(Key.Mouse2) || Input.Down(Pad.X);
        if (Input.Pressed("Copy building") && Over is { } o && f.At[Factory.Index(o.X, o.Z)] is var k && k is not (Kind.None or Kind.Lander))
        {
            Tool = k; Removing = false; Dir = f.Dir[Factory.Index(o.X, o.Z)];
            if (f.MachineAt(Factory.Index(o.X, o.Z)) is { Kind: Kind.Assembler } a) Recipe = a.Recipe;
        }

        if (erase)
        {
            from = null;
            if (Over is { } c)
            {
                if (!removing) { f.Begin(); removing = true; }
                // Take away everything between the last cell and this one, so a quick stroke leaves no holes.
                var last = removed ?? c;
                int steps = Math.Max(Math.Abs(c.X - last.Item1), Math.Abs(c.Z - last.Item2));
                bool any = false;
                for (int i = 0; i <= steps; ++i)
                {
                    float t = steps == 0 ? 1 : i / (float)steps;
                    any |= f.Remove((int)MathF.Round(Maths.Lerp(last.Item1, c.X, t)), (int)MathF.Round(Maths.Lerp(last.Item2, c.Z, t)));
                }
                removed = c;
                if (any) { Sound.Play("engine/sounds/slide", .5f, 1.4f); works.View.Sync(); Fx.Dust(FactoryView.Center(c.X, c.Z), .7f); }
                Mark(c.X, c.Z, 1, "#ff5040");
            }
            return;
        }
        Commit(true);
        if (Removing) { if (Over is { } c) Mark(c.X, c.Z, 1, "#ff5040"); return; }

        if (Tool == Kind.None)
        {
            if (Over is { } c)
            {
                var m = f.MachineAt(Factory.Index(c.X, c.Z));
                if (m != null) Mark(m.X, m.Z, m.Size, "#ffe2a8"); else Mark(c.X, c.Z, 1, "#ffe2a8");
                if (pressed) { Picked = m; if (m != null) { if (m.Kind == Kind.Assembler) Recipe = m.Recipe; Sound.Play("engine/sounds/ui_click", .5f); } }
            }
            return;
        }

        int size = Rules.Of(Tool).Size;
        (int X, int Z)? at = Over is { } h ? (h.X - (size - 1) / 2, h.Z - (size - 1) / 2) : null;
        if (pressed && at != null) { from = at; wide = null; }
        if (at != null) Plan(from ?? at.Value, at.Value);
        Preview();
        if (released && from != null)
        {
            Build();
            from = null;
        }
        if (!down) from = null;
    }

    void Cycle(int by)
    {
        int i = Array.IndexOf(Tools, Tool);
        Tool = Tools[i < 0 ? (by > 0 ? 0 : Tools.Length - 1) : (i + by + Tools.Length) % Tools.Length];
        Removing = false; Picked = null; from = null;
        Sound.Play("engine/sounds/ui_move", .5f);
    }

    /// <summary>What releasing the button now would build: a belt along an L, or a row of buildings.</summary>
    public void Plan((int X, int Z) a, (int X, int Z) b)
    {
        var f = works.F;
        int dx = b.X - a.X, dz = b.Z - a.Z;
        if (dx == 0 && dz == 0) wide = null; else wide ??= Math.Abs(dx) >= Math.Abs(dz);
        if (Tool == Kind.Belt) Belts(a, b);
        else
        {
            int size = Rules.Of(Tool).Size;
            bool alongX = Math.Abs(dx) >= Math.Abs(dz);
            int length = Math.Abs(alongX ? dx : dz) / size;
            for (int i = 0; i <= length; ++i)
            {
                int x = a.X + (alongX ? i * size * Math.Sign(dx) : 0), z = a.Z + (alongX ? 0 : i * size * Math.Sign(dz));
                Plans.Add(new(x, z, Dir, Tool, f.Forbidden(Tool, x, z)));
            }
        }
        // Only as much as can be paid for.
        Span<int> left = stackalloc int[16];
        for (int i = 0; i < 16; ++i) left[i] = f.Stock[i];
        for (int i = 0; i < Plans.Count; ++i)
        {
            var p = Plans[i]; if (p.Problem != null) continue;
            foreach (var (item, n) in Rules.Of(p.Kind).Cost) if ((left[(int)item] -= n) < 0) Plans[i] = p with { Problem = "Not enough " + Rules.Name(item).ToLowerInvariant() + "s" };
        }
    }

    void Belts((int X, int Z) a, (int X, int Z) b)
    {
        var f = works.F;
        var corner = wide ?? true ? (b.X, a.Z) : (a.X, b.Z);
        foreach (var (x, z, dir, kind) in f.PlanBelt(Factory.Cells(a, corner, b), Dir))
            Plans.Add(new(x, z, dir, kind, f.Forbidden(kind, x, z) is { } why && !why.StartsWith("Not enough") ? why : null));
    }

    void Preview()
    {
        int used = 0;
        int entry = -1;
        foreach (var p in Plans)
        {
            var center = FactoryView.Center(p.X, p.Z, Rules.Of(p.Kind).Size);
            var color = p.Problem == null ? Color.White : new Color(3, .35f, .25f);
            if (p.Kind == Kind.Belt)
            {
                int came = entry < 0 || ((entry ^ p.Dir) & 1) == 0 ? p.Dir : entry;
                var swarm = came == p.Dir ? ghostBelts : p.Dir == ((came + 1) & 3) ? ghostRight : ghostLeft;
                int i = swarm.Count; swarm.Count = i + 1;
                swarm.Jump(i, Matrix4x4.CreateRotationY(came * MathF.PI / 2) * Matrix4x4.CreateTranslation(center + new Vector3(0, .06f, 0)));
                swarm.Paint(i, color, color);
                entry = p.Dir;
                continue;
            }
            entry = p.Dir;
            if (used == ghosts.Count) { var g = World.Spawn("Ghost"); g.Add<MeshView>(v => v.Shadows = false); ghosts.Add(g); }
            var node = ghosts[used++]; node.Active = true; node.Teleport(center, Maths.Yaw(p.Kind is Kind.Splitter or Kind.Crossing ? p.Dir * 90 : 0));
            var view = node.Get<MeshView>()!;
            view.Mesh = Models.Body(p.Kind); view.Material = p.Problem == null ? okay : not;
        }
        if (Plans.Count > 0)
        {
            var end = Plans[^1];
            if (end.Kind is Kind.Belt or Kind.Splitter) { arrow.Active = true; arrow.Teleport(FactoryView.Center(end.X, end.Z) + new Vector3(0, 1.1f, 0), Maths.Yaw(end.Dir * 90)); }
        }
    }

    /// <summary>Builds what was planned, as one step for undo.</summary>
    public void Build()
    {
        var f = works.F;
        int built = 0;
        f.Begin();
        foreach (var p in Plans)
            if (p.Problem == null && f.Place(p.Kind, p.X, p.Z, p.Dir, p.Kind == Kind.Assembler ? Recipe : 0))
            {
                int size = Rules.Of(p.Kind).Size;
                if (++built <= 8) Fx.Dust(FactoryView.Center(p.X, p.Z, size), size * .45f);
            }
        f.End();
        if (built > 0) { Sound.Play("engine/sounds/hit_metal", .45f, built > 1 ? .9f : 1.2f); works.View.Sync(); if (Plans[^1].Kind == Kind.Belt) Dir = Plans[^1].Dir; }
        else if (Plans.Count > 0 && Plans[0].Problem != null) { Sound.Play("engine/sounds/ui_error", .6f); works.Face.Toast(Plans[0].Problem!); }
    }

    void Mark(int x, int z, int size, Color color)
    {
        cursor.Node.Active = true; cursor.Node.Teleport(FactoryView.Center(x, z, size)); cursor.Radius = size * 1.25f; cursor.Color = color;
    }
}
