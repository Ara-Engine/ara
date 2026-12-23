namespace Ara.Editor;

/// <summary>The view of a 2D scene. It is on by itself as soon as the scene has something flat in it.</summary>
static class Plane
{
    public static bool On => FlatPart.all.Count > 0 || World.Find<FlatCamera>() != null;
    static Vector2 at; static float height = 14; static (Vector2 at, float height)? goal; static bool grabbed, fresh = true, was;
    /// <summary>The point of the world under the pointer.</summary>
    public static Vector2 Pointer { get { var p = Stage.Pointer().from; return new(p.X, p.Y); } }
    public static Vector3 Center => new(Studio.State.Snap ? Vector2.Round(at) : at, 0);
    public static void Show(Bounds b) => goal = (new(b.Center.X, b.Center.Y), Math.Clamp(MathF.Max(b.Size.Y * 1.5f, b.Size.X * 1.5f / MathF.Max(.2f, Stage.View.W / MathF.Max(1, Stage.View.H))), 3, 400));
    /// <summary>Moving about: middle or right button drags, the wheel comes closer to the pointer, and the arrows and WASD with the right button held.</summary>
    public static void Fly(bool hovered)
    {
        if (!was) { was = true; if (World.Find<FlatCamera>() is { } c) { at = new(c.Position.X, c.Position.Y); height = c.Height * 1.25f; } else if (Tilemap.Span is { } s) at = Vector2.Min((s.low + s.high) / 2, s.low + new Vector2(.8f, .45f) * height); Stage.Yaw = Stage.Pitch = 0; fresh = true; }
        bool Held(Key k) => Input.Down(k) && (grabbed || Input.Pressed(k) && hovered && !Skin.Asking); grabbed = Held(Key.Mouse3) || Held(Key.Mouse2); float pixel = height / MathF.Max(1, Stage.View.H * Studio.Zoom);
        if (grabbed) { at += new Vector2(-Input.MouseDelta.X, Input.MouseDelta.Y) * pixel; if (Input.MouseDelta != default) goal = null; Ui.Cursor(5); at += new Vector2(Input.Axis(Key.A, Key.D), Input.Axis(Key.S, Key.W)) * height * App.FrameStep; }
        if (hovered && Input.Wheel.Y != 0 && !Input.Down(Key.LeftCtrl) && !Input.Down(Key.LeftShift)) { var p = Pointer; float next = Math.Clamp(height * MathF.Pow(.87f, Input.Wheel.Y), 1.5f, 400); at = p + (at - p) * (next / height); height = next; goal = null; }
        if (goal is { } g) { float k = 1 - MathF.Exp(-App.FrameStep * 13); at = Vector2.Lerp(at, g.at, k); height = Maths.Lerp(height, g.height, k); if ((at - g.at).Length() < .002f * height && MathF.Abs(height - g.height) < .002f * height) goal = null; }
        Stage.At = new(at, -10); Stage.Flat = height; Stage.Away = 10;
    }
    /// <summary>The scene as its own camera lights it, but wherever one looks.</summary>
    public static void Send()
    {
        float zoom = Studio.Zoom; Ara.Flat.Window = ((int)MathF.Max(32, Stage.View.W * zoom), (int)MathF.Max(32, Stage.View.H * zoom)); var look = World.Find<FlatCamera>() ?? Ara.Flat.Defaults;
        Ara.Flat.Send(at, height, look, false, fresh); fresh = false;
    }
    public static void Leave() { if (was) { was = false; Ara.Flat.Off(); Stage.Flat = 0; } }

