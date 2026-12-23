using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
namespace Ara;

/// <summary>One editable value of a component, material or settings object. Scene files and the editor both work from this list.</summary>
public sealed class Property
{
    readonly MemberInfo member;
    public string Name => member.Name;
    public Type Type { get; }
    public RangeAttribute? Range { get; }
    /// <summary>Heading that starts with this property.</summary>
    public string? Section { get; }
    /// <summary>What the comment in the code says about it.</summary>
    public string Tip => field ??= Docs.Of(member);
    internal Property(MemberInfo m)
    {
        member = m;
        Type = m is FieldInfo f ? f.FieldType : ((PropertyInfo)m).PropertyType;
        Range = m.GetCustomAttribute<RangeAttribute>();
        Section = m.GetCustomAttribute<SectionAttribute>()?.Name;
    }
    public object? Get(object of) => member is FieldInfo f ? f.GetValue(of) : ((PropertyInfo)member).GetValue(of);
    public void Set(object of, object? value) { if (member is FieldInfo f) f.SetValue(of, value); else ((PropertyInfo)member).SetValue(of, value); }

    /// <summary>A quick way to set a number of one object many times.</summary>
    internal Action<float> Setter(object of) => member is PropertyInfo p ? p.SetMethod!.CreateDelegate<Action<float>>(of) : v => Set(of, v);

    static readonly Dictionary<Type, Property[]> cache = [];
    /// <summary>Public fields and settable properties, without those marked Hide. The base class comes last.</summary>
    public static Property[] Of(Type type)
    {
        lock (cache)
        {
            if (cache.TryGetValue(type, out var list)) return list;
            var found = type.GetMembers(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m is FieldInfo { IsInitOnly: false } || m is PropertyInfo { CanRead: true, CanWrite: true } p && p.GetIndexParameters().Length == 0 && p.GetMethod!.IsPublic && p.SetMethod!.IsPublic)
                .Where(m => m.GetCustomAttribute<HideAttribute>() == null).Select(m => new Property(m)).Where(p => Serial.Supported(p.Type));
            return cache[type] = [.. found.OrderBy(p => p.member.DeclaringType == typeof(Component)).ThenBy(p => p.member.MetadataToken)];
        }
    }
}

/// <summary>Comments from the code, which the compiler writes next to each library.</summary>
static class Docs
{
    static readonly Dictionary<Assembly, Dictionary<string, string>> files = [];
    static Dictionary<string, string> File(Assembly a)
    {
        if (files.TryGetValue(a, out var known)) return known;
        var path = Path.Combine(AppContext.BaseDirectory, a.GetName().Name + ".xml");
        var found = files[a] = [];
        if (System.IO.File.Exists(path))
            foreach (var m in System.Xml.Linq.XDocument.Load(path).Descendants("member"))
                if (m.Element("summary") is { } text) found[m.Attribute("name")!.Value] = System.Text.RegularExpressions.Regex.Replace(text.Value, @"\s+", " ").Trim();
        return found;
    }
    public static string Of(MemberInfo m)
    {
        var type = m as Type ?? m.DeclaringType!;
        var name = (m switch { Type => "T:", FieldInfo => "F:", _ => "P:" }) + type.FullName?.Replace('+', '.') + (m is Type ? "" : "." + m.Name);
        return File(type.Assembly).GetValueOrDefault(name, "");
    }
}

