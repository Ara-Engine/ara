/// <summary>The player's hand: the camera, the ghost of a tower about to be built, picking, and keys.</summary>
sealed class Player : Component
{
    /// <summary>The tower being placed, if any, and the one that is selected.</summary>
    public Kind? Placing; public Tower? Picked;
    /// <summary>What is wrong with the place under the pointer, or null.</summary>
    public string? Problem;
    /// <summary>Parts of the screen the interface covers. Clicks there are not for the ground.</summary>
    public readonly List<Rect> Covered = [];
    Match match = null!; MapCamera map = null!; Node ghost = null!; Ring ring = null!; Phase shown = Phase.Won;
    static readonly Material okay = Ghost("#58ff7a"), not = Ghost("#ff4a38");
    static Material Ghost(Color c) => new(c.Fade(.45f), .8f) { Blend = Blend.Alpha, Glow = c, GlowPower = .35f, NoShadow = true };

    public override void Start()
    {
        match = Get<Match>()!;
        var eye = World.Spawn("Eye"); eye.Add<Camera>(c => { c.Fov = 36; c.Priority = 2; c.Far = 1500; });
        map = eye.Add<MapCamera>(m => { m.Focus = new(0, 0, 3); m.Distance = 84; m.Nearest = 14; m.Farthest = 115; m.Tilt = new(28, 50); m.Limit = new(46, 30); m.Edges = !App.Headless; });
        ghost = World.Spawn("Ghost"); ghost.Add<MeshView>(v => v.Shadows = false); ghost.Active = false;
        ring = World.Spawn("Range").Add<Ring>(r => { r.Line = .16f; r.Fill = .12f; r.Glow = .5f; r.Reach = 9; }); ring.Node.Active = false;
    }

    public void Choose(Kind? kind) { Placing = Placing == kind ? null : kind; Picked = null; Sound.Play("engine/sounds/ui_click", .6f); }

    public override void Frame()
    {
        bool playing = match.Phase == Phase.Playing, live = playing && !PauseMenu.Showing; map.Control = live;
        if (match.Phase == Phase.Menu) { map.Focus = new(15, 0, 8); map.Distance = 46; map.Tilt = new(18, 40); map.Yaw = -14 + MathF.Sin((float)Time.Now * .07f) * 12; }
        else if (playing && shown != Phase.Playing) { map.Focus = new(0, 0, 3); map.Distance = 84; map.Tilt = new(28, 50); map.Yaw = 0; }
        shown = match.Phase;
        if (!playing || Picked is { Alive: false }) Picked = null; if (!playing) Placing = null;

        bool overUi = Input.MouseTaken || Covered.Any(r => r.Contains(Ui.Mouse)); Vector3 point = default;
        bool ground = live && !overUi && Level.Land.Pick(Ui.Mouse, out point);
        if (live)
        {
            if (Input.Pressed(Key.D1)) Choose(Kind.Archer);
            if (Input.Pressed(Key.D2)) Choose(Kind.Bombard);
            if (Input.Pressed(Key.D3)) Choose(Kind.Frost);
            if (Input.Pressed(Key.Space)) match.CallWave();
            if (Input.Pressed(Key.F)) Time.Scale = Time.Scale > 1 ? 1 : 2.5f;
            if (Input.Pressed(Key.U) && Picked != null) match.Upgrade(Picked);
            if (Input.Pressed(Key.X) && Picked != null) { match.Sell(Picked); Picked = null; }
            if (Input.Pressed(Key.Mouse2)) { Placing = null; Picked = null; }
        }

        Problem = null; ghost.Active = false; ring.Node.Active = false;
        if (Placing is { } kind && ground)
        {
            var first = TowerType.Of(kind).Ranks[0]; Problem = match.Forbidden(point) ?? (match.Gold < first.Cost ? "Not enough gold" : null);
            ghost.Active = true; ghost.Teleport(point); var view = ghost.Get<MeshView>()!; view.Mesh = Models.Base(kind, 0); view.Material = Problem == null ? okay : not;
            Mark(point, first.Range, Problem == null ? TowerType.Of(kind).Color : "#ff4030");
        }
        else if (Picked != null) Mark(Picked.Position, Picked.Rank.Range, Picked.Type.Color);
        if (!ground || !Input.Pressed(Key.Mouse1)) return;
        if (Placing is { } k)
        {
            if (match.Build(k, point) == null) Sound.Play("engine/sounds/ui_error", .7f);
            else if (!Input.Down(Key.LeftShift)) Placing = null;
            return;
        }
        // Towers are tall, so take the one whose middle is nearest to the pointer on the screen
        Picked = match.Towers.OrderBy(OnScreen).FirstOrDefault(t => OnScreen(t) < 70 || Vector2.Distance(Maths.XZ(t.Position), Maths.XZ(point)) < 2.6f);
        if (Picked != null) Sound.Play("engine/sounds/ui_click", .6f);
    }
    static float OnScreen(Tower t) { var p = Camera.ToScreen(t.Position + Vector3.UnitY * 2.5f); return p.Z < 0 ? float.MaxValue : Vector2.Distance(new(p.X, p.Y), Ui.Mouse); }
    void Mark(Vector3 at, float radius, Color color) { ring.Node.Active = true; ring.Node.Teleport(at); ring.Radius = radius; ring.Color = color; }
}
