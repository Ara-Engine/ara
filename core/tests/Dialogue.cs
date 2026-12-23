using System.Numerics;
using Ara;

static class DialogueTests
{
    /// <summary>What a game would let its conversations see.</summary>
    public sealed class Tale { public int Coins = 5; public bool Met; public List<string> Lit = ["one", "two"]; public string Weather = "rain"; public Bag Bag = new(); public int Given; public void Give(int n, bool twice = false) => Given += twice ? n * 2 : n; public int Half => Coins / 2; }
    public sealed class Bag { public int Bread = 3; }

    static bool Until(Func<bool> there, float seconds) { for (float t = 0; t < seconds; t += 1 / 60f) { if (there()) return true; App.Simulate(1 / 60f); } return there(); }
    static Dialogue Talk(object? facts, params string[] lines) { Dialogue.Memory.Clear(); var s = new Script("test.txt", lines); Check.That(s.Problems.Count == 0, string.Join("\n", s.Problems)); return Dialogue.Open(s, facts)!; }
    /// <summary>Everything that is said until there is a choice or the end.</summary>
    static string Read(Dialogue d)
    {
        var said = new List<string>();
        for (int i = 0; i < 40 && Dialogue.Now == d && d.Choices.Count == 0; ++i) { if (d.Text != "") said.Add(d.Who == "" ? d.Text : $"{d.Who}: {d.Text}"); while (d.Typing) d.Next(); if (Until(() => Dialogue.Now != d || d.Choices.Count > 0, .05f)) break; d.Next(); }
        return string.Join(" / ", said.Distinct());
    }

    [Test] static void AConversationFollowsItsFile()
    {
        var t = new Tale();
        var d = Talk(t, "Runa = Old Runa, #ffcc66", "", "== start ==", "It is raining.", "Runa (happy): There you are. You have {Coins} coins,", "  {Half} more than nothing.", "* Take them. -> gone", "+ [Coins > 100] I am rich.", "* Tell me more.", "  Runa: No.",
            "  > Met = true", "  > Coins -= 2", "  -> start", "== gone", "[Met and Coins == 3] Runa: You know me, {Weather} or not.", "[else] Runa: Who are you?", "[seen(\"start\")]", "    > Give(4)", "    > Give(1, true)", "    > Bag.Bread += 1", "Runa: Farewell.");
        var first = Read(d); Check.That(first == "It is raining. / Old Runa: There you are. You have 5 coins, 2 more than nothing.", first);
        Check.That(d.Choices.SequenceEqual(["Take them.", "Tell me more."]), string.Join(" / ", d.Choices));
        d.Choose(1); var second = Read(d); Check.That(second.StartsWith("Old Runa: No. / It is raining.") && t.Met && t.Coins == 3 && d.Choices.SequenceEqual(["Take them."]), $"{second}: {string.Join(" / ", d.Choices)}");
        d.Choose(0); var last = Read(d); Check.That(last == "Old Runa: You know me, rain or not. / Old Runa: Farewell." && t.Given == 6 && t.Bag.Bread == 4 && Dialogue.Now == null, $"{last}, given {t.Given}, bread {t.Bag.Bread}");
    }

    [Test] static void WhatWasSaidIsRemembered()
    {
        string[] text = ["[once] Runa: Welcome.", "[not once] Runa: You again.", "[seen(\"cellar\")] Runa: Your feet are wet.", "> visits += 1", "Runa: Visit {visits}.", "* Look down. -> cellar", "+ Leave.", "== cellar", "Water."];
        var d = Talk(null, text); var a = Read(d); d.Choose(0); Read(d); var s = new Script("test.txt", text); d = Dialogue.Open(s, null)!; var b = Read(d);
        Check.That(a == "Runa: Welcome. / Runa: Visit 1.", a); Check.That(b.Contains("Your feet are wet. / Runa: Visit 2.") && !b.Contains("Welcome") && d.Choices.SequenceEqual(["Leave."]), $"{b}: {string.Join(" / ", d.Choices)}"); d.Close();
    }

