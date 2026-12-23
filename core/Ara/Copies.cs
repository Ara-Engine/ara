using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace Ara;

/// <summary>Gives every name once: Lid, Lid#2, Lid#3.</summary>
sealed class Names(IEnumerable<string>? taken = null)
{
    readonly HashSet<string> taken = [.. taken ?? []]; readonly Dictionary<string, int> next = [];
    public string New(string name)
    {
        name = name.Replace('/', '|'); if (taken.Add(name)) return name;
        int i = next.GetValueOrDefault(name, 2); while (!taken.Add($"{name}#{i}")) ++i;
        next[name] = i + 1; return $"{name}#{i}";
    }
}

// Scene files placed in other scenes. A copy follows its file, and keeps what was changed in it: the scene that holds it stores only the
// difference, as "changes". There, nodes and parts are found by name, and null takes something away.
public static partial class World
{
    sealed class Original
    {
        /// <summary>The file with nodes and parts by name instead of in lists.</summary>
        public required JsonObject Json; public required JsonElement Element; public required string Text;
        /// <summary>The file it is itself a changed copy of.</summary>
        public string? Base;
        /// <summary>A copy nobody touched, as Contents writes it, and its parts by the path of their node.</summary>
        public JsonObject? Contents; public Vector3 Scale; public readonly Dictionary<string, (Component[] Parts, Vector3 At, Vector3 Angles, Vector3 Scale)> Nodes = [];
    }
    static readonly Dictionary<string, Original?> originals = [];
    /// <summary>Its file is another now. Files that hold it are read again too.</summary>
    internal static void ForgetPrefab(string path)
    {
        originals.Remove(path); var name = Serial.Value(path, new(), 0)!;
        foreach (var other in originals.Where(x => x.Value?.Text.Contains(name) == true).Select(x => x.Key).ToList()) ForgetPrefab(other);
    }

