using System.Diagnostics;
namespace Ara.Editor;

/// <summary>What the editor remembers between runs, for each game.</summary>
sealed class StudioState
{
    public float Left { get; set; } = 264; public float Right { get; set; } = 336; public float Bottom { get; set; } = 232; public float Zoom { get; set; }
    public bool BottomOpen { get; set; } = true; public bool Grid { get; set; } = true; public bool Icons { get; set; } = true; public bool Colliders { get; set; } public bool Wires { get; set; } public bool WorkLight { get; set; }
    public bool Snap { get; set; } public bool Local { get; set; } public float MoveStep { get; set; } = .5f; public float TurnStep { get; set; } = 15; public float ScaleStep { get; set; } = .1f;
    public string Scene { get; set; } = ""; public Dictionary<string, float[]> Views { get; set; } = [];
    /// <summary>Selected when the code was compiled again, as places in the tree.</summary>
    public string[] Chosen { get; set; } = [];
}

/// <summary>The editor: an interface around the running engine, in the same process as the game.</summary>
static class Studio
{
    public static StudioState State = new();
    public static readonly List<Node> Selected = [];
    public static Tool Tool = Tool.Move;
    /// <summary>File shown in the inspector while no node is selected.</summary>
    public static string? Asset;
    public static int Panel;       // inspector, world, picture
    public const int FilmTab = 4, MovesTab = 5; static int below;    // assets, library, console, profiler, film, movements, check, frame
    public static int Tab { get => State.BottomOpen ? below : -1; set { below = value; State.BottomOpen = true; Tall(); } }
    /// <summary>A panel that needs some height.</summary>
    static void Tall() { if (below >= FilmTab && State.Bottom < 300) State.Bottom = 300; }
    static bool wide;              // only the view
    static bool code;              // the game's code builds this world, no scene file
    static bool plain;
    public static bool PlainWeather { get => plain; set { plain = value; World.Shown = value ? new Weather { Clouds = .15f, CloudShadows = false } : null; } }

    // ---- what the engine asks
    public static bool Flying, GameFocused; static bool ejected;
    public static bool OwnCamera => !World.Playing || ejected;
    public static bool Snapping => State.Snap != (Input.Down(Key.LeftCtrl) || Input.Down(Key.RightCtrl));
    public static bool HasGround => !World.Playing && Digger.Any;
    public static float Zoom => State.Zoom > 0 ? State.Zoom : MathF.Max(1, MathF.Round(App.Height / 1080f * 4) / 4);

    static readonly List<Action> later = [];
    /// <summary>Do something after the interface of this frame is finished.</summary>
    public static void Later(Action act) => later.Add(act);

    // ---- dragging things between panels
    public readonly record struct Load(object What, string Label, string Icon);
    public static Load? Carried; public static bool Dropped => Carried != null && Input.Released(Key.Mouse1);
    public static void Carry(object what, string label, string icon) => Carried = new(what, label, icon);

    // ---- selection
    public static void Select(params Node[] nodes) => Select((IReadOnlyList<Node>)nodes);
    public static void Select(IReadOnlyList<Node> nodes) { var list = nodes.Where(n => n.Alive).Distinct().ToList(); Selected.Clear(); Selected.AddRange(list); if (list.Count > 0) { Asset = null; if (Panel != 0) Panel = 0; if (!Input.Down(Key.Mouse1) || Stage.Hovered) Tree.Reveal(list[^1]); } }
    public static void Toggle(Node n) { if (!Selected.Remove(n)) Selected.Add(n); Asset = null; }
    /// <summary>Drop nodes that no longer exist.</summary>
    public static void Forget() => Selected.RemoveAll(n => !n.Alive);
    public static string FreeName(string name, Node? except = null)
    {
        var taken = World.Everything().Where(n => n != except).Select(n => n.Name).ToHashSet(); if (!taken.Contains(name)) return name;
        int digits = name.Length; while (digits > 0 && char.IsDigit(name[digits - 1])) --digits; var stem = name[..digits].TrimEnd(); for (int i = 2; ; ++i) if (!taken.Contains($"{stem} {i}")) return $"{stem} {i}";
    }

