using System.Collections;
namespace Ara.Editor;

/// <summary>Shows and changes the properties of whatever is selected. Everything comes from the public members of the classes, so game code appears here without extra work.</summary>
static partial class Inspector
{
    static readonly HashSet<string> closed = [], opened = []; static string filter = "", tags = "";
    static readonly Dictionary<uint, float> heights = [];
    const float H = 24, Pitch = 28;
    static Rect list; // visible part, for skipping what is scrolled away
    static bool Seen(Rect r) => r.Bottom > list.Y && r.Y < list.Bottom;

    public static void Draw(Rect r)
    {
        var s = Studio.Selected; if (Timeline.Inspecting) { Cues(r); return; } if (Graph.Inspecting) { States(r); return; }
        if (s.Count > 0) { Node(r, s); return; }
        if (Studio.Asset is { } path) { Asset(r, path); return; }
        Skin.Note(r, "mouse-pointer-click", "Nothing selected", "Click something in the scene, the hierarchy or the assets to see and change it here.");
    }
    static void Scrolled(Rect r, string name, Action<Ref> content)
    {
        var id = Ui.Id(name); float h = heights.GetValueOrDefault(id, 400); list = r;
        using var scroll = Ui.Scroll(r, name, h, out var inside);
        var at = new Ref { Area = new(inside.X, inside.Y, inside.W, 1e6f) };
        content(at); End(at);
        heights[id] = at.Area.Y - inside.Y + 60;
    }
    /// <summary>The space that is left, shared by everything that takes rows from it.</summary>
    public sealed class Ref { public Rect Area; public Rect Take(float h, float gap = 0) => Area.CutTop(h, gap); }

