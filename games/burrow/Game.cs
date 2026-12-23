// First person, under ground: winter will not leave the valley. Dig for five embers and carry them down to the old furnace before the fifth night is over.
return App.Run(args, "Burrow", Game.Begin);

/// <summary>What is remembered between starts.</summary>
public sealed class Journey
{
    public Vector3 At; public float Yaw = 180, Warmth = 90, Soil = 3, Coal = 3, Copper, Iron, Dug; public int Pick, Bitten;
    /// <summary>Hours since the midnight before the first day.</summary>
    public double Hours = 8.2;
    public List<int> Carried = [], Burning = []; public List<Vector3> Lamps = []; public List<string> Learned = [];
    /// <summary>Everything that was dug and filled.</summary>
    public byte[] Ground = [];
    public int Day => (int)((Hours - 6) / 24) + 1;
}

/// <summary>Five days, five embers, one furnace.</summary>
static class Game
{
    public const int Days = 5; const double End = 6 + Days * 24;
    public static Journey Now = new(); public static Daylight Sky = null!; public static Node Furnace = null!;
    /// <summary>The title screen: the camera drifts before the round door.</summary>
    public static bool Title { get; private set; }
    /// <summary>Asleep, fainted, or at the end: hands off.</summary>
    public static bool Busy { get; private set; }
    /// <summary>Somebody looks from outside, so there are no hands before the eyes.</summary>
    public static bool Watched { get; private set; }
    public static bool Won { get; private set; } public static bool Lost { get; private set; } static Node? drift; static bool night;

    public static void Begin()
    {
        var a = App.Arguments; string? Set(string key) => a.FirstOrDefault(x => x.StartsWith(key + "="))?[(key.Length + 1)..]; bool play = a.Contains("play") || fresh != null; Now = fresh ?? (a.Contains("play") ? new() : Save.Read<Journey>("burrow")); fresh = null;
        Title = !play; Busy = Won = Lost = Watched = night = false; Home.Fire.GlowPower = 0; if (Set("hours") is { } h) Now.Hours = double.Parse(h);
        World.Weather = Snow(false); Sky = World.Day(Hour); Sky.South = 200; Sky.Noon = 34; Land.Make(); Home.Make(); Furnace = Home.Furnace(Land.Furnace, Land.Facing); if (Now.Ground.Length > 0) Land.Ground.Changes = Now.Ground;
        for (int i = 0; i < Land.Embers.Count; ++i) if (!Now.Carried.Contains(i) && !Now.Burning.Contains(i)) { int k = i; World.Spawn<Ember>(Land.Embers[i], e => e.Number = k); }
        for (int i = 0; i < Now.Burning.Count; ++i) Kindle(i); foreach (var at in Now.Lamps.ToArray()) Lamp.Set(at); World.Spawn<Hud>(); World.Spawn<Story>(); World.Spawn<Gnawer>(); if (Now.At == default) Now.At = Home.Room + new Vector3(.6f, .1f, 1.2f);
        if (Set("at") is { } at_) { var p = at_.Split(',').Select(float.Parse).ToArray(); Now.At = new(p[0], p[1], p[2]); if (p.Length > 3) Now.Yaw = p[3]; }
        if (play) Play(); else { Sky.Hour = 17.35f; Watched = true; var eye = World.Camera(new(-3.4f, 1.6f, 4), default, 52); drift = eye.Node; drift.Add<Drift>(); }
    }
    /// <summary>Slowly to and fro in the yard.</summary>
    sealed class Drift : Component { public override void Frame() { float t = (float)Time.Now * .07f; Node.Position = new(-4.6f + MathF.Sin(t) * 1.5f, 1.75f + MathF.Sin(t * .7f) * .15f, 3.2f + MathF.Cos(t * .8f) * .8f); Node.LookAt(new(-2.6f, 2.1f, 13)); } }
    static float Hour => (float)(Now.Hours % 24);
    static Weather Snow(bool storm) { var w = Weather.Winter; if (storm) { w.Snowfall = .95f; w.Wind = new(9, 0, 4); w.Gusts = 1.6f; w.Fog = .016f; w.Haze = 4; w.Clouds = 1; } else { w.Snowfall = .22f; w.Fog = .004f; } return w; }

