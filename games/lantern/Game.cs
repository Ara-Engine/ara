return App.Run(args, "Lantern", () =>
{
    var map = World.Spawn("Map").Add<Tilemap>(m => m.Tiles = Kit.Ground);
    map.Write("""
    ##############......................................................
    ##########..........................................................
    #####...............................................................
    ##..................................................................
    #...................................................................
    #..................................===....................##########
    #.................###..............................ef#######HHHHHHHH
    #.........................===...................<SSSSSSSSSSHHHHHHHHH
    #................................SSS.........<SSSSSSSSSSSSHHHHHHHHHH
    #...........ab##cd............../###\......<SSSSSSSSSSSSSHHHHHHHHHHH
    ##.........#########........###########..SSSSSSSSSSSSSSSHHHHHHHHHHHH
    ####################^^^^####################SSSSSSSSSSSSHHHHHHHHHHHH
    ####################################################################
    ####################################################################
    """, null, -20, -4);
    var look = "#0b1836";
    var hero = Flat.Sprite("keeper.aseprite", new(-3, 2), Depth.Main).Node; hero.Name = "Keeper"; hero.Add<Platformer>(p => p.Size = new(.6f, 1.15f));
    Flat.Lamp(new(-2.4f, 2.8f), "#ffb35c", 8, 1.5f, l => { l.Node.Parent = hero; l.Flicker = .35f; });
    Flat.Camera(hero, setup: c => { c.Top = look; c.Bottom = "#5d86b4"; });
    Flat.Backdrop("stars.png", 1, 0); Flat.Backdrop("mountains.png", .92f, -1); Flat.Backdrop("woodfar.png", .8f, -2); Flat.Backdrop("woodmid.png", .6f, -2.6f); Flat.Backdrop("woodnear.png", .35f, -3);
    Flat.Sprite("tree1.png", new(-8, 0), Depth.Behind); Flat.Sprite("tree3.png", new(4, -1), Depth.Behind); Flat.Sprite("bush1.png", new(-6, 0), Depth.Behind); Flat.Sprite("post.png@24x48", new(1, 0), Depth.Behind);
    Flat.Mist("#7f9fd0", .3f); Flat.Motes(Air.Fireflies);
});