    // ---- scenes
    public static void Open(string? scene)
    {
        State = Save.Read<StudioState>("editor");
        var first = scene ?? (Assets.Exists(State.Scene) && State.Scene != "" ? State.Scene : Files.All(Kind.Scene).OrderBy(f => f.Contains("main") ? 0 : 1).FirstOrDefault());
        if (first != null) OpenNow(first); else FromCode();
        Watch(); if (State.Wires) Native.ara_wireframe(1);
        World.EditorCamera = () => Camera.Send(Stage.At, Maths.Angles(Stage.Pitch, Stage.Yaw), Stage.Fov, .05f, 20000, 0, 10, 0, true);
        Layout();
        Ui.Dock = null; Choose();
    }
    static IEnumerable<Node> Beside(Node? parent) => (parent?.Children ?? World.roots).Where(n => !n.Helper);
    static string Where(Node n) => (n.Parent is { } p ? Where(p) + "/" : "") + Beside(n.Parent).ToList().IndexOf(n);
    static Node? At(string where) { Node? n = null; foreach (var part in where.Split('/')) if ((n = Beside(n).ElementAtOrDefault(int.Parse(part))) == null) break; return n; }
    static void Choose() { var again = State.Chosen; if (again.Length == 0) return; State.Chosen = []; Select([.. again.Select(At).OfType<Node>()]); }
    static bool explained;
    static void FromCode()
    {
        void Build()
        {
            code = true; World.Clear(); World.ScenePath = null; Selected.Clear(); History.Clear(); World.Weather = Weather.Clear; World.Picture = Picture.For(Quality.Auto);
            try { App.StartGame(); } catch (Exception e) { Log.Error(e); }
            World.StartPending();
        }
        (Vector3, Quaternion)? Eye() => World.All<Camera>().OrderByDescending(c => c.Priority).FirstOrDefault() is { } c && c.Node.Position != default ? (c.Node.Position, c.Node.Rotation) : null;
        Build(); var eye = Eye();
        // Many games make their world only when their first component starts.
        if (!Plane.On && (World.Find<Light>() == null || !World.All<MeshView>().Any()))
        {
            World.Glance(20); Quiet(); eye = Eye();
            if (!explained && (explained = World.All<MeshView>().Any() || World.Find<Light>() != null)) Skin.Say("The game builds its world when it starts. This is how it looks then", "braces", Skin.Accent, 5);
        }
        // Others only place their camera then. The first time, look through it to begin where the player does.
        else if (!Plane.On && !State.Views.ContainsKey("code")) { World.Glance(20); Quiet(); eye = Eye() ?? eye; Build(); }
        Recall("code", eye);
    }
    /// <summary>What a game leaves behind besides its world: music, talk, an open menu, lines.</summary>
    static void Quiet() { Net.Reset(); Audio.Fresh(); Dialogue.Fresh(); Sketch.Fresh(); Seats.Fresh(); Ui.Close(); Ui.Theme = new(); Input.Reset(script: false); App.MouseLook = false; World.ResetClock(); Rng.Game = new(1); }
    static void OpenNow(string path)
    {
        Remember(); if (!World.Load(path)) return;
        code = false; Selected.Clear(); Asset = null; History.Clear(); State.Scene = path; World.StartPending(); Recall(path, World.Find<Camera>()?.Node is { } n ? (n.Position, n.Rotation) : null); Keep();
    }
    static string ViewKey => code ? "code" : World.ScenePath ?? "";
    static void Remember() { if (ViewKey != "") State.Views[ViewKey] = [Stage.At.X, Stage.At.Y, Stage.At.Z, Stage.Yaw, Stage.Pitch, Stage.Away, Stage.Speed, Stage.Flat]; }
    /// <summary>Back to where this scene was last looked at, or to its camera or road.</summary>
    static void Recall(string key, (Vector3 at, Quaternion turn)? camera)
    {
        Stage.Flat = 0;
        if (State.Views.TryGetValue(key, out var v) && v.Length >= 7) (Stage.At, Stage.Yaw, Stage.Pitch, Stage.Away, Stage.Speed, Stage.Flat) = (new(v[0], v[1], v[2]), v[3], v[4], v[5], v[6], v.Length > 7 ? v[7] : 0);
        else if (camera is { } c) { var a = c.turn.ToAngles(); (Stage.At, Stage.Yaw, Stage.Pitch) = (c.at, a.Y, a.X); }
        // A race track has nothing in its middle, so look along the road where it comes nearest.
        else if (World.Find<Road>()?.Get<Spline>() is { Line.Count: > 4 } road && Enumerable.Range(0, road.Line.Count - 4).MinBy(i => road.Line[i].LengthSquared()) is var i && road.Line[i].Length() > 60)
        {
            var way = (road.Line[i + 4] - road.Line[i]).Flat().Unit(Vector3.UnitZ); (Stage.At, Stage.Yaw, Stage.Pitch) = (road.Line[i] - way * 12 + Vector3.UnitY * 6, MathF.Atan2(way.X, way.Z) / Maths.Degrees, 16);
        }
    }
    static void Keep() { Remember(); if (!App.Headless) Save.Write("editor", State); }
    /// <summary>Open a scene, and ask first when changes would be lost.</summary>
    public static void TryOpen(string path) => Leave(() => { StopNow(); OpenNow(path); });
    static void Leave(Action go)
    {
        if (!History.Dirty) { go(); return; }
        Skin.Ask("Save the changes first?", code ? "The game's code built this world. What you changed here is kept only in a scene file." : $"{(World.ScenePath != null ? Path.GetFileName(World.ScenePath) : "The new scene")} has changes that are not saved.", code ? "Save a scene" : "Save", () => SaveScene(go), other: ("Do not save", go));
    }
    public static void Closing() => Leave(() => { Keep(); App.Exit(); });
    public static void SaveScene() => SaveScene(null);
    static void SaveScene(Action? then)
    {
        if (World.Playing) { Skin.Say("Stop the game first. Changes during play are not kept", "triangle-alert", Skin.Warm); return; }
        if (code || World.ScenePath == null) { SaveAs(then); return; }
        Timeline.Rest(); Papers.SaveAll(); World.Save(World.ScenePath); World.ForgetPrefab(World.ScenePath); History.Saved(); Keep(); Skin.Say("Saved " + World.ScenePath); then?.Invoke();
    }
    static void SaveAs() => SaveAs(null);
    static void SaveAs(Action? then) => Skin.AskText("Save the scene as", World.ScenePath != null ? Path.ChangeExtension(World.ScenePath, null) : "main", "Save", name =>
    {
        if (name == "") return; var path = Path.ChangeExtension(name, ".scene"); bool was = code;
        Timeline.Rest(); Papers.SaveAll(); World.Save(path); code = false; State.Scene = path; History.Saved(); Files.Refresh(); Keep(); Skin.Say("Saved " + path);
        if (was) Log.Info($"Saved {path}. The game still builds its world in code. Put World.Load(\"{path}\") at its start to use the scene.");
        then?.Invoke();
    });
    static void NewScene() => Leave(() =>
    {
        StopNow(); code = false; World.Clear(); World.ScenePath = null; Selected.Clear(); History.Clear(); World.Weather = Weather.Clear; World.Picture = Picture.For(Quality.High);
        World.Sun(140, 42); var ground = World.Show(Mesh.Box(60, .2f, 60), Surfaces.Grid(), new(0, -.1f, 0), null, BodyKind.Static); ground.Name = "Floor"; var eye = World.Camera(new(0, 3, -9), new(0, 1, 0)); World.StartPending(); Recall("", (eye.Node.Position, eye.Node.Rotation));
    });
    public static void MakePrefab(Node n) => Skin.AskText("Save as a reusable scene", n.Name, "Save", name =>
    {
        if (name == "") return; var path = Path.ChangeExtension(name, ".scene"); if (path == World.ScenePath) { Skin.Say("This scene has that name already", "triangle-alert", Skin.Warm); return; }
        World.MakePrefab(n, path); int id = n.Id; History.Add("make a reusable scene", () => World.ById(id)!.Prefab = null, () => World.ById(id)!.Prefab = path); Files.Refresh(); Skin.Say($"{path} can now be placed anywhere", "package", Skin.Blue);
    });