    // ---- a node
    static void Node(Rect r, List<Node> s)
    {
        var n = s[^1];
        var head = r.CutTop(s.Count > 1 ? 66 : 74).Shrink(12, 9);
        var line = head.CutTop(26, 6);
        bool active = n.Active;
        if (Skin.Tool(line.CutLeft(24, 4), active ? "eye" : "eye-off", active ? "Visible and running. Click to switch it off" : "Switched off", false)) { var ids = s.Select(x => x.Id).ToArray(); void Go(bool v) { foreach (int i in ids) if (World.ById(i) is { } x) x.Active = v; } Go(!active); History.Add(active ? "switch off" : "switch on", () => Go(active), () => Go(!active)); }
        if (s.Count > 1) Ui.Text($"{s.Count} nodes", line, 15, Skin.Text, font: Font.Strong);
        else { var name = n.Name; var old = Ui.Theme; Ui.Theme = title; if (Ui.Field(line, "name", ref name) && name.Trim() != "") Tree.Name(n, name.Trim()); Ui.Theme = old; }
        var second = head.CutTop(22);
        if (n.Prefab != null) Copy(second, n);
        else if (s.Count == 1)
        {
            Ui.Icon("tag", new(second.X + 4, second.Y, 16, 22), 13, Skin.Faint); tags = string.Join(", ", n.Tags.Order());
            var t = tags; if (Ui.Field(new(second.X + 28, second.Y, second.W - 28, 22), "tags", ref t, "Tags, such as enemy, door", frame: false))
            { int id = n.Id; string[] was = [.. n.Tags], now = t.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries); void Go(string[] to) { if (World.ById(id) is { } x) { x.Tags.Clear(); x.Tag(to); } } Go(now); History.Add("change tags", () => Go(was), () => Go(now)); }
        }
        else Ui.Text("Changes go to all of them", second, 12, Skin.Faint);
        Scrolled(r, "node", at =>
        {
            at.Take(6);
            Transform(at, s);
            foreach (var c in n.components.ToArray()) Component(at, s, n, c);
            End(at); at.Take(10);
            var add = at.Take(32).Shrink(12, 0);
            if (Ui.Button(add, "Add component", icon: "plus")) Parts(s, add);
        });
    }
    static (int id, int version, List<string> lines) copy;
    /// <summary>The scene this node is a copy of, and what is different in it.</summary>
    static void Copy(Rect r, Node n)
    {
        if (copy.id != n.Id || copy.version != History.Version && !Input.Down(Key.Mouse1)) copy = (n.Id, History.Version, World.Changed(n));
        var lines = copy.lines; var label = lines.Count == 0 ? "Open" : lines.Count == 1 ? "1 change" : $"{lines.Count} changes"; var button = r.CutRight(MathF.Max(60, Ui.Measure(label, 13) + 22), 4);
        Ui.Icon("package", new(r.X + 4, r.Y, 16, r.H), 13, Skin.Blue); Ui.Text(n.Prefab!, new Rect(r.X + 28, r.Y, r.W - 28, r.H), 12, Skin.Blue);
        if (!Skin.Flat(button, label, tip: lines.Count == 0 ? "Open the scene this is a copy of" : "What is different from its scene")) return;
        if (lines.Count == 0) { Studio.TryOpen(n.Prefab!); return; }
        Skin.Menu([.. lines.Take(14).Select(l => new Skin.Item(l, "dot", Enabled: false, Fact: true)), .. lines.Count > 14 ? (Skin.Item[])[new($"and {lines.Count - 14} more", "dot", Enabled: false, Fact: true)] : [], Skin.Item.Break,
            new("Put them into the scene, for all copies", "package-check", Do: () => Studio.IntoFile(n)), new("Take them back", "rotate-ccw", Do: () => Studio.LikeFile(n)), new("Open the scene", "package-open", Do: () => Studio.TryOpen(n.Prefab!))], new(button.X, button.Bottom + 2));
    }
    static readonly Theme title = new() { Shade = Color.Clear, Font = Font.Strong, Strong = Font.Strong, Size = 14.5f, Radius = 7, Pad = 14, Text = Skin.Text, Dim = Skin.Dim, Faint = Skin.Faint, Accent = Skin.Accent, Fill = "#ffffff0a", Hover = "#ffffff14" };
    public static void Parts(IReadOnlyList<Node> nodes, Rect? below = null)
    {
        var ids = nodes.Select(n => n.Id).ToArray();
        Finder.Open("Add component", Serial.Components.Values.Select(t => (t, menu: (MenuAttribute?)Attribute.GetCustomAttribute(t, typeof(MenuAttribute)))).OrderBy(x => x.t.Assembly != App.Game).ThenBy(x => x.menu?.Group ?? "Other").ThenBy(x => x.t.Name)
            .Select(x => new Finder.Entry(Skin.Words(x.t.Name), x.menu is { Icon: not "" } m ? m.Icon : x.t.Assembly == App.Game ? "braces" : "component", () =>
            {
                void Go() { foreach (int i in ids) World.ById(i)?.Add((Component)Activator.CreateInstance(x.t)!); }
                Go(); History.Add("add " + Skin.Words(x.t.Name).ToLowerInvariant(), () => { foreach (int i in ids) World.ById(i)?.components.FindLast(c => c.GetType() == x.t)?.Remove(); }, Go);
            }, Short(x.t))), below);
    }
    static string Short(Type t) { var text = Docs.Of(t); int stop = text.IndexOf(". ", StringComparison.Ordinal); return stop > 0 ? text[..stop] : text.TrimEnd('.'); }

    static uint card; static float from; static bool shut;
    /// <summary>Close the card of the part that was drawn last. Its height is known now, and used for the next frame.</summary>
    static void End(Ref at) { if (card == 0) return; if (!shut) at.Take(6); heights[card] = at.Area.Y - from; card = 0; at.Area.X -= 8; at.Area.W += 16; }
    /// <summary>The head of a part, which folds it away. What follows lies on the same card until the next head.</summary>
    static bool Header(Ref at, string key, string name, string icon, out Rect tools, string tip = "", bool dim = false)
    {
        End(at); at.Take(3, 3); at.Area.X += 8; at.Area.W -= 16; card = Ui.Id("card " + key); from = at.Area.Y; if (heights.TryGetValue(card, out float tall)) { var whole = new Rect(at.Area.X, from, at.Area.W, tall); Ui.Box(whole, Skin.Raised, 8); Ui.Outline(whole, Skin.Line, 1, 8); }
        var r = at.Take(32); tools = r;
        shut = closed.Contains(key); var a = Ui.Press(Ui.Id("head " + key), new(r.X, r.Y, r.W - 70, r.H), false);
        if (a.Clicked) { if (shut) closed.Remove(key); else closed.Add(key); }
        Skin.Tip(Ui.Id("head " + key), a, new(r.X, r.Y, 160, r.H), tip);
        Ui.Icon(shut ? "chevron-right" : "chevron-down", new(r.X + 8, r.Y, 14, r.H), 13, Color.Mix(Skin.Faint, Skin.Text, a.Warm));
        Ui.Icon(icon, new(r.X + 27, r.Y, 16, r.H), 14, dim ? Skin.Faint : Skin.Dim);
        Ui.Text(name, new Rect(r.X + 50, r.Y, r.W - 120, r.H), 13, dim ? Skin.Dim : Skin.Text, font: Font.Strong);
        return !shut;
    }

    // ---- place, turn, scale
    static (int id, Quaternion turn, Vector3 angles) angles;
    static void Transform(Ref at, List<Node> s)
    {
        var n = s[^1]; if (!Header(at, "Transform", "Transform", "axis-3d", out _)) return;
        if (angles.id != n.Id || angles.turn != n.LocalRotation) { var a = n.Angles; angles = (n.Id, n.LocalRotation, new(MathF.Round(a.X, 3) + 0f, MathF.Round(a.Y, 3) + 0f, MathF.Round(a.Z, 3) + 0f)); }
        var was = World.UsualPlace(n);
        void Row(string name, Vector3 now, Vector3 plain, float speed, Func<Node, Vector3> get, Action<Node, Vector3, int> put)
        {
            var r = at.Take(Pitch); if (!Seen(r)) return;
            var (label, field) = Split(r); bool other = now != plain;
            Ui.Text(name, label, 13, other ? was != null ? Skin.Blue : Skin.Text : Skin.Dim);
            var v = now; int changed = Three(field, name, ref v, speed, s.Count > 1 ? i => s.Any(x => MathF.Abs(get(x)[i] - get(n)[i]) > 1e-3f) : null);
            if (Reset(label, other)) { v = plain; changed = 3; }
            if (changed < 0) return;
            var before = s.Select(History.Place.Of).ToArray();
            foreach (var x in s) put(x, v, changed);
            foreach (var x in s) World.Settle(x);
            History.Moved(name.ToLowerInvariant(), before, "transform " + name);
        }
        static Vector3 Pick(Vector3 old, Vector3 now, int axis) => axis switch { 0 => old with { X = now.X }, 1 => old with { Y = now.Y }, 2 => old with { Z = now.Z }, _ => now };
        Row("Position", n.LocalPosition, was?.at ?? default, .02f, x => x.LocalPosition, (x, v, i) => x.LocalPosition = Pick(x.LocalPosition, v, i));
        Row("Rotation", angles.angles, was is { } old ? new(MathF.Round(old.angles.X, 3) + 0f, MathF.Round(old.angles.Y, 3) + 0f, MathF.Round(old.angles.Z, 3) + 0f) : default, .4f, x => x.Angles, (x, v, i) => { if (x == n) { x.LocalRotation = Maths.Angles(v); angles = (n.Id, x.LocalRotation, v); } else x.Angles = Pick(x.Angles, v, i); });
        Row("Scale", n.LocalScale, was?.scale ?? Vector3.One, .01f, x => x.LocalScale, (x, v, i) => x.LocalScale = Input.Down(Key.LeftShift) && i < 3 ? new(i == 0 ? v.X : i == 1 ? v.Y : v.Z) : Pick(x.LocalScale, v, i));
    }
    static (Rect label, Rect field) Split(Rect r) { r = r.Shrink(12, 2); float w = MathF.Min(170, r.W * .42f); return (new(r.X, r.Y, w - 8, r.H), new(r.X + w, r.Y, r.W - w, r.H)); }
    /// <summary>A small arrow back to the usual value, when the mouse is on the label of something changed.</summary>
    static bool Reset(Rect label, bool changed) => changed && Ui.Over(label) && Skin.Tool(new(label.Right - 18, label.Y + 2, 20, 20), "rotate-ccw", "Back to the usual value", size: 12);
    /// <summary>Which of the numbers changed, -1 for none.</summary>
    static int Three(Rect r, string name, ref Vector3 v, float speed, Func<int, bool>? mixed = null)
    {
        using var g = Ui.Group(name); float w = (r.W - 8) / 3; int hit = -1;
        for (int i = 0; i < 3; ++i) { float x = i == 0 ? v.X : i == 1 ? v.Y : v.Z; if (Ui.Number(new(r.X + i * (w + 4), r.Y, w, r.H), "xyz"[i].ToString(), ref x, speed, mark: i == 0 ? Skin.X : i == 1 ? Skin.Y : Skin.Z)) { hit = i; if (i == 0) v.X = x; else if (i == 1) v.Y = x; else v.Z = x; } else if (mixed?.Invoke(i) == true) Mixed(new(r.X + i * (w + 4), r.Y, w, r.H), "–", i == 0 ? Skin.X : i == 1 ? Skin.Y : Skin.Z); }
        return hit;
    }

    // ---- parts
    static Component? copied; static Dictionary<string, object?>? values;
    static void Component(Ref at, List<Node> s, Node n, Component c)
    {
        var type = c.GetType(); using var g = Ui.Group(type.Name + n.components.IndexOf(c));
        var same = Same(s, c); bool show = Header(at, type.Name, Skin.Words(type.Name) + (same.Count < s.Count ? $"  ({same.Count} of {s.Count})" : ""), Tree.IconOf(c), out var tools, Docs.Of(type), !c.Enabled);
        var more = tools.CutRight(34).Middle(24, 24);
        if (Skin.Tool(more, "ellipsis-vertical", "More")) More(n, c, new(more.X - 140, more.Bottom + 2));
        bool on = c.Enabled;
        if (Skin.Tool(tools.CutRight(26).Middle(24, 24), on ? "circle-check" : "circle", on ? "Running. Click to switch off" : "Switched off", color: on ? Skin.Green.Fade(.8f) : Skin.Faint, size: 14)) History.Set(on ? "switch off" : "switch on", Property.Of(type).First(p => p.Name == "Enabled"), [.. same.Select(History.Find)], !on);
        if (!show) return;
        at.Take(2);
        Properties(at, c, Property.Of(type).Where(p => p.Name != "Enabled"), (p, v) => History.Set(Skin.Words(p.Name).ToLowerInvariant() + " of " + n.Name, p, [.. same.Select(History.Find)], v), like: World.Usual(c), all: same);
        if (s.Count == 1) Extra(at, c);
    }
    static List<Component> Same(List<Node> s, Component c)
    {
        var type = c.GetType(); int nth = c.Node.components.Where(x => x.GetType() == type).ToList().IndexOf(c);
        return [.. s.Select(n => n.components.Where(x => x.GetType() == type).ElementAtOrDefault(nth)).OfType<Component>()];
    }
    static void More(Node n, Component c, Vector2 where)
    {
        var type = c.GetType(); int i = n.components.IndexOf(c);
        void Swap(int to) => History.Rework("reorder components", n, () => { n.components.RemoveAt(i); n.components.Insert(to, c); });
        void Kept() { var path = Preset.Keep(c, n.Name); Files.Refresh(); Skin.Say("Kept as " + path); }
        var presets = Preset.Of(type); bool taken = presets.Contains(n.Name, StringComparer.OrdinalIgnoreCase); // called like the node
        Skin.Menu([
            .. presets.Take(12).Select(p => new Skin.Item(p, "bookmark", Do: () => History.Rework("use the preset " + p, n, () => c.Use(p)))),
            new($"Keep as “{n.Name}”", "bookmark-plus", Do: () => { if (taken) Skin.Ask($"Replace the preset {n.Name}?", "Components that use it already keep their values.", "Replace", Kept); else Kept(); }), Skin.Item.Break,
            new("Copy values", "copy", Do: () => { copied = c; values = Property.Of(type).ToDictionary(p => p.Name, p => p.Get(c)); }),
            new("Paste values", "clipboard", Enabled: values != null && copied?.GetType() == type, Do: () => History.Rework("paste values", n, () => { foreach (var p in Property.Of(type)) if (values!.TryGetValue(p.Name, out var v)) p.Set(c, v); })),
            new("Usual values", "rotate-ccw", Do: () => History.Rework("reset values", n, () => { var plain = Activator.CreateInstance(type)!; foreach (var p in Property.Of(type)) p.Set(c, p.Get(plain)); })),
            Skin.Item.Break, new("Move up", "arrow-up", Enabled: i > 0, Do: () => Swap(i - 1)), new("Move down", "arrow-down", Enabled: i < n.components.Count - 1, Do: () => Swap(i + 1)),
            new("Open the code", "code", Enabled: type.Assembly == App.Game, Do: () => Studio.OpenCode(type)),
            Skin.Item.Break, new("Remove", "trash-2", Danger: true, Do: () => History.Rework("remove " + Skin.Words(type.Name).ToLowerInvariant(), n, c.Remove))], where);
    }
    /// <summary>Facts and buttons for some parts that plain properties do not show.</summary>
    static void Extra(Ref at, Component c)
    {
        void Fact(string text) { var r = at.Take(22).Shrink(12, 0); Ui.Text(text, r, 12, Skin.Faint); }
        switch (c)
        {
            case MeshView { Mesh: { } m }: var size = m.Bounds.Size; Fact($"{size.X:0.##} × {size.Y:0.##} × {size.Z:0.##} m"); break;
            case ModelView { Model: { } m }: Fact($"{m.Triangles:N0} triangles, {m.Parts.Count} parts, {m.Clips.Count} animations"); break;
            case Terrain t: Fact($"{t.Cell:0.##} m between heights. Press B to shape it."); break;
            case Volume or Blocks: Fact("Press B to dig and build."); break;
            case Spline l: Fact($"{l.Length:0.#} m long. Press T to move its points, Ctrl click adds one."); break;
            case Scatter f: if (Ui.Button(at.Take(28).Shrink(12, 0), "Plant again", icon: "refresh-cw")) f.Regrow(); break;
            case SoundSource { Sound: { } s }: if (Ui.Button(at.Take(28).Shrink(12, 0), "Listen", icon: "play")) s.Play(); break;
            case Cinema { Film: { } film } show: if (Ui.Button(at.Take(28).Shrink(12, 0), "Open the film", icon: "film")) Studio.Later(() => Timeline.Show(film, show)); break;
            case Animator { Moves: { } moves }: if (Ui.Button(at.Take(28).Shrink(12, 0), "Open the movements", icon: "workflow")) Studio.Later(() => Graph.Show(moves)); break;
            case Probe p: if (Ui.Button(at.Take(28).Shrink(12, 0), "Capture again", icon: "refresh-cw")) p.Refresh(); break;
        }
    }

    // ---- properties
    static readonly Dictionary<Type, object?> plain = [];
    static readonly Dictionary<string, string> icons = new() { ["Sky"] = "sun", ["Fog and haze"] = "cloud-fog", ["Wind"] = "wind", ["Clouds"] = "cloud", ["Rain and snow"] = "cloud-rain", ["Sea"] = "waves", ["Resolution"] = "scaling", ["Light"] = "lightbulb", ["Exposure and colour"] = "contrast", ["Grading"] = "palette", ["Lens"] = "aperture", ["Detail"] = "mountain" };
    static object? Plain(Type t) { if (!plain.TryGetValue(t, out var o)) { try { o = Activator.CreateInstance(t); } catch (MissingMethodException) { o = null; } plain[t] = o; } return o; }
    /// <summary>One row for each property. set is called with the new value. like is the same part in a copy of the scene that nobody touched, all are the owners that get the value too.</summary>
    public static void Properties(Ref at, object owner, IEnumerable<Property> list, Action<Property, object?> set, bool sections = false, float indent = 0, Component? like = null, IReadOnlyList<object>? all = null)
    {
        var usual = like ?? Plain(owner.GetType()); bool show = true; var copy = like != null ? World.CopyOf(((Component)owner).Node) : null;
        foreach (var p in list)
        {
            if (sections && p.Section != null) show = Header(at, owner.GetType().Name + p.Section, p.Section, icons.GetValueOrDefault(p.Section, "settings-2"), out _);
            if (filter != "" && !p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            if (sections && !show && filter == "") continue;
            var now = p.Get(owner); var was = usual != null ? p.Get(usual) : null; if (copy != null) was = World.Twin(was, now, copy);
            bool other = usual != null && !Alike(now, was); differs = other && copy != null;
            var row = new Rect(at.Area.X, at.Area.Y, at.Area.W, Pitch);
            if (Value(at, p.Name, Skin.Words(p.Name), p.Tip, p.Type, now, p.Range, indent, other, out var next, out bool reset)) set(p, next);
            else if (reset) set(p, was);
            else if (all is { Count: > 1 } && Seen(row) && all.Any(o => p.Get(o) is var its && (its is IList a && now is IList b ? a.Count != b.Count : !Equals(its, now)))) Mixed(Split(row).field);
        }
    }
    /// <summary>The selected things differ here. With the mouse on it, or while typing, the field shows the value of the last one, and a change goes to all.</summary>
    static void Mixed(Rect f, string text = "mixed", Color? mark = null)
    {
        if (Ui.Over(f) || Ui.TypingIn(f)) return;
        Ui.Box(f, Skin.Raised, 6); Frame(f, false); if (mark is { } m) Ui.Box(new Rect(f.X, f.Y, 3, f.H), m, new Vector4(6, 0, 0, 6)); Ui.Text(text, f.Shrink(7, 0), 12.5f, Skin.Faint);
    }
    static bool differs; // from the scene it is a copy of, which shows in blue
    static bool Alike(object? a, object? b) => a is IList x && b is IList y ? x.Count == y.Count && x.Count == 0 : Equals(a, b);
    static Rect Label(Ref at, string name, string tip, float indent, bool other, out Rect field, out bool reset, bool quiet = false)
    {
        var r = at.Take(Pitch); var (label, f) = Split(r); label.X += indent; label.W -= indent; field = f; reset = false;
        if (!Seen(r)) return label;
        var id = Ui.Id("label " + name); var a = Ui.Press(id, label, false); Skin.Tip(id, a, label, tip);
        Ui.Text(name, new Rect(label.X, label.Y, label.W - (other && a.Hover ? 20 : 0), label.H), 13, other && !quiet ? differs ? Skin.Blue : Skin.Text : Skin.Dim);
        reset = !quiet && Reset(label, other);
        return label;
    }
    /// <summary>Draw one value of any type. True with the new value when it was changed.</summary>
    static bool Value(Ref at, string key, string name, string tip, Type type, object? now, RangeAttribute? range, float indent, bool other, out object? next, out bool reset)
    {
        next = now; reset = false; using var g = Ui.Group(key);
        var real = Nullable.GetUnderlyingType(type) ?? type;
        if (real.IsArray || real.IsGenericType) return Many(at, key, name, tip, real, now, indent, other, out next, out reset);
        if (Serial.Plain(real) && !Known(real)) return Inside(at, key, name, tip, real, now, indent, out next);
        var label = Label(at, name, tip, indent, other, out var f, out reset);
        if (!Seen(f)) return false;
        if (now == null && Nullable.GetUnderlyingType(type) != null)
        {
            // Not set. A click starts from what the world has under the same name.
            var a = Ui.Press(Ui.Id("unset"), f, false); Frame(f, a.Hover); Ui.Text("as it is", f.Shrink(7, 0), 12.5f, a.Hover ? Skin.Text : Skin.Faint); if (!a.Clicked) return false;
            next = (object[])[World.Picture, World.Weather] is var both && both.Select(o => Property.Of(o.GetType()).FirstOrDefault(p => p.Name == key && p.Type == real)?.Get(o)).FirstOrDefault(v => v != null) is { } start ? start : real == typeof(Color) ? Color.White : Activator.CreateInstance(real); return true;
        }
        if (real == typeof(bool)) { bool v = now is true; var box = new Rect(f.X, f.Y, 30, f.H); if (Ui.Toggle(box, "##v", ref v)) { next = v; return true; } return false; }
        if (real == typeof(float) || real == typeof(double)) { float v = Convert.ToSingle(now ?? 0f); bool bar = range != null; if (Ui.Number(f, "v", ref v, Speed(v), range?.Min ?? float.MinValue, range?.Max ?? float.MaxValue, bar: bar)) { next = Convert.ChangeType(v, real); return true; } return false; }
        if (real == typeof(int) || real == typeof(uint) || real == typeof(long) || real == typeof(byte) || real == typeof(short)) { float v = Convert.ToSingle(now ?? 0); if (real == typeof(uint) && v > 1e9f) { Ui.Text("everything", f.Shrink(7, 0), 13, Skin.Dim); return false; } if (Ui.Number(f, "v", ref v, .12f, range?.Min ?? (real == typeof(uint) || real == typeof(byte) ? 0 : float.MinValue), range?.Max ?? float.MaxValue, "0", bar: range != null)) { next = Convert.ChangeType(MathF.Round(v), real); return !Equals(next, now); } return false; }
        if (real == typeof(string) && key == "Move" && Studio.Selected.Select(n => n.Get<Sprite>()?.Sheet).FirstOrDefault() is { Moves.Count: > 0 } moving) { string[] all = ["", .. moving.Moves.Keys]; int i = Math.Max(0, Array.IndexOf(all, now)); if (Ui.Choice(f, "v", ref i, [.. all.Select(m => m == "" ? "none" : m)])) { next = all[i]; return true; } return false; }
        if (real == typeof(string)) { var v = now as string ?? ""; if (Ui.Field(f, "v", ref v)) { next = v; return true; } return false; }
        if (real.IsEnum) { var names = Enum.GetNames(real); int i = Array.IndexOf(names, now?.ToString()); var words = names.Select(Skin.Words).ToArray(); if (names.Length <= 4 && words.Max(n => Ui.Measure(n, 13)) + 10 < f.W / names.Length) { float w = (f.W + 2) / names.Length; for (int k = 0; k < names.Length; ++k) if (Skin.Flat(new(f.X + k * w, f.Y, w - 2, f.H), words[k], on: k == i) && k != i) { next = Enum.Parse(real, names[k]); return true; } return false; } if (Ui.Choice(f, "v", ref i, words)) { next = Enum.Parse(real, names[i]); return true; } return false; }
        if (real == typeof(Vector2)) { var v = (Vector2)(now ?? Vector2.Zero); float w = (f.W - 4) / 2; bool c = Ui.Number(new(f.X, f.Y, w, f.H), "x", ref v.X, Speed(v.X), mark: Skin.X); c |= Ui.Number(new(f.X + w + 4, f.Y, w, f.H), "y", ref v.Y, Speed(v.Y), mark: Skin.Y); next = v; return c; }
        if (real == typeof(Vector3)) { var v = (Vector3)(now ?? Vector3.Zero); bool c = Three(f, "v", ref v, .02f) >= 0; next = v; return c; }
        if (real == typeof(Vector4)) { var v = (Vector4)(now ?? Vector4.Zero); float w = (f.W - 9) / 4; bool c = false; for (int i = 0; i < 4; ++i) { float x = v[i]; if (Ui.Number(new(f.X + i * (w + 3), f.Y, w, f.H), i.ToString(), ref x, Speed(x), format: "0.##")) { v[i] = x; c = true; } } next = v; return c; }
        if (real == typeof(Quaternion)) { var v = ((Quaternion)(now ?? Quaternion.Identity)).ToAngles(); bool c = Three(f, "v", ref v, .4f) >= 0; next = Maths.Angles(v); return c; }
        if (real == typeof(Color)) { var v = (Color)(now ?? Color.White); if (Tints.Field(f, ref v)) { next = v; return true; } return false; }
        if (real == typeof(Material)) return Look(at, f, now as Material, indent, out next);
        if (real == typeof(Shape)) return Form(at, f, now as Shape, indent, out next);
        if (real == typeof(Texture)) return Slot(f, now, (now as Texture)?.Source, "image", Kind.Texture, p => Texture.Load(p, key is not ("NormalMap" or "SurfaceMap" or "HeightMap" or "OcclusionMap")), out next);
        if (real == typeof(Sheet)) return Slot(f, now, (now as Sheet)?.Source, "image", Kind.Texture, p => Sheet.Load(p), out next, also: Kind.Sheet);
        if (real == typeof(Tileset)) return Slot(f, now, (now as Tileset) is { } set ? set.Source ?? set.Image : null, "grid-3x3", Kind.Texture, p => Files.Kind(p) == Kind.Tiles ? Tileset.Load(p) : new Tileset { Image = p }, out next, also: Kind.Tiles);
        if (real == typeof(Sound)) return Slot(f, now, (now as Sound)?.Source, "music", Kind.Sound, Sound.Load, out next);
        if (real == typeof(Model)) return Slot(f, now, (now as Model)?.Source, "component", Kind.Model, p => Model.Load(p), out next);
        if (real == typeof(Mesh)) return Slot(f, now, (now as Mesh)?.Source, "box", Kind.Model, p => Files.Kind(p) == Kind.Model ? Model.Load(p)?.MeshAt(0) : Mesh.Named(p), out next, meshes);
        if (typeof(Document).IsAssignableFrom(real)) return Slot(f, now, (now as Document)?.Source, real == typeof(Film) ? "film" : "workflow", real == typeof(Film) ? Kind.Film : Kind.Moves, p => Document.Load(real, p), out next);
        if (real == typeof(Node) || typeof(Component).IsAssignableFrom(real)) return Link(f, real, now, out next);
        Ui.Text(now?.ToString() ?? "none", f.Shrink(7, 0), 12.5f, Skin.Faint);
        return false;
    }
    static bool Known(Type t) => typeof(Document).IsAssignableFrom(t) || t == typeof(Vector2) || t == typeof(Vector3) || t == typeof(Vector4) || t == typeof(Quaternion) || t == typeof(Color) || t == typeof(Material) || t == typeof(Mesh) || t == typeof(Model) || t == typeof(Texture) || t == typeof(Sheet) || t == typeof(Tileset) || t == typeof(Sound) || t == typeof(Shape) || t == typeof(Node) || t.IsEnum || t.IsPrimitive;
    static float Speed(float v) => MathF.Max(.005f, MathF.Pow(10, MathF.Floor(MathF.Log10(MathF.Max(.1f, MathF.Abs(v))))) * .02f);
    static readonly string[] meshes = ["box 1 1 1", "roundbox 1 1 1 0.05 4", "ball 0.5 48", "cylinder 0.5 1 40", "cone 0.5 1 40", "capsule 0.3 1.8 32", "torus 0.5 0.15 48", "plane 10 10 1", "quad 1 1", "rock 1 1 0.5 16", "broadleaf 1", "conifer 1", "palm 1", "bush 1", "grass 1", "fern 1"];

    static void Frame(Rect r, bool hover) { Ui.Box(r, Color.White.Fade(hover ? .1f : .05f), 6); }
    /// <summary>A reference to a file. Click for a list, or drop a file on it.</summary>
    static bool Slot(Rect f, object? now, string? source, string icon, Kind kind, Func<string, object?> load, out object? next, string[]? extra = null, Kind also = Kind.Other)
    {
        next = now; var id = Ui.Id("slot"); bool has = now != null; var field = has ? new Rect(f.X, f.Y, f.W - 22, f.H) : f;
        var a = Ui.Press(id, field, false); bool fits = Studio.Carried?.What is string c && (Files.Kind(c) == kind || also != Kind.Other && Files.Kind(c) == also), over = fits && Ui.Over(f);
        Frame(f, a.Hover); if (fits) Ui.Outline(f, Skin.Accent.Fade(over ? 1 : .4f), 1.5f, 5);
        var picture = new Rect(f.X + 4, f.Y + 3, 18, 18);
        if (source != null && Thumbs.Of(source) is { } t) Ui.Image(picture, t, radius: 3); else Ui.Icon(icon, picture, 13, has ? Skin.Dim : Skin.Faint);
        Ui.Text(source != null ? Path.GetFileName(source) : has ? "made by code" : "none", new Rect(f.X + 28, f.Y, field.W - 32, f.H), 13, has ? Skin.Text : Skin.Faint);
        Skin.Tip(id, a, f, source ?? "");
        if (has && Skin.Tool(new(f.Right - 22, f.Y + 2, 20, 20), "x", "Take away", size: 12)) { next = null; return true; }
        if (over && Studio.Dropped) { next = load((string)Studio.Carried!.Value.What); Studio.Carried = null; return true; }
        if (a.Clicked) Finder.Open("Choose", (extra ?? []).Select(e => new Finder.Entry(char.ToUpperInvariant(e[0]) + e.Split(' ')[0][1..], icon, () => answer[id] = load(e), e)).Concat((also == Kind.Other ? Files.All(kind) : Files.All(kind, also)).Select(p => new Finder.Entry(Path.GetFileName(p), icon, () => answer[id] = load(p), Path.GetDirectoryName(p) ?? "", Preview: p))), f);
        if (answer.Remove(id, out var chosen)) { next = chosen; return true; }
        return false;
    }
    /// <summary>What a list or popup chose for a control, collected on the next frame.</summary>
    static readonly Dictionary<uint, object?> answer = [];
    static bool Link(Rect f, Type type, object? now, out object? next)
    {
        next = now; var id = Ui.Id("link"); var node = now as Node ?? (now as Component)?.node; if (node is { Alive: false }) node = null;
        bool Fits(Node n) => type == typeof(Node) || n.components.Any(type.IsInstanceOfType); object? As(Node n) => type == typeof(Node) ? n : n.components.Find(type.IsInstanceOfType);
        var a = Ui.Press(id, new(f.X, f.Y, f.W - (node != null ? 22 : 0), f.H), false); bool fits = Studio.Carried?.What is Node c && Fits(c), over = fits && Ui.Over(f);
        Frame(f, a.Hover); if (fits) Ui.Outline(f, Skin.Accent.Fade(over ? 1 : .4f), 1.5f, 5);
        Ui.Icon(type == typeof(Node) ? "circle-dot" : "link", new(f.X + 4, f.Y + 3, 18, 18), 13, node != null ? Skin.Dim : Skin.Faint);
        Ui.Text(node?.Name ?? (type == typeof(Node) ? "no node" : "no " + Skin.Words(type.Name).ToLowerInvariant()), new Rect(f.X + 28, f.Y, f.W - 52, f.H), 13, node != null ? Skin.Text : Skin.Faint);
        if (node != null && Skin.Tool(new(f.Right - 22, f.Y + 2, 20, 20), "x", "Take away", size: 12)) { next = null; return true; }
        if (over && Studio.Dropped) { next = As((Node)Studio.Carried!.Value.What); Studio.Carried = null; return true; }
        if (a.Double && node != null) Studio.Select(node);
        else if (a.Clicked && node == null) Finder.Open("Choose a node", World.Everything().Where(n => !n.Helper && Fits(n)).Select(n => new Finder.Entry(n.Name, Tree.IconOf(n), () => answer[id] = As(n), n.Parent?.Path ?? "")), f);
        if (answer.Remove(id, out var chosen)) { next = chosen; return true; }
        return false;
    }
    static bool Fold(Rect label, string key, bool has = true)
    {
        var r = new Rect(label.X - 13, label.Y, 14, label.H); if (!has) return false;
        var id = Ui.Id("fold" + key); var a = Ui.Press(id, r, false); var name = key; bool on = opened.Contains(name);
        if (a.Clicked) { if (on) opened.Remove(name); else opened.Add(name); }
        Ui.Icon(on ? "chevron-down" : "chevron-right", r, 12, Color.Mix(Skin.Faint, Skin.Text, a.Warm));
        return on;
    }
    /// <summary>A material: pick one, or open it and change it here.</summary>
    static bool Look(Ref at, Rect f, Material? now, float indent, out object? next)
    {
        next = now; var id = Ui.Id("look"); var row = f; bool open = false;
        var a = Ui.Press(id, new(f.X, f.Y, f.W - (now != null ? 44 : 0), f.H), false); bool fits = Studio.Carried?.What is string c && Files.Kind(c) == Kind.Material, over = fits && Ui.Over(f);
        Frame(f, a.Hover); if (fits) Ui.Outline(f, Skin.Accent.Fade(over ? 1 : .4f), 1.5f, 5);
        if (now != null) Ui.Image(new(f.X + 3, f.Y + 2, 20, 20), Thumbs.Ball(now)); else Ui.Icon("palette", new(f.X + 4, f.Y + 3, 18, 18), 13, Skin.Faint);
        Ui.Text(now == null ? "none" : now.Source != null ? Path.GetFileNameWithoutExtension(now.Source) : now.Name != "" ? now.Name : now.Surface ?? "own material", new Rect(f.X + 28, f.Y, f.W - 74, f.H), 13, now != null ? Skin.Text : Skin.Faint);
        var key = "look" + (now?.Id ?? 0);
        if (now != null)
        {
            open = opened.Contains(key);
            if (Skin.Tool(new(f.Right - 42, f.Y + 2, 20, 20), open ? "chevron-up" : "sliders-horizontal", "Change this material", open, size: 12)) { if (open) opened.Remove(key); else opened.Add(key); }
            if (Skin.Tool(new(f.Right - 21, f.Y + 2, 20, 20), "x", "Take away", size: 12)) { next = null; return true; }
        }
        if (over && Studio.Dropped) { next = Ara.Material.Load((string)Studio.Carried!.Value.What); Studio.Carried = null; return true; }
        if (a.Clicked) Materials("Choose a material", m => answer[id] = m, f, now);
        if (answer.Remove(id, out var chosen)) { next = chosen; return true; }
        if (open && now != null) { at.Take(2); Material(at, now, indent + 10); at.Take(4); }
        return false;
    }
    public static void Materials(string hint, Action<Material> pick, Rect? below, Material? now = null)
    {
        var used = World.All<MeshView>().Select(v => v.Material).OfType<Material>().Distinct().Where(m => m.Source == null).Take(200);
        List<Finder.Entry> list = [new("New material", "plus", () => pick(new Material("#b9bdc2", .6f) { Name = "new" }), "only for this scene until saved as a file")];
        if (now != null) list.Add(new("A copy of this one", "copy-plus", () => pick(now.Copy())));
        list.AddRange(Files.All(Kind.Material).Select(p => new Finder.Entry(Path.GetFileNameWithoutExtension(p), "palette", () => pick(Ara.Material.Load(p)!), "file", Preview: p)));
        list.AddRange(used.Select(m => new Finder.Entry(m.Name != "" ? m.Name : m.Surface ?? "unnamed", "palette", () => pick(m), "in this scene", Look: () => Thumbs.Ball(m, 128))));
        list.AddRange(surfaces.Value.Select(m => new Finder.Entry(m.name, "sparkles", () => pick(m.look.Copy()), "surface from the engine", Look: () => Thumbs.Ball(m.look, 128))));
        Finder.Open(hint, list, below, true);
    }
    /// <summary>One of each surface of the engine, for the pictures in the list above.</summary>
    static readonly Lazy<(string name, Material look)[]> surfaces = new(() => [.. typeof(Surfaces).GetMethods().Where(m => m.ReturnType == typeof(Material) && m.IsStatic).Select(m =>
        (Skin.Words(m.Name), (Material)m.Invoke(null, [.. m.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : p.ParameterType == typeof(Color) ? (Color)"#b3372b" : (object?)null)])!))]);
    static readonly string[] rare = ["Reflectance", "GlowMap", "HeightMap", "OcclusionMap", "Parallax", "Shift", "Clearcoat", "ClearcoatRoughness", "Transmission", "Refraction", "Brushing", "Scatter", "ScatterAmount", "Sheen", "SheenRoughness", "Saturation", "Weathering", "TerrainBlend", "MeshBlend", "NoShadow", "VertexColors", "Wind", "Outline", "PackedOcclusion", "Params", "Cutout", "Look"];
    public static void Material(Ref at, Material m, float indent = 0)
    {
        using var g = Ui.Group("m" + m.Id); void Set(Property p, object? v) => History.Set(Skin.Words(p.Name).ToLowerInvariant() + " of a material", p, [() => m], v);
        var all = Property.Of(typeof(Material)); Properties(at, m, all.Where(p => !rare.Contains(p.Name)), Set, false, indent);
        var r = at.Take(26).Shrink(12, 1); bool more = opened.Contains("rare");
        if (Skin.Flat(r.CutLeft(r.W / 2, 4), more ? "Less" : "More settings", more ? "chevron-up" : "chevron-down", filled: false)) { if (more) opened.Remove("rare"); else opened.Add("rare"); }
        if (m.Source == null) { if (Skin.Flat(r, "Save as a file", "save", filled: false)) Skin.AskText("Save the material as", m.Name != "" ? m.Name : "material", "Save", name => { if (name == "") return; m.Name = name; Directory.CreateDirectory(Assets.Full("Materials")); m.Save($"Materials/{name}.mat"); Files.Refresh(); Skin.Say($"Saved Materials/{name}.mat"); }); }
        else if (Skin.Flat(r, "Save the file", "save", filled: false)) { m.Save(m.Source); Skin.Say("Saved " + m.Source); }
        if (more) Properties(at, m, all.Where(p => rare.Contains(p.Name)), Set, false, indent);
    }
    /// <summary>A collision shape with its sizes.</summary>
    static bool Form(Ref at, Rect f, Shape? now, float indent, out object? next)
    {
        next = now; int kind = now?.kind ?? 0; now ??= Shape.Box(Vector3.One); bool c = Ui.Choice(f, "kind", ref kind, ["Box", "Ball", "Capsule", "Cylinder", "Wrap of a mesh", "Exact mesh"]);
        if (kind > 5) return false;
        var v = now.size; var offset = now.offset; var turn = now.rotation; var mesh = now.mesh;
        if (c) v = kind switch { 0 => Vector3.One, 1 => new(.5f, 0, 0), 2 => new(.3f, 1.8f, 0), _ => new(.5f, 1, 0) };
        void Row(string name, Func<Rect, bool> field) { Label(at, name, "", indent + 10, false, out var r, out _, true); if (Seen(r)) c |= field(r); }
        if (kind == 0) Row("Size", r => Three(r, "size", ref v, .02f) >= 0);
        else if (kind is 1 or 2 or 3) { Row("Radius", r => Ui.Number(r, "radius", ref v.X, .01f, .001f)); if (kind != 1) Row("Height", r => Ui.Number(r, "height", ref v.Y, .02f, .001f)); }
        else Row("Mesh", r => { if (!Slot(r, mesh, mesh?.Source, "box", Kind.Model, p => Files.Kind(p) == Kind.Model ? Model.Load(p)?.MeshAt(0) : Mesh.Named(p), out var m, meshes)) return false; mesh = (Mesh?)m; return true; });
        Row("Offset", r => Three(r, "offset", ref offset, .02f) >= 0);
        if (c) next = new Shape { kind = kind, size = v, offset = offset, rotation = turn, mesh = mesh, surface = now.surface };
        return c;
    }
    /// <summary>A list: a line to open it, then its items.</summary>
    static bool Many(Ref at, string key, string name, string tip, Type type, object? now, float indent, bool other, out object? next, out bool reset)
    {
        next = now; var item = type.IsArray ? type.GetElementType()! : type.GetGenericArguments()[0]; var items = (now as IList)?.Cast<object?>().ToList() ?? [];
        var label = Label(at, name, tip, indent, other, out var f, out reset); bool open = Fold(label, key);
        if (Seen(f)) { Ui.Text(items.Count == 1 ? "1 item" : $"{items.Count} items", new Rect(f.X + 7, f.Y, f.W - 60, f.H), 13, Skin.Dim); }
        bool changed = false;
        if (Seen(f) && Skin.Tool(new(f.Right - 24, f.Y, 24, f.H), "plus", "Add an item")) { items.Add(items.Count > 0 && items[^1] is ValueType ? items[^1] : New(item)); changed = true; opened.Add(key); }
        if (open)
            for (int i = 0; i < items.Count; ++i)
            {
                float y = at.Area.Y;
                if (Value(at, key + i, $"{i + 1}", "", item, items[i], null, indent + 12, false, out var v, out _)) { items[i] = v; changed = true; }
                var x = new Rect(12 + indent + 28 + label.X - indent, y + 3, 20, 20);
                if (Ui.Over(new(label.X, y, label.W + f.W, Pitch)) && Skin.Tool(new(label.Right - 14, y + 4, 20, 20), "x", "Remove item " + (i + 1), size: 11)) { items.RemoveAt(i); changed = true; break; }
            }
        if (!changed) return false;
        if (type.IsArray) { var a = Array.CreateInstance(item, items.Count); for (int i = 0; i < items.Count; ++i) a.SetValue(items[i], i); next = a; }
        else { var l = (IList)Activator.CreateInstance(type)!; foreach (var i in items) l.Add(i); next = l; }
        return true;
    }
    static object? New(Type t) => t == typeof(string) ? "" : t == typeof(Shape) ? Shape.Box(Vector3.One) : t == typeof(Material) || !Serial.Plain(t) && !t.IsValueType ? null : Activator.CreateInstance(t);
    /// <summary>An object of a small class, opened in place. A change makes a new object, so that undo can keep the old one.</summary>
    static bool Inside(Ref at, string key, string name, string tip, Type type, object? now, float indent, out object? next)
    {
        next = now; var label = Label(at, name, tip, indent, false, out var f, out _, true); bool open = Fold(label, key);
        if (now == null) { if (Seen(f) && Skin.Flat(f, "Make one", "plus")) { next = Activator.CreateInstance(type); return true; } return false; }
        if (Seen(f)) Ui.Text(Skin.Words(type.Name), f.Shrink(7, 0), 13, Skin.Faint);
        if (!open) return false;
        object? made = null;
        Properties(at, now, Property.Of(type), (p, v) => { made ??= Clone(now); p.Set(made, v); }, false, indent + 12);
        if (made == null) return false;
        next = made; return true;
    }
    static object Clone(object o) => typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(o, null)!;

    // ---- a file
    static void Asset(Rect r, string path)
    {
        var kind = Files.Kind(path); var head = r.CutTop(54).Shrink(12, 9);
        Ui.Icon(Files.Icon(path), new(head.X, head.Y, 26, 36), 20, Skin.Accent);
        Ui.Text(Path.GetFileName(path), new Rect(head.X + 36, head.Y, head.W - 36, 20), 14.5f, Skin.Text, font: Font.Strong);
        var info = new FileInfo(Assets.Full(path)); Ui.Text($"{Path.GetDirectoryName(path)}  {(info.Exists ? Skin.Size(info.Length) : "")}", new Rect(head.X + 36, head.Y + 19, head.W - 36, 16), 12, Skin.Faint);
        Ui.Box(new Rect(r.X, r.Y - 1, r.W, 1), Skin.Line);
        Scrolled(r, "asset", at =>
        {
            at.Take(10);
            switch (kind)
            {
                case Kind.Material when Ara.Material.Load(path) is { } m: var ball = at.Take(150).Middle(140, 140); Ui.Image(ball, Thumbs.Ball(m, 160)); at.Take(8); Material(at, m); break;
                case Kind.Texture when Thumbs.Of(path) is { } t: float side = MathF.Min(r.W - 24, 300); Checker(at.Take(side).Middle(side, side), out var image); Ui.Image(image, t); at.Take(8); if (Thumbs.Size(path) is { X: > 0 } px) Ui.Text($"{px.X:0} × {px.Y:0} pixels", at.Take(22).Shrink(12, 0), 12.5f, Skin.Dim); break;
                case Kind.Model: ModelInfo(at, path); break;
                case Kind.Sound when Sound.Load(path) is { } s: Ui.Text($"{s.Seconds:0.00} seconds", at.Take(22).Shrink(12, 0), 12.5f, Skin.Dim); at.Take(4); if (Ui.Button(at.Take(30).Shrink(12, 0), "Listen", icon: "play")) s.Play(); break;
                case Kind.Scene: if (Ui.Button(at.Take(30).Shrink(12, 0), "Open", true, "folder-open")) Studio.TryOpen(path); at.Take(6); if (Ui.Button(at.Take(30).Shrink(12, 0), "Place in this scene", icon: "package") && Files.Instance(path) is { } n) { n.Position += Stage.Center(); History.Made($"add {n.Name}", [n]); } break;
                default: if (Ui.Button(at.Take(30).Shrink(12, 0), "Open with another program", icon: "external-link")) Files.Outside(Assets.Full(path)); break;
            }
        });
    }
    static void Checker(Rect r, out Rect inner) { inner = r; Ui.Box(r, "#1b1d20", 5); using var _ = Ui.Clip(r); float s = r.W / 14; for (int y = 0; y < 14; ++y) for (int x = y & 1; x < 14; x += 2) Ui.Box(new Rect(r.X + x * s, r.Y + y * s, s, s), "#24272b"); }
    static void ModelInfo(Ref at, string path)
    {
        if (Thumbs.Of(path) is { } t) { var p = at.Take(220).Middle(210, 210); Ui.Image(p, t); at.Take(6); }
        if (Model.Load(path) is not { } m) return;
        var size = m.Bounds.Size; void Row(string a, string b) { var r = at.Take(22).Shrink(12, 0); Ui.Text(a, r, 12.5f, Skin.Dim); Ui.Text(b, r, 12.5f, Skin.Text, Align.Right); }
        Row("Size", $"{size.X:0.##} × {size.Y:0.##} × {size.Z:0.##} m"); Row("Triangles", $"{m.Triangles:N0}"); Row("Parts", $"{m.Parts.Count}"); Row("Materials", $"{m.Materials.Count}");
        at.Take(6); if (Ui.Button(at.Take(30).Shrink(12, 0), "Place in the scene", true, "plus") && Files.Instance(path) is { } n) { n.Position += Stage.Center(); World.Settle(n); History.Made($"add {n.Name}", [n]); }
        if (m.Clips.Count > 0) { at.Take(8); Ui.Text("Animations", at.Take(22).Shrink(12, 0), 13, Skin.Text, font: Font.Strong); foreach (var c in m.Clips) Row(c.Name, $"{c.Seconds:0.00} s"); }
        if (m.Materials.Count > 0) { at.Take(8); Ui.Text("Materials", at.Take(22).Shrink(12, 0), 13, Skin.Text, font: Font.Strong); foreach (var c in m.Materials) { var r = at.Take(24).Shrink(12, 0); Ui.Image(new(r.X, r.Y + 2, 20, 20), Thumbs.Ball(c)); Ui.Text(c.Name, new Rect(r.X + 28, r.Y, r.W - 28, r.H), 12.5f, Skin.Text); } }
    }

    // ---- light, weather and picture
    static readonly (string name, Func<Weather> make)[] skies = [("Clear", () => Weather.Clear), ("Overcast", () => Weather.Overcast), ("Drizzle", () => Weather.Drizzle), ("Storm", () => Weather.Storm), ("Mist", () => Weather.Mist), ("Winter", () => Weather.Winter), ("Indoors", () => Weather.Indoors)];
    /// <summary>Every setting of the weather and the picture for the finder. Choosing one shows only that one.</summary>
    public static IEnumerable<Finder.Entry> Settings() => new[] { (typeof(Weather), "weather", "cloud-sun", 1), (typeof(Picture), "picture", "aperture", 2) }
        .SelectMany(x => Property.Of(x.Item1).Select(p => new Finder.Entry(Skin.Words(p.Name), x.Item3, () => { Studio.Select(); Studio.Panel = x.Item4; filter = p.Name; }, x.Item2 + " setting")));
    public static void Environment(Rect r, bool picture)
    {
        var top = r.CutTop(40).Shrink(12, 7); Skin.Search(top, picture ? "picture filter" : "weather filter", ref filter, "Find a setting");
        Scrolled(r, picture ? "picture" : "weather", at =>
        {
            var chips = at.Take(picture ? 30 : 58).Shrink(12, 0);
            if (filter == "")
            {
                Ui.Icon(picture ? "gauge" : "cloud-sun", new(chips.X, chips.Y, 18, 26), 14, Skin.Faint); float x = chips.X + 24, y = chips.Y;
                void Chip(string name, bool on, Action act) { float w = Ui.Measure(name, 13) + 20; if (x + w > chips.Right) { x = chips.X + 24; y += 29; } if (Skin.Flat(new(x, y, w, 26), name, on: on)) act(); x += w + 4; }
                if (picture) foreach (var q in new[] { Quality.Low, Quality.Medium, Quality.High, Quality.Ultra }) Chip(q.ToString(), World.Picture.Quality == q, () => { var was = World.Picture; var now = Picture.For(q); World.Picture = now; History.Add($"picture quality {q}", () => World.Picture = was, () => World.Picture = now); });
                else foreach (var (name, make) in skies) Chip(name, false, () => { var was = World.Weather; var now = make(); World.Weather = now; History.Add($"weather {name}", () => World.Weather = was, () => World.Weather = now); });
            }
            object owner = picture ? World.Picture : World.Weather; var type = owner.GetType();
            Properties(at, owner, Property.Of(type), (p, v) => History.Set(Skin.Words(p.Name).ToLowerInvariant(), p, [() => picture ? World.Picture : World.Weather], v), true);
        });
        filter = Studio.Panel == 0 ? "" : filter;
    }
}