/// <summary>Turns objects into JSON and back by looking at their properties.</summary>
public static class Serial
{
    static readonly Type[] leaves = [typeof(string), typeof(Vector2), typeof(Vector3), typeof(Vector4), typeof(Quaternion), typeof(Color), typeof(Texture), typeof(Material), typeof(Mesh), typeof(Model), typeof(Sound), typeof(Shape), typeof(Node), typeof(Sheet), typeof(Tileset)];
    static readonly Type[] held = [typeof(Texture), typeof(Material), typeof(Mesh), typeof(Model), typeof(Sound), typeof(Shape), typeof(Sheet), typeof(Tileset), typeof(Moves), typeof(Film)];
    internal static bool Supported(Type t) => t.IsPrimitive || t.IsEnum || Array.IndexOf(leaves, t) >= 0 || typeof(Component).IsAssignableFrom(t)
        || t.IsArray && Supported(t.GetElementType()!) || t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) && Supported(t.GetGenericArguments()[0])
        || Nullable.GetUnderlyingType(t) is { } n && Supported(n) || Plain(t);
    /// <summary>A small data class of the game or the engine.</summary>
    internal static bool Plain(Type t) => t is { IsPrimitive: false, IsAbstract: false, IsPublic: true } or { IsNestedPublic: true, IsAbstract: false } && (t.Assembly == App.Game || t.Assembly == typeof(Serial).Assembly) && !typeof(Component).IsAssignableFrom(t) && !typeof(Delegate).IsAssignableFrom(t) && (t.IsValueType || t.GetConstructor([]) != null);

    /// <summary>What a scene shares while it is being written or read.</summary>
    internal sealed class Context
    {
        public readonly Dictionary<Material, string> names = [];
        public readonly Dictionary<string, Material> materials = [];
        public readonly Dictionary<int, Node> nodes = [];
        public readonly List<Action> links = [];
        public readonly StringBuilder shared = new();
        /// <summary>Set for snapshots in memory: things that code made are kept as they are instead of being described.</summary>
        public Dictionary<string, object>? live;
        public bool fresh;
        readonly Dictionary<object, string> known = new(ReferenceEqualityComparer.Instance);
        public string Keep(object o) { if (!known.TryGetValue(o, out var key)) { known[o] = key = "@" + known.Count; live![key] = o; } return key; }
        /// <summary>Nodes that something points at. Only those need a number in the file.</summary>
        public readonly Dictionary<Node, int> linked = [];
        public string Link(Node? n) { if (live != null) return n is { Alive: true } ? n.Id.ToString() : "null"; if (n is not { Alive: true }) return "null"; if (!linked.TryGetValue(n, out int i)) linked[n] = i = linked.Count + 1; return i.ToString(); }
    }

    // ---- writing
    static string Num(float v) => float.IsFinite(v) ? v.ToString("0.#####", CultureInfo.InvariantCulture) : "0";
    static string Quote(string s) => JsonSerializer.Serialize(s, options);
    static readonly JsonSerializerOptions options = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    internal static string? Value(object? v, Context c, int depth)
    {
        if (c.live != null && v is Texture or Mesh or Model or Sound or Shape or Material or Sheet or Tileset or Document) return Quote(c.Keep(v!));
        switch (v)
        {
            case null: return "null";
            case bool b: return b ? "true" : "false";
            case float f: return Num(f);
            case double d: return d.ToString("R", CultureInfo.InvariantCulture);
            case string s: return Quote(s);
            case Enum e: return Quote(e.ToString());
            case Vector2 a: return $"[{Num(a.X)}, {Num(a.Y)}]";
            case Vector3 a: return $"[{Num(a.X)}, {Num(a.Y)}, {Num(a.Z)}]";
            case Vector4 a: return $"[{Num(a.X)}, {Num(a.Y)}, {Num(a.Z)}, {Num(a.W)}]";
            case Quaternion q: return $"[{Num(q.X)}, {Num(q.Y)}, {Num(q.Z)}, {Num(q.W)}]";
            case Color k: return k is { R: >= 0 and <= 1, G: >= 0 and <= 1, B: >= 0 and <= 1 } ? Quote(k.ToString()) : $"[{Num(k.R)}, {Num(k.G)}, {Num(k.B)}, {Num(k.A)}]";
            case Texture t: return t.Source is { } ts ? Quote(ts) : null;
            case Mesh m: return m.Source is { } ms ? Quote(ms) : null;
            case Model m: return Quote(m.Source);
            case Document { Source: { } file }: return Quote(file);
            case Sound s: return s.Source is { } ss ? Quote(ss) : null;
            case Shape s: return s.Source is { } shape ? Quote(shape) : null;
            case Sheet s: return s.Source is { } sheet ? Quote(sheet) : null;
            case Tileset { Source: { } tiles }: return Quote(tiles);
            case Material m:
                if (m.Source != null) return Quote(m.Source);
                if (!c.names.TryGetValue(m, out var name))
                {
                    name = "#" + (m.Name != "" && !c.names.ContainsValue("#" + m.Name) ? m.Name : $"material{c.names.Count + 1}");
                    c.names[m] = name;
                    c.shared.Append(c.shared.Length > 0 ? ",\n" : "").Append("    ").Append(Quote(name)).Append(": ").Append(Object(m, c, 2));
                }
                return Quote(name);
            case Node n: return c.Link(n);
            case Component p: return c.Link(p.node);
            case IList list:
                var items = list.Cast<object?>().Select(i => Value(i, c, depth + 1) ?? "null").ToList();
                var one = "[" + string.Join(", ", items) + "]";
                return one.Length < 120 && !one.Contains('\n') ? one : "[\n" + string.Join(",\n", items.Select(i => new string(' ', depth * 2 + 2) + i)) + "\n" + new string(' ', depth * 2) + "]";
            case IFormattable n when v.GetType().IsPrimitive: return n.ToString(null, CultureInfo.InvariantCulture);
            default: return Object(v, c, depth);
        }
    }
    static readonly Dictionary<Type, object?> defaults = [];
    static object? Default(Type t) { if (!defaults.TryGetValue(t, out var d)) defaults[t] = d = Activator.CreateInstance(t); return d; }
    static bool Same(object? a, object? b) => a is IList x && b is IList y ? x.Count == y.Count && x.Cast<object?>().Zip(y.Cast<object?>()).All(p => Same(p.First, p.Second)) : Equals(a, b);
    /// <summary>All values that differ from a new object of the same type.</summary>
    internal static string Object(object o, Context c, int depth, string? head = null)
    {
        var plain = Default(o.GetType());
        var lines = new List<string>();
        if (head != null) lines.Add(head);
        foreach (var p in Property.Of(o.GetType()))
        {
            var v = p.Get(o);
            if (plain != null && Same(v, p.Get(plain))) continue;
            if (Value(v, c, depth + 1) is { } text) lines.Add($"{Quote(p.Name)}: {text}");
            else Log.Warn($"{o.GetType().Name}.{p.Name} was made by code and has no file, so it is not saved");
        }
        if (lines.Count == 0) return "{}";
        var one = "{ " + string.Join(", ", lines) + " }";
        if (one.Length < 110 && !one.Contains('\n')) return one;
        var pad = new string(' ', depth * 2);
        return "{\n" + string.Join(",\n", lines.Select(l => pad + "  " + l)) + "\n" + pad + "}";
    }
    internal static string Text(object o) => Object(o, new(), 0) + "\n";

    // ---- reading
    internal static void Fill(object o, JsonElement json, Context? c = null)
    {
        c ??= new();
        foreach (var p in Property.Of(o.GetType()))
            if (json.TryGetProperty(p.Name, out var v))
                try
                {
                    // References to nodes wait until every node exists.
                    if (p.Type == typeof(Node) || typeof(Component).IsAssignableFrom(p.Type)) { if (v.ValueKind == JsonValueKind.Number) { int id = v.GetInt32(); c.links.Add(() => { if (c.nodes.TryGetValue(id, out var n) || c.live != null && (n = World.ById(id)) != null) p.Set(o, p.Type == typeof(Node) ? n : n.components.Find(x => p.Type.IsInstanceOfType(x))); }); } }
                    else p.Set(o, Read(v, p.Type, c));
                }
                catch (Exception e) when (e is FormatException or InvalidOperationException or ArgumentException or KeyNotFoundException) { Log.Error($"{o.GetType().Name}.{p.Name}: cannot read {v.GetRawText()}"); }
        foreach (var member in json.EnumerateObject())
            if (member.Name is not ("type" or "state") && !Property.Of(o.GetType()).Any(p => p.Name == member.Name)) Log.Warn($"{o.GetType().Name} has no {member.Name}");
    }
    internal static object? Read(JsonElement v, Type t, Context c)
    {
        if (Nullable.GetUnderlyingType(t) is { } inner) { if (v.ValueKind == JsonValueKind.Null) return null; t = inner; }
        float F(int i) => i < v.GetArrayLength() ? v[i].GetSingle() : 0;
        if (v.ValueKind == JsonValueKind.Null) return null;
        if (c.live != null && v.ValueKind == JsonValueKind.String && Array.IndexOf(held, t) >= 0) return c.live[v.GetString()!];
        if (t == typeof(string)) return v.GetString();
        if (t == typeof(bool)) return v.GetBoolean();
        if (t.IsEnum) return v.ValueKind == JsonValueKind.Number ? Enum.ToObject(t, v.GetInt32()) : Enum.Parse(t, v.GetString()!, true);
        if (t.IsPrimitive) return Convert.ChangeType(v.GetDouble(), t, CultureInfo.InvariantCulture);
        if (t == typeof(Vector2)) return new Vector2(F(0), F(1));
        if (t == typeof(Vector3)) return new Vector3(F(0), F(1), F(2));
        if (t == typeof(Vector4)) return new Vector4(F(0), F(1), F(2), F(3));
        if (t == typeof(Quaternion)) return new Quaternion(F(0), F(1), F(2), F(3));
        if (t == typeof(Color)) return v.ValueKind == JsonValueKind.String ? Color.Parse(v.GetString()!) : new Color(F(0), F(1), F(2), v.GetArrayLength() > 3 ? F(3) : 1);
        if (t == typeof(Texture)) return Texture.Load(v.GetString()!);
        if (t == typeof(Mesh)) return Mesh.Named(v.GetString()!);
        if (t == typeof(Model)) return Model.Load(v.GetString()!);
        if (t == typeof(Sound)) return Sound.Load(v.GetString()!);
        if (t == typeof(Shape)) return Shape.Parse(v.GetString()!);
        if (t == typeof(Sheet)) return Sheet.Load(v.GetString()!);
        if (t == typeof(Tileset) && v.ValueKind == JsonValueKind.String) return Tileset.Load(v.GetString()!);

        if (v.ValueKind == JsonValueKind.String && typeof(Document).IsAssignableFrom(t)) return Document.Load(t, v.GetString()!);
        if (t == typeof(Material))
        {
            if (v.ValueKind == JsonValueKind.Object) { var m = new Material(); Fill(m, v, c); return m; }
            var name = v.GetString()!;
            return name.StartsWith('#') ? c.materials.GetValueOrDefault(name) : Material.Load(name);
        }
        if (t.IsArray) { var e = t.GetElementType()!; var a = Array.CreateInstance(e, v.GetArrayLength()); for (int i = 0; i < a.Length; ++i) a.SetValue(Read(v[i], e, c), i); return a; }
        if (t.IsGenericType) { var e = t.GetGenericArguments()[0]; var l = (IList)Activator.CreateInstance(t)!; foreach (var i in v.EnumerateArray()) l.Add(Read(i, e, c)); return l; }
        var o = Activator.CreateInstance(t)!;
        Fill(o, v, c);
        return o;
    }

    // ---- component types by name
    static Dictionary<string, Type>? types;
    /// <summary>Every component of the engine and the game.</summary>
    public static IReadOnlyDictionary<string, Type> Components => types ??= typeof(Serial).Assembly.GetTypes().Concat(App.Game.GetTypes())
        .Where(t => typeof(Component).IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor([]) != null).DistinctBy(t => t.Name).ToDictionary(t => t.Name);
}

