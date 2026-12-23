/// <summary>The way from the wood through the old halls up to the lamp. The signs in the text are explained in Thing.</summary>
static class Level
{
    public static Tilemap Map = null!; public static readonly List<Pool> Water = []; public static Vector2 Begin; static int posts, seeds; public static int Seeds => seeds;
    /// <summary>Below this somebody has fallen out of the world.</summary>
    public static float Bottom(float x) => x > 176 ? 12 : -36;

    public static void Make()
    {
        Water.Clear(); posts = seeds = 0; Map = World.Spawn("Map").Add<Tilemap>(m => m.Tiles = Kit.Ground); var wall = Map.Layer("Wall", Depth.Behind); wall.Order = -30;
        Map.Set(-3, -8, 3, 25, "earth"); Map.Set(0, 8, 5, 9, "earth"); Map.Write(Wood, Thing, 0, -8); Map.Write(Halls, Thing, 90, -34); Map.Write(Shaft, Thing, 152, -4); Map.Write(Heights, Thing, 176, 8);
        // Back walls where the sky must not show, with holes for windows
        Map.Set(97, -8, 7, 12, "wall", wall); Map.Set(93, -24, 44, 20, "wall", wall); Map.Set(133, -13, 32, 9, "wall", wall); Map.Set(152, -4, 24, 32, "wall", wall); Map.Set(154, -30, 6, 8, "wall", wall); Map.Set(146, -4, 6, 36, "hall");
        foreach (var (x, y, w, h) in Rooms) World.Spawn("Room", new(x + w / 2f, y + h / 2f, 0)).Add<Room>(r => r.Size = new(w, h));
        Water.Add(Pool(new(63.5f, 3.5f), new(15, 2.5f))); Water.Add(Pool(new(146, -28.2f), new(14, 1.8f)));
        Dress();
    }
    static readonly (float x, float y, float w, float h)[] Rooms = [(3, -6, 101, 24), (90, -35, 87, 30), (151, -5, 25, 33), (176, 12, 60.5f, 42), (236.5f, 33, 26, 17)];
    static Pool Pool(Vector2 top, Vector2 size) => World.Spawn("Pool", new(top, 0)).Add<Pool>(p => p.Size = size);

