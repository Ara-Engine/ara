// First person, indoors, at night: wind five clocks in a museum before six. One of the suits of armour has left its plinth, and walks whenever nobody looks at it.
return App.Run(args, "Night Shift", Game.Begin);

public enum Stage { Title, Playing, Caught, Late, Out }

/// <summary>One night: its clock, its rules, and how it ends.</summary>
static class Game
{
    /// <summary>Seconds of play from midnight to six.</summary>
    public const float Length = 480;
    public static Stage Stage { get; private set; }
    public static bool Playing => Stage == Stage.Playing;
    public static float Seconds; public static float Hour => Seconds / Length * 6;
    public static int Wound; static int struck;
    static bool again;

    /// <summary>Builds the night. "play" begins it without the title, wound=3 with three clocks done, at=x,z,yaw at a place.</summary>
    public static void Begin()
    {
        var a = App.Arguments; string? Set(string key) => a.FirstOrDefault(x => x.StartsWith(key + "="))?[(key.Length + 1)..];
        Seconds = Wound = struck = 0; Stage = Stage.Title; World.Weather = new() { Clouds = .8f, CloudHeight = .6f, Rain = .75f, Wetness = 1, Puddles = .5f, Wind = new(6, 0, 3), Gusts = 1.5f, Lightning = 5, Fog = .004f, Sounds = .8f };
        var sky = World.Day(23.4f, 0); sky.South = 215; sky.Noon = 40; World.Ground(120, Surfaces.Cobbles()); World.Picture.AutoExposure = true;
        Museum.Build(); World.Spawn<Screens>(); World.Spawn<Night>(); if (!a.Contains("play") && !again) { Museum.Overture(); return; }
        again = false; Play(); if (Set("wound") is { } n) foreach (var c in World.All<Clock>().Take(int.Parse(n)).ToArray()) World.Ready(c).Wind();
        if (Set("at") is { } at) { var p = at.Split(',').Select(float.Parse).ToArray(); Guard.Me!.Node.Teleport(new(p[0], .05f, p[1])); if (p.Length > 2) Guard.Me.View.Yaw = p[2]; }
    }
    public static void Play()
    {
        Museum.Curtain(); Stage = Stage.Playing; World.Ready(World.Spawn<Guard>(Museum.House.Place("hall", 0, -.55f))); App.MouseLook = true;
        World.After(1.2f, () => { if (Playing) Screens.Say("Five clocks. All of them wound before six, or nobody gets paid.", 6); });
    }
    /// <summary>From the beginning, without the title.</summary>
    public static void Again() => World.After(.05f, () => { World.Clear(); again = true; Begin(); });

    /// <summary>A clock runs again. Every one of them changes the house a little.</summary>
    public static void Wind(string room)
    {
        ++Wound; foreach (var f in Museum.House.Fixtures(room)) { f.On = true; f.Bright = .75f; f.Flicker = 0; }
        if (Wound == 1) { Suit.Walking.Awake = true; Screens.Say("Something heavy steps down onto the floor, a few rooms away.", 6); }
        else if (Wound < Museum.Clocks.Length) Screens.Say($"{Wound} of {Museum.Clocks.Length}.{(Wound == 3 ? " Were the portraits always looking this way?" : "")}", 5);
        else
        {
            World.After(1.5f, () => { if (!Playing) return; Museum.House.Switch(false); Sound.Play("engine/sounds/shift", 1, .5f); Museum.Exit.Locked = false; Screens.Say("The lights are gone. The staff door is open, at the end of the store.", 8); });
        }
    }
    public static void End(Stage how)
    {
        if (!Playing) return; Stage = how; App.MouseLook = false; Guard.Me!.View.Control = false; Screens.Ended = Time.Now;
        if (how == Stage.Caught) { Camera.Shake(1); Sound.Play("engine/sounds/hit_metal", 1, .7f); Sound.Play("engine/sounds/boom_small", .9f, .7f); }
        else Sound.Play("engine/sounds/quest_harp", .6f);
    }

    /// <summary>The time goes by, and every clock that runs strikes the hours.</summary>
    sealed class Night : Component
    {
        public override void Tick()
        {
            if (!Playing) return; Seconds += Time.Step; if ((int)Hour > struck) { struck = (int)Hour; foreach (var c in World.All<Clock>()) if (c.Running) c.Strike(struck); }
            if (Seconds >= Length) End(Stage.Late); else if (Museum.House.Where(Guard.Me!.Position) == null) End(Stage.Out);
        }
    }

    // For pictures: --do "Game.Armour(5, 7, 180); Game.Ending(Out)"
    static void Armour(float x, float z, float yaw) { Suit.Walking.Node.Teleport(new(x, .05f, z)); Suit.Walking.Node.Angles = new(0, yaw, 0); }
    static void Ending(Stage how) { if (Stage == Stage.Title) Play(); World.After(.5f, () => End(how)); }
}
