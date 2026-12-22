namespace Ara;

/// <summary>A box or a ball in the level that something belongs to: a look, a sound. It fades in over Blend metres around its edge.</summary>
public abstract class Area : Component
{
    /// <summary>A ball instead of a box. Its width is Size.X.</summary>
    public bool Round { get; set; }
    /// <summary>In metres. The scale and the turn of the node count too.</summary>
    public Vector3 Size { get; set; } = new(10, 5, 10);
    /// <summary>Metres outside the edge over which it fades in.</summary>
    [Range(0, 50)] public float Blend { get; set; } = 3;
    /// <summary>Where areas overlap, the higher one covers the lower one.</summary>
    public int Priority { get; set; }
    Vector3 Stretch { get { var m = Node.Matrix; return new(new Vector3(m.M11, m.M12, m.M13).Length(), new Vector3(m.M21, m.M22, m.M23).Length(), new Vector3(m.M31, m.M32, m.M33).Length()); } }
    /// <summary>How much of it there is at a place, 0 to 1.</summary>
    public float At(Vector3 place)
    {
        if (!Matrix4x4.Invert(Node.Matrix, out var back)) return 0;
        var p = Vector3.Transform(place, back); var scale = Stretch; float away;
        if (Round) away = MathF.Max(0, p.Length() - Size.X / 2) * scale.X;
        else away = (Vector3.Max(Vector3.Abs(p) - Size / 2, default) * scale).Length();
        return away <= 0 ? 1 : Blend <= 0 ? 0 : 1 - Maths.Smooth(0, Blend, away);
    }
    public override void Guide()
    {
        Color c = "#7fd4ff"; float b = Blend * 2;
        if (Round) { Sketch.Ball(Position, Size.X / 2 * Stretch.X, c, 1); if (b > 0) Sketch.Ball(Position, Size.X / 2 * Stretch.X + Blend, c.Fade(.3f), 1); return; }
        Sketch.Box(default, Size, Node.Matrix, c, 1); if (b > 0) Sketch.Box(default, Size + new Vector3(b) / Vector3.Max(Stretch, new(.01f)), Node.Matrix, c.Fade(.3f), 1);
    }
}