    /// <summary>What was changed in a copy becomes part of its scene, and of all copies.</summary>
    public static void IntoFile(Node n) { int id = n.Id; var file = n.Prefab!; History.Everything($"change {file}", file, () => World.IntoFile(n)); if (World.ById(id) is { } again) Select(again); Skin.Say($"All copies of {file} are like this one", "package-check", Skin.Blue); }
    public static void LikeFile(Node n) { int id = n.Id; History.Rework($"make {n.Name} like {n.Prefab}", n, () => World.Renew(n)); if (World.ById(id) is { } again) Select(again); }
    /// <summary>Scenes that another program wrote, such as an agent or git. They show at once, unless something here is not saved.</summary>
    static void Outside()
    {
        if (World.Playing || App.Clock - Files.Written < .25) return;
        while (Files.Scenes.TryDequeue(out var path))
            try
            {
                if (path != World.ScenePath || code) { int[] ids = [.. Selected.Select(n => n.Id)]; if (World.Follow(path)) { Select([.. ids.Select(World.ById).OfType<Node>()]); Skin.Say($"{path} was changed, and its copies here", "refresh-cw", Skin.Blue); } continue; }
                if (File.ReadAllText(Assets.Full(path)) == World.Capture()) continue;
                if (History.Dirty) { Skin.Say($"Another program changed {path}. Saving here replaces that", "triangle-alert", Skin.Warm, 8); continue; }
                State.Chosen = [.. Selected.Select(Where)]; OpenNow(path); Choose(); Skin.Say($"{path} was changed", "refresh-cw", Skin.Blue);
            }
            catch (IOException) { Files.Scenes.Enqueue(path); return; } // still being written
    }

    // ---- play
    static World.Snapshot? kept; static int[] chosen = [];
    public static void Play(bool fromStart = false)
    {
        if (World.Playing) return;
        Timeline.Rest(); Remember(); chosen = [.. Selected.Select(n => n.Id)]; Selected.Clear(); Brush.Active = Painter.Active = false; var path = World.ScenePath;
        kept = code && !History.Dirty ? null : World.Keep(); Net.Reset(); World.Clear();
        if (kept != null && code) Skin.Say("The code builds its world again, without the changes made here. Save a scene to play with them", "braces", Skin.Accent, 6);
        World.ResetClock(); Rng.Game = new(1); App.Failures = 0; App.Paused = false; ejected = false;
        World.Playing = true; World.Edited = !code && kept != null && path != null ? (path, kept) : null; World.EditedUsed = false;
        try
        {
            App.StartGame();
            // A game that starts somewhere else would hide what is being worked on.
            if (!code && kept != null && !World.EditedUsed && !fromStart) { World.Clear(); World.Return(kept, true); World.ScenePath = path; }
        }
        catch (Exception e) { Log.Error(e); }
        World.Edited = null; GameFocused = true;
    }
    public static void Stop() => Later(StopNow);
    static void StopNow()
    {
        if (!World.Playing) return;
        World.Playing = false; Quiet(); GameFocused = false; App.Paused = false; var path = code ? null : State.Scene;
        if (kept == null) FromCode();
        else { World.Clear(); World.ResetClock(); World.Return(kept, true); World.ScenePath = path; World.StartPending(); }
        kept = null; Selected.AddRange(chosen.Select(World.ById).OfType<Node>()); Recall(ViewKey, null); App.Capture();
    }