public static partial class World
{
    /// <summary>File the current scene came from.</summary>
    public static string? ScenePath { get; internal set; }
    static void Write(Node n, Serial.Context c, StringBuilder b, int depth)
    {
        var pad = new string(' ', depth * 2);
        string V(Vector3 v) => Serial.Value(v, c, 0)!;
        b.Append(pad).Append(c.live != null ? $"{{ \"id\": {n.Id}, \"name\": {Serial.Value(n.Name, c, 0)}" : $"{{ \u0001{n.Id}\u0001\"name\": {Serial.Value(n.Name, c, 0)}");
        if (n.LocalPosition != default) b.Append($", \"at\": {V(n.LocalPosition)}");
        if (n.LocalRotation != Quaternion.Identity) b.Append($", \"turn\": {Serial.Value(n.LocalRotation, c, 0)}");
        if (n.LocalScale != Vector3.One) b.Append($", \"scale\": {V(n.LocalScale)}");
        if (!n.Active) b.Append(", \"active\": false");
        if (n.Tags.Count > 0) b.Append($", \"tags\": [{string.Join(", ", n.Tags.Order().Select(t => Serial.Value(t, c, 0)))}]");
        if (n.Prefab != null) { b.Append($", \"prefab\": {Serial.Value(n.Prefab, c, 0)} }}"); return; }
        if (n.components.Count > 0)
        {
            b.Append(",\n").Append(pad).Append("  \"parts\": [\n");
            b.Append(string.Join(",\n", n.components.Select(p => pad + "    " + Serial.Object(p, c, depth + 2, $"\"type\": \"{p.GetType().Name}\"" + (c.live != null && p.Keep() is { } state ? $", \"state\": \"{c.Keep(state)}\"" : "")))));
            b.Append("\n").Append(pad).Append("  ]");
        }
        var children = n.children.Where(x => !x.Helper).ToList();
        if (children.Count > 0)
        {
            b.Append(",\n").Append(pad).Append("  \"children\": [\n");
            for (int i = 0; i < children.Count; ++i) { if (i > 0) b.Append(",\n"); Write(children[i], c, b, depth + 2); }
            b.Append("\n").Append(pad).Append("  ]");
        }
        b.Append(" }");
    }
    /// <summary>The whole scene, or some nodes, as text.</summary>
    public static string Capture(IEnumerable<Node>? only = null) => Capture(only, new());
    static string Capture(IEnumerable<Node>? only, Serial.Context c)
    {
        var nodes = new StringBuilder();
        int n = 0;
        foreach (var r in (only ?? roots).Where(r => !r.Helper)) { if (n++ > 0) nodes.Append(",\n"); Write(r, c, nodes, 2); }
        var b = new StringBuilder("{\n");
        if (only == null)
        {
            b.Append("  \"weather\": ").Append(Serial.Object(Weather, c, 1)).Append(",\n");
            b.Append("  \"picture\": ").Append(Serial.Object(Picture, c, 1)).Append(",\n");
        }
        if (c.shared.Length > 0) b.Append("  \"materials\": {\n").Append(c.shared).Append("\n  },\n");
        var numbers = c.linked.ToDictionary(x => x.Key.Id, x => x.Value);
        var text = System.Text.RegularExpressions.Regex.Replace(nodes.ToString(), "\u0001(\\d+)\u0001", m => numbers.TryGetValue(int.Parse(m.Groups[1].Value), out int k) ? $"\"id\": {k}, " : "");
        return b.Append("  \"nodes\": [\n").Append(text).Append("\n  ]\n}\n").ToString();
    }
    /// <summary>Nodes exactly as they are now, with their numbers and everything that code made for them. For undo and for ending play.</summary>
    internal sealed record Snapshot(string Text, Dictionary<string, object> Live, (Material, Material)[] Looks);
    internal static Snapshot Keep(IEnumerable<Node>? only = null)
    {
        var c = new Serial.Context { live = [] };
        var text = Capture(only, c);
        return new(text, c.live, only != null ? [] : [.. c.live.Values.OfType<Material>().Select(m => (m, m.Copy()))]);
    }
    /// <summary>fresh gives the nodes new numbers, for copies.</summary>
    internal static List<Node> Return(Snapshot s, bool settings, bool fresh = false)
    {
        foreach (var (material, before) in s.Looks) material.Become(before);
        return Restore(s.Text, settings, "snapshot", s.Live, fresh) ?? [];
    }
    internal static Node? ById(int id) { foreach (var n in Everything()) if (n.Id == id) return n; return null; }
    public static void Save(string path)
    {
        var full = Assets.Full(path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        foreach (var t in All<Terrain>()) t.Store(path);
        var temporary = full + ".new";
        File.WriteAllText(temporary, Capture());
        File.Move(temporary, full, true); // a crash while saving never leaves half a scene
        ScenePath = path;
    }
    /// <summary>Replace the world with a scene file.</summary>
    public static bool Load(string path)
    {
        if (Edited is { } e && e.path == path) { EditedUsed = true; Clear(); ScenePath = path; Return(e.scene, true); return true; }
        if (Assets.Find(path) is not { } full) return false;
        Clear();
        ScenePath = path;
        return Restore(File.ReadAllText(full), true, path) != null;
    }
    /// <summary>The scene as it is in the editor, which the game gets instead of the file.</summary>
    internal static (string path, Snapshot scene)? Edited; internal static bool EditedUsed;
    internal static void Resume(string full) { foreach (var t in All<Terrain>()) t.Store(ScenePath ?? "new.scene"); File.WriteAllText(full, Capture()); }
    static readonly Dictionary<string, string> prefabs = [];
    /// <summary>Add a scene file to the world as one node. Use it for anything that appears many times.</summary>
    public static Node? Place(string prefab, Vector3 at = default, Quaternion? rotation = null, Node? parent = null)
    {
        if (!prefabs.TryGetValue(prefab, out var text)) { if (Assets.Find(prefab) is not { } full) return null; prefabs[prefab] = text = File.ReadAllText(full); }
        var made = Restore(text, false, prefab);
        if (made == null || made.Count == 0) return null;
        var n = made[0];
        if (made.Count > 1) { n = Spawn(System.IO.Path.GetFileNameWithoutExtension(prefab)); foreach (var m in made) m.SetParent(n, false); }
        n.Prefab = prefab;
        if (parent != null) n.SetParent(parent, false);
        n.LocalPosition = at; if (rotation is { } r) n.LocalRotation = r;
        return n;
    }
    internal static void ForgetPrefab(string path) => prefabs.Remove(path);

    /// <summary>Build nodes from text made by Capture.</summary>
    public static List<Node>? Restore(string text, bool settings, string from) => Restore(text, settings, from, null);
    static List<Node>? Restore(string text, bool settings, string from, Dictionary<string, object>? live, bool fresh = false)
    {
        JsonDocument json;
        try { json = JsonDocument.Parse(text, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException e) { Log.Error($"{from}: {e.Message}"); return null; }
        var root = json.RootElement;
        var c = new Serial.Context { live = live, fresh = fresh };
        if (settings && root.TryGetProperty("weather", out var w)) { var v = new Weather(); Serial.Fill(v, w, c); Weather = v; }
        if (settings && root.TryGetProperty("picture", out var p)) { var v = new Picture(); Serial.Fill(v, p, c); Picture = v; }
        if (root.TryGetProperty("materials", out var shared))
            foreach (var m in shared.EnumerateObject()) { var made = new Material { Name = m.Name[1..] }; Serial.Fill(made, m.Value, c); c.materials[m.Name] = made; }
        var list = new List<Node>();
        if (root.TryGetProperty("nodes", out var nodes)) foreach (var n in nodes.EnumerateArray()) if (Read(n, null, c) is { } made) list.Add(made);
        foreach (var link in c.links) link();
        return list;
    }
    static Node? Read(JsonElement j, Node? parent, Serial.Context c)
    {
        T Get<T>(string key, T other) => j.TryGetProperty(key, out var v) ? (T)Serial.Read(v, typeof(T), c)! : other;
        var name = Get("name", "Node");
        var at = Get("at", Vector3.Zero);
        var turn = Quaternion.Normalize(Get("turn", Quaternion.Identity));
        Node? n;
        if (j.TryGetProperty("prefab", out var prefab))
        {
            n = Place(prefab.GetString()!, at, turn, parent);
            if (n == null) return null;
            n.Name = name;
        }
        else { n = parent != null ? parent.Spawn(name) : Spawn(name); n.Pose(at, turn); }
        if (j.TryGetProperty("scale", out _)) n.LocalScale = Get("scale", Vector3.One);
        if (j.TryGetProperty("id", out var id)) { c.nodes[id.GetInt32()] = n; if (c.live != null && !c.fresh) n.Id = id.GetInt32(); }
        if (j.TryGetProperty("tags", out var tags)) foreach (var t in tags.EnumerateArray()) n.Tags.Add(t.GetString()!);
        n.Active = Get("active", true);
        if (n.Prefab != null) return n;
        if (j.TryGetProperty("parts", out var parts))
            foreach (var part in parts.EnumerateArray())
            {
                var type = part.GetProperty("type").GetString()!;
                if (!Serial.Components.TryGetValue(type, out var t)) { Log.Error($"{n.Path}: there is no component called {type}"); continue; }
                var made = (Component)Activator.CreateInstance(t)!;
                Serial.Fill(made, part, c);
                if (c.live != null && part.TryGetProperty("state", out var state)) made.Return(c.live[state.GetString()!]);
                n.Add(made);
            }
        if (j.TryGetProperty("children", out var children)) foreach (var k in children.EnumerateArray()) Read(k, n, c);
        return n;
    }
}

/// <summary>Progress and settings that survive closing the game. Any plain object works.</summary>
public static class Save
{
    static string File_(string name) => Path.Combine(App.DataRoot, "saves", name + ".json");
    public static void Write<T>(string name, T value)
    {
        var path = File_(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(value, options));
        if (File.Exists(path)) File.Copy(path, path + ".old", true);
        File.Move(path + ".new", path, true);
    }
    /// <summary>The saved value, or a new one. A damaged file falls back to the previous save.</summary>
    public static T Read<T>(string name) where T : new()
    {
        foreach (var path in new[] { File_(name), File_(name) + ".old" })
            try { if (File.Exists(path) && JsonSerializer.Deserialize<T>(File.ReadAllText(path), options) is { } v) return v; }
            catch (Exception e) when (e is JsonException or IOException) { Log.Warn($"Save {name} is damaged: {e.Message}"); }
        return new();
    }
    public static bool Exists(string name) => File.Exists(File_(name));
    /// <summary>Forget it. Nothing happens when it was never saved.</summary>
    public static void Delete(string name) { foreach (var path in new[] { File_(name), File_(name) + ".old" }) if (File.Exists(path)) File.Delete(path); }
    static readonly JsonSerializerOptions options = new() { WriteIndented = true, IncludeFields = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
}