    /// <summary>What is in front at a point. Maps count where they have a tile.</summary>
    public static Node? Under(Vector2 p)
    {
        FlatPart? best = null; int front = int.MinValue; float least = float.MaxValue;
        foreach (var f in FlatPart.all)
        {
            if (f.Node.Helper || !f.running || f.Box is not { } box) continue; var at = f.Node.ToLocal(new(p, f.Position.Z)); if (at.X < box.Min.X || at.Y < box.Min.Y || at.X > box.Max.X || at.Y > box.Max.Y) continue;
            int depth = (int)f.Depth + f.Order; if (f is Tilemap map) { depth = int.MinValue; foreach (var l in map.Layers) if (l.Shown && map.Tile(p) is var (x, y) && l[x, y] != 0) depth = Math.Max(depth, (int)l.Depth + l.Order); if (depth == int.MinValue) continue; }
            float size = box.Size.X * box.Size.Y; if (depth > front || depth == front && size < least) { front = depth; least = size; best = f; }
        }
        return best?.Node;
    }
    /// <summary>Make something out of an image, an Aseprite file or a map from Tiled.</summary>
    public static Node? Instance(string path)
    {
        if (Files.Kind(path) == Kind.Map) { var m = World.Spawn(Path.GetFileNameWithoutExtension(path)).Add<Tilemap>(); m.Load(path); return m.Node; }
        if (Sheet.Load(path) is not { } sheet) return null; var n = World.Spawn(Path.GetFileNameWithoutExtension(path)); n.Add<Sprite>(s => s.Sheet = sheet); return n;
    }
    static Node? ghost;
    /// <summary>A file that is dragged over the view shows where it will be. Images only count in a 2D scene, elsewhere they are for materials.</summary>
    public static bool Drop(Rect r)
    {
        void Away() { if (ghost is { Alive: true }) ghost.Destroy(); ghost = null; }
        if (Studio.Carried?.What is not string path || !(Files.Kind(path) is Kind.Sheet or Kind.Map || On && Files.Kind(path) == Kind.Texture) || !Ui.Over(r)) { Away(); return false; }
        ghost ??= Instance(path); if (ghost == null) return false; ghost.Helper = true; ghost.Position = On ? new(Studio.Snapping ? Vector2.Round(Pointer * 16) / 16 : Pointer, 0) : default;
        if (Studio.Dropped) { var n = ghost; ghost = null; n.Helper = false; n.Name = Studio.FreeName(Path.GetFileNameWithoutExtension(path), n); History.Made($"add {n.Name}", [n]); Studio.Carried = null; }
        return true;
    }
}

/// <summary>Paints tiles: brush, rectangle, fill, pick and erase, on the layers of the chosen map.</summary>
static class Painter
{
    static bool on; static int tool; static int layer; static (int w, int h, int[] cells) stamp = (1, 1, [0]); static bool single; static bool working; static (int x, int y) from, last; static readonly Dictionary<(int, int), int> before = [];
    static Tilemap? map; static (int x, int y)? corner;
    static readonly (string name, string icon, string keys)[] tools = [("Brush", "paintbrush", "B"), ("Rectangle", "square", "U"), ("Fill", "paint-bucket", "I"), ("Pick from the map", "pipette", "O"), ("Erase", "eraser", "P")];
    public static Tilemap? Map => map is { Alive: true, Node.Helper: false } && !Studio.Selected.Any(n => n.Get<Tilemap>() is { } t && t != map) ? map : map = Studio.Selected.Select(n => n.Get<Tilemap>()).FirstOrDefault(t => t != null) ?? World.Find<Tilemap>();
    public static bool Active { get => on && Map != null; set { on = value; if (value && Map is { } m) { Studio.Tool = Tool.Select; if (stamp.cells.All(c => c == 0)) Take(m, 0); } } }
    static TileLayer? Layer => Map is { Layers.Count: > 0 } m ? m.Layers[Math.Clamp(layer, 0, m.Layers.Count - 1)] : null;
    static void Take(Tilemap m, int kind) { if (m.Tiles is { } t && kind < t.Kinds.Count) { stamp = (1, 1, [m.Number(t.Kinds[kind].Name)]); if (tool > 2) tool = 0; } }

