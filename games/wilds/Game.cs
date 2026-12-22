// An open world: a valley with a river, a village, herds and five beacons to light, on foot, on horseback, by boat and through the air.
return App.Run(args, "Wilds", Game.Begin);

/// <summary>What is remembered between starts.</summary>
public sealed class Journey { public Vector3 At; public float Yaw = 20, Hour = 8.6f; public List<string> Lit = [], Seen = []; public bool Met, Done; }

public static class Game
{
    public static Daylight? Sky; public static Journey Now = new();
    /// <summary>The title screen: the camera drifts over the valley until someone presses start.</summary>
    public static bool Title { get; private set; } = true;
    static Node? drift;

    public static void Begin()
    {
        var a = App.Arguments; if (a.Contains("kit")) { Showroom(); return; }
        World.Weather = Weather.Clear; World.Weather.Haze = 1.5f; World.Weather.Wind = new(3.2f, 0, 1.4f);
        bool test = a.Contains("play") || a.Contains("fresh"); Now = test ? new() : Save.Read<Journey>("journey");
        string? Set(string key) => a.FirstOrDefault(x => x.StartsWith(key + "="))?[(key.Length + 1)..];
        if (Set("hour") is { } hour) Now.Hour = float.Parse(hour);
        if (Set("lit") is { } lit) Now.Lit = [.. Names.Take(int.Parse(lit))];
        Sky = World.Day(Now.Hour, 30); Sky.South = 200; Sky.Noon = 47;
        Land.Make(); Village.Make();
        for (int i = 0; i < Land.Hills.Count; ++i) { int k = i; World.Spawn<Beacon>(Land.Hills[i], b => b.Name = Names[k]); }
        World.Spawn<Hud>(); World.Spawn<Fireflies>();
        if (Now.At == default) { var p = Land.Village + Maths.Around(196) * 27; Now.At = Land.Ground.On(p.X, p.Z, .1f); Now.Yaw = 16; }
        if (Set("at") is { } at) { var p = at.Split(',').Select(float.Parse).ToArray(); Now.At = Land.Ground.On(p[0], p[1], p.Length > 3 ? p[3] : .1f); if (p.Length > 2) Now.Yaw = p[2]; }
        if (a.Contains("pier")) { Now.At = Land.Pier + new Vector3(0, 1.4f, -15); Now.Yaw = 180; }
        if (Set("hill") is { } hill) { var h = Land.Hills[int.Parse(hill)]; Now.At = Land.Ground.On(h.X - 1.5f, h.Z - 4.5f, .1f); Now.Yaw = 15; }
        if (test) Play(); else { drift = World.Camera(Over(0), default, 55).Node; drift.Add<Drift>(); World.Tween(1, _ => { }); Journey.Intensity = .4f; Journey.Play("journey", 6); }
    }
    public static readonly string[] Names = ["Watch Hill", "Holm", "Ravenwood", "Fallstone", "The White Crown"];
    static Vector3 Over(float t) { float a = 200 + t * 1.2f; var p = Land.Village + Maths.Around(a) * 210; return p.WithY(MathF.Max(Land.Ground.Height(p.X, p.Z) + 25, 78)); }
    /// <summary>Slowly around the village, looking up the valley.</summary>
    sealed class Drift : Component { public override void Frame() { var p = Over((float)Time.Now); Node.Position = p; Node.LookAt(Land.Village + new Vector3(-40, 34, 260)); } }

    public static void Play()
    {
        Title = false; World.Spawn<Explorer>(Now.At, e => e.Node.Rotation = Maths.Yaw(Now.Yaw)); drift?.Destroy(); drift = null; App.MouseLook = true;
        Journey.Play("journey", 4);
        if (!Now.Met) { if (!Now.Seen.Contains("Hallvik")) Now.Seen.Add("Hallvik"); World.After(3, () => Hud.Banner("Hallvik", "Talk to old Runa by the fire")); }
    }
    /// <summary>Forget everything and set out again.</summary>
    public static void Fresh() { Save.Delete("journey"); World.After(.05f, () => { World.Clear(); ending = false; Begin(); Play(); }); }
    /// <summary>A harp for the walker. Strings join on horseback and under sail, and the horns come in with the wing.</summary>
    public static readonly Song Journey = new(100) { Gain = .9f, ["journey"] = ["quest_pads", "quest_harp", "quest_strings", "quest_brass"] };
    public static void Remember()
    {
        if (Explorer.Me is not { } me || Sky == null || App.Headless) return;
        if (me.Now == Explorer.Way.Foot) { Now.At = me.Position + Vector3.UnitY * .1f; Now.Yaw = me.View.Heading; }
        Now.Hour = Sky.Hour; Save.Write("journey", Now);
    }