    static Original? Known(string path)
    {
        if (originals.TryGetValue(path, out var known)) { if (known == null) Log.Error($"{path} is made from itself"); return known; }
        if (Assets.Find(path) is not { } full) return null;
        originals[path] = null;
        try
        {
            var text = File.ReadAllText(full); var file = JsonNode.Parse(text, null, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })!.AsObject();
            if (file["nodes"] is JsonArray { Count: > 0 } nodes)
            {
                var o = nodes.Count == 1 ? Keyed(nodes[0]!) : new() { ["name"] = System.IO.Path.GetFileNameWithoutExtension(path), ["children"] = Keyed(nodes, "name", Keyed) };
                var from = (string?)o["prefab"];
                if (from != null && Known(from) is { } b)
                {
                    var own = o; o = (JsonObject)b.Json.DeepClone(); if (own["changes"] is JsonObject changes) Merge(o, changes);
                    foreach (var k in (string[])["name", "scale", "active", "tags", "seat"]) if (own[k] is { } v) o[k] = v.DeepClone();
                }
                if (file["materials"] is JsonObject shared) Merge(o, new() { ["materials"] = shared.DeepClone() });
                Added(o);
                if (o["prefab"] == null) return originals[path] = new() { Text = text, Json = o, Element = JsonSerializer.SerializeToElement(o), Base = from };
            }
            else Log.Error($"{path} has no nodes");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException) { Log.Error($"{path}: {e.Message}"); }
        originals.Remove(path); return null;
    }
    /// <summary>What a changed copy added has names like everything else, once it is a file of its own.</summary>
    static void Added(JsonObject n)
    {
        var all = n["children"] as JsonObject;
        if (n["new"] is JsonArray added) { n.Remove("new"); if (all == null) n["children"] = all = []; var names = new Names(all.Select(x => x.Key)); foreach (var x in added) all[names.New((string?)x!["name"] ?? "Node")] = Keyed(x); }
        if (all != null) foreach (var (_, x) in all.ToList()) if (x is JsonObject o) Added(o);
    }
    static JsonObject Keyed(JsonNode n)
    {
        var o = new JsonObject();
        foreach (var (k, v) in n.AsObject()) o[k] = v is JsonArray list && k is "parts" or "children" ? k == "parts" ? Keyed(list, "type", x => { var part = (JsonObject)x.DeepClone(); part.Remove("type"); return part; }) : Keyed(list, "name", Keyed) : v?.DeepClone();
        return o;
    }
    static JsonObject Keyed(JsonArray list, string by, Func<JsonNode, JsonObject> value) { var o = new JsonObject(); var names = new Names(); foreach (var x in list) o[names.New((string?)x![by] ?? "Node")] = value(x); return o; }

    /// <summary>What has to be merged into one to get the other. Changes of copies inside a copy stay in one piece, because they hold nulls themselves.</summary>
    static JsonObject Difference(JsonObject from, JsonObject to)
    {
        var d = new JsonObject();
        foreach (var (k, v) in to) if (!JsonNode.DeepEquals(from[k], v)) d[k] = k != "changes" && from[k] is JsonObject a && v is JsonObject b ? Difference(a, b) : v?.DeepClone();
        foreach (var (k, _) in from) if (!to.ContainsKey(k)) d[k] = null;
        return d;
    }
    static void Merge(JsonObject into, JsonObject changes)
    {
        foreach (var (k, v) in changes)
            if (v == null) into.Remove(k);
            else if (k != "changes" && v is JsonObject more) { if (into[k] is not JsonObject o) into[k] = o = []; Merge(o, more); }
            else into[k] = v.DeepClone();
    }

    /// <summary>Add a scene file to the world as one node. Use it for anything that appears many times.</summary>
    public static Node? Place(string prefab, Vector3 at = default, Quaternion? rotation = null, Node? parent = null) => Place(prefab, at, rotation, parent, default, null);
    static Node? Place(string prefab, Vector3 at, Quaternion? turn, Node? parent, JsonElement changes, Serial.Context? outer)
    {
        for (var o = outer; o != null; o = o.Outer) if (o.File == prefab) { Log.Error($"{prefab} holds itself, which would never end"); return null; }
        if (Known(prefab) is not { } original) return null;
        var whole = original.Element;
        if (changes.ValueKind == JsonValueKind.Object) { var json = (JsonObject)original.Json.DeepClone(); Merge(json, JsonObject.Create(changes)!); whole = JsonSerializer.SerializeToElement(json); }
        var c = new Serial.Context(outer) { File = prefab }; Materials(whole, c);
        if (Read(whole, parent, c) is not { } n) return null;
        c.Root = n; n.Prefab = prefab; n.LocalPosition = at; if (turn is { } r) n.LocalRotation = r;
        if (outer == null) c.Join();
        return n;
    }

    // ---- names inside a copy
    /// <summary>The name a node has in the file its copy came from, or null for one that was added to the copy.</summary>
    static string? From(Node n) => n.Origin != null && n.Parent is { } p && (p.Prefab != null || From(p) != null) ? n.Origin : null;
    static string Key(Node n)
    {
        if (From(n) is { } known) return known;
        var names = new Names(n.Parent!.children.Select(From).OfType<string>());
        foreach (var x in n.Parent.children) if (!x.Helper && From(x) == null) { var name = names.New(x.Name); if (x == n) return name; }
        return n.Name;
    }
    internal static string Path(Node top, Node n) => n == top ? "" : n.Parent == top ? Key(n) : Path(top, n.Parent!) + "/" + Key(n);
    internal static Node? Reach(Node top, string path)
    {
        Node? n = top; if (path == "") return n;
        foreach (var k in path.Split('/')) if ((n = n.children.Find(x => !x.Helper && Key(x) == k)) == null) return null;
        return n;
    }
    static IEnumerable<Node> Inside(Node n) => n.children.Where(x => !x.Helper).SelectMany(x => Inside(x).Prepend(x));
    /// <summary>The outermost copy this node belongs to, or null.</summary>
    internal static Node? CopyOf(Node n) { Node? top = null; for (var p = n; p != null; p = p.Parent) if (p.Prefab != null) top = p; return top; }

    // ---- what is different in a copy
    static JsonObject Contents(Node n, Serial.Context? outer)
    {
        var c = new Serial.Context(outer, outer?.Quiet ?? true) { Root = n }; var b = new StringBuilder(); Write(n, c, b, 0);
        var o = JsonNode.Parse(b.ToString())!.AsObject(); foreach (var k in (string[])["name", "at", "turn", "scale"]) o.Remove(k);
        if (c.shared.Length > 0) o["materials"] = JsonNode.Parse("{" + c.shared + "}");
        return o;
    }
    static Original? Untouched(string prefab)
    {
        if (Known(prefab) is not { } o || o.Contents != null) return Known(prefab);
        if (Place(prefab) is not { } n) return null;
        o.Contents = Contents(n, null); o.Scale = n.LocalScale; foreach (var x in Inside(n).Prepend(n)) o.Nodes[Path(n, x)] = ([.. x.components], x.LocalPosition, x.Angles, x.LocalScale);
        n.Destroy(); return o;
    }
    static JsonObject? Changes(Node copy, Serial.Context? c) => Untouched(copy.Prefab!) is { } o ? Difference(o.Contents!, Contents(copy, c)) : null;
    /// <summary>What was changed in a copy, one line each: Lid › Light › Color.</summary>
    internal static List<string> Changed(Node copy)
    {
        var list = new List<string>(); if (Changes(copy, null) is { } all) Of(all, []); return list;
        void Say(string[] at, string what) => list.Add(string.Join(" › ", [.. at, what]));
        void Of(JsonObject o, string[] at)
        {
            foreach (var (k, v) in o)
                if (k == "children" && v is JsonObject nodes) { foreach (var (name, x) in nodes) if (x is JsonObject inner) Of(inner, [.. at, name]); else Say(at, name + " is gone"); }
                else if (k is "parts" or "materials" && v is JsonObject parts) { foreach (var (key, x) in parts) { var name = key.TrimStart('#'); if (x is not JsonObject p) Say(at, name + " is gone"); else if (p.Count == 0) Say(at, name + " is new"); else foreach (var (value, _) in p) Say([.. at, name], value); } }
                else if (k == "new" && v is JsonArray added) foreach (var x in added) Say(at, $"{x!["name"]} is new");
                else Say(at, k switch { "at" => "position", "turn" => "rotation", _ => k });
        }
    }
    /// <summary>The same part in a copy nobody touched, for its usual values. Null outside of copies and for parts that were added.</summary>
    internal static Component? Usual(Component c)
    {
        if (CopyOf(c.Node) is not { } copy || Untouched(copy.Prefab!) is not { } o || !o.Nodes.TryGetValue(Path(copy, c.Node), out var was)) return null;
        int nth = c.Node.components.Where(x => x.GetType() == c.GetType()).TakeWhile(x => x != c).Count(); return was.Parts.Where(x => x.GetType() == c.GetType()).ElementAtOrDefault(nth);
    }

    /// <summary>Where a node inside of a copy is in its file.</summary>
    internal static (Vector3 at, Vector3 angles, Vector3 scale)? UsualPlace(Node n) => CopyOf(n) is { } copy && copy != n && Untouched(copy.Prefab!) is { } o && o.Nodes.TryGetValue(Path(copy, n), out var was) ? (was.At, was.Angles, was.Scale) : null;

    // ---- copies and their file, for the editor
    /// <summary>Make a file out of a node, which becomes its first copy.</summary>
    internal static void MakePrefab(Node n, string path)
    {
        File.WriteAllText(Assets.Full(path), Bare(n, null, n.Name, n.LocalScale)); ForgetPrefab(path); n.Prefab = path; Name(n);
    }
    /// <summary>The names that nodes get in a file they are written to.</summary>
    static void Name(Node n) { var names = new Names(); foreach (var x in n.children) if (!x.Helper) { x.Origin = names.New(x.Name); if (x.Prefab == null) Name(x); } }
    static string Bare(Node n, string? prefab, string name, Vector3 scale)
    {
        var was = (n.Name, n.Prefab, n.LocalPosition, n.LocalRotation, n.LocalScale);
        (n.Name, n.Prefab, n.LocalPosition, n.LocalRotation, n.LocalScale) = (name, prefab, default, Quaternion.Identity, scale);
        try { return Capture([n]); } finally { (n.Name, n.Prefab, n.LocalPosition, n.LocalRotation, n.LocalScale) = was; }
    }
    /// <summary>Put the changes of a copy into its file, for all other copies too.</summary>
    internal static void IntoFile(Node copy) { if (Untouched(copy.Prefab!) is { } o) Follow(copy.Prefab!, copy, Bare(copy, o.Base, (string?)o.Json["name"] ?? copy.Name, o.Scale)); }
    /// <summary>Make all copies of a file new when it is another now, each with its own changes. Nodes keep their numbers. False when there was nothing to do.</summary>
    internal static bool Follow(string file, Node? source = null, string? text = null)
    {
        var full = Assets.Full(file); if (!originals.TryGetValue(file, out var o) || o == null || text == null && o.Text == File.ReadAllText(full)) return false;
        var copies = Everything().Where(n => n.Prefab == file).ToList(); if (copies.Count == 0) { ForgetPrefab(file); return false; }
        var c = new Serial.Context { live = [], Renew = file }; foreach (var n in copies) if (n != source && Changes(n, c) is { } own) c.Kept[n] = own;
        if (text != null) File.WriteAllText(full, text);
        ForgetPrefab(file); if (Known(file) == null) { originals[file] = o; return false; } // half written, or broken
        if (source != null && o.Base == null) Name(source);
        var all = Capture(null, c); var path = ScenePath; Clear(); Restore(all, true, "snapshot", c.live); ScenePath = path; StartPending(); return true;
    }
    /// <summary>What a value of an untouched copy is in this one: the same node or material here instead of there.</summary>
    internal static object? Twin(object? v, object? now, Node copy) => v switch
    {
        Node n => CopyOf(n) is { } top ? Reach(copy, Path(top, n)) : null,
        Component p => Twin(p.node, null, copy) is Node n ? n.components.Find(x => x.GetType() == p.GetType()) : null,
        Material m when now is Material x && x.Name == m.Name && x.Source == m.Source => now,
        Material { Source: null } m => Inside(copy).Prepend(copy).SelectMany(n => n.components).SelectMany(c => Property.Of(c.GetType()).Where(p => p.Type == typeof(Material)).Select(p => p.Get(c))).OfType<Material>().FirstOrDefault(x => x.Name == m.Name) ?? m,
        _ => v,
    };
    /// <summary>Make a copy new from its file, without its changes. Nodes keep their numbers.</summary>
    internal static Node? Renew(Node copy)
    {
        var ids = Inside(copy).Select(x => (Path(copy, x), x.Id)).ToList(); int order = copy.Order, id = copy.Id; var parent = copy.Parent; var from = copy.Origin;
        if (Place(copy.Prefab!, copy.LocalPosition, copy.LocalRotation, parent) is not { } n) return null;
        n.Name = copy.Name; n.LocalScale = copy.LocalScale; copy.Destroy(); n.Id = id; n.Origin = from; n.Order = order; foreach (var (path, i) in ids) if (Reach(n, path) is { } x) x.Id = i;
        return n;
    }
    /// <summary>Undo makes nodes again. Whatever pointed at the old ones finds the new ones by their numbers.</summary>
    internal static void Relink()
    {
        Dictionary<int, Node>? all = null;
        object? New(object? v)
        {
            if (v is not (Node { Alive: false } or Component { node.Alive: false })) return v;
            all ??= Everything().DistinctBy(n => n.Id).ToDictionary(n => n.Id);
            return all.GetValueOrDefault(v is Node n ? n.Id : ((Component)v).node!.Id) is { } found ? v is Node ? found : found.components.Find(c => c.GetType() == v.GetType()) : v;
        }
        foreach (var n in Everything()) foreach (var c in n.components) foreach (var p in Property.Of(c.GetType()))
            if (p.Points) { var v = p.Get(c); if (v is System.Collections.IList list) { for (int i = 0; i < list.Count; ++i) if (New(list[i]) is var x && x != list[i]) list[i] = x; } else if (New(v) is var x && x != v) p.Set(c, x); }
    }
}
