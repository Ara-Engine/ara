// A knight climbs to a burnt-out monastery at dusk to light its fire again: swords, shields, a friend, three kinds of enemies and the one who let the fire die
return App.Run(args, "Ember", () =>
{
    var q = Climb.Make();
    // For pictures and tests: "fire=3" begins at a fire, "look" shows only the place, "auto" lets a mind play
    if (App.Arguments.FirstOrDefault(a => a.StartsWith("fire=")) is { } f) q.Begin(int.Parse(f[5..])); else if (App.Arguments.Contains("look")) World.Camera(new(-46, 21, -92), new(4, 15, 0), 46); else Vista.Begin(); if (App.Arguments.Contains("auto") && q.Hero != null) Autoplay.On(q);
});

static class Climb
{
    /// <summary>Builds the whole game into the empty world. Tests call it too.</summary>
    public static Quest Make()
    {
        Abbey.Make(); var q = World.Spawn<Quest>(); World.Ready(q); q.Node.Add<Interface>();
        q.Node.Add<PauseMenu>(p => { p.Title = "Ember"; p.Restart = () => q.Begin(q.Lit); p.Entries.Add(("To the title", () => { p.Show(false); q.Phase = Phase.Title; Vista.Begin(); })); });
        return q;
    }
    /// <summary>Moments for pictures: ara shot . a.png --do Climb.Last</summary>
    static void Last() { var q = Quest.Now!; q.Begin(4); q.Hero.Node.Teleport(new(0, Abbey.Nave + .1f, 86)); if (App.Arguments.Contains("auto")) Autoplay.On(q); }
    static void Rage() { Last(); World.After(1.5f, () => { var a = Quest.Now!.Abbot; a.Life.Take(new(420, a.Position + Vector3.UnitY)); }); }
    static void Won() { Last(); World.After(1, () => Quest.Now!.Light(Quest.Now.Fires[4])); }
}
