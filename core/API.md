# API

Generated from the code by `core/tools/api`. Start with [GUIDE.md](GUIDE.md); this is the list to search. Components are marked, because those can sit on a node.

- App: Time Log TestAttribute Check App
- World: World
- Node: Node Component HideAttribute RangeAttribute SectionAttribute MenuAttribute
- Views: MeshView ModelView Attached LightKind Light Daylight Camera Probe Decal Ring
- Swarm: Swarm
- MeshBuilder: MeshBuilder
- Assets: Bounds Assets Texture Look Blend Material Mesh Model
- Arms: Arms
- Surfaces: Surfaces
- Scan: Scan
- Weather: Sky Weather Quality Tone Smoothing Occlusion Reflections Bounce Shadows Upscale Picture
- Storm: Lightning Wildlife
- Screens: Screen Mirror Portal
- Input: Key Pad Input
- Physics: Shape BodyKind Fit Layers Hit Contact Physics Body JointKind Joint Character Zone
- Rigs: FirstPerson ThirdPerson Gait Chase MapCamera SideCamera Orbit FreeCamera
- Hands: Hold Grip Held
- Lake: Lake
- Movers: Water Floats Dry Boat Flyer
- Ragdoll: Limb Ragdoll Fallen
- Combat: Damage Health Explosive Gun Trace Senses
- Vehicle: Drive Ground Wheel Vehicle Driver
- Driving: Pilot WheelFx EngineSound
- Nav: Nav Walker
- Terrain: Terrain
- Flora: Flora
- Scatter: Crop Scatter
- Spline: Spline AtEnd Traveller Sides River Road
- Fx: Fx Flicker Jet
- Particles: ParticleLook Particles Trail
- Destruction: Fracture Breakable Supported
- Dents: Dents Loose Pin Cloth
- Audio: Sound Voice Bus Comfort Level Audio SoundSource
- Foley: Stuff Foley Steps Knocks
- Ui: Rect Align Theme Act Ui
- Menu: Settings PauseMenu
- Hud: Hud
- Sketch: Sketch
- Net: Peer Found Net SyncedAttribute OwnerOnlyAttribute Shared
- Maths: Ease Maths Color Rng Noise
- Serial: Property Serial Save
- More: AmbienceZone StraySounds Animator Area BlockForm Block BlockHit BlockColumn Blocks Side RoomPlan Opening Lamps Building Caves Cinema Dialogue DoorKind Door FixtureKind Fixture Face Feet Bone TrackKind Cue Track Film Flashlight Depth FlatPart Flat Parallax Shine FlatLight Mist Pool FlatCamera Room Font Form Earth Haul Gas Vent Place Pastime Mind Texts Language Liquid Spout LookZone Stance Outcome Attack Fighter Effects Mix Mods Air Motes Document Motion State Link Moment Layer Moves Value Platformer TopDown Shuttle Preset Seats Wait Sequence When Song Speaker Subtitles Spring Springs Frame Move Sheet Fill Sprite CommandAttribute Terminal MapThing TileShape Solid Weave TileRule TileKind Tileset TileLayer Tilemap Usable VideoOn Video VolumeKind Volume Ask Answer Web Corner WorldMap MapMark Shroud Sight

## App

**static class Time** — The clock. Delta is the length of the current tick or frame, whichever is running.
- `static double Now` Seconds of game time.
- `static float Scale` 0 pauses the game, 0.2 is slow motion.
- `static float Blend` How far the drawn moment lies between the last two ticks.
- `static float Step; static float Delta; static long Tick; static long Frame`

**static class Log**
- `static void Info(object text)`
- `static void Warn(object text)`
- `static void Error(object text)`

**struct Log.Line**
- `new Log.Line(string Level, string Text, DateTime At)`
- `string Level; string Text; DateTime At`

**class TestAttribute** : Attribute — Mark a static method as a check for "ara test". Drive the game with App.Simulate and assert with Check.

**static class Check**
- `static void That(bool condition, string message)`
- `static void Near(float value, float expected, float tolerance, string what)`

**class Check.Failed** : Exception
- `new Check.Failed(string message)`

**static class App** — Starts a game: window, loop, shutdown, and the tools that capture and test it.
- `static string Root` Folder with Assets/ and Shaders/. The project itself while developing, the export folder in a shipped game.
- `static string DataRoot` Writable folder for saves, logs and settings of this game. Captures and tests get an empty one of their own, so they start the same everywhere and never touch what a player saved. The option --saves gives them the real one.
- `static bool Headless` True without a window: captures, films and tests.
- `static List<string> Arguments` Command line arguments the engine did not use itself.
- `static float FrameStep` Real seconds of this frame, also while the game is paused.
- `static bool ShowStats` Frame times and what takes them, in the corner. F3 switches it while developing.
- `static float FrameTime` Smoothed seconds per frame.
- `static string Profile` One line per render pass: name, CPU ms, GPU ms.
- `static bool MouseLook` Hide the pointer and read endless mouse motion, for looking around.
- `static string Title; static string AssetRoot; static string EngineRoot; static int Width; static int Height; static bool Editing; static int Failures; static App.FrameStats Stats; static string Adapter`
- `static void Tool(int width, int height)` For a program that is only interface, such as a tool or a launcher. Call it before Run with the size of the window. No world is drawn, one unit of Ui is one pixel on a screen at 100 percent, and while nobody does anything it draws nothing and costs nothing. Call Wake while something moves by itself.
- `static void Wake(float seconds = 0.5)` In a Tool: go on drawing for a while.
- `static int Run(string[] args, string title, Action start)` Run a game. Returns the exit code, so end Main with "return App.Run(...)".
- `static void Quit()` End the program after this frame. In the editor it only ends play.
- `static void Restart()` Begin again after this frame: everything is removed and the start of the program runs once more. Values in your own static fields stay.
- `static void Loading(string text = "Loading", float done = -1)` The loading screen: call it now and then while something takes long, with what is going on and how far it is from 0 to 1. The engine shows it by itself while a game starts. A picture called Loading.jpg or Loading.png in Assets fills the screen behind it.
- `static void Simulate(float seconds, bool draw = false)` Run game time forward without waiting for it. For tests and loading screens. Drawing takes most of the time and only matters for what a picture shows, such as App.Pixels.
- `static ReadOnlySpan<uint> Pixels(out int width, out int height)` The last picture that was drawn, for tests: row by row from the top, 0xAABBGGRR.
- `static int Flaws(out Vector2 where)` How many pixels of the last picture are undefined, which a shader that divides by zero causes, and where the first one is.
- `static void Window(int width, int height, bool fullscreen = false, bool vsync = true)` Size of the window. 0 leaves it as it is.

**struct App.FrameStats**
- `new App.FrameStats(float Cpu, float Gpu, float Update, float Render, int Objects, int Lights, int Bodies, int Voices, ulong Memory, ulong Budget)`
- `float Cpu; float Gpu; float Update; float Render; int Objects; int Lights; int Bodies; int Voices; ulong Memory; ulong Budget`

## World

**static class World** — Shortcuts that make a node with its parts in one call.
- `static Vector4[] ShaderValues` Global(0..31) in surface functions.
- `static string ScenePath` File the current scene came from.
- `static float SunHeight` How high the sun stands: 1 overhead, 0 on the horizon, below 0 at night.
- `static Weather Weather` The weather now. Assign a preset, or change single fields.
- `static bool Playing` False while the editor shows a scene that is not playing.
- `static Picture Picture; static IReadOnlyList<Node> Roots`
- `event Action<Component, Exception> Error` Everyone who throws in a callback. Shown in the log and the editor console.
- `static Blocks Blocks(int seed = 1, Action<BlockColumn> make = null, params Block[] more)` An endless world of blocks from a seed. make replaces how it looks: it gets one column of 32 by 32 blocks at a time, on many threads.
- `static Node Place(string prefab, Vector3 at = default, Quaternion? rotation = null, Node parent = null)` Add a scene file to the world as one node. Use it for anything that appears many times.
- `static Terrain Terrain(float size, int cells, Func<float, float, float> height, Material material = null, float erode = 0)` A landscape. height gets world x and z and returns metres. erode lets rain carve it, 1 is a normal amount; the result is kept on disk, so only the first start waits for it.
- `static Scatter Meadow(float height = 0.32, float distance = 70, float flowers = 0.4)` Grass that covers the terrain around the camera.
- `static Scatter Forest(float every = 7, float groves = 0.8, params Mesh[] trees)` A forest of one or more trees that covers the whole terrain in groves, up to the horizon.
- `static string Capture(IEnumerable<Node> only = null)` The whole scene, or some nodes, as text.
- `static bool Load(string path)` Replace the world with a scene file.
- `static List<Node> Restore(string text, bool settings, string from)` Build nodes from text made by Capture.
- `static Node Show(Mesh mesh, Material material = null, Vector3 at = default, Quaternion? rotation = null, BodyKind? body = null, string name = null)` A mesh in the world. Add a body to make it solid. Without a name it is called after the mesh, so Kit.Barrel makes a Barrel.
- `static Node Ground(float size = 200, Material material = null)` Level ground around the origin.
- `static Building Building(Vector3 at, Action<Building> plan)` Rooms from a floor plan, see Building.
- `static Light Sun(float heading = 130, float height = 45, float power = 9, Color? color = null)` The sun. Heading and height in degrees say where it stands in the sky. Below the horizon, with a height under 0, it gives no light. There is one: asking again moves it. In space, where there is no horizon, turn the node of the light that comes back.
- `static Node Planet(Vector3 at, float radius, Material surface = null, Color? air = null, float airHeight = 0.035)` A world far below or beyond, with its air. A camera has to see that far: Far is 5000 m unless you raise it.
- `static Daylight Day(float hour = 10, float minutes = 24)` A sun that moves. minutes is how long a day lasts in play, 0 stands still at the hour.
- `static Volume Asteroid(Vector3 at, float radius = 20, int seed = 1, params Earth[] ores)` A rock in space that can be dug.
- `static Volume Island(Vector3 at, float radius = 30, int seed = 1, params Earth[] ores)` An island in the sky: grass on top, rock below.
- `static Volume Planetoid(Vector3 at, float radius = 60, int seed = 1, params Earth[] ores)` A small planet with hills and snow on its peaks. Up is away from its middle.
- `static Volume Volume(Vector3 at, Vector3 size, Func<Vector3, float> shape)` Ground in a shape of your own: the function gets a point in local metres and returns how far outside it lies, less than 0 inside.
- `static Haul Dig(Form form)` Dig whatever ground is there: the terrain and every volume that the shape touches.
- `static void ChangeWeather(Weather target, float seconds)` Let the weather turn over some seconds.
- `static T Spawn<T>(Vector3 position = default, Action<T> setup = null)` Spawn a node that carries one component, set up in place.
- `static Node Find(string path)` Find by name, or by path such as "Player/Camera".
- `static T Find<T>()` The first living component of a type.
- `static IEnumerable<T> All<T>()` Every living component of a type, including derived types and interfaces, in creation order.
- `static void Clear()` Remove everything. Weather and picture settings stay.
- `static T Ready<T>(T component)` Start a component right here instead of at the next step, when the lines after this one already build on it.
- `static void After(float seconds, Action action, Node node = null)` Run something after some seconds of game time.
- `static Sequence Begin(IEnumerable<Wait> steps, Node node = null)` Let something happen step by step: a method that returns IEnumerable<Wait> and waits with "yield return". It begins at once, goes by game time and ends with the node. In a component call Begin, which also stands still while the component is off.
- `static void Tween(float seconds, Action<float> step, Ease ease = InOut, Action done = null)` Drive a value from 0 to 1 over some seconds.
- `static void Save(string path)`
- `static Node Box(Vector3 at, Vector3 size, Material material = null, BodyKind? body = 0)`
- `static Node Ball(Vector3 at, float radius, Material material = null, BodyKind? body = 2)`
- `static ModelView Model(string path, Vector3 at = default, float scale = 1, Quaternion? rotation = null)`
- `static Light Lamp(Vector3 at, Color color, float power = 40, float range = 12, bool shadows = false)`
- `static Camera Camera(Vector3 at, Vector3 lookAt, float fov = 60)`
- `static Node Spawn(string name = "Node", Vector3 position = default, Quaternion? rotation = null)`
- `static IEnumerable<Node> Tagged(string tag)`
- `static IEnumerable<Node> Everything()`
- `static void ResetClock()`

## Node

**class Node** — Anything in the world: a name, a place, children and the components that give it behaviour.
- `HashSet<string> Tags` Free-form labels for finding groups of nodes, such as "enemy".
- `Node Parent` The node it moves with, or null at the top level. Setting it keeps the place in the world.
- `bool Alive` False once destroyed. Keep references, but check this before using them later.
- `string Prefab` Path of the scene or prefab this node was made from.
- `bool Helper` Made by a component while running. Left out of scene files and of the editor's tree.
- `int Seat` Whose it is when several people play at one screen, see Seats: 1 to 4, 0 for nobody's. Everything below it belongs to the same player, unless it says otherwise.
- `bool Active` Inactive nodes neither run nor render, and neither do their children.
- `bool Mine` In a network game: it belongs to you, so your machine moves it and decides about it. True for everything without a Shared, and when you play alone.
- `Vector3 Angles` Pitch, yaw and roll in degrees, relative to the parent.
- `int Id; string Name; IReadOnlyList<Node> Children; IReadOnlyList<Component> Components; bool ActiveInWorld; Vector3 LocalPosition; Quaternion LocalRotation; Vector3 LocalScale; Vector3 Position; Quaternion Rotation; Matrix4x4 Matrix; Vector3 Forward; Vector3 Right; Vector3 Up; string Path`
- `void Teleport(Vector3 to, Quaternion? turn = null)` Move without the in-between frames that smooth normal motion.
- `Node SetParent(Node to, bool keepWorld = true)` Move under another node, or to the top level with null.
- `Node Spawn(string name = "Node", Vector3 local = default, Quaternion? turn = null)` A new node under this one, placed relative to it.
- `Node Find(string name)` Find a descendant by name.
- `T Add<T>()` Attach a component. It starts before the next tick, after you had a chance to set it up.
- `T Add<T>(Action<T> setup)` Add a component and set it up before it starts. Its Node can be used inside setup.
- `T Above<T>()` The nearest component of this type on this node or above it.
- `void Destroy()` Remove this node and everything under it.
- `void Destroy(float seconds)` Destroy after some seconds.
- `Vector3 ToWorld(Vector3 local)`
- `Vector3 ToLocal(Vector3 world)`
- `Node LookAt(Vector3 point)`
- `Component Add(Component c)`
- `T Get<T>()`
- `bool Has<T>(out T found)`
- `T Need<T>()`
- `IEnumerable<T> Below<T>()`
- `Node Tag(params string[] tags)`

**abstract class Component** — Behaviour for a node. Override what you need, public fields and properties appear in the editor and in scene files.
- `bool InEditor` Also start while editing. For components that build something visible, such as a fence along a line.
- `bool Mine` In a network game: its node belongs to you.
- `Node Node; bool Alive; bool Enabled; Vector3 Position; Quaternion Rotation`
- `virtual void Start()` Once, before the first Tick or Frame.
- `virtual void Tick()` Game logic, exactly 60 times per second. Time.Delta is 1/60.
- `virtual void LateTick()` After physics moved everything in this tick.
- `virtual void Frame()` Every drawn frame. For cameras, effects and anything purely visual.
- `virtual void LateFrame()` After every Frame. Cameras that follow something belong here.
- `virtual void Draw()` Draw the interface with the Hud class.
- `virtual void Guide()` Lines from Sketch that help while editing. Drawn when the node is selected.
- `virtual void Stop()` When the component or its node goes away.
- `virtual void Touch(Contact contact)` A solid hit something, or a zone was entered.
- `virtual void Leave(Contact contact)` A contact ended.
- `virtual void Apply()` A property changed. Runs once per frame at most, and right after Start.
- `void Remove()` Take this component off its node.
- `T Add<T>()` Attach another component to the same node: World.Model("engine/models/man.glb", at).Add<Animator>().
- `T Add<T>(Action<T> setup)` Attach another component to the same node and set it up before it starts.
- `void Hear<T>(Action<T, int> act)` Do something whenever a message of this type arrives, with the number of the player who sent it. See Net.Send.
- `void After(float seconds, Action action)` Run something later. Cancelled when the component goes away.
- `void Every(float seconds, Func<bool> action)` Run something repeatedly until it returns false.
- `Sequence Begin(IEnumerable<Wait> steps)` Let something happen step by step: a method that returns IEnumerable<Wait> and waits with "yield return 2f", Wait.Until(() => …) or Wait.For(another). It begins at once, stands still while the component is off and ends with it.
- `void Tween(float seconds, Action<float> step, Ease ease = InOut, Action done = null)` Drive a value from 0 to 1 over some seconds, once per frame.
- `virtual void Toggled(bool on)`
- `void Changed()`
- `T Get<T>()`
- `T Need<T>()`

**class HideAttribute** : Attribute — Keep a member out of the editor and scene files.

**class RangeAttribute** : Attribute — Show a slider in the editor.
- `new RangeAttribute(float min, float max)` Show a slider in the editor.
- `float Min; float Max`

**class SectionAttribute** : Attribute — Start a new heading in the editor with this property.
- `new SectionAttribute(string name)` Start a new heading in the editor with this property.
- `string Name`

**class MenuAttribute** : Attribute — Place a component under a heading in the editor's Add menu.
- `new MenuAttribute(string group, string icon = "")` Place a component under a heading in the editor's Add menu.
- `string Group; string Icon`

## Views

**component MeshView** — Shows a mesh.
- `Material Material` Replaces the material of the mesh.
- `Color Tint` Multiplies the material's colour, for this object only.
- `Color Glow` Multiplies the glow of the material, to switch lamps on and off.
- `Color Flash` Light added over the whole object, for hits and highlights.
- `Color Behind` Where something stands in front of it, it shows in this colour: troops behind trees, a companion behind a wall, a key in a drawer. Color.Clear, as at first, hides it like everything else.
- `bool OnlyShadow` Only its shadow is there: a plain hull that casts for something finely modelled whose own Shadows are off.
- `float DrawDistance` Metres after which it disappears, 0 never.
- `bool Foreground` Drawn over everything else, for first-person hands and weapons.
- `bool Sky` Far away and part of the sky, such as a moon: everything reflects it and is lit by it, without a probe.
- `bool Rim` Flash only along the outline.
- `Mesh Mesh; float Fade; bool Shadows; bool InEditor`

**component ModelView** — Shows a loaded model with its parts, skeleton and materials.
- `Model Model` File in Assets, such as "Models/robot.glb".
- `Color Behind` Where something stands in front of it, it shows in this colour: troops behind trees, a companion behind a wall, a key in a drawer. Color.Clear, as at first, hides it like everything else.
- `bool OnlyShadow` The player does not see it, but shadows and mirrors do: the whole body in a first-person game whose view leaves out its head.
- `Color Tint; Color Glow; Color Flash; bool Rim; float Fade; bool Shadows; float DrawDistance; bool Foreground; bool InEditor`
- `ModelView.Handle Part(string name)` Get a part by name.
- `ModelView Dress(string name, Material material)` Use another material wherever this copy has the named one: team colours, car paint, a worn coat. Geometry stays shared.
- `ModelView Dye(Color color, params string[] materials)` The clothes of a person in another colour, for sides that must be told apart. Folds, metal, leather, skin and hair stay as they are. On a model with no part that is called like clothes, name the materials. A colour with less opacity dyes less.
- `Node Attach(string part)` A node that stays on a bone or part, for held items and effects.
- `Node Hold(Mesh mesh, bool left = false, float thick = 0.032)` Put something into the closed fist of a person, by its handle at the origin: +Y comes out on the side of the thumb, +Z points where the knuckles do. Arms has weapons made this way. It follows every movement. Remove the node to let go. For a rifle, or a wheel that both hands hold, use Grip.
- `Node Strap(Mesh mesh, bool left = true)` Put a shield on the forearm: its face is +Z and its top +Y. It stays upright as the arm moves.
- `Node Split()` Turn the model into nodes with a mesh each, named like its parts, so every part can move, break and fall off on its own. Not for skeletons.
- `ModelView Hide(string part, bool hidden = true)` Leave out a bone and everything that hangs on it: the head of a first-person body, a limb that came off.
- `void Morph(string name, float weight)`

**class ModelView.Handle** — A part you can move by code: wheels, doors, turrets, heads.
- `Matrix4x4 World` Current place in the world, animation included.
- `Vector3 Position; Quaternion Rotation; Vector3 Scale; Model.Part Rest`

**component Attached** — Keeps a node on a bone.
- `ModelView View; string Part`

**enum LightKind** `Sun Point Spot Area`

**component Light** — A lamp, spotlight, glowing panel or the sun.
- `float Power` About 8 for the sun, 20 to 500 for lamps.
- `float Angle` Full opening of a spotlight in degrees.
- `float Edge` 0 fades from the centre, 1 has a hard edge.
- `float Radius` Size of the lamp itself. Larger is softer.
- `Vector2 Panel` Width and height of a glowing panel in metres. Only LightKind.Area has one.
- `float Beam` Visible beam in fog. Adds this much on top of the normal amount.
- `Texture Mask` Image projected by a spotlight.
- `LightKind Kind; Color Color; float Range; bool Shadows; bool InEditor`

**component Daylight** — Morning, noon, dusk and night: a sun that crosses the sky and a moon that takes over. World.Day makes one, instead of World.Sun.
- `float Hour` Time of day: the sun rises at 6, stands highest at 12 and sets at 18.
- `float Minutes` Minutes of play from one noon to the next. 0 keeps the hour.
- `float Noon` Degrees above the horizon at noon.
- `float South` Where the sun stands at noon, in degrees from +Z. It rises 90 degrees before.
- `float Moon` Brightness of the full moon. 0 leaves only the stars.
- `float NightExposure` How dark the picture may stay at night, 1 as bright as the day.
- `double Days` Days since the start, with the hour as the fraction.
- `float Day` 1 by day, 0 at night, between them around sunrise and sunset.
- `float Power; Color MoonColor; bool InEditor`
- `Vector3 Sun(float hour)` Unit vector towards the sun at an hour.

**component Camera** — The eye. With several, the enabled one with the highest Priority shows, and of equals the one that came last. Those of a player, such as ThirdPerson, have 1.
- `float Fov` Vertical field of view in degrees.
- `float Ortho` Visible height in metres for a camera without perspective, 0 for a normal one.
- `float Focus` Metres to the sharp plane. Aperture sets how blurred the rest is, 0 keeps everything sharp.
- `Vector3? Ears` Where the player hears from when that is not the eye, such as the place a high camera looks at. MapCamera sets it.
- `Texture Into` Draw into this image instead of the window, made with Texture.Canvas(w, h, true): monitors, maps, cameras of a robot. Use it as the GlowMap of a material or in Ui.Image.
- `float Interval` Seconds between pictures of a camera that draws into an image.
- `static Camera Main` The camera that shows now. For code of one of several players at one screen, that player's.
- `float Near; float Far; float Aperture; int Priority`
- `static void Shake(float strength)` Shake with the strength of an event: .2 footstep, .5 shot, 1 explosion.
- `static void Shake(float strength, Vector3 at, float reach)` Shake that fades with distance from the event.
- `void Cut()` Call after jumping somewhere else, so nothing smears across the cut.
- `static Vector3 ToScreen(Vector3 world)` Where a world point appears, in interface units. Z is the distance ahead, negative behind the camera.
- `static (Vector3, Vector3) Ray(Vector2 at)` The ray under a point of the interface, such as Ui.Mouse.

**component Probe** — Reflections and ambient light for a room or area.
- `Vector3 Size` Area it is responsible for.
- `bool Live` Redraw all the time, for moving light. Costs a lot.
- `int Resolution; bool InEditor`
- `void Refresh()`

**component Decal** — An image projected onto whatever is inside its box: posters, stains, bullet holes, road markings.
- `float Slope` Fades it out on surfaces that turn away.
- `Texture Map; Texture NormalMap; Texture SurfaceMap; Color Color; float Glow; bool InEditor`
- `static Decal Mark(Hit hit, Texture map, float size, Color? color = null)` Put a mark on a surface. The oldest marks disappear when there are many.

**component Ring** — A circle drawn on the ground: how far a tower shoots, what is selected, where something will land. It follows the land and moves with its node.
- `float Line` Width of the line in metres.
- `float Fill` How strongly the inside is tinted, more towards the line.
- `int Dashes` Gaps in the line, 0 for none.
- `float Glow` Shines by itself, so it shows at night.
- `float Reach` Metres above and below the node that it can lie on.
- `float Radius; Color Color; bool InEditor`

## Swarm

**component Swarm** — Many copies of one mesh that your code moves: bullets, birds, crowds of ships, a thousand soldiers. Far cheaper than a node each. Set Count, then give every copy its place in Tick, with swarm[i] = matrix. The movement between ticks is smoothed, as for nodes.
- `Material Material` Replaces the material of the mesh.
- `float DrawDistance` Metres after which copies disappear, 0 never.
- `int Count` How many are shown. A copy keeps its number: hide one with a scale of 0, or move the last one into its place with Take.
- `Mesh Mesh; bool Shadows; bool InEditor`
- `void Move(int i, Matrix4x4 from, Matrix4x4 to)` Its place, and the one it had a tick ago. For lists whose order changes, where a number is another copy in every tick.
- `void Jump(int i, Matrix4x4 place)` Put a copy somewhere else at once, without smoothing the way there.
- `void Paint(int i, Color color, Color? shine = null)` Multiplies the colour and the glow of one copy.
- `int Add(Matrix4x4 place)` Add one at the end and return its number.
- `void Take(int i)` Take one away. The last one gets its number.
- `void Set(int i, Vector3 position, Quaternion rotation, float scale = 1)`

## MeshBuilder

**class MeshBuilder** — Builds meshes from code. Triangles run counter-clockwise seen from outside. UVs of the ready-made shapes are in metres.
- `Matrix4x4 Place` Applied to everything added from now on.
- `Color Tint` Colour of what is added from now on, on top of its material. A material with a surface function decides itself what it does with it.
- `float Wind` How much wind moves what is added from now on, 0..1.
- `bool Detail` Build smaller versions for distant views.
- `bool Borders` Keep the outer edge in the smaller versions, so neighbouring tiles always meet.
- `bool Dynamic` Allow Replace every frame.
- `List<Vector3> Positions; List<Vector3> Normals; List<Vector2> Uvs; List<Vector2> Uvs2; List<uint> Colors; List<uint> Indices; List<byte> Sway`
- `MeshBuilder Lighter()` Everything added from now on is the next lighter version of the whole mesh, for distant views. Add the same parts in the same order.
- `MeshBuilder Part(Material material)` Triangles added from now on use another material.
- `MeshBuilder Quad(Vector3 corner, Vector3 right, Vector3 up, Vector2? uv = null)` A flat rectangle. right and up are its edges as the viewer sees them.
- `MeshBuilder Lathe(Vector3 center, IReadOnlyList<Vector2> profile, int sides = 32, bool smooth = true)` Spin a profile around the Y axis. Points are (radius, height) from the top down.
- `MeshBuilder Rock(Vector3 center, float size, int seed, float rough = 0.5, int detail = 16)` A natural stone: a ball split by random planes, then weathered. rough goes from 0 river pebble to 1 broken shard.
- `MeshBuilder Torus(Vector3 center, float radius, float thickness, int sides = 32)` A ring around the Y axis.
- `MeshBuilder Grid(int columns, int rows, Func<int, int, Vector3> point, Func<int, int, Vector2> uv = null)` A sheet of this many squares each way, seen from above. The function gives its corners, with x from 0 to columns and z from 0 to rows, both included. Normals follow the shape.
- `MeshBuilder Tube(IReadOnlyList<Vector3> path, Func<int, float> radius, int sides = 12, bool caps = true)` A round pipe along a path, with a radius per point.
- `MeshBuilder Loft(params IReadOnlyList<Vector3>[] outlines)` Skin over a row of outlines with the same number of corners, for hulls, wings and blades. Faces are flat, so its edges stay sharp, and both ends are closed. The outlines may turn either way.
- `MeshBuilder Extrude(IReadOnlyList<Vector2> outline, float depth, params IReadOnlyList<Vector2>[] holes)` Pull a flat outline in XY, counter-clockwise, along +Z. Corners sharper than 40 degrees stay sharp. Holes go right through: the windows of a wall, the middle of a ring.
- `float Letters(string text, float height, float depth = 0.1, Font font = null)` Solid letters for signs, shop fronts, monuments and titles, in any language. They are read from the front (+Z), stand on Y 0 around the middle, with their backs at Z 0. height is that of a capital letter in metres. Returns how wide the line came out.
- `static List<int> Triangulate(IReadOnlyList<Vector2> outline, params IReadOnlyList<Vector2>[] holes)` Fill a counter-clockwise outline with triangles, and leave the holes open. The numbers count through the outline and then through the holes, one after the other.
- `MeshBuilder Add(Mesh mesh, Matrix4x4 at)` Add another mesh at a place, in the current material or else in its own. Joining many small meshes into one makes them cheap to draw.
- `void Replace(Mesh mesh)` Give an existing mesh new triangles.
- `static MeshBuilder From(Mesh mesh, Material material = null)` Continue from the triangles and materials of a finished mesh.
- `int Vertex(Vector3 position, Vector3 normal, Vector2 uv)`
- `MeshBuilder Triangle(int a, int b, int c)`
- `MeshBuilder Triangle(Vector3 a, Vector3 b, Vector3 c)`
- `MeshBuilder Box(Vector3 center, Vector3 size)`
- `MeshBuilder RoundBox(Vector3 center, Vector3 size, float radius, int steps = 3)`
- `MeshBuilder Cylinder(Vector3 center, float bottom, float top, float height, int sides = 24)`
- `MeshBuilder Ball(Vector3 center, float radius, int detail = 24)`
- `MeshBuilder Capsule(Vector3 center, float radius, float height, int sides = 24)`
- `MeshBuilder Plane(float width, float depth, int cells = 1)`
- `Mesh Create()`
- `Bounds Measure()`
- `void Clear()`

## Assets

**struct Bounds**
- `new Bounds(Vector3 Min, Vector3 Max)`
- `Vector3 Min; Vector3 Max; Vector3 Size; Vector3 Center; float Radius`
- `static Bounds Around(Vector3 middle, Vector3 size)` A box from its middle and its size, as World.Box takes them.
- `Bounds With(Bounds b)`
- `Bounds With(Vector3 p)`
- `bool Contains(Vector3 p)`
- `Bounds Moved(Matrix4x4 m)`