    // ---- the story
    public static string Elder()
    {
        if (Now.Done) return "Sit down a while. You have earned a place at this fire, any night you like.";
        if (!Now.Met)
        {
            Now.Met = true; World.After(7, () => { Hud.Say("Old Runa", "Watch Hill is the nearest, right above us. Take the horse, take the boat, jump off the rocks with that wing of yours. But light them.", 9); World.After(9, () => Hud.Banner("Light the five beacons", "Your map is on " + (Input.UsingPad ? "Back" : "M"))); });
            return "So you are the one with the wing. Look up there: five beacons, and not one burns. The boats can't find us in the dark any more.";
        }
        int left = Names.Length - Now.Lit.Count; return left == 0 ? "All five. I can see my hands by them." : left == Names.Length ? "Watch Hill first. Follow the path behind the red house." : $"{Now.Lit.Count} of them burn. I count them every night. {(left == 1 ? "One is" : left + " are")} still dark.";
    }
    public static void Kindled(Beacon b)
    {
        Journey.Sting("success", Cue.Bar, .7f); Now.Lit.Add(b.Name); Remember(); int left = Names.Length - Now.Lit.Count;
        World.After(1.6f, () => Hud.Banner(b.Name + " burns", left > 0 ? $"{Now.Lit.Count} of {Names.Length} beacons" : "All five burn. Go home to Hallvik"));
        if (left > 0 && Now.Lit.Count == 1) World.After(8, () => Hud.Say("", "Hot air rises above a burning beacon. A wing could use that.", 7));
    }
    static bool ending;
    /// <summary>Coming home with all five lit: night falls, and everybody lets a lantern go.</summary>
    public static void Watch()
    {
        if (ending || Now.Done || Now.Lit.Count < Names.Length || Explorer.Me is not { } me || Sky == null || Vector3.Distance(me.Position, Land.Village) > 45) return;
        ending = true; float from = Sky.Hour, to = from < 20.4f && from > 3 ? 20.4f : from; Sky.Minutes = 0; World.Tween(14, k => Sky.Hour = Maths.Lerp(from, to, k), Ease.InOut);
        Hud.Say("Old Runa", "There you are. Look up, all of you, look up.", 6);
        World.After(11, () => { World.Spawn<Lanterns>(); foreach (var p in Village.People) p.Cheer(); Sound.Load("engine/sounds/success.ogg")?.Play(.7f, 1, Bus.Music); });
        World.After(17, () => Hud.Banner("The five fires", "burn again")); World.After(70, () => { Sky.Minutes = 30; Now.Done = true; Remember(); });
    }

    static void Showroom()
    {
        World.Sun(200, 38); World.Ground(200, Surfaces.Ground(Scan.Grass));
        Kit.Cabin(new(-6, 0, 6), 180, 1, 7.4f, 5.6f, Kit.Red, true); Kit.Cabin(new(4, 0, 9), 160, 2, 6.4f, 5, Kit.Tar, false);
        Kit.Beacon(new(10.5f, 0, 5)); World.Show(Kit.Hull.Value, null, new(2.5f, .5f, 1.5f), Maths.Yaw(120)); World.Show(Kit.Wing.Value, null, new(-1.5f, 1.8f, 0), Maths.Yaw(200));
        World.Show(Kit.Barrel.Value, null, new(-3, 0, 2.2f)); World.Show(Kit.Logs.Value, null, new(-4.6f, 0, 2.2f)); World.Show(Kit.Bench.Value, null, new(-6.6f, 0, 1.9f)); World.Show(Kit.Lantern.Value, null, new(-2.6f, 1.4f, .2f));
        World.Show(Kit.Fence([new(-9, 0, 1), new(-11, 0, 1.4f), new(-13, 0, 1.2f)])); for (int i = 0; i < 4; ++i) World.Show(Kit.Gull(i), null, new(6 + i * 1.4f, 4.6f, 3), Maths.Yaw(30));
        Kit.Bridge(new(14, 0, 14), new(-2, 0, 24));
        World.Camera(new(1, 2.7f, -9), new(0, 1.7f, 4), 60);
    }
}

/// <summary>Glow-worms over the grass on calm nights.</summary>
public sealed class Fireflies : Component
{
    Particles sparks = null!;
    public override void Start()
    {
        Node.LocalScale = new(16, 1.1f, 16);
        sparks = Node.Add<Particles>(p => { p.Material = new() { Map = Fx.Dot, Blend = Blend.Add, Glow = new(.75f, 1, .3f), GlowPower = 16 }; p.Volume = true; p.Max = 200; p.Rate = 0; p.Life = 5; p.Size = .022f; p.Random = .5f; p.Spread = .35f; p.Turn = 0; p.FadeIn = .3f; p.FadeOut = .7f; });
    }
    public override void Tick()
    {
        if (Explorer.Me is not { } me || Time.Tick % 20 != 0) return; var at = me.Position + me.Node.Forward * 6; Node.Position = Land.Ground.On(at.X, at.Z, 1);
        float want = Land.Ground.Stuff(at.X, at.Z) == Stuff.Grass && at.Y < 140 ? (1 - Maths.Smooth(.1f, .5f, Game.Sky?.Day ?? 1)) * 22 : 0; if (MathF.Abs(sparks.Rate - want) > 1) sparks.Rate = want;
    }
}
