# Guide

Everything you need to make a game. `ara guide` prints the beginning and the list of topics, `ara guide sea` one of them, so nobody has to read it all at once. [API.md](API.md) lists every type and method: `ara api Vehicle` searches it.

```sh
ara new MyGame                  # or: --from blank | start | bastion | works | coast | wilds | breach | void | splash | ember | burrow | museum | foundry
cd MyGame
ara edit                        # the editor. F5 plays, Esc comes back
ara run                         # only the game
ara shot . out.png --at 2       # a picture after two seconds, no window needed
```

A game is a folder with C# files, `Assets/` for models, sounds and scenes, and `Shaders/` for your own surfaces. There is no project setup beyond that. Save a `.cs` file while the editor is open and it rebuilds and comes back to where you were. The editor can also build without code: add nodes, components, land, roads and materials from its menus (Shift+A), and Ctrl+K finds every command.

## The whole idea

```csharp
return App.Run(args, "My Game", () =>
{
    World.Weather = Weather.Clear;
    World.Sun(heading: 130, height: 40);
    World.Ground(200, Surfaces.Ground(Scan.Grass));
    World.Box(at: new(0, 1, 4), size: new(2, 2, 2), Surfaces.Brick(), BodyKind.Dynamic);
    World.Spawn<Player>(new(0, 0, 0));
});

public sealed class Player : Component
{
    [Range(1, 10)] public float Jump = 2;
    public override void Start() { Node.Add<Character>().JumpHeight = Jump; Node.Add<FirstPerson>(); }
    public override void Tick() { if (Input.Pressed(Key.F)) Fx.Explosion(Position + Node.Forward * 8); }
    public override void Draw() => Ui.Text("Press F", 40, 40, 24);
}
```

A `Node` has a name, a place and children. A `Component` gives it behaviour. All types of the engine are in the namespace `Ara`: write `Ara.Look` where something of your own hides the name. Public fields of a component show up in the editor and are saved in scene files; `[Range]`, `[Section]`, `[Menu]` and `[Hide]` arrange them, and the `///` comment becomes the tooltip.

| Override | When |
|---|---|
| `Start` | Once, before the first `Tick`. All fields are set. |
| `Tick` | Game logic, exactly 60 times a second, whatever the frame rate. |
| `LateTick` | After physics moved everything. |
| `Frame`, `LateFrame` | Every drawn frame. Only for what is purely visual. `LateFrame` is for cameras that follow. |
| `Draw` | The interface, with `Ui` and `Hud`. |
| `Touch(Contact)`, `Leave(Contact)` | Solids that meet, zones that are entered. |
| `Apply` | A field changed, in the editor or by code that calls `Changed()`. |
| `Guide` | Lines from `Sketch` while selected in the editor. |
| `Stop` | The component goes away. |

Movement between ticks is smoothed for you. Use `Node.Teleport` when something should jump. `After`, `Every` and `Tween` on a component do things later and stop when it goes away. `App.Restart()` starts the program over.

What happens step by step reads that way with `Begin`:

```csharp
IEnumerable<Wait> Ambush()
{
    Radio.Say("Quiet. Something moves.");
    yield return 2f;                                             // two seconds of game time
    yield return Wait.Tween(1.5f, t => gate.Angles = new(0, 90 * t, 0));
    foreach (var place in places) { Spawn(place); yield return .4f; }
    yield return Wait.Until(() => Raider.All.Count == 0);        // as long as it takes
    yield return Wait.For(Reward());                             // another one, to its end
}
public override void Start() => Begin(Ambush());                 // or var s = Begin(…), then s.Running, s.Stop()
```

It ends with the component and stands still while that is off. `World.Begin` does the same without one.

**Units and axes.** Metres, kilograms, seconds, degrees. Y is up, +Z is forward and north, +X is right. Positive pitch looks down, positive yaw turns right. Models should face +Z. Colours are sRGB like in design tools: `"#e8742a"`, `new Color(.9f, .4f, .1f)`.

## Making a place

**Land.** `World.Terrain(size, cells, (x, z) => height)` makes a landscape that is solid and drawn up to the horizon. `erode: 1` carves it with rain. `land.On(x, z)` is a point on it. `Level` cuts a road or a building plot into it, `Paint` puts paths on it. `World.Meadow()` and `World.Forest()` cover it; a `Scatter` with your own `Crop`s covers it with anything. `Road` and `River` follow the `Spline` on their node and shape the land themselves.

**Sky and light.** `World.Weather` holds sky, clouds, fog, wind, rain, snow and the sea. Assign a preset (`Clear Overcast Drizzle Storm Winter Mist Indoors`) or set single fields; `World.ChangeWeather(target, seconds)` blends. `World.Sun` stands still, `World.Day(hour, minutes)` moves. `World.Lamp`, or a `Light` component for spots and panels. Light that bounces off walls, and reflections, need no setup: on High and Ultra rays follow it from every pixel, so a red wall tints the floor beside it, corners and the shade under a table are as dark as they should be, and a closed room is lit by its window alone. Nothing is baked. Model the window, the lamp and the thing that throws the shade, and leave out painted shadows and hidden fill lights.

**Clouds.** `Weather.Clouds` is how much of the sky they fill. They are solid: lit through by the sun, throwing shadows, seen in water and glass, and you can fly around and through them, `CloudBase` metres up. `CloudHeight` goes from flat rags (0) over fair-weather heaps (.5) to towers (1), `HighClouds` adds thin ice far above. From .9 on the cover closes to a grey sky. A low sun behind them (`World.Sun(heading, 6)`) is the most dramatic light there is.

**What shiny things mirror.** Metal, lacquer, chrome and polished floors show what stands around them, off the screen and behind the camera too, on every quality and every card: a few rays a frame keep a picture of the surroundings, which costs about .2 ms on a laptop, .6 without ray tracing. So give metal a real `Metalness` and a low `Roughness` and it looks like metal. Medium adds sharp reflections of what is on the screen. High follows a ray from every shiny place, so a cup stands on its own reflection, and Ultra follows twice as many. A `Probe` keeps a sharper picture of a room or a hangar than that one. A `Mirror` is for a perfect picture you look into.

**The sea.** `Weather.Ocean`, `SeaLevel` and `WaveHeight`, in metres from trough to crest: .3 is a calm day, 1 a fresh wind, 3 a storm. Longer waves, ripples and whitecaps follow from that. `WaterLoss` says how fast red, green and blue are lost with depth, so it decides how clear the water is, and `WaterColor` how deep water looks. `Floats` lets a body swim, `Boat` sails, `Dry` keeps the water out of a hull.

**Lakes and pools.** A `Lake` is still water at the height of its node. On a terrain it digs its own bed with a shore, stones and reeds; with `Square` it fills the pool, tank or cellar you built. Move the node and the water rises. `Water` answers for the sea, rivers and lakes alike: `Water.Height(x, z)`, `Water.Over(point)` for metres of water above it, `Water.Flow`. A `Character` swims by itself where it cannot stand: it dives when `Wish` points down, climbs out over low edges, and says so with `Swimming` and `Deep`. Both player rigs steer that already; `Swims = false` turns it off.

**Liquids that move.** A `Liquid` is a box in which liquid falls, splashes and runs around everything solid: `World.Spawn("Basin", at).Add<Liquid>(l => { l.Size = new(8, 3, 5); l.Level = 1; })`, with the node in the middle of its floor. `Fill`, `Pour` and a `Spout` bring more, `Drain` lets it out, and `LitresIn(Bounds.Around(at, size))` tells whether a bucket is full. Take a wall away and it runs through the gap; glass and sheet metal hold it too, however thin. A channel wants at least five cells across and a slope of 5 to 10 %. What is lighter floats and drifts, people swim in it, blasts throw it, and `Water` answers for it as for a lake. `l.Lava()`, `Oil`, `Slime`, `Blood` and `Mud` turn it into something else; every colour, thickness and glow has a property. `Cell` is the size of the finest wave: half of it means eight times the drops. A pool with 150,000 drops costs about 7 ms at 1080p on an integrated chip, so keep the box as small as the place where something happens, and use a `Lake` or the sea for the rest.

**Smoke and fire that move.** `Fx.Blaze(at, height)` is a fire, `Fx.Plume(at, width, color)` smoke or, in white, steam, and `Fx.Fireball(at, radius)` swells, rolls up and turns to smoke. They are simulated, not films: they lick around what stands above them, gather under a ceiling, pour out of a door, drift with the wind, give light and cast shadows. All three return the `Gas`, a box with everything to turn: `Cool` (less makes taller flames), `Soot`, `Rise`, `Curl`, `Thick`, `Color`, `Flame`. For a room on fire make one `Gas` as large as the room, `World.Spawn("Smoke", at).Add<Gas>(g => { g.Fire(); g.Size = new(8, 5, 8); })`, and put a `Vent` wherever it burns; `Smoke`, `Steam`, `Mist` and `Poison` set it up for other things, and the last two creep down stairs. `Puff`, `Burst` and `Push` do it by hand. A fire of 1.6 m costs about 2 ms at 1080p on an integrated chip. For a dozen of them, or far away, `Fx.Fire`, `Fx.SmokeColumn` and `Fx.Explosion` play films and cost next to nothing.

**Space, or any other sky.** `Weather.Space` with `World.Planet(at, radius, Surfaces.Planet(…))` for planets and moons, and `Physics.Gravity = default`. `Weather.Dome` puts any material around the world in place of the sky. `MeshView.Sky` marks something far away as part of it, so it shows in reflections.