**static class Assets** — Finds files. Paths are relative to the game's Assets folder, or "engine/..." for what ships with the engine.
- `static bool Busy` True while something requested with an Async method is still on its way.
- `static string Find(string path)` Full path of an asset, or null with one warning when it does not exist.
- `static IReadOnlyList<string> Files(string folder, string pattern = "*")` What there is in a folder of Assets, such as Files("levels", "*.scene"), in the order of the names. What mods bring is among them, so players can add levels.
- `static string Full(string path)`
- `static bool Exists(string path)`

**class Texture** — An image on the graphics card.
- `string Source; int Width; int Height`
- `static Texture Load(string path, bool color = true, bool compress = true)` Load PNG, JPG, TGA, BMP, HDR, DDS or KTX2. Colour images are sRGB; normal, roughness and mask images are not. compress uses a quarter of the memory; turn it off for smooth gradients and pixel art.
- `static Texture Create(int width, int height, ReadOnlySpan<uint> pixels, bool color = true, bool mips = true, bool sharp = false, bool cutout = false)` Make an image from code. pixels holds one RGBA value per pixel, see Color.Bytes. cutout keeps leaves and fences dense far away.
- `static Texture Canvas(int width, int height, bool bright = false)` An empty image to draw into, with Ui.Canvas or with Camera.Into. bright keeps real brightness, as cameras need.
- `static Texture Paint(int width, int height, Func<float, float, Color> pixel, bool color = true)` Paint an image with a function of u and v in 0..1.
- `void Update(ReadOnlySpan<uint> pixels)`
- `void Free()`

**enum Look** `Standard Mirror Brushed Water Cartoon Unlit Cloth Clearcoat Terrain`

**enum Blend** `Solid Alpha Premultiplied Add Multiply`

**class Material** — How a surface looks. Change any property at any time.
- `new Material(Color color, float roughness = 0.6, float metalness = 0)`
- `Color Glow` Colour of its own light.
- `float GlowPower` Brightness of the glow. Above about 4 it blooms strongly.
- `float Cutout` Cuts holes where the map's opacity is below this.
- `Texture SurfaceMap` Red occlusion, green roughness, blue metalness.
- `float Parallax` Depth of the height map in the surface, for bricks and cobbles.
- `Color Scatter` Light that passes through skin, wax and leaves.
- `float Weathering` How much rain, puddles and snow show on it. 0 stays dry.
- `float TerrainBlend` Metres over which it blends into the terrain it stands on.
- `float MeshBlend` Metres over which it blends into whatever it intersects.
- `string Surface` Name of a function in Shaders/, or one of the engine's own, that computes this surface for every pixel.
- `Stuff Stuff` What it sounds like. Auto guesses from the surface, the scan and the name.
- `Vector4[] Params` All eight Param values, for scene files and the editor.
- `string[] Scans` Names of the scans that the surface function reads as Scan...(slot).
- `string Source; string Name; Color Color; float Roughness; float Metalness; float Reflectance; Look Look; Blend Blend; Texture Map; Texture NormalMap; Texture GlowMap; Texture HeightMap; Texture OcclusionMap; float NormalStrength; Vector2 Tiling; Vector2 Shift; float Clearcoat; float ClearcoatRoughness; float Transmission; float Refraction; float Brushing; float ScatterAmount; Color Sheen; float SheenRoughness; float Saturation; bool TwoSided; bool NoShadow; bool VertexColors; bool Wind; bool Outline; bool PackedOcclusion; static Material White`
- `static Material FromMaps(string prefix, float tiling = 1)` A material from maps that follow the usual names: name_color, name_normal, name_orm (occlusion, roughness, metalness), name_height.
- `static Material Load(string path)` Load a .mat file. The same file always gives the same material.
- `Material Bind(int slot, Texture texture)` Tex(slot, uv) in the surface function reads this.
- `Material With(int slot, Scan scan)` Give the surface function a scan to read. Null keeps what is there.
- `Material With(int slot, float x, float y = 0, float z = 0, float w = 0)` The same with plain numbers: With(0, .3f, 2).
- `static Material Light(Color color, float power = 4)` Glows with the colour, unaffected by light.
- `static Material Glass(Color? tint = null)` Clear glass: it mirrors what is around it, more so at a flat angle, and hardly catches light itself. A darker tint lets less through.
- `void Save(string path)`
- `Material Copy()`
- `Material With(int param, Vector4 value)`
- `Material With(int param, Color value)`

**class Mesh** — Triangles on the graphics card. Use the generators, a MeshBuilder, or a Model's meshes. One that you built goes from memory by itself once nothing holds or shows it.
- `string Source` How to make it again, for scene files: "box 1 2 1" or "Models/tree.glb#2".
- `Material MainMaterial` The material this mesh was made with, null when it uses the default one.
- `IReadOnlyList<Material> Materials` What it wears, a material for each part.
- `Bounds Bounds; int Parts; static Mesh Cube`
- `Mesh With(params (Material, Material)[] swaps)` The same triangles with some materials exchanged for others, such as the paint of a single car. The geometry is shared.
- `Mesh Bendable()` A copy whose surface can bend with Reshape, for dents, waves and soft things. It shares triangles, texture coordinates and levels of detail with this one.
- `void Reshape(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> normals)` Move the surface of a Bendable mesh. As many points as Read gives, in the same order.
- `Mesh Impostor(float distance)` Beyond this distance a picture of the mesh is drawn instead. For trees and rocks by the thousand.
- `uint[] TrianglesOf(Material material)` The triangles that wear a material, as numbers into what Read gives: to find a car's lamps, or the glass of a monitor to draw on.
- `(Vector3[], Vector3[], Vector2[], uint[]) Read()` Copy the triangles back, for collision, fracture or editing.
- `static Mesh RoundBox(Vector3 size, float radius = 0.05, int steps = 4)` A box with rounded edges, which catch the light like real objects do.
- `static Mesh Rock(float size = 1, int seed = 1, float rough = 0.5, int detail = 16)` A natural stone about this wide, another shape for every seed. rough: 0 river pebble, 1 broken shard.
- `static Mesh Plane(float width = 10, float depth = 10, int cells = 1)` Flat ground in the XZ plane, facing up.
- `static Mesh Quad(float width = 1, float height = 1)` Upright rectangle facing -Z, towards a viewer that looks along +Z.
- `static Mesh Panel(float width = 1, float height = 1, bool mirrored = false)` A rectangle that looks along +Z and shows a picture once, upright for whoever stands in front.
- `static Mesh Named(string source)` Get a mesh from its Source text.
- `void Free()` Remove it from memory now, when you know that nothing shows it. Without this it goes a little later by itself.
- `void SetMaterial(Material m, int part = 0)`
- `static Mesh Build(Action<MeshBuilder> build)`
- `static Mesh Box(float x, float y, float z)`
- `static Mesh Box(Vector3 size)`
- `static Mesh Ball(float radius = 0.5, int detail = 48)`
- `static Mesh Cylinder(float radius = 0.5, float height = 1, int sides = 40)`
- `static Mesh Cone(float radius = 0.5, float height = 1, int sides = 40)`
- `static Mesh Capsule(float radius = 0.3, float height = 1.8, int sides = 32)`
- `static Mesh Torus(float radius = 0.5, float thickness = 0.15, int sides = 48)`

**class Model** — A loaded glTF, GLB, FBX or OBJ file. Spawn it with World.Model or a ModelView.
- `bool Human` It has the bones of a human figure, so that it can use the movements of any other one.
- `IReadOnlyList<string> Morphs` The shapes its meshes can take on, for ModelView.Morph: smiles, blinks, dents.
- `string Source; Bounds Bounds; int Triangles; IReadOnlyList<Model.Clip> Clips; IReadOnlyList<Model.Part> Parts; IReadOnlyList<Material> Materials`
- `static Model Load(string path, float scale = 1)` Load a model, or get it again. Another scale shares the meshes and materials. Large meshes get detail levels.
- `static Task<Model> LoadAsync(string path, float scale = 1)` Load without holding up the game. The task finishes on the main thread.
- `Model AddClips(string path)` Add the animations of another file: one with the same bones, or any human figure for another, whatever their bones are called and however they are built.
- `Material Material(string name)` What stands for a material the file calls by this name.
- `Model Dress(string name, Material material)` Use your own material wherever the file has the named one, for every copy of the model. ModelView.Dress does it for a single copy.
- `IEnumerable<Shape> Shapes(bool exact)` One collision shape per mesh: exact triangles for scenery, convex hulls for things that move.
- `Model.Part PartOf(Bone bone)` A bone of a human figure by what it is. Null when it has none.
- `bool Borrow()` Take the movements of the engine's own figures, for a human figure that comes without any. Gait and Animator do it by themselves.
- `Mesh MeshAt(int i)`
- `Model.Part Find(string name)`

**struct Model.Clip** — Stride is the speed over the ground in m/s at which its feet do not slide, 0 for movements on the spot.
- `new Model.Clip(string Name, float Seconds, float Stride)` Stride is the speed over the ground in m/s at which its feet do not slide, 0 for movements on the spot.
- `float Travel` Metres from where the figure stands at the start to where it stands at the end.
- `int Cycles` Pairs of steps in it, 0 when it does not walk.
- `string Name; float Seconds; float Stride`

**class Model.Part**
- `Matrix4x4 Matrix` Rest pose relative to the model.
- `string Name; int Index; int Parent; Mesh Mesh; bool Skinned; Vector3 Position; Quaternion Rotation; Vector3 Scale`

## Arms

**static class Arms** — Ready weapons and tools. Each is held at the origin with +Y out of the fist on the side of the thumb and +Z to the front, as ModelView.Hold expects: view.Hold(Arms.Sword()). Shields face +Z and go on an arm: view.Strap(Arms.Shield()). The same call gives the same mesh, so an army costs no more than one soldier.
- `static Mesh Sword(float length = 0.92, Color? handle = null)` A straight sword with two edges. About .35 long it is a dagger, over 1.1 a greatsword with room for both hands.
- `static Mesh Axe(float length = 0.8, float blade = 0.17, bool twin = false)` An axe. With twin it has a second blade behind.
- `static Mesh Spear(float length = 2.1)` A spear with a leaf-shaped blade, held a little below its middle.
- `static Mesh Club(float length = 0.75, bool spikes = false)` A knotted club, with iron spikes if you like. An ogre swings one 1.6 long.
- `static Mesh Hammer(float length = 0.8, float head = 0.16)` A heavy hammer with a square head, for war or for a forge.
- `static Mesh Staff(float length = 1.75, Color? stone = null)` A traveller's staff, or a wizard's when it gets a glowing stone.
- `static Mesh Torch()` A torch. Put Fx.Fire at (0, .42, 0) to light it.
- `static Mesh Bow(float drawn = 0, float length = 1.5)` A longbow for the left hand, its arrow flying towards +Z. The string is pulled back this far, up to about .5; it goes in steps of 2 cm, so ask again every frame while it is drawn.
- `static Vector3 Nock(float drawn = 0)` Where the string of a Bow is held, seen from its grip: for the other hand, and for the arrow.
- `static Mesh Arrow(float length = 0.78, Color? feathers = null)` An arrow along +Z with its end at the origin.
- `static Mesh Shield(Color? color = null, bool round = false, Color? cross = null, float size = 1)` A shield, round or in the long shape of a rider. Paint it in one colour, or in two with a cross.

## Surfaces

**static class Surfaces** — The built-in materials with their settings by name. Natural ones read a Scan; the others are computed in the shader, so they stay sharp up close and never repeat. Every value may be left out. 0 stands for the usual amount; use .001 for none.
- `static Material Grid(Color? color = null)` One-metre squares for blocking out a level.
- `static Material Road(float width = 8, float lanes = 2, float wear = 0, Color? paint = null)` For meshes whose coordinates are metres across and along. The Road component uses it by itself.
- `static Material Concrete(float panels = 0, float wear = 0, Color? color = null)` panels is the size of the formwork in metres.
- `static Material Plaster(Color? color = null, float rough = 0, float wear = 0, float gloss = 0)` A painted wall or ceiling indoors. rough is the texture that the roller left, wear brings cracks and stains and from .4 on lets the paint come off, gloss is for kitchens and hospitals.
- `static Material Wallpaper(Color? color = null, Color? print = null, float stripe = 0, float ornament = 0, float wear = 0, float shine = 0)` Printed paper on a wall, in stripes this wide in metres with an ornament on every other one. ornament .001 leaves the stripes.
- `static Material Marble(Color? color = null, float slab = 0, float veins = 0, float polish = 0, float wear = 0, Color? vein = null, Color? second = null)` Polished stone with veins. slab is the size of the plates in metres, negative for one piece as in columns and tops. A second colour lays a checkerboard.
- `static Material Tiles(float size = 0, float gloss = 0, Color? color = null, Color? second = null, Color? joint = null, float joints = 0, float variation = 0)` Give a second colour for a checkerboard.
- `static Material Facade(float window = 0, float floor = 0, float lit = 0, float glass = 0, Color? wall = null, Color? light = null, float brightness = 0)` A whole building front on one box: windows, floors and rooms behind the glass. lit is the share of rooms with light.
- `static Material Wood(float plank = 0, float length = 0, float varnish = 0, float weather = 0, Color? color = null)` Boards. A negative length lets them stand upright instead of lying. A negative plank width makes one solid piece, for beams, and with a negative length for posts and shafts.
- `static Material Shingles(float width = 0, float row = 0, float weather = 0, float round = 0, Color? color = null)` Wooden shingles for roofs and walls, in rows. round shapes their ends, from 0 to 1 for a church.
- `static Material Thatch(float course = 0, Color? color = null)` Straw on a roof, in courses this high. .001 is a haystack.
- `static Material Metal(float rust = 0, float brushed = 0, float polish = 0, Color? color = null, float coat = 0)` Bare metal, a little rusty unless rust is .001. A coat of 1 gives the dull grey of zinc-dipped steel: barriers, roofs, lamp posts.
- `static Material Paint(Color color, float wear = 0, float gloss = 0, float dirt = 0)` Painted steel that has been used, with scratches, dirt and rust. For something new wear and dirt are .001. gloss goes from .001, dull like chalk, to 1, a new car; .6 without it. Walls of a house are Plaster.
- `static Material Panels(float size = 0, float wear = 0, float lit = 0, Color? color = null, Color? light = null, float brightness = 0, Color? accent = null, float share = 0)` Hull plates with seams, bolts, vents and strip lights, for ships, stations and factories.
- `static Material Rock(Scan scan = null, float size = 1, float moss = 0, Color? color = null, Color? mossColor = null)` For boulders and cliffs of any shape. A colour takes the place of the scan's average colour.
- `static Material Ground(Scan scan = null, float cover = 0, Color? color = null, Color? coverColor = null, float size = 1, Scan over = null)` Flat ground that joins up between pieces. cover is the share that a second scan, usually grass, grows over.
- `static Material Scanned(Scan scan, float size = 1, float relief = 0, bool natural = false, Color? tint = null)` A photographed material, see Scan. relief is the depth of its joints and grains in metres, for walls and floors seen up close. natural blends around corners, for rocks and earth.
- `static Material Terrain(float rock = 0, float sand = 0, float snow = 0, float dry = 0, Color? grass = null, Color? soil = null, Color? stone = null, Color? sandColor = null, Scan grassScan = null, Scan soilScan = null, Scan pathScan = null, Scan stoneScan = null, Scan sandScan = null, Scan snowScan = null)` Landscape that chooses its own cover. rock is the steepness where rock begins, sand and snow are heights in metres. Colours replace the average colour of a scan.
- `static Material Shield(Color? color = null, float brightness = 0, float cell = 0)` A glowing energy field. Strike makes it flare where something hit.
- `static void Strike(Material shield, Vector3 at)` Send a ring of light over a Shield from the point that was hit.
- `static Material Space(float gas = 0.55, Color? first = null, Color? second = null, float brightness = 0, float stars = 0, float sun = 0, float seed = 0, float glare = 0)` Stars, a galaxy and glowing gas for Weather.Dome. gas is the share of the sky it covers, sun the width of the sun in degrees.
- `static Material Planet(float sea = 0, float clouds = 0.5, float cities = 1, float ice = 0, float craters = 0, Color? land = null, Color? dry = null, Color? water = null, float seed = 0, float turn = 0.01)` A world seen from space, for World.Planet or any ball. sea, clouds, ice and craters go from 0 to 1, with .001 for none; turn is how often the clouds go around in a minute.
- `static Material Air(float ground = 0, Color? color = null, float density = 0, float brightness = 0)` The air around a planet of this share of the ball's size. World.Planet makes it by itself.
- `static Material CarPaint(Color color, float flakes = 0.35)` Car paint: a coloured metal flake coat under clear lacquer.
- `static Material Asphalt(float wear = 0, float stone = 0)`
- `static Material Kerb(Color? first = null, Color? second = null, float block = 0)`
- `static Material Brick(Color? color = null, float wear = 0, Color? mortar = null, float length = 0, float height = 0)`
- `static Material Cobbles(float size = 0, float round = 0, Color? color = null, Color? joint = null)`
- `static Material Fabric(Color? color = null, float threads = 0, float fuzz = 0, Color? second = null)`
- `static Material Sand(float ripples = 0, float spacing = 0, Color? color = null)`
- `static Material Snow(float crust = 0)`
- `static Material Ice(float snow = 0)`
- `static Material Lava(float speed = 0, float crust = 0, float scale = 0, Color? color = null, float brightness = 0)`
- `static Material Chrome()`
- `static Material Rubber()`
- `static Material Plastic(Color color, float roughness = 0.45)`

## Scan

**class Scan** — A photographed surface with its relief: a ground, rock, wall or bark. Used by Surfaces.Scanned, by terrain, and by your own surface functions through Material.Scans.
- `float Size` Metres that one repeat covers.
- `static IReadOnlyList<string> All` The scans that come with the engine. Their credits are in core/scans.json, all of them CC0.
- `string Name; static Scan Grass; static Scan Turf; static Scan Litter; static Scan Leaves; static Scan Soil; static Scan Mud; static Scan Dirt; static Scan Gravel; static Scan Pebbles; static Scan Stones; static Scan Sand; static Scan Beach; static Scan Snow; static Scan Rock; static Scan Cliff; static Scan Boulder; static Scan Slate; static Scan MossRock; static Scan Asphalt; static Scan Tarmac; static Scan Concrete; static Scan Boards; static Scan Brick; static Scan OldBrick; static Scan StoneWall; static Scan Cobbles; static Scan Plaster; static Scan Peeling; static Scan Slates; static Scan Clay; static Scan Planks; static Scan Timber; static Scan Pine; static Scan Bark`
- `static Scan Load(string name, float size = 0)` One of the engine's by name, or your own: "Walls/old" takes Assets/Walls/old_color.jpg with old_height, old_normal (green up), old_rough and old_ao beside it. size is what the photo shows, in metres; 0 takes what "ara get" or Grow noted, or else 2.
- `static Scan Grow(string photo, string name, float metres = 2, int size = 2048, int seed = 1, float relief = 0, float roughness = 0.8, float even = 0.8)` Grows a surface from one photo of it (texture synthesis): more of the same without seams or repeats, size pixels wide and high, with the relief, the gloss and the shade in the joints that the photo suggests. Any photo from straight above will do. metres is what it shows from left to right. The result lies beside the game's other files as name_color.jpg and so on, so this happens once; a newer photo makes it anew. relief is how deep the surface is in metres: 0 chooses, below 0 the light parts lie deep. even takes away light that comes from one side, 0 to 1.

## Weather

**enum Sky** `Colors Atmosphere Panorama`

**class Weather** — Sky, light in the air, wind, rain, snow, clouds and sea. Change World.Weather at any time, or blend to a preset.
- `Material Dome` A material seen all around instead of the sky, such as Surfaces.Space. Your own surface function gets the direction as -s.view and gives s.emissive.
- `float PanoramaTurn` Turns the panorama, in degrees.
- `Color Horizon` Used by Sky.Colors.
- `Color Zenith` Used by Sky.Colors.
- `Color Ambient` Light added everywhere, for places without a sky.
- `float SkyPower` How strongly the sky shines, and lights the shadows.
- `float Haze` 0 crystal clear, 1 a normal day, 5 thick haze towards the sun.
- `float Fog` 0 none, .02 mist, .1 thick fog.
- `float FogTop` Fog lies below this height and thins out above it. 0 fills everything.
- `Color FogColor` Clear takes the colour of the sky.
- `float Clouds` Volumetric clouds, 0 to 1 of the sky.
- `float HighClouds` Thin streaks of ice far above them, 0 to 1. Only in a sky with Clouds, however few.
- `float CloudHeight` 0 flat layers, 1 towering.
- `float Rain` Falling rain, 0 to 1.
- `float Wetness` How wet every surface is.
- `float Snow` Snow lying on everything that faces up.
- `float Snowfall` Falling snow, 0 to 1.
- `float Lightning` Lightning strikes per minute.
- `float Sounds` Loudness of the rain, wind and thunder that play by themselves. 0 leaves them to the game. Above 1 for a storm that drowns everything.
- `float WaveHeight` How high the waves are in metres, from trough to crest, as sailors give it: .3 is a calm day, 1 a fresh wind, 3 a storm. A few waves are half as high again.
- `float WaveLength` The sea repeats after this many metres, and no wave is longer. Forty times the height fits; less gives a small water finer ripples. Changing it makes a new sea.
- `Vector3 WaterLoss` How quickly red, green and blue are lost with depth.
- `Texture Grade` 256 x 16 colour lookup strip that grades the final picture: 16 squares side by side, red to the right, green down, blue from square to square. Made or loaded with color: false.
- `static Weather Indoors` An empty place lit only by what you add: rooms, menus, space.
- `static Weather Space` Stars and glowing gas, no air. The sun is World.Sun; see World.Planet too.
- `Sky Sky; Texture Panorama; float Stars; float FogStart; float FogBase; Vector3 Wind; float Gusts; float CloudBase; float CloudDepth; float CloudDensity; float CloudSpeed; bool CloudShadows; Color RainColor; float Puddles; bool Ocean; float SeaLevel; float WaveChop; Color WaterColor; static Weather Clear; static Weather Overcast; static Weather Storm; static Weather Drizzle; static Weather Winter; static Weather Mist`
- `static Weather Mix(Weather a, Weather b, float t)` Halfway between two kinds of weather. Switches such as the sky type change at the middle.
- `bool Lee(Vector3 at)` Whether the wind stays out of a place: a roof above it, and walls towards the wind and away from it. Capes and cloth ask, so that nothing blows in a room.
- `Weather Copy()`

**enum Quality** `Auto Low Medium High Ultra`

**enum Tone** `Film Aces Uchimura None` How bright light becomes a picture. Film keeps shadows open and burns to white softly; Aces is darker and harder.

**enum Smoothing** `Off Fxaa Temporal`

**enum Occlusion** `Off Good RayTraced`

**enum Reflections** `Probes Screen RayTraced RayTracedFast` What smooth surfaces mirror. Screen looks into the last picture, and into a blurred one of the surroundings for the rest. RayTraced follows real rays, which also find what is hidden or beyond the edges, and RayTracedFast takes the light there from the last picture where that has it.

**enum Bounce** `Sky Screen RayTraced Surfels Volume VolumeFast RayTracedFast` Light that surfaces throw back. RayTraced follows it from what the picture shows, so corners, folds and the shade under a chair are right, and stands in for Occlusion; RayTracedFast does the same with a quarter of the rays. Where the graphics card cannot trace rays, compute shaders follow them through the same triangles, here and in Reflections. Volume follows it into probes around the camera, a metre and more apart; VolumeFast does half the work and takes a little longer to notice a change.

**enum Shadows** `Off Maps RayTraced`

**enum Upscale** `Off Fsr Temporal`

**class Picture** — How the picture is made: quality, exposure and colour. Change World.Picture at any time.
- `float Scale` Rendered resolution compared to the screen.
- `float Most` Million pixels to draw at most. A larger screen is filled by the temporal upscaler, so 4K does not cost four times as much. 0 sets no limit.
- `int LampShadows` How many lamps cast a shadow at the same time. The strongest and nearest ones win.
- `bool AutoExposure` Adapt like an eye when moving between dark and bright places.
- `float Warmth` Colder below 0, warmer above.
- `Color Tint` Multiplies the picture, white for none.
- `Color DarkTint` Moves the dark parts towards a colour and the bright ones towards another, grey for none.
- `Color LightTint` Moves the dark parts towards a colour and the bright ones towards another, grey for none.
- `float Bloom` How far very bright things, such as lamps and fire, bleed into their surroundings. 0 is off.
- `float Detail` More detail in the distance above 1, faster below.
- `Upscale Upscale; Smoothing Smoothing; Occlusion Occlusion; float OcclusionStrength; Reflections Reflections; Bounce Bounce; float BounceStrength; Shadows Shadows; int ShadowSize; bool ContactShadows; Tone Tone; float Exposure; float AutoKey; float AutoSpeed; float Brightness; float Contrast; float Saturation; float MotionBlur; float Sharpen; float Aberration; bool LightShafts; float ShaftStrength; bool Volumetric; bool LensFlare; Color Outline; float OutlineWidth; Quality Quality; static bool RayTracing`
- `static Picture For(Quality q)` A preset for a class of machine. Auto looks at the graphics card, and at how it did when the game ran before.
- `void Apply(Quality q)` Switch quality and keep the look: exposure, colour and effects stay.
- `Picture Copy()`

## Storm

**static class Lightning** — Lightning and thunder. Weather.Lightning makes it strike by itself; Strike places one.
- `static void Strike(Vector3 at, float height = 900)` A bolt from the clouds down to this point, with its light and thunder. The thunder arrives as late as it should.

**component Wildlife** — The life you hear but do not see: birds by day, crickets and owls at night, leaves in the wind. Belongs on a forest.
- `float Birds` Birds per minute around the listener.
- `Func<Vector3, float> Where` 1 where animals live, 0 where they do not. Grass and earth when not set.
- `float Gain; bool Crickets`

## Screens

**component Screen** — A glowing display in the world, drawn with Ui: computer screens, dials, signs, price tags. It shines along its forward axis. Give it a Show function or override Paint. Drawing coordinates are 1080 units high, like the window.
- `Vector2 Size` Width and height in metres.
- `int Pixels` Height of its picture in pixels.
- `float Units` Height of the drawing area in Ui units.
- `Color Background` Clear makes everything that is not drawn see-through, for holograms and name tags.
- `float Interval` Seconds between drawings. 0 draws in every frame.
- `float Reach` Metres from which a player can use its controls, by looking at them or with the pointer. 0 for only looking.
- `Action Show` What it shows.
- `Texture Image` The picture, to use on other surfaces too.
- `Vector2? Pointer` Where the player points on it in Ui units, when in reach.
- `float Glow; bool InEditor`
- `virtual void Paint()` Draw with Ui.

**component Mirror** — A real mirror. It faces its forward axis. Everything visible in it is drawn a second time, so switch off what nobody can see.
- `int Pixels` Height of its picture in pixels.
- `float Wide` 1 is flat. More shows a wider view, like the curved mirrors of cars and shops.
- `float Far` Metres it can see.
- `float Interval` Seconds between pictures. 0 draws one in every frame.
- `Texture Image` The picture of what it reflects, for a surface with its own shape. Left to right is as a camera behind the glass sees it.
- `bool Hidden` Show no flat glass of its own, only make Image.
- `Vector2 Size; Color Tint; bool InEditor`
- `static Material Glass(Texture image, Color? tint = null)` A material that shows such a picture as light, exactly as bright as the camera saw it.

**component Portal** — A hole to another place. Whatever goes in at the front of one comes out at the front of the other, with its speed. Link both ways with Exit.
- `Vector2 Size; Node Exit; int Pixels; float Far; Color Tint; bool InEditor`
- `event Action<Node> Through` Called for everything that went through.
- `Vector3 Map(Vector3 world)` Where a place in front of this portal is when seen from the exit.
- `Quaternion Map(Quaternion turn)`

## Input

**enum Key** `None A B C D E F G H I J K L M N O P Q R S T U V W X Y Z D1 D2 D3 D4 D5 D6 D7 D8 D9 D0 Enter Escape Backspace Tab Space Minus Equals LeftBracket RightBracket Backslash Semicolon Quote Backquote Comma Period Slash CapsLock F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 PrintScreen ScrollLock Pause Insert Home PageUp Delete End PageDown Right Left Down Up NumLock NumDivide NumMultiply NumMinus NumPlus NumEnter Num1 Num2 Num3 Num4 Num5 Num6 Num7 Num8 Num9 Num0 NumPeriod LeftCtrl LeftShift LeftAlt LeftSuper RightCtrl RightShift RightAlt RightSuper Mouse1 Mouse2 Mouse3 Mouse4 Mouse5` Keys by position on the keyboard, so WASD is in the same place on every layout.

**enum Pad** `A B X Y Back Guide Start LeftStick RightStick LeftShoulder RightShoulder Up Down Left Right LeftTrigger RightTrigger` Gamepad buttons, named after an Xbox pad.

**static class Input** — Keyboard, mouse and gamepads. Pressed and Released are true once, in ticks and in frames alike.
- `static Vector2 MouseDelta` Mouse travel in pixels since the last frame.
- `static string Typed` Characters typed this frame.
- `static string Composing` What an input method for Chinese, Japanese or Korean is still working on. It becomes Typed once the player accepts it.
- `static bool MouseTaken` True while an interface element uses the mouse, so the game should not.
- `static bool UsingPad` True after a gamepad was used last, false after keyboard or mouse. For button prompts.
- `static IEnumerable<string> Actions` Names of the controls this game uses.
- `static Vector2 Move` The moving controls, WASD and arrows unless changed, and the left stick as one direction, never longer than 1.
- `static Vector2 Look` Look motion in degrees for this frame, from the mouse or the right stick.
- `static float LookSpeed` The player's choice, see Settings.
- `static Vector2 Mouse; static Vector2 Wheel; static bool Focused; static bool KeysTaken; static bool InvertY`
- `static bool Down(Pad b, int pad = -1)` pad is the number of a gamepad from 0 on. Left out, it is that of the player whose code runs, see Seats.
- `static Vector2 Triggers(int pad = -1)` Left and right trigger, 0 to 1.
- `static void Bind(string action, params Key[] keys)` Give a control its keys. The ones for moving, "Forward", "Back", "Left", "Right", "Jump", "Run", "Crouch" and "Use", exist already. Players can move every control to another key in the settings. Where two people share a keyboard, the first key is for the one and the second for the other.
- `static void Bind(string action, Pad button, params Key[] keys)` Keys and a gamepad button at once: Input.Bind("Reload", Pad.X, Key.R).
- `static string Keys(string action)` What to press for a control, for prompts: "E", "Left Shift", or the gamepad button while one is in use.
- `static float Axis(Key negative, Key positive)` -1 to 1 from two keys.
- `static void Script(string script)` Play a script as captures and tests do: "W@0-3, Space@1.5, LX=0.5@2-4" holds or taps keys, buttons and sticks at these seconds from now. "Fire@2" presses whatever key the game has for its control of that name. "Mouse=4:0@1-2" looks around, "Click=Play@1" clicks the button with that name, "Click=960:540@1" a place in interface units, Double= does it twice, "At=960:540@1-1.5" glides the pointer there, "Wheel=-1@2" scrolls, "Type=hello@3" types. "2:LX=1@0-3" and "2:PadA@1" are the second gamepad, which is there from then on.
- `static bool Down(Key k)`
- `static bool Pressed(Key k)`
- `static bool Released(Key k)`
- `static bool Pressed(Pad b, int pad = -1)`
- `static bool Released(Pad b, int pad = -1)`
- `static bool HasPad(int pad = -1)`
- `static Vector2 LeftStick(int pad = -1)`
- `static Vector2 RightStick(int pad = -1)`
- `static void Rumble(float low, float high, float seconds, int pad = -1)`
- `static void Bind(string action, params Pad[] buttons)`
- `static bool Down(string action)`
- `static bool Pressed(string action)`
- `static bool Released(string action)`