    public static void Play()
    {
        Title = Watched = false; Sky.Hour = Hour; night = false; World.Spawn<Digger>(Now.At, d => { d.Node.Rotation = Maths.Yaw(Now.Yaw); d.Warmth = Now.Warmth; }); drift?.Destroy(); drift = null; App.MouseLook = true;
        if (Now.Learned.Count == 0) World.After(1.5f, () => Hud.Banner("The first day", "Five embers sleep under the valley. The old furnace needs them all"));
    }
    static Journey? fresh;
    /// <summary>Forget everything and set out again, or go on from what was remembered.</summary>
    public static void Fresh(Journey? from = null) { if (from == null) { Save.Delete("burrow"); Save.Delete("morning"); } World.After(.05f, () => { World.Clear(); fresh = from ?? new(); Begin(); }); }
    public static void Remember(string name = "burrow") { if (App.Headless || Title || Won || Lost || Digger.Me is null) return; Save.Write(name, State()); }
    /// <summary>Everything as it is now.</summary>
    public static Journey State()
    {
        var me = Digger.Me!; if (!Busy) { Now.At = me.Position + Vector3.UnitY * .05f; Now.Yaw = me.View.Yaw; } Now.Warmth = MathF.Max(20, me.Warmth); Now.Lamps = [.. Lamp.All.Select(l => l.Position)]; Now.Ground = Land.Ground.Changes; return Now;
    }
    /// <summary>Something was done for the first time: its hint is not needed any more.</summary>
    public static void Did(string what) { if (!Now.Learned.Contains(what)) Now.Learned.Add(what); }

    // ---- time
    /// <summary>A day takes two minutes, a night one.</summary>
    public static void Pass(float seconds)
    {
        if (Title || Won || Lost) return; Later(seconds * (Hour is >= 6 and < 18 ? 12 / 130.0 : 12 / 60.0)); bool dark = Hour is >= 17.6f or < 5.6f; if (dark == night) return;
        night = dark; World.ChangeWeather(Snow(dark), 9); if (Busy || !dark) return; if (Digger.Me is { Sheltered: false }) Hud.Tip("Night falls. Find a roof, or a fire"); else if (Now.Day == Days) Hud.Tip("The last night");
    }
    static void Later(double hours) { int day = Now.Day; Now.Hours += hours; Sky.Hour = Hour; if (Now.Hours >= End) Lose(); else if (Now.Day != day) Morning(); }
    static void Morning() { Remember("morning"); Remember(); if (!Busy) Hud.Banner(Names[Now.Day - 1], Now.Day == Days ? "Tomorrow the frost is deeper than any fire" : $"{Now.Burning.Count} of 5 embers burn"); }
    public static readonly string[] Names = ["The first day", "The second day", "The third day", "The fourth day", "The last day"];

