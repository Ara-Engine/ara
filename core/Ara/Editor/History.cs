namespace Ara.Editor;

/// <summary>Undo and redo. Every edit says how to take itself back, and finds its nodes by number, because undo may have made new ones.</summary>
static class History
{
    sealed class Step { public required string Label; public required Action Undo, Redo; public object? Key; public int Gesture; public int Id = ++made; }
    static int made;
    static readonly List<Step> done = [], undone = [];
    static int gesture, saved;
    static int Now => done.Count > 0 ? done[^1].Id : 0;
    /// <summary>Changes since the scene was saved.</summary>
    public static bool Dirty => Now != saved;
    public static string? Next => done.Count > 0 ? done[^1].Label : null;
    public static string? Again => undone.Count > 0 ? undone[^1].Label : null;
    public static int Count => done.Count;
    /// <summary>Another number after every edit.</summary>
    public static int Version { get; private set; }
    public static void Saved() => saved = Now;
    public static void Clear() { done.Clear(); undone.Clear(); saved = 0; }
    /// <summary>A drag of the mouse counts as one step. Call when the button goes up.</summary>
    public static void EndGesture() => ++gesture;
    /// <summary>Remember an edit that was just made. Edits with the same key within one gesture become one.</summary>
    public static void Add(string label, Action undo, Action redo, object? key = null)
    {
        undone.Clear(); ++Version;
        if (key != null && done.Count > 0 && done[^1] is { } last && last.Gesture == gesture && Equals(last.Key, key)) { last.Redo = redo; return; }
        done.Add(new() { Label = label, Undo = undo, Redo = redo, Key = key, Gesture = gesture });
        if (done.Count > 200) done.RemoveAt(0);
    }
    /// <summary>Make one step out of the last few.</summary>
    public static void Join(string label, int count)
    {
        var parts = done[^count..]; done.RemoveRange(done.Count - count, count);
        done.Add(new() { Label = label, Gesture = gesture, Undo = () => { for (int i = parts.Count - 1; i >= 0; --i) parts[i].Undo(); }, Redo = () => { foreach (var p in parts) p.Redo(); } });
    }
    public static void Undo() { if (done.Count == 0) return; var s = done[^1]; done.RemoveAt(done.Count - 1); s.Undo(); undone.Add(s); ++gesture; ++Version; Skin.Say("Undo: " + s.Label, "undo-2", Skin.Dim, 1.6f); }
    public static void Redo() { if (undone.Count == 0) return; var s = undone[^1]; undone.RemoveAt(undone.Count - 1); s.Redo(); done.Add(s); ++gesture; ++Version; Skin.Say("Redo: " + s.Label, "redo-2", Skin.Dim, 1.6f); }