## Physics

**class Shape** — What a body is made of for collisions. Add several to one Body for compound objects.
- `string Source` The shape as text for scene files, such as "box 2 1 2 at 0 0.5 0". Null for shapes made from loose points.
- `static Shape Capsule(float radius, float height)` Height includes the round ends.
- `static Shape Hull(Mesh mesh)` The tight convex wrap of a mesh. Works for moving bodies.
- `static Shape Exact(Mesh mesh)` Exact triangles. For bodies that do not move freely.
- `Shape At(Vector3 offset, Quaternion? rotation = null)` Move the shape inside its body.
- `Shape Material(int surface)` A number returned by hits, for footsteps, tyres and impact effects.
- `static Shape Box(Vector3 size)`
- `static Shape Ball(float radius)`
- `static Shape Cylinder(float radius, float height)`
- `static Shape Hull(params Vector3[] points)`
- `static Shape Exact(Vector3[] points, uint[] index)`
- `static Shape Parse(string text)`

**enum BodyKind** `Static Kinematic Dynamic`

**enum Fit** `Auto Box Ball Capsule Cylinder Hull Exact` How a Body gets its collision shape when none are given in code.

**static class Layers** — Groups of things that can ignore each other. 0 to 7 are used by the engine, 8 to 31 are free for games.
- `static uint Solid` Everything that stops a bullet or a footstep.
- `static int World; static int Props; static int Characters; static int Vehicles; static int Zones; static int Debris; static int Projectiles; static int Doors; static int Ledges; static uint All`
- `static uint Only(params int[] layers)`
- `static uint Except(params int[] layers)`

**struct Hit** — Where a ray or a moving shape met something.
- `Component Other` The Body or Character that was hit.
- `int Surface` The number given to Shape.Material.
- `Node Node; Body Body; Vector3 Point; Vector3 Normal; float Distance`

**struct Contact** — Two things that met, seen from the component that receives it.
- `Vector3 Normal` Away from the other thing.
- `float Speed` How fast they closed in, in m/s.
- `bool Zone` True when one side is a zone rather than a solid.
- `Component Other; Node Node; Vector3 Point; float Impulse`

**static class Physics**
- `static int Substeps` More steps make fast and stacked things steadier.
- `static Vector3 Gravity`
- `static bool Ray(Vector3 from, Vector3 direction, out Hit hit, float distance = 1000, uint mask = 4294967279, Body ignore = null)` The first thing along a ray.
- `static bool Clear(Vector3 from, Vector3 to, uint mask = 4294967279, Body ignore = null)` True when nothing stands between two points.
- `static Hit[] RayAll(Vector3 from, Vector3 direction, float distance = 1000, uint mask = 4294967279)` Everything along a ray, nearest first.
- `static bool Sweep(Shape shape, Vector3 from, Vector3 travel, out Hit hit, Quaternion? rotation = null, uint mask = 4294967279, Body ignore = null)` Move a shape through the world and report the first thing it meets.
- `static Hit[] Overlap(Shape shape, Vector3 at, Quaternion? rotation = null, uint mask = 4294967279, Body ignore = null)` Everything that touches a shape.
- `static bool Touches(Shape shape, Vector3 at, uint mask = 4294967279, Quaternion? rotation = null)` True when a shape would touch anything. Works from any thread, between ticks.
- `static void Strike(Hit hit, Vector3 way, float speed, float impulse, float reach = 0.35)` What a bullet, a blade or a hammer does: breaks what cannot stand a hit at this speed, and pushes what can move with an impulse in newton seconds.
- `static Hit[] Blast(Vector3 at, float radius, float speed, float lift = 0.4)` Push everything away from a point, less with distance, and break what is breakable. Returns what it reached.
- `static void Together(ReadOnlySpan<Body> parts)` Say that bodies are parts of one thing. Those that are joined, and those that touch now, will not collide with each other. The rest still do.
- `static bool BallSweep(Vector3 from, float radius, Vector3 travel, out Hit hit, uint mask = 4294967279, Body ignore = null)`

**component Body** — Makes a node solid. Dynamic bodies fall and collide, kinematic ones are moved by code, static ones stay put.
- `List<Shape> Shapes` Exact shapes. Leave empty to fit one to what the node looks like.
- `Vector3 Size` Full size for a fitted shape. Zero measures the visible mesh.
- `float Mass` Kilograms. 0 works it out from the volume.
- `float Gravity` Multiplies world gravity. 0 floats.
- `bool Zone` Reports what enters and leaves instead of blocking it.
- `bool Fast` Precise collisions for small or fast things such as bullets.
- `bool Flat` Stays in the XY plane, for side-view games.
- `bool Ledge` Holds only what lands on it from above, like the platforms of a side-view game.
- `bool Asleep` Starts resting until something touches it.
- `Vector3 CenterOffset` Lower makes vehicles and boats harder to tip over.
- `bool Reports` Report contacts to Touch and Leave. Costs a little, so debris can switch it off.
- `Vector3 VelocityBefore` Velocity before the last step, so before whatever it just ran into slowed it down.
- `Vector3 Spin` Turning speed in radians per second around each axis.
- `Vector3 Center` Centre of mass in the world. The middle, for static things.
- `Fit Fit; Vector3 Offset; BodyKind Kind; float Friction; float Bounce; float Drag; float SpinDrag; int Layer; uint Mask; bool Upright; Vector3 Velocity; bool Sleeping; float ActualMass`
- `void Force(Vector3 force)` Newtons for this tick.
- `void Kick(Vector3 impulse)` An instant kick in newton seconds.
- `Vector3 VelocityAt(Vector3 point)`
- `void Force(Vector3 force, Vector3 at)`
- `void Torque(Vector3 torque)`
- `void Kick(Vector3 impulse, Vector3 at)`

**enum JointKind** `Fixed Ball Hinge Slider Rope Cone`

**component Joint** — Holds a body to another one, or to the world: doors, ropes, suspension, ragdolls.
- `Body To` The body on the other side. Empty means the world.
- `Vector3 Anchor` Where it is held, relative to this node.
- `Vector3 FarAnchor` For ropes: the far end, relative to the other body or the world.
- `Vector3 Axis` Hinge or slide axis, relative to this node.
- `Vector2 Limits` Limits in degrees for hinges, metres for sliders and ropes. Equal values mean free.
- `Vector2 Cone` Degrees a cone may swing and twist.
- `float Spring` Softness: bounces per second at the limit, 0 is stiff.
- `float BreakForce` Newtons it survives, 0 never breaks.
- `float Friction` Newton metres that resist turning: a stiff door, a limb that is limp but not loose.
- `float Value` Current angle in degrees, or distance in metres.
- `JointKind Kind; float Damping; float MotorForce`
- `event Action Broken`
- `void Drive(float speed)` Drive at a speed: degrees or metres per second.
- `void DriveTo(float target)` Drive towards an angle or distance.
- `void Release()`

**component Character** — A person-shaped mover: walks, climbs steps, slides down steep slopes, rides platforms and pushes things. Set Wish and call Jump, or drive Velocity yourself from Tick with Auto off.
- `float Grip` How quickly it reaches the wished speed, in m/s².
- `float Push` Newtons available for pushing things.
- `bool Auto` Applies gravity, Wish and jumps. Off leaves Velocity to you.
- `Vector3 Wish` Where it wants to go: direction times 0 to 1, in the world.
- `bool Swims` Swims where the water is too deep to stand, and climbs out over low edges by itself. Off walks on the bed.
- `float SwimSpeed` Metres per second in the water at a walking Speed; about half as much again when Speed is that of a runner.
- `bool Swimming` In water too deep to stand in. Point Wish down to dive.
- `float Deep` Metres of water above its feet, 0 when dry.
- `int Surface` The Shape.Material number it stands on.
- `float Height; float Radius; float Speed; float AirControl; float JumpHeight; float Gravity; float StepHeight; float MaxSlope; float Mass; uint Mask; Vector3 Velocity; bool Grounded; Vector3 GroundNormal; Component Ground`
- `event Action<float> Landed` Speed of the last landing, for effects and falling damage. Raised once per landing.
- `void Jump()` Jump now, or as soon as it lands within a moment.
- `bool Resize(float height)` Change height for crouching. False when there is no room to stand up.

**component Zone** — Raises events when something enters or leaves a volume: pickups, checkpoints, doors, damage.
- `IEnumerable<Node> Inside` Everyone in the volume right now.
- `Vector3 Size; bool Round`
- `event Action<Node> Entered`
- `event Action<Node> Left`

## Rigs

**component FirstPerson** — Walk and look through the eyes of a Character: WASD or stick, Shift runs, Ctrl crouches, Space jumps.
- `float EyeHeight` Eyes above the feet.
- `float Bob` How much steps move the view, 0 for none.
- `bool Control` Off while a menu or a cutscene is open.
- `float Yaw` Where it looks. Others in a network game know it too, to turn the figure they see.
- `float Pitch` Degrees, positive looks down.
- `bool Sounds` Footsteps by themselves. Add a Steps component to change them.
- `bool Grounds` The feet find the ground, stand still while they stand, and step around when it turns. Add a Feet component to change how.
- `float WalkSpeed; float RunSpeed; float CrouchSpeed; float Fov; float Lean; Camera Camera; Character Body; bool Crouching; bool Running; Vector3 Look`
- `event Action<float> Stepped` Raised at every footstep with the ground speed.
- `void Kick(float up, float side = 0)` Turn the view suddenly, for recoil. It settles back by itself.

**component ThirdPerson** — Moves a Character and looks at it from behind. The mouse or right stick turns the camera around it.
- `float Height` What it looks at, above the feet.
- `float Shoulder` Metres the camera sits to the right, for aiming past the shoulder.
- `bool Strafe` Faces the way the camera looks instead of the way it walks.
- `bool AlwaysRun` Runs unless Shift is held, instead of the other way round.
- `bool Moves` Off leaves the moving to you, for riding, swimming or flying: only the camera follows.
- `float Pace` Multiplies both speeds: slower behind a shield, or through deep snow.
- `Component Watch` Somebody to keep in view, such as an enemy: the camera turns by itself so that both are in the picture.
- `float Heading` Degrees it faces from +Z. Set it after moving the figure yourself.
- `float WalkSpeed; float RunSpeed; float Distance; float Fov; bool Control; Camera Camera; Character Body; float Yaw; float Pitch`

**component Gait** — Chooses the animation of a walking figure from what its Character does. Put it next to the Animator. Names that the model does not have are skipped.
- `string Swim` In deep water: moving, and staying in place.
- `float WalkSpeed` Speeds in m/s at which walking and running look right. 0 measures it from the feet in the animation.
- `bool Sounds` Footsteps by themselves. Add a Steps component to change them.
- `bool Grounds` The feet find the ground, stand still while they stand, and step around when it turns. Add a Feet component to change how.
- `bool Control` Off while something else plays, such as sitting or climbing.
- `string Idle; string Walk; string Trot; string Run; string Jump; string Fall; string Land; string Tread; float RunSpeed`

**component Chase** — Follows something that moves fast: cars, boats, planes, balls. Goes on the camera's node.
- `float Aim` What it looks at, above the target's origin.
- `float Follow` How quickly it swings behind the target.
- `float Rush` Degrees the view widens at 300 km/h.
- `float Bank` Also rolls and pitches with the target, for planes and spaceships.
- `Node Target; float Distance; float Height; float Fov`
- `void Reset()` Jump behind the target.

**component MapCamera** — Looks down on a map: strategy, city builders, action seen from above. WASD, arrows or the screen edge move, the wheel zooms, the middle button or Q and E turn. Letters = false keeps the letters for the game.
- `Node Target` Followed when set, otherwise the player moves the view.
- `Vector2 Tilt` Degrees it looks down, close up and far away.
- `bool Edges` Moves at the edge of the screen.
- `bool Letters` WASD, Q and E move and turn it too. Without them the arrows, the edges, the mouse and the gamepad do, and the letters are free for orders.
- `Vector2 Limit` Half the size of the area the focus stays in. Zero is unlimited.
- `Vector3 Focus; float Distance; float Nearest; float Farthest; float Yaw; bool Control`

**component SideCamera** — Watches from the side: platformers, fighting games, 2.5D. The world runs along X.
- `Vector2 Slack` Metres the target may move before the view follows.
- `float Ahead` Metres it looks ahead at full speed.
- `Node Target; float Distance; float Height`

**component Orbit** — Turns around a thing while the mouse drags: product views, character screens, planets. Drifts slowly when left alone.
- `float Drift` Degrees per second while nobody touches it.
- `Node Target; Vector3 Focus; float Distance; Vector2 Zoom; float Yaw; float Pitch; Vector2 PitchLimit`

**component FreeCamera** — Flies anywhere: WASD, Q and E for down and up, Shift is fast. For looking around while building.
- `float Speed`

## Hands

**struct Hold** — How a hand holds something: a bar that runs through the closed hand, in the space of the item. At is the middle of the bar where the hand is, Along points out of the hand on the side of the thumb, Palm from the bar to the palm. The fingers close until they touch a bar this thick.
- `new Hold(Vector3 At, Vector3 Along, Vector3 Palm, float Radius = 0.018)` How a hand holds something: a bar that runs through the closed hand, in the space of the item. At is the middle of the bar where the hand is, Along points out of the hand on the side of the thumb, Palm from the bar to the palm. The fingers close until they touch a bar this thick.
- `Vector3? Finger` Where the tip of the index finger rests, such as on a trigger. Without it that finger closes like the others.
- `Vector3 At; Vector3 Along; Vector3 Palm; float Radius`
- `static Hold Mix(in Hold a, in Hold b, float t)` A hold between two others, for a hand that moves from one to the next.

**component Grip** — Both hands of a figure on what it holds: a rifle, a tool, a wheel, a rail. Put it next to the Animator, say where the handles are and move the item. Arms, wrists and every finger follow.
- `Hold? Right` What each hand holds. The ones given here fit a pistol grip at the origin and a handle in front of it. Null leaves a hand to the animation.
- `float RightWeight` 0 leaves a hand to the animation.
- `Vector3 RightElbow` Where the elbows go, relative to the figure.
- `Node Item; Hold? Left; float LeftWeight; Vector3 LeftElbow`

**component Held** — Keeps a node in the fist or on the forearm of a figure. ModelView.Hold and Strap make it.
- `bool Strapped` On the forearm like a shield, not in the hand.
- `bool Both` The other hand closes around it as well. Bringing it there is up to the movement.
- `float Thick` How thick the handle is.
- `float Tilt` Turns the item in the fist, in degrees: positive lifts the point of a sword that hangs down.
- `ModelView View; bool Left; bool InEditor`

## Lake

**component Lake** — Still water at the height of its node: a pond, a mountain lake, a swimming pool, a flooded cellar. On a Terrain it digs its own bed with an uneven shore; anywhere else it fills the basin you build around it. Move the node up or down and the water rises or falls.
- `Vector2 Size` Metres across and along.
- `bool Square` Straight edges and corners, for pools, tanks and canals.
- `float Depth` Metres of water in the middle, where it digs.
- `float Waves` 0 a mirror, .3 a light wind, 1 ruffled all over.
- `float Bank` Metres over which the shore rises to the land around it.
- `float Stones` Boulders and pebbles along the shore.
- `float Reeds` Tall grass that stands in the shallows, in groups.
- `bool Dig` Shapes the Terrain. Off fills the land only where it already lies lower.
- `float Clarity; Color Color; bool InEditor`
- `float Inside(float x, float z)` Metres from the shore: positive on the water, negative on land. The shore on a terrain has bays.
- `float? At(float x, float z)` Its surface, or nothing beside it.

## Movers

**static class Water** — All the water there is: the sea of World.Weather, every River, Lake and Liquid.
- `static bool Any`
- `static Vector3 Flow(float x, float z)` Which way and how fast the water moves at a place, in m/s. Zero in still water.
- `static float Height(float x, float z)` Height of the water at a place, waves included. Below everything where there is none.
- `static float Over(Vector3 at)` Metres of water above a point, 0 when it is dry. Cheap for points high above the sea.
- `static void Heights(ReadOnlySpan<Vector3> at, Span<float> height)` Heights at many places at once, which costs about as much as one.

**component Floats** — Makes the Body on this node float and roll on the waves.
- `Vector3 Size` Size of the hull in metres. Zero takes it from the mesh.
- `float Depth` Share of the hull under water at rest: .2 cork, .5 boat, .9 iceberg.
- `float Drag` How strongly water slows it, sideways more than forwards.
- `float Wet` 0 in the air, 1 as deep as Depth or deeper.
- `Vector3 Offset`

**component Dry** — A space the sea stays out of: the inside of a boat, a dock, a diving bell. Put it on the node of the hull.
- `float Bow` How much it narrows towards the front: 0 a box, 1 a point.
- `float Stern` The same towards the back.
- `Vector3 Size; Vector3 Offset; bool InEditor`

**component Boat** — An engine with a rudder at the stern. Needs a Body and Floats.
- `float TopSpeed` Kilometres per hour at full throttle.
- `float Thrust` Acceleration from standstill in m/s².
- `float Turn` Degrees per second it turns at speed.
- `Vector3 Stern` Where the propeller is.
- `float Throttle` -1 reverse to 1.
- `bool Player` Keyboard and gamepad set Throttle and Steer.
- `float Steer; float Speed`

**component Flyer** — A plane, a drone or helicopter that hovers, or a spaceship that moves every way. Assist holds it steady; with less of it momentum takes over.
- `float TopSpeed` Kilometres per hour.
- `float Thrust` Acceleration in m/s².
- `Vector3 Agility` Degrees per second for pitch, yaw and roll.
- `float StallSpeed` Speed in km/h below which a plane falls.
- `float Assist` 1 flies where it points, 0 drifts like in space.
- `Vector3 Stick` Pitch (positive pulls up), yaw and roll, -1 to 1.
- `float Throttle` 0 to 1 for planes and ships. A ship goes beyond its top speed with more.
- `Vector3 Move` Wished motion right, up and forward for hovering craft, -1 to 1. Ships slide sideways with it.
- `bool Player` Keyboard, mouse and gamepad fly it.
- `Vector2 Pointer` Where the player holds the stick of a ship: -1 to 1 right and up. Draw a mark there.
- `Flyer.Kind Style; float Speed`
- `float Steer(Vector3 way, float eager = 1)` For pilots made of code: turn the nose this way, leaning into the curve. Call it every tick. Returns the degrees still to go.

**enum Flyer.Kind** `Plane Hover Ship`

## Ragdoll

**class Limb** — A bone big enough to matter: an arm, the head, the chest. Smaller ones, such as fingers, count as part of it.
- `Limb Above` What it hangs on. Null for the first.
- `Vector3 Center` Middle and full size in metres, in the axes of the bone.
- `Model.Part Part; string Name; Vector3 Size`
- `static IReadOnlyList<Limb> Of(Model model)` The limbs of a model with a skeleton, from its body outwards. Empty for one without.

**component Ragdoll** — Lets a model with a skeleton go limp: it falls, tumbles, hangs and can get up again. Works for people, animals and monsters, because it measures their bones. A Health on the same node uses it when life runs out.
- `float Mass` Kilograms, shared out over the limbs by their size.
- `float Stiffness` How much joints resist, from 0 like a rag to about 4 for something half awake.
- `bool Settled` True when it fell and lies still.
- `IReadOnlyList<Body> Bodies` The bodies that carry it while it is limp, in the order of Limbs.
- `bool Limp; IReadOnlyList<Limb> Limbs`
- `void Fall(Vector3 velocity = default, Vector3? topple = null)` Go limp in the pose it has now, moving at this speed. Topple is a speed at the head that tips it over instead of letting it sink to its knees; without one it picks a direction.
- `void Kick(Vector3 at, Vector3 impulse)` Kick the limb nearest to a point, in newton seconds.
- `void Rise(float seconds = 0.8)` Take control again and blend from where it lies to the animation.
- `Limb Struck(Vector3 origin, Vector3 direction, out Vector3 point, float slack = 0.02)` The limb a ray meets, for aimed shots at a body that still stands. The collision shape of a Character is only a rough capsule.

**component Fallen** — On the body of a limb: whose it is.
- `Ragdoll Of; Limb Limb`

## Combat

**struct Damage** — One blow: how much, where, and the push it gives in newton seconds.
- `new Damage(float Amount, Vector3 Point = default, Vector3 Push = default, Node From = null)` One blow: how much, where, and the push it gives in newton seconds.
- `string Limb` Name of the bone it hit, "" when it does not matter.
- `bool Whole` It hits all over, like a blast or a fall, instead of in one place.
- `float Amount; Vector3 Point; Vector3 Push; Node From`

**component Health** — Life that can run out. For people, monsters, vehicles, doors and barrels alike. When it does, a Ragdoll on the same node goes limp, a Breakable breaks and an Explosive goes off.
- `float Regain` Life that comes back every second, once nothing has hurt it for Rest seconds.
- `float Head` What a hit on the head counts for.
- `float Arms` What a hit on an arm or a leg counts for.
- `int Team` Which side it is on. Senses look for others. 0 for things that take no side.
- `bool Ignored` Nobody looks for it or aims at it: somebody who gave up, or who waits for their scene.
- `Func<Damage, float> Armour` Changes every blow before it lands: armour, shields, weak spots.
- `static IEnumerable<Health> Living` Everyone alive.
- `float Max; float Life; float Share; float Rest; bool Immune; bool Dead; Damage Last; double HurtAt`
- `event Action<Damage> Hurt`
- `event Action<Damage> Died`
- `static Health Of(Node n)` Whose life something belongs to, limbs of the fallen included.
- `float Take(Damage d)` Take a blow. Returns what it cost. In a network game the owner of the node decides, so for others' things that is only a guess.
- `void Revive()` Back to full life, and on its feet if it had fallen.
- `void Heal(float amount)`

**component Explosive** — Goes off: on a timer, when it hits something, when its Health runs out, or when told to.
- `float Radius` Metres it reaches.
- `float Damage` Harm at the centre. It fades towards Radius, and walls protect.
- `float Force` Speed of what it throws, in m/s. It breaks what is weaker.
- `float Crater` Metres of ground around it that it blows away, of a Terrain, Blocks or a Volume. 0 leaves the ground as it is.
- `float Fuse` Seconds after it starts. 0 waits.
- `float Impact` Goes off when it hits something faster than this, 0 never.
- `Node From` Who gets the blame.
- `event Action Exploded`
- `static void Blast(Vector3 at, float radius = 5, float damage = 140, float force = 16, Node from = null, float crater = 0)` An explosion at a place, with everything that comes with it: fire, sound, harm, broken walls and flying things. crater is how many metres of ground go too.
- `void Explode(Node from = null)`

**component Gun** — Shoots: rifles, shotguns, turrets, blasters. It handles rate, magazine, spread, tracers, marks and sounds. Hold Trigger or call Shoot, and tell it where to aim.
- `float Rate` Rounds a minute.
- `bool Auto` Keeps firing while Trigger is held.
- `float Spread` Degrees shots may be off.
- `float Speed` Metres per second. 0 hits at once, anything else sends a round that flies, and falls with Gravity.
- `float Gravity` Gravity on flying rounds, as a multiple.
- `float Punch` How well it breaks things, as the speed of a hit. Compare with Breakable.Strength.
- `float Push` Newton seconds it gives to what it hits.
- `int Magazine` Rounds before it has to reload, 0 for endless.
- `int Reserve` Rounds left besides those loaded, -1 for endless.
- `Vector3 Muzzle` End of the barrel, relative to the node. Its forward is the way it shoots unless Aim says otherwise.
- `float Flash` Size of the flash, 0 for none.
- `string Sound` A sound, or the start of the names of several to pick from.
- `Node Owner` Whoever holds it. Its shots pass through them.
- `Func<(Vector3, Vector3)> Aim` Where shots start and go, for example the camera's centre. Tracers still leave the muzzle.
- `float Progress` 0 to 1 while it reloads.
- `float Damage; int Pellets; float Range; float ReloadTime; Color Tracer; float Loudness; uint Mask; bool Trigger; int Loaded; bool Reloading; Vector3 End`
- `event Action Fired`
- `event Action Emptied`
- `event Action Reloaded`
- `event Action<Hit, Health> Struck` What it hit, and whose life that was, if anyone's.
- `bool Shoot()` Fire once if it can.
- `void Reload()`

**class Trace** — What somebody knows of somebody else: where they were, which way they went, and since when that has not been checked.
- `Vector3 At` Where they were, and how fast they went.
- `double When` The time at which that was so.
- `bool Seen` In view right now.
- `bool Told` Somebody else said so.
- `Health Who; Vector3 Way`

**component Senses** — Eyes and ears: finds the nearest enemy it can see, remembers where it saw them last, and hears noises. For guards, animals and monsters.
- `float Sight` Metres it can see.
- `float Angle` Width of its view in degrees.
- `float Doubt` Seconds in plain view before it is sure. Distance makes it longer.
- `float Memory` Seconds until it gives up on what it no longer sees.
- `float Hearing` Multiplies how far it hears, 0 is deaf.
- `float Eyes` Eyes above the feet.
- `Func<Health, bool> Cares` Whom it looks for. When not set: whoever has a Health of another Team, but no barrels and lamps, which are in team 0 and do not walk.
- `Health Target` Whom it knows about. Null while it is calm.
- `float Alarm` 0 calm to 1 sure.
- `bool Steps` Also hears steps, not only shots and blows, and walls muffle what it hears. A Mind turns it on. Whoever creeps is not heard.
- `IReadOnlyList<Trace> Known` Everyone it knows of and has not forgotten.
- `bool Sees; Vector3 LastSeen; double SeenAt`
- `event Action<Health> Noticed`
- `event Action Lost`
- `event Action<Vector3, Node> Heard` A noise and who made it, if known.
- `static void Noise(Vector3 at, float reach, Node from = null)` Make a noise that carries this many metres, and half as far through walls.
- `void Tell(Health who)` Tell it about someone, as a comrade or an alarm would.
- `void Forget(Health who)` As if it had never seen them.
- `bool Views(Health h, float slack = 1)` How visible someone is from here: 0 hidden, 1 in full view.

## Vehicle

**enum Drive** `Front Rear All Tracks`

**struct Ground** — What a tyre stands on. Water is the depth in metres above the texture of the surface.
- `new Ground(float Grip = 1, float Rolling = 0.013, float Water = 0, float Rough = 0)` What a tyre stands on. Water is the depth in metres above the texture of the surface.
- `float Grip; float Rolling; float Water; float Rough`

**class Wheel** — One corner of a vehicle: spring, tyre and brake.
- `Vector3 Mount` Centre of the wheel when the vehicle rests, relative to its node.
- `float Grip` Friction on dry and wet road. A family car has 1, a race car 1.6.
- `float WetGrip` Friction on dry and wet road. A family car has 1, a race car 1.6.
- `float PeakSlip` Slip at which the tyre pulls hardest: share of the speed forwards, degrees sideways. More forgives more.
- `float PeakAngle` Slip at which the tyre pulls hardest: share of the speed forwards, degrees sideways. More forgives more.
- `float Brake` Share of the braking force, and whether the handbrake holds it.
- `float Travel` Metres the spring may move up and down.
- `float Spring` Bounces per second: 1.2 soft saloon, 2 sports car, 3 race car.
- `float Damping` 0 keeps bouncing, .5 firm, 1 dead.
- `Node View` A node with the wheel mesh, its axle along X. Or the name of a part of the ModelView on the vehicle.
- `float Turning` Radians per second.
- `float Pressed` Metres the spring is pressed in from rest.
- `float Load` Newtons on the ground.
- `float Sliding` 0 gripping, 1 fully sliding.
- `Vector2 Speed` Speed of the ground under it in m/s, forwards and to the right.
- `float Radius; float Width; bool Steers; bool Driven; bool Handbrake; string Part; bool Grounded; float SteerAngle; Vector3 Point; Vector3 Normal; Ground Ground`

**component Vehicle** — Anything that drives: cars, trucks, tanks, bikes with side wheels, rovers. Set Power, TopSpeed and Wheels, give it a Body or let it make one, then set Throttle, Brake and Steer each tick, or add a Driver. Weight shift, slides, wheelspin and aquaplaning come out of the tyre model.
- `float Mass` Kilograms.
- `float Power` Kilowatts.
- `float TopSpeed` Kilometres per hour in the last gear.
- `float ShiftTime` Seconds without drive during a gear change.
- `float SteerLock` Largest angle of the front wheels in degrees.
- `float CenterHeight` Metres above the bottom of the wheels. Lower corners flatter.
- `float Balance` Share of the weight on the front wheels.
- `float AntiRoll` How strongly the two sides are tied together against leaning.
- `float Drag` Drag area in m²: 0.65 car, 1 race car with wings, 6 truck.
- `float Downforce` Wing area in m² that pushes it down at speed.
- `float Help` Stops the wheels from locking, spinning and the car from turning round.
- `float Brake` Also selects reverse once it stands still.
- `float Steer` -1 left to 1 right.
- `bool Held` Held in place with the engine free to rev, for a starting grid.
- `float Boost` Extra push as a share of the engine, for boosts.
- `Func<Hit, Ground?> GroundAt` What the wheels stand on. Return null to use the default: asphalt that gets wet with the weather, loose soil on terrain.
- `float Speed` Forward speed in m/s.
- `int Gear` -1 reverse, 0 neutral, then 1 and up.
- `float EngineLoad` How hard the engine works, 0 to 1. For sound.
- `Vector3 Push` Acceleration in m/s² in its own axes, smoothed. For cameras and dials.
- `float SlideAngle` Angle in radians between where it points and where it goes.
- `Drive Drive; int Gears; float MaxRpm; bool Automatic; List<Wheel> Wheels; float Throttle; bool Handbrake; Body Body; float Kph; float Rpm; bool Shifting; bool Airborne`
- `Vehicle Axles(float track, float wheelbase, float radius = 0.34, float width = 0.24, float height = -1)` Four wheels: distance between left and right, front and rear, and their size. Front steers.
- `void Place(Vector3 at, Quaternion facing)` Set it down somewhere, standing still.
- `bool Shift(int to)`

