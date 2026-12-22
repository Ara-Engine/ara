// Seen from above: hold the road to a castle with towers, against eight waves of goblins, raiders, dark knights and an ogre
return App.Run(args, "Bastion", () => Bastion.Make());

static class Bastion
{
    /// <summary>Builds the whole game into the empty world. Tests call it too.</summary>
    public static Match Make()
    {
        Level.Make();
        var match = World.Spawn<Match>(); World.Ready(match);
        match.Node.Add<Player>(); match.Node.Add<Interface>();
        match.Node.Add<PauseMenu>(p =>
        {
            p.Title = "Paused"; p.Restart = match.Begin;
            p.Entries.Add(("Main menu", () => { p.Show(false); match.ShowMenu(); }));
        });
        Sound.Load("engine/sounds/music_calm.ogg")?.Play(.35f, 1, Bus.Music, loop: true);
        Staging.Apply(match);
        return match;
    }
}
