// A foundry at dusk: molten iron that runs and spills by itself, fire, steam and water. Look here for Liquid, Spout and Gas in a game.
return App.Run(args, "Foundry", () =>
{
    Hall.Make(); var works = World.Spawn("Works").Add<Works>(w => w.Alone = !Shift.Play); World.Spawn("Shift").Add<Shift>(s => s.Works = works);
});

/// <summary>The title, the shift and how it ends.</summary>
public sealed class Shift : Component
{
    [Hide] public Works Works = null!; Node? worker; Camera title = null!; float shown;
    public override void Start() { title = World.Camera(new(2.6f, 2.35f, -3.4f), new(-2.2f, 1.2f, 2.2f), 60); if (!Works.Alone) Begin(); }
    void Begin() { worker = World.Spawn("Worker", new(-3.2f, .1f, -1.6f)); worker.Add<Character>(); worker.Add<FirstPerson>(f => f.Yaw = -10); }
    /// <summary>Whether somebody plays, or the line works by itself behind the title. App.Restart builds everything anew and keeps this.</summary>
    public static bool Play = App.Arguments.Contains("play"); static void Again(bool play) { Play = play; App.Restart(); }
    public override void Frame()
    {
        shown += Time.Delta; if (worker != null) return; float t = (float)Time.Now * .05f;
        title.Node.Position = new(2.6f + MathF.Sin(t) * .9f, 2.35f + MathF.Sin(t * 1.7f) * .2f, -3.4f); title.Node.Rotation = Maths.Look(new Vector3(-2.2f, 1.2f, 2.2f) - title.Node.Position);
    }
    public override void Draw()
    {
        float w = Ui.Width, h = Ui.Height;
        if (worker == null)
        {
            Ui.Text("FOUNDRY", 96, h - 330, 132, "#ffe2bd", font: Font.DisplayBold, spacing: 6); Ui.Text("Six castings before the iron goes cold.", 102, h - 180, 28, "#e8cfae");
            if (Ui.Button(new(100, h - 126, 260, 60), "Start the shift", strong: true) || Input.Pressed("Jump")) Again(true); return;
        }
        // The state of the iron, down on the left, in the words of the trade
        Ui.Text($"{820 + Works.Heat * 620:0} °C", 64, h - 150, 54, Color.Mix("#c8402a", "#ffe9b8", Works.Heat), font: Font.DisplayBold); Ui.Text($"{Works.Iron:0} l in the ladle", 66, h - 88, 24, "#d9d0c4"); Ui.Text($"{Works.Done} of {Works.Order}", w - 64, h - 150, 54, "#ffffff", align: Align.Right, font: Font.DisplayBold); Ui.Text("castings on the rack", w - 66, h - 88, 24, "#d9d0c4", align: Align.Right);
        if (Works.Spilled > 40 && !Works.Won) Ui.Text($"{Works.Spilled:0} l on the floor. 150 end the shift", w / 2, 70, 28, "#ffb46a", align: Align.Center);
        if (shown < 14) Ui.Text("Tip the ladle with its lever. Open one gate at a time, and close it when the mould is full.", w / 2, h - 210, 26, Color.White.Fade(Maths.Smooth(14, 12, shown)), align: Align.Center);
        if (!Works.Won && !Works.Lost) return;
        worker.Get<FirstPerson>()!.Control = false; App.MouseLook = false; Ui.Box(new(0, 0, w, h), Color.Black.Fade(.45f)); Ui.Text(Works.Won ? "The order is done" : Works.Spilled > 150 ? "Too much iron on the floor" : "The iron went cold", w / 2, h * .36f, 84, Color.White, align: Align.Center, font: Font.DisplayBold);
        if (Ui.Button(new(w / 2 - 140, h * .55f, 280, 62), "Another shift", strong: true)) Again(true); if (Ui.Button(new(w / 2 - 140, h * .55f + 76, 280, 54), "Leave")) Again(false);
    }
}
