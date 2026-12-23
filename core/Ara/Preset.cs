using System.Text.Json; using System.Text.Json.Nodes;
namespace Ara;

/// <summary>
/// Values of a component kept in a file of the game, Assets/Presets/Health/Boss.json, for any other of its kind. The menu of a component in the editor keeps and uses them.
/// <code>node.Add&lt;Health&gt;().Use("Boss");</code>
/// </summary>
public static class Preset
{
    static string Folder(Type t) => "Presets/" + t.Name;
    /// <summary>Give a component the values kept under this name. Those that the file does not mention go back to usual; what it points at in the scene stays.</summary>
    public static T Use<T>(this T component, string name) where T : Component
    {
        var type = component.GetType(); var path = Assets.Full($"{Folder(type)}/{name}.json");
        if (!File.Exists(path)) { Log.Error($"There is no preset {name} for {type.Name}. {(Of(type) is { Count: > 0 } all ? "There are: " + string.Join(", ", all) : $"The menu of a {type.Name} in the editor makes one")}"); return component; }
        try
        {
            using var values = JsonDocument.Parse(File.ReadAllText(path)); var plain = Activator.CreateInstance(type)!;
            foreach (var p in Property.Of(type)) if (!p.Points) p.Set(component, p.Get(plain));
            Serial.Fill(component, values.RootElement);
        }
        catch (JsonException e) { Log.Error($"{path}: {e.Message}"); }
        return component;
    }
    /// <summary>The names of the presets for a kind of component.</summary>
    internal static List<string> Of(Type t) { var folder = Assets.Full(Folder(t)); return Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.OrdinalIgnoreCase)] : []; }
    /// <summary>Keep all that differs from usual, except what belongs to this one scene: other nodes, and materials made by code.</summary>
    internal static string Keep(Component c, string name)
    {
        var type = c.GetType(); var values = JsonNode.Parse(Serial.Object(c, new(null, true), 0))!.AsObject();
        foreach (var p in Property.Of(type)) if (p.Points || p.Type == typeof(Material) && values[p.Name] is JsonValue v && v.TryGetValue(out string? s) && s.StartsWith('#')) values.Remove(p.Name);
        name = string.Concat(name.Where(l => !Path.GetInvalidFileNameChars().Contains(l) && l != '.')).Trim(); if (name == "") name = type.Name;
        var path = $"{Folder(type)}/{name}.json"; Directory.CreateDirectory(Path.GetDirectoryName(Assets.Full(path))!); File.WriteAllText(Assets.Full(path), Serial.Pretty(values, 0) + "\n"); return path;
    }
}
