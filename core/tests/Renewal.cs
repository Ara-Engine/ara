#if BOOK
using System.IO.Compression;
using Ara.Tool;

/// <summary>A Hub that replaces itself may lose nothing: not the files of others, and not itself when something goes wrong.</summary>
static class RenewalTests
{
    static string Place(out string hub)
    {
        var top = Path.Combine(Path.GetTempPath(), "ara-renewal-" + Guid.NewGuid().ToString("N")); hub = Path.Combine(top, "Hub");
        Write(hub, ("AraHub", "old"), ("engine/a.bin", "old"), ("engine/gone.bin", "old"), ("holiday.jpg", "mine"), ("letters/one.txt", "mine")); return top;
    }
    static void Write(string folder, params (string, string)[] files) { foreach (var (name, text) in files) { var f = Path.Combine(folder, name); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, text); } }
    static MemoryStream Archive(params (string, string)[] files)
    {
        var all = new MemoryStream(); using (var zip = new ZipArchive(all, ZipArchiveMode.Create, true)) foreach (var (name, text) in files) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(text); }
        all.Position = 0; return all;
    }
    static string Read(string hub, string name) => File.ReadAllText(Path.Combine(hub, name));
    static readonly (string, string)[] next = [("Ara Hub/AraHub", "new"), ("Ara Hub/engine/a.bin", "new"), ("Ara Hub/engine/b.bin", "new")];

    [Test] static void ANewHubTakesThePlaceOfTheOldOneAndOfNothingElse()
    {
        var top = Place(out var hub);
        try
        {
            Check.That(!Book.Swap(hub), "nothing waits yet"); Book.Prepare(Archive(next), hub);
            Check.That(Read(hub, "AraHub") == "old", "before the swap everything is as it was"); Check.That(Book.Swap(hub), "one waits");
            Check.That(Read(hub, "AraHub") == "new" && Read(hub, "engine/a.bin") == "new" && Read(hub, "engine/b.bin") == "new", "the new one is there"); Check.That(!File.Exists(Path.Combine(hub, "engine", "gone.bin")), "what it no longer has is gone");
            Check.That(Read(hub, "holiday.jpg") == "mine" && Read(hub, "letters/one.txt") == "mine", "files of others stay"); Check.That(Directory.GetDirectories(top).Length == 1, "and nothing is left beside it"); Check.That(!Book.Swap(hub), "once is enough");
        }
        finally { Directory.Delete(top, true); }
    }
    [Test] static void AHubThatCannotBeReplacedStaysWhole()
    {
        var top = Place(out var hub);
        try
        {
            Book.Prepare(Archive(next), hub); Write(top, ("Hub.old", "in the way")); bool told = false; try { Book.Swap(hub); } catch (Stop) { told = true; }
            Check.That(told && Read(hub, "AraHub") == "old" && Read(hub, "engine/a.bin") == "old" && Read(hub, "engine/gone.bin") == "old", "it is the old one, complete");
            File.Delete(Path.Combine(top, "Hub.old")); Check.That(Book.Swap(hub) && Read(hub, "AraHub") == "new", "and the next start tries again");
        }
        finally { Directory.Delete(top, true); }
    }
    [Test] static void AnArchiveCannotWriteOutsideItsFolder()
    {
        var top = Place(out var hub);
        try { bool told = false; try { Book.Prepare(Archive(("Ara Hub/AraHub", "new"), ("../evil.txt", "x")), hub); } catch (Stop) { told = true; } Check.That(told && !File.Exists(Path.Combine(top, "evil.txt")) && !Book.Swap(hub), "it is refused"); }
        finally { Directory.Delete(top, true); }
    }
}
#endif