    public static void Keys() { for (int i = 0; i < tools.Length; ++i) if (Input.Pressed(Enum.Parse<Key>(tools[i].keys)) && i != 0) tool = i; if (Input.Pressed(Key.B)) { if (tool == 0) Active = false; else tool = 0; } }

    // ---- the panel
    public static bool Panel(Rect r)
    {
        var m = Map!; const float w = 236; float cell = 40, high = MathF.Min(r.H - 70, 430); var b = new Rect(r.X + 10, r.Y + 52, w, high);
        Ui.Shadow(b.Shift(0, 3), Color.Black.Fade(.3f), 14, 8); Ui.Glass(b, "#15181cd9", 8); Ui.Outline(b, "#ffffff17", 1, 8); var i = b.Shrink(8); var row = i.CutTop(28, 6);
        for (int k = 0; k < tools.Length; ++k) if (Skin.Tool(row.CutLeft(28, 4), tools[k].icon, tools[k].name, tool == k, tools[k].keys)) tool = k;
        if (Skin.Tool(row.CutRight(24), "x", "Stop painting", keys: "Esc")) on = false;
        if (m.Tiles?.Sheet is not { } sheet) { Skin.Note(i, "grid-3x3", "No tiles yet", "Give the map an image in its Tiles field on the right."); return Ui.Over(b); }
        row = i.CutTop(26, 6); var l = Layer;
        if (l != null && Skin.Tool(row.CutRight(26, 2), l.Shown ? "eye" : "eye-off", l.Shown ? "Hide this layer here" : "Show this layer")) l.Shown = !l.Shown;
        if (Skin.Tool(row.CutRight(26, 2), "plus", "Add a layer")) Skin.Menu(new[] { Depth.Far, Depth.Back, Depth.Behind, Depth.Main, Depth.Front, Depth.Near }.Select(d => new Skin.Item(d switch { Depth.Main => "Beside the ground, solid", < Depth.Main => $"Behind the hero, {d}", _ => $"In front of the hero, {d}" }, Do: () => Add(m, d))));
        if (Skin.Flat(row, l == null ? "no layer" : $"{l.Name}, {l.Depth}", "layers", "The layer that is painted on", align: Align.Left)) Skin.Menu(m.Layers.Select((x, n) => new Skin.Item($"{x.Name}, {x.Depth}", On: x == l, Do: () => layer = n)));
        row = i.CutTop(26, 6); if (Skin.Flat(row.CutLeft(row.W / 2 - 2, 4), "Kinds", null, "Tiles with a meaning, whose edges fit themselves", !single)) single = false; if (Skin.Flat(row, "Single tiles", null, "The image itself. Drag over several to paint them together", single)) single = true;
        var image = sheet.Image; Rect Uv(int tile) { var f = sheet.Frames[Math.Clamp(tile, 0, sheet.Frames.Count - 1)]; return new((float)f.X / image.Width, (float)f.Y / image.Height, (float)f.Width / image.Width, (float)f.Height / image.Height); }
        if (!single)
        {
            int columns = Math.Max(1, (int)(i.W / (cell + 4))); using var scroll = Ui.Scroll(i, "kinds", (m.Tiles.Kinds.Count + columns - 1) / columns * (cell + 4), out var inside);
            for (int k = 0; k < m.Tiles.Kinds.Count; ++k)
            {
                var kind = m.Tiles.Kinds[k]; var box = new Rect(inside.X + k % columns * (cell + 4), inside.Y + k / columns * (cell + 4), cell, cell); if (box.Bottom < i.Y || box.Y > i.Bottom) continue; var id = Ui.Id("kind" + k); var a = Ui.Press(id, box); int number = m.Names.IndexOf(kind.Name) + 1; bool chosen = number > 0 && stamp is (1, 1, [var c]) && (c & 0xffff) == number;
                Ui.Box(box, Color.White.Fade(a.Hover ? .14f : .06f), 5); if (kind.Tiles.Length > 0) Ui.Image(box.Shrink(4), image, uv: Uv(kind.Tiles[0])); if (chosen) Ui.Outline(box, Skin.Accent, 2, 5); Skin.Tip(id, a, box, kind.Name + (kind.Solid != Solid.None ? $", {Skin.Words(kind.Solid.ToString()).ToLowerInvariant()} ground" : "")); if (a.Clicked) Take(m, k);
            }
        }
        else
        {
            float scale = MathF.Max(i.W / image.Width, 1.5f), tw = (m.Tiles.Width + m.Tiles.Gap) * scale, th = (m.Tiles.Height + m.Tiles.Gap) * scale; int columns = Math.Max(1, (image.Width - m.Tiles.Margin + m.Tiles.Gap) / (m.Tiles.Width + m.Tiles.Gap)), rows = sheet.Frames.Count / columns;
            using var scroll = Ui.Scroll(i, "single", image.Height * scale, out var inside); float slide = MathF.Max(0, image.Width * scale - i.W) * Maths.Clamp01((Ui.Mouse.X - i.X) / i.W); var whole = new Rect(inside.X - slide, inside.Y, image.Width * scale, image.Height * scale); Ui.Image(whole, image);
            (int x, int y) At(Vector2 p) => (Math.Clamp((int)((p.X - whole.X) / tw), 0, columns - 1), Math.Clamp((int)((p.Y - whole.Y) / th), 0, rows - 1)); var a = Ui.Press(Ui.Id("sheet"), inside); var now = At(Ui.Mouse); if (a.Pressed) corner = now;
            if (corner is { } c || a.Hover) { c = corner ?? now; int x0 = Math.Min(c.x, now.x), y0 = Math.Min(c.y, now.y), nx = Math.Abs(c.x - now.x) + 1, ny = Math.Abs(c.y - now.y) + 1; Ui.Outline(new(whole.X + x0 * tw, whole.Y + y0 * th, nx * tw, ny * th), Skin.Accent, 2);
                if (corner != null && Input.Released(Key.Mouse1)) { corner = null; var cells = new int[nx * ny]; for (int y = 0; y < ny; ++y) for (int x = 0; x < nx; ++x) cells[(ny - 1 - y) * nx + x] = m.Number(m.Tiles.Single((y0 + y) * columns + x0 + x).Name); stamp = (nx, ny, cells); if (tool > 2) tool = 0; } }
        }
        return Ui.Over(b);
    }
    static void Add(Tilemap m, Depth d)
    {
        var made = new TileLayer { Name = Enumerable.Range(1, 99).Select(n => n == 1 ? d.ToString() : $"{d} {n}").First(n => m.Layers.All(l => l.Name != n)), Depth = d, Solid = d == Depth.Main }; var find = History.Find(m);
        m.Layers.Add(made); layer = m.Layers.Count - 1; History.Add("add a layer", () => (find() as Tilemap)?.Layers.RemoveAll(l => l.Name == made.Name), () => (find() as Tilemap)?.Layers.Add(made));
    }