/// <summary>The colour field and its picker.</summary>
static class Tints
{
    static float hue, saturation, value; static Color last;
    static readonly Lazy<Texture> across = new(() => Texture.Create(64, 1, Enumerable.Range(0, 64).Select(i => new Color(1, 1, 1, 1 - i / 63f).Bytes).ToArray(), false, false));
    static readonly Lazy<Texture> rainbow = new(() => Texture.Create(128, 1, Enumerable.Range(0, 128).Select(i => Color.Hsv(i / 128f, 1, 1).Bytes).ToArray(), false, false));
    static void ToHsv(Color c)
    {
        float max = MathF.Max(c.R, MathF.Max(c.G, c.B)), min = MathF.Min(c.R, MathF.Min(c.G, c.B)), d = max - min; value = max; saturation = max <= 0 ? 0 : d / max;
        if (d > 1e-5f) { hue = (max == c.R ? (c.G - c.B) / d : max == c.G ? 2 + (c.B - c.R) / d : 4 + (c.R - c.G) / d) / 6; if (hue < 0) hue += 1; }
    }
    static readonly Dictionary<uint, Color> chosen = [];
    public static bool Field(Rect f, ref Color c)
    {
        var id = Ui.Id("tint"); var swatch = new Rect(f.X, f.Y, 46, f.H); var a = Ui.Press(id, swatch, false); var now = c;
        Ui.Box(swatch, new Color(c.R, c.G, c.B), 5); if (c.A < 1) Ui.Box(new Rect(swatch.X + 23, swatch.Y, 23, swatch.H), Color.Mix("#444444", new(c.R, c.G, c.B), c.A), new Vector4(0, 5, 5, 0)); Ui.Outline(swatch, Color.White.Fade(.14f + a.Warm * .3f), 1, 5);
        var text = c.ToString(); if (Ui.Field(new(f.X + 50, f.Y, f.W - 50, f.H), "hex", ref text)) { try { c = Color.Parse(text); return true; } catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException) { } }
        if (a.Clicked) { Ui.Open(id); ToHsv(c); last = c; }
        if (Ui.IsOpen(id))
        {
            if (last != c) { ToHsv(c); last = c; }
            var alpha = c.A;
            Ui.Popup(id, new(f.X - 60, f.Bottom + 4, 236, 262), p =>
            {
                p = p.Shrink(10); var sv = p.CutTop(168, 8); bool changed = false;
                Ui.Box(sv, Color.Hsv(hue, 1, 1), 4); Ui.Image(sv, across.Value, radius: 4); Ui.Box(sv, Color.Clear, 4, Color.Black);
                var s = Ui.Press(Ui.Id("sv"), sv, false); if (s.Held) { saturation = Maths.Clamp01((Ui.Mouse.X - sv.X) / sv.W); value = 1 - Maths.Clamp01((Ui.Mouse.Y - sv.Y) / sv.H); changed = true; }
                var dot = new Vector2(sv.X + saturation * sv.W, sv.Y + (1 - Maths.Clamp01(value)) * sv.H); Ui.Circle(dot, 7, Color.White); Ui.Circle(dot, 5.5f, Color.Hsv(hue, saturation, Maths.Clamp01(value)));
                bool Bar(string name, Rect b, ref float k) { var h = Ui.Press(Ui.Id(name), b, false); if (h.Held) k = Maths.Clamp01((Ui.Mouse.X - b.X) / b.W); Ui.Box(Rect.Around(new(b.X + k * b.W, b.Center.Y), 6, b.H + 4), Color.White, 3); return h.Held; }
                var hb = p.CutTop(14, 10); Ui.Image(hb, rainbow.Value, radius: 4); if (Bar("hue", hb, ref hue)) { hue = MathF.Min(hue, .999f); changed = true; }
                var ab = p.CutTop(14, 10); Ui.Box(ab, "#3a3d42", 4); Ui.Image(ab, across.Value, Color.Hsv(hue, saturation, Maths.Clamp01(value)), new(1, 0, -1, 1), 4); if (Bar("alpha", ab, ref alpha)) changed = true;
                Ui.Text($"H {hue * 360:0}  S {saturation * 100:0}  V {value * 100:0}  A {alpha * 100:0}", p, 12, Skin.Dim, Align.Center);
                if (changed) chosen[id] = Color.Hsv(hue, saturation, value, alpha);
            });
        }
        if (chosen.Remove(id, out var picked)) { c = last = picked; return c != now; }
        return false;
    }
}
