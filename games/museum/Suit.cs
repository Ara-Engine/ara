/// <summary>A suit of armour. Most of them only stand there. The one that walks stops as soon as a part of it is seen, opens doors for itself, and is never in a hurry.</summary>
sealed class Suit : Component
{
    public static Suit Walking { get; private set; } = null!;
    /// <summary>The one that leaves its plinth.</summary>
    public bool Walks;
    /// <summary>It has left it.</summary>
    public bool Awake { get; set { field = value; still = 0; } }
    /// <summary>Somebody looks at it right now.</summary>
    public bool Seen { get; private set; }
    Animator moves = null!; Walker? walker; Character? body; float still = 1, unseen; bool met;

    /// <summary>One of them, on its feet at a place, with sword and shield.</summary>
    public static Suit Stand(Vector3 at, float yaw, Color cloth, bool walks = false)
    {
        var knight = World.Model("engine/models/knight.glb", at, 1.04f, Maths.Yaw(yaw)); knight.Dress("cloth", new Material(cloth, .95f)); knight.Hold(Arms.Sword()); knight.Strap(Arms.Shield(cloth, cross: "#8d8468")); knight.Node.Name = "Suit of armour"; knight.Node.Add<Animator>(a => { a.Clip = "idle"; a.Speed = 0; });
        var suit = knight.Node.Add<Suit>(s => s.Walks = walks); return walks ? Walking = suit : suit;
    }
    public override void Start()
    {
        moves = Get<Animator>()!; if (!Walks) { Node.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [Shape.Capsule(.3f, 1.8f).At(new(0, .9f, 0))]; }); return; }
        body = Node.Add<Character>(c => { c.Radius = .3f; c.Speed = 1.5f; c.Grip = 60; }); Node.Add<Gait>(); Node.Add<Steps>(s => { s.Sounds = "engine/sounds/step_metal"; s.Weight = 1.8f; }); walker = Node.Add<Walker>(w => w.Near = .5f);
    }
    public override void Tick()
    {
        if (!Walks || Guard.Me is not { } prey) return; var p = Position;
        Seen = Guard.Sees(p + Vector3.UnitY * 1.75f) || Guard.Sees(p + Vector3.UnitY * 1.1f) || Guard.Sees(p + Vector3.UnitY * .3f); unseen = Seen ? 0 : unseen + Time.Step;
        // It waits a moment after being looked at, so that one may blink. Each clock makes that moment shorter
        float wait = MathF.Max(.35f, 1.3f - Game.Wound * .2f); bool go = Awake && Game.Playing && unseen > wait; float away = Vector3.Distance(p, prey.Position);
        if (Seen && !met && Awake && away < 9 && Game.Playing) { met = true; Sound.Play("engine/sounds/quest_brass", .8f, .5f); Camera.Shake(.35f); Screens.Say("Look at it. As long as you look at it, it is only iron.", 6); }
        moves.Speed = go ? 1 : 0; body!.Speed = 1.45f + Game.Wound * .22f;
        if (go) { still = 0; walker!.Go(prey.Position); if (away < 1.15f) { Node.LookAt(prey.Position with { Y = p.Y }); Game.End(Stage.Caught); } } else if (still == 0) { still = 1; walker!.Halt(); body.Velocity = default; }
    }
}

/// <summary>Turns towards the guard whenever nobody looks: the stuffed animals, once two clocks run.</summary>
sealed class Stares : Component
{
    float unseen;
    public override void Tick()
    {
        if (!Game.Playing || Game.Wound < 2 || Guard.Me is not { } who) return; unseen = Guard.Sees(Position + Vector3.UnitY * .6f) ? 0 : unseen + Time.Step; if (unseen < 2.5f) return; unseen = 0;
        var to = who.Position - Position; float yaw = MathF.Atan2(to.X, to.Z) / Maths.Degrees; if (MathF.Abs(MathF.IEEERemainder(yaw - Node.Angles.Y, 360)) < 12) return; Node.Angles = new(0, yaw, 0); Foley.Step(Position, Stuff.Wood, 2, .7f);
    }
}