    // ---- common edits
    /// <summary>Change one property on some objects. find returns them again later.</summary>
    public static void Set(string label, Property p, IReadOnlyList<Func<object?>> find, object? value)
    {
        var before = find.Select(f => f() is { } o ? p.Get(o) : null).ToArray();
        void Put(Func<int, object?> v) { for (int i = 0; i < find.Count; ++i) if (find[i]() is { } o) p.Set(o, v(i)); }
        Put(_ => value);
        Add(label, () => Put(i => before[i]), () => Put(_ => value), (p, find.Count > 0 ? find[0]() : null));
    }
    /// <summary>How to find a component again after undo made a new one.</summary>
    public static Func<object?> Find(Component c)
    {
        int id = c.Node.Id, at = c.Node.components.IndexOf(c); var type = c.GetType(); var known = c;
        return () =>
        {
            if (known.Alive) return known;
            var n = World.ById(id);
            if (n == null) return null;
            var found = at < n.components.Count && n.components[at].GetType() == type ? n.components[at] : n.components.Find(x => x.GetType() == type);
            return found != null ? known = found : null;
        };
    }
    public readonly record struct Place(int Id, Vector3 At, Quaternion Turn, Vector3 Scale)
    {
        public static Place Of(Node n) => new(n.Id, n.LocalPosition, n.LocalRotation, n.LocalScale);
        public void Put() { if (World.ById(Id) is { } n) { n.LocalPosition = At; n.LocalRotation = Turn; n.LocalScale = Scale; } }
    }
    /// <summary>Nodes were moved, turned or scaled.</summary>
    public static void Moved(string label, Place[] before, object? key = null)
    {
        var after = before.Select(b => World.ById(b.Id)).Where(n => n != null).Select(n => Place.Of(n!)).ToArray();
        if (after.SequenceEqual(before)) return;
        Add(label, () => { foreach (var p in before) p.Put(); }, () => { foreach (var p in after) p.Put(); }, key);
    }
    /// <summary>Nodes that were just made.</summary>
    public static void Made(string label, IReadOnlyList<Node> nodes)
    {
        var ids = nodes.Select(n => n.Id).ToArray(); var holes = nodes.Select(Hole.Of).ToArray();
        World.Snapshot? kept = null;
        Add(label, () => { kept = World.Keep([.. ids.Select(World.ById).OfType<Node>()]); foreach (int i in ids) World.ById(i)?.Destroy(); Studio.Forget(); }, () => Fill(kept!, holes));
        Studio.Select(nodes);
    }
    /// <summary>Delete nodes so that undo brings them back in the same places.</summary>
    public static void Delete(IReadOnlyList<Node> nodes)
    {
        if (nodes.Count == 0) return;
        var ids = nodes.Select(n => n.Id).ToArray(); var holes = nodes.Select(Hole.Of).ToArray(); var kept = World.Keep(nodes);
        void Remove() { foreach (int i in ids) World.ById(i)?.Destroy(); Studio.Forget(); }
        Remove();
        Add(nodes.Count == 1 ? $"delete {nodes[0].Name}" : $"delete {ids.Length} nodes", () => Fill(kept, holes), Remove);
    }
    /// <summary>Where a node sits in the tree.</summary>
    public readonly record struct Hole(int Parent, int Order, string? Origin) { public static Hole Of(Node n) => new(n.Parent?.Id ?? 0, n.Order, n.Origin); }
    static void Fill(World.Snapshot s, Hole[] holes)
    {
        var nodes = World.Return(s, false);
        for (int i = 0; i < Math.Min(nodes.Count, holes.Length); ++i)
        {
            if (holes[i].Parent != 0 && World.ById(holes[i].Parent) is { } p) nodes[i].SetParent(p, false);
            nodes[i].Order = holes[i].Order; nodes[i].Origin = holes[i].Origin;
        }
        World.Relink();
        Studio.Select(nodes);
    }
    /// <summary>Move nodes to another parent or another place in the list.</summary>
    public static void Hang(IReadOnlyList<Node> nodes, Node? parent, int order)
    {
        var before = nodes.Select(n => (Place.Of(n), Hole.Of(n))).ToArray(); int to = parent?.Id ?? 0; var ids = nodes.Select(n => n.Id).ToArray();
        void Go()
        {
            var p = to == 0 ? null : World.ById(to); int at = order;
            foreach (int i in ids)
            {
                if (World.ById(i) is not { } n) continue;
                if (n.Parent == p) { if (at >= 0 && n.Order < at) --at; } else n.SetParent(p);
                if (at >= 0) n.Order = at++;
            }
        }
        Go();
        Add(nodes.Count == 1 ? $"move {nodes[0].Name}" : $"move {nodes.Count} nodes", () =>
        {
            foreach (var (place, hole) in before.OrderBy(b => b.Item2.Order)) if (World.ById(place.Id) is { } n) { n.SetParent(hole.Parent == 0 ? null : World.ById(hole.Parent), false); n.Order = hole.Order; n.Origin = hole.Origin; place.Put(); }
            Studio.Select([.. ids.Select(World.ById).OfType<Node>()]);
        }, Go);
    }
    /// <summary>Change the whole scene, and a file with it, by any means.</summary>
    public static void Everything(string label, string file, Action change)
    {
        var full = Assets.Full(file); var (old, before) = (File.ReadAllText(full), World.Keep()); change(); var text = File.ReadAllText(full); World.Snapshot? after = null;
        void Go(string to, World.Snapshot scene)
        {
            int[] chosen = [.. Studio.Selected.Select(n => n.Id)]; File.WriteAllText(full, to); World.ForgetPrefab(file); var path = World.ScenePath; World.Clear(); World.Return(scene, true); World.ScenePath = path; World.StartPending(); Studio.Select([.. chosen.Select(World.ById).OfType<Node>()]);
        }
        Add(label, () => { after = World.Keep(); Go(old, before); }, () => Go(text, after!));
    }
    /// <summary>Change the parts of a node by any means, with undo of the whole node.</summary>
    public static void Rework(string label, Node node, Action change)
    {
        int id = node.Id; var before = World.Keep([node]); var hole = Hole.Of(node);
        change(); World.Relink();
        World.Snapshot? after = null;
        void Swap(World.Snapshot to) { World.ById(id)?.Destroy(); Fill(to, [hole]); }
        Add(label, () => { after ??= World.Keep([World.ById(id)!]); Swap(before); }, () => Swap(after!));
    }
}
