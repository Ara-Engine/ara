using System.IO.Compression;
/// <summary>What players add to a game.</summary>
static class ModTests
{
    [Test] static void AModsFilesComeFirstAndNewOnesAreFound()
    {
        var place = Path.Combine(Path.GetTempPath(), $"ara-mod-{Environment.ProcessId}"); var folder = Path.Combine(place, "Red", "inner"); Directory.CreateDirectory(Path.Combine(folder, "levels"));
        try
        {
            File.WriteAllText(Path.Combine(folder, "mod.json"), """{ "title": "Red things", "by": "Ada" }"""); File.WriteAllText(Path.Combine(folder, "levels", "extra.scene"), "{}"); File.WriteAllText(Path.Combine(folder, "tall.scene"), "mine");
            var zip = Path.Combine(place, "Zipped.zip"); ZipFile.CreateFromDirectory(Path.Combine(place, "Red"), zip); var own = Assets.Files("", "*.txt");
            foreach (var mod in new[] { Path.Combine(place, "Red"), zip })
            {
                Mods.Fresh(); Mods.Open(false, mod, []); Check.That(Mods.All is [{ Title: "Red things", By: "Ada", On: true }], $"{mod} is introduced by its card");
                Check.That(File.ReadAllText(Assets.Full("tall.scene")) == "mine" && Assets.Exists("levels/extra.scene"), "Its files are used"); Check.That(Assets.Files("levels", "*.scene").Contains("levels/extra.scene"), "and listed"); Check.That(Assets.Files("", "*.txt").SequenceEqual(own), "beside those of the game"); Check.That(!Assets.Exists("mod.json"), "without its card");
            }
        }
        finally { Mods.Fresh(); Directory.Delete(place, true); }
    }
}
