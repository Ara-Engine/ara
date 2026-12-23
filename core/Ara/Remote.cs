using System.Reflection;
using System.Text;
using System.Text.Json;
namespace Ara;

/// <summary>
/// The option --remote: a game without a window that waits for orders. An order is a JSON object on one line of its input, the answer is a line that begins with "@ ".
/// Everything else it prints is the game's log. "ara mcp" plays games this way, step by step.
/// </summary>
static class Remote
{
    public static int Run()
    {
        App.Forward(); Answer(new { ready = true, title = App.Title, now = Math.Round(Time.Now, 2) });
        while (!App.Ending && Console.In.ReadLine() is { } line)
        {
            if (line.Trim() == "") continue;
            try
            {
                using var j = JsonDocument.Parse(line); var o = j.RootElement;
                string? Text(string key) => o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                float Number(string key, float usual) => o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : usual;
                switch (Text("do"))
                {
                    case "step":
                        Lens.Set(null, null);
                        if (Text("input") is { } input) { Recording.Stop(); Scripted.Load(input); } // from here on somebody else plays
                        if (Text("look") is { } thing) Lens.Set(null, thing);
                        double from = App.Script; float seconds = Number("seconds", 1); int count = Math.Clamp((int)Number("pictures", 1), 1, 24); var several = count > 1 ? new Contacts(count) : null;
                        for (int k = 1; k <= count; ++k) { App.Until(from + seconds * k / count); several?.Add(); }
                        if (Lens.Problem is { } gone) throw new ArgumentException(gone);
                        if (Text("file") is { } after) { if (several != null) several.Save(after); else App.Save(after); }
                        Answer(new { now = Math.Round(Time.Now, 2), ended = App.Ending });
                        break;
                    case "look":
                        Lens.Set(Text("eye"), Text("look"));
                        for (int i = 0; i < 24; ++i) { World.Hold(Time.Step); Lens.Again(); }
                        if (Lens.Problem is { } lost) throw new ArgumentException(lost);
                        Answer(new { saved = App.Save(Text("file")!) });
                        break;
                    case "nodes": Answer(new { text = Tree(Text("under"), (int)Number("depth", 3), Text("find")) }); break;
                    case "node": Answer(new { text = Inside(Text("node") ?? "") }); break;
                    case "change": Answer(new { text = Change(Text("node") ?? "", o) }); break;
                    case "call": var call = Text("name") ?? ""; if (System.Text.RegularExpressions.Regex.IsMatch(call, @"^\w+(\.\w+)+(\(.*\))?$")) { App.Do(call); Answer(new { text = "Done" }); } else Answer(new { text = Terminal.Run(call) }); break;
                    default: throw new ArgumentException("do is step, look, nodes, node, change or call");
                }
            }
            catch (Exception e) when (e is ArgumentException or FormatException or InvalidOperationException or KeyNotFoundException or JsonException or TargetInvocationException) { Answer(new { error = (e.InnerException ?? e).Message }); }
        }
        return 0;
    }
    static void Answer(object o) { Console.Out.WriteLine("@ " + JsonSerializer.Serialize(o)); Console.Out.Flush(); }

