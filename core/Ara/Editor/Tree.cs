namespace Ara.Editor;

/// <summary>The list of everything in the scene.</summary>
static class Tree
{
    static readonly HashSet<int> open = []; static string search = "", renaming = ""; static int rename; static bool renameFresh;
    static List<(Node node, int depth, bool parent, Node[]? same)> rows = []; static int anchor;
    static (int row, float part)? drop;

    public static string IconOf(Component c) => c is Light { Kind: LightKind.Sun } ? "sun" : Attribute.GetCustomAttribute(c.GetType(), typeof(MenuAttribute)) is MenuAttribute { Icon: not "" } m ? m.Icon : c.GetType().Assembly == App.Game ? "braces" : "component";
    public static string IconOf(Node n)
    {
        if (n.Prefab != null) return "package";
        Component? plain = null;
        foreach (var c in n.components) { if (c is Camera or Light or Terrain or Vehicle or SoundSource) return IconOf(c); if (c.GetType().Assembly == App.Game) return "braces"; plain ??= c; }
        return plain != null ? IconOf(plain) : n.children.Any(c => !c.Helper) ? "folder" : "circle-dashed";
    }
    public static void Reveal(Node n) { for (var p = n.Parent; p != null; p = p.Parent) open.Add(p.Id); Collect(); int i = rows.FindIndex(r => r.node == n && r.same == null); if (i < 0 && rows.Find(r => r.same?.Contains(n) == true) is { same: not null } pack) { open.Add(-pack.node.Id); Collect(); i = rows.FindIndex(r => r.node == n && r.same == null); } if (i >= 0) wantRow = i; }
    static int wantRow = -1;
    public static void Rename(Node n) { rename = n.Id; renaming = n.Name; renameFresh = true; Reveal(n); }
    static void Collect()
    {
        rows = [];
        if (search != "") { foreach (var n in World.Everything()) if (!n.Helper && Match(n)) rows.Add((n, 0, false, null)); return; }
        // Many of the same beside each other are one row with their number, which opens like a parent.
        void Among(IReadOnlyList<Node> all, int depth)
        {
            var many = all.Where(n => !n.Helper).GroupBy(n => n.Name).Where(g => g.Count() >= 4).ToDictionary(g => g.Key, g => g.ToArray()); var done = new HashSet<string>();
            foreach (var n in all)
            {
                if (n.Helper) continue; if (!many.TryGetValue(n.Name, out var same)) { Walk(n, depth); continue; }
                if (!done.Add(n.Name)) continue; rows.Add((n, depth, true, same)); if (open.Contains(Group(n))) foreach (var m in same) Walk(m, depth + 1);
            }
        }
        void Walk(Node n, int depth) { bool parent = n.children.Any(c => !c.Helper); rows.Add((n, depth, parent, null)); if (parent && open.Contains(n.Id)) Among(n.children, depth + 1); }
        Among(World.roots, 0);
    }
    /// <summary>What tells whether nodes of one name are folded out. It is below zero, where no node has its number.</summary>
    static int Group(Node n) => HashCode.Combine(n.Name, n.Parent?.Id) | int.MinValue;
    /// <summary>Everything from the last click to this row.</summary>
    static void Range(int to) => Studio.Select([.. rows[Math.Min(anchor, to)..(Math.Max(anchor, to) + 1)].SelectMany(q => q.same ?? [q.node]).Distinct()]);
    static bool Match(Node n) => n.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || n.Tags.Any(t => t.Contains(search, StringComparison.OrdinalIgnoreCase)) || n.components.Any(c => c.GetType().Name.StartsWith(search, StringComparison.OrdinalIgnoreCase));
    public static void Draw(Rect r)
    {
        var top = r.CutTop(36).Shrink(8, 2); top.H = 28;
        Skin.Search(top, "tree search", ref search, "Search");
        Collect();
        if (rows.Count == 0) { Skin.Note(r, "boxes", search != "" ? "Nothing matches" : "An empty scene", search != "" ? "" : "Add something with +, or drag a model from the assets."); if (Ui.Over(r) && Input.Pressed(Key.Mouse2)) Context(); return; }
        const float h = 23; var list = r; float view = list.H;
        if (wantRow >= 0) { Ui.Reveal("tree", wantRow * h, h, view); wantRow = -1; }
        using var scroll = Ui.Scroll(list, "tree", rows.Count * h + 40, out var inside);
        drop = null; bool carrying = Studio.Carried?.What is Node;
        for (int i = Math.Max(0, (int)((list.Y - inside.Y) / h)); i < rows.Count; ++i)
        {
            var row = new Rect(inside.X, inside.Y + i * h, inside.W, h); if (row.Y > list.Bottom) break;
            var (n, depth, parent, same) = rows[i]; bool on = same != null ? same.All(Studio.Selected.Contains) : Studio.Selected.Contains(n), dim = same == null && !n.ActiveInWorld; int key = same != null ? Group(n) : n.Id;
            var id = Ui.Id("node" + key); Ui.Called(id, n.Name);
            float x = row.X + 8 + depth * 14;
            var arrow = new Rect(x, row.Y, 16, h); bool folded = false;
            if (parent) { var f = Ui.Press(id + 1, arrow, false); if (f.Pressed) { if (!open.Remove(key)) open.Add(key); if (same == null && Input.Down(Key.LeftAlt)) Deep(n, open.Contains(n.Id)); } folded = f.Held || Ui.Over(arrow); }
            var eye = new Rect(row.Right - 26, row.Y, 22, h); bool hover = Ui.Over(row);
            if (same == null && (hover || !n.Active)) { if (Ui.Press(id + 2, eye, false) is { Clicked: true }) { bool v = !n.Active; var ids = (on ? Studio.Selected.Select(s => s.Id) : [n.Id]).ToArray(); void Go(bool to) { foreach (int k in ids) if (World.ById(k) is { } m) m.Active = to; } Go(v); History.Add(v ? "show" : "hide", () => Go(!v), () => Go(v)); } }
            var a = folded || Ui.Over(eye) ? default : Ui.Press(id, row, false);
            if (on) Ui.Box(row.Shrink(6, 0), Skin.Select, 6); else if (hover) Ui.Box(row.Shrink(6, 0), Color.White.Fade(.05f), 6);
            for (int k = 1; k <= depth; ++k) Ui.Box(new Rect(row.X + 15 + (k - 1) * 14, row.Y, 1, h), Color.White.Fade(.05f));
            if (parent) Ui.Icon(open.Contains(key) ? "chevron-down" : "chevron-right", arrow, 13, Skin.Faint);
            var icon = IconOf(n); var tint = n.Prefab != null ? Skin.Blue : on ? Color.White : Skin.Dim;
            Ui.Icon(icon, new(x + 17, row.Y, 16, h), 14, dim ? tint.Fade(.45f) : tint);
            var label = new Rect(x + 39, row.Y, row.Right - x - 39 - (same == null && (hover || !n.Active) ? 28 : 6), h);
            if (rename == n.Id && same == null)
            {
                if (renameFresh) { Ui.Edit(Ui.Id("rename"), n.Name); renameFresh = false; }
                bool changed = Ui.Field(label.Shrink(-6, 2), "rename", ref renaming, "", false);
                if (changed && renaming.Trim() != "") Name(n, renaming.Trim());
                if (changed || !Ui.Editing) rename = 0;
            }
            else if (same != null) { float wide = Ui.Text(n.Name, label with { W = label.W - 40 }, 13, Skin.Text); var t = same.Length.ToString(); Ui.Text("×" + t, new Rect(label.X + wide + 7, label.Y, 40, h), 12, Skin.Faint); }
            else Ui.Text(n.Name, label, 13, dim ? Skin.Faint : n.Prefab != null ? Color.Mix(Skin.Text, Skin.Blue, .45f) : Skin.Text);
            if (same == null && (hover || !n.Active)) Ui.Icon(n.Active ? "eye" : "eye-off", eye, 13, Skin.Faint);
            if (same != null) { if (a.Pressed && Input.Down(Key.LeftShift) && anchor < rows.Count) Range(i); else if (a.Pressed && Input.Down(Key.LeftCtrl)) { Studio.Select([.. Studio.Selected.Union(same)]); anchor = i; } else if (a.Pressed) { Studio.Select(same); anchor = i; } if (a.Double) Stage.Frame(same); if (a.RightClicked) { Studio.Select(same); Context(); } continue; }
            if (a.Pressed)
            {
                if (Input.Down(Key.LeftShift) && anchor < rows.Count) Range(i);
                else if (Input.Down(Key.LeftCtrl)) { Studio.Toggle(n); anchor = i; } else if (!on) { Studio.Select(n); anchor = i; }
            }
            if (a.Clicked && on && !Input.Down(Key.LeftCtrl) && !Input.Down(Key.LeftShift)) { Studio.Select(n); anchor = i; }
            if (a.Double) Stage.Frame([n]);
            if (a.RightClicked) { if (!on) Studio.Select(n); Context(); }
            if (Ui.Dragging(id) && Studio.Carried == null) Studio.Carry(n, n.Name, icon);
            if ((carrying || Studio.Carried?.What is string) && hover) { float part = (Ui.Mouse.Y - row.Y) / h; drop = (i, part < .28f ? 0 : part > .72f ? 1 : .5f); }
        }
        var below = new Rect(inside.X, inside.Y + rows.Count * h, inside.W, MathF.Max(40, list.Bottom - inside.Y - rows.Count * h));
        var empty = Ui.Press(Ui.Id("tree empty"), below, false);
        if (empty.Pressed) Studio.Select();
        if (empty.RightClicked) { Studio.Select(); Context(); }
        Dropping(inside, h, below);
    }
    static void Deep(Node n, bool on) { foreach (var c in n.children) { if (on) open.Add(c.Id); else open.Remove(c.Id); Deep(c, on); } }
    static void Dropping(Rect inside, float h, Rect below)
    {
        if (Studio.Carried is not { } c) return;
        Node? parent = null; int order = -1; bool here = false;
        if (drop is { } d && d.row < rows.Count)
        {
            var (n, depth, _, _) = rows[d.row]; here = true; var row = new Rect(inside.X, inside.Y + d.row * h, inside.W, h);
            if (d.part == .5f) { parent = n; Ui.Outline(row.Shrink(4, 0), Skin.Accent, 1.5f, 4); }
            else { parent = n.Parent; order = n.Order + (d.part == 1 ? 1 : 0); Ui.Box(new Rect(row.X + 24 + depth * 14, (d.part == 1 ? row.Bottom : row.Y) - 1, row.W - 30 - depth * 14, 2), Skin.Accent, 1); }
        }
        else if (Ui.Over(below)) { here = true; Ui.Box(new Rect(below.X + 8, below.Y, below.W - 16, 2), Skin.Accent, 1); }
        if (!here || !Studio.Dropped) return;
        Studio.Carried = null;
        if (c.What is Node dragged)
        {
            var nodes = Studio.Selected.Contains(dragged) ? Studio.Selected.ToList() : [dragged];
            for (var p = parent; p != null; p = p.Parent) if (nodes.Contains(p)) return;
            History.Hang(nodes, parent, order); if (parent != null) open.Add(parent.Id);
        }
        else if (c.What is string path && Files.Instance(path) is { } made) { if (parent != null) { made.SetParent(parent, false); made.LocalPosition = default; open.Add(parent.Id); } History.Made($"add {made.Name}", [made]); }
    }
    public static void Name(Node n, string to) { int id = n.Id; var old = n.Name; n.Name = to; History.Add($"rename to {to}", () => { if (World.ById(id) is { } x) x.Name = old; }, () => { if (World.ById(id) is { } x) x.Name = to; }); }

