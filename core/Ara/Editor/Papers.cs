using System.Text.Json;
namespace Ara.Editor;

/// <summary>Films and movements that are open in a panel. Every edit can be taken back, and saving the scene saves them too.</summary>
static class Papers
{
    static readonly HashSet<Document> changed = [];
    public static bool Changed(Document d) => changed.Contains(d);
    /// <summary>Change a document. after runs whenever its content was replaced by undo or redo.</summary>
    public static void Edit(Document d, string label, Action change, object? key = null, Action? after = null)
    {
        var before = Serial.Text(d); change(); var now = Serial.Text(d); if (now == before) return; changed.Add(d);
        void Put(string text) { Fill(d, text); changed.Add(d); after?.Invoke(); }
        History.Add(label, () => Put(before), () => Put(now), key == null ? null : (d, key));
    }
    static void Fill(Document d, string text)
    {
        var plain = Activator.CreateInstance(d.GetType())!; foreach (var p in Property.Of(d.GetType())) p.Set(d, p.Get(plain));
        using var json = JsonDocument.Parse(text); Serial.Fill(d, json.RootElement);
    }
    public static void Save(Document d, string end, Action? done = null)
    {
        void Write(string path) { d.Save(path); changed.Remove(d); Files.Refresh(); Skin.Say("Saved " + path); done?.Invoke(); }
        if (d.Source != null) Write(d.Source); else Skin.AskText("Save as", end == ".film" ? "intro" : "hero", "Save", name => { if (name != "") Write(Path.ChangeExtension(name, end)); });
    }
    /// <summary>Everything that has a file.</summary>
    public static void SaveAll() { foreach (var d in changed.Where(d => d.Source != null).ToArray()) { d.Save(); changed.Remove(d); } }
}