    // ---- what there is to use
    public static (string, Action?)? Near(Digger me)
    {
        var at = me.Position; var eye = me.View.Camera.Node;
        foreach (var e in Ember.All) if (MathF.Min(Vector3.Distance(e.Position, eye.Position), Vector3.Distance(e.Position, at)) < 2.5f) return ("Take the ember", () => Take(e));
        if (Vector3.Distance(at, Land.Furnace) < 6) return Now.Carried.Count > 0 ? (Now.Carried.Count == 1 ? "Put the ember into the furnace" : $"Put {Now.Carried.Count} embers into the furnace", Feed) : Now.Burning.Count < 5 ? ($"The furnace waits for {5 - Now.Burning.Count} more", null) : null;
        if (Vector3.Distance(at, Home.Bed) < 1.7f) return night ? ("Sleep until the morning", Sleep) : ("The bed is for the night", null);
        if (Vector3.Distance(at, Home.Bench) < 1.8f && Now.Pick < 2) { var (what, have) = Now.Pick == 0 ? ("copper", Now.Copper) : ("iron", Now.Iron); return have >= Price ? ($"Forge a pick of {what}", Forge) : ($"A pick of {what} takes {Price} {what}. You have {(int)have}", null); }
        return null;
    }
    public const int Price = 8;
    static void Forge()
    {
        if (Now.Pick == 0) Now.Copper -= Price; else Now.Iron -= Price; ++Now.Pick; Digger.Me!.Reforge(); for (int i = 0; i < 3; ++i) World.After(i * .28f, () => { Sound.Play("engine/sounds/hit_metal", Home.Bench + Vector3.UnitY, 1, 1.1f); Fx.Sparks(Home.Bench + new Vector3(0, 1.2f, -.45f), Vector3.UnitY, 26); });
        World.After(.9f, () => { Sound.Play("engine/sounds/success", .5f); Hud.Tip(Now.Pick == 1 ? "It bites deeper, and faster" : "Rock is nothing to it"); }); Remember();
    }
    static void Take(Ember e)
    {
        Now.Carried.Add(e.Number); Fx.Sparks(e.Position, Vector3.UnitY, 40, new(1, .5f, .15f), .7f); Fx.Flash(e.Position, new(1, .45f, .15f), 300, 14, .05f, .9f); e.Node.Destroy(); Sound.Play("engine/sounds/success", .6f, .9f); int n = Now.Carried.Count + Now.Burning.Count;
        Hud.Banner(n == 5 ? "The fifth ember" : n == 1 ? "An ember" : $"{n} of 5 embers", n == 1 ? "It is warm in the hand. Bring it down to the furnace" : n == 5 ? "Now down to the furnace" : ""); Digger.Me!.Warmth = MathF.Min(100, Digger.Me.Warmth + 30); Remember();
    }
    static void Kindle(int i) { World.Show(Kit.Ember.Value, null, Home.Socket(Furnace, i)).LocalScale = new(.45f); var l = World.Lamp(Home.Socket(Furnace, i) + Vector3.UnitY * .3f, new(1, .42f, .13f), 3, 6); l.Node.Name = "Burning"; }
    static void Feed()
    {
        float wait = 0; foreach (int k in Now.Carried) { int slot = Now.Burning.Count; Now.Burning.Add(k); World.After(wait, () => { Kindle(slot); var at = Home.Socket(Furnace, slot); Fx.Sparks(at, Vector3.UnitY, 50, new(1, .5f, .15f), 1.1f); Fx.Flash(at, new(1, .45f, .15f), 400, 16, .05f, .8f); Sound.Play("engine/sounds/boom_small", at, .5f, 1.4f, 60, 6); Camera.Shake(.15f); }); wait += .55f; }
        Now.Carried.Clear(); if (Now.Burning.Count == 5) World.After(wait + .3f, Win); else { World.After(wait + .4f, () => Hud.Banner($"{Now.Burning.Count} of 5 embers burn", "")); Remember(); }
    }

