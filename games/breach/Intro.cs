/// <summary>The film before the mission. Its shots are in Assets/intro.film: open it in the Film panel of the editor.</summary>
static class Intro
{
    /// <summary>Once is enough. "Again" starts with the mission.</summary>
    public static bool Seen;
    public static Cinema Play(Action then)
    {
        // The one whose eyes the player gets afterwards
        var scout = World.Spawn("Scout", Base.On(-31.4f, -124.9f), Maths.Yaw(38)); scout.Add<ModelView>(v => v.Model = Model.Load("engine/models/soldier.glb")); scout.Add<Animator>(a => a.Moves = Guard.Drill); scout.Add<Gait>(); Arms.Carry(scout);
        var film = Film.Play("intro.film"); film.Done += () => { Seen = true; scout.Destroy(); then(); }; return film;
    }
}