    /// <summary>A node by its name, a path, #number, or the name of a component it has.</summary>
    internal static Node? Named(string name) => name.StartsWith('#') && int.TryParse(name[1..], out var id) ? World.ById(id) : World.Find(name) ?? World.Everything().FirstOrDefault(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? World.Everything().FirstOrDefault(n => n.Components.Any(c => c.GetType().Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
    static Node Find(string name) => Named(name)
        ?? throw new ArgumentException($"There is no node {name}. Names and #numbers are in the list of nodes");
    static string Tree(string? under, int depth, string? find)
    {
        var b = new StringBuilder(); int left = 400;
        void One(Node n, int level)
        {
            if (--left < 0) return;
            var p = n.Position;
            b.Append(' ', level * 2).Append($"{n.Name} #{n.Id}  {p.X:0.##}, {p.Y:0.##}, {p.Z:0.##}");
            if (n.Components.Count > 0) b.Append("  ").Append(string.Join(' ', n.Components.Select(c => c.GetType().Name)));
            if (n.Tags.Count > 0) b.Append("  tagged ").Append(string.Join(' ', n.Tags));
            if (!n.Active) b.Append("  inactive");
            if (n.Children.Count > 0 && find == null && level + 1 >= depth) b.Append($"  +{n.Children.Count}");
            b.Append('\n');
            if (find == null && level + 1 < depth) foreach (var c in n.Children) One(c, level + 1);
        }
        if (find != null) foreach (var n in World.Everything().Where(n => n.Name.Contains(find, StringComparison.OrdinalIgnoreCase) || n.Tags.Contains(find) || n.Components.Any(c => c.GetType().Name.Equals(find, StringComparison.OrdinalIgnoreCase)))) One(n, 0);
        else foreach (var n in under != null ? [Find(under)] : World.Roots) One(n, 0);
        if (left < 0) b.Append($"and {-left} more. Ask for one node, or find a name, a tag or a component\n");
        return b.Length > 0 ? b.ToString() : "Nothing";
    }

    static object? Target(string name) => name.ToLowerInvariant() switch { "weather" => World.Weather, "picture" => World.Picture, _ => null };
    static string Show(object? v) { try { return Serial.Value(v, new(), 9) ?? "made by code"; } catch (Exception) { return "?"; } }
    static string Values(object o)
    {
        var known = Property.Of(o.GetType()); var b = new StringBuilder();
        foreach (var p in known) b.Append($"  {p.Name}: {(p.Type == typeof(Node) || typeof(Component).IsAssignableFrom(p.Type) ? (p.Get(o) is { } n ? $"{(n as Node ?? ((Component)n).Node)?.Name} #{(n as Node ?? ((Component)n).Node)?.Id}" : "null") : Show(p.Get(o)))}\n");
        // What the code only lets others read says most about how the game stands.
        foreach (var p in o.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.DeclaringType != typeof(Component) && !known.Any(k => k.Name == p.Name)))
            if (p.PropertyType.IsPrimitive || p.PropertyType.IsEnum || p.PropertyType == typeof(string) || p.PropertyType == typeof(Vector2) || p.PropertyType == typeof(Vector3)) try { b.Append($"  {p.Name}: {Show(p.GetValue(o))}  (read only)\n"); } catch (TargetInvocationException) { }
        return b.ToString();
    }
    static string Inside(string name)
    {
        if (Target(name) is { } settings) return $"{name}\n{Values(settings)}";
        var n = Find(name); var b = new StringBuilder($"{n.Name} #{n.Id}\n  Position: {Show(n.Position)}\n  Angles: {Show(n.Angles)}\n  LocalScale: {Show(n.LocalScale)}\n  Active: {n.Active}\n");
        foreach (var c in n.Components) b.Append(c.GetType().Name).Append('\n').Append(Values(c));
        return b.ToString();
    }
    /// <summary>values: {"Health.Max": 200, "Position": [0, 5, 0]}, add and remove: names of components, destroy: true</summary>
    static string Change(string name, JsonElement o)
    {
        var settings = Target(name); var n = settings == null ? o.TryGetProperty("new", out var made) && made.ValueKind == JsonValueKind.True ? World.Spawn(name) : Find(name) : null;
        if (n != null && o.TryGetProperty("destroy", out var gone) && gone.ValueKind == JsonValueKind.True) { n.Destroy(); World.ApplyTouched(); return $"{n.Name} is gone"; }
        IEnumerable<string> List(string key) => o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(e => e.GetString()!) : [];
        foreach (var type in List("add")) n!.Add((Component)Activator.CreateInstance(Serial.Components.TryGetValue(type, out var t) ? t : throw new ArgumentException($"There is no component {type}"))!);
        foreach (var type in List("remove")) (n!.Components.FirstOrDefault(c => c.GetType().Name == type) ?? throw new ArgumentException($"{n.Name} has no {type}")).Remove();
        if (o.TryGetProperty("values", out var values)) foreach (var v in values.EnumerateObject())
        {
            object on = settings!; var field = v.Name; var dot = field.IndexOf('.');
            if (n != null)
            {
                if (dot < 0)
                {
                    Vector3 V() => (Vector3)Serial.Read(v.Value, typeof(Vector3), new())!;
                    switch (field) { case "Position": n.Teleport(V()); break; case "Angles": n.Angles = V(); break; case "LocalScale": n.LocalScale = V(); break; case "Active": n.Active = v.Value.GetBoolean(); break; case "Name": n.Name = v.Value.GetString()!; break; default: throw new ArgumentException($"{field}: write Component.Field, or Position, Angles, LocalScale, Active, Name"); }
                    continue;
                }
                on = n.Components.FirstOrDefault(c => c.GetType().Name.Equals(field[..dot], StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"{n.Name} has no {field[..dot]}");
            }
            field = field[(dot + 1)..];
            var p = Property.Of(on.GetType()).FirstOrDefault(p => p.Name.Equals(field, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"{on.GetType().Name} has no {field}. It has: {string.Join(", ", Property.Of(on.GetType()).Select(p => p.Name))}");
            p.Set(on, Serial.Read(v.Value, p.Type, new()));
        }
        World.StartPending(); World.ApplyTouched();
        return Inside(settings != null ? name : "#" + n!.Id);
    }
}