    // ---- nights and ends
    static void Sleep() { double to = Math.Floor((Now.Hours - 6) / 24) * 24 + 30.05; Pause(1.1f, () => { Later(to - Now.Hours); if (Lost) return; Digger.Me!.Warmth = 100; Now.At = Home.Bed + new Vector3(0, .05f, -1.5f); }); }
    /// <summary>The cold won, or the gnawer: home again, hours later, and poorer.</summary>
    public static void Faint()
    {
        if (Busy) return; Sound.Play("engine/sounds/fail", .5f); Pause(1.4f, () => { Now.Coal = MathF.Floor(Now.Coal / 2); Now.Copper = MathF.Floor(Now.Copper / 2); Later(3); if (Lost) return; Digger.Me!.Warmth = 65; Now.At = Home.Room + new Vector3(-1, .1f, -.4f); Now.Yaw = 270; Hud.Tip("You wake by the fire. Half of the coal and copper is gone", 7); });
    }
    /// <summary>To black, something happens, and back to the eyes.</summary>
    static void Pause(float down, Action then) { Busy = true; Hud.Black(down, 1.6f, () => { then(); if (Lost) return; Digger.Me!.Node.Teleport(Now.At); Digger.Me.View.Yaw = Now.Yaw; Digger.Me.View.Pitch = 0; Digger.Me.View.Body.Velocity = default; Busy = false; Remember(); }); }
    static void Lose() { if (Lost) return; Lost = Busy = true; Hud.Ended = Time.Now; World.Tween(2, k => Hud.Dark = MathF.Max(Hud.Dark, k)); Sound.Play("engine/sounds/fail", .6f); Free(); }
    static void Win()
    {
        Won = Busy = true; Save.Delete("burrow"); Save.Delete("morning"); var at = Furnace.ToWorld(new(0, 2.25f, 3)); Sound.Play("engine/sounds/boom", at, 1, .7f, 120, 12); var glow = World.Lamp(at, new(1, .5f, .18f), 0, 30, true); World.Tween(4, k => { Home.Fire.GlowPower = k * 2.6f; glow.Power = k * 34; }, Ease.InOut); World.Tween(6, k => Camera.Shake(.05f * (1 - k)));
        for (int i = 0; i < 12; ++i) World.After(i * .3f, () => Fx.Sparks(at, (Furnace.Forward + Vector3.UnitY).Unit(), 30, null, 1.4f)); Hud.Banner("It breathes again", "");
        // Seen from a little further away than one stands
        Watched = true; drift = World.Camera(Furnace.ToWorld(new(1.6f, 1.9f, 5.6f)), at - Vector3.UnitY * .25f, 62).Node; drift.Get<Camera>()!.Priority = 5;
        World.After(6, () => Hud.Black(2.2f, 3, () =>
        {
            // The same yard, and the snow goes while one looks
            drift!.Destroy(); Digger.Me!.Node.Teleport(Home.Door + new Vector3(-1.2f, .1f, -2)); Sky.Hour = 7.6f; Sky.Minutes = 0; drift = World.Camera(new(-7, 2.4f, 3), default, 58).Node; drift.Get<Camera>()!.Priority = 5; drift.Add<Drift>(); Land.Thaw();
            World.After(3, () => { var spring = Weather.Clear; spring.Haze = 1.6f; World.ChangeWeather(spring, 16); World.Tween(20, k => Sky.Hour = Maths.Lerp(7.6f, 9.4f, k)); Sound.Load("engine/sounds/success.ogg")?.Play(.6f, 1, Bus.Music); });
            World.After(10, () => { Hud.Ended = Time.Now; Free(); });
        }));
    }
    static void Free() { App.MouseLook = false; Ui.Navigation = true; }
}

/// <summary>Time, wind, music and what is written down.</summary>
sealed class Story : Component
{
    Voice? calm, tense; float inside, fear; double nextSave = 30;
    public override void Start() { calm = Sound.Load("engine/sounds/music_calm.ogg")?.Play(.0f, 1, Bus.Music, true); tense = Sound.Load("engine/sounds/music_tense.ogg")?.Play(0, 1, Bus.Music, true); }
    public override void Stop() { calm?.Stop(1); tense?.Stop(1); Audio.Room(0, 0); Audio.Volume(Bus.Ambience, 1); }
    public override void Tick() { if (!Game.Busy) Game.Pass(Time.Step); if (Time.Now > nextSave) { nextSave = Time.Now + 45; if (!Game.Busy) Game.Remember(); } }
    public override void Frame()
    {
        if (PauseMenu.Showing) return; var me = Digger.Me; bool roof = me is { Sheltered: true } && !Game.Watched; float deep = me == null || Game.Watched ? 0 : Land.Below(me.Position); inside = Maths.Damp(inside, roof ? 1 : 0, 3, Time.Delta); fear = Maths.Damp(fear, Gnawer.One is { Now: Gnawer.Way.Hunt or Gnawer.Way.Lunge } ? 1 : 0, 1.5f, Time.Delta);
        Audio.Volume(Bus.Ambience, 1 - inside * .85f, inside * .75f); Audio.Room(Maths.Lerp(.3f, .85f, Maths.Smooth(2, 25, deep)), inside * Maths.Lerp(.12f, .34f, Maths.Smooth(2, 18, deep)), .45f);
        if (calm != null) calm.Gain = (Game.Lost ? 0 : Game.Title || Game.Watched ? .4f : Maths.Lerp(.24f, .13f, Maths.Smooth(4, 20, deep))) * (1 - fear); if (tense != null) tense.Gain = fear * .4f;
    }
}