**Things.** `World.Show(mesh, material, at)`, with a `BodyKind` to make it solid. Meshes come from `Mesh.Box`, `RoundBox`, `Rock`…, from `Mesh.Build(b => …)` with a `MeshBuilder` (`b.Part(material)`, `b.Tint` and `b.Place` count for what is added after them), from `Flora`, from outlines with `MeshBuilder.Loft` for hulls and fuselages, or from a file: `World.Model("Models/car.glb", at)`. GLB, glTF, FBX and OBJ load directly. A `Swarm` draws thousands of copies that each move, such as rubble, birds or bullets. A mesh you built goes from memory by itself once nothing holds or shows it, so a world may build and drop pieces for hours. `World.Clear()` empties everything before the next level.

**A library of free models**, about 520 scanned things, 128 people and 17 animals, is one command away: `ara find old chair` lists what fits with its size and weight, `ara find old chair a.png` shows what it looks like, and `ara get MODEL` adds one to the game with its licence noted. The Library tab of the editor is the same with the mouse: click a picture and it stands in the scene, or drag a surface onto a thing.

**870 scanned surfaces**, also free for every use, come the same way: `ara find surface mossy brick a.png` and `ara get mossy_brick`. Then `Surfaces.Scanned(Scan.Load("Surfaces/mossy_brick"))` in code or `"Surfaces/mossy_brick.mat"` in a scene. They know how many metres they cover. `relief: .02f` gives them real depth, `natural: true` hides the repeat on grounds and rocks, and `tint` gives another colour. `ara show Surfaces/mossy_brick a.png` shows any of them as a wall, a floor and a ball.

**A surface from one photo.** `ara surface photo.jpg OldWall a.png --metres 1.5` grows a picture without seams from any photo taken straight on, also one you had an image model draw, and works out its relief, gloss and the shade in its joints. Rows of bricks and planks stay whole. Look at the picture: when light parts should lie deep give `--relief -.01`, when it is too bumpy a smaller number, when a spot repeats another `--seed`. In code it is `Scan.Grow("photo.jpg", "OldWall", metres: 1.5f)`, which does its work once and is a file from then on.

**Materials.** `Surfaces` has ready ones that stay sharp up close: `Concrete Brick Wood Shingles Thatch Plaster Wallpaper Marble Metal Paint Asphalt Cobbles Tiles Facade Panels Rock Ground Scanned CarPaint Lava Ice Fabric…`. `Scan` has 34 photographed grounds, rocks and walls, and hundreds more are one command away, see above. Or `new Material(color, roughness, metalness)` with your own maps.

**Scenes.** Everything you can build in code you can also place in the editor and save as a `.scene` file: `World.Load("Level1.scene")`. `World.Place("Prefabs/Crate.scene", at)` adds a scene as one node. A placed scene follows its file, also while the editor is open and another program writes it, and it keeps what you change in it: move its lid, give its lamp another colour, take a part away. The editor shows such values in blue, lists them, and puts them into the file for all copies or takes them back.

Scene files are easy to write by hand. Values left out are the usual ones, and `ara shot . a.png --scene Yard.scene` shows the result:

```json
{ "materials": { "#Flame": { "Glow": "#ffb35a", "GlowPower": 9 } },
  "nodes": [
    { "name": "Floor", "parts": { "MeshView": { "Mesh": "box 30 0.2 30" }, "Body": { "Kind": "Static" } } },
    { "name": "Lamp", "at": [0, 3, 0], "parts": { "MeshView": { "Mesh": "ball 0.2", "Material": "#Flame" }, "Light": { "Power": 60 } } },
    { "name": "Blue lantern", "at": [4, 1.3, 0], "prefab": "Lantern.scene",
      "changes": { "children": { "Lamp": { "parts": { "Light": { "Color": "#5a9cff" } } }, "Old hook": null } } } ] }
```

## Houses and rooms

![a shop from outside and inside](../docs/pictures/house.jpg)

`World.Building` builds a house from its floor plan: walls with thickness, floors, ceilings, skirting, door and window frames, glass, doors that work, lamps, and what people and shots bump into.

```csharp
var shop = World.Building(at, b =>
{
    b.Height = 3; b.Cornice = .08f; b.Rail = 1; b.Wall = Surfaces.Wallpaper("#7f8f7c", "#5d6f5e"); b.Lower = Surfaces.Wood(plank: .12f, length: -2, color: "#8a6a50");
    b.Outside = Surfaces.Brick("#8d4a38");
    b.Room("shop", 0, 0, 8, 6);                                              // the south-west corner, metres to the east and to the north
    b.Room("office", 8, 0, 4, 6, wall: Surfaces.Plaster("#d8d2c2"), floor: Surfaces.Tiles(.3f, second: "#33302c"));
    b.Door("shop", Side.South, 1.8f, 2.3f, kind: DoorKind.Double); b.Door("shop", "office").Locked = true;
    b.Window("shop", Side.South, 1.8f, at: 1.6f); b.Window("office", Side.East);
    b.Light("shop", 2, 1); b.Light("office", kind: FixtureKind.Tube, color: "#eef4ff");
});
var desk = World.Model("Models/desk.glb", shop.Place("office", ahead: .6f));   // a place in a room: -1 to 1 from wall to wall
var office = shop.Openings.First(o => o.Other == "office").Door;             // or keep what b.Door returned. Windows are openings too, without a Door
office.Key = who => who.Tags.Contains("office key");
shop.Switch(false, "office"); shop.Where(player.Position);                   // lamps off; the name of the room somebody is in
```

- Rooms that touch share the wall between them. `Gap` leaves a way through without a door, or takes the wall away, which makes a room with a corner. `y` puts a room higher, `Open` leaves out its ceiling. What does not fit says so with the numbers.
- A `Door` opens with E or X, away from whoever pushes it, and for walkers by itself; a `Locked` one makes them take another way. `Key`, `Tried`, `Automatic`, `Shuts` and `Open` are there for the rest, and a door works without a building too. The kinds are `Hinged Double Sliding Lift`.
- A `Fixture` is a lamp with its light: `Panel Tube Pendant Spot Bulb`. `Bright` 1 lights a room as people light theirs, .3 is gloomy, `Flicker` is a bad contact, `On` the switch.
- A light of your own needs about 5.5 × its distance to the floor squared as `Power` to light that floor: 22 at 2 m, 50 at 3 m, 550 at 10 m. A lamp with `Shadows` stays in its room.
- Daylight comes in through windows and doors and from wall to wall by itself. Walls let nothing through from .1 m on.

**A flashlight.** `player.Node.Add<Flashlight>()` puts one in the hand of whoever plays: a bright middle with a soft ring, shadows, a little behind the view, on and off with F. `Flicker` lets it fail, `Power` 45 suits a house and 150 a wood at night. Rain stays outside of whatever has a roof, so a storm can rage around a dark house, and no wind moves capes and curtains in a closed room. `games/museum` is a whole night with it.

**Signs.** `MeshBuilder.Letters("ANTIQUES", height: .5f, depth: .06f)` makes solid letters in any language, read from +Z. `Extrude(outline, depth, holes)` cuts a plate with holes in it.

## Digging and building

Every `Terrain` can be dug. Nothing has to be prepared, and land that nobody digs costs nothing.

```csharp
var copper = new Earth { Name = "Copper", Color = "#c8743c", Metal = .8f, Share = .03f, From = 6 };   // veins of it, 6 m down and deeper
land.Ores = [copper];
land.Caves = new() { Seed = 7, Count = 12 };                     // halls and tunnels, the same for the same seed

var got = land.Dig(hit.Point, 1.2f);                              // a ball of ground. got[copper] is cubic metres of it
land.Dig(Form.Tunnel(path, radius: 2, floor: 1).Rough(.3f));       // a tunnel to walk in, with uneven walls
land.Fill(Form.Box(at, new(4, .5f, 8)), Earth.Rock);              // a bridge
```

- `Form` is the shape: `Ball Box Capsule Cone Tunnel`, or `Of` with your own function. `Soften` rounds edges off, `Paint` turns ground into another kind. `Solid(point)`, `Depth(point)` and `KindAt(point)` say what is there, and `land.Height` knows about holes at once. Ground is seen and solid two ticks after the call.
- Bodies fall in, `Nav` finds ways through tunnels, plants over a hole disappear, footsteps and dust fit the ground. `Explosive.Crater` and the last argument of `Explosive.Blast` make explosions take ground along. `World.Dig(form)` digs whatever ground is there.
- Under ground it is dark. Only what comes in through openings lights a cave, so give the player a `Flashlight`. `Caves.Mouths` are the entrances, `Halls` the places for what you hide.
- `Grain` is how fine dug ground is, .5 m at first. Set it before the first digging. For small holes .35 is better, for large craters 1 is cheaper.

**Asteroids, islands, small planets.** `World.Asteroid(at, radius, seed)`, `World.Island` and `World.Planetoid` are pieces of ground of their own that are dug in the same way, wherever they are and however they are turned. `World.Volume(at, size, p => p.Length() - 10)` has any shape you can give as a distance. Set `Moves` when one travels. The seed gives a new shape, `Ores` run through it.

**Worlds of blocks.** `World.Blocks(seed)` is an endless world of cubes with hills, lakes, caves, ores and trees that grows around the camera.