**component Driver** — Drives the Vehicle on its node with keyboard or gamepad: WASD or triggers, Space is the handbrake, E and Q change gears.

## Driving

**component Pilot** — Drives the Vehicle on its node along a Spline by itself: rivals, traffic, convoys, police. It brakes for bends as late as its tyres allow, keeps its distance and passes slower cars, with the same physics as the player.
- `float Width` Metres of road it may use.
- `bool Race` Takes the fastest line across the whole road. Off keeps to Lane, like traffic.
- `float Lane` Metres to the right of the middle, when it does not race.
- `float Skill` Share of the grip it dares to use: .5 a careful parent, .9 a racer, 1 perfect.
- `float Limit` Never faster than this in km/h. 0 is no limit.
- `bool Go` Off lets the car roll to a stop, on a starting grid or after the finish.
- `float Along` Metres along the route, metres to the right of its middle, and metres driven in all.
- `float Stuck` Seconds it has been unable to move. Put it back on the road when this gets long.
- `Spline Route; float Aside; float Travelled`
- `void Place(float along, float aside = 0)` Set the car down on its route, standing still.

**component WheelFx** — What wheels do to the world: smoke from sliding tyres, spray from a wet road, dust from soil, and skid marks. Put it next to a Vehicle.
- `float Smoke; float Spray; float Dust; bool Marks`

**component EngineSound** — The sound of a Vehicle: engine, tyres, wind, spray and gear changes. The recordings that come with the engine are used unless you give others.
- `(Sound, float)[] On` Loops under load and off the throttle, with the revolutions each was recorded at, lowest first.
- `float Pitch` Pitch of the whole engine: .6 a truck, 1 a sports car, 1.3 a bike.
- `bool Player` Heard the same everywhere, for the car the player sits in.
- `(Sound, float)[] Off; float Gain; bool Wastegate`

## Nav

**static class Nav** — Finds ways through the world. It looks at the ground with rays, in squares, the first time an area is needed.
- `static float Cell` Metres per square. Half of the narrowest gap that should be used.
- `static float Radius` Size of whoever walks.
- `static float Slope` Steepest slope in degrees.
- `static uint Mask` What it walks on and around.
- `static float Height; static float Step`
- `static void Clear()` Forget everything, after the level changed.
- `static void Clear(Vector3 at, float radius)` Forget one area, after a door opened or a wall fell.
- `static bool Stand(Vector3 near, out Vector3 at, float reach = 4)` The closest place to stand within a few metres.
- `static List<Vector3> Path(Vector3 from, Vector3 to, int budget = 40000)` Corners of the shortest way, without the start. When the goal itself is cut off, like the top of a table or the middle of a fire, the way ends beside it. Null when there is none within the budget of squares.
- `static bool Cover(Vector3 near, Vector3 threat, out Vector3 at, float reach = 14, Func<Vector3, bool> free = null)` A place near someone that a threat cannot see when they duck, and can be shot over or around when they stand up. Closest first.
- `static bool Straight(Vector3 a, Vector3 b)` True when one can walk there in a line.

**component Walker** — Walks a Character to places on its own and keeps clear of others: enemies, crowds, units.
- `float Near` Metres from the goal at which it is satisfied.
- `float Turn` Degrees per second it turns to face its way. 0 leaves turning to you.
- `float Space` Metres it keeps from other walkers.
- `IReadOnlyList<Vector3> Way` The corners still ahead.
- `Vector3? Goal; bool Arrived`
- `event Action<bool> Done` Raised when it gets there, or false when there is no way.
- `void Go(Vector3 to)` Go there. Call as often as you like for a moving goal.
- `void Halt()`

## Terrain

**component Terrain** — A landscape from a grid of heights, drawn in tiles that simplify with distance and solid everywhere. Make it with a function, a height image or the editor's brushes, then level roads into it and ask it for heights.
- `float Grain` Metres between the points of dug ground, rounded so that they fit into Cell. Smaller shows finer edges and costs more.
- `float SoilDepth` Metres of soil over the rock. It lies thinner on slopes.
- `List<Earth> Ores` What else runs through the ground in veins, for digging: coal, copper, crystal. The first three are seen on the walls.
- `Caves Caves` Halls and tunnels that follow from a seed. Give them to the land before you dig in it.
- `byte[] Changes` Everything that was dug, filled and painted in the ground since the land was made, in few bytes. Put it into your save, and give it back to the same land.
- `float Size` Metres along each side.
- `int Cells` Squares along each side, a multiple of 64. Size / Cells is the size of the smallest hill it can hold.
- `Material Material` The Terrain surface chooses rock, grass, sand and snow from slope and height.
- `string Data` File in Assets that keeps the heights and the paint.
- `static Terrain Main` The terrain under everything. Null when the scene has none.
- `float Cell; bool InEditor`
- `Haul Dig(Vector3 at, float radius)` Take a ball of ground away. Returns what came out of it.
- `Haul Dig(Form form)` Take ground away: a shaft, a tunnel, a cellar. Overhangs, arches and caves stay up. It counts at once and is seen and solid two ticks later.
- `Haul Fill(Vector3 at, float radius, Earth of = null)` Put a ball of ground there.
- `Haul Fill(Form form, Earth of = null)` Put ground there: a dam, a ramp, a bridge. It is soil unless you name one of the Ores or Earth.Rock.
- `void Soften(Vector3 at, float radius, float strength = 0.5)` Round off edges and steps in dug ground.
- `void Paint(Form form, Earth of)` Turn the ground in a shape into another kind.
- `bool Solid(Vector3 at)` True in the ground, false in the air and in what was dug.
- `float Depth(Vector3 at)` How deep a point lies below the land as it was before anybody dug, in metres.
- `Earth KindAt(Vector3 at)` What the ground is made of at a point.
- `bool Dug(float x, float z)` True where the surface was opened by digging or filling.
- `float Height(float x, float z)` World height of the ground at a point on the map.
- `bool Pick(Vector2 screen, out Vector3 point)` The land under a point of the interface, such as Ui.Mouse: where to build, where to send units. Whatever stands on the land does not matter.
- `bool Pick(Vector3 from, Vector3 way, out Vector3 point, float far = 5000)` Where a ray meets the land.
- `Terrain Shape(Func<float, float, float> height)` Set every height with a function of world x and z, in metres.
- `void Edit(Vector3 at, float radius, Func<float, float, Vector2, float> edit)` Change heights inside a circle: edit gets the current height, the distance from the centre in 0..1 and the point.
- `void Shape(IReadOnlyList<Vector3> path, float reach, Func<Vector3, float, float> change)` Raise or lower the land along a path. Your function gets a point of the ground and its distance from the path, and returns metres to add.
- `void Level(IReadOnlyList<Vector3> path, float width, float blend = 8, float depth = 0, IReadOnlyList<float> fall = null)` Cut and fill along a path so a road or river lies level across, blending into the hills beside it. For a road that leans into its bends, fall says for each point how much the ground drops per metre to the right.
- `Terrain Erode(float amount = 1, int seed = 1)` Let rain carve the land: gullies, sharp ridges and soft valley floors. About a second for a thousand squares a side; Save the result when a world is large.
- `Stuff Stuff(Vector3 at)` What a foot meets at a point, also in a cave and on ground that was dug.
- `Stuff Stuff(float x, float z)` What a foot meets there, by the same rules as the Terrain surface.
- `void Paint(Vector3 at, float radius, Color cover, float strength = 1)` Cover for a circle: red is path, green is grass, blue is rock. Black gives the choice back to the surface.
- `void Paint(Vector3 at, float radius, Func<Vector2, (Color, float)> choose)` Cover inside a circle, chosen point by point: your function gets world x and z and returns the cover and how strongly it goes on.
- `void PaintPath(IReadOnlyList<Vector3> path, float width, Color cover, float strength = 1)` Cover along a path. Its edge is soft over a quarter of the width.
- `Color Cover(float x, float z)` What was painted at a point: red path, green grass, blue rock.
- `void Save(string path)` Write heights and paint to a file in Assets and remember it.
- `Vector3 On(float x, float z, float above = 0)`
- `Vector3 Normal(float x, float z)`
- `bool Covers(float x, float z)`
- `void Raise(Vector3 at, float radius, float metres)`
- `void Flatten(Vector3 at, float radius, float strength = 1)`
- `void Smooth(Vector3 at, float radius, float strength = 0.5)`

## Flora

**static class Flora** — Trees, bushes and grass grown from a seed. Every mesh has a name, so scene files can store it.
- `static Material OakLeaves; static Material BirchLeaves; static Material BushLeaves; static Material PineNeedles; static Material PalmLeaves; static Material FernLeaves; static Material GrassBlades; static Material Petals; static Material OakBark; static Material BirchBark; static Material PineBark; static Material PalmBark`
- `static Mesh Oak(int seed = 1, float height = 9)` A leafy tree with a real branch structure.
- `static Mesh Dead(int seed = 1, float height = 7)` Bare trunk and branches.
- `static Mesh Grass(int seed = 1, float height = 0.32, int blades = 130)` A square of grass blades, 2 metres wide. blades per square metre.
- `static Material Blades(Color color)` Grass of another colour, for Crop.Material: dry steppe, moor, alien red.
- `static Mesh Birch(int seed = 1, float height = 11)`
- `static Mesh Pine(int seed = 1, float height = 14)`
- `static Mesh Palm(int seed = 1, float height = 8)`
- `static Mesh Bush(int seed = 1, float height = 1.2)`
- `static Mesh Fern(int seed = 1, float height = 0.6)`
- `static Mesh Flowers(int seed = 1, float height = 0.35, int count = 5)`

## Scatter

**class Crop** — One kind of thing that a Scatter spreads: a tree species, a rock, a grass.
- `Mesh[] Meshes` Variants. Each place gets one of them at random.
- `Mesh[] Far` Lighter versions of the same variants, used beyond Near.
- `Material Material` Replaces the materials of the meshes.
- `float Every` Average metres between neighbours.
- `float Regular` 0 anywhere, 1 in rows and columns. Carpets such as grass need some, or they have holes.
- `Vector2 Size` Smallest and largest scale.
- `float PictureFrom` Beyond this many metres only a flat picture of each one is drawn, for every one on the terrain up to the horizon. For trees that stand upright. 0 never does, and Distance ends it.
- `float Distance` Metres from the camera at which it fades out.
- `float MaxSlope` Steepest ground in degrees.
- `Vector2 Heights` Lowest and highest ground.
- `float Groves` 0 spreads evenly, 1 grows in groves with clearings between.
- `bool Tilt` Stand on the slope like grass and rocks instead of upright like trees.
- `float Sink` How deep it sits in the ground, in metres.
- `bool KeepOffPaths` Stay away from painted paths and rock.
- `Shape Solid` Solid part of each copy, near the camera only.
- `Func<Vector3, float> Where` 0 nowhere to 1 everywhere, for a point on the ground.
- `Func<Vector3, float> Tall` How tall it grows at a point on the ground, 1 is normal: short grass on a village green, low trees near the snow.
- `int Seed` What it is, for hits: Hit.Surface.
- `float Near; float GroveSize; bool Shadows`

**component Scatter** — Covers the land with thousands of plants, stones or anything else. Only the surroundings of the camera exist at any time, and the same place always gets the same things, so a world can be as large as you like.
- `List<Vector3> Clearings` Clear circles: x, z and radius of places where nothing grows.
- `List<Crop> Crops; bool InEditor`
- `void Regrow()` Grow everything again after the land or the crops changed.
- `Scatter Add(Crop crop)`

## Spline

**component Spline** — A smooth line through points: roads, rails, patrols, camera moves, rivers. Distances are in metres along it.
- `List<Vector3> Points` Relative to the node.
- `IReadOnlyList<Vector3> Line` The curve as points about a metre apart, in the world.
- `bool Closed; bool InEditor; float Length`
- `void Refresh()` Call after changing Points in place.
- `static List<Vector3> Smooth(IReadOnlyList<Vector3> p, bool closed, float step = 1)` Points about a metre apart on the smooth curve through a few.
- `(Vector3, Quaternion) Pose(float metres, float right = 0, float up = 0)` Position and heading, for placing things along it.
- `float Nearest(Vector3 to, float near = -1, float reach = 60)` Metres along the line to the point closest to a place. near limits the search to the surroundings of an earlier answer.
- `float Bend(float metres, float span = 8)` 1 / radius of the bend in the plane, positive to the right.
- `void Along(float every, Action<float, Vector3, Quaternion> place, float right = 0, float up = 0)` Repeat something along the line, such as posts or lamps. place gets the distance, position and heading.
- `Vector3 At(float metres)`
- `Vector3 Direction(float metres)`

**enum AtEnd** `Stop Again Back` What a Traveller does at the end of its way.

**component Traveller** — Moves its node along a Spline at a steady speed: marching soldiers, patrols, trains, lifts, birds, a flying camera. A figure with a Gait steps as fast as it moves, so thousands of metres and hundreds of walkers need no code and no physics. People who find their own way use Walker, cars use Pilot.
- `float Speed` In m/s.
- `float Aside` Metres to the right of the line, and above it.
- `bool OnLand` Stands on the land under the line instead of on the line.
- `float Along` Metres from the start of the line. Set it to begin somewhere else.
- `bool Arrived` At the end of a way that stops there.
- `Spline Route; float Above; AtEnd End`
- `event Action Reached` Raised at the end of the line, every time it gets there.
- `Vector3 Ahead(float seconds)` Where it will be in some seconds, for aiming ahead of it.

**enum Sides** `None Left Right Both`

**component River** — A river along the Spline on the same node. It digs its own bed, runs downhill from the first point to the last, foams where it is steep, and carries whatever swims.
- `float Depth` Metres from the surface to the bed in the middle.
- `float Speed` Metres per second on level ground.
- `float Bank` Metres over which the bank rises to the land beside it.
- `float Stones` Boulders and pebbles in the bed and along the banks.
- `bool FitTerrain` Find its own height in the land. Off takes the heights of the points.
- `float Width; float Clarity; float Waves; Color Color; bool InEditor`
- `float Distance(float x, float z, float reach = 40)` Metres from the middle of the river, or infinity further than reach.
- `(float, Vector3)? At(float x, float z)` Its surface and the way it flows in m/s, or nothing beside it.

**component Road** — A road along the Spline on the same node. It levels the terrain under itself and brings kerbs, shoulders and rails.
- `float Wear` 0 new, 1 cracked and patched.
- `float Bank` Degrees it leans into bends, for a bend of 100 m radius.
- `float Blend` Metres of gravel or dirt beside it, where the terrain blends in.
- `Sides Rails` Crash barriers, seen in the direction of the line.
- `float RailGap` Metres from the edge of the road to the crash barrier.
- `bool Kerbs` Red and white kerbs in tight bends.
- `Material Material` Replaces the painted asphalt. Coordinates are metres across and along.
- `float Width; int Lanes; bool FitTerrain; bool InEditor`
- `float Lean(float metres)` Lean at a distance, in radians. Positive lowers the right side.
- `Vector3 On(float metres, float right = 0, float up = 0)` A point on the surface: metres along, metres right of the middle.

## Fx

**static class Fx** — Ready-made effects with real depth: baked gas that every light shades, sparks, debris and marks. One line each. They bring their own sounds, see Foley.Volume. Use Physics.Blast to push things around.
- `static Mesh Beam` A thin glowing rod, a metre long, that points along +Z.
- `static Texture Dot` Soft round dot.
- `static Texture Wisp` A soft dot torn by noise, for mist, breath, steam and dust. Many faint ones look best.
- `static int MaxMarks`
- `static void Explosion(Vector3 at, float radius = 4, bool debris = true)` A fireball of about this radius in metres, with flash, shock wave, sparks, debris, smoke and a scorch mark. Where there is no gravity nothing rises or falls: it bursts to all sides.
- `static void Smoke(Vector3 at, float size = 1, Color? color = null, int count = 3)` A puff of smoke or steam.
- `static void Dust(Vector3 at, float size = 1, Color? color = null, float strength = 1)` Earth thrown up by an impact, a landing or a skid.
- `static void Sparks(Vector3 at, Vector3 direction, int count = 24, Color? color = null, float speed = 1)` Hot metal flying off in a direction. Bounces on what the camera sees.
- `static void Muzzle(Vector3 at, Vector3 direction, float size = 1, Color? color = null)` Flash and smoke of a gun at the end of its barrel.
- `static void Tracer(Vector3 from, Vector3 to, Color? color = null, float speed = 420)` The streak of a bullet. Only for show: it takes a moment to arrive.
- `static void Puff(Vector3 at, Vector3 way, Color color, float size = 1)` A small burst of dust or cloth where something soft was hit.
- `static void Crumbs(Vector3 at, Vector3 way, Color color, float size = 1, Stuff of = Dirt)` Ground or a block that comes away: crumbs that fall and bounce, a little dust in its colour, and its sound. For digging: Fx.Crumbs(hit.Point, hit.Normal, land.Dig(hit.Point, 1.5f).Most.Color).
- `static Color DustOf(Node node, Vector3 at)` Colour of the dust a thing gives off when it is hit there. Landscapes give the colour of their soil.
- `static void Impact(Hit hit, float size = 1)` What a bullet or a hard knock does to a surface: sparks from metal, splinters from wood, earth from the ground, a splash from water. A mark stays.
- `static void Splash(Vector3 at, float size = 1)` Water thrown up by something falling in: a crown, a column that follows it, drops and foam that spreads. size 1 is a person.
- `static void Flash(Vector3 at, Color color, float power, float range, float hold = 0, float fade = 0.15, float size = 0.3)` Light that is gone in a moment.
- `static void Debris(Vector3 at, float reach = 3, int count = 10, Material material = null, float size = 0.16)` Chunks that fly out, bounce and vanish.
- `static Decal Mark(Hit hit, Texture map, float size, Color? color = null, float seconds = 30)` A mark on a surface that fades away after a while. Old ones go first when there are many.
- `static Node Fire(Vector3 at, float height = 1.5, bool smoke = true, bool light = true, Node parent = null)` A fire of about this height in metres, with embers, smoke and flickering light.
- `static Node SmokeColumn(Vector3 at, float width = 1, Color? color = null, Node parent = null)` Smoke or steam that keeps rising: chimneys, wrecks, vents.
- `static Gas Blaze(Vector3 at, float height = 1.5, Node parent = null)` A fire that really burns: its flames lick around what stands in them, its smoke gathers under a ceiling and drifts with the wind. One of 1.6 m costs about 2 ms at 1080p on an integrated chip, so take it for those that someone stands before, and Fire for the rest. Change it through its Gas, and with the Vent in it.
- `static Gas Plume(Vector3 at, float width = 0.5, Color? color = null, Node parent = null)` Smoke that really rises, whirls and runs around things. color white makes it steam. Change it through its Gas, and with the Vent in it.
- `static Gas Fireball(Vector3 at, float radius = 1)` A ball of fire that swells, rolls up into the sky and turns to smoke, all of it simulated: it goes around walls and lights the whole place. It is gone after some ten seconds. It neither hurts nor throws anything: that is up to Explosive.Blast.
- `static Jet Jet(Node parent, Vector3 local, float length = 2, float radius = 0.15, Color? color = null, float brightness = 22)` A jet of flame along the node's forward direction: rockets, thrusters, exhausts. Change Power while it burns.
- `static void Gas(Particles p, string sheet, Color color, Color? glow = null, float power = 0)` Set particles up for one of the baked sheets: explosion, smoke, dust or fire. glow is the colour of the hottest gas.
- `static Particles Shared(string name, Action<Particles> setup)` An emitter that lives as long as the scene and only emits with Burst.

**component Flicker** — A light that flickers like fire.
- `float Size` Metres from the middle to the edge of what glows.
- `Color Color; float Power; float Range; bool Shadows; float Amount`

**component Jet** — A jet of flame with real depth along the node's forward axis, with light and heat haze.
- `Color Color` Colour of the hottest part. The rest shifts towards red, or deeper blue.
- `float Diamonds` Bright knots behind a rocket nozzle.
- `float Speed` Speed of the flame in metres per second.
- `float Power` 0 off, 1 full thrust.
- `float Length; float Radius; float Brightness; float Turbulence; bool Light; bool InEditor`

## Particles

**enum ParticleLook** `Soft Distort Simple Lit Gas` Gas is for the baked sheets in engine/effects: smoke and fire that any light can shade.

**component Particles** — Thousands of small pictures simulated on the graphics card.
- `float Rate` Per second. 0 only emits with Burst.
- `float Grow` Size at the end compared to the start.
- `float Random` Variation of size and direction.
- `Vector3 Velocity` Speed along each axis of the node.
- `float Spread` Speed in every direction.
- `float Turn` Angle at birth. 1 is any angle, 0 keeps every picture upright.
- `float Streak` Stretches along the movement, for sparks and rain.
- `float Drag` 1 never slows down, .9 stops quickly.
- `float FadeIn` Fraction of life to fade in and to begin fading out.
- `bool Collide` Bounce off what the camera sees.
- `bool Volume` Emit anywhere inside the node's box (its scale is half the size) instead of from its centre.
- `Vector2 Sheet` Frames of the picture as columns and rows, played once over the life unless Fps is set.
- `float Fps` Repeat the frames at this speed, every particle from another start.
- `Material Material; ParticleLook Look; int Max; float Life; float LifeRandom; float Size; float Spin; Vector3 Gravity; float FadeOut; float Bounce; bool Sorted; bool InEditor`
- `void Burst(int count, Vector3? at = null, Vector3? direction = null, Color? color = null, float size = 1)` Emit some at once, here or somewhere else.

**component Trail** — A ribbon left behind by a moving node: sword swings, tyre smoke, light trails.
- `float Width; float Life; Color Color; Color End; Texture Map; bool Add; bool Emitting`

## Destruction

**class Fracture** — A mesh split into stones that fit together. Cuts are computed once per mesh and shared.
- `Fracture.Piece[] Pieces`
- `static Task<Fracture> Of(Mesh mesh, int pieces = 14, Material outside = null, Material inside = null, int seed = 1)` Cut a closed mesh into about this many pieces. Runs in the background; the same request always gives the same pieces.

**class Fracture.Piece**
- `new Fracture.Piece(Mesh Mesh, Vector3 Center, Vector3 Size, float Volume, int[] Neighbours)`
- `Mesh Mesh; Vector3 Center; Vector3 Size; float Volume; int[] Neighbours`

**component Breakable** — Breaks into pieces when it is hit hard enough, shot or caught in a blast. Static things break bit by bit: only what was hit comes loose, and whatever no longer rests on anything falls.
- `float Strength` Speed in metres per second at which another body breaks it, for a body of its own weight. Lighter ones have to be faster.
- `Material Inside` What it looks like inside. Same as outside when not set.
- `float Reach` Metres around a hit in which a static object comes apart.
- `float Life` Seconds until loose pieces vanish, 0 keeps them.
- `int Pieces; Color Dust`
- `event Action<Vector3> Broke`
- `void Break(Vector3 at, Vector3 push = default, float reach = 0)` Break it at a point. push is the speed the pieces get, on top of their own. reach replaces Reach for this hit.

**component Supported** — Rests on what is below it: roofs, upper floors, towers, bridges. When enough of that is gone it falls, and what stood on it comes down too. Put it on static things that a Breakable holds up. With a Breakable of its own it shatters when it lands.
- `float Share` It falls when less than this share of what held it is left.
- `float Mass` Kilograms once it falls. 0 works it out as concrete.
- `event Action Fell`
- `void Fall()` Let it go now.

## Dents

**component Dents** — Metal that bends where it is hit. Meshes of this node and everything under it dent, and parts with a Loose component tear off.
- `float Softness` 1 car bodywork, .2 armour, 2 tin.
- `float Threshold` Speed in m/s below which nothing happens.
- `float Deepest` Metres the surface can move in total.
- `float Damage` All damage so far. A parking bump adds .1, a wall at 50 km/h about 1.
- `event Action<Vector3, float> Hit` Raised with the point and the depth in metres.
- `void Bend(Vector3 at, Vector3 direction, float depth)` Press a dent of some metres into the surface along a direction.
- `void Repair()` As good as new. Parts that fell off stay where they are.

**component Loose** — A part that tears off after enough damage: bumpers, doors, mirrors, wheels, antennas.
- `float Strength` Metres of dents nearby that it survives.
- `float Life` Seconds until it disappears after it fell, 0 keeps it.
- `float Mass; float Strained; bool Off`
- `event Action Fell`
- `void Tear(Vector3 push = default)` Let it fall now, with an extra push in m/s.

**enum Pin** `None Top TopCorners Left Corners`

**component Cloth** — Flags, curtains, capes, sails and nets that hang, blow in the wind and wrap around things.
- `Vector2 Size` Metres, for a plain sheet in the XY plane. Ignored when Mesh is set.
- `float Detail` Metres between threads that move on their own. Smaller is finer and slower.
- `float Mass` Kilograms in all.
- `float Stiffness` 0 hangs like silk, .5 like cotton, 1 like stiff canvas.
- `float Stretch` 0 not at all, 1 like rubber.
- `float Wind` How much of the wind it catches.
- `Func<Vector3, bool> Hold` Chooses pinned points by their place in the mesh, instead of Pinned.
- `Mesh Mesh; Material Material; Pin Pinned; float Damping; bool InEditor`

## Audio

**class Sound** — A recording, or one made from code. Play it anywhere.
- `int Copies` How many of it may play at the same time, loops aside. One more takes the place of the quietest.
- `string Source; float Seconds`
- `static Sound Load(string path)` Load WAV, OGG, MP3 or FLAC.
- `static Sound Pick(string name)` One of several versions, never the same twice in a row: "engine/sounds/hit_wood" picks from hit_wood_0.ogg, hit_wood_1.ogg and so on. A single file works too.
- `static Voice Play(string name, float gain = 1, float pitch = 1, Bus bus = Interface)` Play once by name, with or without the ending: Sound.Play("engine/sounds/reload"). Several versions take turns.
- `static Voice Play(string name, Vector3 at, float gain = 1, float pitch = 1, float range = 60, float near = 1.5)` Play once at a place by name.
- `static Sound Make(float seconds, Func<float, float> wave, int rate = 48000, string name = null)` Compute a sound: a function from seconds to -1..1. name is what "ara hear" calls it, the line of code that made it unless told otherwise.
- `Voice Play(Vector3 at, float gain = 1, float pitch = 1, float range = 60, Bus bus = Effects, float near = 1.5)` Play once at a place. range is where it can no longer be heard, near the distance within which it does not get louder.
- `Voice Play(float gain = 1, float pitch = 1, Bus bus = Interface, bool loop = false)` Play once without a place, for the interface and music.

**class Voice** — A sound that is playing.
- `float Muffle` 0 clear, 1 heard through a wall.
- `float Priority` Counts for more when there are too many sounds at once. Each step is worth 6 dB.
- `Effects Effects` Filters, echo, distortion and more for this one alone.
- `float Behind` How much stands between it and the listener, 0 in the open to 1 behind something thick.
- `float Loud` How loud the recording is at this moment, 0 to 1, whatever its volume. Moves lips and lights.
- `bool Playing; float Gain; float Pitch; Vector3 Position`
- `void Stop(float fade = 0.05)`

**enum Bus** `Master Effects Music Voices Ambience Interface Engine`

**enum Comfort** `Full Comfortable Night` How loud the game may stay. Comfortable turns down what is loud for long. Night also brings up what is quiet.

**struct Level** — How loud a group is right now, in dB below the loudest there can be. LUFS is loudness as people hear it; films stream at -14 to -24.
- `new Level(float Peak, float Now, float Lufs, float LufsRecent, float LufsWhole, float Limited, float Lowered, float Ducked, int Voices, int Heard, int Rays)` How loud a group is right now, in dB below the loudest there can be. LUFS is loudness as people hear it; films stream at -14 to -24.
- `float Peak; float Now; float Lufs; float LufsRecent; float LufsWhole; float Limited; float Lowered; float Ducked; int Voices; int Heard; int Rays`

**static class Audio** — Everything that is heard: groups with their volume and effects, the room, and what stands in the way.
- `static bool RoomByItself` On: rays look for walls and roofs around the listener, and rooms, halls and caves sound like what they are.
- `static bool Walls` On: what stands between a sound and the listener muffles it.
- `static float Enclosed` How closed in the listener is: 0 under the open sky, 1 in a cave.
- `static Vector3 Ears` Where the listener is.
- `static Comfort Comfort`
- `static void Volume(Bus bus, float gain, float muffle = 0)` Volume of a group of sounds, 0 to 1. The player's own choice from the settings comes on top.
- `static void Effects(Bus bus, Effects effects)` What a whole group goes through, null for nothing. Mix puts passing moods on top of it.
- `static void Duck(Bus quieter, Bus under, float by = 9, float above = -42)` One group makes room for another: it gets this many dB quieter while the other is louder than above. Music and ambience do that for voices, and music for explosions, from the start. 0 ends it.
- `static Level Level(Bus bus = Master)` How loud a group is right now.
- `static void Room(float size, float wet, float damping = 0.5)` The room everything is heard in, from now on. Size 0 is outdoors, 1 a cathedral. Without it the engine listens to the walls around the camera and finds the room by itself; RoomByItself turns that on again.
- `static void WriteWav(string path, short[] samples, int channels, int rate)` Save samples as a WAV file.
- `static void StopAll(float fade = 0.3)`

**component SoundSource** — A sound that belongs to a node: engines, rivers, radios.
- `float Near` Distance within which it does not get louder.
- `float Priority` Counts for more when there are too many sounds at once. Each step is worth 6 dB.
- `Effects Effects` Filters, echo, distortion and more for this one alone.
- `bool Spatial` Off plays it the same everywhere.
- `Sound Sound; float Gain; float Pitch; float Range; float Muffle; bool Loop; Bus Bus`

## Foley

**enum Stuff** `Auto Stone Wood Metal Glass Soft Dirt Grass Gravel Sand Snow Water` What a thing sounds like when it is stepped on, hit or broken.

**static class Foley** — The noises of things that touch: steps, knocks and breaks. Materials know what they are made of, so the right sound comes by itself.
- `static float Volume` Loudness of everything here, 0 for none.
- `static Stuff Of(Material m)` What a material is made of: its own Stuff, or a guess from its surface, scan and name.
- `static Stuff Of(Node n, Vector3 at)` What is at this place on a thing. The place matters for landscapes, which are many things at once.
- `static void Step(Vector3 at, Stuff on, float speed = 2, float weight = 1)` One footstep. speed is that of the walker in m/s, weight 1 for a person.
- `static void Hit(Vector3 at, Stuff of, float speed = 4, float kilos = 20)` Two things knocking together at a speed in m/s. Heavier ones sound deeper.
- `static void Break(Vector3 at, Stuff of, float size = 1)` Something coming apart. size in metres.
- `static void Blast(Vector3 at, float radius = 4)` A blast of about this radius in metres. Far away only its rumble arrives, and late.