    // ---- in the view
    static int Stamped(int x, int y) { var (w, h, c) = stamp; return c[((y - from.y) % h + h) % h * w + ((x - from.x) % w + w) % w]; }
    static void Put(Tilemap m, TileLayer l, int x, int y, int cell) { if (l[x, y] == cell) return; before.TryAdd((x, y), l[x, y]); m.Put(x, y, cell, l); }
    public static void Work()
    {
        var m = Map!; if (Layer is not { } l || m.Tiles == null) return; var p = Plane.Pointer - (Ara.Flat.Eye - new Vector2(m.Position.X, m.Position.Y)) * l.Distance; var (x, y) = m.Tile(p); bool erase = tool == 4 || Input.Down(Key.LeftShift); var (w, h, _) = erase && tool != 1 ? (1, 1, stamp.cells) : stamp;
        var line = erase ? Skin.Red : Skin.Accent; void Mark(int a, int b, Color c) { var ring = m.Corners(a, b); for (int i = 0; i < ring.Length; ++i) Sketch.Line(new(ring[i], 0), new(ring[(i + 1) % ring.Length], 0), c); }
        bool box = tool == 1 && working; int x0 = box ? Math.Min(from.x, x) : x, y0 = box ? Math.Min(from.y, y) : y, x1 = box ? Math.Max(from.x, x) : x + w - 1, y1 = box ? Math.Max(from.y, y) : y + h - 1;
        if (m.Shape == TileShape.Square) { var a = m.Middle(x0, y0); var b = m.Middle(x1, y1); var half = m.Middle(1, 1) - m.Middle(0, 0); Sketch.Box(new((a + b) / 2, 0), new(b - a + half, 0), null, line); } else for (int j = y0; j <= y1; ++j) for (int i = x0; i <= x1; ++i) Mark(i, j, line);
        if (Input.Pressed(Key.Mouse1) && !Input.Down(Key.LeftAlt))
        {
            if (tool == 3 || Input.Down(Key.LeftCtrl)) { if (l[x, y] is var c && c == 0) foreach (var (other, n) in m.Layers.Select((o, n) => (o, n))) if (other.Shown && other[x, y] != 0) { layer = n; c = other[x, y]; } if (c != 0) { stamp = (1, 1, [c]); tool = 0; } return; }
            working = true; before.Clear(); from = last = (x, y); if (tool == 2) Flood(m, l, x, y, erase ? 0 : null);
        }
        if (!working) return;
        if (tool is 0 or 4)
        {
            // Everything between the last picture and this one, however fast the hand was
            int n = Math.Max(1, Math.Max(Math.Abs(x - last.x), Math.Abs(y - last.y))); for (int k = 0; k <= n; ++k) { int a = last.x + (int)MathF.Round((x - last.x) * k / (float)n), b = last.y + (int)MathF.Round((y - last.y) * k / (float)n); for (int j = 0; j < h; ++j) for (int i = 0; i < w; ++i) Put(m, l, a + i, b + j, erase ? 0 : Stamped(a + i, b + j)); } last = (x, y);
        }
        if (Input.Down(Key.Mouse1)) return; working = false; if (tool == 1) for (int j = y0; j <= y1; ++j) for (int i = x0; i <= x1; ++i) Put(m, l, i, j, erase ? 0 : Stamped(i, j));
        if (before.Count == 0) return; var find = History.Find(m); var name = l.Name; var cells = before.Select(e => (e.Key.Item1, e.Key.Item2, was: e.Value, now: l[e.Key.Item1, e.Key.Item2])).ToArray();
        void Again(bool back) { if (find() is Tilemap t && t.Layers.Find(q => q.Name == name) is { } on) foreach (var (a, b, was, now) in cells) t.Put(a, b, back ? was : now, on); } History.Add(erase ? "erase tiles" : "paint tiles", () => Again(true), () => Again(false));
    }
    static void Flood(Tilemap m, TileLayer l, int x, int y, int? with)
    {
        int old = l[x, y]; if (old == (with ?? Stamped(x, y)) && stamp.cells.Length == 1) return; var next = new Queue<(int, int)>(); var seen = new HashSet<(int, int)> { (x, y) }; next.Enqueue((x, y)); (int, int)[] sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        // An empty place is filled no farther than the view, or it would never end.
        var half = Ara.Flat.Size / 2; bool Inside(int a, int b) { var d = m.Middle(a, b) - Ara.Flat.Eye; return MathF.Abs(d.X) < half.X + 2 && MathF.Abs(d.Y) < half.Y + 2; }
        while (next.TryDequeue(out var c) && seen.Count < 40000) { Put(m, l, c.Item1, c.Item2, with ?? Stamped(c.Item1, c.Item2)); foreach (var (dx, dy) in sides) { var to = (c.Item1 + dx, c.Item2 + dy); if (l[to.Item1, to.Item2] == old && (old != 0 || Inside(to.Item1, to.Item2)) && seen.Add(to)) next.Enqueue(to); } }
    }
}