    // ---- edits that several places offer
    static World.Snapshot? clipboard;
    public static bool CanPaste => clipboard != null;
    static List<Node> Tops => [.. Selected.Where(n => { for (var p = n.Parent; p != null; p = p.Parent) if (Selected.Contains(p)) return false; return true; })];
    public static void Copy() { if (Selected.Count > 0) { clipboard = World.Keep(Tops); Skin.Say(Selected.Count == 1 ? "Copied " + Selected[0].Name : $"Copied {Selected.Count} nodes", "copy", Skin.Dim, 1.4f); } }
    public static void Cut() { Copy(); History.Delete(Tops); }
    public static void Paste() { if (clipboard != null) Place(clipboard, "paste", Selected.Count == 1 ? Selected[0].Parent : null); }
    public static void Duplicate() { if (Selected.Count > 0) Place(World.Keep(Tops), "duplicate", Tops[0].Parent, Tops[^1].Order + 1); }
    static void Place(World.Snapshot s, string what, Node? parent, int order = -1)
    {
        var made = World.Return(s, false, fresh: true);
        foreach (var n in made) { if (parent != null) n.SetParent(parent, false); n.Name = FreeName(n.Name, n); if (order >= 0) n.Order = order++; }
        if (made.Count > 0) History.Made(made.Count == 1 ? $"{what} {made[0].Name}" : $"{what} {made.Count} nodes", made);
    }
    public static void Group()
    {
        var tops = Tops; if (tops.Count == 0) return; var center = tops.Aggregate(Vector3.Zero, (a, n) => a + n.Position) / tops.Count;
        var g = World.Spawn(FreeName("Group"), center); if (tops[0].Parent is { } p) g.SetParent(p); History.Made("group", [g]); History.Hang(tops, g, -1); History.Join("group", 2); Select(g); Tree.Reveal(tops[0]);
    }
    public static unsafe void DropDown()
    {
        var tops = Tops; var before = tops.Select(History.Place.Of).ToArray();
        foreach (var n in tops)
        {
            var b = Stage.Extent(n) ?? new(n.Position, n.Position); n.Active = false; World.Sync(); Vector3 p, m; float t; bool hit = Native.ara_pick(b.Center with { Y = b.Max.Y + .01f }, -Vector3.UnitY, 5000, &p, &m, &t) != 0; n.Active = true;
            if (hit) n.Position += Vector3.UnitY * (p.Y - b.Min.Y); else if (b.Min.Y > 0) n.Position -= Vector3.UnitY * b.Min.Y;
        }
        History.Moved("drop to the ground", before);
    }
    /// <summary>Let the selection fall and come to rest on whatever is below, as it would in the game.</summary>
    public static void Settle() { var tops = Tops; if (tops.Count == 0 || World.Playing) return; var before = tops.Select(History.Place.Of).ToArray(); Body.Settle(tops, Stage.Extent); History.Moved("let it fall", before); }