**component Steps** — Footsteps for anything that walks. It watches the feet of an animated model, two or four of them, or listens to a FirstPerson, and hears what they land on.
- `float Weight` 1 for a person. Horses are 2 or so, a mouse .1.
- `string Sounds` Use these sounds instead of those of the ground, such as "engine/sounds/hoof". One of name_0, name_1 and so on is picked each time.
- `bool Prints` Leave prints in snow, sand and bare earth: boots on two feet, round hooves or paws on four. The oldest vanish first.
- `float Gain`
- `event Action<Vector3, Stuff, float> Stepped` Raised at every step with the place, what is there and the speed.

**component Knocks** — Sounds when the Body on this node hits something, by what it is made of and how heavy it is.
- `Stuff Stuff` What it is made of. Auto asks the material.
- `float Softest` Slower touches in m/s stay silent.

## Ui

**struct Rect**
- `new Rect(float x, float y, float w, float h)`
- `float X; float Y; float W; float H; float Right; float Bottom; Vector2 Center`
- `Rect Middle(float w, float h, float down = 0)` A rectangle of this size in the middle, across and from top to bottom. down moves it that much lower: a title at -200, its button at 120.
- `bool Contains(Vector2 p)`
- `Rect Shrink(float by)`
- `Rect Shrink(float x, float y)`
- `Rect Shift(float x, float y)`
- `Rect CutTop(float h, float gap = 0)`
- `Rect CutBottom(float h, float gap = 0)`
- `Rect CutLeft(float w, float gap = 0)`
- `Rect CutRight(float w, float gap = 0)`
- `static Rect Around(Vector2 center, float w, float h)`

**enum Align** `Left Center Right`

**class Theme** — Colours and sizes of the ready-made controls. Replace Ui.Theme to restyle a whole game.
- `Color Shade` Soft dark edge around light text, so it can be read over any picture. Clear for none.
- `Font Font; Font Strong; float Size; float Radius; float Pad; float Row; Color Text; Color Dim; Color Faint; Color Accent; Color OnAccent; Color Panel; Color Fill; Color Hover; Color Line; Color Danger; Color Good; Color Track`

**struct Act** — What the pointer did to a control.
- `bool Pressed` The button went down on it.
- `bool Clicked` Pressed and released on it, or chosen with the keyboard or gamepad.
- `float Warm` Smoothed 0..1 while hovered or focused, for animation.
- `bool Hover; bool Held; bool Double; bool RightClicked; bool Focused`

**static class Ui** — Everything flat: drawing, text and controls. Call it from Component.Draw, every frame. The screen is always 1080 units high, from the top left, whatever the window size. When several people share it, Width and Height are those of the player's part, see Seats.
- `static float Scale` Pixels per unit.
- `static bool Mirrored` True while the screen runs from right to left, as in Arabic. Layouts turn around by themselves; x still counts from where reading starts.
- `static int Layer` Later layers cover earlier ones, whatever the order of calls. 0 to 3.
- `static Vector2 Mouse` Pointer position in interface units.
- `static bool Navigation` Let the keyboard and gamepad move between controls. Turn on while a menu is open.
- `static float Width; static float Height; static Rect Screen; static Theme Theme; static Vector2 MouseDelta; static bool AnyOpen; static bool Editing`
- `static Ui.Popper AsIs(Rect area)` Things with a real left and right, such as maps, compasses and dials: inside, x runs from left to right in every language, while the area itself lies where the layout puts it. Until the result is disposed.
- `static void Canvas(Texture on, Action draw, Color? background = null, float height = 0, Vector2? pointer = null)` Draw into an image from Texture.Canvas instead of the window. Call it from Component.Draw. The area is height units high, 0 for one unit per pixel. pointer is where the player points, in those units, and makes buttons work. See Screen for a display in the world.
- `static Ui.Popper Clip(Rect r)` Draw only inside a rectangle until the result is disposed.
- `static Ui.Popper Fade(float amount)` Fade everything drawn until the result is disposed.
- `static void Box(Rect r, Color color, Vector4 radii, Color? bottom = null)` Corner radii go clockwise from the top left.
- `static void Shade(Rect r, Color left, Color right, float radius = 0)` A box that goes from one colour on the left to another on the right.
- `static void Shade(Rect r, Color left, Color right, Vector4 radius)` The same with a radius for each corner, clockwise from the upper left.
- `static void Shadow(Rect r, Color color, float blur = 24, float radius = 0, bool glow = false)` A soft shape, for shadows and glows.
- `static void Glass(Rect r, Color tint, float radius = 0)` Frosted glass over the game behind.
- `static void Image(Rect r, Texture texture, Color? tint = null, Rect? uv = null, float radius = 0, float angle = 0, bool add = false, Color? bottom = null)` uv is the part of the image as x, y, width, height in 0..1. A negative width or height flips it. With bottom the tint changes from top to bottom.
- `static void Image(Rect r, Sheet sheet, int frame, Color? tint = null, bool add = false)` A frame of a sheet, see Sheet.Load. Pixel art stays sharp. A flip of the frame is a negative width.
- `static void Arc(Vector2 center, float radius, float width, float from, float sweep, Color color, Color? end = null)` Part of a ring. Angles in degrees, 0 is up, clockwise.
- `static float Measure(ReadOnlySpan<Char> text, float size, Font font = null, float spacing = 0)` Width of one line of text.
- `static float Text(ReadOnlySpan<Char> text, float x, float y, float size, Color? color = null, Align align = Left, Font font = null, float spacing = 0)` One line of text. y is the top of the capital letters' line box. Returns the width.
- `static float Text(ReadOnlySpan<Char> text, Rect r, float size, Color? color = null, Align align = Left, Font font = null, float spacing = 0)` One line of text, centred vertically in a rectangle and cut with an ellipsis when it does not fit.
- `static float Paragraph(string text, Rect r, float size, Color? color = null, Align align = Left, Font font = null, float leading = 1.45, float shown = 340282300000000000000000000000000000000)` Text over several lines. Returns the height it used. shown is how many letters of it are there already, for text that types itself: each stands in its final place from the start.
- `static void Icon(string name, Rect r, float size, Color? color = null)` One of the 1,900 Lucide icons by name, see lucide.dev.
- `static uint Id(ReadOnlySpan<Char> label)` A stable number for a control. Text after ## is not shown but makes it unique.
- `static Ui.Popper Group(object key)` Give the controls inside their own names, for repeated rows.
- `static bool Over(Rect r)` Is the pointer over this, and nothing in front of it?
- `static float Follow(uint id, float target, float rate = 16)` Smoothly follows a target value for a control. For hover effects and sliding panels.
- `static Act Press(uint id, Rect r, bool focusable = true)` The base of every control: watches the pointer and keyboard for a rectangle.
- `static void Focus(string label)` Put the keyboard focus on a control, usually the first of a menu.
- `static bool Toggle(Rect r, string label, ref bool value)` On or off.
- `static bool Choice(Rect r, string label, ref int index, IReadOnlyList<string> options)` A list that opens on click.
- `static void Popup(uint id, Rect r, Action<Rect> content, bool frame = true)` Draw something above everything else while it is open.
- `static Ui.Scroller Scroll(Rect r, string name, float height, out Rect content)` A scrolling area. content is where to draw, already shifted. Dispose to end it.
- `static void Reveal(string name, float y, float rowHeight, float viewHeight)` Bring part of a scrolling area into view. y is measured from the top of its content.
- `static bool Field(Rect r, string label, ref string value, string hint = "", bool live = false, Font font = null, bool frame = true)` A line of text to type in. Returns true when it was changed and confirmed, or on every key with live.
- `static bool Area(Rect r, string label, ref string value, string hint = "", Font font = null)` Several lines of text to type in. The value follows every key. Returns true when Enter is pressed: then it is sent. Shift+Enter begins a new line.
- `static bool Number(Rect r, string label, ref float value, float speed = 0.05, float min = -340282300000000000000000000000000000000, float max = 340282300000000000000000000000000000000, string format = "0.###", Color? mark = null, bool bar = false)` A number to drag sideways or click to type. Holding Shift is finer, Ctrl coarser.
- `static void Box(Rect r, Color color, float radius = 0, Color? bottom = null)`
- `static void Outline(Rect r, Color color, float width = 1, float radius = 0)`
- `static void Circle(Vector2 center, float radius, Color color)`
- `static void Line(Vector2 a, Vector2 b, Color color, float width = 1)`
- `static void Lines(IReadOnlyList<Vector2> points, Color color, float width = 1)`
- `static float ParagraphHeight(string text, float width, float size, Font font = null, float leading = 1.45)`
- `static bool Dragging(uint id)`
- `static bool Button(Rect r, string label, bool strong = false, string icon = null, bool enabled = true)`
- `static bool Slider(Rect r, string label, ref float value, float min, float max, string format = "0.##")`
- `static void Open(uint id)`
- `static bool IsOpen(uint id)`
- `static void Close()`

**struct Ui.Popper**
- `new Ui.Popper(int kind, float old)`
- `void Dispose()`

**struct Ui.Scroller**
- `void Dispose()`

## Menu

**class Settings** — What the player chooses once and every start remembers: picture, window, loudness and controls. Every game has it without asking. PauseMenu shows it, and Settings.Draw puts it into a menu of your own.
- `Comfort Comfort` How far loud and quiet may lie apart.
- `string Language` The player's language, by the name of its file. Empty follows the computer.
- `int Subtitles` What is said, to read along: 0 off, 1 small, 2 medium, 3 large.
- `bool Console` The key left of 1 opens the console, in a shipped game.
- `float Look` Multiplies how fast the view turns.
- `Dictionary<string, Key[]> Keys` Controls that were moved to other keys, by the names given to Input.Bind.
- `List<string> ModsOff` Mods the player switched off, by name.
- `Quality Proven` What Automatic came to on this card, after seeing how long pictures take.
- `static Settings Now` The settings in use. Change them, then call Apply.
- `Quality Quality; bool Fullscreen; bool Vsync; float Master; float Music; float Effects; float Voices; bool InvertY; string Card`
- `static void Apply(bool save = true)` Use and remember the settings as they are now.
- `static void Draw(Rect r)` All settings, drawn into a rectangle about 560 wide and 500 high. Changes take effect at once.

**component PauseMenu** — The menu behind Escape and the Start button: carry on, settings, start over, quit. It stops the game and its sounds while it is open. Add your own entries, and turn Allowed off where it makes no sense, such as on a title screen.
- `static bool Showing` True while any pause menu is open. Look and named controls answer nothing then.
- `Action Restart` What "Start over" does. Null takes the entry away.
- `List<(string, Action)> Entries` More entries, between settings and quit.
- `string Title; bool Allowed; bool Open`
- `event Action<bool> Switched` Raised when it opens or closes.
- `void Show(bool open)`

## Hud

**static class Hud** — Pieces that many games show while playing: a compass, a crosshair with hit marks, where a blow came from, key prompts and marks in the world. Call them from Draw. They use Ui.Theme.
- `static void Hit(bool dead = false)` A shot landed. The next crosshairs show it.
- `static void Hurt(Vector3 from, float amount)` Something hurt the player from there.
- `static void Clear()` Forget old marks, when a level starts again.
- `static void Compass(IEnumerable<(Vector3, string, Color, bool)> marks = null, float y = 40, float wide = 640)` A strip along the top with the directions and marks for places: a point, an icon, a colour, and whether to write how far it is.
- `static void Mark(Vector3 at, string icon, Color color, bool far = true, string label = null)` A mark on a place in the world. It stays at the edge of the screen when the place is out of view.
- `static void Life(Vector3 at, float share, float wide = 44, Color? color = null)` How much life something has left, as a bar over it: Hud.Life(node.Position + Vector3.UnitY * 2, health.Share). Its colour goes from good to danger unless you give one. wide is in interface units.
- `static void Crosshair(float spread, float shown = 1, bool dot = true)` Four lines around the centre that open with the spread, given in degrees, and marks for hits.
- `static void Wounds(Health of)` Arcs that show where blows came from, and edges that darken and redden as life runs out.
- `static float Prompt(string action, string text, float x, float y, Align align = Center, float shown = 1)` A key cap and what it does. Returns how wide it is. Align.Center puts it around x.

## Sketch

**static class Sketch** — Lines, shapes and labels in the world, from any code, to see what it thinks: Sketch.Arrow(from, to), Sketch.Ball(at, 2, "red", seconds: 3). Without seconds they stand until the code draws them again, one frame or one tick. They stay on top of everything, always equally thin. Shipped games do not show them, and pictures only with --sketch.
- `static bool On` Whether anything is drawn. The console switches it with "sketches".
- `static void Box(Vector3 center, Vector3 size, Matrix4x4? place = null, Color? color = null, float width = 1.5, float seconds = 0)` The edges of a box, placed by a matrix.
- `static void Text(Vector3 at, string text, Color? color = null, float seconds = 0)` A few words at a place in the world.
- `static void Watch(string name, object value)` A value to keep an eye on, in the corner of the screen. Numbers get a curve of their last seconds: Sketch.Watch("speed", body.Velocity.Length()).
- `static void Line(Vector3 a, Vector3 b, Color? color = null, float width = 1.5, float seconds = 0)`
- `static void Arrow(Vector3 a, Vector3 b, Color? color = null, float width = 1.5, float seconds = 0)`
- `static void Path(IReadOnlyList<Vector3> points, Color? color = null, bool closed = false, float width = 1.5, float seconds = 0)`
- `static void Ring(Vector3 center, Vector3 axis, float radius, Color? color = null, float width = 1.5, float seconds = 0)`
- `static void Ball(Vector3 center, float radius, Color? color = null, float width = 1.5, float seconds = 0)`
- `static void Box(Bounds b, Color? color = null, float width = 1.5, float seconds = 0)`
- `static void Solid(Shape shape, Matrix4x4 place, Color? color = null, float width = 1.5, float seconds = 0)`

## Net

**class Peer** — Someone in a network game, yourself included. Number 0 is the host.
- `float Ping` Seconds until an answer comes back. The host knows it for everyone, a guest for the host.
- `int Number; string Name; bool Me`

**struct Found** — A game somewhere in the local network.
- `new Found(string Address, int Port, string Name, int Players, int Room)` A game somewhere in the local network.
- `string Address; int Port; string Name; int Players; int Room`

**static class Net** — Games for several people. One of them hosts and plays along, the others join by address or pick from Nearby. Every machine runs the whole game. Things with a Shared component belong to somebody: their machine moves them and decides about them, and all others see the same. Alone, you are the host and own everything, so a game written for the network also works without one.
- `static bool On` In a game with others, or open to them.
- `static bool Hosting` This one opened the game that the others joined.
- `static bool Joining` Trying to join.
- `static bool Decides` This machine decides what belongs to nobody: rounds, scores, monsters. True for the host, and when you play alone.
- `static int Me` Your number. The host is 0.
- `static string Name` What others call you.
- `static int Room` How many may play, the host included.
- `static int Version` Raise it when old and new builds of your game do not understand each other. They cannot meet then.
- `static IReadOnlyList<Peer> Peers` Everyone in the game. Only you when you play alone.
- `static int HostPort` The port others join, once you host.
- `static IEnumerable<Found> Nearby` Open games in the local network and on this computer. Reading it keeps it up to date, so just list it in your menu.
- `static long Traffic` Bytes sent so far.
- `static (float, float)? Trouble` Makes the network worse on purpose, to see how your game feels far away: seconds every packet takes longer, and the share that never arrives.
- `static int Port`
- `event Action<Peer> Came` Somebody else came or went.
- `event Action<Peer> Went` Somebody else came or went.
- `event Action Began` You are in: as the host, or as a guest whose host said yes.
- `event Action<string> Ended` The game with the others is over for you, with the reason in words. "" when you left yourself.
- `static bool Host(int port = 7777)` Open the game to others. What already exists stays, and guests get to see it. False when the network refuses.
- `static void Join(string address, int port = 7777)` Join a game: "192.168.1.20", "play.example.org" or with a port, "10.0.0.5:7778". Began or Ended tells how it went. Over the internet the host's router has to pass the port on, or everyone uses a virtual network.
- `static void Leave()` Go back to playing alone. What belonged to the others goes with them.
- `static void Hear<T>(Action<T, int> act)` Do something whenever a message of this type arrives, with the number of whoever sent it. Components use their own Hear, which ends with them. A message is any small record: record struct Goal(int Team, Node Ball).
- `static void Send<T>(T message, int? to = null)` Tell everyone, yourself included, or only the player with that number. It arrives for sure, and in the order it was sent. Shared nodes and their components can be part of a message. They are null for whoever does not have them any more.
- `static void Kind(string name, Action<Node> make)` Say how something is made that can appear during the game: a player, a monster, a ball. Do this at the start, the same on every machine. The node already has its Shared, so Mine tells whether it is yours.
- `static Node Spawn(string kind, Vector3 at, Quaternion? turn = null, int? owner = null, Action<Node> setup = null)` Make one of a kind on every machine. It belongs to you, or to the player you name if you are the host. What setup gives to its Synced values, a name or a colour, is there from the start for everyone.
- `static Peer Who(int number)`

**class SyncedAttribute** : Attribute — Marks a value that all machines agree on, in any component on a node with Shared. The owner's counts, everyone else receives it. After it changed, Apply runs.

**class OwnerOnlyAttribute** : Attribute — For components that only run on the machine their Shared node belongs to: reading keys, moving the camera, thinking for a monster. Everywhere else they lie still. Without a network they always run.

**component Shared** — Makes a node the same thing on every machine of a network game. It belongs to one player, whose machine moves it and decides about it. The others see it glide along behind. Net.Spawn adds it by itself. Add it yourself to things that every machine builds alike, such as a door or a crate of the level: those belong to the host until somebody takes them.
- `int Owner` The number of the player it belongs to.
- `bool Mine` It belongs to you. Always, when you play alone.
- `bool Moves` Everyone sees where it is. Off for things that never move, or that move the same way by themselves.
- `bool Stays` It stays when its owner leaves the game, and goes to the host.
- `event Action Handed` It went to another player, or came to you.
- `void Take()` Take it over: from now on your machine moves it. For a ball you kick, a car you get into, a crate you push.
- `void Give(int player)` Give it to somebody.

## Maths

**enum Ease** `Linear In Out InOut Back Elastic Bounce Step Smooth Custom` Curves for tweens and films. Step waits and jumps at the end. Smooth is InOut in a tween, and in a film it runs through its points without stopping. Custom is a curve drawn in a film.

**static class Maths**
- `static float Degrees`
- `static float Damp(float from, float to, float rate, float dt)` Approach a target at a rate per second that does not depend on the frame rate.
- `static float AngleDelta(float from, float to)` The shortest signed difference between two angles in radians.
- `static Quaternion Look(Vector3 forward, Vector3? up = null)` Left-handed rotation that points +Z along a direction.
- `static Quaternion Angles(Vector3 degrees)` Rotation from pitch, yaw and roll in degrees. Positive pitch looks down, positive yaw turns right.
- `static Vector3 Around(float degrees)` The level direction at this many degrees from +Z towards +X.
- `static Vector3 Lead(Vector3 from, Vector3 target, Vector3 velocity, float speed)` Where to aim so that a shot of this speed meets something that moves on as it does now. Give the target's velocity minus the shooter's when shots carry it along.
- `static float Clamp01(float v)`
- `static float Lerp(float a, float b, float t)`
- `static float Unlerp(float a, float b, float v)`
- `static float Smooth(float a, float b, float v)`
- `static float Remap(float v, float a, float b, float x, float y)`
- `static Vector3 Damp(Vector3 from, Vector3 to, float rate, float dt)`
- `static Quaternion Damp(Quaternion from, Quaternion to, float rate, float dt)`
- `static float Toward(float from, float to, float step)`
- `static Vector3 Toward(Vector3 from, Vector3 to, float step)`
- `static Vector3 Unit(Vector3 v, Vector3 fallback = default)`
- `static Vector2 Unit(Vector2 v, Vector2 fallback = default)`
- `static Vector3 Flat(Vector3 v)`
- `static Vector3 WithY(Vector3 v, float y)`
- `static Vector2 XZ(Vector3 v)`
- `static Vector3 XYZ(Vector4 v)`
- `static Vector3 ClampLength(Vector3 v, float max)`
- `static Vector3 Across(Vector3 v, Vector3 normal)`
- `static Quaternion Angles(float pitch, float yaw, float roll = 0)`
- `static Quaternion Yaw(float degrees)`
- `static Quaternion Arc(Vector3 from, Vector3 to)`
- `static Vector3 ToAngles(Quaternion q)`
- `static float At(Ease e, float t)`

**struct Color** — An sRGB colour with opacity, as designers and web tools write them. Values above 1 are allowed for light.
- `new Color(float R, float G, float B, float A = 1)` An sRGB colour with opacity, as designers and web tools write them. Values above 1 are allowed for light.
- `new Color(string hex)` From "#rgb", "#rrggbb" or "#rrggbbaa". The text alone does the same wherever a colour is wanted.
- `static Color White; static Color Black; static Color Clear; static Color Gray; float R; float G; float B; float A; Vector4 Linear; Vector3 Linear3; uint Bytes`
- `static Color Parse(string text)` Read "#rgb", "#rrggbb" or "#rrggbbaa".
- `static Color Hsv(float hue, float saturation, float value, float alpha = 1)` A colour from its hue, 0 to 1 around the rainbow, its saturation and its brightness.
- `Color Fade(float a)`
- `static Color Mix(Color a, Color b, float t)`
- `static Color FromLinear(Vector4 v)`

**class Rng** — Random numbers that repeat exactly for the same seed. Use World-independent instances for generation.
- `new Rng(ulong seed)` Random numbers that repeat exactly for the same seed. Use World-independent instances for generation.
- `static Rng Game` Shared game randomness. Pictures, films and tests get the same numbers every time, and so does the code that builds a world: use this and not System.Random.
- `float Value; Vector3 Direction; Vector3 InSphere; Vector2 InCircle; Quaternion Rotation; Quaternion Turn`
- `int Range(int a, int b)` A whole number from a up to but not including b.
- `ulong Next()`
- `float Range(float a, float b)`
- `bool Chance(float p)`
- `T Pick<T>(IReadOnlyList<T> list)`

**static class Noise** — Smooth noise for terrain, placement and motion. All results are in -1..1.
- `static float Fbm(float x, float y, int octaves = 5, float gain = 0.5, int seed = 0)` Several octaves on top of each other.
- `static float Ridged(float x, float y, int octaves = 6, int seed = 0)` Sharp crests and wide valleys, 0..1. For mountains.
- `static float At(float x, float y, int seed = 0)`
- `static float At(Vector3 p, int seed = 0)`

## Serial

**class Property** — One editable value of a component, material or settings object. Scene files and the editor both work from this list.
- `string Section` Heading that starts with this property.
- `string Tip` What the comment in the code says about it.
- `string Name; Type Type; RangeAttribute Range`
- `static Property[] Of(Type type)` Public fields and settable properties, without those marked Hide. The base class comes last.
- `object Get(object of)`
- `void Set(object of, object value)`

**static class Serial** — Turns objects into JSON and back by looking at their properties.
- `static IReadOnlyDictionary<string, Type> Components` Every component of the engine and the game.

**static class Save** — Progress and settings that survive closing the game. Any plain object works.
- `static T Read<T>(string name)` The saved value, or a new one. A damaged file falls back to the previous save.
- `static void Delete(string name)` Forget it. Nothing happens when it was never saved.
- `static void Write<T>(string name, T value)`
- `static bool Exists(string name)`

## More

**component AmbienceZone** — What a place sounds like: a loop that is all around while the listener is inside, and fades over the edge into that of the next zone. The weather and the zones below get quieter by as much as Outside leaves of them.
- `Sound Sound` A loop, such as engine/sounds/cave.ogg.
- `float Outside` What is left in here of the sounds outside: 1 all, 0 none.
- `float Rings` How long the place rings, in seconds. -1 lets the engine find out from the walls.
- `float Share` How much of it one hears here right now.
- `float Gain`

**component StraySounds** — Sounds that turn up around the listener now and then: drips in a cave, creaks in an old house, far shots. On the node of an AmbienceZone they stay inside it. Names = ["engine/sounds/drip"]);
- `List<string> Names` One is picked each time. A name stands for all its versions: "drip" for drip_0.ogg, drip_1.ogg and so on.
- `float Gap` Seconds between two of them on average.
- `float Near` They come from between these two distances.
- `float Height` Up to this much higher or lower than the listener.
- `float Vary` Each one is up to this much higher or deeper, .1 being a tenth.
- `float Gain; float Far`

**component Animator** — Plays the animations of a ModelView with soft changes between them, and points hands, feet or the head at things in the world. Play and Blend are for a figure with a few movements, Moves for one with many, and Gait does all of it for whoever walks around.
- `string Clip` Plays this when it starts. A person who is not told anything stands idle.
- `bool RootMotion` Animations played with Play and Overlay move the figure over the ground, instead of code. In Moves, each state decides for itself.
- `Moves Moves` States and what leads from one to another. Play and Overlay still work on top.
- `string Current` Name of the animation or state that has the most influence now.
- `float Speed; bool InEditor`
- `event Action<string> Moment` A moment of a movement has come, see Moves.On.
- `bool Has(string name)` Whether the model has an animation with this name.
- `void Play(string name, float fade = 0.2, bool loop = true, float speed = 1, bool restart = false, Action done = null)` Change to an animation. Playing the current one again does nothing unless restart is set. Over Moves it plays until Go, or until it ends when it does not loop.
- `void Blend(float value, params (string, float)[] points)` Mix movements by speed in m/s: each comes with the speed at which it looks right, 0 for standing. Steps stay in time with each other and with the ground.
- `void Overlay(string name, string fromBone = null, float fade = 0.15, float speed = 1, bool additive = false, bool hold = false, Action done = null)` Play once on top of everything else, on the whole body or from one bone outwards; "upper body" and "arms" work too. A new one takes the place of the last. Done is called when it begins to fade out, so that another one can take over directly, but not when something else took its place.
- `void Fire(string name)` Something happened just now, such as a hit. The first way in Moves that asks for it uses it up; after a moment it is forgotten.
- `void Go(string state, float fade = 0.2)` Change to a state no matter what leads there.
- `bool In(string state)` Whether any layer is in this state.
- `void Reach(string bone, Vector3 target, float weight = 1, Vector3? pole = null, Quaternion turn = default)` Put a hand or foot on a point in the world. Weight 0 releases it. The knee or elbow bends towards the pole, a point relative to the node. Turn adds a rotation, seen from the node, to what the animation does with the hand: how far the thing it holds is turned from where it would be.
- `void Place(string bone, Vector3 target, Quaternion rotation, float weight = 1, Vector3? pole = null)` The same with the rotation the bone shall have in the world.
- `void LookAt(string bone, Vector3 target, float weight = 1, float limit = 70)` Turn a bone towards a point in the world, within a limit in degrees.
- `void StopOverlay(float fade = 0.2)`

**abstract class Area** : Component — A box or a ball in the level that something belongs to: a look, a sound. It fades in over Blend metres around its edge.
- `bool Round` A ball instead of a box. Its width is Size.X.
- `Vector3 Size` In metres. The scale and the turn of the node count too.
- `float Blend` Metres outside the edge over which it fades in.
- `int Priority` Where areas overlap, the higher one covers the lower one.
- `float At(Vector3 place)` How much of it there is at a place, 0 to 1.

**enum BlockForm** `Cube Glass Leaves Plant Water`

**class Block** — One kind of block for a world of Blocks. It takes its look from a picture file, from a function that paints, or from any Material. The usual ones are ready: Block.Grass, Block.Stone, Block.Planks.
- `new Block(string name)` One kind of block for a world of Blocks. It takes its look from a picture file, from a function that paints, or from any Material. The usual ones are ready: Block.Grass, Block.Stone, Block.Planks.
- `static Block Bedrock` The bottom of the world. Never breaks.
- `string Picture` Image files in Assets for all sides, and for the top and the bottom when they look different.
- `Func<float, float, Color> Paint` The same as functions: u to the right and v down, 0..1, and they get colours back. Light parts stand out a little.
- `Material Material` Any material in place of pictures: Surfaces.Brick(), Surfaces.Scanned(Scan.Slate).
- `float Glow` Brightness of its own light. The nearest ones around the camera really light the world.
- `Color Color` Colour of that light, and of the dust when it breaks.
- `float Hard` For your game: seconds of digging until it breaks. 0 never breaks.
- `bool Mixed` For stone, soil and the like: some blocks show the picture mirrored, so that one does not see it repeat.
- `Stuff Stuff` What it sounds like.
- `static IReadOnlyList<Block> Usual` All of the usual ones.
- `static Block Dirt; static Block Grass; static Block Stone; static Block Cobble; static Block Gravel; static Block Sand; static Block Sandstone; static Block Snow; static Block Ice; static Block Trunk; static Block Planks; static Block Brick; static Block Leaves; static Block Needles; static Block Glass; static Block Coal; static Block Iron; static Block Gold; static Block Crystal; static Block Lamp; static Block Torch; static Block TallGrass; static Block Poppy; static Block Bluebell; static Block Water; string Name; string Top; string Bottom; Func<float, float, Color> PaintTop; Func<float, float, Color> PaintBottom; BlockForm Form; float Roughness; float Metal; bool Solid`

**struct BlockHit** — What a look or a ray at Blocks found.
- `new BlockHit(Block Block, Vector3 At, Vector3 Before, Vector3 Point, float Distance)` What a look or a ray at Blocks found.
- `Vector3 Normal` Out of the side that was hit.
- `Block Block; Vector3 At; Vector3 Before; Vector3 Point; float Distance`

**class BlockColumn** — 32 by 32 blocks of a world and everything over and under them, for the function that makes the world. It runs on many threads and gets only one column at a time, so what it does may depend on nothing but the place and the seed. Places are in blocks of the whole world; what lies outside of the column is left out.
- `int X` The corner of the column. It reaches 32 blocks from there.
- `int Sea` Blocks below this height that hold nothing are under water.
- `int Z; int Size; int Height; int Seed`
- `void Set(int x, int y, int z, Block block)` Put a block there, or air with null.
- `void Fill(int x, int z, int low, int high, Block block)` Everything from low up to, but without, high.
- `bool Is(int x, int y, int z, Block block)` Is this block there?
- `bool Empty(int x, int y, int z)` True when nothing is there yet.