```csharp
var ruby = new Block("Ruby") { Picture = "ruby.png", Color = "#d02040", Hard = 3 };           // or Paint = (u, v) => color, or any Material
var blocks = World.Blocks(7, column => { Blocks.Hills(column); column.Set(3, 20, 5, ruby); }, ruby);   // leave the function out for the usual world

if (blocks.Pick(eyes, forward, out var hit))                      // the block under the crosshair
{
    if (Input.Pressed(Key.Mouse1)) blocks.Break(hit.At);           // gives back what it was
    if (Input.Pressed(Key.Mouse2)) blocks.Place(hit, Block.Planks);
}
```

The function fills one column of 32 by 32 blocks at a time, on many threads, so it may only depend on the place and `column.Seed`. `Block.Usual` has 26 kinds. Blocks with `Glow` light what is around them. Water runs into what you open beside it. `Fill` builds a box, `Dig(form)` clears a shape, `Turned` tells you about every change. The world is solid around the camera; add other players to `Around`.

**Keeping it.** `land.Changes`, and the same on a `Volume` and on `Blocks`, is everything that was changed, in few bytes. Put it into your save and give it back to the same land. Over the network every player sees all digging by itself, also those who join later.

**In the editor** press B: dig, fill, soften and paint with the mouse on land, volumes and blocks. Ctrl+Z takes it back, and the scene saves it.

`games/burrow` is a whole game about it.

## Players and cameras