    static void Thing(char sign, Vector2 at)
    {
        bool odd = ((int)at.X & 1) == 1; T Put<T>(Action<T>? setup = null) where T : Component, new() => World.Spawn(typeof(T).Name, new(at, 0)).Add<T>(t => setup?.Invoke(t));
        Sprite Prop(string sheet, int order, Color? tint = null, Depth depth = Depth.Behind) => Flat.Sprite(sheet, at, depth, s => { s.Pivot = new(.5f, 0); s.Order = order; s.Flip = odd; s.Tint = tint ?? Color.White; });
        void Lift(Vector3 to, float seconds, float phase = 0) { var n = Flat.Sprite("lift.png", at + new Vector2(.5f, -.5f), Depth.Main, s => s.Shadow = true).Node; n.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Shapes = [Shape.Box(new(3, .6f, 2)).At(new(0, .15f, 0))]; }); n.Add<Shuttle>(s => { s.Stops = [to]; s.Speed = to.Length() / seconds; s.Wait = .8f; s.Phase = phase; });
            if (to.X == 0) Flat.Sprite("chain.png", default, Depth.Behind, s => { s.Fill = Fill.Tile; s.Size = new(.5f, 16); s.Pivot = new(.5f, 0); s.Tint = "#8a90a8"; s.Order = -8; s.Node.Parent = n; s.Node.LocalPosition = new(0, .3f, 0); }); }
        switch (sign)
        {
            case '@': Begin = at; break;
            case 'P': Put<Post>(p => p.Number = posts++); break;
            case '*': Put<Seed>(s => s.Number = seeds++); break;
            case 's': Put<Shade>(); break;
            case 'm': Put<Moth>(); break;
            case 'T': Prop(((int)at.X % 3) switch { 0 => "tree1.png", 1 => "tree2.png", _ => "tree3.png" }, -12, "#a8b4d8"); break;
            case 'Y': Prop(odd ? "pine1.png" : "pine2.png", -10, "#a8b4d8"); break;
            case 'D': Prop("deadtree.png", -9, "#b4b8d0"); break;
            case 'B': Prop(((int)at.X % 3) switch { 0 => "bush1.png", 1 => "bush2.png", _ => "bush3.png" }, 1); break;
            case 'v': Prop(odd ? "fern1.png" : "fern2.png", 2); break;
            case 'o': Prop(odd ? "mushroom1.png" : "mushroom2.png", 3); break;
            case 'x': Prop("crystal.png", 3).Glow = 2; Flat.Lamp(at + new Vector2(0, .8f), "#48e0e8", 5, .8f, l => { l.Halo = .3f; l.Shadows = false; }); break;
            case 'I': Prop("pillar.png", -6); break;
            case 'i': Prop("stump.png", -5); break;
            case 'Q': Prop("arch.png", -7); break;
            case 'U': Prop("statue.png", -4); break;
            case 'O': Put<Spring>(); break;
            case '~': at += new Vector2(.5f, 1); Put<Plank>(); break;
            case '1': Lift(new(7, 0, 0), 2.9f); break;
            case '2': Lift(new(0, 5, 0), 2.3f); break;
            case '3': Lift(new(5.5f, 4.5f, 0), 2.3f, .5f); break;
            case 'C': Put<Shrine>(); break;
            case 'X': Put<Shrine>(s => s.Wings = true); break;
            case 'G': Put<Brazier>(); break;
            case 'K': Put<GreatLamp>(); break;
            case 'j': Put<Gate>(); break;
            case '!': Put<Sign>(s => s.Text = Says[(int)at.X]); break;
        }
    }
    static readonly Dictionary<int, string> Says = new()
    {
        [13] = "The great lamp is out|and you are the last keeper|{Walk}: walk   {Jump}: jump", [29] = "Hold {Jump} to jump higher|Thorns and moths eat your light", [43] = "{Flare}: flare of the lantern|What lives in the dark cannot bear it",
        [91] = "The halls of the keepers|The way up begins below", [106] = "Their lifts still run|for anybody who waits", [159] = "Up the shaft|as the moths do", [197] = "Too far to jump?|{Dash}: dash"
    };

    /// <summary>What only looks good.</summary>
    static void Dress()
    {
        void Window(float x, float y) { Flat.Sprite("window.png", new(x, y), Depth.Behind, s => { s.Pivot = new(.5f, 0); s.Order = -20; s.Glow = .8f; }); Flat.Lamp(new(x, y + 3), "#7fa8ff", 11, 1.1f, l => { l.Kind = Shine.Cone; l.Aim = -62; l.Angle = 44; l.Edge = .7f; l.Halo = 0; l.Radius = .8f; }); World.Spawn("Beam", new(x, y, 0)).Add<Beam>(); }
        foreach (float x in (ReadOnlySpan<float>)[104.5f, 113, 121.5f]) Window(x, -17); Window(133.5f, -16); Window(157, 17); Window(168, 25); Window(159.5f, -11.8f);
        void Many(string sheet, int order, Depth depth, float y, params float[] at) { foreach (float x in at) Flat.Sprite(sheet, new(x, y), depth, s => { s.Pivot = new(.5f, 0); s.Order = order; s.Flip = ((int)x & 1) == 1; s.Tint = "#a8b4d8"; }); }
        Many("pine1.png", -14, Depth.Behind, 0, 6, 12.4f, 85.5f); Many("pine2.png", -13, Depth.Behind, 0, 14.6f, 95); Many("tree2.png", -15, Depth.Behind, 2, 41, 46.8f); Many("fern1.png", 3, Depth.Behind, 0, 8.6f, 11.3f, 16.2f, 90); Many("bush2.png", 1, Depth.Behind, 4, 73, 78.3f); Many("pine1.png", -14, Depth.Behind, 4, 48.2f, 53.5f, 75.4f);
    }

    const string Wood = """
    .....................................................................................................HHHHHHHHH
    .....................................................................................................HHHHHHHHH
    .....................................................................................................HHHHHHHHH
    ..T..................................................................................................HHHHHHHHH
    ####.................................................................................................HHHHHHHHH
    #####................................................................................................HHHHHHHHH
    #####................................................................................................HHHHHHHHH
    ###..................................................................................................HHHHHHHHH
    ###...............................................***..........*.....................................HHHHHHHHH
    ###..............................................=====......................m........................HHHHHHHHH
    ###...............................*...............................*..................................HHHHHHHHH
    ###..............................*.*.........................*...B...................................HHHHHHHHH
    ###.............................................v...s.T.....v....##.....T.B..Y.......................HHHHHHHHH
    ###............................................#########....##...##....########\........................HHHHHH
    ###.......................T..!B.......Y.P..!BT.#########....##...##....#########\.......................HHHHHH
    ###.................v.ab#########...####################....##...##....##########\......................HHHHHH
    ###.B..@..T..!.v.ab##############...##############################################\Dv.U..P.!i.Q.........HHHHHH
    #################################...#############################################################....HHHHHHHHH
    #################################...#############################################################.*..HHHHHHHHH
    #################################^^^#############################################################....HHHHHHHHH
    #################################################################################################==..HHHHHHHHH
    #################################################################################################..*.HHHHHHHHH
    #################################################################################################....HHHHHHHHH
    #################################################################################################..==HHHHHHHHH
    #################################################################################################....HHHHHHHHH
    """;

    const string Halls = """
    SSSSSSS....SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS....SSSSSSSSSSS
    SSSSSSS....SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS....SSSSSSSSSSS
    SSSSSSS....SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS....SSSSSSSSSSS
    SSSSSSS....SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS....SSSSSSSSSSS
    SSSSSSS....SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS............................SSSSSSSSSSS
    SSSSSSS==..SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS.................................SSSSSSSSSSS
    SSSSSSS....SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS................*................SSSSSSSSSSS
    SSSS................................SSSSSS.................................SSSSSSSSSSS
    SSSS................................SSSSSS...........m...........I.C.!x....SSSSSSSSSSS
    SSSS.....==.........................SSSSSS......................SSSSSSSSSSSSSSSSSSSSSS
    SSSS....................*...........SSSSSS......................SSSSSSSSSSSSSSSSSSSSSS
    SSSS..................*...*.........SSSSSS.........*............SSSSSSSSSSSSSSSSSSSSSS
    SSSS..................................................3.........SSSSSSSSSSSSSSSSSSSSSS
    SSSS............................................................SSSSSSSSSSSSSSSSSSSSSS
    SSSS............................................................SSSSSSSSSSSSSSSSSSSSSS
    SSSS.Ix.....Io.s!..1.........I.s.x.o..*.*..P.x..................SSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSS..........SSSSSSSSSSSSSSSSSSS.................SSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSS..........SSSSSSSSSSSSSSSSSSS..2..........m...SSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSS^^^^^^^^^^SSSSSSSSSSSSSSSSSSS==...............SSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS.................SSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS.....................SSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS==...........===.....SSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS.....................SSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS.x..............oo.***SSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS..............SSSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS..............SSSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS
    SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS
    """;

    const string Shaft = """
    HHHHHHHHH
    HHHHHHHHH
    HHHHHHHHH
    HHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH...*HHHHHHHHHHH
    HHHHHHHHH*...HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHH..........HHHHHHHHHHH
    HHH..........HHHHHHHHHHH
    HHH..........HHHHHHHHHHH
    HHH**s.......HHHHHHHHHHH
    HHHHHHHHH...*HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH*...HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH..........HHHHH
    HHHHHHHHH..........HHHHH
    HHHHHHHHH..........HHHHH
    HHHHHHHHH......P.x.HHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH*...HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH...*HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH*...HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    HHHHHHHHH....HHHHHHHHHHH
    """;

    const string Heights = """
    .
    .
    .
    .
    ......................................................................................HHHH
    ......................................................................................HHHH
    ......................................................................................HHHH
    ......................................................................................HHHH
    ......................................................................................HHHH
    ......................................................................................HHHH
    ......................................................................................HHHH
    .........................................................................G............HHHH
    .......................................................................=====..........HHHH
    ......................................................................................HHHH
    .................................................*....................................HHHH
    ...............................................*...*.............====.........====....HHHH
    ......................................................................................HHHH
    ......................................................................................HHHH
    ......................................*....i...........P.I..j..G.........K........G...HHHH
    ..........................................HHHH.......HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    .....................................*....HHHH.......HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    ..................................m.......HHHH.......HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    ..........................*.*.......*................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    ........................*............................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    .....................................................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    .................................P...O...............HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    ............~...s..X.!........HHHHHHHHH..............HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    ........~......HHHHHHHH.......HHHHHHHHH..............HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    ....~..........HHHHHHHH.......HHHHHHHHH..............HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH.............HHHHHHHH.......HHHHHHHHH..............HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH.............HHHHHHHH.......HHHHHHHHH..............HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH.............HHHHHHHH.......HHHHHHHHH..............HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH.............HHHHHHHH.......HHHHHHHHH..............HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH.............HHHHHHHH.........HHHHH................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH.............HHHHHHHH.........HHHHH................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...............HHHH...........HHHHH................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...............HHHH...........HHHHH................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...............HHHH................................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...............HHHH................................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...................................................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...................................................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...................................................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...................................................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...................................................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    HH...................................................HHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHHH
    """;
}

/// <summary>Moonlight that falls through a window and shows the dust in the air.</summary>
sealed class Beam : FlatPart
{
    public Beam() { Depth = Depth.Behind; Order = 8; }
    protected override void Show() { for (int i = 0; i < 3; ++i) { float k = .8f + .2f * MathF.Sin((float)Time.Now * .7f + i * 2 + Position.X); Flat.Box(new Vector2(Position.X - .55f + i * .55f + 1.75f, Position.Y - .4f), new(.42f, 7.6f), new Color(.42f, .60f, 1, .13f * k), Depth, Order, 0, 0, new Color(.42f, .60f, 1, 0), 28); } }
}