**component Blocks** — A world of blocks that goes on in all directions: hills, caves, trees and water from a seed, or whatever your own function makes. Every block can be broken and placed. The world is made around the camera while one walks, close by in full and coarser far away. One block is one metre.
- `int Height` Blocks from the bottom to the highest place one can build.
- `int Sea` Height of the water in the usual world.
- `float Reach` Metres that one can see.
- `float Full` Metres in which every block is there and solid. Beyond it they are drawn in groups.
- `IReadOnlyList<Block> Kinds` Every kind of block of this world, the usual ones and your own: Kinds = [.. Block.Usual, ruby]. Up to 255.
- `Action<BlockColumn> Make` Makes one column of the world. When you give none it is Blocks.Hills, which you can also call and add to.
- `List<Node> Around` More places around which the world has to be there and solid, such as the other players. It is always there around the camera.
- `static Blocks Main` The blocks of this scene. Null when it has none.
- `byte[] Changes` Every block that was broken or placed since the world was made, in few bytes. Put it into your save, and give it back to a world with the same seed and kinds.
- `string Data` The file in Assets that holds what was built in the editor.
- `int Seed; bool InEditor`
- `event Action<Vector3, Block, Block> Turned` Somebody changed a block: where, what was there and what is there now. null is air.
- `Block At(Vector3 at)` The block at a place, null for air.
- `Block Of(Vector3 at)` The solid block that a point on its surface belongs to.
- `Vector3 Middle(Vector3 at)` The middle of the block that a place lies in.
- `float Top(float x, float z)` World height of the top of the highest solid block over a point on the map.
- `void Set(Vector3 at, Block block)` Put a block there, or take it away with null. It counts at once, and is seen and solid two ticks later.
- `Block Break(Vector3 at)` Take the block away. Returns what it was, null when there was none or it never breaks.
- `bool Place(BlockHit hit, Block block)` Put a block in front of the side that was hit. False when somebody stands there, or something else is in the way.
- `bool Pick(Vector3 from, Vector3 way, out BlockHit hit, float reach = 6)` The first block on a line, exactly: what is under the crosshair. Water is looked through.
- `void Fill(Vector3 from, Vector3 to, Block block)` Fill a box from one block to another, both included. null clears it.
- `int Dig(Form form)` Take away every block with its middle in the shape, except what never breaks. Returns how many that were.
- `int Fill(Form form, Block block)` Put blocks wherever nothing stands in the shape. Plants only go on top of something.
- `int Paint(Form form, Block block)` Turn every block in the shape into another one.
- `static void Hills(BlockColumn c)` Hills, beaches, lakes, snow on the heights, caves, ores and trees. Call it from your own Make when you only want to add to it.

**enum Side** `North East South West` A side of a room. North is +Z and east is +X.

**class RoomPlan** — A room of a Building: a rectangle of its floor plan. Sizes go from the middle of one wall to the middle of the other, so rooms that touch share the wall between them.
- `Vector3 Corner` The south-west corner and the height of the floor, seen from the node of the building.
- `Vector2 Size` Metres to the east and to the north.
- `float Height` Metres from floor to ceiling. 0 takes the one of the building.
- `bool Open` A yard, or a room that is looked into from above.
- `Material Wall` Its own materials in place of those of the building. Lower covers the walls up to Building.Rail.
- `Material Lower` Its own materials in place of those of the building. Lower covers the walls up to Building.Rail.
- `Material Floor` Its own materials in place of those of the building. Lower covers the walls up to Building.Rail.
- `Material Ceiling` Its own materials in place of those of the building. Lower covers the walls up to Building.Rail.
- `string Name`

**class Opening** — A hole in a wall: a door, a window or just a way through.
- `string Other` The room on the other side. Without one, Side says which wall it is in.
- `float At` Metres along the wall from its west or south end to the middle of the opening. Less than 0 is the middle of the wall.
- `float Width` 0 takes the whole wall.
- `float Height` 0 takes the whole wall.
- `float Sill` Metres from the floor to its lower edge.
- `DoorKind? Leaves` The kind of door in it, or none.
- `Door Door` The door in it, to lock, open or listen to. Windows and gaps have none, ask Leaves first when you go through all openings; or keep what Building.Door returns.
- `string Room; Side Side; bool Glass; Material Material; bool Locked`

**class Lamps** — Lamps under the ceiling of a room, in rows.
- `float Bright` 1 lights the room as people light theirs.
- `string Room; int Across; int Along; FixtureKind Kind; Color Color`

**component Building** — Rooms from a floor plan. Say where the rooms are and what is between them, and it builds walls with thickness, floors, ceilings, skirting, door frames, windows with sills and glass, doors that work, lamps, and all that people and shots bump into. var house = World.Building(at, b => { b.Room("hall", 0, 0, 8, 6); b.Room("study", 8, 0, 4, 6); b.Door("hall", "study"); b.Window("hall", Side.South); b.Light("hall", 2, 1); });
- `float Height` Metres from floor to ceiling, for rooms that say nothing else.
- `float Thick` Metres that walls are thick.
- `Material Lower` Of the walls up to Rail, such as wood below and paper above.
- `float Rail` Metres up to which Lower goes, with a moulding along its edge. 0 for none.
- `Material Trim` Skirting, frames and sills.
- `Material Outside` What passers-by see, and the flat roof.
- `float Skirting` Metres that the skirting board is high, 0 for none.
- `float Cornice` A moulding between wall and ceiling, metres high. 0 for none.
- `List<RoomPlan> Rooms; List<Opening> Openings; List<Lamps> Lights; Material Wall; Material Floor; Material Ceiling; Material Roof; bool InEditor`
- `RoomPlan Room(string name, float x, float z, float width, float length, float height = 0, Material wall = null, Material floor = null, Material ceiling = null, float y = 0)` A room whose south-west corner is at x, z and whose floor is at y.
- `Opening Door(string room, string other, float width = 0.95, float height = 2.1, float at = -1, DoorKind kind = Hinged, Material material = null)` A door between two rooms that touch. at counts metres along the shared wall from its west or south end; without it the door is in the middle.
- `Opening Door(string room, Side side, float width = 0.95, float height = 2.1, float at = -1, DoorKind kind = Hinged, Material material = null)` A door to the outside.
- `Opening Gap(string room, string other, float width = 0, float height = 0, float at = -1)` A way through without a door. Width 0 takes the wall away, which joins two rectangles to a room with a corner.
- `Opening Window(string room, string other, float width = 1.3, float height = 1.4, float sill = 0.85, float at = -1)` A window between two rooms.
- `Lamps Light(string room, int across = 1, int along = 1, FixtureKind kind = Pendant, Color? color = null, float bright = 1)` Lamps under the ceiling, in so many columns and rows. bright 1 lights the room as people light theirs, .3 is gloomy.
- `Vector3 Place(string room, float right = 0, float ahead = 0, float up = 0)` The middle of the floor of a room in the world, or a place in it: right and ahead go from -1 at one wall to 1 at the other, east and north.
- `string Where(Vector3 place)` The room somebody is in, or null outside.
- `IEnumerable<Fixture> Fixtures(string room = null)` All lamps, or those of a room, to switch or to let flicker.
- `Opening Gap(string room, Side side, float width = 0, float height = 0, float at = -1)`
- `Opening Window(string room, Side side, float width = 1.3, float height = 1.4, float sill = 0.85, float at = -1)`
- `void Switch(bool on, string room = null)`

**class Caves** — Halls and tunnels under a Terrain, with stone columns in them and ways in from the hillsides: Terrain.Caves = new() { Seed = 7 }. The same seed gives the same caves on every machine, so nothing of them has to be saved or sent. Give the caves to the land before you dig in it.
- `int Count` Number of halls. Tunnels connect all of them.
- `Vector2 Depth` Metres of ground over the floor of a hall, smallest and largest.
- `Vector2 Rooms` Radius of the halls, smallest and largest.
- `float Width` Metres from one wall of a tunnel to the other.
- `int Entrances` Tunnels that lead out into the open.
- `Vector2 Middle` Where they lie on the map, around the middle of the land when you say nothing.
- `float Radius` How far they reach from there. 0 is the whole land.
- `IReadOnlyList<(Vector3, float)> Halls` The middle of the floor of every hall, and its radius. The first one lies closest to Middle.
- `IReadOnlyList<(Vector3, Vector3)> Mouths` The entrances: a point on the ground in front of each, and the direction that leads in.
- `IReadOnlyList<IReadOnlyList<Vector3>> Tunnels` The middle of the floor along every tunnel.
- `int Seed`

**component Cinema** — Plays a Film. Film.Play makes one for a cutscene; put it on a node yourself for something that belongs to a place, such as a lift, a crane or a gate: the film then finds the parts by their names below that node, and places in it are counted from there.
- `bool Auto` Plays as soon as it starts.
- `float Now` Where it is, in seconds.
- `float Black` How black the picture is, from 0 to 1. Films fade with it: "Film.Black".
- `Film Film; bool Loop; float Speed; bool Playing`
- `event Action Done` It has ended, was skipped, or was taken away.
- `Cinema On(string name, Action act)` Do something when an event of the film comes. If it is skipped, all that are left come at once.
- `void Play(float from = 0)` Play from the start, or from a time in seconds.
- `void End()` End it where it is. Nothing else in it happens.
- `void Skip()` Go to the end: everything is where the film would leave it, and all events that are left have come.

**component Dialogue** — A conversation with choices, written as a plain text file: Dialogue.Open("dialogue/runa.txt"). It types what is said, moves the lips of the Speaker with that name, brings the camera close and offers the choices. Conditions and effects in the file name fields, properties and methods of Facts, or of the object given to Open. Everything else they name is kept in Memory.
- `static Dialogue Now` The conversation going on, or null. Games hide their own displays meanwhile. Look and named controls answer nothing.
- `static object Facts` What conversations may ask and change: usually the object that holds the state of the game.
- `static Dictionary<string, double> Memory` What conversations remember: their own values, the parts that were reached and the choices that were made. Save it with the game: Save.Write("talks", Dialogue.Memory).
- `static bool CloseUp` Bring the camera close to whoever speaks.
- `static bool Interface` Draw the usual interface. Without it, draw your own from Now.
- `string Who` Who speaks, as players read it. Empty for what nobody says.
- `string Text` What is said, in the player's language.
- `IReadOnlyList<string> Choices` What can be answered, once everything is said.
- `bool Typing` The words are still appearing.
- `static Dialogue Open(string path, object with = null, string part = "", Action done = null)` Start a conversation, from its first part or a named one. Another one that is going on ends.
- `void Next()` Show the whole line, or go on when it is there. Does nothing while there is a choice to make.
- `void Choose(int index)` Take a choice, counted from 0.
- `void Close()` End it here.

**enum DoorKind** `Hinged Double Sliding Lift`

**component Door** — A door that people can open, walkers open for themselves, and that keeps out sight, sound and shots while it is shut. Its node stands on the floor in the middle of the opening and faces through it. Building puts them where you ask for one.
- `Vector2 Size` Width and height of the opening.
- `bool Open` Open or shut. Changing it moves the leaves.
- `bool Locked` Nobody can open it, walkers look for another way, and trying raises Tried. A door that is open stays open.
- `Func<Node, bool> Key` Unlocks it for whoever has what it takes: door.Key = who => who.Get<Player>()!.HasCard.
- `bool Automatic` Opens for everybody who comes near, and shuts behind them.
- `float Shuts` Seconds after which it shuts by itself, 0 for never. Doors that a walker opened always do.
- `float Swing` Degrees it swings open.
- `float Seconds` Seconds it takes.
- `string Sound` Sounds for opening, shutting and a lock that holds. Empty is silent.
- `float Ajar` 0 shut, 1 open.
- `DoorKind Kind; Material Material; string Rattle; bool InEditor`
- `event Action<Node> Tried` It was locked when somebody tried.
- `event Action Moved` It began to open or to shut, see Open.
- `bool Push(Node who)` Somebody wants through, or wants it shut. Opens away from them. False when it is locked for them.

**enum FixtureKind** `Panel Tube Pendant Spot Bulb`

**component Fixture** — A lamp that one can see, with the light it gives. Its node is where it is fixed to the ceiling.
- `float Bright` 1 lights the floor below it like a room in the evening.
- `float Height` Metres down to the floor. It decides how strong the light is.
- `float Range` Metres that its light goes.
- `float Hang` Metres that a Pendant or Bulb hangs down.
- `float Flicker` How badly the contact is: 0 burns steadily, 1 is mostly dark.
- `Light Light` The light itself, for settings of its own.
- `FixtureKind Kind; Color Color; bool On; bool InEditor`

**component Face** — Brings a face to life: it blinks and glances by itself, the mouth follows what it says, and it shows a mood. Say("words") moves the lips by the letters, Say(sound) by how loud it is. A Speaker on the same figure moves it too. Works with the bones in the faces of the engine's people, and with morph targets by their usual names. Gait adds it to every figure that has a face.
- `bool Lively` Blinks and looks around a little.
- `float Smile` 1 smiles, -1 looks sad.
- `float Brows` 1 raises the brows, -1 looks angry.
- `string Mood` calm, happy, sad, angry, afraid or surprised. Smile and Brows come on top of it.
- `Vector3? Eyes` What the eyes rest on, in the world. Null lets them wander.
- `float Open` How far the mouth is open, on top of what it says.
- `float Closed` 1 closes the eyes.
- `float Distance` Further away from the camera nobody sees it.
- `bool Talking` Whether it is saying something.
- `void Say(string text, float seconds = 0)` Moves the lips as if it said these words, in this time or as long as they take to say. The sound, if there is one, comes from the game.
- `Voice Say(Sound s, float gain = 1, float range = 40)` Plays the sound from its mouth and moves the lips with it.
- `static float Length(string text)` About as long as somebody takes to say it.
- `void Hush()`

**component Feet** — Puts the feet of a figure on the ground under them: on slopes and stairs, still while they stand, and with small steps when it turns on the spot. The body sinks where a leg would be too short, leans into curves, and the legs turn towards the way it goes while the chest looks ahead. Gait adds it by itself. It works for two legs and for four.
- `float Height` How far up or down a foot may go to find the ground, in metres.
- `float Lean` How much it leans into curves and against its own speed. 0 stays upright.
- `bool Sideways` Turns the legs towards the way it goes when that is not where it looks. Off for a figure with movements of its own to the sides.
- `float Distance` Further away from the camera nobody sees it, and it costs nothing.

**enum Bone** `Hips Spine Chest UpperChest Neck Head LeftShoulder LeftUpperArm LeftLowerArm LeftHand LeftThigh LeftCalf LeftFoot LeftToes RightShoulder RightUpperArm RightLowerArm RightHand RightThigh RightCalf RightFoot RightToes LeftThumb1 LeftThumb2 LeftThumb3 LeftIndex1 LeftIndex2 LeftIndex3 LeftMiddle1 LeftMiddle2 LeftMiddle3 LeftRing1 LeftRing2 LeftRing3 LeftLittle1 LeftLittle2 LeftLittle3 RightThumb1 RightThumb2 RightThumb3 RightIndex1 RightIndex2 RightIndex3 RightMiddle1 RightMiddle2 RightMiddle3 RightRing1 RightRing2 RightRing3 RightLittle1 RightLittle2 RightLittle3 Jaw LeftEye RightEye` The bones of a human figure, whatever its file calls them. Model.Part finds them.

**enum TrackKind** `Camera Move Value Act Sound Say Event` What a track of a film does with its cues.

**class Cue** — One moment on a track. Which fields count depends on the kind of the track.
- `float At` Seconds from the start of the film.
- `float Length` Seconds it lasts. 0 is as long as it takes: until the words are said, or until the next movement.
- `Vector3? Place` Metres from the node that plays the film, or from the one in On. Empty is where it was when the film began: for a camera, the view of the player.
- `Quaternion? Turn` How it is turned. Empty faces the way it goes, for whoever walks, and keeps what it had for everything else.
- `string On` Path of a node that Place and Turn are measured from, such as a car that the camera rides on.
- `bool Cut` A new shot begins here, without a way from the last one.
- `string Look` Path of a node the camera keeps in view. With a figure it is the head.
- `Vector2 Frame` Where that is in the picture: 0, 0 is the middle, -.33 a third to the left, 1 the edge. A little up looks better than the middle.
- `float Roll` Degrees the picture leans.
- `float Fov` Degrees the lens sees from bottom to top: 60 is wide, 35 usual, 20 a close portrait from far away.
- `float Focus` Metres to what is sharp. 0 is whatever it looks at.
- `float Aperture` How blurred everything else is. 0 is sharp everywhere.
- `float Shake` Held by hand: .2 breathes, 1 runs.
- `Vector4 Value` The value: one number in X, or a point, or a colour. A switch is on above .5.
- `string Text` Name of the movement, the words that are said, or the name of the event.
- `string Sound` Sound file: what is heard, or the voice that says the words.
- `float Speed` How fast a movement or a sound plays.
- `float From` Seconds into the movement at which it starts.
- `float Fade` Seconds in which it comes in over what was there before.
- `string Part` Only this part of the body does it, such as "upper body" or "right arm". The rest goes on.
- `bool Loop` Starts over at its end. Off keeps the last pose.
- `Ease Ease` How it gets from here to the next one. Smooth runs through without stopping, and starts and ends softly.
- `Vector4 Bend` The two handles of a curve of your own, for Ease.Custom: x and y of the first, then of the second, from 0 to 1.
- `float Gain`

**class Track** — Everything one thing does in a film.
- `string Target` Path of the node it is about: below the node that plays the film, or anywhere in the world. Empty is that node itself.
- `string Field` What it changes: "Light.Power", "Scale", "Active", or without a target "Weather.Rain", "Picture.Exposure", "Time.Scale" and "Film.Black".
- `string Name` Who speaks, in the subtitles. Empty takes the name of the target.
- `bool Ground` Stands on whatever is below, for walking over uneven ground.
- `bool Along` Points the way it goes, as cars and planes do. People always do.
- `TrackKind Kind; bool Off; List<Cue> Cues`

**class Film** : Document — A cutscene, or anything that moves by a plan: cameras, people, lights, sounds and words on tracks. Write it in C#, or build it in the editor and save it as a file. Film.Play("intro.film") shows it. The names in it are those of nodes in the world, or below the node it is played at.
- `float Seconds` Seconds until it ends. 0 is when the last cue has ended.
- `bool Skippable` The player may leave it early by holding a key. Everything is then as it would be at the end.
- `bool Bars` Black bars above and below while its camera is on.
- `float Return` Seconds in which the picture goes back to the camera of the game at the end. 0 cuts.
- `static bool Showing` A film has the picture now. The controls of the game answer nothing, and only films draw on the screen.
- `float Length` How long it is.
- `List<Track> Tracks`
- `static Cinema Play(string path, Node at = null)` Play a film from a file. It takes the picture if it has a camera, and gives it back at the end. Places in it are counted from a node, or from the middle of the world.
- `Cinema Play(Node at = null)` Play it now.
- `Track Track(TrackKind kind, string target = "", string field = "")` The track of this kind for this target. Made when there is none.
- `Film Shot(float at, float seconds, Vector3 from, Vector3? to = null, string look = "", Vector3? toward = null, Vector2 frame = default, float fov = 38, float zoom = 0, float focus = 0, float aperture = 0, float shake = 0.15, float roll = 0, string on = "", Ease ease = Smooth)` One shot, from a cut until the next. It moves from one place to another if you give both, and can keep somebody in view, with a longer lens at the end than at the start.
- `Film Move(string who, ReadOnlySpan<(float, Vector3)> way)` Move something through places at their times. Whoever can walk does so by itself.
- `Film Move(string who, float at, Vector3? place, float yaw, Ease ease = Smooth)` Be here at this time, and look this way: degrees from +Z towards +X.
- `Film Act(string who, float at, string movement, float seconds = 0, string part = "", float fade = 0.3, float speed = 1, float from = 0, bool loop = true)` Play a movement of a figure. Empty gives it back to what it does by itself.
- `Film Say(string who, float at, string words, float seconds = 0, string sound = "", string name = null)` Somebody says something: subtitles, moving lips, and a voice if there is a sound. Nobody in particular when who is empty.
- `Film Sound(float at, string sound, float gain = 1, string from = "", float pitch = 1, float seconds = 0, float fade = 0.3)` Play a sound, from a node or from everywhere.
- `Film Set(string who, string field, ReadOnlySpan<(float, float)> way)` Change a value over time: Set("Lamp", "Light.Power", (0, 0), (2, 40)).
- `Film Set(string who, string field, float at, Color value, Ease ease = Smooth)` The same with a colour.
- `Film Black(ReadOnlySpan<(float, float)> way)` Fade to black, or to the picture with 0.
- `Film Event(float at, string name)` Tell the game: Film.Play(...).On("door", () => ...).

**component Flashlight** — A torch in the hand of a player: add it to the node with the FirstPerson, or to any camera, figure or vehicle, where it shines ahead. It has a bright middle and a soft ring around it, follows the view a little late as a hand does, and F, or the pad upwards, switches it. That control is named "Flashlight".
- `bool On` Shining. Others in a network game see it too.
- `float Angle` Degrees from one edge of its light to the other.
- `Vector3 Hand` Where it is held, seen from the eyes: right, up and ahead in metres.
- `float Lag` How late it follows the view. 0 is fixed to the head.
- `float Flicker` Its battery is low or something is near: 0 shines steadily, 1 hardly at all.
- `Light Lamp` The lamp itself, for its shadows, its beam in fog or another Mask.
- `float Power; float Range; Color Color`
- `event Action<bool> Switched` Raised with true or false when it is switched.

**enum Depth** `Main Front Near Over Sky Far Back Behind` What lies in front of what in a 2D game, from far to near. Order sorts within one of these.

**abstract class FlatPart** : Component — Something that a FlatCamera shows. Derive from it to draw your own shapes with Flat.Draw in Show.
- `Depth Depth` What it lies in front of.
- `int Order` Higher ones cover lower ones of the same Depth.
- `bool ByHeight` Lower down on the screen is in front, for games seen from above.
- `bool InEditor`
- `virtual void Show()` Called for every picture. Add shapes here.

**static class Flat** — The 2D side of the engine: short ways to put things into a flat world, and shapes that show for one picture. The world is the plane where Z is 0, X to the right and Y up.
- `static float PixelsPerMetre` Pixels of the art per metre for every sheet that does not say otherwise. Set it before loading, once for a game.
- `static Vector2 Size` Metres that are visible, and where their top left corner is.
- `static Vector2 Eye` Middle of the picture.
- `static float Pixel` Metres per pixel of the screen.
- `static Vector2 Corner`
- `static Vector2 At(Vector2 screen)` The place under a point of the interface, such as Ui.Mouse.
- `static bool Sees(Vector2 at, float near = 0)` It is in the picture, or not farther than some metres from its edge.
- `static Sprite Sprite(string sheet, Vector2 at, Depth depth = Main, Action<Sprite> setup = null)` A picture: Flat.Sprite("tree.png", new(3, 0)). See Sheet.Load for sheets.
- `static Tilemap Map(Tileset tiles, string text, Action<Char, Vector2> thing = null)` A map of tiles written as text, where every sign is a tile: the Key of a kind in the Tileset. Other signs go to thing with their place, for the hero, enemies and coins.
- `static Tilemap Map(string path, Action<MapThing> thing = null)` A map from the editor Tiled, a .tmj file. Its objects go to thing.
- `static FlatLight Lamp(Vector2 at, Color color, float range = 7, float power = 1, Action<FlatLight> setup = null)` A lamp that lights what is around it and throws shadows.
- `static FlatCamera Camera(Node follow = null, float height = 11.25, Action<FlatCamera> setup = null)` A camera that follows something. height is what it shows from top to bottom, in metres.
- `static Parallax Backdrop(string sheet, float distance, float y = 0, float drift = 0, Action<Sprite> setup = null)` A layer far behind or in front that repeats sideways: distance 0 moves with the world, 1 stays on the screen, below 0 is nearer than the world. y is its lower edge while the camera shows the ground at height 0 at the bottom of the picture.
- `static Mist Mist(Color color, float density = 0.35, Depth depth = Front, Action<Mist> setup = null)` Mist over the whole picture that catches the light of the lamps.
- `static Motes Motes(Air kind, float amount = 1, Action<Motes> setup = null)` Small things in the air all over the picture: dust, fireflies, embers, snow, rain or leaves.
- `static void Draw(Sheet sheet, int frame, Vector2 at, Depth depth = Main, int order = 0, float turn = 0, float scale = 1, Color? tint = null, float glow = 0, float lit = 1, bool flip = false)` Draw a frame of a sheet in this picture only. For many small things, call it in Frame. at is where the middle goes, turn is in degrees.
- `static void Box(Vector2 at, Vector2 size, Color color, Depth depth = Main, int order = 0, float glow = 0, float lit = 1, Color? bottom = null, float turn = 0)` A plain rectangle in this picture only, with a second colour at its bottom if you like.
- `static void Burst(Vector2 at, Color color, int count = 12, float speed = 5, float life = 0.5, float glow = 0, float size = 1.5, Vector2 way = default, float spread = 40, float gravity = 14, Depth depth = Front, Color? end = null)` Bits that fly off and fall: Flat.Burst(at, "#ffd27a", glow: 3) for sparks. way and spread, in degrees, aim them.
- `static void Puff(Vector2 at, Color color, int count = 6, float speed = 1.5, float life = 0.5, float size = 5, Vector2 way = default, float spread = 40, Depth depth = Front, float glow = 0)` Soft clouds of dust or smoke that spread and fade. size is in pixels of the art.
- `static void Disc(Vector2 at, float radius, Color color, Depth depth = Front, int order = 0, float glow = 1, float sharp = 2, bool add = true)` A soft round glow in this picture only. sharp makes it smaller and more pointed.
- `static void Disc(Vector2 at, Vector2 radius, Color color, Depth depth = Front, int order = 0, float glow = 1, float sharp = 2, bool add = true)`

**component Parallax** — Moves everything below its node as if it were far away or close to the eye. Put it on a node and hang sprites or a Tilemap below, or see Flat.Backdrop.
- `float Distance` 0 moves with the world, 1 stays on the screen like the sky, below 0 is nearer than the world. Where you put it is what you see when the camera is right there.
- `float? Rest` The height of the camera at which it is as high as you put it. Null: when the camera is as high as itself.
- `bool Repeat` Repeats sideways without end.
- `Vector2 Drift` Metres per second that it moves by itself, for clouds.
- `Color Haze` What the air does to it: its colour, and as opacity how much of it.
- `bool InEditor`

**enum Shine** `Point Cone Everywhere`

**component FlatLight** — A lamp in a 2D game. Solid tiles and sprites with Shadow throw soft shadows, and pictures get their light from the right side.
- `float Power` 1 shows colours as they were painted right at the lamp.
- `float Range` Metres it reaches. For Everywhere: how far a shadow is looked for.
- `float Aim` Where a cone or the light from everywhere points, in degrees: 0 right, 90 up, -90 down. The turn of the node adds to it.
- `float Angle` Degrees from one side of the cone to the other.
- `float Edge` How softly the cone ends, 0 to 1.
- `float Radius` Radius of the lamp itself in metres. Larger ones have softer shadows.
- `float Height` Metres that it hangs in front of the plane. Low ones bring out the relief of pictures.
- `float Flicker` Unrest of a flame, 0 to 1.
- `float Halo` Glow around the lamp that one sees, 0 for none.
- `Shine Kind; Color Color; bool Shadows`

**component Mist** — Drifting mist over the whole picture. Lamps shine into it, so it shows their beams and the shadows in them.
- `float Scale` Metres across one bank of it.
- `Vector2 Drift` Metres per second.
- `float Torn` 0 an even veil, 1 torn banks.
- `float Catch` How much brighter it gets in the light.
- `float Bottom` How much of it there is at the bottom and at the top of the picture.
- `Color Color; float Density; float Top; float Lit`

**component Pool** — Water that mirrors what is above it. Its node is the middle of the surface.
- `Color Color` Its opacity is how murky it is.
- `Vector2 Size; Color Foam; float Waves; float Mirror`
- `bool Covers(Vector2 at)` The point is under water.

**component FlatCamera** — The camera of a 2D game. It follows something softly, stays inside the Room or the map, and keeps pixel art free of shimmer. What the world looks like as a whole is set here too.
- `float Height` Metres to see from top to bottom. With PixelPerfect it takes the nearest size at which the pixels come out even.
- `float PixelsPerMetre` Pixels of the art per metre. Up to 48 is pixel art, more is smooth art.
- `bool PixelPerfect` Every pixel of the art covers a whole number of screen pixels. Things still move by single screen pixels, so motion stays smooth.
- `bool Retro` Draw at the size of the art and enlarge that, so turned pictures and light have big pixels too, as on an old console.
- `Vector2 Offset` Metres from the target to the middle of the picture.
- `Vector2 DeadZone` The target can move this far within the picture before the camera moves.
- `float LookAhead` Metres that the camera looks ahead of a moving target.
- `float Lag` Seconds that the camera is behind.
- `bool Inside` Show nothing outside of the Room that the target is in, or of the map when there are no rooms.
- `Color? Ambient` Light that is everywhere. Null is full daylight as long as there are no lamps, and a blue dusk with them.
- `float Skin` Metres that light gets into solid ground. Its edges are lit and its inside is dark.
- `float Bounce` How much light lit ground gives back, and glowing things give at all.
- `float Relief` How much the relief of pictures shows in the light.
- `int Bands` Light in this many steps, for an older look. 0 is smooth.
- `Color Top` Colours behind everything, at the top and at the bottom of the picture.
- `float Vignette` Darker corners.
- `Room Room` The room that the target is in.
- `Node Target; Color Bottom; bool InEditor`
- `void Jump()` Be at the target at once, for a new level or after a door.

**component Room** — An area that the camera stays in while its target is there. Its node is the middle.
- `Vector2 Size; bool InEditor`
- `event Action Entered` The target of the camera came in.
- `bool Holds(Vector2 at)`

**class Font** — Letters. The engine's fonts write Latin, Cyrillic, Greek, Arabic, Persian, Chinese, Japanese and Korean without a word from you: what one font lacks comes from the next that has it, in a weight that fits. Other writing needs one line, see More.
- `Font Lean` The same letters leaning forward, for speed and emphasis.
- `static Font Display` Tall and narrow, for numbers and headlines.
- `static List<Font> More` Fonts for writing that the engine has none for, such as Thai or Hindi: Font.More.Add(Font.Load("fonts/thai.ttf")). They come before the engine's own.
- `static Font Regular; static Font Medium; static Font Strong; static Font Bold; static Font DisplayBold; static Font Mono; static Font Icons`
- `static Font Load(string path)` Load a TTF or OTF file.
- `IReadOnlyList<Vector2[]> Shape(int letter)` The outline of a letter, a ring of points for every edge it has. 1 is the size of the font, Y 0 the line it stands on.
- `static void Keep(ReadOnlySpan<string> languages)` Ship the letters for these languages too. Languages with a file in Assets/languages bring theirs along; this is for what players type and what comes over the network: Font.Keep("ar", "ja").

