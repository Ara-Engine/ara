/// <summary>The battle from first contact to the end: who comes when, what is said about it, and who has won.</summary>
sealed class Mission : Component
{
    enum Stage { Quiet, First, Second, Flagship, Won, Lost }
    static Mission? now; public static Vector3 Home => Carrier.Now?.Position ?? default;
    public static bool Over => now?.stage is Stage.Won or Stage.Lost;
    public static bool Won => now?.stage == Stage.Won; public static string Goal => now?.goal ?? ""; public static int Kills => now?.kills ?? 0; public static int Reserve => now?.reserve ?? 0; public static double Took => now is { } m ? m.ended - m.began : 0; public static string Verdict => now?.verdict ?? "";
    public static readonly List<(string who, string what, double at)> Radio = []; public static readonly List<(string text, Color color, double at)> Feed = [];
    public bool Demo { get; set; }
    /// <summary>Begin with a later wave, 1 to 3.</summary>
    public int From { get; set; } = 1;
    Stage stage; string goal = "", verdict = ""; int kills, reserve = 3, sent; double began, ended, relief; Voice? calm, loud; float heat; PauseMenu menu = null!;
    static readonly string[] wing = ["Moth", "Sable", "Juno", "Reeve"];

    public override void Start()
    {
        now = this; began = Time.Now; Radio.Clear(); Feed.Clear(); menu = Node.Add<PauseMenu>(m => m.Title = "Void"); calm = Sound.Load("engine/sounds/music_tense.ogg")?.Play(.3f, 1, Bus.Music, true); loud = Sound.Load("engine/sounds/music_action.ogg")?.Play(0, 1, Bus.Music, true);
        for (int i = 0; i < wing.Length; ++i) { int k = i; Join(wing[k], new((k % 2 == 0 ? 1 : -1) * (26 + k / 2 * 24), 0, -22 - k / 2 * 20)); } Launch(); World.After(2, () => Say("Halcyon", "Raiders crossing the belt. All wings, keep them off the carrier."), Node);
        goal = "Meet the raiders"; World.After(From > 1 ? 1 : 7, () => { if (From <= 1) First(); else if (From == 2) Second(); else Flagship(); }, Node);
    }
    public override void Stop() { if (now == this) now = null; }
    void Launch()
    {
        if (Carrier.Now is not { } c) return; var at = c.Node.ToWorld(new(52, 0, 150)); var n = World.Spawn("Player", at, c.Node.Rotation); var craft = n.Add<Craft>(k => { k.Team = 1; k.Name = "You"; }); World.Ready(craft); craft.Body.Velocity = n.Forward * (Time.Now - began < 1 ? 45 : 95); World.Ready(n.Add<Ace>(a => { a.Demo = Demo; a.Watch = Time.Now - began < 1 ? 2.6f : 0; }));
        craft.Lost += _ => { if (Over) return; if (reserve-- <= 0) { World.After(2, () => End(false, "No ships left"), Node); return; } Say("Halcyon", reserve > 0 ? "We have you. Another ship is on the rail." : "That is the last ship. Make it count."); World.After(3.6f, () => { if (!Over) Launch(); }, Node); }; foreach (var p in World.All<Pilot>()) if (p.Get<Craft>() is { Team: 1 } && p.Get<Ace>() == null) p.Leader = craft;
        Sound.Play("engine/sounds/whoosh", 1, .6f);
    }
    void Join(string name, Vector3 slot) { var c = Carrier.Now!; var n = World.Spawn(name, c.Node.ToWorld(new Vector3(52, 74, 130) + slot), c.Node.Rotation); var craft = n.Add<Craft>(k => { k.Team = 1; k.Name = name; }); World.Ready(craft); craft.Body.Velocity = n.Forward * 60; n.Add<Pilot>(p => { p.Skill = .45f; p.Slot = slot; p.Strike = slot.X > 0; }); }
    // Raiders come from far away, out of the direction of the belt
    static void Send(Model model, int count, float yaw, float far = 2700)
    {
        var way = Maths.Around(yaw); var middle = Home + way * far + new Vector3(0, Rng.Game.Range(-260f, 420f), 0);
        for (int i = 0; i < count; ++i) { var n = World.Spawn(model.ToString(), middle + Rng.Game.InSphere * (60 + count * 26), Maths.Look(Home - middle)); var c = n.Add<Craft>(k => { k.Team = 2; k.Name = model == Model.Maul ? "Maul" : "Viper"; k.Model = model; }); n.Add<Pilot>(p => p.Skill = Rng.Game.Range(.15f, .5f)); World.Ready(c); c.Body.Velocity = n.Forward * 130; Fx.Flash(n.Position, Yard.Red, 40000, 300, .05f, .5f); }
        now!.sent += count;
    }
    static int Foes => Craft.All.Count(c => c.Team == 2);
    void First() { if (Over) return; stage = Stage.First; goal = "Shoot down the Vipers"; Send(Model.Viper, 4, 20); Send(Model.Viper, 3, -35, 3300); Say("Sable", "Seven contacts. Vipers."); }
    void Second() { if (Over) return; stage = Stage.Second; goal = "Stop the Mauls before they reach the Halcyon"; Send(Model.Viper, 5, 60); Send(Model.Maul, 3, 10, 3600); Say("Halcyon", "Heavy ships behind them. Mauls, with torpedoes. Take them first."); World.After(26, () => { if (stage == Stage.Second) { Send(Model.Maul, 2, -60, 3600); Say("Juno", "Two more Mauls on the left."); } }, Node); }
    void Flagship()
    {
        if (Over) return; stage = Stage.Flagship; goal = "Shoot out the four shield generators"; relief = Time.Now + 34; var at = Home + new Vector3(-700, 170, 2500); World.Spawn("Scourge", at - (Home - at).Unit() * 960, Maths.Look(Home - at)).Add<Dreadnought>(); Send(Model.Viper, 4, -20, 2300); World.After(2.4f, () => Say("Halcyon", "That is the Scourge. Its main gun can reach us from there."), Node); World.After(8, () => Say("Moth", "The shield hangs on four generators. Red domes, two on its sides, two at its stern."), Node);
    }
    public static void Torpedoes() { if (now is { } m && Time.Now - m.warnedAt > 12) { m.warnedAt = Time.Now; Say("Halcyon", "Torpedoes in the water. Shoot them down if you can."); } } double warnedAt = -99;
    public static void Struck() { if (now is { } m && Carrier.Now is { } c) Say("Halcyon", c.Life.Share > .6f ? "We are hit. Hull holds." : c.Life.Share > .3f ? "Another one like that and we lose the engines." : "We cannot take more of this!"); }
    public static void Generator(int left) { if (now is not { } m) return; Say(left == 0 ? "Halcyon" : "Reeve", left switch { 3 => "One generator gone. The big gun loads slower.", 2 => "Two left.", 1 => "One more and it stands naked.", _ => "The shield is down! The reactor on its back, everyone!" }); if (left == 0) m.goal = "Destroy the reactor"; }
    public static void Broken() { if (now is not { } m) return; m.goal = "Get clear"; Say("Halcyon", "It is coming apart. Get away from it!"); }
    public static void Down(Craft c, Damage by)
    {
        if (now is not { } m) return; bool mine = by.From?.Get<Ace>() != null; if (c.Team == 2 && mine) { ++m.kills; Hud.Hit(true); Sound.Play("engine/sounds/success", .25f, 1.5f); }
        Feed.Add(($"{(by.From?.Get<Craft>() is { } who ? who.Name : by.From != null ? "Turret" : "Collision")}  ›  {c.Name}", c.Team == 2 ? Yard.Blue : Yard.Red, Time.Now)); if (Feed.Count > 5) Feed.RemoveAt(0); if (c.Team == 1 && c.Get<Ace>() == null) { Say(c.Name, Rng.Game.Pick(["I am hit, going down.", "No engines. Sorry.", "Too many of them."])); string name = c.Name; var slot = c.Get<Pilot>()!.Slot; World.After(20, () => { if (!Over && Carrier.Now != null) { m.Join(name, slot); foreach (var p in World.All<Pilot>()) if (p.Slot == slot && Ace.Now is { } a) p.Leader = a.Me; } }, m.Node); }
    }
    public static void Say(string who, string what) { Radio.Add((who, what, Time.Now)); if (Radio.Count > 3) Radio.RemoveAt(0); Sound.Play("engine/sounds/tick", .5f, .8f); }
    public static void End(bool won, string why)
    {
        if (now is not { } m || Over) return; m.stage = won ? Stage.Won : Stage.Lost; m.verdict = why; m.ended = Time.Now; m.menu.Allowed = false; Sound.Play(won ? "engine/sounds/success" : "engine/sounds/fail", .7f); World.After(1.6f, () => { App.MouseLook = false; Ui.Navigation = true; Ui.Focus("Again"); });
        if (won) foreach (var c in Craft.All.Where(c => c.Team == 2).ToArray()) World.After(Rng.Game.Range(.4f, 5f), () => { if (c.Alive) c.Get<Pilot>()!.Enabled = false; });
    }
    public override void Tick()
    {
        if (stage == Stage.First && Foes <= 1 && Time.Now - began > 12) Second(); else if (stage == Stage.Second && Foes <= 1 && sent >= 15) { stage = Stage.Quiet; goal = "Regroup at the carrier"; Say("Halcyon", "Sky is clear. Come in for missiles while you can."); World.After(11, Flagship, Node); }
        if (stage == Stage.Flagship && Dreadnought.Now is { Dying: false } && Time.Now > relief && Foes < 6) { relief = Time.Now + 30; Send(Model.Viper, 3, Rng.Game.Range(-50f, 50f), 2600); }
        bool fight = !Over && Craft.All.Any(c => c.Team == 2 && Vector3.Distance(c.Position, Ara.Camera.Main?.Position ?? default) < 1500); heat = Maths.Damp(heat, fight ? 1 : 0, fight ? 1 : .25f, Time.Step); if (calm != null) calm.Gain = .3f * (1 - heat); if (loud != null) loud.Gain = .4f * heat;
    }
    public override void Draw() => Display.Draw(PauseMenu.Showing);
}