    // ---- code of the game
    static FileSystemWatcher? sources; static volatile bool changed; static Task<(bool ok, string output)>? building;
    static void Watch()
    {
        sources = new(App.Root, "*.cs") { IncludeSubdirectories = true, EnableRaisingEvents = !App.Headless };
        void Mark(object _, FileSystemEventArgs e) { if (!e.FullPath.Contains($"{Path.DirectorySeparatorChar}.ara{Path.DirectorySeparatorChar}")) changed = true; }
        sources.Changed += Mark; sources.Created += Mark; sources.Renamed += Mark;
    }
    /// <summary>Compile the game's code in the background, then continue in a new process with the same scene.</summary>
    static void Rebuild() { if (code) Leave(Compile); else Compile(); }
    static void Compile()
    {
        if (building != null) return; changed = false; var project = Directory.GetFiles(App.Root, "*.csproj").FirstOrDefault(); if (project == null) return;
        // Never write over the files this process runs from.
        var here = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory); var to = Path.Combine(App.Root, ".ara", Path.GetFileName(here) == "bin" ? "live" : "bin");
        building = Task.Run(() =>
        {
            var start = new ProcessStartInfo("dotnet", ["build", project, "-v", "q", "-nologo", "-clp:NoSummary", $"-p:AraOutput={to}/"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = App.Root };
            try { using var p = Process.Start(start)!; var text = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd(); p.WaitForExit(); return (p.ExitCode == 0, text); } catch (System.ComponentModel.Win32Exception) { return (false, "error: the .NET SDK is not installed or not on the PATH"); }
        });
        next = Path.Combine(to, Path.GetFileName(Environment.ProcessPath!));
    }
    static string next = "";
    static void Built()
    {
        if (building is not { IsCompleted: true } b) return; building = null;
        if (!b.Result.ok)
        {
            foreach (var line in b.Result.output.Split('\n').Where(l => l.Contains("error")).Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @" \[[^\]]*\]$", "")).Distinct().Take(30)) Log.Error(line.Replace(App.Root + Path.DirectorySeparatorChar, ""));
            below = 2; State.BottomOpen = true; Skin.Say("The code does not compile. See the console", "circle-x", Skin.Red, 5); return;
        }
        StopNow(); State.Chosen = [.. Selected.Select(Where)]; Keep(); List<string> args = ["--edit"];
        if (!code) { var temporary = Path.Combine(App.Root, ".ara", "resume.scene"); if (History.Dirty) { World.Resume(temporary); args.AddRange(["--resume", World.ScenePath ?? ""]); } else if (World.ScenePath != null) args.AddRange(["--scene", World.ScenePath]); }
        Process.Start(new ProcessStartInfo(next, args) { WorkingDirectory = Environment.CurrentDirectory })?.Dispose(); App.Exit();
    }
    /// <summary>Go on with unsaved changes after the code was compiled again.</summary>
    public static void Resume(string scene)
    {
        Open(scene == "" ? null : scene); var file = Path.Combine(App.Root, ".ara", "resume.scene"); if (!File.Exists(file)) return;
        var chosen = Selected.Select(Where).ToArray(); World.Clear(); World.Restore(File.ReadAllText(file), true, "resume"); World.StartPending(); code = false; if (scene == "") World.ScenePath = null; History.Add("changes before the rebuild", () => { }, () => { }); State.Chosen = chosen; Choose();
    }
    public static void NewScript(string name)
    {
        name = string.Concat(name.Where(c => char.IsLetterOrDigit(c) || c == '_')); if (name == "" || char.IsDigit(name[0])) { Skin.Say("A name starts with a letter", "triangle-alert", Skin.Warm); return; }
        var path = Path.Combine(App.Root, name + ".cs"); if (File.Exists(path)) { Skin.Say("That name is taken", "triangle-alert", Skin.Warm); return; }
        File.WriteAllText(path, $"/// <summary>Turns its node around.</summary>\npublic sealed class {name} : Component\n{{\n    /// <summary>Degrees per second.</summary>\n    public float Speed {{ get; set; }} = 90;\n\n    public override void Tick() => Node.LocalRotation *= Maths.Yaw(Speed * Time.Delta);\n}}\n");
        changed = true; Files.Outside(path); Skin.Say($"Made {name}.cs. Press Ctrl R to use it", "file-code");
    }
    public static void OpenCode(Type type) { var file = Directory.EnumerateFiles(App.Root, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(".ara")).FirstOrDefault(f => File.ReadAllText(f).Contains("class " + type.Name)); if (file != null) Files.Outside(file); }

    // ---- commands
    static IEnumerable<Finder.Entry> Commands()
    {
        Finder.Entry C(string name, string icon, string keys, Action act) => new(name, icon, act, "", keys);
        yield return C(World.Playing ? "Stop the game" : "Play", World.Playing ? "square" : "play", "F5", () => { if (World.Playing) StopNow(); else Play(); });
        yield return C("Play from the game's start", "play", "Shift F5", () => Play(true));
        yield return C("Save the scene", "save", "Ctrl S", SaveScene); yield return C("Save the scene as…", "save", "Ctrl Shift S", SaveAs); yield return C("New scene", "file-plus", "Ctrl N", NewScene);
        yield return C("Take a picture apart, pass by pass", "layers", "", () => { State.BottomOpen = true; below = 7; Tall(); Frames.Take(); });
        yield return C("Look for mistakes in the scene", "scan-search", "", () => { State.BottomOpen = true; below = 6; Tall(); Mistakes.Look(); }); yield return C("Compile the code again", "hammer", "Ctrl R", Rebuild); yield return C("Undo", "undo-2", "Ctrl Z", History.Undo); yield return C("Redo", "redo-2", "Ctrl Y", History.Redo);
        foreach (var f in Files.All(Kind.Scene)) yield return new("Open " + Path.GetFileNameWithoutExtension(f), "clapperboard", () => TryOpen(f), f);
        foreach (var t in Tree.Things("Add ")) yield return t;
        yield return C("Add component to the selection", "puzzle", "", () => { if (Selected.Count > 0) Later(() => Inspector.Parts(Selected)); });
        yield return C("Duplicate", "copy-plus", "Ctrl D", Duplicate); yield return C("Delete", "trash-2", "Del", () => History.Delete(Tops)); yield return C("Group", "folder", "Ctrl G", Group); yield return C("Drop to the ground", "arrow-down-to-line", "End", DropDown); yield return C("Let it fall and settle", "package-open", "Shift End", Settle);
        yield return C("Show the selection", "focus", "F", () => Stage.Frame(Selected)); yield return C("Move the game camera here", "camera", "Ctrl Shift F", Stage.CameraHere); yield return C("Only the view", "maximize", "F11", () => wide = !wide);
        yield return C("Grid", "grid-3x3", "", () => State.Grid = !State.Grid); yield return C("Work light", "flashlight", "L", () => State.WorkLight = !State.WorkLight); yield return C("Collision shapes", "shapes", "", () => State.Colliders = !State.Colliders); yield return C("Triangles", "triangle", "", () => { State.Wires = !State.Wires; Native.ara_wireframe(State.Wires ? 1 : 0); });
        yield return C("View in perspective", "video", "Num 5", () => Stage.Flat = 0); yield return C("View from above", "video", "Num 7", () => Stage.Face(Vector3.UnitY)); yield return C("View from the front", "video", "Num 1", () => Stage.Face(-Vector3.UnitZ)); yield return C("View from the right", "video", "Num 3", () => Stage.Face(Vector3.UnitX));
        yield return C("Weather settings", "cloud-sun", "", () => { Select(); Panel = 1; }); yield return C("Picture settings", "aperture", "", () => { Select(); Panel = 2; });
        foreach (var z in new[] { 0f, 1, 1.25f, 1.5f, 2 }) yield return new(z == 0 ? "Interface size automatic" : $"Interface size {z * 100:0} %", "scaling", () => State.Zoom = z);
        yield return C("New script", "file-code", "", () => Skin.AskText("Name of the component", "Spinner", "Create", NewScript)); yield return C("Open the game's folder", "folder", "", () => Files.Outside(App.Root));
        foreach (var e in Inspector.Settings()) yield return e;
        foreach (var n in World.Everything().Where(n => !n.Helper).Take(3000)) yield return new(n.Name, Tree.IconOf(n), () => { Select(n); Stage.Frame([n]); }, "in the scene");
    }
    static void Keys()
    {
        if (Input.Pressed(Key.F5)) { if (World.Playing) StopNow(); else Play(Input.Down(Key.LeftShift)); return; }
        if (World.Playing && Input.Pressed(Key.F8)) { ejected = !ejected; if (ejected) { GameFocused = false; (Stage.At, var turn) = Camera.Eye; var a = turn.ToAngles(); (Stage.Yaw, Stage.Pitch) = (a.Y, a.X); } }
        if (World.Playing && Input.Pressed(Key.F6)) App.Paused = !App.Paused; if (App.Paused && Input.Pressed(Key.F7)) App.OneTick = true; if (Input.Pressed(Key.F11)) wide = !wide;
        if (GameFocused) { if (Input.Pressed(Key.Escape)) { GameFocused = false; App.Capture(); } return; }
        if (Ui.Editing || Finder.IsOpen || Skin.Asking || Flying) return;
        bool ctrl = Input.Down(Key.LeftCtrl) || Input.Down(Key.RightCtrl) || Input.Down(Key.LeftSuper), shift = Input.Down(Key.LeftShift) || Input.Down(Key.RightShift);
        bool P(Key k) => Input.Pressed(k); if (Timeline.Keys() || Graph.Keys()) return;
        if (P(Key.Num7)) Stage.Face(ctrl ? -Vector3.UnitY : Vector3.UnitY); if (P(Key.Num1)) Stage.Face(ctrl ? Vector3.UnitZ : -Vector3.UnitZ); if (P(Key.Num3)) Stage.Face(ctrl ? -Vector3.UnitX : Vector3.UnitX); if (P(Key.Num5)) Stage.Flat = 0;
        if (ctrl)
        {
            if (P(Key.K) || P(Key.P)) Finder.Open("Run a command, open a scene, find a node", Commands());
            else if (P(Key.S)) { if (shift) SaveAs(); else SaveScene(); } else if (P(Key.Z)) { if (shift) History.Redo(); else History.Undo(); Forget(); } else if (P(Key.Y)) { History.Redo(); Forget(); }
            else if (P(Key.D)) Duplicate(); else if (P(Key.C)) Copy(); else if (P(Key.X)) Cut(); else if (P(Key.V)) Paste(); else if (P(Key.G)) Group(); else if (P(Key.N)) NewScene(); else if (P(Key.R)) Rebuild();
            else if (P(Key.A)) Select([.. World.roots.Where(n => !n.Helper)]); else if (P(Key.F) && shift) Stage.CameraHere();
            return;
        }
        if (shift && P(Key.A)) { Tree.AddMenu(); return; }
        if (Painter.Active && !P(Key.Escape)) { Painter.Keys(); return; }
        if (P(Key.B) && Painter.Map != null) { Painter.Active = true; return; }
        if (P(Key.Q)) Set(Tool.Select); if (P(Key.W)) Set(Tool.Move); if (P(Key.E)) Set(Tool.Turn); if (P(Key.R)) Set(Tool.Scale); if (P(Key.T) && Gizmo.Line != null) Set(Tool.Points);
        if (P(Key.B) && HasGround) Brush.Active = !Brush.Active; if (P(Key.X)) State.Local = !State.Local; if (P(Key.L)) State.WorkLight = !State.WorkLight; if (P(Key.G)) State.Snap = !State.Snap;
        if (P(Key.F)) Stage.Frame(Selected); if (P(Key.End)) { if (shift) Settle(); else DropDown(); } if (P(Key.F2) && Selected.Count == 1) Tree.Rename(Selected[0]);
        if ((P(Key.Delete) || P(Key.Backspace)) && !Gizmo.HasPoint) History.Delete(Tops); if (P(Key.Escape)) { if (Painter.Active) Painter.Active = false; else if (Brush.Active) Brush.Active = false; else if (!Ui.AnyOpen) Select(); }
    }
    static void Set(Tool t) { Tool = t; Brush.Active = Painter.Active = false; }

    // ---- each frame
    /// <summary>Before the world is drawn: placing the view and its camera.</summary>
    public static void Update() { Built(); Outside(); Timeline.Update(); Graph.Update(); Stage.Update(); Highlight(); }
    static ulong[] lit = [];
    static unsafe void Highlight()
    {
        var now = new List<ulong>();
        if (OwnCamera) foreach (var n in Selected.Where(n => n.Get<Terrain>() == null)) { foreach (var v in n.Below<MeshView>()) now.AddRange(v.Shown); foreach (var v in n.Below<ModelView>()) now.AddRange(v.Shown); if (now.Count > 4000) break; }
        if (lit.AsSpan().SequenceEqual(now.ToArray())) return;
        lit = [.. now]; fixed (ulong* p = lit) Native.ara_highlight(p, lit.Length);
    }
    static Rect stage, left, right, bottom, top, status;
    static void Layout()
    {
        float w = App.Width / Zoom, h = App.Height / Zoom; var all = new Rect(0, 0, w, h);
        if (wide) { top = left = right = bottom = status = default; stage = all; Stage.View = stage; return; }
        const float g = Skin.Gap; top = all.CutTop(44); status = all.CutBottom(24); all = all.Shrink(g, 0);
        State.Left = Math.Clamp(State.Left, 170, w * .35f); State.Right = Math.Clamp(State.Right, 250, w * .4f); State.Bottom = Math.Clamp(State.Bottom, 110, h * .6f);
        left = all.CutLeft(State.Left, g); right = all.CutRight(State.Right, g); bottom = all.CutBottom(State.BottomOpen ? State.Bottom : 36, g); stage = all; Stage.View = stage;
    }
    /// <summary>The whole interface.</summary>
    public static void Frame()
    {
        Selected.RemoveAll(n => !n.Alive); if (World.Playing) Forget();
        Meter.Sample(); Frames.Update(); Ui.Use(Vector2.Zero, new(App.Width, App.Height), Zoom); var game = Ui.Theme; Ui.Theme = Skin.Theme;
        if (Input.Released(Key.Mouse1)) History.EndGesture();
        Keys(); Layout();
        // The game's own interface already drew inside the view. Cover everything around it.
        Stage.Draw(stage);
        if (!wide)
        {
            const float g = Skin.Gap; float w = Ui.Width, h = Ui.Height;
            Ui.Box(new Rect(0, 0, w, stage.Y), Skin.Ground); Ui.Box(new Rect(0, stage.Bottom, w, h - stage.Bottom), Skin.Ground); Ui.Box(new Rect(0, stage.Y, stage.X, stage.H), Skin.Ground); Ui.Box(new Rect(stage.Right, stage.Y, w - stage.Right, stage.H), Skin.Ground);
            Ui.Outline(stage.Shrink(-g), Skin.Ground, g, Skin.Round + g); Ui.Outline(stage, Color.White.Fade(.06f), 1, Skin.Round); // round corners for the picture
            foreach (var r in new[] { left, right, bottom }) Skin.Card(r);
            Top(top); Left(left); Right(right); Below(bottom); Status(status);
            State.Left = Skin.Splitter("left edge", new(left.Right, left.Y, g, left.H), State.Left, 170, 700, true, 1); State.Right = Skin.Splitter("right edge", new(right.X - g, right.Y, g, right.H), State.Right, 250, 800, true, -1);
            if (State.BottomOpen) State.Bottom = Skin.Splitter("bottom edge", new(bottom.X, bottom.Y - g, bottom.W, g), State.Bottom, 110, 900, false, -1);
        }
        Carrying(); Skin.DrawToasts(stage); Finder.Draw(); Skin.DrawMenu(); Skin.DrawAsk(); Skin.DrawTip();
        Ui.Theme = game;
        Library.Run(); var run = later.ToArray(); later.Clear(); foreach (var act in run) try { act(); } catch (Exception e) { Log.Error(e); }
        if (Input.Released(Key.Mouse1)) Carried = null;
    }
    static void Carrying()
    {
        if (Dropped_() is { Length: > 0 } files) Files.Import(files.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        if (Carried is not { } c) return;
        float w = Ui.Measure(c.Label, 13) + 40; var r = new Rect(Ui.Mouse.X + 12, Ui.Mouse.Y + 10, w, 28); Ui.Layer = 3; Ui.Shadow(r.Shift(0, 4), Color.Black.Fade(.5f), 16, 6); Ui.Box(r, "#2a2e33f2", 6); Ui.Icon(c.Icon, new(r.X + 8, r.Y, 16, r.H), 14, Skin.Accent); Ui.Text(c.Label, new Rect(r.X + 31, r.Y, w, r.H), 13, Skin.Text); Ui.Layer = 0;
        if (Input.Pressed(Key.Escape)) Carried = null;
    }
    static unsafe string Dropped_() => System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)Native.ara_dropped()) ?? "";

    static void Top(Rect r)
    {
        var a = r.Shrink(10, 7); Ui.Image(a.CutLeft(24, 6).Middle(22, 22), Mark); var menu = a.CutLeft(28, 8);
        if (Skin.Tool(menu.Middle(28, 28), "menu", "Menu")) Skin.Menu([
            new("New scene", "file-plus", "Ctrl N", NewScene), new("Save", "save", "Ctrl S", SaveScene), new("Save as…", "save", "Ctrl Shift S", SaveAs), Skin.Item.Break,
            new("Undo" + (History.Next is { } u ? " " + u : ""), "undo-2", "Ctrl Z", History.Undo, History.Next != null), new("Redo" + (History.Again is { } d ? " " + d : ""), "redo-2", "Ctrl Y", History.Redo, History.Again != null), Skin.Item.Break,
            new("Compile the code", "hammer", "Ctrl R", Rebuild), new("Open the game's folder", "folder", "", () => Files.Outside(App.Root)), Skin.Item.Break,
            new("Only the view", "maximize", "F11", () => wide = !wide), new("Close", "x", "", Closing)], new(menu.X, menu.Bottom + 6));
        Ui.Text(App.Title, a.X, a.Y + 6, 13.5f, Skin.Text, font: Font.Strong); a.CutLeft(Ui.Measure(App.Title, 13.5f, Font.Strong) + 10); Ui.Icon("chevron-right", a.CutLeft(12, 4), 12, Skin.Faint);
        var name = code ? "built by code" : World.ScenePath != null ? Path.GetFileNameWithoutExtension(World.ScenePath) : "new scene"; float w = Ui.Measure(name, 13) + 46;
        var scene = a.CutLeft(w, 6); if (Skin.Flat(scene, name + (History.Dirty && !code ? "  •" : ""), code ? "braces" : "clapperboard", code ? "The game's code made this world. Changes here last until you play. Save it as a scene to keep them" : "Open another scene", filled: false))
            Finder.Open("Open a scene", Files.All(Kind.Scene).Select(f => new Finder.Entry(Path.GetFileNameWithoutExtension(f), "clapperboard", () => TryOpen(f), f)).Append(new("What the code builds", "braces", () => Leave(() => { StopNow(); FromCode(); }))).Append(new("New scene", "file-plus", NewScene)), scene);
        if (Skin.Tool(a.CutLeft(28, 2), "undo-2", History.Next is { } n ? "Undo " + n : "Nothing to undo", false, "Ctrl Z", History.Next != null)) History.Undo(); if (Skin.Tool(a.CutLeft(28), "redo-2", History.Again is { } m ? "Redo " + m : "Nothing to redo", false, "Ctrl Y", History.Again != null)) History.Redo();

        // play controls stay in the middle of the view, the same ones always at the same place
        bool on = World.Playing; var c = new Rect(stage.Center.X - 104, a.Y, 208, a.H); Ui.Box(c, Skin.Raised, 9); c = c.Shrink(3);
        var id = Ui.Id("play"); var first = c.CutLeft(88, 3); var p = Ui.Press(id, first, false); var ink = on ? Skin.Red : Skin.Green; Ui.Box(first, ink.Fade(.14f + .14f * p.Warm), 7); Ui.Icon(on ? "square" : "play", new(first.X + 12, first.Y, 16, first.H), 14, ink); Ui.Text(on ? "Stop" : "Play", new Rect(first.X + 35, first.Y, 50, first.H), 13, Color.Mix(ink, Color.White, .45f), font: Font.Strong);
        Skin.Tip(id, p, first, on ? "Stop and go back to editing" : "Run the game from this scene", "F5"); if (p.Clicked) { if (on) Stop(); else Later(() => Play()); }
        if (Skin.Tool(c.CutLeft(36, 1), on && App.Paused ? "play" : "pause", App.Paused ? "Go on" : "Pause", on && App.Paused, "F6", on)) App.Paused = !App.Paused; if (Skin.Tool(c.CutLeft(36, 1), "step-forward", "One step", false, "F7", on && App.Paused)) App.OneTick = true;
        if (Skin.Tool(c.CutLeft(36), "plane", ejected ? "Back to the game's camera" : "Fly around while it runs", on && ejected, "F8", on)) { ejected = !ejected; if (ejected) { GameFocused = false; (Stage.At, var turn) = Camera.Eye; var e = turn.ToAngles(); (Stage.Yaw, Stage.Pitch) = (e.Y, e.X); } }
        var find = a.CutRight(MathF.Min(260, a.W * .4f), 8); var fid = Ui.Id("find box"); var f = Ui.Press(fid, find, false); Ui.Box(find, Skin.Panel, 8); Ui.Outline(find, Color.White.Fade(.06f + f.Warm * .1f), 1, 8); Ui.Icon("search", new(find.X + 7, find.Y, 16, find.H), 13, Skin.Faint); Ui.Text("Search or run", new Rect(find.X + 29, find.Y, 120, find.H), 13, Skin.Faint); Skin.Keys(find.Right - 9, find, "Ctrl K"); if (f.Clicked) Finder.Open("Run a command, open a scene, find a node", Commands());
        if (Skin.Tool(a.CutRight(28, 6), "save", "Save the scene", false, "Ctrl S", History.Dirty || code)) SaveScene();
        if (building != null) { var b = a.CutRight(118, 6); float t = (float)(App.Clock % 1.2 / 1.2); Ui.Text("Compiling…", new Rect(b.X + 24, b.Y, b.W, b.H), 13, Skin.Dim); Ui.Arc(new(b.X + 11, b.Center.Y), 7, 2, t * 360, 260, Skin.Accent, Skin.Accent.Fade(0)); }
        else if (changed) { var b = a.CutRight(118, 6); if (Skin.Flat(b, "Use new code", "hammer", "Compile the code and continue. Ctrl R", true)) Rebuild(); }
    }
    static readonly string[] sideNames = ["Inspector", "Weather", "Picture"], sideIcons = ["sliders-horizontal", "cloud-sun", "aperture"], lowNames = ["Assets", "Library", "Console", "Profiler", "Film", "Movements", "Check", "Frame"], lowIcons = ["folder", "library", "square-terminal", "activity", "film", "workflow", "scan-search", "layers"];
    static Texture Mark => field ??= Texture.Load(Path.Combine(App.EngineRoot, "assets", "icons", "engine.png"), compress: false)!;
    /// <summary>The top of a panel, for its name or its tabs.</summary>
    static Rect Strip(ref Rect r) => r.CutTop(36).Shrink(6, 0);
    static void Left(Rect r)
    {
        var strip = Strip(ref r); Ui.Icon("list-tree", new(strip.X + 7, strip.Y, 14, strip.H), 14, Skin.Dim); Ui.Text("Hierarchy", new Rect(strip.X + 28, strip.Y, 120, strip.H), 13, Skin.Text, font: Font.Medium);
        if (Skin.Tool(strip.CutRight(28).Middle(26, 26), "plus", "Add something to the scene", keys: "Shift A")) Tree.AddMenu(new(strip.Right, strip.Y, 26, strip.H)); using var _ = Ui.Clip(r.Shrink(0, 0) with { H = r.H - 4 }); Tree.Draw(r with { H = r.H - 4 });
    }
    static void Right(Rect r) { Skin.Tabs(Strip(ref r), sideNames, sideIcons, ref Panel); r.H -= 4; using var _ = Ui.Clip(r); if (Panel == 0) Inspector.Draw(r); else Inspector.Environment(r, Panel == 2); }
    static void Below(Rect r)
    {
        var strip = Strip(ref r); int was = below; var rest = Skin.Tabs(strip, lowNames, lowIcons, ref below, [0, 0, Messages.Errors, 0, 0, 0, Mistakes.Faults, 0]); if (was != below) { if (was == 7) Frames.Drop(); State.BottomOpen = true; Tall(); }
        if (Skin.Tool(rest.CutRight(28).Middle(26, 26), State.BottomOpen ? "chevron-down" : "chevron-up", State.BottomOpen ? "Fold away" : "Open")) State.BottomOpen = !State.BottomOpen; if (!State.BottomOpen) return;
        r.H -= 4; using var _ = Ui.Clip(r); if (below == 0) Files.Draw(r); else if (below == 1) Library.Draw(r); else if (below == 2) Messages.Draw(r); else if (below == 3) Meter.Draw(r); else if (below == 4) Timeline.Draw(r); else if (below == 5) Graph.Draw(r); else if (below == 6) Mistakes.Draw(r); else Frames.Draw(r);
    }
    static void Status(Rect r)
    {
        r = r.Shrink(14, 0); var s = App.Stats; var facts = $"{1 / MathF.Max(1e-4f, App.FrameTime):0} fps    {s.Gpu:0.0} ms    {s.Objects:N0} objects    {s.Memory >> 20:N0} MB"; Ui.Text(facts, r, 12, Skin.Dim, Align.Right);
        var help = World.Playing ? GameFocused ? "Esc gives the pointer back    F5 stops" : "Click the view to play    F8 flies around    F5 stops" : Painter.Active ? "Drag to paint    Shift erases    Ctrl picks    Right or middle mouse moves    Wheel zooms    Esc stops" : Plane.On ? "Right or middle mouse moves    Wheel zooms    F shows the selection    B paints tiles" : Brush.Active ? "Drag to work    Ctrl wheel changes the size    B ends" : Tool == Tool.Points && Gizmo.Line != null ? "Drag points    Shift moves up and down    Ctrl click adds    Del removes" : "Right mouse flies with WASD    Alt drag orbits    Middle mouse pans    F shows the selection";
        Ui.Text(help, new Rect(r.X, r.Y, r.W - 380, r.H), 12, Skin.Faint);
    }
}