    // ---- making things
    static readonly (string name, string icon, string group, Func<Node> make)[] things =
    [
        ("Empty node", "circle-dashed", "Basics", () => World.Spawn("Node")),
        ("Box", "box", "Shapes", () => Solid("Box", Mesh.Cube)), ("Ball", "circle", "Shapes", () => Solid("Ball", Mesh.Ball())), ("Cylinder", "cylinder", "Shapes", () => Solid("Cylinder", Mesh.Cylinder())),
        ("Capsule", "pill", "Shapes", () => Solid("Capsule", Mesh.Capsule())), ("Cone", "cone", "Shapes", () => Solid("Cone", Mesh.Cone())), ("Floor", "square", "Shapes", () => Solid("Floor", Mesh.Box(20, .2f, 20), -.1f)), ("Rock", "mountain", "Shapes", () => Solid("Rock", Mesh.Rock(1, Random.Shared.Next(1, 999)))),
        ("Sun", "sun", "Light", () => { var n = World.Spawn("Sun", new(0, 10, 0), Maths.Angles(42, -35)); n.Add<Light>(l => { l.Kind = LightKind.Sun; l.Power = 8; l.Shadows = true; }); return n; }),
        ("Lamp", "lightbulb", "Light", () => One<Light>("Lamp", l => l.Shadows = true)), ("Spotlight", "lamp-desk", "Light", () => Down(One<Light>("Spotlight", l => { l.Kind = LightKind.Spot; l.Power = 150; l.Range = 20; l.Shadows = true; }))),
        ("Light panel", "panel-top", "Light", () => Down(One<Light>("Light panel", l => { l.Kind = LightKind.Area; l.Power = 40; l.Shadows = true; }))), ("Ceiling lamp", "lamp-ceiling", "Light", () => { var n = One<Fixture>("Ceiling lamp"); n.Position += Vector3.UnitY * 2.7f; return n; }),
        ("House", "house", "Buildings", () => One<Building>("House", b =>
        {
            b.Room("hall", 0, 0, 6, 5); b.Room("room", 6, 0, 4, 5); b.Door("hall", Side.South); b.Door("hall", "room"); b.Window("hall", Side.South, at: 1.4f); b.Window("room", Side.East); b.Window("hall", Side.North, 1.8f); b.Light("hall", 2); b.Light("room");
        })), ("Door", "door-open", "Buildings", () => One<Door>("Door")),
        ("Camera", "camera", "Basics", () => One<Camera>("Camera")), ("Zone", "frame", "Basics", () => One<Zone>("Zone")),
        ("Terrain", "mountain", "World", () => One<Terrain>("Terrain")), ("Blocks", "boxes", "World", () => One<Blocks>("Blocks")), ("Asteroid", "orbit", "World", () => Mass(VolumeKind.Asteroid)), ("Floating island", "cuboid", "World", () => Mass(VolumeKind.Island)), ("Planet", "globe", "World", () => Mass(VolumeKind.Planet)), ("Meadow", "sprout", "World", () => { var s = World.Meadow(); s.Node.Name = "Meadow"; return s.Node; }), ("Forest", "trees", "World", () => { var s = World.Forest(); s.Node.Name = "Forest"; return s.Node; }),
        ("Line", "spline", "World", () => One<Spline>("Line", s => s.Points = [new(-8, 0, 0), new(0, 0, 3), new(8, 0, 0)])), ("Road", "road", "World", () => { var n = One<Spline>("Road", s => s.Points = [new(-20, 0, 0), new(0, 0, 8), new(20, 0, 0)]); n.Add<Road>(); return n; }),
        ("River", "waves", "World", () => { var n = One<Spline>("River", s => s.Points = [new(-30, 0, 0), new(0, 0, 10), new(30, 0, 0)]); n.Add<River>(); return n; }), ("Lake", "droplets", "World", () => One<Lake>("Lake")), ("Liquid", "waves", "World", () => One<Liquid>("Liquid", l => { l.Size = new(4, 2, 4); l.Level = .5f; })), ("Spout", "droplets", "World", () => { var n = One<Spout>("Spout"); n.Position += Vector3.UnitY * 1.5f; return n; }),
        ("Player, seen from behind", "person-standing", "People", () => { var n = One<Character>("Player"); n.Add<ThirdPerson>(); Someone("scout").SetParent(n, false); return n; }),
        ("Player, first person", "scan-eye", "People", () => { var n = One<Character>("Player"); n.Add<FirstPerson>(); return n; }),
        ("Person", "person-standing", "People", () => Someone("woman")), ("Robot", "bot", "People", () => Someone("lark")),
        ("Decal", "image", "Effects", () => { var n = One<Decal>("Decal"); n.Rotation = Maths.Angles(90, 0); n.LocalScale = new(2, 2, 1); return n; }), ("Fire", "flame", "Effects", () => { var n = Fx.Blaze(default, 1.5f).Node; n.Name = "Fire"; return n; }), ("Smoke", "cloud", "Effects", () => { var n = Fx.Plume(default).Node; n.Name = "Smoke"; return n; }),
        ("Particles", "sparkles", "Effects", () => One<Particles>("Particles", p => { p.Rate = 60; p.Velocity = Vector3.UnitY * 2; p.Spread = .5f; })),
        ("Cloth", "flag", "Effects", () => { var n = One<Cloth>("Cloth"); n.Position += Vector3.UnitY * 2; return n; }), ("Reflection probe", "globe", "Light", () => { var n = One<Probe>("Reflection probe"); n.Position += Vector3.UnitY * 2; return n; }),
        ("Fire", "flame", "Effects", () => { var n = Fx.Fire(default); n.Name = "Fire"; return n; }), ("Smoke", "cloud", "Effects", () => { var n = Fx.SmokeColumn(default); n.Name = "Smoke"; return n; }),
        ("Sound", "volume-2", "Sound", () => One<SoundSource>("Sound")),
        ("Sprite", "image", "2D", () => One<Sprite>("Sprite")), ("Tilemap", "grid-3x3", "2D", () => One<Tilemap>("Tilemap")), ("2D camera", "video", "2D", () => One<FlatCamera>("Camera")), ("2D lamp", "lamp", "2D", () => One<FlatLight>("Lamp")),
        ("Mist", "cloud-fog", "2D", () => One<Mist>("Mist")), ("Motes in the air", "sparkles", "2D", () => One<Motes>("Motes")), ("Pool", "waves", "2D", () => One<Pool>("Pool")), ("Room for the camera", "square-dashed", "2D", () => One<Room>("Room")),
        ("Hero, seen from the side", "person-standing", "2D", () => One<Platformer>("Hero")), ("Hero, seen from above", "person-standing", "2D", () => One<TopDown>("Hero")),
    ];
    static Node Solid(string name, Mesh mesh, float y = float.NaN) { var n = World.Show(mesh, new Material("#c9ccd0", .55f) { Name = name.ToLowerInvariant() }, new(0, float.IsNaN(y) ? -mesh.Bounds.Min.Y : y, 0), null, BodyKind.Static); n.Name = name; return n; }
    static Node Someone(string who) { var n = World.Model($"engine/models/{who}.glb").Node; n.Name = char.ToUpperInvariant(who[0]) + who[1..]; n.Add<Animator>(); n.Add<Gait>(); return n; }
    static Node Down(Node n) { n.Rotation = Maths.Angles(90, 0); return n; }
    static Node Mass(VolumeKind kind) { float radius = kind switch { VolumeKind.Planet => 60, VolumeKind.Island => 30, _ => 15 }; var n = One<Volume>(kind == VolumeKind.Island ? "Floating island" : kind.ToString(), v => { v.Kind = kind; v.Radius = radius; }); n.Position = Stage.Center() + Vector3.UnitY * radius * 1.2f; return n; }
    static Node One<T>(string name, Action<T>? set = null) where T : Component, new() { var n = World.Spawn(name); n.Add<T>(c => set?.Invoke(c)); return n; }
    public static IEnumerable<Finder.Entry> Things(string before = "") => things.Select(t => new Finder.Entry(before + t.name, t.icon, () => Put(t.make(), t.group != "World"), t.group));
    static void Put(Node n, bool place)
    {
        n.Name = Studio.FreeName(n.Name, n);
        var lamp = n.Get<Light>(); if (place && lamp?.Kind != LightKind.Sun) n.Position += Stage.Center() + (lamp != null ? Vector3.UnitY * 2.5f : default);
        World.Settle(n);
        History.Made($"add {n.Name}", [n]);
    }
    public static void AddMenu(Rect? below = null) => Finder.Open("Add to the scene", Things().Concat(Files.All(Kind.Model, Kind.Scene).Select(f => new Finder.Entry(Path.GetFileNameWithoutExtension(f), Files.Icon(f), () => { if (Files.Instance(f) is { } n) { n.Position += Stage.Center(); World.Settle(n); History.Made($"add {n.Name}", [n]); } }, f, Preview: f))), below is { } b ? new(b.X - 280, b.Y, 306, b.H) : null);
    public static void Context()
    {
        var s = Studio.Selected; bool any = s.Count > 0, one = s.Count == 1;
        List<Skin.Item> items = [new("Add…", "plus", "Shift A", () => AddMenu()) ];
        if (one) items.Add(new("Add inside", "corner-down-right", "", () => { var n = s[0].Spawn("Node"); open.Add(s[0].Id); History.Made("add a node", [n]); Rename(n); }));
        if (any) items.AddRange([
            new("Group", "folder", "Ctrl G", Studio.Group), Skin.Item.Break,
            new("Cut", "scissors", "Ctrl X", Studio.Cut), new("Copy", "copy", "Ctrl C", Studio.Copy), new("Paste", "clipboard", "Ctrl V", Studio.Paste, Studio.CanPaste), new("Duplicate", "copy-plus", "Ctrl D", Studio.Duplicate), new("Rename", "text-cursor-input", "F2", () => Rename(s[^1]), one), Skin.Item.Break,
            new("Show", "focus", "F", () => Stage.Frame(s)), new("Drop to the ground", "arrow-down-to-line", "End", Studio.DropDown), new("Let it fall and settle", "package-open", "Shift End", Studio.Settle), Skin.Item.Break,
            new("Save as a reusable scene…", "package", "", () => Studio.MakePrefab(s[0]), one && s[0].Prefab == null), new("Open its scene", "package-open", "", () => Studio.TryOpen(s[0].Prefab!), one && s[0].Prefab != null), new("Put its changes into its scene", "package-check", "", () => Studio.IntoFile(s[0]), one && s[0].Prefab != null), new("Make it like its scene again", "rotate-ccw", "", () => Studio.LikeFile(s[0]), one && s[0].Prefab != null), new("Unpack into plain nodes", "ungroup", "", () => { int id = s[0].Id; var old = s[0].Prefab; s[0].Prefab = null; History.Add("unpack", () => World.ById(id)!.Prefab = old, () => World.ById(id)!.Prefab = null); }, one && s[0].Prefab != null), Skin.Item.Break,
            new("Delete", "trash-2", "Del", () => History.Delete(Studio.Selected.ToList()), Danger: true)]);
        else items.Add(new("Paste", "clipboard", "Ctrl V", Studio.Paste, Studio.CanPaste));
        Skin.Menu(items);
    }
}
