// Writes core/API.md: every public type of the engine with its members and the first sentence about each. Run: dotnet run --project core/tools/api
// Begins with an index of all names, so one can see what there is before searching.
using System.Reflection;
using System.Text;
using System.Xml.Linq;
var here = Path.GetDirectoryName(typeof(App).Assembly.Location)!;
var docs = XDocument.Load(Path.Combine(here, "Ara.xml")).Descendants("member").ToDictionary(m => (string)m.Attribute("name")!, m => string.Join(" ", ((m.Element("summary") is { } s ? string.Concat(s.Nodes().Select(n => n is XElement e ? ((string?)e.Attribute("cref") ?? e.Value).Split('.', ':')[^1] : n.ToString())) : "")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&"));
var short_ = new Dictionary<Type, string> { [typeof(float)] = "float", [typeof(int)] = "int", [typeof(bool)] = "bool", [typeof(string)] = "string", [typeof(void)] = "void", [typeof(object)] = "object", [typeof(double)] = "double", [typeof(uint)] = "uint", [typeof(long)] = "long", [typeof(ulong)] = "ulong", [typeof(byte)] = "byte", [typeof(short)] = "short" };
string Name(Type t)
{
    if (t.IsByRef) return Name(t.GetElementType()!);
    if (Nullable.GetUnderlyingType(t) is { } u) return Name(u) + "?";
    if (short_.TryGetValue(t, out var s)) return s;
    if (t.IsArray) return Name(t.GetElementType()!) + "[]";
    if (t.IsGenericType && t.FullName?.StartsWith("System.ValueTuple") == true) return "(" + string.Join(", ", t.GetGenericArguments().Select(Name)) + ")";
    var n = t.Name.Split('`')[0]; if (t.IsNested && !t.IsGenericParameter) n = Name(t.DeclaringType!) + "." + n;
    return t.IsGenericType ? n + "<" + string.Join(", ", t.GetGenericArguments().Select(Name)) + ">" : n;
}
string Value(object? v, Type t) => v switch { null => t.IsValueType && Nullable.GetUnderlyingType(t) == null ? "default" : "null", bool b => b ? "true" : "false", string s => $"\"{s}\"", Enum e => $"{e}", float f => f.ToString("0.####"), _ => v.ToString()! };
string Args(MethodBase m) => string.Join(", ", m.GetParameters().Where(p => !p.IsDefined(typeof(System.Runtime.CompilerServices.CallerFilePathAttribute)) && !p.IsDefined(typeof(System.Runtime.CompilerServices.CallerLineNumberAttribute))).Select(p => (p.ParameterType.IsByRef ? p.IsOut ? "out " : p.IsIn ? "in " : "ref " : "") + (p.IsDefined(typeof(ParamArrayAttribute)) ? "params " : "") + Name(p.ParameterType) + " " + p.Name + (p.HasDefaultValue ? " = " + Value(p.DefaultValue, p.ParameterType) : "")));
string Key(Type t) => t.IsGenericParameter ? (t.DeclaringMethod != null ? "``" : "`") + t.GenericParameterPosition : t.IsByRef ? Key(t.GetElementType()!) + "@" : t.IsArray ? Key(t.GetElementType()!) + "[]" : t.IsGenericType ? t.FullName is null && t.GetGenericTypeDefinition().FullName is null ? t.Name : (t.GetGenericTypeDefinition().FullName!.Split('`')[0]).Replace('+', '.') + "{" + string.Join(",", t.GetGenericArguments().Select(Key)) + "}" : t.FullName!.Replace('+', '.');
string Doc(string key) => docs.GetValueOrDefault(key, "");
string MethodKey(MethodBase m) => "M:" + Key(m.DeclaringType!) + "." + (m.IsConstructor ? "#ctor" : m.Name) + (m.IsGenericMethod ? "``" + m.GetGenericArguments().Length : "") + (m.GetParameters().Length > 0 ? "(" + string.Join(",", m.GetParameters().Select(p => Key(p.ParameterType))) + ")" : "");
var text = new StringBuilder("# API\n\nGenerated from the code by `core/tools/api`. Start with [GUIDE.md](GUIDE.md); this is the list to search. Components are marked, because those can sit on a node.\n\n"); int top = text.Length; var index = new StringBuilder();
var types = typeof(App).Assembly.GetExportedTypes().Where(t => t.Namespace == "Ara" && !t.IsNested).ToList();
const BindingFlags own = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
var source = Directory.GetFiles(Path.Combine(App.EngineRoot is "" ? Path.GetFullPath(Path.Combine(here, "../../../../../core/Ara")) : "", ""), "*.cs").ToDictionary(f => Path.GetFileNameWithoutExtension(f), File.ReadAllText);
foreach (var file in new[] { "App", "World", "Node", "Views", "Swarm", "MeshBuilder", "Assets", "Arms", "Surfaces", "Scan", "Weather", "Storm", "Screens", "Input", "Physics", "Rigs", "Hands", "Lake", "Movers", "Ragdoll", "Combat", "Vehicle", "Driving", "Nav", "Terrain", "Flora", "Scatter", "Spline", "Fx", "Particles", "Destruction", "Dents", "Audio", "Foley", "Ui", "Menu", "Hud", "Sketch", "Wire", "Net", "Maths", "Serial" })
{
    var here_ = types.Where(t => source.TryGetValue(file, out var code) && System.Text.RegularExpressions.Regex.IsMatch(code, $@"\b(class|struct|enum|interface|record|record struct|delegate \w+) {t.Name.Split('`')[0]}\b") && !source.Any(o => o.Key != file && string.CompareOrdinal(o.Key, file) != 0 && System.Text.RegularExpressions.Regex.IsMatch(o.Value, $@"public [\w ]*(class|struct|enum|interface|record|record struct) {t.Name.Split('`')[0]}\b") && !System.Text.RegularExpressions.Regex.IsMatch(code, $@"public [\w ]*(class|struct|enum|interface|record|record struct) {t.Name.Split('`')[0]}\b"))).ToList();
    if (here_.Count == 0) continue;
    index.Append($"- {file}: {string.Join(" ", here_.Select(Name))}\n"); text.Append($"\n## {file}\n"); foreach (var t in here_) types.Remove(t);
    foreach (var t in here_) Write(t);
}
if (types.Count > 0) { index.Append($"- More: {string.Join(" ", types.Select(Name))}\n"); text.Append("\n## More\n"); foreach (var t in types) Write(t); }
text.Insert(top, index.ToString());
File.WriteAllText(args.Length > 0 ? args[0] : Path.GetFullPath(Path.Combine(here, "../../../../API.md")), text.ToString());
return 0;
void Write(Type t)
{
    var about = Doc("T:" + Key(t));
    if (t.IsEnum) { text.Append($"\n**enum {Name(t)}** `{string.Join(" ", Enum.GetNames(t))}`{(about != "" ? " " + about : "")}\n"); return; }
    if (typeof(Delegate).IsAssignableFrom(t)) { text.Append($"\n**delegate {Name(t)}** `({Args(t.GetMethod("Invoke")!)})` {about}\n"); return; }
    string kind = t.IsInterface ? "interface" : t.IsValueType ? "struct" : t.IsAbstract && t.IsSealed ? "static class" : t.IsSubclassOf(typeof(Component)) && !t.IsAbstract ? "component" : t.IsAbstract ? "abstract class" : "class";
    text.Append($"\n**{kind} {Name(t)}**{(t.BaseType is { } b && b != typeof(object) && b != typeof(ValueType) && kind != "component" ? $" : {Name(b)}" : "")}{(about != "" ? " — " + about : "")}\n");
    void Line(string code, string doc) => text.Append($"- `{code}`{(doc != "" ? " " + doc : "")}\n");
    bool Shown(MethodBase? m) => m != null && (m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly);
    foreach (var c in t.GetConstructors()) if (c.GetParameters().Length > 0) Line($"new {Name(t)}({Args(c)})", Doc(MethodKey(c)));
    var plain = new List<string>();
    foreach (var f in t.GetFields(own).Where(f => (f.IsPublic || f.IsFamily) && !f.IsSpecialName)) { var d = Doc($"F:{Key(t)}.{f.Name}"); var code = $"{(f.IsStatic ? "static " : "")}{Name(f.FieldType)} {f.Name}"; if (d == "") plain.Add(code); else Line(code, d); }
    foreach (var p in t.GetProperties(own).Where(p => Shown(p.GetMethod) && p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract")) { var d = Doc($"P:{Key(t)}.{p.Name}"); var code = $"{(p.GetMethod!.IsStatic ? "static " : "")}{Name(p.PropertyType)} {p.Name}"; if (d == "") plain.Add(code); else Line(code, d); }
    if (plain.Count > 0) Line(string.Join("; ", plain), "");
    foreach (var e in t.GetEvents(own).Where(e => Shown(e.AddMethod))) Line($"event {Name(e.EventHandlerType!)} {e.Name}", Doc($"E:{Key(t)}.{e.Name}"));
    var simple = new List<string>();
    foreach (var m in t.GetMethods(own).Where(m => Shown(m) && !m.IsSpecialName && !m.Name.Contains('<') && m.Name is not ("ToString" or "Equals" or "GetHashCode" or "Deconstruct" or "PrintMembers" or "<Clone>$")))
    {
        if (m.GetBaseDefinition().DeclaringType != t) continue; // an override says nothing new
        var d = Doc(MethodKey(m)); var g = m.IsGenericMethod ? "<" + string.Join(", ", m.GetGenericArguments().Select(a => a.Name)) + ">" : "";
        var code = $"{(m.IsStatic ? "static " : m.IsVirtual && !m.IsFinal ? "virtual " : "")}{Name(m.ReturnType)} {m.Name}{g}({Args(m)})"; if (d == "") simple.Add(code); else Line(code, d);
    }
    foreach (var s in simple) Line(s, "");
    foreach (var n in t.GetNestedTypes()) Write(n);
}