**class Form** — A solid shape for digging and filling: ball, box, capsule, tunnel along a path, or any function that gives distances.
- `Bounds Bounds` The box around it.
- `static Form Ball(Vector3 at, float radius)` A ball.
- `static Form Box(Vector3 at, Vector3 size, Quaternion? turn = null, float round = 0)` size is the whole box, round softens its edges.
- `static Form Capsule(Vector3 from, Vector3 to, float radius)` Everything within the radius of a straight line.
- `static Form Cone(Vector3 from, Vector3 to, float a, float b)` A round pillar that is as thick as a at one end and as b at the other: a stalagmite, a heap.
- `static Form Tunnel(IReadOnlyList<Vector3> path, float radius, float floor = 0)` Everything within the radius of a path. floor cuts it off this far below the path, so that one can walk in it: 0 leaves it round.
- `static Form Of(Bounds bounds, Func<Vector3, float> distance)` Any shape: your function gets a point and returns how far outside it lies in metres, less than 0 inside. bounds must hold all of it.
- `Form Rough(float metres, float size = 3, int seed = 1)` The same with an uneven surface: metres is how far it goes in and out, size how wide its bumps are.
- `Form Moved(Vector3 by)` The same shape somewhere else.
- `float Distance(Vector3 p)` Metres from the surface, less than 0 inside.

**class Earth** — What ground is made of. Soil and rock come by themselves, your own kinds run through them as veins: give a Terrain or a Volume some in Ores.
- `float Share` The part of the ground between From and To that it fills, 0 to 1. 0 keeps it out of the ground, for what only Fill puts there.
- `float From` Metres below the untouched surface where it begins.
- `float To` Metres below the untouched surface where it ends.
- `float Size` Metres from one vein to the next.
- `float Metal` How metallic it shines.
- `float Glow` Brightness of its own light.
- `Stuff Stuff` What it sounds like.
- `static Earth Soil; static Earth Rock; string Name; Color Color`

**struct Haul** — What digging brought out, or filling used up, in cubic metres.
- `float Total` All of it together.
- `Earth Most` The kind there is most of.

**component Gas** — Smoke, fire and steam that move by themselves: they rise, whirl, burn, find their way around everything solid, gather under a ceiling and pour out of a door. It lives in a box, whose floor has its middle at the node. Nothing is in it at the start: a Vent streams all the time, Puff and Burst let some in at once. Its fire is a lamp, and sun and lamps shine through its smoke. The quickest way to one is Fx.Blaze or Fx.Plume. It costs by how much of the box is full. For fires far away or by the dozen use Fx.Fire, which plays films.
- `Vector3 Size` Metres of the box it lives in: across, up and along. What leaves it is gone, so leave some room above.
- `float Cell` Metres of one cell of its grid. Half the cell gives finer whirls and costs eight times as much.
- `bool Closed` The box is a room: it has walls and a ceiling of its own.
- `Color Color` Of the smoke.
- `float Thick` How much light a metre of thick smoke takes away.
- `Color Flame` The colour of its flames where they are neither dark nor white.
- `float Bright` How brightly it burns.
- `float Rise` How hard what is as hot as a flame is pulled up, in m/s².
- `float Weight` How hard thick smoke is pulled down, as a share of Rise. Above 0 it creeps along the floor once it is cold.
- `float Cool` How fast it gets cold. Less makes taller flames.
- `float Fade` The share of the smoke that vanishes in a second.
- `float Burn` How fast fuel burns.
- `float Soot` How much smoke that makes.
- `float Swell` How much burning swells it. A lot makes balls of fire.
- `float Curl` How much it whirls.
- `float Windy` The share of the wind of World.Weather that gets to it. 0 indoors.
- `bool Shines` Its fire lights what is around it.
- `(Vector3, float)? Fires` The middle of its flames, and how strong a lamp of the same light would be there. Nothing while it does not burn.
- `Gas Fire()` Make it burn in long flames with little smoke. It wants a Vent with Fuel.
- `Gas Smoke()` Make it thick and slow to vanish. Darker colours make it smoke of oil or tyres.
- `Gas Fireball()` Make it swell while it burns and leave black smoke behind, for Burst.
- `Gas Steam()` Make it white and quick to vanish.
- `Gas Mist()` Make it white and heavy, so that it creeps along the floor and down stairs.
- `Gas Poison()` Make it green and heavy.
- `void Puff(Vector3 at, float radius, float smoke = 1, float heat = 0.3, float fuel = 0, Vector3 speed = default)` Let a ball of it in at once: smoke and heat from 0 to about 1, fuel burns to both.
- `void Burst(Vector3 at, float radius)` A ball of fire that rolls up into smoke. Fireball sets it up for that, and the box wants some ten times the radius upwards. Fx.Fireball does it all.
- `void Push(Vector3 at, float radius, float speed)` Blow everything within a radius away from a place, at up to this speed in m/s. Explosive.Blast does it to every Gas by itself.
- `void Look()` Look again at what stands in the box. It does that by itself about once a second when something came or went.

**component Vent** — Lets smoke, heat or fuel stream into the Gas around it, along the blue axis of its node: a hearth, a chimney, a burning wreck, a broken pipe.
- `float Fuel` What burns. Up to 1 it is a camp fire, 3 a furnace.
- `float Smoke` How thick the smoke is that comes out by itself. Fire makes its own.
- `float Heat` How hot it is, 1 being a flame. Only what is hot rises.
- `float Speed` Metres per second at which it comes out.
- `float Radius` Metres of the opening.

**struct Place** — Looks for a good place near somewhere. Set what matters and leave out the rest: if (new Place(mind.Position, 12) { HiddenFrom = eye, Of = foe.Position, Least = 6, For = mind }.Find(out var at)) mind.Go(at);
- `new Place(Vector3 near, float reach)` Looks for a good place near somewhere. Set what matters and leave out the rest: if (new Place(mind.Position, 12) { HiddenFrom = eye, Of = foe.Position, Least = 6, For = mind }.Find(out var at)) mind.Go(at);
- `Vector3? HiddenFrom` Somebody who stands there cannot be seen from here.
- `Vector3? Sees` From there one sees this.
- `Vector3? Of` Keep between Least and Most metres from this.
- `Vector3 Side` Rather on this side of Of, such as behind somebody's back.
- `Mind For` Who goes there: closer to it is better, and what others are heading for is taken.
- `float Room` Metres to where others are or want to go.
- `float Least; float Most`
- `bool Find(out Vector3 at)` The best one. False when there is none.

**component Pastime** — Something to do for those who have nothing to do: a bench, a fire to warm oneself at, a stall. Idle minds nearby come by, stay for a while and go again. They stand or sit where the node is and face its way.
- `string Clip` What they do there: sit, work, look, talk, or any other movement of theirs.
- `Vector2 Seconds` Seconds, from and to.
- `float Reach` How far away they come from.
- `Mind User` Who is there now.

**component Mind** — Decides what somebody does who is not the player: enemies, guards, animals, companions, villagers. It knows what it saw, heard and was told, and has rules. The first one that is so wins: Patrol(gate, tower, well); Without any rules it does just that, and idles where it stands. Knows, Wants, Why and Story say in words what goes on inside it; F4 draws the same into the world.
- `string Band` Minds with the same word here belong together: they tell each other what they see, answer a call and lose courage when one of them falls.
- `float Skill` How well it fights: how often it blocks, parries and rolls away, and how soon it strikes again.
- `float Bravery` 1 is never afraid.
- `float Walk` Metres per second when it takes its time, and when it does not.
- `static int AtOnce` How many go for the same one at a time. The others stand around him and wait for their turn.
- `Health Enemy` Whom it is after, out of all it knows. Null while there is nobody.
- `bool Sees` It sees the enemy, or did a moment ago.
- `bool Lost` There is an enemy, but it does not know where.
- `float Unseen` Seconds since it saw the enemy.
- `Vector3 Last` Where it believes the enemy is.
- `float Far` Metres to where it believes the enemy is.
- `Vector3? Noise` Where it heard something that it has not looked into yet.
- `float Courage` From 1 to 0. Wounds and fallen friends take it away, and it comes back with time.
- `bool Hurt` Something hurt it in the last two seconds.
- `Vector3 Home` Where it belongs: where it was when it began.
- `Node Leader` Whom it follows and helps.
- `Rng Dice` Chance of its own, so that the same game goes the same way.
- `string Wants` What it does now, and at which point of it.
- `string Why` The rule that made it do so.
- `string Knows` Everything it knows.
- `string Rules` Its rules in order, with a mark at the one that rules now.
- `string Story` What it did before, the latest last.
- `string Step` Which part of what it does it is at, for whoever looks on. Steps set it.
- `static bool Show` Draw what every mind knows and wants into the world. F4 does it while a game is being made.
- `Mind.Rule Otherwise` What it does when nothing else is so. Write it last.
- `bool There` It is where it wanted to go, or there was no way.
- `float Run; bool Afraid; float FromHome; Health Life; Senses Senses; Fighter Fighter`
- `Mind.Rule When(Func<Mind, bool> so, string why = "")` What it does when something is so. Rules are asked in the order in which they were written, several times a second, and the first that is so wins, also in the middle of what a later one does.
- `void Clear()` Forget all rules, to write others.
- `void Go(Vector3 to, bool run = false)` Walk there, or run. Call it as often as you like for a goal that moves.
- `void Face(Vector3? at)` Turn to a place and keep facing it. Without one it faces the way it walks.
- `void Face(Node who)` Keep facing somebody.
- `void Look(Vector3? at)` Turn only the head.
- `void Gesture(string clip, float speed = 1)` A gesture with the upper body: talk, listen, wave, cheer, clap, look.
- `void Settle(string clip)` Do something with the whole body until Rise: sit, work, crouch.
- `void Call(float reach = 30)` Call for help: whoever is in the same band and near enough learns of the enemy a moment later.
- `void Tell(Health who)` Make it know of somebody, as if it had seen them.
- `void Forget()` Put the enemy out of its mind.
- `float FarFrom(Node other)`
- `void Go(Vector3 to, float speed)`
- `void Halt()`
- `void Rise()`

**class Mind.Rule** — One thing a mind does when something is so. Mind.When makes it; what follows says what it does.
- `string Why` What it asks for, as it was written.
- `string Name`
- `Mind.Rule Idle(float roam = 5)` Lives its life: stands and looks about, strolls within so many metres of its home, talks with others who idle, sits down where there is a Pastime.
- `Mind.Rule Patrol(params Vector3[] way)` From one place to the next and round again, with a look about at each.
- `Mind.Rule Guard()` Stays at its home, goes back there when it is elsewhere, and keeps its eyes open.
- `Mind.Rule Investigate()` Goes to where it heard something and looks around.
- `Mind.Rule Chase(float near = 1.5)` Runs after the enemy and stays this close.
- `Mind.Rule Fight()` Fights with what its Fighter has: keeps the distance its attacks want, waits for its turn while others attack, circles and threatens, blocks and evades.
- `Mind.Rule Shoot()` Fights with the Gun it carries: runs from cover to cover, ducks, comes up for a few shots, and goes around the side while others keep the enemy busy.
- `Mind.Rule Search(float seconds = 22)` Goes to where it saw the enemy last and on in the way he went, looks behind things, and gives up after so many seconds.
- `Mind.Rule Flee()` Runs out of sight and stays there until it has courage again. In a corner it turns around and fights.
- `Mind.Rule Follow(Node leader, float near = 2.2)` Stays with somebody, at their side and as fast as they are, and helps them against whomever they fight.
- `Mind.Rule Return(bool run = false)` Goes back home.
- `Mind.Rule For(float seconds)` At least this many seconds, even when it is no longer so. Earlier rules still interrupt it.
- `Mind.Rule Rest(float seconds)` And then not again for this many seconds.
- `Mind.Rule Once()` Only a single time, until it has come to its end.
- `Mind.Rule Shout()` Calls its band when it begins.
- `Mind.Rule Do(Func<Mind, IEnumerable<float>> steps, string name = "")` Something of your own, as steps: each yield return waits that many seconds, 0 a tenth. When something more important comes, it simply ends there, and finally blocks run.
- `Mind.Rule Do(string name, Action<Mind> act)` Something of your own, ten times a second.

**static class Texts** — Brings T into every file of a game.
- `static string T(string text, ReadOnlySpan<object> values)` A text in the player's language: T("Start"), T("Wave {0}", wave), T("{0} apple | {0} apples", count). See Language.

**static class Language** — Texts in the player's language. Write T("Start") where the game says something, and put a file per language into Assets/languages: ar.txt, de.txt, pt-br.txt. They hold lines such as "Start = ابدأ". The settings offer every language that has a file, and the first start takes the one the computer uses. Buttons and other controls look their labels up by themselves.
- `static string Own` The language of the texts in the code. It needs no file, but en.txt may hold them when the code only has names such as T("intro").
- `static string Now` The language in use, by the name of its file.
- `static IReadOnlyList<string> All` The languages this game has, its own first.
- `static bool RightToLeft` True for Arabic, Persian, Hebrew and Urdu. The whole interface runs the other way then.
- `event Action Changed` Another language is in use, for games that keep pictures or sounds with words in them.
- `static string Text(string text, ReadOnlySpan<object> values)` A text in the player's language. Values go where {0}, {1:0.0} and so on stand. When a text has several forms with | between them, the first number picks the right one for the language: T("{0} apple | {0} apples", 5).
- `static void Use(string code)` Speak another language from now on: Language.Use("ar"). The settings menu does this and remembers it.
- `static string Name(string code)` The language as its speakers write it.
- `static IEnumerable<string> Missing(string code)` What other languages say and this one does not. A test can demand that this is empty for every language but the first.

**component Liquid** — Water that moves by itself: it pours, splashes, runs downhill, fills what it runs into and carries things away. It lives in a box, whose floor has its middle at the node, and sees everything solid in there: what stands still, what moves and who walks through. Level fills the box at the start, Pour adds more, a Spout pours all the time and Drain lets it out. Other liquids are a matter of Color, Loss, Thick and Glow: see Liquid.Lava and its neighbours. The card does the work, so 100,000 drops cost little. For a sea, a lake or a river that only has to look like one, use those.
- `Vector3 Size` Metres of the box it lives in: across, up and along.
- `float Cell` Metres of one cell of its grid. Half the cell gives finer splashes and eight times the drops for the same water.
- `int Drops` How many drops there are at most. A cell holds eight, and when there would be more, the oldest vanish. 0 for as many as the box holds, up to 400,000.
- `float Level` Metres of liquid in the box at the start.
- `bool Open` Runs out at the sides of the box and is gone. Otherwise the box has walls of glass.
- `Color Color` What comes back out of deep liquid, as seen on a grey day.
- `Vector3 Loss` How fast red, green and blue get lost in it, per metre. Clear water takes red first.
- `float Thick` 0 runs like water, .5 like oil, 1 like honey.
- `float Glow` Shines by itself, for lava and slime.
- `float Foam` How white it gets where it is torn and thrown.
- `float Crust` How dark a skin it gets where it lies still in the open, as lava does.
- `bool Lifts` Lifts and carries whatever dynamic body lies in it. Those with a Floats see to it themselves.
- `float Litres` Litres in the box.
- `Liquid Lava()` Make it slow and glowing, with a skin that cracks.
- `Liquid Oil()` Make it black and lazy.
- `Liquid Slime()` Make it green and thick, with a glow.
- `Liquid Blood()` Make it red.
- `Liquid Mud()` Make it brown and heavy.
- `(float, float, Vector3)? At(float x, float z)` The top and the bottom of the liquid over a place, and which way it runs there in m/s. Nothing where it is dry.
- `float LitresIn(Bounds part)` Litres in a part of the box, in world space: whether a bucket is full, how much ran into the cellar. What only falls through counts for as long as it is there.
- `void Pour(Vector3 at, float litres, Vector3 speed = default, float radius = 0.1)` Pour some litres at once. They leave the place with this speed in m/s, from a ball of this radius.
- `void Fill(Bounds part)` Fill a part of the box, wherever nothing stands.
- `void Drain(Vector3 at, float radius)` Whatever comes this close to the place is gone. Call it in every tick for as long as the plug is out.
- `void Push(Vector3 at, float radius, float speed)` Throw everything within a radius away from a place, at up to this speed in m/s. Explosive.Blast does it to every Liquid by itself.
- `void Look()` Look again at what stands in the box. It does that by itself about once a second when something came or went.

**component Spout** — Pours into the Liquid around it all the time, along the blue axis of its node: a tap, a burst pipe, a spring, a waterfall.
- `float Litres` Litres per second. A garden hose has half a litre, a fire hose 15, a small waterfall 500.
- `float Speed` Metres per second at which it comes out.
- `float Radius` Metres of the opening.

**component LookZone** — A place that looks different: the picture changes as the camera comes in and changes back as it leaves. What is left empty stays as it is outside. 03f; });
- `float? Exposure` Instead of World.Picture.Exposure.
- `float? AutoKey` How bright the eye wants the picture to be when it adapts.
- `float? Warmth` Colder below 0, warmer above.
- `Color? Tint` Multiplies the picture, white for none.
- `Color? DarkTint` Moves the dark parts towards a colour, grey for none.
- `Color? LightTint` Moves the bright parts towards a colour, grey for none.
- `Texture Grade` 256 x 16 colour lookup strip.
- `float? Fog` How thick it is, .02 for a misty morning.
- `Color? Ambient` Light from everywhere, for places that are too dark to play in.
- `float Share` How much of it one sees right now.
- `float? Brightness; float? Contrast; float? Saturation; float? Bloom; float? Sharpen; float? Aberration; float? MotionBlur; float? ShaftStrength; float? FogStart; Color? FogColor; float? Haze; bool InEditor`

**enum Stance** `Sword Heavy Bow` How somebody holds what they fight with, and so how they stand and walk.

**enum Outcome** `Missed Hit Blocked Parried` What became of a blow.

**class Attack** — One way to hit somebody: a movement, and what it does to whoever is in the way of the weapon. How far it reaches and when it hurts follows from the movement. fighter.Light = [new("slash"), new("chop", 30, 1.5f)].
- `new Attack(string clip, float harm = 20, float weight = 1)`
- `string Clip` The name of the movement: slash, backslash, chop, thrust, cleave, whirl, finish; smash, sweep, backsweep and leap with both hands; loose for a bow, hurl for something thrown.
- `float Weight` 1 makes a person flinch, 2.5 throws them on their back. For others it counts against their Bulk.
- `bool Sure` Neither shield nor blade stops it: it glows before it comes, and one has to get out of the way.
- `float Quake` Metres around the place where it strikes the ground in which it hurts as well. 0 only cuts.
- `string Before` A movement before it, such as drawing a bow.
- `Mesh Missile` What leaves the hand: an arrow, an axe, a stone. It flies at Pace metres per second.
- `Vector2 Range` Metres at which whoever chooses by himself takes it, from and to. Without a second one it is as far as it reaches.
- `float Rest` Seconds before whoever chooses by himself takes it again.
- `float Often` How often it is chosen compared with others that would do as well.
- `float Harm; float Speed; float Pace`

**component Fighter** — Fights with a sword, a heavy weapon or a bow: attacks in chains, blocks, parries, rolls out of the way, staggers and falls. Next to a ThirdPerson it is the player's and listens to the controls. For everybody else code calls Strike, Dodge and Block, or a Mind does. A model of a person is all it needs: World.Model("engine/models/knight.glb", at).Node.Add<Fighter>().
- `Mesh Weapon` What is in the hand, with its handle at the origin, as Arms makes them. A sword, or a club, when it is not set.
- `Mesh Shield` On the other arm. Without one, blows are stopped with the weapon.
- `List<Attack> Light` One after the other, as long as the next one comes in time.
- `Attack Rush` Out of a run or a roll.
- `Attack Finish` For one who has lost his balance.
- `float Strength` Multiplies all harm.
- `Color Glow` The weapon glows: magic, or an edge in the fire. It leaves its light behind.
- `float Bulk` How heavily it stands. Blows lighter than this do not make it flinch, two and a half times as heavy ones throw it over. 1 for people, 3 for an ogre.
- `float Balance` What it can take before it reels: blocking and being hit wear it down, and it comes back by itself.
- `Stuff Skin` What it sounds like when hit. Auto listens to the materials of the model.
- `float Parry` Seconds after raising the guard in which a blow is thrown back.
- `float Step` Metres it steps in by itself so that a blow arrives.
- `static bool Blood` Blood. Off, so that a game for everybody needs no switch.
- `string Doing` What it is doing now: the name of the movement, or "".
- `float Since` Seconds into it.
- `float Steady` What is left of its balance, from 1 to 0.
- `bool Busy` In the middle of something that cannot be broken off.
- `Attack Now` The attack it is in.
- `bool Reeling` Has lost its balance and can do nothing.
- `bool Slips` Nothing hits it at this moment.
- `Health Target` Whom it fights: it turns to them, and steps in to reach them.
- `Health Lock` The player keeps this one in view.
- `bool Block` Holds the shield or the blade before it.
- `bool Alert` Stands ready to fight instead of at ease. It does so by itself for a while after a blow.
- `bool Control` Off while the player shall not control it.
- `float Arrives` Seconds until the blow it is in arrives. Less than 0 when it is over, a large number when there is none.
- `Fighter Menace` Whoever is about to strike this one, or null.
- `Stance Stance; List<Attack> Heavy; bool Attacking; bool Down`
- `event Action<Health, Outcome> Struck` Its weapon met somebody.
- `event Action<Fighter, Outcome> Met` Somebody's weapon met it. Without a fighter when it was something else.
- `event Action<string> Began` It begins something: an attack, a roll, a fall.
- `void Swing(bool heavy = false)` The next blow of the chain, now or as soon as the last one allows it.
- `bool Strike(Attack a, Health at = null)` A certain attack at somebody, right away. False when it is busy.
- `bool Dodge(Vector3 way = default)` Out of the way. Back or without a direction it hops, everywhere else it rolls.
- `bool Perform(string clip, float speed = 1)` Any movement of the figure as a whole, such as "taunt", "roar" or "drink". Blows still make it flinch.
- `void StandDown()` No longer ready to fight, right away.
- `void Reel()` Loses its balance, as after a parry.
- `float Reach(Attack a)` Metres from its middle that an attack reaches, without a step.
- `float Delay(Attack a)` Seconds until an attack meets somebody.

**class Effects** — What a sound, or a whole group of them, goes through on its way to the ear. The values it starts with change nothing.
- `float Gain` Louder or quieter, in dB. 6 is twice as strong.
- `float LowPass` Tones above this many Hz are taken away. 800 is through a wall, 20000 is open.
- `float HighPass` Tones below this many Hz are taken away. 400 is a small loudspeaker, 10 is open.
- `float Bass` In dB, around 220 Hz and below.
- `float Middle` In dB, around 1100 Hz.
- `float Treble` In dB, around 4200 Hz and above.
- `float Squeeze` A compressor: loud and quiet move closer together. 1 is as dense as a voice on the radio.
- `float Drive` Distortion, from warm to torn.
- `float Echo` How loud the first repeat is.
- `float EchoTime` Seconds between repeats, up to 2.7.
- `float EchoRepeat` How much of each repeat is left in the next.
- `float Reverb` More of it goes into the room.
- `float Pitch` Half tones up or down. It does not get faster or slower, as Voice.Pitch would.
- `static Effects Radio` A voice over the radio.
- `static Effects Megaphone` Loudspeakers across a square.
- `static Effects Monster` Something large that speaks.

**class Mix** — A way everything sounds for a while: paused, under water, badly hurt. Several can be on at once, each as strongly as you say. Share); Make your own: Music] = new() { Pitch = -3 } };
- `static Mix Paused` What PauseMenu uses. The game stands still, and its music plays on behind a door.
- `static Mix Underwater` Comes by itself when the camera dips into the sea, a lake or a river.
- `static Mix LowHealth` The world goes dull and the heart pounds. Hud.Wounds turns it on when little life is left.
- `static Mix Indoors` Comes by itself under a roof and between walls: what plays outside gets duller.
- `string Loop` A sound that runs while it is on, such as a heartbeat.
- `Bus[] Holds` These stop where they are while it is fully on, and go on afterwards.
- `float Weight` How strongly it is on right now, 0 to 1.
- `float LoopGain`
- `void Blend(float weight, float seconds = 0.4)` Turn it on or off over some seconds of real time. 0 is off.

**static class Mods** — What players add to a game: a folder or a .zip in "mods", beside the game or in its folder for saves. It holds files as Assets does, and wherever the game asks for one of that name it gets the mod's: textures, models, sounds, scenes, languages, conversations. A mod.json with title, about and by introduces it. Mods never bring code, so they can do no harm. They are on as soon as they are there. The settings list them, with a switch for each.
- `static bool Changed` The player switched some on or off, which needs a new start.
- `static string Folder` Where players put them.
- `static IReadOnlyList<Mods.Mod> All`

**class Mods.Mod**
- `new Mods.Mod(string Name, string Folder, string Title, string About, string By)`
- `bool On` A change counts from the next start of the program.
- `string Name; string Folder; string Title; string About; string By`

**enum Air** `Dust Fireflies Embers Snow Rain Leaves`

**component Motes** — Small things in the air of a 2D game, all over the picture, however far the camera goes. What glows lights what is near.
- `float Amount` 1 is usual, 2 twice as many.
- `Color Color` Clear keeps the colour of its kind.
- `Vector2 Wind` Metres per second, on top of what its kind does.
- `Vector2 Area` Only inside this area around the node. Zero fills the picture.
- `float Distance` Those at another distance move with the camera, like a Parallax.
- `Air Kind`

**abstract class Document** — Something with a file of its own that code and the editor both write, such as Moves and Film. Without a file it is saved inside the scene.
- `string Source` The file it came from.
- `void Save(string path = null)` Write it to a file, by its own name unless another is given.

**class Motion** — One movement of a state.
- `Vector2 At` The values at which it is played alone: speed, or to the side and forward. Without a value to follow, X is how often it is picked compared with the others.
- `float Speed` 1 as recorded, -1 backwards.
- `string Clip`

**class State** — What a figure does until something makes it do something else: one movement, one of several, or a mixture that follows a value.
- `string By` The value the mixture follows, such as speed, or side together with forward in Along. Empty picks one of the movements by chance.
- `string Along` The value the mixture follows, such as speed, or side together with forward in Along. Empty picks one of the movements by chance.
- `bool Travel` The movement moves the figure over the ground, instead of the code.
- `Vector2 Spot` Its place in the graph of the editor.
- `string Name; List<Motion> Motions; bool Loop`

**class Link** — A way from one state to another.
- `string From` Names of states, with commas between them. * is any.
- `string To` Names of states, with commas between them. * is any.
- `string When` When: such as "speed > .5 and not low". Empty as soon as After allows it.
- `float Fade` Seconds in which the old movement dies out.
- `float After` Not before this share of the movement is over, 1 being its end. 0 at any time.

**class Moment** — Something that happens at a moment of a movement: figure.Moment hears of it, and it may have a sound.
- `float At` Seconds after the start of the movement.
- `string Clip; string Name; string Sound`

**class Layer** — States for a part of the body, on top of the layers before it.
- `string Bones` Which bones: "upper body", "arms", "left arm", "head", "legs", or the name of a bone and all that hangs on it. Several with commas, a minus leaves some out. Empty is everything.
- `string Weight` How much of it shows, from 0 to 1, as a number or by values: "ready * .5". Empty is all.
- `bool Additive` Adds how its movements differ from their first moment, instead of replacing what is below.
- `bool Steady` Holds the direction it has in its own movement, so that arms that aim do not sway with the hips that run.
- `string Name; List<State> States; List<Link> Links`
- `State State(string name, string clip = "", float speed = 1, bool travel = false)` A movement that repeats. No clip is a state in which the layer does nothing.
- `State Once(string name, string clip, string then = "", float speed = 1, bool travel = false, float fade = 0.2)` A movement that plays once and then goes on to another state, or stays as it ends.
- `State Any(string name, params (string, float)[] clips)` Another one of these each time, those with a higher number more often.
- `State Blend(string name, string by, params (string, float)[] clips)` A mixture by one value: each movement comes with the value at which it is played alone. By speed, steps stay in time with each other and with the ground.
- `State Blend(string name, string side, string forward, params (string, float, float)[] clips)` A mixture by two values, such as "side" and "forward": each movement comes with both. A clip is played backwards when it stands for the opposite of the way it walks.
- `Link Go(string from, string to, string when = "", float fade = 0.2, float after = 0)` Change from one state to another when something is so, such as "speed > .5 and not low". From * is from any. After is the share of the movement that has to be over first.
- `State Blend(string name, Func<float> by, params (string, float)[] clips)`
- `Link Go(string from, string to, Func<bool> when, float fade = 0.2, float after = 0)`
- `State Find(string name)`

**class Moves** : Document — How a figure gets from one movement to the next: states, and what leads from one to another. Give it to Animator.Moves. It knows speed, forward, side, up (in m/s), turn (in degrees per second), grounded, swimming, time and done by itself; the game adds its own with figure["low"] = true and figure.Fire("hit").
- `List<Layer> Layers` The first one is the whole body.
- `List<Moment> Moments`
- `static Moves Load(string path)` Load a file made in the editor. The same file is shared by every figure that uses it.
- `State Blend(string name, string by, params (string, float)[] clips)` A mixture by one value: each movement comes with the value at which it is played alone. By speed, steps stay in time with each other and with the ground.
- `State Blend(string name, string side, string forward, params (string, float, float)[] clips)` A mixture by two values, such as "side" and "forward".
- `Link Go(string from, string to, string when = "", float fade = 0.2, float after = 0)` Change from one state to another when something is so, such as "speed > .5 and not low". From * is from any. After is the share of the movement that has to be over first.
- `Layer Layer(string name, string bones, bool additive = false, string weight = "")` States of their own for a part of the body: "upper body", "arms", "head" or a bone and all that hangs on it.
- `Moment On(string clip, float at, string name, string sound = "")` Something happens this many seconds into a movement: figure.Moment is told the name, and a sound is heard.
- `State State(string name, string clip = "", float speed = 1, bool travel = false)`
- `State Once(string name, string clip, string then = "", float speed = 1, bool travel = false, float fade = 0.2)`
- `State Any(string name, params (string, float)[] clips)`
- `State Blend(string name, Func<float> by, params (string, float)[] clips)`
- `Link Go(string from, string to, Func<bool> when, float fade = 0.2, float after = 0)`

**struct Value** — A number or a yes or no that Moves look at.
- `new Value(float Number)` A number or a yes or no that Moves look at.
- `float Number`

