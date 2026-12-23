// Seen from the side: the last keeper carries a small light through a dark wood and old halls up to the great lamp
return App.Run(args, "Lantern", Lantern.Make);

static class Lantern
{
    /// <summary>Builds the whole game into the empty world. Tests call it too.</summary>
    public static void Make() { Level.Make(); var k = Keeper.Make(Level.Begin); Flat.Camera(k.Node, setup: c => { c.Offset = new(0, 2.3f); c.Vignette = .45f; c.Bounce = .8f; }); World.Spawn<Story>().Ready(); World.Spawn<Gloom>(new(249.5f, 52, 0)); }
}