    [Test] static void MistakesInAFileAreFoundWhenItOpens()
    {
        var s = new Script("wrong.txt", ["Runa: Hello. -> nowhere", "[Coins >] Runa: What?", "> Coinz = 1", "[Haldf > 1] Runa: Half.", "Runa: Fine.", "    [Coins] Runa: Too far in.", "> Gift(3)"]);
        Check.That(s.Problems.Count == 3 && s.Problems[0].Contains("wrong.txt:2") && s.Problems.Any(p => p.Contains("nowhere")) && s.Problems.Any(p => p.Contains("wrong.txt:6")), string.Join("\n", s.Problems));
        Dialogue.Memory.Clear(); var d = Dialogue.Open(new Script("w.txt", ["Runa: Fine."]), new Tale())!; var unknown = s.Unknown(d).ToList(); d.Close();
        Check.That(unknown.Count == 2 && unknown[0].Contains("Haldf") && unknown[1].Contains("Gift"), string.Join("\n", unknown));
    }

    [Test] static void SentencesWithAColonAreNotNames()
    {
        var s = new Script("n.txt", ["There is only one rule here: never look back.", "Old Runa: Hm.", ": Note: this is told.", "محمد: أهلًا بك.", "* Say: yes"]).Parts["start"];
        Check.That(s[0].Who == "" && s[1].Who == "Old Runa" && s[2] is { Who: "", Text: "Note: this is told." } && s[3] is { Who: "محمد", Text: "أهلًا بك." } && s[4].Text == "Say: yes", string.Join(" / ", s.Select(x => $"{x.Who}|{x.Text}")));
    }

    [Test] static void PeopleMoveTheirLipsAndCanBeRead()
    {
        World.Sun(); World.Ground(20, Material.White); World.Camera(new(0, 1.7f, -4), new(0, 1.5f, 0)); var v = World.Model("engine/models/elder.glb", new(0, 0, 0)); v.Node.Add<Animator>().Play("idle"); var runa = v.Node.Add<Speaker>(s => s.Called = "Runa");
        Until(() => false, .3f); var face = v.Get<Face>()!; Check.That(face != null && !runa.Talking, "A speaker with a head has a face"); float most = 0, seconds = runa.Say("Over here! Mind the stones, they are wet."); bool shown = Subtitles.Showing.Any(s => s == "Runa: Over here! Mind the stones, they are wet.");
        for (int i = 0; i < 60; ++i) { Until(() => false, .02f); most = MathF.Max(most, face!.Lips?.X ?? 0); } Check.That(most > .5f && shown && seconds is > 2 and < 5, $"The mouth opened by {most:0.00}, read {shown}, {seconds:0.0} s");
        Until(() => !runa.Talking, 6); Until(() => false, .4f); Check.That((face!.Lips?.X ?? 0) == 0 && !runa.Talking, "The mouth is shut after the last word");
        // The camera comes close, stands free, looks at the face and goes back.
        World.Box(new(-.55f, 1.5f, -1), new(.5f, 3, .2f), Material.White); var d = Dialogue.Open(new Script("c.txt", ["Runa: Come closer, I cannot hear you."]), null)!; Until(() => false, 1.2f); var (at, turn) = Camera.Eye; var head = runa.Head.at;
        Check.That((at - head).Length() is > .8f and < 1.7f && Vector3.Dot(Vector3.Transform(Vector3.UnitZ, turn), Vector3.Normalize(head - at)) > .95f && Physics.Clear(at, head, ignore: null), $"The camera is {(at - head).Length():0.00} m away");
        d.Next(); d.Next(); Until(() => false, 1); Check.That(Dialogue.Now == null && (Camera.Eye.at - new Vector3(0, 1.7f, -4)).Length() < .01f, $"The camera went back to {Camera.Eye.at}");
    }
}
