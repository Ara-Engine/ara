/// <summary>What only the driver sees: dials, the map in the console and working mirrors. Added while the camera sits in the car.</summary>
public sealed class Cockpit : Component
{
    public Race Race = null!;
    readonly List<Node> made = [];
    static readonly Color Ink = new(.92f, .95f, .97f), Hot = new(1, .47f, .13f), Dim = new(1, 1, 1, .16f); float revs; Vector2[] map = []; Vector2 from; float scale;
    static readonly Vector3 Eye = new(-.38f, 1.02f, -.02f);

    public override void Start()
    {
        Screen Display(Vector3 at, Vector2 size, float back, float units, Action show)
        {
            var n = Node.Spawn("Display", at + new Vector3(0, 0, Car.Axle)); n.Helper = true; n.LocalRotation = Maths.Yaw(180) * Maths.Angles(-back, 0); made.Add(n); n.LocalPosition += Vector3.Transform(Vector3.UnitZ, n.LocalRotation) * .012f;
            return n.Add<Screen>(s => { s.Size = size; s.Pixels = 384; s.Units = units; s.Show = show; s.Background = new(.012f, .014f, .018f); s.Glow = 1.1f; });
        }
        Display(new(-.38f, .776f, -.717f), new(.236f, .094f), 10.5f, 400, Dials); Display(new(0, .640f, -.716f), new(.146f, .205f), 17f, 1000, Console);
        var body = Car.Body; var glass = body.Material("MirrorGlass")!; var shell = body.Find("Body")!.Mesh!; var (p, normals, _, _) = shell.Read(); var all = shell.TrianglesOf(glass);
        foreach (int side in (int[])[-1, 1])
        {
            uint[] mine = [.. all.Chunk(3).Where(t => p[t[0]].X * side > 0).SelectMany(t => t)]; Vector3 low = mine.Select(i => p[i]).Aggregate(Vector3.Min), high = mine.Select(i => p[i]).Aggregate(Vector3.Max), middle = (low + high) / 2, size = high - low;
            // Turned so that the driver sees the road behind, whatever shape the shell has.
            var place = middle + new Vector3(0, 0, Car.Axle); var facing = (new Vector3(side * .16f, .015f, -1).Unit() - (place - Eye).Unit()).Unit();
            var n = Node.Spawn("Mirror", place); n.Helper = true; n.LocalRotation = Maths.Look(facing); made.Add(n); var mirror = n.Add<Mirror>(m => { m.Size = new(size.X, size.Y); m.Pixels = 200; m.Wide = 2.6f; m.Far = 700; m.Hidden = true; m.Interval = 1 / 31f; }).Ready();
            var mesh = Mesh.Build(b => { b.Part(Mirror.Glass(mirror.Image!)); foreach (var t in mine.Chunk(3)) { int V(uint i) => b.Vertex(p[i] - Vector3.UnitZ * .002f, -Vector3.UnitZ, new((high.X - p[i].X) / size.X, (high.Y - p[i].Y) / size.Y)); b.Triangle(V(t[0]), V(t[1]), V(t[2])); } });
            var pane = Node.Spawn("Mirror glass", new(0, 0, Car.Axle)); pane.Helper = true; made.Add(pane); pane.Add<MeshView>(v => v.Mesh = mesh);
        }
    }
    public override void Stop() { foreach (var n in made) n.Destroy(); made.Clear(); }

    void Dials()
    {
        var v = Race.Player.Car.Vehicle; revs = Maths.Damp(revs, v.Rpm, 30, App.FrameStep); float w = Ui.Width, k = Maths.Clamp01(revs / 9000); bool late = revs > 7900;
        // Revs run across the top, as in a race car.
        for (int i = 0; i < 45; ++i) { float at = i / 45f; Ui.Box(new(40 + at * (w - 80), 34, (w - 80) / 45 - 5, 54 + 26 * at), at > k ? Dim : late || at > .87f ? new(1, .22f, .1f) : at > .7f ? Hot : Ink, 3); }
        for (int i = 1; i <= 9; ++i) Ui.Text($"{i}", 34 + i / 9f * (w - 84), 124, 28, Ink.Fade(.6f), font: Font.Display);
        Ui.Text(v.Gear switch { < 0 => "R", 0 => "N", var g => $"{g}" }, new Rect(w / 2 - 100, 150, 200, 220), 232, late ? new(1, .22f, .1f) : Ink, Align.Center, Font.DisplayBold);
        Ui.Text($"{MathF.Abs(v.Kph):0}", new Rect(40, 176, 290, 130), 142, Ink, Align.Right, Font.DisplayBold); Ui.Text("km/h", new Rect(40, 306, 290, 40), 32, Ink.Fade(.6f), Align.Right);
        var me = Race.Player; Ui.Text(Race.Clocked(Race.Phase == Phase.Grid ? 0 : (float)(Time.Now - me.LapStarted)), w - 330, 196, 74, Ink, font: Font.Display); Ui.Text($"Lap {Math.Min(me.Laps + 1, Race.Settings.Laps)}   P{me.Place}", w - 330, 286, 40, Hot, font: Font.Display);
    }
    void Console()
    {
        if (map.Length == 0) { var line = Race.Track.Line.Line; Vector2 a = new(1e9f), b = -a; foreach (var q in line) { a = Vector2.Min(a, q.XZ()); b = Vector2.Max(b, q.XZ()); } from = a; scale = MathF.Min((Ui.Width - 120) / (b.X - a.X), 520 / (b.Y - a.Y)); map = [.. line.Where((_, i) => i % 14 == 0).Append(line[0]).Select(q => At(q))]; }
        Ui.Text("Coast circuit", 50, 46, 52, Ink, font: Font.Display); Ui.Lines(map, Ink.Fade(.85f), 9);
        foreach (var r in Race.Racers) Ui.Circle(At(r.Car.Position), r.Player ? 20 : 13, r.Player ? Hot : new(.55f, .65f, .72f));
        float y = 760; foreach (var (a, b) in ((string, string)[])[("Best", Race.Clocked(Race.Player.Best)), ("Last", Race.Clocked(Race.Player.Last)), ("Water", $"{World.Weather.Wetness * 100:0} %")]) { Ui.Text(a, 50, y, 44, Ink.Fade(.55f), font: Font.Display); Ui.Text(b, new Rect(200, y - 6, Ui.Width - 250, 56), 48, Ink, Align.Right, Font.Display); y += 70; }
    }
    Vector2 At(Vector3 q) => new(60 + (q.X - from.X) * scale, 680 - (q.Z - from.Y) * scale);
}
