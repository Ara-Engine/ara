// Ground, sky, sun and a camera. For ideas that share nothing with the other examples.
return App.Run(args, "Blank", () =>
{
    World.Weather = Weather.Clear;
    World.Sun(heading: 150, height: 42);
    World.Ground(200, Surfaces.Grid());
    World.Box(new(0, 1, 0), new(2, 2, 2), Surfaces.Paint("#e8742a"));
    World.Camera(at: new(5, 3.5f, -7), lookAt: new(0, 1, 0));
});