**component Platformer** — A hero for games seen from the side: runs, jumps and stands on slopes, ledges and moving platforms. It feels right as it is. Its node is where the feet are. A Sprite on the same node plays idle, run, jump, fall, land, wall and dash by itself when its sheet has them.
- `Vector2 Size` Width and height in metres.
- `float Speed` Metres per second.
- `float Pickup` Seconds to full speed on the ground. In the air it takes longer.
- `bool Player` Listens to the player. Off for enemies, which set Wish.
- `float JumpHeight` Metres that a full jump rises. Letting go early makes it lower.
- `float JumpTime` Seconds from the ground to the top.
- `int AirJumps` More jumps in the air.
- `float FallPull` How much harder it falls than it rises.
- `float Coyote` Seconds in which a jump still works after walking off an edge.
- `float Early` Seconds that a jump pressed too early waits for the ground.
- `bool Walls` Slides down walls slowly and jumps off them.
- `int Dashes` Dashes in the air before it has to land, 0 for none.
- `float Steepest` Steepest slope it can stand on, in degrees.
- `float Pushes` Pushes loose bodies up to this many kilograms.
- `bool Lively` Dust at the feet, and the picture squeezes a little when it lands.
- `Vector2 Wish` Where it wants to go: X from -1 to 1, Y below -.5 to drop through a ledge with a jump.
- `bool Holding` The jump button is held, which makes a jump go all the way up.
- `Node Ground` What it stands on.
- `int Wall` The wall it slides on: -1 left, 1 right, 0 none.
- `int Facing` 1 looks right, -1 left.
- `float MostFall; float DashSpeed; float DashTime; Vector2 Velocity; bool Grounded; bool Dashing`
- `event Action Jumped`
- `event Action Dashed`
- `event Action Crushed`
- `event Action<float> Landed` It came down, with this speed.
- `void Jump()` Jump as soon as that is possible, for enemies and for scripts.
- `void Dash(Vector2 way = default)` Dash that way, or ahead.
- `void Throw(Vector2 velocity, float seconds = 0.18)` Thrown by a hit or a spring. For some seconds the player cannot steer against it.

**component TopDown** — A hero for games seen from above. A Sprite on the same node plays idle and walk, or walk-up, walk-down and walk-side when its sheet has them.
- `Vector2 Size` Size of what stops at walls, in metres. Less than the picture, so that a head can be in front of a wall.
- `float Dash` Metres that a dash goes, 0 for none.
- `Vector2 Facing` Where it looks.
- `float Speed; float Pickup; bool Player; Vector2 Wish; Vector2 Velocity; bool Dashing`
- `event Action Dashed`
- `void Throw(Vector2 velocity, float seconds = 0.15)` Thrown by a hit.

**component Shuttle** — Moves its node there and back, or around through several places, and carries what stands on it. For platforms, lifts, saws and doors.
- `List<Vector3> Stops` Places to go to, in metres from where it starts.
- `float Wait` Seconds at every place.
- `bool Around` Goes on from the last place to the first instead of turning back.
- `bool Soft` Slows down before it stops.
- `float Phase` Share of the way at which it starts, so that several do not move as one.
- `bool Running` Stands still until this is on.
- `float Speed`

**static class Preset** — Values of a component kept in a file of the game, Assets/Presets/Health/Boss.json, for any other of its kind. The menu of a component in the editor keeps and uses them. Use("Boss");
- `static T Use<T>(T component, string name)` Give a component the values kept under this name. Those that the file does not mention go back to usual; what it points at in the scene stays.

**static class Seats** — Several people at one screen. Say how many there are with Seats.Count, and give the node of each player a Seat from 1 on. Whatever hangs below it, and whatever its components make, belongs to that player: their Input is what this one player does, their camera shows in this player's part of the window, and Ui and Camera.ToScreen mean that part. So code that was written for one player works for four. Everyone gets a gamepad. When there is one too few, the first plays with keyboard and mouse. Two without any gamepad share the keyboard: of every control's keys, the first belongs to the one and the second to the other.
- `static int Count` How many people play here, 1 to 4.
- `static bool Stacked` Two people one above the other, which suits driving, instead of side by side.
- `static int Now` Whose code runs right now, 1 to 4. 0 is nobody's, such as the rules of the game or a menu: it hears every gamepad and draws on the whole window.
- `static bool Divided` The window is divided. It is as soon as each of them has a camera, and not while a camera without a seat has a higher Priority, as for a menu, a film or one picture that all share.
- `static int Most`
- `static string Device(int seat)` What somebody plays with, for the screen where people join: "Keyboard", "Gamepad", "Gamepad 2", or nothing as long as there is no device for them.
- `static Seats.Turn As(int seat)` Do something as one of the players: using (Seats.As(2)) Input.Pressed("Jump"). For code that belongs to nobody.

**struct Seats.Turn** — Goes back to whoever it was before when it is disposed.
- `void Dispose()`

**struct Wait** — What a sequence waits for before it goes on: "yield return 2f" is two seconds of game time, Wait.Until(() => door.Open) something that has to happen, Wait.Tick the next tick, Wait.For(Other()) all of another sequence, and Wait.Tween(1, t => …) a value that is driven meanwhile. A Sequence that runs already can be waited for as well.
- `static Wait Tick`
- `static Wait Until(Func<bool> happened)` As long as this is false. It is asked every tick.
- `static Wait For(IEnumerable<Wait> other)` To the end of another sequence, which runs as a part of this one.
- `static Wait Tween(float seconds, Action<float> step, Ease ease = InOut)` Drive a value from 0 to 1, and go on when it is there.

**class Sequence** — Something that happens step by step. Started with Begin in a component, or World.Begin.
- `bool Running` False once it came to its end, was stopped, or what it belongs to is gone.
- `void Stop()` End it here. Its finally blocks run.

**enum When** `Now Beat Bar End` When a change in the music happens.

**class Song** — Music that follows the game. It has sections, such as calm and fight, and each is a stack of layers that play in step. Intensity brings the layers in one after another, and Go changes the section on the beat. Go("fight"); Layers are recordings in the Assets of the game or full paths, all at the same speed. Long ones are read from the file while they play.
- `new Song(float bpm, int beats = 4)` Music that follows the game. It has sections, such as calm and fight, and each is a stack of layers that play in step. Intensity brings the layers in one after another, and Go changes the section on the beat. Go("fight"); Layers are recordings in the Assets of the game or full paths, all at the same speed. Long ones are read from the file while they play.
- `float Gain` Loudness of all of it.
- `float Intensity` 0 plays the first layer alone, 1 plays all. The ones between fade in as it rises.
- `string Section` The section that plays.
- `double Beat` Beats since it began, with the fraction.
- `event Action<int> Beats` Raised on every beat with its number in the bar, 0 first. Lights and enemies can move to it.
- `void Play(string section, float fade = 1)` Begin with a section.
- `void Go(string section, When on = Bar, float fade = 0.08)` Change to another section at the next beat, bar or end of the longest layer. A layer that both have plays on without a break.
- `void Level(string layer, float gain, float seconds = 1)` Loudness of one layer by hand, on top of what Intensity does.
- `void Sting(string sound, When on = Beat, float gain = 1)` A single sound in step with the music: a hit, a cymbal, a fanfare.
- `void Stop(float fade = 2)`

**component Speaker** — Somebody with a voice. Say a line and it is heard from the mouth, the lips move, the hands talk along and it can be read below, with an arrow when the speaker is out of sight: Say("Over here!"); Without a recording a voice of syllables speaks. Dialogue finds speakers by their name.
- `string Called` The name used in dialogue files, such as "Runa". Empty takes the name of the node.
- `string Title` The name players read. Empty shows Called.
- `float Pitch` Below 1 for a deep voice, above for a high one.
- `string Script` The conversation that Talk starts, such as "dialogue/runa.txt".
- `Texture Portrait` A picture for conversations. "runa.png" also shows "runa_happy.png" and so on when those exist. Without one the face itself is shown.
- `bool Talking` True while a line is being said.
- `bool Busy` True while a line is being said or a conversation with this one goes on.
- `string Mood` calm, happy, sad, angry, afraid or surprised.
- `Color Color`
- `static Speaker Find(string name)` The speaker with this name, or null.
- `Dialogue Talk(object with = null)` Start the conversation in Script.
- `float Say(string words, Sound recording = null, string mood = "")` Say something that can be read below. A recording is played if there is one, otherwise the voice of syllables. Returns the seconds it takes.

**static class Subtitles** — What is said, to read along: Subtitles.Show("Radio", "Two of them, north side."). Speakers do it by themselves. Players switch them off or make them larger in the settings.
- `static bool Used` The game has speech, so the settings offer subtitles. Set by itself with the first speaker or line.
- `static IEnumerable<string> Showing` What can be read right now, for tests: "Runa: Over here!".
- `static float Time(string text)` Seconds in which a text can be read in comfort.
- `static void Show(string who, string text, float seconds = 0, Color? color = null, Speaker speaker = null, Vector3? at = null)` Show a line for some seconds, 0 for as long as reading takes. Sounds that matter can be told too: Show("", "[thunder]", at: place).
- `static void Clear()`

**class Spring** — How one kind of thing swings, see Springs.
- `string Bones` The bones it is for: words in their names with commas between them, such as "tail, braid". Every bone below them swings too.
- `float Stiffness` How often it swings to and fro in a second. A cape does so once in two seconds, a tail once a second, an ear four times.
- `float Damping` How soon it comes to rest: 0 swings on for long, 1 does not swing at all.
- `float Gravity` How much its own weight pulls it down from the pose it was made in.
- `float Air` How much air it catches, from its own speed and from the wind.
- `float Radius` Half as thick as it is, in metres. It keeps so far away from the body.
- `float Limit` The furthest it bends at each joint, in degrees.
- `bool Sheet` Hangs in several strands side by side that stay together, as capes and skirts do.

**component Springs** — Lets everything swing that hangs on a figure: tails, ears, hair, capes, skirts, straps and antennae. It finds them by the names of their bones and knows how each kind behaves. Gait adds it by itself to a figure that has such bones. Springs in the list come before what it knows by itself.
- `List<Spring> List` For bones with other names, or to swing in another way.
- `float Stiffness` Everything stiffer or looser at once.
- `bool Collide` Stays outside of the arms, legs and body.
- `float Distance` Further away from the camera it moves only with the figure, and costs nothing.
- `float Wind`

**struct Frame** — One picture of a Sheet: its place in the image and in the whole frame, in pixels from the top left, how long it shows and what happens then.
- `new Frame(int X, int Y, int Width, int Height, int Left = 0, int Top = 0, float Seconds = 0.1, string Event = null)` One picture of a Sheet: its place in the image and in the whole frame, in pixels from the top left, how long it shows and what happens then.
- `int X; int Y; int Width; int Height; int Left; int Top; float Seconds; string Event`

**class Move** — A named run of frames, such as "walk".
- `int[] Frames` Numbers of the frames in the order they show.
- `bool Loop` Starts over at its end. Otherwise it stays on its last frame.
- `float Each` Seconds per frame, 0 for the frames' own.
- `Dictionary<int, string> Events` Names of events by position in Frames.
- `string Name`

**class Sheet** — An image cut into frames, with named moves: an .aseprite file as it is, or any image with a grid or a small .json beside it.
- `int Width` Size of a whole frame in pixels.
- `IReadOnlyDictionary<string, Vector4> Areas` Named areas from Aseprite, in pixels of the frame: left, top, right, bottom.
- `float PixelsPerMetre` Pixels of the art per metre of the world. Up to 48 it counts as pixel art and stays sharp, above that it is painted art and is drawn smooth.
- `Vector4 Border` Pixels on the left, top, right and bottom that keep their size when the picture is stretched with Fill.Nine.
- `Vector2? Pivot` The point of the picture that sits on its node, from 0,0 at the bottom left to 1,1 at the top right. Null leaves it to the sprite.
- `string Source; int Height; Texture Image; IReadOnlyList<Frame> Frames; IReadOnlyDictionary<string, Move> Moves`
- `static Sheet Load(string path, int width = 0, int height = 0, float pixels = 0)` Load an .aseprite file, or an image. width and height cut an image into frames of that many pixels, from the left and then down. "hero.png@16x24" says the same in one text.
- `static Sheet Create(int imageWidth, int imageHeight, uint[] pixels, int width = 0, int height = 0)` Make a sheet from code. pixels holds one RGBA value per pixel, see Color.Bytes. width and height are those of one frame.

**enum Fill** `Stretch Nine Tile` How a picture fills a size other than its own.

**component Sprite** — A picture in a 2D game, still or moving. Needs a FlatCamera to be seen.
- `Sheet Sheet` The picture: an image, or a sheet of frames. "hero.png@16x24" cuts an image into frames.
- `string Move` The move that plays, such as "run". Empty shows one frame.
- `int Index` The frame to show when no move plays.
- `float Speed` 1 as drawn, 2 twice as fast.
- `bool Flip` Look the other way.
- `Vector2 Pivot` The point that sits on the node: 0.5, 0 is the middle of the bottom edge.
- `Vector2 Size` Metres. Zero takes it from the picture.
- `float PixelsPerMetre` Pixels of the art per metre, 0 for what the sheet says. Up to 48 stays sharp, above that is smooth.
- `Color Outline` A line around the picture, one pixel of the art wide.
- `float Lit` 1 takes all of the light around it, 0 shows its colours as they were painted.
- `float? Glow` How brightly it shines itself. Above 1 it blooms, and it lights what is near. A layer or image called glow says which parts do, and those shine with 1.5 when this is empty.
- `bool Shadow` Lamps cast its shadow.
- `bool Add` Adds to what is behind instead of covering it, for light and magic.
- `bool Done` A move that does not loop has shown its last frame.
- `int Step` Position in the move, counted in frames.
- `Vector2 Extent` Metres it covers, before the scale of its node.
- `Color Tint; Fill Fill`
- `event Action<string> Event` An event of the move happened, by its name.
- `Sprite Play(string name, string next = null)` Play a move of the sheet. Asking for the one that plays already changes nothing. next follows when it ends, for moves that loop too.
- `Sprite Play(string name, Action done)` Play a move once and then do something.
- `bool Has(string name)` The sheet has a move of that name.
- `Sprite On(string move, int frame, Action act)` Do something whenever a move reaches a frame, counted from 0 within the move.
- `Sprite On(string name, Action act)` Do something whenever an event of that name comes up in any move.
- `void Flash(Color color, float seconds = 0.12)` Turn into a colour for a moment, for hits.
- `void Squash(float amount)` Squeeze it flat with a positive amount or pull it long with a negative one. It springs back.
- `Vector2 Spot(string slice)` Where a slice of the sheet is in the world right now, such as the hand or the end of a gun. In Aseprite a slice can lie somewhere else in every frame.

**class CommandAttribute** : Attribute — Puts a method, field or property on the console, where it can be called or changed while the game runs: [Command("Gives coins")] static void Give(int coins) => Purse += coins; [Command("Nothing hurts you", Cheat = true)] static bool God; Members of a component work as well and mean every living one. The name is that of the member unless Name says something else.
- `new CommandAttribute(string help = "")` Puts a method, field or property on the console, where it can be called or changed while the game runs: [Command("Gives coins")] static void Give(int coins) => Purse += coins; [Command("Nothing hurts you", Cheat = true)] static bool God; Members of a component work as well and mean every living one. The name is that of the member unless Name says something else.
- `bool Cheat` Only works while Terminal.Cheats is on, and sets Terminal.Cheated.
- `string Help; string Name`

**static class Terminal** — The console of every game: the log with its levels and a search, and commands with completion and history. The key left of 1 opens it while developing. Players of a shipped game find a switch in the settings.
- `static bool Open` It is on the screen. The game gets no keys then.
- `static bool Allowed` Whether the key opens it. On while developing, and in a shipped game once the player switches it on.
- `static bool Cheats` Whether commands marked Cheat work. Switched off, everything they changed goes back. Guests in a game over the network never have them.
- `static bool Cheated` A cheat was used since the start, for games that keep scores or achievements honest.
- `static string Run(string line)` Run a line as if it was typed, such as "give 3". Returns what it answers. Mistakes come back as text too and are logged as errors.
- `static void Show(bool open)` Put it on the screen or away.

**class MapThing** — An object from a map that Tiled made: a point or an area with a name, a class and properties.
- `string Kind` Its class, called type in older files.
- `Vector2 At` The point, or the middle of the lower edge of an area or a picture.
- `float Turn` In degrees, to the left.
- `Vector2[] Points` Corners of a polygon or a line in the world.
- `string Name; Vector2 Size; IReadOnlyDictionary<string, string> Values`
- `float Number(string name, float other = 0)`

**enum TileShape** `Square Isometric Hexagonal HexagonalColumns`

**enum Solid** `None Full Ledge Up Down UpLow UpHigh DownHigh DownLow Half` What stops at a tile. The slopes are named by where they lead to when walking right, the low and high ones take two tiles.

**enum Weave** `One Nine Sides Blob` How a kind of tile picks its picture.

**class TileRule** — A picture for certain neighbours. Around has nine signs for the tiles above, beside and below: # the same kind, . another, ? either.
- `string Around; int[] Tiles`

**class TileKind** — One kind of tile with a name, such as rock or planks. The map only stores where which kind is.
- `string Key` The sign for it in maps written as text.
- `int[] Tiles` Numbers of tiles in the image, counted from the top left. See Weave.
- `int[] Inner` More pictures for places with the same kind all around.
- `float InnerChance` How often one of them is used.
- `int[] Above` Things that grow on top where the tile above is empty: grass, stones, snow.
- `int[] Below` The same for what hangs below.
- `List<TileRule> Rules` Come before everything else.
- `string[] Joins` Other kinds that count as the same for the edges.
- `float Fps` Frames per second when Tiles are an animation.
- `float Glow` How much it shines itself, where the image called glow says so or as a whole.
- `bool Clear` Light passes through even if it is solid, as with glass or a fence.
- `string Name; Weave Weave; float AboveChance; float BelowChance; Solid Solid`

**class Tileset** — The tiles that a map is made of: an image with a grid, and what the tiles in it mean. Write it in code or as a .tiles file beside the image.
- `int Width` Pixels of one tile.
- `float PixelsPerMetre` Pixels of the art per metre. A tile of that many pixels is a metre wide.
- `string Source; string Image; int Height; int Margin; int Gap; List<TileKind> Kinds; Sheet Sheet`
- `TileKind Single(int tile, Solid solid = None)` The kind that is just this one tile of the image. Made when it is not there yet.
- `static Tileset Load(string path)`
- `void Save(string path)`
- `TileKind Kind(string name)`

**class TileLayer** — One sheet of a map: what lies where. The first row of the image is at the top, rows of the map count upwards.
- `bool Solid` Its solid tiles stop things. Off for decoration.
- `string[] Rows` The tiles as text, one line per row: where it starts, and then how often which kind.
- `string Name; Depth Depth; int Order; Color Tint; float Lit; float Distance; bool Shown`
- `IEnumerable<(int, int, int)> All()` Every place that is not empty.

**component Tilemap** — A map of tiles: square, isometric or hexagonal, with layers, edges that fit themselves, moving tiles and solid ground without seams. Its node is the lower left corner of tile 0, 0.
- `Vector2 Cell` Metres from tile to tile. Zero takes it from the tiles, and half as high as wide for isometric ones.
- `List<string> Names` Names of the kinds that the numbers in the layers mean, so a map still fits when its Tileset has changed.
- `bool Shadows` Lamps cast shadows of the solid tiles.
- `bool Collides` Things stop at the solid tiles.
- `(Vector2, Vector2)? Area` The area that has tiles, in the world. Null while it is empty.
- `Tileset Tiles; TileShape Shape; List<TileLayer> Layers`
- `Vector2 Middle(int x, int y)` The middle of a tile in the world.
- `(int, int) Tile(Vector2 at)` The tile at a place in the world.
- `TileLayer Layer(string name, Depth depth, bool solid = false)` Add a layer, in front of or behind the others by its Depth.
- `void Set(int x, int y, string kind, TileLayer layer = null)` Put a kind of tile somewhere. Null clears the place.
- `TileKind Get(int x, int y, TileLayer layer = null)` The kind of tile at a place, or null.
- `bool IsSolid(Vector2 at)` There is a full solid tile at a place.
- `IEnumerable<Vector2> Find(string kind)` Middles of all tiles of a kind.
- `Tilemap Write(string text, Action<Char, Vector2> thing = null, int x = 0, int y = 0, TileLayer layer = null)` Write a map as text. Signs are the Key of the kinds, and what is no kind goes to thing with its place: the middle of the lower edge of that tile. The last line is row y.
- `void Load(string path, Action<MapThing> thing = null)` Take the tiles and layers of a map from Tiled, a .tmj file. Objects in it go to thing. Tiles are solid when they or their layer have a property called solid, or a shape in Tiled's collision editor.
- `void Settle()` Build changed ground now instead of at the end of the tick, when the next line already needs it.
- `TileLayer Layer(string name)`
- `void Set(int x, int y, int width, int height, string kind, TileLayer layer = null)`
- `TileKind Get(Vector2 at, TileLayer layer = null)`

**component Usable** — Something to walk up to and use: a switch, a chest, a letter, a person to talk to. Whoever plays with a FirstPerson or ThirdPerson rig sees its Text beside the key when they look at it from near by, and pressing "Use" raises Used. That is E, or X on a gamepad, unless you Bind "Use" yourself. Of several the one in the middle of the view counts, and nothing works through a wall.
- `string Text` What pressing does: "Open the chest".
- `float Reach` Metres from which it can be used.
- `float Hold` Seconds to hold the key, for what nobody should do by accident. 0 for a short press.
- `Func<bool> Ready` It can be used now. Without one it always can.
- `static Usable Now` What the player whose code runs could use now.
- `static bool Prompts` Off when your own interface says it, from Now.
- `event Action<Node> Used` Somebody used it. Gives who, the node of their rig.
- `void Use(Node who)` Use it, as if a player had.
- `static void Offer(Node who, Vector3 eyes, Vector3 look, bool wide = false)` For a rig of your own, every Tick: what who can use from these eyes, and using it when they press the key. FirstPerson and ThirdPerson do it by themselves.

**enum VideoOn** `Panel Model FullScreen Image` Where a video is seen.

**component Video** — Plays a video with its sound. Over the whole window, and then something else: Show()); Or on a screen in the world: Loop = true; }); Videos are MP4 files with H.264 pictures and AAC sound. Every computer plays them, whatever its graphics card. Subtitles lie beside them: intro.srt, intro.ar.srt.
- `string File` The file in Assets, such as "videos/intro.mp4".
- `Vector2 Size` Width and height of the panel in metres. A height of 0 follows the video.
- `string Surface` The material of the model that shows it.
- `float Range` Metres within which it is heard. 0 is the same everywhere.
- `bool Skip` On the whole window: pressing a key twice ends it.
- `static bool Showing` True while a video fills the window. Named controls answer nothing then.
- `Texture Image` The picture right now, for any material and for Ui.Image: Image;
- `float Time` Seconds into the video. Set it to jump.
- `float Length` Seconds it lasts.
- `float Aspect` Width by height, as it is seen.
- `VideoOn On; float Glow; bool Playing; bool Loop; float Speed; float Gain; Bus Bus; bool InEditor`
- `event Action Ended` Raised when the last picture was shown or the player skipped it. A video that loops never ends.
- `static Video Show(string file, Action done = null)` Play a video over the whole window while the game waits, then do something. That happens in any case, also when the player skips the video or the file is missing.

**enum VolumeKind** `Asteroid Island Planet` The shapes that a Volume makes from its seed.

**component Volume** — Ground without a land around it: an asteroid, a floating island, a small planet, or any shape of your own. It can be placed, turned, moved, dug and built on, and is saved with the scene.
- `float Radius` Metres from the middle to the outside.
- `int Seed` Another number is another shape.
- `float Grain` Metres between the points of the ground. Smaller shows finer edges and costs more.
- `float SoilDepth` Metres of soil over the rock, on what faces up. Asteroids have none.
- `List<Earth> Ores` What runs through the rock in veins. The first three are seen on the walls.
- `bool Moves` Set it when the volume travels or turns, so that it pushes what is in its way.
- `Material Material` The Volume surface: rock, soil and grass by slope. Its values are those of Surfaces.Terrain.
- `Func<Vector3, float> Shape` Your own shape in place of Kind: gets a point in local metres and returns how far outside it lies, less than 0 inside. Set Size as well.
- `Vector3 Size` The box around your own Shape.
- `byte[] Changes` Everything that was dug, filled and painted since it was made, in few bytes. Put it into your save, and give it back to the same volume.
- `string Data` The file in Assets that holds what was changed in the editor.
- `VolumeKind Kind; bool InEditor`
- `Haul Dig(Vector3 at, float radius)` Take a ball of ground away. Returns what came out of it.
- `Haul Dig(Form form)` Take ground away. All shapes are given in the world, wherever the volume is and however it is turned.
- `Haul Fill(Vector3 at, float radius, Earth of = null)` Put a ball of ground there.
- `Haul Fill(Form form, Earth of = null)` Put ground there. It is rock unless you name one of the Ores or Earth.Soil.
- `void Soften(Vector3 at, float radius, float strength = 0.5)` Round off edges and steps.
- `void Paint(Form form, Earth of)` Turn the ground in a shape into another kind.
- `bool Solid(Vector3 at)` True in the ground, false in the air and in what was dug.
- `float Distance(Vector3 at)` Metres to the surface, less than 0 in the ground. Exact only close to it.
- `Earth KindAt(Vector3 at)` What the ground is made of at a point.
- `Stuff Stuff(Vector3 at)` What a foot meets at a point.

**class Ask** — A request with everything there is to say about it, for Web.Send.
- `new Ask(string url)` A request with everything there is to say about it, for Web.Send.
- `object Body` An object goes as JSON, a string as text, bytes as they are. HttpContent works too, such as FormUrlEncodedContent.
- `Component By` It ends with this component, and nothing after the await runs then.
- `float Timeout` Seconds without a word from the other side until it gives up.
- `CancellationToken Cancel` Ends it by hand. The answer then says so.
- `Action<float> Progress` Called in every frame that brought something, with 0 to 1, or -1 while the size is unknown.
- `string File` Write what comes into this file instead of keeping it in memory. It appears once it is complete.
- `string Url; string Method; (string, string)[] Headers`

**class Answer** — What came back. Nothing is ever thrown: look at Ok, and Error says in a sentence what went wrong.
- `int Status` 200 for fine, 404 for not there and so on. 0 when nothing came back.
- `float Seconds` Seconds it took.
- `bool Ok; string Error; byte[] Bytes; string Text`
- `T Read<T>()` JSON as an object or a record. Names match however they are written: playerName, PlayerName or player_name. Null, and an Error, when it does not fit.

**static class Web** — Things from the internet. Everything arrives on the main thread, in the middle of your method, and nothing arrives any more once the component is gone: it failed, and the log says why }
- `static Task<T> Json<T>(string url, Component by = null)` JSON as an object, a record or an array of them.
- `static Task<Texture> Texture(string url, Component by = null)` An image, for materials and Ui.Image: PNG, JPG and the others that Texture.Load reads. A copy stays on this computer, so next time it only asks whether there is a new one, and shows the copy when there is no connection.
- `static Task<Sound> Sound(string url, Component by = null)` A sound: OGG, WAV, MP3 or FLAC. A copy stays on this computer too.
- `static Task<string> Download(string url, string path, Component by = null, Action<float> progress = null)` Into a file, such as "levels/moon.zip" in the game's own folder for data. Gives the full path, or null when it failed.
- `static Task<Answer> Post(string url, object body, Component by = null)` Send an object as JSON. The answer has the rest: Ok) …
- `static Task<Answer> Send(Ask ask)` Any request, with headers, another method, progress and so on.
- `static Task<string> Text(string url, Component by = null)`

**enum Corner** `TopLeft TopRight BottomLeft BottomRight` A place on the screen for something small.

**component WorldMap** — The world from above: a small map in a corner, and the whole of it with M or Back. It photographs the land by itself when the game starts, by day and in clear weather, without whatever moves. A MapMark puts something on it. With a MapCamera a click goes there.
- `Vector2 Size` In the middle, where the node is: metres from west to east and from south to north. Zero takes in the terrain, or everything there is.
- `float Shown` Metres the small map shows from edge to edge. 0 shows the whole area.
- `Node Target` In the middle of the small map, with an arrow. Without one it is whoever looks through the camera.
- `bool Turns` The way one looks is up. Otherwise north is, towards +Z.
- `float Wide` Width of the small map on the screen, which is 1080 high, and its distance from the edges.
- `float Cut` Nothing above this height is on it, for the plan of a house or a cave: just below the ceiling. 0 leaves everything.
- `int Detail` Pixels of the photograph along the longer side.
- `bool Opens` M on the keyboard and Back on a gamepad open the whole map. The control is called "Map" in the settings.
- `bool Open` The whole map lies over the screen.
- `bool Visible` Drawn at all. An own interface can draw Image instead, and find places with At and Under.
- `Texture Image` The photograph. North is at the top.
- `bool Round; Corner Corner; float Margin`
- `event Action<Vector3, Key> Clicked` Somebody clicked a place on the map, with the left or the right button.
- `void Take()` Photograph the land again, after it changed. It takes a moment.
- `Vector2 At(Vector3 world)` Where a place is on the map that shows now, in interface units.
- `bool Under(Vector2 point, out Vector3 world)` The place of the world under a point of the screen, such as Ui.Mouse. False beside the map.

**component MapMark** — Puts its node on the WorldMap: people, enemies, shops, goals.
- `string Icon` An icon by name, as in Ui.Icon: "store", "flag", "skull". Without one a dot.
- `string Text` Said under it on the whole map.
- `bool Turns` An arrow that points where it looks.
- `bool Always` Stays at the edge of the small map when it is farther away, for goals.
- `Color Color; float Size; bool Shown`

**component Shroud** — Fog of war: land nobody of the own team has been to is dark, land out of sight is dim and hides whoever is there. Give everybody a Sight. It lies over the world and over the WorldMap.
- `Vector2 Size` Metres it covers around its node. Zero takes the size of the terrain.
- `float Cell` Metres of one square of it.
- `int Team` Whose eyes count: the team of a Health or Sight.
- `float Dim` How dark it is where somebody has been but nobody is now, 0 to 1, and where nobody has been.
- `bool Lifted` Gone for now, everything is seen.
- `byte[] Memory` What is known of the land, for a saved game: write it to a file, and set it when the game goes on.
- `static Shroud Main; float Dark; Color Color; Texture Image`
- `bool Sees(Vector3 at)` Somebody of the team sees this place now.
- `bool Knows(Vector3 at)` Somebody of the team has been near it.
- `void Reveal(Vector3 at, float radius)` Uncover a circle for good, for the start of a game or a spell.

**component Sight** — Sees for its team under a Shroud. Whoever belongs to another team is only shown while somebody of the own team sees them.
- `float Range` Metres it sees.
- `int Team` Whose it is. A Health on the node knows it too.
- `bool Stays` Once seen it stays in the picture, for buildings.
- `bool Hidden` Out of sight for the player's team now.