| Game | Put on the player | Camera |
|---|---|---|
| First person | `Character`, `FirstPerson` | comes with it |
| Third person | `Character`, `ThirdPerson`; with a sword also [`Fighter`](#close-combat) | comes with it |
| From above, strategy | `Walker` on units, `WorldMap`, `Shroud` | `MapCamera` |
| Side view | `Character`, or a `Body` with `Flat` | `SideCamera` |
| 2D, from the side | `Platformer`, see [2D games](#2d-games) | `FlatCamera` |
| 2D, from above | `TopDown` | `FlatCamera` |
| Driving | `Vehicle`, `Driver` | `Chase` |
| Boats, planes, spaceships | `Floats` + `Boat`, or `Flyer` (`Style` is `Plane`, `Hover` or `Ship`); `Player = true` | `Chase` |
| Anything else | your own code in `Tick` | a `Camera` you move in `LateFrame` |

**People, monsters and animals** come with the engine, in `engine/models/`:

![the figures by name](../docs/pictures/models.jpg)

Add an `Animator` and a `Gait` and they walk without sliding, whatever moves them. Everyone on two legs also knows: `idle look walk run crouch talk listen wave cheer clap sit work jump fall land ride gallop aim glide swim tread strike hurt die`. Animals have `idle graze walk trot run die`. `ara show knight` lists the bones, materials and movements of a model. `ara find doctor` knows about 120 more people and animals, and `ara get medical_female_02` adds one that moves just like these.

```csharp
var knight = World.Model("engine/models/knight.glb", at);
knight.Dye("#26447a");                                                     // team colours: the clothes of this copy, not its skin, steel or leather
knight.Dress("cloth", new Material("#26447a", .9f));                      // or another material for one part of it
knight.Hold(Arms.Sword()); knight.Strap(Arms.Shield("#26447a"));           // in the fist, on the arm; hands close around it
knight.Node.Add<Animator>().Overlay("strike", "Bip01 Spine1");           // strikes with the upper body while the legs go on
```

`Arms` makes swords, axes, spears, clubs, hammers, staffs, bows and shields. Your own mesh works the same way when its handle is at the origin with +Y out of the fist.

```csharp
var guard = World.Model("engine/models/guard.glb", at);              // S.W.A.T. on the vest. man, woman, elder, worker and scout are plain people
guard.Node.Add<Animator>(); guard.Node.Add<Gait>(); guard.Node.Add<Character>(); guard.Node.Add<Walker>();
guard.Node.Add<Health>(h => h.Team = 2); guard.Node.Add<Ragdoll>();     // falls over when its life runs out
guard.Node.Get<Walker>()!.Go(target);                                    // finds its own way
```

What follows a fixed way, such as a train, a patrol or a wave of attackers, needs no `Walker`: put a `Spline` in the level and a `Traveller` on each of them. It is far cheaper, `Aside` keeps them from walking in single file, and `Ahead(seconds)` says where one will be, for whoever shoots at it.

`Animator.Play` changes the movement, `Overlay` adds one on top, `Reach` puts a hand on something, `LookAt` turns the head, `Place` puts a hand somewhere and turns it. `Grip` holds an item with both hands: give it the `Item` and, for each hand, a `Hold` that says where the handle is, how it runs and how thick it is. Arms, wrists and fingers follow the item. `Nav.Path` and `Nav.Cover` answer where one can walk and hide. In the air, `Flyer.Steer` turns a ship towards a point and `Maths.Lead` says where to aim at something that moves.

**Input.** `Input.Bind("Reload", Pad.X, Key.R)` names a control; then `Input.Pressed("Reload")`. Players can change every named control in the settings. `Input.Move` and `Input.Look` work for keyboard, mouse and gamepad.

**Things to use.** `node.Add<Usable>(u => { u.Text = "Read the letter"; u.Used += who => ...; })` shows its text beside the key when a player looks at it from near by, and E or X raises `Used`. `Reach` is how near, `Hold` the seconds to hold the key, `Ready` when it can be used at all. It works with both player rigs; a rig of your own calls `Usable.Offer`. Doors have one already.

**The pointer.** `Ui.Mouse` is in interface units like everything in `Ui`. In a game seen from above, `land.Pick(Ui.Mouse, out var spot)` finds the point of the ground under it, `Physics.Ray(Camera.Ray(Ui.Mouse), …)` the thing, a `Ring` marks a place or a range on the ground, and `Hud.Life` draws the bar over somebody's head. `view.Behind = "#5a90ff"` on a `ModelView` or `MeshView` draws its silhouette in that colour wherever something hides it, so units stay in sight behind trees and walls. `MapCamera.Letters = false` leaves WASD, Q and E to the game's orders.

**Maps.** One component is a whole map: it photographs the land from above while the game loads, in clear weather by day, and draws it in a corner, and over the screen with M.

```csharp
World.Spawn("Map").Add<WorldMap>(m => { m.Target = hero.Node; m.Shown = 150; m.Round = m.Turns = true; });
shop.Node.Add<MapMark>(m => { m.Icon = "store"; m.Text = "Shop"; });      // Always keeps a goal at the edge of the small map, Turns makes it an arrow
map.Clicked += (at, button) => { if (button == Key.Mouse2) Send(at); };   // with a MapCamera a left click moves the view there by itself
```

`Cut = 2.4f` leaves out everything above that height: the floor plan of a house or a cave. `Size` around its node limits it to a part of the world, `Take()` photographs again after the land changed, `Image`, `At` and `Under` are there for a map of your own.

![a map, and fog of war](../docs/pictures/map.jpg)

**Fog of war.** `World.Spawn("Fog").Add<Shroud>(s => s.Team = 1)` darkens all land that team has not been to and dims what it does not see now, in the world and on the map. Everybody gets a `Sight` with a `Range`; whoever belongs to another team is only drawn while seen, buildings with `Stays` from then on. `Sees` and `Knows` answer for the rules, `Reveal` uncovers a place, `Memory` goes into a saved game. `MapCamera` listens near the ground it looks at, not up in the sky, so sounds keep their loudness; other cameras can set `Camera.Ears`.

## 2D games

```csharp
return App.Run(args, "Small wood", () =>
{
    var tiles = new Tileset { Image = "ground.png", Kinds = [new() { Name = "rock", Key = "#", Solid = Solid.Full, Tiles = [0, 1] }, new() { Name = "planks", Key = "=", Solid = Solid.Ledge, Tiles = [2] }] };
    Flat.Map(tiles, """
        ............===.........
        ..@................*....
        #######....#############
        """, (sign, at) =>
    {
        if (sign == '@') Flat.Camera(Flat.Sprite("hero.aseprite", at).Node.Add<Platformer>().Node);
        if (sign == '*') Flat.Lamp(at + new Vector2(0, 1), "#ffb35c");
    });
    Flat.Backdrop("hills.png", .8f); Flat.Motes(Air.Fireflies);
});
```

That runs, jumps, scrolls and is lit. The 2D world is the plane where Z is 0, X to the right and Y up, in metres; 16 pixels of art are one metre and the picture is 11.25 metres high, unless you say otherwise. As long as a `FlatCamera` is there it shows the 2D world and nothing of the 3D one. Everything else of the engine stays as it is: nodes, sound, interface, input, saving. `lantern` in `games/` is a complete game of this kind.

**Pictures.** `Flat.Sprite("coin.png@16x16", at)` cuts an image into frames; an `.aseprite` file is read as it is. Its tags are the movements, `Play("run")`, and what you write into a cel's user data is an event: `sprite.On("step", …)`. Movements that are not endless in Aseprite play once and hand back. `Spot("hand")` is where a slice is in this frame. Without Aseprite, `coin.json` beside `coin.png` does the same: `{ "size": [16, 16], "moves": { "spin": { "frames": [0, 1, 2, 3], "fps": 12 } } }`. `Fill` repeats a picture or stretches it with a border. `Flash`, `Squash`, `Outline` and `Tint` are there for hits and choices. Art with up to 48 pixels per metre stays sharp to the pixel however the camera moves; finer art counts as painted and is drawn smooth.

**What is in front** follows from `Depth`, from `Sky` to `Over`, and then from `Order`. For games seen from above set `ByHeight`: who stands lower is in front.

**Maps.** A map stores kinds of tiles, and a kind picks its picture by its neighbours: `Weave.Blob` for the 47 tiles of a full set, `Nine` for 3 by 3 with corners, `Sides` for 16, `Rules` for special places. `Above` lets grass grow on it. `Solid` has slopes and ledges that one can jump up through. `map.Set(x, y, "rock")` and `map.Get(at)` change and ask it while the game runs. `Shape` makes it isometric or hexagonal. `Flat.Map("level.tmj", thing => …)` reads a map from Tiled with its objects. In the editor, select the map and press B to paint: brush, rectangle, fill, pick, erase.

**Light.** Without a lamp everything is as bright as it was drawn. The first `Flat.Lamp` makes it night, and `Ambient` of the camera says how dark. Lamps throw soft shadows from solid tiles and from sprites with `Shadow`, and their light bounces. The relief that they bring out is found in the picture; a `hero_n.png` beside it, or a layer called `normal`, says it better. `hero_e.png`, or a layer called `glow`, shines by itself, lights what is near and blooms. `Shine.Cone` is a torch, `Shine.Everywhere` a moon. `Flat.Mist` and `Flat.Motes` put air between the layers, `Pool` is water that mirrors.

**The camera** follows with a free space in the middle, looks ahead, and stays inside the map or the `Room` that the target is in. `Camera.Shake(.4f)` works here too. `Retro` draws everything at the size of the art, so that turned sprites are pixels as well.

**Moving.** `Platformer` forgives: one can jump a moment after the edge and a moment before landing, and holding the button jumps higher. `Walls`, `AirJumps` and `Dashes` add moves, a `Shuttle` on a kinematic body carries people along. It plays `idle run jump fall land wall dash` when the sheet has them, and lets an attack of yours finish first. `TopDown` does the same with `walk-down walk-up walk-side`. For somebody who is not the player set `Player = false` and give a `Wish`. Crates and balls are a `Body` with `Flat = true`.

**Drawing with code.** `Flat.Draw`, `Box`, `Disc`, `Burst` and `Puff` in `Frame` show for one picture and cost next to nothing, so a thousand bullets need no nodes.

## Moving figures

An `Animator` alone makes a person stand idle: `World.Model("engine/models/man.glb", at).Add<Animator>()`. With `Gait` it is enough for whoever only walks about. The feet find stairs and slopes, stand still while they stand, and step around when the figure turns on the spot; the body leans into a turn. When a figure does more than that, say what it does and what leads from one to the other:

```csharp
var moves = new Moves();
moves.Any("stand", ("idle", 4), ("look", 1));                            // another one each time, idle four times as often
moves.Blend("go", "speed", ("walk", 1.5f), ("run", 4.6f));               // anything between walking and running; sideways and backwards too
moves.Once("hurt", "hurt", then: "stand");
moves.Go("stand", "go", "speed > .3"); moves.Go("go", "stand", "speed < .2", fade: .3f);
moves.Go("*", "hurt", "hit");                                            // * is from anywhere
moves.Layer("arms", "upper body", weight: "ready").State("aim", "aim");  // only the arms, as much as "ready" says
moves.On("strike", .4f, "blow");                                         // .4 seconds into the clip

var figure = guard.Node.Add<Animator>(a => a.Moves = moves); guard.Node.Add<Feet>();
figure["ready"] = .8f;                                                   // a value of your own
figure.Fire("hit");                                                      // something that happens once
figure.Moment += name => { if (name == "blow") Swing(); };
```

A `Moves` already knows `speed forward side up` in metres a second, `turn` in degrees a second, `grounded`, `swimming`, `time` in the state, and `done` for whether its clip is over. `Go` takes a C# condition as well, and `after: .8f` waits for that part of the clip. One `Moves` serves any number of figures. With clips of your own for going sideways, mix by two values: `Blend("go", "side", "forward", ("walk", 0, 1.5f), ("walk left", -1.5f, 0), …)`. `travel: true` lets the clip carry the figure along, for a roll or a climb. `additive: true` makes a layer that is added to what is below it, such as breathing hard.

`moves.Save("Guard.moves")` writes it to a file, and `Moves.Load` reads it. In the editor it opens in the Movements panel as a graph: double-click for a state, pull a way out of its right end to another one, click the way to say when. While the game runs, the panel shows what the selected figure does.

**Figures from elsewhere.** Any figure with a human skeleton uses the engine's movements as it is, whatever its bones are called and however long its legs are: `World.Model("Models/robot.glb", at)` with `Animator` and `Gait` walks. The other way round, `Model.Load("engine/models/knight.glb").AddClips("Models/dances.glb")` teaches a knight what somebody else can do.

**What hangs, swings.** Bones named like a tail, cape, skirt, ear, braid, strap or antenna swing by themselves on everything with a `Gait`. `Springs` sets it for other names: `Add<Springs>(s => s.List.Add(new() { Bones = "lantern", Stiffness = .8f }))`.

**Faces.** People blink and look about by themselves. `Get<Face>()!.Say("Who goes there?")` moves the mouth to the words, `Say(sound)` to a recording. `Mood` is calm, happy, sad, angry, afraid or surprised, `Smile` and `Brows` go from -1 to 1 on top of it, and `Eyes` is a place to look at. For somebody who talks with the player there is more under *People who talk*.

## Minds

Whoever is not the player gets a `Mind`: enemies, guards, companions, villagers. It knows what it has seen, heard and been told, and it has rules. The first rule that is so wins, sixty times a second:

```csharp
var raider = World.Model("engine/models/raider.glb", at).Node;
raider.Add<Health>(h => h.Team = 2); raider.Add<Fighter>(f => f.Weapon = Arms.Axe());
raider.Add<Mind>(m =>
{
    m.Band = "raiders";                                     // they tell each other what they see, and take turns
    m.When(x => x.Afraid).Flee();
    m.When(x => x.Sees).Fight();
    m.When(x => x.Lost).Search();                           // there is somebody, but where?
    m.When(x => x.Noise != null).Investigate();
    m.Otherwise.Patrol(gate, tower, well);
});
```

A `Mind` without rules does the same and idles where it stands, so `Add<Mind>()` alone is an enemy already. `Character`, `Walker` and `Senses` come with it. Other things it can do are `Idle`, `Guard`, `Chase`, `Shoot` (with a `Gun`, from cover to cover), `Follow(leader)` for a companion, and `Return`. People who idle talk with each other and use a `Pastime`, which marks a seat or a workplace.

| It knows | |
|---|---|
| `Enemy`, `Sees`, `Lost`, `Unseen` | whom it is after, and for how many seconds it has not seen them |
| `Last`, `Far` | where it believes they are, and how far that is |
| `Noise` | where it heard something. Steps, shots and explosions are heard by themselves, `Senses.Noise(at, reach)` is for everything else; walls halve it |
| `Hurt`, `Courage`, `Afraid` | wounds and fallen friends take courage away. `Bravery = 1` is never afraid |
| `Home`, `FromHome`, `FarFrom(node)` | |

`When` takes any condition, so your own fields work as well. What it does may be your own too, step by step, or tick by tick:

```csharp
m.When(x => x.Far > 12 && x.Sees).Do(ThrowStones).For(2).Rest(8);   // for at least 2 seconds, then not again for 8

IEnumerable<float> ThrowStones(Mind m)
{
    m.Halt(); m.Face(m.Enemy!.Node);
    yield return .4f;                                       // seconds until it goes on
    Throw(m.Last);
    if (new Place(m.Position, 12) { HiddenFrom = m.Last + Vector3.UnitY * 1.6f, For = m }.Find(out var spot)) { m.Go(spot, run: true); while (!m.There) yield return 0; }
}
```

`Place` finds a spot: hidden from here, in sight of that, so far from him, not taken by a friend. At most `Mind.AtOnce` of them (2) strike at the same one; the rest circle and wait. `Skill` from 0 to 1 is how often they block and evade, and how soon they strike again.

**Why does it do that?** Press F4 in the game, or add `--set Mind.Show=true` to a picture: over every mind stands what it does and because of which rule, with what it sees, where it believes its enemy is and where it is going. The same is there in words: `Wants`, `Why`, `Knows`, and `Story` for its last decisions. In `ara mcp`, `node` prints them.

Somebody who gave up, or who waits for their scene, is `Health.Ignored`: nobody looks for them or aims at them. Minds run on the machine that owns the node, everybody else sees what comes of it.

## Close combat

```csharp
var knight = World.Model("engine/models/knight.glb", at).Node;
knight.Add<ThirdPerson>(); knight.Add<Health>(h => h.Team = 1);
knight.Add<Fighter>(f => f.Shield = Arms.Shield("#26447a"));
```

That is a player who fights: chains of light and heavy attacks, a guard that throws a blow back when it comes up in time, a roll out of the way, and a lock that keeps an enemy in the picture. Mouse or shoulder buttons strike and block, Space or B rolls, Q or the right stick locks on. For everybody else a `Mind` uses the same `Fighter`, by the same rules.

A blow hits what the weapon passes through, not what is near. So a longer blade reaches further, a low sweep misses who jumps, and a pillar stops it. Change what it does with a list of attacks:

```csharp
ogre.Add<Fighter>(f =>
{
    f.Stance = Stance.Heavy; f.Weapon = Arms.Club(1.6f, true); f.Bulk = 3;            // light blows do not make it flinch
    f.Light = [new("sweep", 34, 2.6f), new("backsweep", 30, 2)];                      // movement, harm, weight
    f.Heavy = [new("smash", 44, 3) { Quake = 1.8f, Sure = true, Rest = 6 }];          // shakes the ground; no shield helps, so it glows before it comes
});
archer.Add<Fighter>(f => { f.Stance = Stance.Bow; f.Light = [new("loose", 15) { Before = "draw", Missile = Arms.Arrow(), Range = new(7, 34) }]; });
```

The movements are `slash backslash chop thrust cleave whirl finish` with one hand, `smash sweep backsweep leap` with two, and `taunt roar drink` for `Perform`. A weight of 1 makes a person flinch, 2.5 throws them on their back; for others it counts against their `Bulk`. Blocking and being hit wear down `Balance`, and who loses it reels and is open to a hard blow. `Struck`, `Met` and `Began` tell your game what happened. `Fighter.Blood` is off. `Glow` lets a blade shine.

A `Mind` on the player's own figure plays the game for them. That makes a good test: does the way through your level work, and can the last enemy be beaten?

## Films

A `Film` moves cameras, things, people, light and sound over time: a cutscene, an opening door, a lift. (Files such as MP4 are played by `Video`, see below.)

```csharp
new Film()
    .Shot(0, 4, new(-31, 1.5f, -99), new(-27, 10, -91), toward: new(0, 6, 0), fov: 46)       // from second 0 for 4 seconds
    .Shot(4, 3, new(2, 1.6f, -40), look: "Guard", fov: 20, focus: 9, aperture: 4)            // a cut to somebody, whom it follows
    .Move("Gate", (4, default), (6, new(0, 4, 0)))
    .Act("Guard", 4.5f, "wave", part: "right arm")
    .Say("Guard", 5, "Open the gate!")
    .Set("Lamp", "Light.Power", (0, 0), (1, 400))                                            // any number, colour or switch of any component
    .Black((0, 1), (1, 0)).Event(6, "open")
    .Play().On("open", () => gate.Open = true).Done += Begin;
```

Usually it is easier to make one in the Film panel of the editor and play the file with `Film.Play("intro.film")`. Fly the view to where a shot should be and press **Cut** for a new one or **Camera here** to go on with the last. Drag along the ruler to see any moment. While it records (R), whatever you move or change in the scene becomes part of the film at the time where the clock stands. K adds what is true now to the chosen track, C shows its curves, and Ctrl+Z takes anything back.

People in a film walk by themselves when the film moves them, and the game gets them back where the film leaves them. Holding Space, Enter, or A skips a film: everything still ends as if it had been seen, and every event still comes. `Film.Showing` is true meanwhile. A `Cinema` component plays a film on its node, with `Loop` for things that never stop, and `ara film . a.mp4` records it.

## Physics, damage, destruction

`Body` makes a node solid. It fits a shape to what the node looks like; add to `Shapes` for exact ones. `Joint` holds two together, `Zone` tells who is inside, `Physics.Ray`, `Sweep` and `Overlap` ask questions, `Layers` choose who meets whom.

- `Breakable` comes apart where it is hit. `Supported` falls when what holds it up is gone, so whole buildings come down.
- `Dents` bends metal where something hits it, `Loose` lets parts tear off. Only points of a mesh can move, so a large flat panel needs a few across it. `Cloth` for flags and curtains.
- `Health` + `Damage` for anything that can be hurt, `Gun` and `Explosive` for what hurts it. `Explosive.Blast(at, radius)` is the whole explosion: fire, sound, harm, broken walls.
- `Physics.Strike(hit, direction, speed, impulse)` is one blow against whatever a ray found.

`Fx` has the effects in one line each: `Explosion Smoke Dust Sparks Muzzle Tracer Impact Splash Fire Jet…`. They bring light and sound. Without gravity an `Explosion` is a flash and a shell instead of a fireball that rises. `Particles` and `Trail` make your own.

## Sound

```csharp
Sound.Play("Sounds/door", at);                                      // finds the file, picks one of several versions, fades with distance
radio.Effects = Effects.Radio;                                      // one SoundSource through a tin loudspeaker
Audio.Effects(Bus.Voices, new() { Echo = .4f, EchoTime = .3f });     // a whole group
static readonly Mix Dream = new() { World = new() { LowPass = 1500, Reverb = .4f }, [Bus.Music] = new() { Pitch = -3 } };
Dream.Blend(1, seconds: 2);                                         // everything sounds like that from now on. Blend(0) ends it
```

`ara sounds` lists what comes with the engine: weapons from sword to rifle, bells and horns, steps, hits, weather, animals, music, the interface. `SoundSource` stays on a node. Steps, knocks, breaking, rain, wind, thunder and engines play by themselves, chosen by what things are made of (`Material.Stuff`). Give a walking figure or animal `Steps`: it is heard, and leaves prints in snow, sand and bare earth (`Prints = false` for none).

Much happens without a word. Walls muffle what is behind them, and rays look for walls and roofs around the listener, so a cave rings and a field does not (`Audio.Room(size, wet)` decides it by hand, `Audio.Walls = false` lets everything through). Under water it gets dull, `PauseMenu` holds the game's sounds where they are, `Hud.Wounds` brings the heartbeat. Music makes room for voices and explosions; `Audio.Duck` adds pairs of your own. What stays loud for long is turned down, nothing ever clips, and the player chooses the range in the settings. There is room for 128 voices; with more, the quietest give way, and `Priority` counts for 6 dB a step. `Sound.Copies` limits one sound.

`Effects` has `LowPass HighPass Bass Middle Treble Squeeze Drive Pitch Echo Reverb Gain`. Put music on `Bus.Music` and speech on `Bus.Voices`, so the player's volumes reach them.

**Music that follows the game.** Sections are stacks of layers, all at the same speed:

```csharp
static readonly Song song = new(100) { ["calm"] = ["Music/pads.ogg", "Music/harp.ogg"], ["fight"] = ["Music/pads.ogg", "Music/drums.ogg", "Music/brass.ogg"] };
song.Play("calm"); song.Intensity = danger;                          // brings the layers in one after another
song.Go("fight");                                                    // on the next bar. When.Beat is sooner, When.End waits for the section
song.Sting("Music/found.ogg"); song.Beats += n => lamp.Pulse();
```

**Places.** An `AmbienceZone` is a box or a ball with a loop that fades into the next zone at its edge. `StraySounds` on the same node scatters drips, creaks or birds around the listener.

Nobody has to trust their ears: `Audio.Level(Bus.Music)` gives peak, loudness in LUFS and how much is being turned down, and in a test `Hear` in `core/tests/Sound.cs` shows how to measure tones and echoes.

## People who talk

A conversation is a text file that a writer can edit. `Assets/dialogue/runa.txt`:

```
Runa = Old Runa, #ffc873

== start
Runa (happy): So you are the one with the wing. | Good to see you again.
* Who are you?
  Runa: The one who keeps the lamps.
  -> start
+ [Coins >= 3] A lantern, please. -> sold
+ Farewell.

== sold
> Coins -= 3
> Lantern = true
Runa: Mind the wind.
```

A `*` choice is gone once it was taken, a `+` stays. `[…]` is a condition and `>` does something. After ` | ` stands what is said the next time.

```csharp
node.Add<Speaker>(s => { s.Called = "Runa"; s.Script = "dialogue/runa.txt"; });
runa.Talk(player);                       // Coins and Lantern are fields of what you hand over. Names nobody has are remembered in Dialogue.Memory
runa.Say("Over here!");                  // without a conversation
Subtitles.Show("", "[thunder]", at: place);
```

Letters type themselves, the lips move, the mood shows in the face, the camera comes close, and arrows, numbers, mouse and gamepad choose. Without a recording a voice of syllables speaks; end a line with `@voices/runa_01.ogg` to give it one (`voices/ar/runa_01.ogg` is taken in Arabic), or use `Say(text, recording)`. Mistakes in a file are reported with their line when it opens. `Portrait` shows a picture in place of the 3D face, `Dialogue.Interface = false` leaves the drawing to you. Who speaks out of sight gets an arrow beside the subtitle, and players choose its size. `games/wilds` has a whole one: walk up to old Runar.

## Videos

```csharp
Video.Show("videos/intro.mp4", () => title.Show(true));                                         // over the whole window. The game waits, a key pressed twice skips
World.Spawn<Video>(new(0, 2, 5), v => { v.File = "videos/news.mp4"; v.Loop = true; });            // on a panel in the world, heard from there
tv.Node.Add<Video>(v => { v.File = "videos/news.mp4"; v.On = VideoOn.Model; v.Surface = "Screen"; }); // on a material of a model
poster.GlowMap = video.Image;                                                                    // anywhere else, also Ui.Image
```

MP4 with H.264 pictures (8 bit, 4:2:0, not interlaced) and AAC sound; `ffmpeg -i in.mov -c:v libx264 -pix_fmt yuv420p -c:a aac out.mp4` makes one of anything. The processor decodes it on a thread of its own, so every graphics card shows it: a 1080p picture takes about 8 ms there, and 4K is too much for smaller machines. Subtitles lie beside it: `intro.srt`, `intro.ar.srt`. `Time` jumps, `Speed` changes the pace, `Playing` stops it, `Ended` tells. Patents on H.264 still run in some countries; the licence is free for small numbers of copies, so look at it before you sell a great many.

## Interface

Call `Ui` from `Draw`, every frame. The screen is always 1080 units high from the top left; `Ui.Width` is the width.

```csharp
public override void Draw()
{
    var panel = Ui.Screen.Middle(420, 260);
    Ui.Glass(panel, "#10141a99", radius: 12); var inside = panel.Shrink(28);
    Ui.Text("Paused", inside.CutTop(56), 40, font: Font.Bold);
    if (Ui.Button(inside.CutTop(48, gap: 12), "Carry on", strong: true)) Close();
}
```

Controls work with mouse, keyboard and gamepad: `Button Toggle Slider Choice Field Number Scroll`. `Ui.Theme` restyles all of them. `Hud` has a compass, crosshair, damage arcs, key prompts and marks in the world. Add a `PauseMenu` component to a node and Escape opens a menu with working picture, sound and control settings. A `Screen` component is the same `Ui` on a display inside the world.

`Save.Write("progress", myObject)` and `Save.Read<Progress>("progress")` keep any plain object.

## Languages

Write `T("Start")` where the game says something, and put a file per language into `Assets/languages`:

```
# ar.txt
Start = ابدأ
Hello, {0} = مرحبًا يا {0}
{0} coin | {0} coins = لا نقود | قطعة واحدة | قطعتان | {0} قطع | {0} قطعة | {0} قطعة
```

```csharp
Ui.Text(T("Hello, {0}", name), 80, 80, 40);
Ui.Text(T("{0} coin | {0} coins", purse), 80, 130, 28);          // every language has its own forms, Arabic six, Japanese one
```

Buttons, choices and other controls look their labels up by themselves. The first start takes the language of the computer, the settings offer all that have a file, and the engine's own menus speak twenty. A text without a translation shows as it is and is named in the log; `texts ar` in the console adds all that are missing to the file, for a translator to fill in. Save a file while the game runs and the change shows.

Letters come out right without your help: joined Arabic and Persian, marks, right to left with numbers and Latin names inside, line breaks in Chinese, Japanese and Thai. In a language that runs from the right the whole interface turns around, so lay out with `CutLeft` and `CutRight` and never think about it. What must stay, such as a map or a picture, goes into `using (Ui.AsIs(area))`. The large fonts for Arabic, Greek, Cyrillic, Chinese, Japanese and Korean are packed only when a language of the game needs them.

## Your own surfaces

A file `Shaders/Mossy.hlsl` with one function changes how a material looks, per pixel, in the main picture, in reflections and in bounced light:

```hlsl
void Surface(inout AraSurface s)
{
    float moss = saturate(Fbm(s.position * 2) * 4 - 1.8 + s.normal.y);   // more on top
    s.color = lerp(s.color, float3(.05, .11, .02), moss);                   // linear colours
    s.roughness = lerp(s.roughness, .95, moss);
}
```

Use it with `new Material(color, .7f) { Surface = "Mossy" }.With(0, new Vector4(…))`; the shader reads `Param(0)`. A `void Vertex(inout AraVertex v)` in the same file moves the mesh. It reloads when you save. Only in reflections and bounced light a new surface is plain at first: what the rays need compiles beside the running game, takes about 20 s, and is there at the next start.

Is part of the pattern slow and the same for every frame, like a sky or a planet? Give the file a `float4 Keep(float3 way)`: it runs once for every direction when the material changes, and `Kept(way)` reads the result in `Surface`. Set `Look = Look.Unlit` on materials that only glow, and they skip all lighting.

Fine bumps should fade out with distance or they sparkle. `Bumps(metres, slope)` says how much of a pattern of that size is still worth drawing, and turns the rest into roughness.

A surface of yours with the name of one of the engine's takes its place in your game. The files in `core/shaders/surfaces` are the examples to copy from, and `core/shaders/araSurface.hlsli` lists what is available.

## Places that look different

```csharp
World.Spawn<LookZone>(cellar, z => { z.Size = new(12, 4, 9); z.Exposure = 1.6f; z.Warmth = -.3f; z.Fog = .03f; z.Blend = 3; });
```

As the camera comes in over `Blend` metres, the picture turns into that of the zone, and back as it leaves. Only what you set changes: exposure, contrast, saturation, warmth, tints, a grading image, bloom, fog, ambient light and more. `Round` makes it a ball, and where zones overlap the higher `Priority` wins. In the editor it is under World.

## Picture and speed

`World.Picture` holds the quality settings. A window chooses a quality for the graphics card and keeps looking at the clock in the first minutes; players change it in the pause menu. Captures use High. `--quality low` shows what a small card draws, and `ARA_RAYS=0` before a command what one without ray tracing does: compute shaders follow the rays of the bounced light and of mirrors there, through the triangles of what stands within 100 m and of all that moves, figures too. So the picture is the same on every card; only `Shadows.RayTraced` and `Occlusion.RayTraced` need the hardware, and stand back for the usual ones. `World.Picture.Most` is how many million pixels are drawn at most, and larger screens are filled from those by the upscaler. `World.Picture.Exposure`, `Contrast`, `Saturation` and `Grade` on the weather set the look.

`--stats` on any command prints times per pass, or press F3 in a game. The first line in the log says what the start took and which components spent it. What costs most, in order: lamps with shadows, extra cameras (`Mirror`, `Portal`, `Camera.Into`), grass density, many different materials. Copies of the same mesh and material are drawn together, so thousands are fine. A crowd of 1000 people, each with a movement and a shadow of their own, takes 53 ms at High and 32 at Low on the small chip of the README's table; count 2 MB for each. Give trees a `Mesh.Impostor` or a `Crop.PictureFrom`. Use `World.Everything` and `World.All` once and keep the result rather than in every tick.

**As many triangles as you like.** Use scans and sculpts as they are: nothing to thin out, no normal maps to bake. From 10,000 triangles on, a model that does not bend is cut into clusters of about a hundred triangles, and every picture and shadow draws each part of it just as fine as can be seen from there. A thousand statues of 1.8 million triangles each take 44 ms at High on the small chip, 25 of them for the empty field with its sky; with ordinary lighter versions it would be 138. This needs a card with mesh shaders; others use the eight lighter versions that every model gets. People, animals, leaves with holes and whatever moves in the wind use those as well. The first start with a new model of that size takes a second or two longer, then the clusters lie in the cache, and `ara pack` puts them in the package. `ARA_CLUSTERS=0` before a command switches them off, to compare or when a driver draws them wrong.

**Taking a picture apart.** `ara frame . a.png --at 3 --size 1920x1080` is a frame debugger. It prints every pass of the renderer with its time on the graphics card, its draws and triangles, how often it drew over the average pixel (`over`), and what it wrote, and `a.png` shows what each one wrote, with its number. Then ask further: `--pass 77 b.png` saves everything that one pass wrote and names its shaders. `--pixel 960,540` tells what stands at that pixel, with its material, which lamps reach the place or what is in their way, and the value of the pixel after each pass that changed it: the first pass in which it is wrong is the one to look at, and `NOT A NUMBER` marks where a shader divided by zero. The times are the middle of five pictures from just before. A pass with a large `over` draws many things behind each other: leaves, smoke, grass. In the editor it is the panel Frame, where a click on the picture asks for that pixel. Agents have it as the tool `frame`.

In a window `--stats` also names every slow frame and what took the time, component by component: `A frame of 61 ms at 12.3 s: 48 for 1 ticks … Guard 44`. Hunt stutters with it. Images, sounds and models that a session loads while playing are written down in `.ara/cache/late.txt`, and the next start loads them behind the loading screen, so play once before you pack: the package carries the list.

Water has three prices. A `Lake` costs next to nothing. The sea draws waves to the horizon and costs a few milliseconds. `Look.Water` on a material of your own draws the scene behind it once more, for each picture in which it can be seen.

Measure one game at a time: two on the same graphics card halve each other's speed, and a build beside it makes stutters that are not yours.

## Playing together

One player hosts and plays along, up to seven others join: `Net.Host()`, `Net.Join("192.168.1.20")`, or pick from `Net.Nearby`, the games in the local network. Every machine runs the whole game. A node with a `Shared` component belongs to one player: that machine moves it and decides about it, and everyone else sees it a tenth of a second later, smoothly. Alone you own everything, so a game written this way also plays without a network and needs no second version.

```csharp
Net.Kind("Robot", n => { n.Add<Character>(); n.Add<Robot>(); n.Add<ThirdPerson>(); });   // how to make one, the same on every machine
Net.Spawn("Robot", at, owner: peer.Number, setup: n => n.Get<Robot>()!.Name = peer.Name); // now everyone has it

sealed class Robot : Component
{
    [Synced] public string Name = ""; [Synced] public int Hits;                 // the owner writes, all others read
    public override void Start() => Hear<Shove>((s, from) => { if (Mine && Near(s.At)) Fly(s.Way); });
    public override void Tick() { if (Mine && Input.Pressed(Key.F)) Net.Send(new Shove(Position, Node.Forward)); }
}
record struct Shove(Vector3 At, Vector3 Way);
```

- `Mine` on every component says whether this machine decides about it. `Net.Decides` is true for the host, and alone: put rounds, scores and monsters there. `[OwnerOnly]` on a component keeps it asleep everywhere else, which is right for input and for thinking.
- `[Synced]` fields and properties hold numbers, text, colours, vectors, enums, arrays, records, and references to shared nodes. Only what changed is sent. `Net.Send(record)` reaches everyone, yourself too, in order and exactly once; `Net.Send(record, to)` reaches one.
- `Shared` things in a level need no `Net.Spawn`: every machine loads the same level and they match by order. `Take()` makes one yours, such as a car you get into. `Stays` keeps it when its owner leaves.
- Health, shots, explosions and breaking walls are shared by the engine. So are the bodies, characters, cars, boats, aircraft and 2D heroes of nodes with `Shared`.
- Try it on one machine: start the game twice. `Net.Trouble = (.1f, .05f)` adds 100 ms and loses every twentieth packet. `Net.Traffic` counts bytes.
- Others must be able to reach the host's UDP port 7777. In one house or a virtual network that is so; over the internet the host opens the port in the router. There is no relay server and no protection against players who cheat with their own machine.

`games/splash` is a whole game made like this, with a menu that hosts, lists and joins.

## Several people at one screen

![two at one screen](../docs/pictures/seats.jpg)

Up to four can play at one window, each with their own part of it. Write the game for one player, then say how many there are and give each player's node a seat:

```csharp
Seats.Count = 2; Seats.Stacked = true;                                         // one above the other suits driving; without it they sit side by side
for (int i = 1; i <= Seats.Count; ++i) { var p = Player(Places[i]); p.Seat = i; } // everything below it, and all that its components make, belongs to this player
```

- In the code of a player's components, `Input` is what this one player does, `Camera.Main` and `Camera.Shake` are their camera, and `Ui.Width`, `Ui.Text` and `Camera.ToScreen` mean their part of the window. So `if (Input.Pressed("Jump"))` and a display in `Draw` need no change.
- The window is divided once each of them has a camera. Whoever is out still needs one, such as a view from afar. A camera without a seat and with a higher `Priority` takes the whole window: a menu, a film, the results.
- Code of nodes without a seat, such as the rules, hears all gamepads and draws over the whole window. `using (Seats.As(2))` does something as the second player.
- With fewer gamepads than people the first has the keyboard and mouse. Two without any gamepad share the keyboard: of every control's keys the first belongs to the one and the second to the other, so bind two: `Input.Bind("Shove", Pad.X, Key.Mouse1, Key.J)`. `Seats.Device(2)` says what somebody plays with, for the menu.
- Things of a player that are marked `Foreground` or `OnlyShadow`, such as the arms in a first person game, show only to them. Sounds are heard from whoever is nearest.
- Try it without gamepads: `--input "W@1-3,2:LY=1@1-3,2:PadA@2"` presses keys for the first and a second gamepad for the other.
- It works in 3D. 2D games show one picture to all. Weather, places that look different and water over the eyes follow the first player, and glass panels are not frosted.

It goes together with the network: `splash` takes two at one sofa into a game with others, `coast` lets four race. Start them with `here=2` to see it.

## The internet

```csharp
public override async void Start()
{
    var best = await Web.Json<Score[]>("https://example.com/scores", this);
    if (best != null) Show(best);                                                     // null: it failed, and the log says why
    face.Map = await Web.Texture("https://example.com/runa.png", this);                 // a copy stays here, for next time and for no connection
    var sent = await Web.Post("https://example.com/scores", new Score("Runa", 7), this);
    if (!sent.Ok) Say(sent.Error);                                                    // "example.com does not answer"
}
record Score(string PlayerName, int Points);                                          // playerName and player_name in the JSON both fit
```

Nothing holds up the game and nothing throws. With `this` at the end, whatever is still on its way ends with the component. `Web.Sound`, `Web.Text` and `Web.Download` (into a file, with progress) work alike, and `Web.Send(new(url) { Method = "PUT", Body = …, Headers = [("Authorization", token)], Timeout = 5 })` takes everything else.

`await` comes back to the main thread whatever you wait for, `Task.Delay` and .NET's own classes included, and an exception after it lands in the log. A key inside a game is no secret: anybody can read it out of the files.

## The editor

`ara edit` opens it. What it shows is what your code built, or a scene file, and both can be changed: a scene is saved with Ctrl+S, and what you move in a world built by code can be saved as a scene to load from then on. Save a C# file and the button **Use new code** brings the change in while the editor stays open. F5 plays, Esc gives the mouse back, F6 holds still, F7 goes on by one tick, F8 flies around in the running game.

- Hold the right mouse button and fly with WASD, Q and E, faster with Shift. Alt and drag goes around what is selected, F shows it, the wheel comes closer.
- W moves, E turns, R scales, X switches between the world's directions and its own, G switches the grid, and Ctrl does the opposite for a moment. End drops it on the ground, Shift+End lets it fall and settle as it would in the game, a whole heap of crates at once. Ctrl+D copies, Ctrl+G groups. Several things can be selected and changed at once.
- B shapes and paints a selected terrain or tile map: raise, smooth, flatten, paint grounds, plant.
- The menu of a component (its three dots) keeps its values as a preset of the game, `Assets/Presets/Health/Boss.json`, and gives them to others of its kind. Code does the same with `node.Add<Health>().Use("Boss")`.
- Below the view are **Assets** (drag them into the scene; the + makes scenes, materials, films, movements and scripts), the **Library** of free models, the **Console**, the **Profiler**, the **Film** panel and the **Movements** of figures. Ctrl+K finds every command, scene and node by name.
- `ara shot . a.png --edit --input "Click=Library@1"` takes a picture of the editor itself.

## Checking your work

Look at the game after every visual change. No window or display is needed.

```sh
ara shot . a.png --at 3 --input "W@0-3,Space@1.2,Mouse=4:0@1-2"    # hold W, jump, turn, then take the picture
ara shot . a.png --at 1,5,20 --stats                                # several moments, with timings. --sheet puts them on one picture
ara shot . a.png --at 1.2..2 --input "Space@1.2"                    # nine moments of a movement on one picture: does the jump look right?
ara shot . a.png --look Robot                                       # one thing, from where all of it can be seen: a node, a component, or x,y,z
ara shot . a.png --eye 0,+20,-40,25,0,60                            # x,y,z,pitch,yaw,fov: from anywhere. +20 is above the ground there
ara shot . a.png --at 4 --input "Click=Play@1,Click=Settings@2"      # click buttons by their names. Double= clicks twice
ara shot . a.png --at 4 --input "Click=960:540@3"                    # click the middle of the screen, which is 1080 units high. At= only points
ara shot . a.png --set Weather.Rain=1 --set Robot.Speed=6           # try a setting, or a value of every component of a kind, those that come later too
ara shot . a.png --set Boss.Health.Max=900                          # or only on the node called Boss
ara shot . a.png --set Quality=Low --set Exposure=1.4               # what belongs to the picture or the weather needs no more than its name
ara shot . a.png --do Night.Dawn                                    # call a static method of yours first, to begin at a moment
ara shot . a.png --bare                                             # without the interface
ara shot . a.png --quality low --size 1280x720
ara shot . a.png --truth                                            # and the same moment as light would paint it, see Is the light right?
ara shot . a.png --at 3 --noise                                     # and how much grain and flicker it has, see Is the picture clean?
ara show . Models/car/car.gltf a.png                                # a model from four sides, on squares of a metre: size, front, names of its parts
ara film . a.mp4 --seconds 10                                       # with sound
ara hear . a.wav --at 5 --seconds 20                                # sound without a picture: how loud, and what plays when, how far away
ara check . a.png                                                   # finds mistakes: in the air, twice, flickering, missing, cut off. a.png shows each
ara frame . a.png --at 3                                            # one picture pass by pass: times, triangles, and what each pass wrote. See Taking a picture apart
ara test .                                                          # runs the [Test] methods. ara test . Door,Lamp only those
```

Keys are called as in `Key`: `W Space Enter Escape Tab LeftShift F1 Mouse1`, and `PadA PadStart LX=1` on a gamepad. The names a game gave its controls with `Input.Bind` work as well: `--input "Fire@2-3,Reload@4"`. A game that begins with a title shows that title from everywhere, with `--eye` too: press `--input "Enter@.2"` as a player would, or call the method that starts it with `--do`.

A moment that takes minutes to play to, such as an ending, deserves a method that brings the game there: `static void Dawn() { ... }`, then `--do Night.Dawn`. Values go in brackets, `--do "Night.At(3, storm)"`, and a method of a component in the world works too.

**The console.** The key left of 1 opens it in every game: the log with its levels and a search, and commands with completion and history. One attribute adds your own, on static members or on those of a component:

```csharp
[Command("Gives coins")] static void Give(int coins, string to = "me") { … }        // give 50
[Command("Nothing hurts you", Cheat = true)] static bool God;                       // god    or    god off
```

`help` lists all, with `stats`, `speed .2`, `set weather.rain 1`, `fly` for a free camera, `go Harbour` and `restart` from the engine. In a shipped game players switch the console on in the settings; `Terminal.Allowed = false` takes it away, `Terminal.Cheats = false` turns cheats off and puts back what they changed, and `Terminal.Cheated` tells whether a record counts. `--command "give 50; god"` runs them at the start of a picture or a test.

**Is the light right?** `--truth` answers that without an opinion. It keeps the moment still and lets a path tracer light it, following 128 rays from every pixel from bounce to bounce, which takes about a minute. Beside `a.png` come `a-truth.png`, and `a-wrong.png`, which glows where an eye would notice a difference. The log says how large it is (FLIP: 0 is the same picture, .05 hard to tell apart, above .2 another mood) and how much of the light there should be the game has in dark, middle and bright places. A room that looks flat or a colour that seems off: see here whether the scene asks for it or the quick way of drawing it is to blame. It needs a card with ray tracing. Water, glass, smoke and flames lie over both pictures in the same way and are not judged. The rays do not see grass, and forests far away are flat pictures for them, so the ground of a meadow and under such trees comes out too bright there: trust the numbers for rooms, streets and rock more than for a meadow.

**Is the picture clean?** Bounced light, reflections and soft shadows are found with random rays, and what those leave uncertain shows as grain, spots or flicker, most of all while something moves. `--noise` measures it: it plays the same moment a second time with other random numbers, and whatever differs between the two is chance. The log says how strong it is in steps of 255 (below 1 nobody sees it, above 3 everybody does), how much of it changes from picture to picture, and where most of it is; `a-noise.png` shows that, four times as strong. Take a moment with movement, `--at 3 --input "W@0-4"`, for a still picture hides it. If a place stays noisy, the light there comes from something small and bright that few rays find: make a glowing thing a real `Lamp`, or give it a size.

**Sketches** show what the code thinks, from anywhere: `Sketch.Arrow(from, to)`, `Line Path Ring Ball Box Solid`, `Sketch.Text(at, "hungry")`, for some `seconds` or as long as they are drawn again. `Sketch.Watch("speed", speed)` writes a value into the corner with its curve. Shipped games leave them out; pictures show them with `--sketch`.

**What a player did** is kept: every game in a window writes its input to `.ara/last.play`, a few kilobytes a minute, and a shipped one beside its saves. `--replay last` plays it again to the tick, in a window (`ara run . --replay last`, which hands over at the end) or for pictures, films and sound: `ara shot . a.png --replay last --at -5` shows what was on the screen five seconds before it ended. So "I fell through the bridge" needs no description, and a player can send the file. A warning says when the game went another way, because its code changed or something in it depends on more than its input.

Words after the options reach the game as `App.Arguments`: let `level=3` or `hour=19` start where you want to look. Pictures, films and tests begin without saved progress and settings and leave the player's own alone; `--saves` uses those.

```csharp
static class Tests
{
    [Test] static void TheDoorOpens()
    {
        World.Clear(); Level.Make(); var door = World.Find<Door>()!;
        door.Open(); App.Simulate(2);                  // two seconds of game time, at once
        Check.That(door.Angle > 80, "it swings wide");
    }
}
```

A test can press buttons too. `Input.Script("Click=Play@.2")` then `App.Simulate(1)` clicks the button of that name as a player would, menus included, without drawing anything; that catches a button that is missing, covered or off the screen, and says which ones there are. `Click=1700:980@.5` does the same at a place.

The same input gives the same game, tick for tick. Use `Rng.Game`, or an `Rng` with a seed, instead of `System.Random`.

**For an AI agent** `ara mcp` offers all of this as tools (`claude mcp add ara -- ara mcp`; new games bring a `.mcp.json`). Pictures come back as pictures. `play` keeps a game open without a window: `step` lets it go on with input and shows what it looks like then, `look` goes around in it while time stands still, `nodes` and `node` read what is in it, `change` tries values, `call` runs a method of yours or a line of the console, `hear` listens. An idea costs seconds that way, because nothing starts again. Write the code when it is right.

**The engine looks for mistakes too.** `ara check` plays three seconds, or up to `--at`, and then goes through the place: things that are twice in one spot, surfaces in one plane that will flicker, things that hang in the air, lie under the ground, stand on a slope with one side free or fell out of the world, large things without a body, a picture that is black or burnt out, undefined pixels, files and components that are named and do not exist, and texts that are cut, too small, off the screen or written over each other, in windows of three shapes. Each line says where and ends with an `--eye` from which it can be seen, and with `a.png` there is a picture of each. Faults are certain and make the command fail; what is listed under "Look at" is sometimes meant, like a lamp that floats by magic. Whatever moves may be in the air. The last line is the speed: what one tick takes of the 16.7 ms it has, which components take most, and what a picture takes. `--do` and `--scene` check other places than the first. In the editor the tab Check does the same for the open scene, and a click on a line goes there.

**Sound can be checked by eye.** `ara hear` plays the game without drawing it, much faster than it runs, and writes the sound, a picture `a.png` of its tones and loudness per group, and a list: every sound with its times, its distance and side, the loudness in LUFS (games aim at -23 to -16), moments the limiter had to hold back, and silences. A step that never plays or music that buries the voices shows there.

## Shipping

`ara pack` makes a folder and a zip that run on a PC without anything installed: shaders compiled, .NET inside, and only the engine models, sounds and scans that your code, scenes and materials name. `Assets/Loading.jpg` fills the screen while the game starts; long work in `Start` can report with `App.Loading("Growing trees", .4f)`. `--for windows` or `--for linux`; one machine can make both once the other library is built (`core/build.py --windows` on Linux). `icon.png` next to the project becomes the icon, or `icon.ico` with a drawing for every size on Windows. Third-party licences are copied along; keep `engine/licenses` in what you ship.

**Mods.** Every game takes them: a folder or a `.zip` in `mods`, beside the game or in its folder for saves (`Mods.Folder`), with files as in `Assets`. Where the game asks for one of the same name it gets the mod's, so a texture, a model, a sound, a scene, a language or a conversation changes without touching the game. `Assets.Files("levels", "*.scene")` lists what there is with everything mods bring, which is how players add levels. A `mod.json` with `title`, `about` and `by` introduces a mod, and the settings get a page with a switch for each. Mods hold no code. `ara run . --mod FOLDER` tries one while you make it.

## Things that surprise people

- The editor holds the game still and starts only what is made for looking at. Figures stand as their animation begins. `L` lights a dark level with a lamp that only the editor has. A component of yours that builds things in its `Start` takes part with `protected override bool InEditor => true;`. If nothing would be there or no light, the editor lets the whole game run for a third of a second and shows what it built.
- Set a component up in the callback, `Node.Add<Light>(l => l.Range = 30)`, so its `Start` sees the values. `World.Ready(component)` starts one at once when the next lines need it.
- `World.Model(path, at, scale)`: the third argument is the scale.
- A static thing with a `Body` does not move. Use `BodyKind.Kinematic` for doors and lifts, and move it in `Tick`.
- A lamp closer than about a metre to somebody, such as a lantern on a belt, needs `Shadows = true`, or it shines through them. The mesh of a lantern around its lamp needs `Shadows = false`, or its cap and posts cut the light into pieces. `Radius` is the size of the lamp itself, .05 m unless you say otherwise: what lies inside it, such as the bulb or the middle of a chandelier, throws no shadow, and the larger it is the softer the shadows get with distance. A large one also reaches around bumps and makes wide, soft highlights, which is what a lamp in a cave wants.
- `Surface` colours in shaders are linear. Colours in C# are sRGB.
- Only one `Light` of kind `Sun` drives the sky, and `World.Sun` asked again moves it. Below the horizon it gives no light.
- Every lamp shines ahead, along +Z of its node, also a panel (`LightKind.Area`). `Maths.Angles(90, 0)` points it at the floor. The larger the `Panel` or `Radius`, the softer its shadows get with distance.
- `--eye` looks from somewhere else, but what hangs on the player's camera, such as a torch, stays with the player.
- A scale of -1 mirrors a thing: `LocalScale = new(-1, 1, 1)` makes a left wheel of a right one. Text on it is mirrored too.
- In shaders `line` is a reserved word, and `?:` on vectors is written `select(condition, a, b)`.
- A class of yours with the name of an engine class wins inside your game. That is handy when you mean it, and puzzling when a `Tower` or a `Match` of yours and one of the engine's meet later: rename yours.
- Something looks wrong? `ara frame --pixel x,y` says why a pixel looks as it does. `--buffer colours` (or `normals`, `roughness`, `metal`, `light`) saves the same picture once more with only that, which tells whether a material or the light is to blame. `ao`, `gi`, `shadow`, `reflections`, `velocity`, `depth` and `hdr` are parts of the renderer; `gi` shows on the left the bounced light and on the right the same light from where a surface mirrors, `hdr` is the light before exposure and tone curve, written as `.dds` with 16 bit floats. The eye menu of the editor has the first five. `--flaws` reports pixels that are not a number, and `--validate` prints what Vulkan's checking layer complains about (for changes to the renderer or a shader).
- The examples in `games/` are short and complete. `bastion` is seen from above, with a map camera, building with the pointer and waves of attackers; `works` is a factory of integers with its picture beside it, thousands of moving things, undo and saving; `wilds` has land, villages, animals, riding, gliding and swimming; `breach` has guards, guns and buildings that fall; `coast` has cars, a road and rivals; `void` has ships, a fleet battle and planets; `splash` has rounds, robots that think and players over the network; `burrow` is about digging, with caves, light, warmth and a worm in the dark; `museum` is a house at night, with rooms, doors, a flashlight, clocks to wind and something that moves only unseen; `foundry` is about liquids, with iron that runs through gates into moulds, fire, steam and a surface of its own that glows; `lantern` is 2D, with lamps, a boss and art made by its own scripts; `ember` has sword fights, a companion, enemies with minds and a boss in two halves. Copy from them freely.
