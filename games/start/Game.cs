// A character in a small landscape: walk, run, jump, push things. The best place to begin.
return App.Run(args, "Start", () =>
{
    World.Weather = Weather.Clear;
    World.Sun(heading: 300, height: 34);

    // Height in metres for every x and z: a clearing with hills around it.
    var land = World.Terrain(size: 768, cells: 384, (x, z) =>
    {
        float away = Maths.Smooth(30, 260, new Vector2(x, z).Length());
        return Noise.Fbm(x / 90, z / 90, 5) * (2 + 26 * away) + Noise.Ridged(x / 400, z / 400, 6) * 90 * away * away;
    });
    World.Meadow().Clearings.Add(new(0, 6, 5));
    World.Forest(every: 9).Clearings.Add(new(0, 8, 24));

    // Things to climb and push.
    World.Box(land.On(0, 6, -.1f), new(8, .5f, 8), Surfaces.Cobbles());
    for (int i = 0; i < 6; ++i) World.Box(land.On(-2 + i % 3 * 1.1f, 8, .7f + i / 3 * 1.05f), new(1, 1, 1), Surfaces.Wood(), BodyKind.Dynamic);
    for (int i = 0; i < 3; ++i) World.Ball(land.On(2.4f, 4 + i * 1.3f, 1.2f), .45f, Surfaces.Paint(i == 0 ? "#d8452e" : i == 1 ? "#e9b03a" : "#3d7fb8"));

    World.Spawn<Player>(land.On(0, 0));
});

/// <summary>The robot you play. Speeds and heights can be changed in the editor.</summary>
public sealed class Player : Component
{
    public override void Start()
    {
        Node.Add<Character>();
        Node.Add<ThirdPerson>(t => t.Pitch = 8);
        var body = World.Model("engine/models/lark.glb").Node.SetParent(Node, keepWorld: false);
        body.Add<Animator>();
        body.Add<Gait>();
        Get<Character>()!.Landed += speed => { if (speed > 6) { Fx.Dust(Position, .6f); Camera.Shake(.15f); } };
    }
    public override void Draw()
    {
        using var fade = Ui.Fade(1 - Maths.Smooth(5, 7, (float)Time.Now));
        Ui.Text(Input.UsingPad ? "Stick to walk, A to jump" : "WASD to walk, Space to jump, Shift to stroll", Ui.Width / 2, Ui.Height - 90, 24, align: Align.Center);
    }
}
