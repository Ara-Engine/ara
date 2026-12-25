using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
namespace Ara;

/// <summary>The clock. Delta is the length of the current tick or frame, whichever is running.</summary>
public static class Time
{
    public const float Step = 1 / 60f;
    public static float Delta { get; internal set; } = Step;
    /// <summary>Seconds of game time.</summary>
    public static double Now { get; internal set; }
    public static long Tick { get; internal set; }
    public static long Frame { get; internal set; }
    /// <summary>0 pauses the game, 0.2 is slow motion.</summary>
    public static float Scale { get; set; } = 1;
    /// <summary>How far the drawn moment lies between the last two ticks.</summary>
    public static float Blend { get; internal set; }
}

public static class Log
{
    public readonly record struct Line(string Level, string Text, DateTime At);
    internal static readonly List<Line> lines = [];
    static StreamWriter? file;
    internal static void Open(string path) { try { file = new(path, false) { AutoFlush = true }; } catch (IOException) { } }
    internal static void Clear() { lock (lines) lines.Clear(); }
    internal static void Add(string level, string text)
    {
        lock (lines)
        {
            lines.Add(new(level, text, DateTime.Now));
            if (lines.Count > 4000) lines.RemoveRange(0, 1000);
            file?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {level} {text}");
        }
        (level == "error" ? Console.Error : Console.Out).WriteLine(level switch { "info" or "answer" => text, "typed" => "> " + text, _ => $"{level}: {text}" });
    }
    public static void Info(object? text) => Add("info", text?.ToString() ?? "null");
    public static void Warn(object? text) => Add("warning", text?.ToString() ?? "null");
    public static void Error(object? text) => Add("error", text?.ToString() ?? "null");
}

/// <summary>Mark a static method as a check for "ara test". Drive the game with App.Simulate and assert with Check.</summary>
[AttributeUsage(AttributeTargets.Method)] public sealed class TestAttribute : Attribute;
public static class Check
{
    public sealed class Failed(string message) : Exception(message);
    public static void That(bool condition, string message) { if (!condition) throw new Failed(message); }
    public static void Near(float value, float expected, float tolerance, string what)
    {
        if (!(MathF.Abs(value - expected) <= tolerance)) throw new Failed($"{what} is {value:0.###}, expected {expected:0.###} ± {tolerance:0.###}");
    }
}

/// <summary>Starts a game: window, loop, shutdown, and the tools that capture and test it.</summary>
public static unsafe class App
{
    public static string Title { get; set; } = "Ara";
    /// <summary>Folder with Assets/ and Shaders/. The project itself while developing, the export folder in a shipped game.</summary>
    public static string Root { get; private set; } = "";
    public static string AssetRoot => Path.Combine(Root, "Assets");
    /// <summary>Writable folder for saves, logs and settings of this game. Captures and tests get an empty one of their own, so they start the same everywhere and never touch
    /// what a player saved. The option --saves gives them the real one.</summary>
    public static string DataRoot { get; private set; } = "";
    /// <summary>The same for everyone who starts the game here: what can always be made again.</summary>
    static string home = "";
    internal static string Home => home;
    public static string EngineRoot { get; private set; } = "";
    public static int Width { get; private set; } = 1280;
    public static int Height { get; private set; } = 720;
    /// <summary>True without a window: captures, films and tests.</summary>
    public static bool Headless { get; private set; }
    public static bool Editing { get; internal set; }
    public static int Failures { get; internal set; }
    /// <summary>Errors that stop the game's start, such as a broken shader.</summary>
    static Action? start;
    static bool stands, quit; internal static bool Ended => quit;
    static float accumulator;
    static Assembly game = typeof(App).Assembly;
    internal static Assembly Game => game;
    internal static readonly Options options = new();

    internal sealed class Options
    {
        public bool Frame; public int? Pass; public Vector2? Pixel; public bool Check, Flaws, Saves, Remote, Bare, Sketch; public string? Mod, Replay, Shot, Film, Hear, Scene, Model, Grow, Buffer, Resume, Cook, Language, Command; public float At = 1; public float Seconds = 10; public int Fps = 60;
        public int Width, Height; public bool Test, Edit, Fullscreen, Validate, NoAudio, Stats, NoVsync, Rays; public Quality? Quality; public string? Filter, Input;
        public readonly List<float> Shots = [];
        /// <summary>Look from here instead of through the game's camera: x, y, z, pitch, yaw and perhaps the field of view.</summary>
        public string? Eye, Look; public bool Sheet, Every, Noise; public int Truth, Seed, Settle;
        public readonly List<string> Overrides = [], Do = [];
    }

    [ThreadStatic] static bool mainThread;
    internal static bool OnMainThread => mainThread;

    /// <summary>For a program that is only interface, such as a tool or a launcher. Call it before Run with the size of the window. No world is drawn, one unit of Ui is one pixel
    /// on a screen at 100 percent, and while nobody does anything it draws nothing and costs nothing. Call Wake while something moves by itself.</summary>
    public static void Tool(int width, int height) => tool = (width, height);
    internal static (int width, int height)? tool;
    /// <summary>In a Tool: go on drawing for a while.</summary>
    public static void Wake(float seconds = .5f) => awake = Math.Max(awake, watch.Elapsed.TotalSeconds + seconds);
    static double awake = 2; static readonly Stopwatch watch = Stopwatch.StartNew();

    /// <summary>Run a game. Returns the exit code, so end Main with "return App.Run(...)".</summary>
    public static int Run(string[] args, string title, Action start)
    {
        mainThread = true; SynchronizationContext.SetSynchronizationContext(new Main());
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        game = Assembly.GetCallingAssembly();
        Title = title;
        App.start = start;
        if (!Parse(args)) return 2;
        Locate();
        if (options.Rays) { using var me = Process.GetCurrentProcess(); me.PriorityClass = ProcessPriorityClass.BelowNormal; Shaders.Prepare(EngineRoot, Root, Shaders.Work.Now); return 0; }
        if (tool == null && !options.Edit) Mods.Open(!Headless || options.Saves, options.Mod, Ara.Save.Read<Settings>("options").ModsOff);
        try
        {
            if (options.Replay != null && !Recording.Open(options.Replay, options)) return 2;
            if (!Open()) return 1;
            if (options.Test) return RunTests();
            if (options.Cook != null) { Scan.Ready(); return Shaders.Cook(options.Cook); }
            Begin();
            int result = options.Remote ? Remote.Run() : Headless ? Offline() : Live();
            Overrides.Close(); if (Failures > 0 && Headless && !Shipped) Log.Error($"This is the game with {(Failures == 1 ? "an error" : $"{Failures} errors")} in it, see above"); return Failures > 0 && Headless ? 1 : result;
        }
        catch (Unknown e) { Log.Error(e.Message); return 2; }
        catch (Exception e) { Log.Error(e); Tell($"{Title} has to close", $"{e.GetType().Name}: {e.Message}"); return 1; }
        finally { if (stands) { Recording.End(); Net.Leave(); World.Clear(); Native.ara_shutdown(); } if (DataRoot != home) try { Directory.Delete(DataRoot, true); } catch (IOException) { } }
    }
    /// <summary>Somebody asked for something by a name that nothing has.</summary>
    internal sealed class Unknown(string text) : ArgumentException(text);
    /// <summary>End the program after this frame. In the editor it only ends play.</summary>
    public static void Quit() { if (Editing && World.Playing) Editor.Studio.Stop(); else quit = true; }
    internal static void Exit() => quit = true;
    /// <summary>Which random numbers light uses, see --seed.</summary>
    internal static int Seed => options.Seed;
    internal static bool Ending => quit;
    /// <summary>Begin again after this frame: everything is removed and the start of the program runs once more. Values in your own static fields stay.</summary>
    public static void Restart() => again = true;
    static bool again;
    static void Rerun()
    {
        again = false; Ui.Close(); Net.Reset(); World.Fresh(); Audio.Fresh(); Rng.Game = new(1); Dialogue.Fresh(); Terminal.Fresh(); Sketch.Fresh(); Nav.Clear();
        if (options.Scene != null) World.Load(options.Scene); else start!();
        World.StartPending(); World.ApplyTouched(); Command(); accumulator = 0;
    }
    /// <summary>What the command line wants typed into the console once the game stands.</summary>
    static void Command() { if (options.Command != null && Terminal.Allowed) Terminal.Run(options.Command); }
    /// <summary>The editor holds the game still, or moves it on by one tick.</summary>
    internal static bool Paused; internal static bool OneTick;
    /// <summary>Seconds since the start, also while no game time passes.</summary>
    internal static double Clock { get; private set; }
    internal static bool KeepsLight => options.Buffer == "hdr";
    /// <summary>What captures and scripted input go by: game time, which runs on while the game is paused.</summary>
    internal static double Script => Editing ? Clock : Time.Now + held; static double held;
    static bool Moving => World.Playing && !Paused;
    /// <summary>What the renderer can show of all surfaces instead of the picture, by its number.</summary>
    internal static readonly string[] Alone = ["picture", "colours", "normals", "roughness", "metal", "light"];

    /// <summary>What the command line takes besides words for the game. Those have no dashes in front, or come after a lone "--".</summary>
    const string Known = "--shot --film --hear --frame --pass --pixel --check --test --at --sheet --eye --look --buffer --seconds --fps --size --input --scene --do --command --model --set --quality --language --stats --truth --noise --seed --settle --sketch --flaws --bare --saves --mod --edit --resume --replay --fullscreen --no-vsync --no-audio --validate --cook --remote";
    static bool Parse(string[] args)
    {
        if (Array.IndexOf(args, "--") is >= 0 and var end) { Arguments.AddRange(args[(end + 1)..]); args = args[..end]; }
        args = [.. args.SelectMany(a => a.StartsWith("--") && a.IndexOf('=') is > 0 and var i ? (string[])[a[..i], a[(i + 1)..]] : [a])]; // --at=2 is --at 2
        var o = options;
        for (int i = 0; i < args.Length; ++i)
        {
            string Value() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            float Number() => float.Parse(Value(), CultureInfo.InvariantCulture);
            try
            {
                switch (args[i])
                {
                    case "--flaws": o.Flaws = true; break;
                    case "--bare": o.Bare = true; break;
                    case "--shot": o.Shot = Value(); Headless = true; break;
                    case "--frame": o.Frame = Headless = true; if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) o.Shot = Value(); break;
                    case "--pass": o.Pass = (int)Number(); break;
                    case "--pixel": var xy = Value().Split(','); o.Pixel = new(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture)); break;
                    case "--at":
                        foreach (var t in Value().Split(','))
                            if (t.Split("..") is { Length: 2 } ends) { float from = float.Parse(ends[0], CultureInfo.InvariantCulture), to = float.Parse(ends[1], CultureInfo.InvariantCulture); for (int k = 0; k < 9; ++k) o.Shots.Add(from + (to - from) * k / 8); o.Sheet = true; }
                            else o.Shots.Add(float.Parse(t, CultureInfo.InvariantCulture));
                        break;
                    case "--eye": o.Eye = Value(); break;
                    case "--look": o.Look = Value(); break;
                    case "--sheet": o.Sheet = true; break;
                    case "--buffer": o.Buffer = Value(); break;
                    case "--film": o.Film = Value(); Headless = true; break;
                    case "--hear": o.Hear = Value(); Headless = true; break;
                    case "--seconds": o.Seconds = Number(); break;
                    case "--fps": o.Fps = (int)Number(); break;
                    case "--size": var s = Value().Split('x'); o.Width = int.Parse(s[0]); o.Height = int.Parse(s[1]); break;
                    case "--input": o.Input = Value(); break;
                    case "--scene": o.Scene = Value(); break;
                    case "--do": o.Do.AddRange(System.Text.RegularExpressions.Regex.Split(Value(), @",(?![^(]*\))")); break;
                    case "--model": o.Model = Value(); break; case "--grow": o.Grow = Value(); break;
                    case "--set": o.Overrides.AddRange(Value().Split(',')); break;
                    case "--test": o.Test = Headless = true; if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) o.Filter = Value(); break;
                    case "--check": o.Check = Headless = true; if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) o.Shot = Value(); break;
                    case "--cook": o.Cook = Value(); Headless = true; break; case "--rays": o.Rays = Headless = true; break;
                    case "--remote": o.Remote = Headless = true; break;
                    case "--edit": o.Edit = true; break;
                    case "--resume": o.Edit = true; o.Resume = Value(); break;
                    case "--replay": o.Replay = Value(); break;
                    case "--fullscreen": o.Fullscreen = true; break;
                    case "--validate": o.Validate = true; break;
                    case "--no-audio": o.NoAudio = true; break;
                    case "--no-vsync": o.NoVsync = true; break;
                    case "--stats": o.Stats = true; break; case "--truth": int.TryParse(i + 1 < args.Length ? args[i + 1] : "", out int paths); if (paths > 0) ++i; o.Truth = paths > 0 ? paths : 128; break;
                    case "--sketch": o.Sketch = true; break;
                    case "--command": o.Command = Value(); break;
                    case "--mod": o.Mod = Value(); break;
                    case "--saves": o.Saves = true; break;
                    case "--language": o.Language = Value(); break;
                    case "--noise": o.Noise = o.Every = true; break; case "--seed": o.Seed = (int)Number(); o.Every = true; break; case "--settle": o.Settle = (int)Number(); break;
                    case "--quality": o.Quality = Enum.Parse<Quality>(Value(), true); break;
                    case var a when a.StartsWith("--"): Console.Error.WriteLine($"There is no option {a}. These are: {Known}\nA word for the game itself has no dashes, or comes after a lone --"); return false;
                    default: Arguments.Add(args[i]); break;
                }
            }
            catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException) { Console.Error.WriteLine($"Bad option {args[Math.Min(i, args.Length - 1)]}: {e.Message}"); return false; }
        }
        try { Scripted.Load(o.Input); }
        catch (FormatException e) { Console.Error.WriteLine($"Bad option --input: {e.Message}"); return false; }
        return true;
    }
    /// <summary>A file that took long to make and can always be made again, such as an eroded land: where it is, or where it goes. What a package needs of these ships with it.</summary>
    internal static string Kept(string name)
    {
        if (Path.Combine(Root, "engine", "ready", name) is var ready && Shipped && File.Exists(ready)) return ready;
        var file = Path.Combine(KeptRoot, name);
        Directory.CreateDirectory(KeptRoot);
        if (File.Exists(file)) try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } catch (IOException) { }
        return file;
    }
    /// <summary>The same for a list that grows while people play: what the package brought, and what this computer added.</summary>
    internal static IEnumerable<string> KeptAll(string name) => new[] { Path.Combine(Root, "engine", "ready", name), KeptNew(name) }.Where(File.Exists);
    internal static string KeptNew(string name) { Directory.CreateDirectory(KeptRoot); var file = Path.Combine(KeptRoot, name); if (File.Exists(file)) try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } catch (IOException) { } return file; }
    static string KeptFolder(string path) { Directory.CreateDirectory(path); return path; }
    static string KeptRoot => Shipped ? Path.Combine(home, "cache") : Path.Combine(Root, ".ara", "cache");
    /// <summary>Tell the native side where detail levels are kept, and let go of what no start has used for a month.</summary>
    static void Keep()
    {
        Native.ara_kept(Shipped ? Path.Combine(Root, "engine", "ready", "levels.bin") : "", Path.Combine(KeptRoot, "levels.bin"));
        if (Directory.Exists(KeptRoot)) foreach (var f in Directory.GetFiles(KeptRoot)) if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-30)) try { File.Delete(f); } catch (IOException) { }
    }
    /// <summary>Command line arguments the engine did not use itself.</summary>
    public static List<string> Arguments { get; } = [];

    static void Locate()
    {
        string? Meta(string key) => game.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;
        var shipped = Path.Combine(AppContext.BaseDirectory, "engine");
        bool export = Shipped = Directory.Exists(shipped);
        EngineRoot = export ? shipped : Meta("AraEngine") ?? throw new InvalidOperationException("The game project must import core/Game.props");
        Root = export ? AppContext.BaseDirectory : Path.GetFullPath(Meta("AraProject")!);
        var safe = string.Concat((game.GetName().Name ?? "Game").Select(c => char.IsLetterOrDigit(c) ? c : '-'));
        home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Ara", safe);
        DataRoot = Headless && !options.Saves || options.Replay != null ? Path.Combine(Path.GetTempPath(), $"ara-{safe}-{Environment.ProcessId}") : home;
        Directory.CreateDirectory(DataRoot);
        if (!Headless) Log.Open(Path.Combine(DataRoot, "log.txt"));
        // The renderer looks for its shader compiler next to the running program.
        if (OperatingSystem.IsWindows()) NativeLibrary.TryLoad(Path.Combine(EngineRoot, "dxcompiler.dll"), out _);
        else if (!export)
        {
            var link = Path.Combine(AppContext.BaseDirectory, "libdxcompiler.so");
            if (!File.Exists(link)) try { File.Delete(link); File.CreateSymbolicLink(link, Path.Combine(EngineRoot, "libdxcompiler.so")); } catch (IOException) when (File.Exists(link)) { } // two copies of the game started together
        }
        NativeLibrary.SetDllImportResolver(typeof(App).Assembly, (name, _, _) => name == "ara"
            ? NativeLibrary.Load(Path.Combine(EngineRoot, OperatingSystem.IsWindows() ? "ara.dll" : "libara.so")) : 0);
    }

    /// <summary>Players have no terminal that says why a game is gone. A window of the system does.</summary>
    static void Tell(string title, string text) { if (!Headless && (Shipped || tool != null)) Native.ara_message(title, $"{text}\n\nMore about it: {Path.Combine(DataRoot, "log.txt")}"); }

    /// <summary>The file for the shaders that the driver has finished, one for all games of this person: most of them are the engine's and the same everywhere.</summary>
    static string FinishedShaders()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Ara", "shaders");
        try { Directory.CreateDirectory(folder); foreach (var left in Directory.GetFiles(folder, "*.new")) if (DateTime.UtcNow - File.GetLastWriteTimeUtc(left) > TimeSpan.FromHours(1)) File.Delete(left); } // from a game that was stopped while it wrote
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Path.Combine(folder, "finished.bin");
    }
    static bool Open()
    {
        string shaders = Shaders.Prepare(EngineRoot, Root, options.Cook != null ? Shaders.Work.Wait : Shaders.Work.Later);
        int w = options.Width > 0 ? options.Width : Headless ? 1280 : 1600, h = options.Height > 0 ? options.Height : Headless ? 720 : 900;
        if (options.Test && options.Width == 0) (w, h) = (320, 180); else if (tool is { } t && options.Width == 0) (w, h) = t;
        nint title = Marshal.StringToCoTaskMemUTF8(Title), path = Marshal.StringToCoTaskMemUTF8(shaders), log = Marshal.StringToCoTaskMemUTF8(Path.Combine(Headless && !Shipped ? KeptFolder(Path.Combine(Root, ".ara")) : KeptFolder(home), "renderer.txt")), pipelines = Marshal.StringToCoTaskMemUTF8(FinishedShaders());
        var init = new AraInit
        {
            title = (byte*)title, shaders = (byte*)path, log = (byte*)log, width = w, height = h, window = Headless ? 0 : 1, fullscreen = options.Fullscreen ? 1 : 0,
            vsync = options.NoVsync ? 0 : 1, audio = Headless || options.NoAudio ? 0 : 1, validate = options.Validate ? 1 : 0, tool = tool != null ? 1 : 0, pipelines = (byte*)pipelines
        };
        int result = Native.ara_init(&init);
        Marshal.FreeCoTaskMem(title); Marshal.FreeCoTaskMem(path); Marshal.FreeCoTaskMem(log); Marshal.FreeCoTaskMem(pipelines);
        DrainLog(); stands = result == 0;
        if (result == 0 && options.Truth > 0) Native.ara_truth(1); if (result == 0) Native.ara_seed(options.Seed);
        if (result == 0) { Shaders.Register(); Keep(); if (!options.Test) { Model.Ahead(); if (!options.Edit) Late.Ahead(); } }
        if (result != 0)
        {
            var why = Marshal.PtrToStringUTF8((nint)Native.ara_error()); Log.Error($"Cannot start: {why}"); Tell($"{Title} cannot start", $"{why}\n\nIt needs a graphics card with Vulkan 1.3 and its newest driver."); return false;
        }
        var input = Native.ara_poll();
        (Width, Height) = (input->width, input->height);
        if (!Headless)
        {
            var icon = Path.Combine(Root, "icon.png"); if (options.Edit || !File.Exists(icon)) icon = Path.Combine(EngineRoot, "assets", "icons", options.Edit ? "engine.png" : "game.png");
            int iw, ih; var pixels = new byte[128 * 128 * 4];
            fixed (byte* p = pixels) if (Native.ara_image_small(icon, 128, p, &iw, &ih) != 0) Native.ara_icon(p, 128);
        }
        return true;
    }

    static void Begin()
    {
        Rng.Game = new(1); Sketch.On = options.Test || !Shipped && (!Headless || options.Sketch);
        if (!Headless || Recording.On) Settings.Open(options.Fullscreen, !options.NoVsync);
        bool record = !Headless && !Editing && !options.Edit && tool == null && !Recording.On && options.Model == null; if (record) Recording.Prepare();
        Ara.Language.Open(options.Language ?? (Headless ? "" : Settings.Now.Language));
        World.Picture = Picture.For(options.Quality ?? (Headless ? Quality.High : Settings.Now.Quality));
        if (!Headless) { if (options.Quality is { } wanted) Settings.Now.Quality = wanted; Settings.Apply(false); }
        else if (Recording.On) { (Settings.Now.Fullscreen, Settings.Now.Vsync, Settings.Now.Quality) = (options.Fullscreen, !options.NoVsync, World.Picture.Quality); Settings.Apply(false); }
        if (options.Hear != null) Hearing.Listen(); main = Environment.CurrentManagedThreadId; starting = true; Loading();
        if (options.Edit) { Editing = true; World.Playing = false; if (options.Resume != null) Editor.Studio.Resume(options.Resume); else Editor.Studio.Open(options.Scene); }
        else if (options.Scene != null) World.Load(options.Scene);
        else if (options.Model != null) { if (options.Grow != null) Exhibit.Grow(options.Grow); Exhibit.Set(options.Model); }
        else using (new Timed("your code")) start!();
        foreach (var name in options.Do) Do(name);
        Overrides.Take(options.Overrides);
        World.StartPending(); // land is there now, so a camera can stand on it
        if (options.Eye != null || options.Look != null) try { Lens.Set(options.Eye, options.Look); } catch (FormatException e) { Log.Error(e.Message); Environment.Exit(2); }
        World.StartPending(); World.ApplyTouched(); Command();
        World.RunFrame(0, 1);
        using (new Timed("what play needs")) Late.Fetch();
        if (!options.Test && !Editing) Nav.Ahead();
        if (options.Hear == null) using (new Timed("shaders")) FinishShaders();
        Model.Remember(); Native.ara_kept_save();
        Log.Info($"Ready after {started.Elapsed.TotalSeconds:0.0} s" + string.Concat(times.Where(t => t.Value > .1).OrderByDescending(t => t.Value).Take(6).Select(t => $", {t.Key} {t.Value:0.0}")));
        GC.Collect(2, GCCollectionMode.Aggressive, true, true); Native.ara_tidy(); // what loading needed and the game does not
        ulong seed = Recording.On ? Recording.Seed : (ulong)Random.Shared.NextInt64(); if ((!Headless || Recording.On) && !Editing) Rng.Game = new(seed); // the same world for everybody, but not the same game every time
        Shaders.Ready(); starting = false; accumulator = 0; // loading is not part of the first frame's time
        if (record) Recording.Begin(seed, options);
    }
    /// <summary>
    /// Shaders are made the first time something needs them. Wait for the ones this view needs, so nothing pops in.
    /// The results are kept on disk, so this only takes long once.
    /// </summary>
    static void FinishShaders()
    {
        if (tool != null) return;
        var clock = Stopwatch.StartNew(); Native.ara_loading(1);
        for (int round = 0, waiting = 0; round < 8 && !quit; ++round)
        {
            World.Hold(0);
            // What grows around the eye is asked for now, and what comes by itself is waited for, or a forest appears after the first pictures
            if (round == 0) World.RunFrame(0, 1); if (Assets.Busy && clock.Elapsed.TotalSeconds < 10) { while (Assets.Busy && clock.Elapsed.TotalSeconds < 10 && !quit) { Loading(); Assets.Deliver(20); Thread.Sleep(1); } World.StartPending(); World.ApplyTouched(); World.Hold(0); waiting = 0; }
            int left = Native.ara_pending(), most = left;
            if (left == 0 && ++waiting > 1) break;
            for (; left > 0 && !quit; left = Native.ara_pending()) { Loading(clock.Elapsed.TotalSeconds > 1.5 ? "Preparing shaders. This happens once" : "Loading", 1 - left / (float)most); Thread.Sleep(Headless ? 2 : 10); }
        }
        if (!quit) using (new Timed("map")) foreach (var m in World.All<WorldMap>()) m.Photograph();
        while (Native.ara_loading(1) > 0 && !quit) World.Hold(0);
        Native.ara_loading(0); Native.ara_settle(); if (!Headless) for (int i = 0; i < 3 && !quit; ++i) World.Hold(Time.Step); // shadows and bounced light need some frames, which nobody has to watch
        DrainLog(); Native.ara_keep_shaders();
        if (clock.Elapsed.TotalSeconds > 5) Log.Info($"Prepared shaders in {clock.Elapsed.TotalSeconds:0} s");
    }
    /// <summary>The loading screen: call it now and then while something takes long, with what is going on and how far it is from 0 to 1. The engine shows it by itself
    /// while a game starts. A picture called Loading.jpg or Loading.png in Assets fills the screen behind it.</summary>
    public static void Loading(string text = "Loading", float done = -1)
    {
        if (Headless || Editing || Environment.CurrentManagedThreadId != main) return;
        if (text == told && curtain.IsRunning && curtain.Elapsed.TotalSeconds < .03) return;
        told = text; curtain.Restart(); Poll(0);
        Curtain(text, done); Ui.Flush(); Native.ara_render_ui();
    }
    static void Curtain(string text, float done)
    {
        Ui.Begin(Width, Height);
        float w = Ui.Width, h = Ui.Height; var line = new Rect(w / 2 - 200, h / 2 + 74, 400, 4);
        Ui.Box(new(0, 0, w, h), "#0b0d10");
        if (Cover is { } picture)
        {
            float k = MathF.Max(w / picture.Width, h / picture.Height); Ui.Image(new(w / 2 - picture.Width * k / 2, h / 2 - picture.Height * k / 2, picture.Width * k, picture.Height * k), picture);
            Ui.Box(new(0, h - 260, w, 260), "#00000000", 0, "#000000c0"); line = new(80, h - 90, w - 160, 4);
            Ui.Text(Language.Say(text), 80, h - 132, 22, "#ffffffd0");
        }
        else
        {
            Ui.Text(Title, w / 2, h / 2 - 60, 54, align: Align.Center, font: Font.Display); Ui.Text(Language.Say(text), w / 2, h / 2 + 24, 22, Ui.Theme.Dim, align: Align.Center);
        }
        Ui.Box(line, "#ffffff20", 2);
        float from = 0, part = done; if (done < 0) { part = .22f; from = Maths.Smooth(0, 1, (float)(started.Elapsed.TotalSeconds * .7 % 1)) * 1.22f - .22f; }
        float left = MathF.Max(0, from), right = MathF.Min(1, from + part);
        if (right > left) Ui.Box(new(line.X + line.W * left, line.Y, line.W * (right - left), line.H), Ui.Theme.Accent, 2);
        Ui.End();
    }
    /// <summary>For long work inside the engine: keeps the loading screen alive while a game starts, and does nothing in play.</summary>
    internal static void Busy(string text = "Loading", float done = -1) { if (starting) Loading(text, done); }
    static Texture? Cover => field ??= new[] { "Loading.jpg", "Loading.png" }.FirstOrDefault(Assets.Exists) is { } file ? Texture.Load(file) : null;
    /// <summary>Where the time of a start goes, for the line in the log. What starts inside something else counts for itself.</summary>
    internal readonly ref struct Timed
    {
        readonly string? what; readonly long from; readonly double outside;
        internal Timed(object what) { if (!starting && !watched || Environment.CurrentManagedThreadId != main) return; this.what = what as string ?? what.GetType().Name; outside = inner; inner = 0; from = Stopwatch.GetTimestamp(); }
        public void Dispose()
        {
            if (what == null) return;
            double all = Stopwatch.GetElapsedTime(from).TotalSeconds; times[what] = times.GetValueOrDefault(what) + all - inner; inner = outside + all;
        }
    }
    static readonly Dictionary<string, double> times = []; static double inner; static bool watched;
    static (int Ticks, double All, double Longest, float At, string Of) weight; static Dictionary<string, double> earlier = [];
    /// <summary>What the ticks of the next while cost, for "ara check": from here until Weighed.</summary>
    internal static void Weigh() { times.Clear(); inner = 0; watched = true; weight = default; }
    /// <summary>Milliseconds of one tick on average and what took most of it, and the longest with the second it came at and what it did.</summary>
    internal static (double Tick, double Longest, float At, string Of, List<(string Name, double Ms)> Parts) Weighed()
    {
        watched = false; double n = Math.Max(1, weight.Ticks);
        return (weight.All / n, weight.Longest, weight.At, weight.Of ?? "", [.. times.Select(t => (t.Key, t.Value * 1000 / n)).Where(t => t.Item2 >= .02).OrderByDescending(t => t.Item2)]);
    }
    static string Slowest(int count, double least) => string.Join(", ", times.Where(t => t.Value >= least).OrderByDescending(t => t.Value).Take(count).Select(t => $"{t.Key} {t.Value * 1000:0.0}"));
    static readonly Stopwatch curtain = new(), started = Stopwatch.StartNew(); static string told = ""; internal static bool starting; static int main;
    /// <summary>What the game does when it starts.</summary>
    internal static void StartGame() => start!();
    /// <summary>--do Night.Dawn or "Shift.Use(desk)": call a method of the game, which brings it to a moment that would take long to play to. A static one, or one of a component that is in the world.</summary>
    internal static void Do(string call)
    {
        int open = call.IndexOf('('); var name = open < 0 ? call : call[..open]; string[] with = open < 0 || call[(open + 1)..].TrimEnd(')') is "" ? [] : [.. call[(open + 1)..].TrimEnd(')').Split(',').Select(v => v.Trim(' ', '"'))];
        static bool Simple(Type t) => t == typeof(string) || t.IsEnum || t == typeof(bool) || t == typeof(int) || t == typeof(float);
        var all = game.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(m => m.IsStatic || t.IsSubclassOf(typeof(Component)) && !m.IsVirtual))
            .Where(m => m.GetParameters().All(p => Simple(p.ParameterType)) && !m.IsGenericMethod && m.ReturnType == typeof(void) && !m.IsSpecialName && !m.Name.Contains('<') && !m.IsDefined(typeof(TestAttribute))).ToList();
        static string Full(MethodInfo m) => $"{m.DeclaringType!.Name}.{m.Name}"; static string Shape(MethodInfo m) => $"{Full(m)}{(m.GetParameters() is { Length: > 0 } p ? $"({string.Join(", ", p.Select(p => p.Name))})" : "")}";
        bool Fits(MethodInfo m) => m.GetParameters() is var p && with.Length <= p.Length && p.Skip(with.Length).All(p => p.HasDefaultValue);
        var known = all.Where(m => Full(m).Equals(name, StringComparison.OrdinalIgnoreCase)).DefaultIfEmpty().Concat(all.Where(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))).OfType<MethodInfo>().ToList();
        var m = known.Find(Fits) ?? throw new Unknown(known.Count > 0 ? $"{Shape(known[0])} takes {known[0].GetParameters().Length} values" : $"There is no void {name}() in this game. {(all.Count > 0 ? $"There are: {string.Join(", ", all.OrderBy(m => !m.IsStatic).Select(Shape).Take(40))}" : "Write one that brings the game to the moment you want to see")}");
        object Value(string text, Type t) { try { return t == typeof(string) ? text : t.IsEnum ? Enum.Parse(t, text, true) : Convert.ChangeType(text, t, System.Globalization.CultureInfo.InvariantCulture); } catch (Exception e) when (e is FormatException or ArgumentException) { throw new Unknown($"{Shape(m)}: {text} is no {t.Name}{(t.IsEnum ? $", which is {string.Join(", ", Enum.GetNames(t))}" : "")}"); } }
        World.StartPending(); // what the game made has to stand before anybody can change it
        var on = m.IsStatic ? null : World.Everything().SelectMany(n => n.Components).FirstOrDefault(m.DeclaringType!.IsInstanceOfType) ?? throw new Unknown($"Nothing in the world has a {m.DeclaringType!.Name} yet");
        try { m.Invoke(on, [.. m.GetParameters().Select((p, i) => i < with.Length ? Value(with[i], p.ParameterType) : p.DefaultValue)]); } catch (TargetInvocationException e) when (e.InnerException != null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.InnerException); }
        World.StartPending(); World.ApplyTouched();
    }
    /// <summary>Running from a folder made by "ara pack".</summary>
    internal static bool Shipped;
    internal static void DrainLog()
    {
        var text = Marshal.PtrToStringUTF8((nint)Native.ara_log_drain()) ?? "";
        if (text.Length == 0) return;
        // One broken line of shader code fails many variants. Say it once, with the path the game's author knows.
        foreach (var raw in text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Distinct())
        {
            var line = raw.Replace(Path.Combine(Root, ".ara", "shaders", "shaders", "game"), Path.Combine(Root, "Shaders"));
            if (line.Contains("shader compile FAILED") || Shipped && line.Contains("dxcompiler")) continue;
            if (line.Contains("DEVICE_LOST")) // nothing can be drawn any more, and a black picture would only mislead
            {
                const string why = "The graphics card stopped answering. Too many programs may use it at once, or one frame took it several seconds.";
                Log.Error(why); Console.Out.Flush(); Tell($"{Title} has to close", why); Environment.Exit(3);
            }
            if (line.Contains("error", StringComparison.OrdinalIgnoreCase)) Log.Error(line);
            else if (line.Contains("[Warning]")) Log.Warn(line);
        }
    }

    /// <summary>Read the input. Gives the length of the frame, which a recording knows better.</summary>
    static float Poll(float dt)
    {
        var input = Native.ara_poll();
        if (!starting && dt > 0) if (Recording.On) input = Recording.Next(input, ref dt); else Recording.Add(input, dt);
        (Width, Height) = (input->width, input->height); Ui.Fit();
        if (input->closed != 0) { if (Editing) Editor.Studio.Closing(); else quit = true; }
        Input.Begin(input, dt); return dt;
    }

    /// <summary>Seconds that passed since a frame was last drawn, when a capture skips drawing.</summary>
    static float undrawn;
    /// <summary>The end of a frame that nobody sees. The camera still stands where it belongs, for Camera.ToScreen and Ray, and buttons still answer while a script plays.</summary>
    static void Unseen(float dt)
    {
        if (!Editing) { Camera.Send(dt); Lightning.Update(); Ambience.Update(); } Audio.Update();
        if (Scripted.Busy || Recording.On) { Ui.Begin(Width, Height); World.RunDraw(); Terminal.Draw(); Ui.End(); Capture(); }
        Input.EndFrame();
    }
    /// <summary>Advance the simulation and draw one frame.</summary>
    static void Step(float dt, int maxTicks, bool draw = true)
    {
        if (watched) earlier = new(times); long began = Stopwatch.GetTimestamp();
        if (again) { Rerun(); dt = Time.Step; }
        Net.Receive();
        FrameStep = dt; Clock += dt; if (Time.Scale == 0) held += dt;
        if (Moving) accumulator += dt * Time.Scale; else accumulator = 0;
        if (OneTick) { accumulator = Time.Step; OneTick = false; }
        Video.Keys(); int ticks = 0; if (Recording.On) maxTicks = 6; // as in a window
        while (accumulator >= Time.Step - 1e-5f)
        {
            if (++ticks > maxTicks) { accumulator = 0; break; } // slower than real time: slow down, never spiral
            World.RunTick();
            Input.EndTick();
            accumulator -= Time.Step;
        }
        if (ticks == 0 && Net.On && (!Moving || Time.Scale == 0)) Net.Tick(); // the others go on
        Net.Speak(); Time.Frame++; long ticked = Stopwatch.GetTimestamp();
        if (watched && ticks > 0)
        {
            double took = Stopwatch.GetElapsedTime(began, ticked).TotalMilliseconds; weight.Ticks += ticks; weight.All += took;
            if (took / ticks > weight.Longest) { var (part, ms) = times.Select(t => (t.Key, (t.Value - earlier.GetValueOrDefault(t.Key)) * 1000)).DefaultIfEmpty(("", 0)).MaxBy(t => t.Item2); weight = (weight.Ticks, weight.All, took / ticks, (float)Time.Now, FormattableString.Invariant($"{part} {ms:0.0}")); }
        }
        World.RunFrame(Moving ? dt * Time.Scale : World.Playing ? 0 : dt, Moving ? Maths.Clamp01(accumulator / Time.Step) : 1);
        if (Editing) Editor.Studio.Update();
        if (!draw) { Unseen(dt); return; }
        dt += undrawn;
        if (tool == null) World.Present(dt); // places the camera, so that labels and handles drawn next sit exactly on their objects
        Ui.Begin(Width, Height);
        bool bare = options.Bare || Inspection.Alone; if (!bare) World.RunDraw();
        if (Editing) Editor.Studio.Frame(); else { if (!bare) Subtitles.Draw(); if (ShowStats) Hud.Stats(); Sketch.Values(); Commands.Frame(); Terminal.Draw(); Inspection.Over?.Invoke(); }
        Ui.End(); Capture();
        Ui.Flush();
        if (tool == null) World.Sync(); long ready = Stopwatch.GetTimestamp();
        if (tool == null) Native.ara_render(dt); else Native.ara_render_ui(); spent = (ticks, Stopwatch.GetElapsedTime(began, ticked).TotalMilliseconds, Stopwatch.GetElapsedTime(ticked, ready).TotalMilliseconds, Stopwatch.GetElapsedTime(ready).TotalMilliseconds);
        // A capture must never miss something whose shader is still being made.
        while (Headless && Native.ara_pending() > 0) { while (Native.ara_pending() > 0) Thread.Sleep(1); Native.ara_again(); World.Hold(0); }
        Input.EndFrame();
        DrainLog();
    }

    internal static bool Tested => options.Test;
    static (int ticks, double play, double frame, double render) spent;
    static int Live()
    {
        var clock = Stopwatch.StartNew();
        double last = 0, report = 0, longest = 0, drawn = 0;
        int frames = 0, swept = 0;
        if (Recording.On) Input.Taken();
        while (!quit)
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Clamp(now - last, 1e-4, .25);
            last = now;
            bool behind = Recording.On && Recording.Passed < now; dt = Poll(dt);
            if (tool != null)
            {
                if (Input.Stirred) Wake();
                if (watch.Elapsed.TotalSeconds > awake && now - drawn < 1) { last = now; Input.EndFrame(); Thread.Sleep(10); continue; }
                drawn = now;
            }
            if (!Editing && !Shipped && Input.Pressed(Key.F3)) ShowStats = !ShowStats; if (!Editing && !Shipped && Input.Pressed(Key.F4)) Mind.Show = !Mind.Show;
            Step(dt, 6, !behind || drawn++ % 4 == 0);
            FrameTime = Maths.Lerp(FrameTime, dt, .05f); if (!Editing && tool == null && Input.Focused && clock.Elapsed.TotalSeconds > 3 && !options.Quality.HasValue) Settings.Judge();
            ++frames;
            if (options.Stats)
            {
                double took = (clock.Elapsed.TotalSeconds - now) * 1000; longest = Math.Max(longest, took); int sweeps = GC.CollectionCount(0);
                if (now > .5 && took > FrameTime * 1500 + 8) Log.Info($"A frame of {took:0} ms at {Time.Now:0.0} s: {spent.play:0.0} for {spent.ticks} ticks, {spent.frame:0.0} for the frame, {spent.render:0.0} to draw{(sweeps != swept ? ", garbage collected" : "")}. {Slowest(5, .001)}");
                swept = sweeps; times.Clear(); inner = 0; watched = true;
                if (now - report > 1) { var s = Stats; Log.Info($"{frames / (now - report):0} fps  longest {longest:0} ms  cpu {s.Cpu:0.0} ms  gpu {s.Gpu:0.0} ms  {s.Objects} objects"); report = now; frames = 0; longest = 0; }
            }
            Shaders.Watch(); Ara.Language.Watch();
            if (Width < 8 || !Input.Focused && !Recording.On && tool == null) Thread.Sleep(Math.Clamp(33 - (int)((clock.Elapsed.TotalSeconds - now) * 1000), 5, 33)); // behind other windows 30 pictures a second are plenty: the card belongs to whatever is in front
        }
        return 0;
    }
    /// <summary>Real seconds of this frame, also while the game is paused.</summary>
    public static float FrameStep { get; private set; } = Time.Step;
    /// <summary>Frame times and what takes them, in the corner. F3 switches it while developing.</summary>
    public static bool ShowStats { get; set; }
    /// <summary>Smoothed seconds per frame.</summary>
    public static float FrameTime { get; private set; } = Time.Step;

    public readonly record struct FrameStats(float Cpu, float Gpu, float Update, float Render, int Objects, int Lights, int Bodies, int Voices, ulong Memory, ulong Budget);
    public static FrameStats Stats
    {
        get
        {
            AraStats s;
            Native.ara_stats(&s);
            return new(s.cpu_ms, s.gpu_ms, s.update_ms, s.render_ms, s.objects, s.lights, s.bodies, s.voices, s.vram, s.vram_budget);
        }
    }
    public static string Adapter => Marshal.PtrToStringUTF8((nint)Native.ara_adapter()) ?? "";
    /// <summary>One line per render pass: name, CPU ms, GPU ms.</summary>
    public static string Profile => Marshal.PtrToStringUTF8((nint)Native.ara_profile()) ?? "";
    /// <summary>The same as numbers, what costs the graphics card most first.</summary>
    internal static List<(string name, float cpu, float gpu)> Passes => [.. Profile.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t')).Select(w => (w[0], float.Parse(w[1]), float.Parse(w[2]))).OrderByDescending(p => p.Item3)];

    // ---- offline: fixed steps, so the same command gives the same pictures
    static int Offline()
    {
        float dt = options.Film != null ? 1f / options.Fps : Time.Step;
        if (options.Check) return Inspection.Run(options.Shot, options.Shots.Count > 0 ? options.Shots.Min() : 3);
        if (options.Frame) { var at = options.Shots.Count > 0 ? options.Shots.Min() : options.At; Until(Math.Max(0, at - (Dissection.Before + 1) * dt)); if (Script < .5) for (int i = 0; i < 24; ++i) { Poll(0); World.Hold(dt); } return Dissection.Run(options.Shot, options.Pass, options.Pixel, () => { Poll(dt); Step(dt, 2); }) ? 0 : 1; }
        if (options.Hear != null) { if (options.Shots.Count > 0) Until(options.Shots.Min()); return Hearing.Run(options.Hear, options.Seconds); }
        if (options.Film != null) { if (options.Shots.Count > 0) Until(options.Shots.Min()); return Film(dt); }
        if (options.Model != null && !options.Model.StartsWith('@')) return (World.All<Swatch>().FirstOrDefault() is { } s ? s.Save(options.Shot!) : Exhibit.Save(options.Shot!)) ? 0 : 1;
        if (options.Shots.Count == 0) options.Shots.Add(options.At);
        if (options.Noise && options.Shots.Any(t => t is >= 0 and < .6f)) { Log.Error("--noise looks at a game that runs: give it a moment after the first, such as --at 3"); return 1; }
        options.Shots.Sort((a, b) => a < 0 == b < 0 ? a.CompareTo(b) : a < 0 ? 1 : -1); // those before the end come last
        int saved = 0; Contacts? sheet = null;
        for (int i = 0; i < options.Shots.Count && !quit; ++i)
        {
            if (options.Buffer == "hdr") Native.ara_keep_light(1);
            var grain = options.Noise ? new List<uint[]>() : null; for (int k = Grain.Frames - 1; k > 0 && grain != null; --k) { Until(options.Shots[i] - k * dt); grain.Add(Pixels(out _, out _).ToArray()); }
            Until(options.Shots[i]);
            // Temporal effects settle on the still moment before it is saved.
            int settle = 0;
            if (Script < .5) for (; settle < (options.Stats ? 96 : 24); ++settle) // numbers want the pace of a running game, which bounced light has after a while
                { Poll(0); World.Hold(dt); }
            for (; settle < options.Settle; ++settle) { Poll(0); World.Hold(dt); }
            var path = options.Shots.Count == 1 ? options.Shot! : Path.ChangeExtension(options.Shot!, null) + $"-{i + 1:00}" + Path.GetExtension(options.Shot!);
            if (Lens.Problem is { } lost) { Log.Error(lost); return 1; }
            if (options.Sheet && options.Shots.Count > 1) { sheet ??= new(options.Shots.Count); sheet.Add(); ++saved; if (i == options.Shots.Count - 1) { if (!sheet.Save(options.Shot!)) return 1; Log.Info($"Saved {options.Shot}, row by row: {string.Join(", ", options.Shots.Select(t => $"{t:0.##}"))} s"); } continue; }
            if (!Save(path)) return 1;
            if (options.Buffer is { } buffer)
            {
                var other = Path.ChangeExtension(path, null) + "-" + buffer + (buffer == "hdr" ? ".dds" : ".png") /* the light itself goes far above the white of a .png */; int only = Array.IndexOf(Alone, buffer);
                if (only < 0) { if (Native.ara_capture_buffer(buffer, other) == 0) { Log.Error($"No picture of {buffer}: this frame has none, or there is no such buffer. Known: {string.Join(", ", Alone.Where(n => n != ""))}, hdr, depth, ao, velocity, gi, shadow, reflections"); return 1; } }
                else { Native.ara_look(only); for (int k = 0; k < 12; ++k) World.Hold(dt); Save(other); Native.ara_look(0); for (int k = 0; k < 12; ++k) World.Hold(dt); }
            }
            if (grain != null) { grain.Add(Pixels(out int gw, out int gh).ToArray()); if (Grain.Compare(path, grain, gw, gh, options.Shots[i], dt) is null) return 1; }
            if (options.Truth > 0 && Truth.Compare(path, options.Truth) is null) return 1;
            Log.Info($"Saved {path} at {Time.Now:0.00} s{(Script - Time.Now > .1 ? $" of the game, {Script:0.00} s after it began: it was paused or slowed down" : "")}");
            if (options.Stats) { var s = Stats; Log.Info($"{Adapter}: cpu {s.Cpu:0.00} ms, gpu {s.Gpu:0.00} ms, {s.Objects} objects, {s.Lights} lights, {s.Memory >> 20} MB"); }
            ++saved;
        }
        if (options.Stats)
        {
            var all = Passes; Log.Info($"What the last picture spent its time on, in ms on the graphics card and on the processor:");
            foreach (var p in all.Take(24)) Log.Info($"  {p.gpu,6:0.00} {p.cpu,6:0.00}  {p.name}");
            if (all.Count > 24) Log.Info($"  {all.Skip(24).Sum(p => p.gpu),6:0.00} {all.Skip(24).Sum(p => p.cpu),6:0.00}  {all.Count - 24} smaller ones");
        }
        return saved > 0 ? 0 : 1;
    }

    /// <summary>To the moment of a recording at which somebody wants to go on.</summary>
    internal static void Forward() { if (Recording.On && options.Shots.Count > 0) Until(options.Shots[0]); }
    /// <summary>Go on to a moment. Far from it only a few frames are drawn: enough for things that build up, like snow tracks and probes.</summary>
    internal static void Until(double moment)
    {
        var watch = Stopwatch.StartNew(); double told = 4;
        double Left() => moment < 0 ? Recording.Left + moment : moment - Script; // before the end of a recording
        for (int n = 0; Left() is > 1e-4 and var left && !quit; ++n)
        {
            bool skip = !Editing && (!options.Every || left > 4) && Liquid.All.Count == 0 && (Gas.All.Count == 0 || left > 8) && Script > .5 && left > 1 && n % (left > 30 ? 40 : 10) != 0; float dt = Time.Step;
            if (left > 5 && watch.Elapsed.TotalSeconds > told && !options.Test) { told += 4; Log.Info($"at {Script:0} s, {left:0} to go"); }
            Net.Pace(dt); dt = Poll(dt); Step(dt, 4, !skip); if (options.Film != null || options.Hear != null) Audio.Render(dt); // nobody hears it, but every sound has to get on
            if (options.Flaws && !skip && Flaws(out var spot) is > 0 and var some) { Log.Warn($"{some} undefined pixels at {Time.Now:0.00} s, the first at {spot.X:0}, {spot.Y:0}"); }
            undrawn = skip ? undrawn + dt : 0;
        }
    }
    /// <summary>Draw this moment again, with the interface, while time stands still.</summary>
    internal static void Still() { Poll(0); Step(0, 0); }
    /// <summary>Write the last frame to a file.</summary>
    internal static bool Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        if (Native.ara_capture(path) == 0) { Log.Error($"Cannot write {path}"); return false; }
        Seen(path);
        if (Flaws(out var where) is > 0 and var bad) Log.Warn($"{bad} undefined pixels in the picture, the first at {where.X:0}, {where.Y:0}");
        return true;
    }

    /// <summary>The Hub shows the newest picture of a game while an agent works on it.</summary>
    internal static void Seen(string path) { if (!Shipped) try { File.Copy(path, Path.Combine(Root, ".ara", "seen"), true); } catch (IOException) { } }

    /// <summary>As much of a recording as fits into this time. Its frames were as long as they took on that day.</summary>
    static void Again(float dt, bool draw) { for (; ahead < dt - 1e-5f && !quit; ) { float d = Poll(dt); ahead += d; Step(d, 4, draw && ahead >= dt - 1e-5f); } ahead -= dt; }
    static float ahead;

    static int Film(float dt)
    {
        if (Lens.Problem is { } lost) { Log.Error(lost); return 1; }
        var path = Path.GetFullPath(options.Film!);
        var sound = Path.ChangeExtension(path, ".wav");
        int frames = (int)MathF.Round(options.Seconds * options.Fps), rate = 48000;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var start = new ProcessStartInfo("ffmpeg") { RedirectStandardInput = true, UseShellExecute = false };
        foreach (var a in $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {Width}x{Height} -r {options.Fps} -i - -c:v libx264 -preset fast -crf 17 -pix_fmt yuv420p".Split(' ')) start.ArgumentList.Add(a);
        start.ArgumentList.Add(path + ".video.mp4");
        Process? encoder = null; try { encoder = Process.Start(start); } catch (System.ComponentModel.Win32Exception) { }
        if (encoder == null) { Log.Error($"Films need ffmpeg: {(OperatingSystem.IsWindows() ? "winget install ffmpeg" : "sudo apt install ffmpeg")}"); return 1; }
        var pcm = new List<short>();
        var mix = new float[rate / options.Fps * 2 + 4];
        long made = 0;
        for (int i = 0; i < frames && !quit; ++i)
        {
            Net.Pace(dt); if (Recording.On) Again(dt, true); else { Poll(dt); Step(dt, 4); }
            int w, h;
            var pixels = Native.ara_pixels(&w, &h);
            encoder.StandardInput.BaseStream.Write(new ReadOnlySpan<byte>(pixels, w * h * 4));
            long due = (long)(i + 1) * rate / options.Fps;
            int count = (int)(due - made);
            made = due;
            fixed (float* m = mix) Native.ara_audio_render(m, count);
            for (int k = 0; k < count * 2; ++k) pcm.Add((short)(Math.Clamp(mix[k], -1, 1) * 32767));
        }
        encoder.StandardInput.Close();
        encoder.WaitForExit(); if (encoder.ExitCode != 0) return 1; encoder.Dispose();
        Audio.WriteWav(sound, pcm.ToArray(), 2, rate);
        var join = Process.Start(new ProcessStartInfo("ffmpeg", ["-y", "-loglevel", "error", "-i", path + ".video.mp4", "-i", sound, "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-shortest", path]))!;
        join.WaitForExit();
        if (join.ExitCode != 0) return 1;
        File.Delete(path + ".video.mp4"); File.Delete(sound);
        Log.Info($"Saved {path}");
        return 0;
    }

    /// <summary>Run game time forward without waiting for it. For tests and loading screens. Drawing takes most of the time and only matters for what a picture shows, such as App.Pixels.</summary>
    public static void Simulate(float seconds, bool draw = false)
    {
        int ticks = (int)MathF.Round(seconds / Time.Step);
        for (int i = 0; i < ticks; ++i)
        {
            Net.Pace(Time.Step); if (Recording.On) { Again(Time.Step, draw); continue; }
            Poll(Time.Step); if (draw) Step(Time.Step, 2);
            else { Net.Receive(); World.RunTick(); Net.Speak(); Input.EndTick(); World.RunFrame(Time.Step, 1); if (Liquid.All.Count + Gas.All.Count > 0) Native.ara_pools_run(); Unseen(Time.Step); }
        }
    }
    /// <summary>The last picture that was drawn, for tests: row by row from the top, 0xAABBGGRR.</summary>
    public static unsafe ReadOnlySpan<uint> Pixels(out int width, out int height) { int w, h; var p = (uint*)Native.ara_pixels(&w, &h); width = w; height = h; return new(p, p == null ? 0 : w * h); }
    /// <summary>How many pixels of the last picture are undefined, which a shader that divides by zero causes, and where the first one is.</summary>
    public static unsafe int Flaws(out Vector2 where) { int x, y, n = Native.ara_flaws(&x, &y); where = new(x, y); return n; }
    static int RunTests()
    {
        var tests = game.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(m => m.GetCustomAttribute<TestAttribute>() != null && (options.Filter == null || options.Filter.Split(',').Any(f => (m.DeclaringType!.Name + "." + m.Name).Contains(f, StringComparison.OrdinalIgnoreCase))))
            .OrderBy(m => m.DeclaringType!.Name + m.Name, StringComparer.Ordinal).ToList();
        int failed = 0;
        foreach (var test in tests)
        {
            Net.Reset(); World.Fresh(); Audio.Fresh(); Rng.Game = new(1); Dialogue.Fresh(); Terminal.Fresh(); Sketch.Fresh(); Failures = 0; accumulator = 0; Input.Reset(); if (DataRoot != home && Path.Combine(DataRoot, "saves") is var kept && Directory.Exists(kept)) Directory.Delete(kept, true);
            var name = $"{test.DeclaringType!.Name}.{test.Name}";
            var clock = Stopwatch.StartNew();
            string? problem = null;
            try { test.Invoke(null, null); DrainLog(); if (Failures > 0) problem = "the game logged errors"; }
            catch (TargetInvocationException e) { problem = e.InnerException is Check.Failed f ? f.Message : e.InnerException!.ToString(); }
            Console.WriteLine(problem == null ? $"  ok    {name} ({clock.ElapsedMilliseconds} ms)" : $"  FAIL  {name}: {problem}");
            if (problem != null) ++failed;
        }
        Console.WriteLine(tests.Count == 0 ? options.Filter == null ? "No tests. Mark a static method with [Test]." : $"No test has {options.Filter} in its name." : $"{tests.Count - failed} of {tests.Count} passed");
        return failed == 0 && tests.Count > 0 ? 0 : 1;
    }

    // ---- window
    /// <summary>Size of the window. 0 leaves it as it is.</summary>
    public static void Window(int width, int height, bool fullscreen = false, bool vsync = true) => Native.ara_window(width, height, fullscreen ? 1 : 0, vsync ? 1 : 0);
    /// <summary>Hide the pointer and read endless mouse motion, for looking around.</summary>
    public static bool MouseLook { get; set { if (field == value) return; field = value; Capture(); } }
    /// <summary>The player has no control over their figure, as behind a title or an ending. Buttons on the screen get the pointer then, whatever MouseLook says.</summary>
    static bool Held()
    {
        bool held = false;
        foreach (var f in World.All<FirstPerson>()) if (f.Enabled) { if (f.Control) return false; held = true; }
        foreach (var t in World.All<ThirdPerson>()) if (t.Enabled) { if (t.Control) return false; held = true; }
        return held;
    }
    /// <summary>The pointer is really hidden now. In the editor a game only gets it while its view is in use.</summary>
    internal static bool Captured { get; private set; }
    internal static void Capture() { bool on = Editor.Studio.Flying || MouseLook && (!Editing || Editor.Studio.GameFocused) && !(Ui.Clickable && Held()); if (on != Captured) { Captured = on; Native.ara_cursor(on ? 1 : 0, 1); } }
}

/// <summary>Prepares the shader folder of a game that brings its own surface functions.</summary>
static class Shaders
{
    public static readonly List<string> Names = [];
    public static int Id(string? name)
    {
        if (string.IsNullOrEmpty(name)) return 0;
        int i = Names.FindIndex(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (i < 0) { Log.Error($"No surface function named {name}. Add Shaders/{name}.hlsl"); return 0; }
        if (rays != null && rays.Add(Names[i])) { try { File.WriteAllLines(Path.Combine(cacheRoot, "used.txt"), rays.Order(StringComparer.Ordinal)); } catch (IOException) { } }
        return i + 1;
    }
    static HashSet<string>? rays;
    static HashSet<string> Used(string root)
    {
        var used = new HashSet<string>(); var list = Path.Combine(cacheRoot, "used.txt"); if (File.Exists(list)) used.UnionWith(File.ReadAllLines(list));
        var words = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.Hidden }))
            if (Path.GetExtension(file) is ".cs" or ".scene" or ".mat" && !file.Contains("/obj/") && !file.Contains("\\obj\\")) foreach (System.Text.RegularExpressions.Match w in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), @"\w+")) words.Add(w.Value);
        used.UnionWith(Names.Where(words.Contains)); used.UnionWith(entries.Where(e => e.Source != null).Select(e => e.Name)); used.IntersectWith(Names);
        return used;
    }
    public static string Prepare(string engine, string root, Work work)
    {
        var list = Path.Combine(engine, "surfaces.txt");
        if (File.Exists(list)) // an export ships them compiled: name, file, moves
        {
            foreach (var line in File.ReadAllLines(list)) { var p = line.Split('\t'); entries.Add(new(p[0], p[1], null, int.Parse(p[2]))); }
            Names.AddRange(entries.Select(e => e.Name));
            return engine;
        }
        static List<string> In(string folder) => Directory.Exists(folder) ? [.. Directory.GetFiles(folder, "*.hlsl").OrderBy(f => Path.GetFileNameWithoutExtension(f)!.ToLowerInvariant(), StringComparer.Ordinal)] : [];
        var library = In(Path.Combine(engine, "shaders", "surfaces"));
        var files = In(Path.Combine(root, "Shaders"));
        foreach (var f in library) { var n = Path.GetFileNameWithoutExtension(f); Names.Add(n); entries.Add(new(n, $"surfaces/{n}.hlsl", null, Traits(File.ReadAllText(f)))); }
        if (files.Count == 0) return engine;
        var cache = cacheRoot = Path.Combine(root, ".ara", "shaders"); string own = Path.Combine(root, "Shaders"), shipped = Path.Combine(engine, "spirv");
        Mirror(Path.Combine(engine, "shaders"), Path.Combine(cache, "shaders"), n => n != Table);
        // Everything the game does not affect is already compiled. Start from there.
        if (Directory.Exists(shipped)) Mirror(shipped, Path.Combine(cache, "spirv"), n => !IsRay(n), true);
        var texts = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var include in Directory.GetFiles(own, "*.hlsli")) texts[Path.GetFileName(include)] = File.ReadAllBytes(include);
        foreach (var f in files)
        {
            var name = Path.GetFileNameWithoutExtension(f)!;
            var text = Complete(File.ReadAllText(f)); var entry = new Entry(name, $"game/{name}.hlsl", f, Traits(text));
            // One with the name of a surface of the engine takes its place, so a newer engine with more of them breaks no game
            int at = Names.FindIndex(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (at < 0) { Names.Add(name); entries.Add(entry); } else { Names[at] = name; entries[at] = entry; }
            texts[name + ".hlsl"] = System.Text.Encoding.UTF8.GetBytes(text);
        }
        foreach (var (name, text) in texts) Write(Path.Combine(cache, "shaders", "game", name), text);
        var code = new System.Text.StringBuilder("#define ARA_SURFACE_FUNCTIONS " + Names.Count + "\n");
        var used = rays = Used(root);
        for (int i = 0; i < Names.Count; ++i) if (used.Contains(Names[i])) code.Append($"namespace ara_{Names[i]}\n{{\n#include \"{(entries[i].Source == null ? "surfaces" : "rays")}/{Names[i]}.hlsl\"\n}}\n");
        void Switch(string signature, string call)
        {
            code.Append($"void {signature}\n{{\n\t[branch] switch (id)\n\t{{\n");
            for (int i = 0; i < Names.Count; ++i) if (used.Contains(Names[i])) code.Append($"\tcase {i + 1}: ara_{Names[i]}::{call}; break;\n");
            code.Append("\tdefault: break;\n\t}\n}\n");
        }
        Switch("AraCall(uint id, inout AraSurface s)", "Surface(s)");
        Switch("AraCallVertex(uint id, inout AraVertex v)", "Vertex(v)");
        See(engine, cache, code.ToString(), texts, work); waits = work == Work.Wait ? () => See(engine, cache, code.ToString(), texts, Work.Now) : null;
        return cache;
    }

    // ---- What rays see. The shaders for reflections and bounced light hold every surface a ray can meet, and take 20 seconds to compile. So a game with surfaces of its own starts at once
    // with those of the engine, to which its own look plain, while another process makes the right ones for the next start. They hold what the game uses: names in its files, and what
    // earlier runs used. The folder "rays" keeps the surfaces as they were compiled, "next" is where the other process works, and rays.txt says for what the present ones were made.
    const string Table = "araGame.hlsli";
    static readonly (string file, string a, string b, bool pixel, int model)[] seers = [("araMirrorCS", "", "", false, 65), ("araMirrorHitsCS", "", "", false, 65), ("araGatherHitsCS", "", "", false, 65), ("ddgi_raytraceCS_rtapi", "", "", false, 65), ("envMapPS", "", "", true, 50),
        .. from file in (string[])["visibility_surfaceCS", "visibility_velocityCS"] from kind in (string[])["", "WATER", "CLEARCOAT", "TERRAINBLENDED"] where kind == "" || file == "visibility_surfaceCS"
           from id in (string[])["PRIMITIVEID_UNIFORM", "PRIMITIVEID_DIVERGENT"] select (file, kind, id, false, 60)];
    static string Compiled((string file, string a, string b, bool, int) s) => s.file + (s.a != "" ? "_" + s.a : "") + (s.b != "" ? "_" + s.b : "");
    static readonly HashSet<string> seen = [.. seers.Select(Compiled)];
    static bool IsRay(string name) => seen.Contains(Path.GetFileNameWithoutExtension(name));
    /// <summary>What Prepare does about the shaders for rays: leave them to another process, be that process, or wait for them, as an export must.</summary>
    internal enum Work { Later, Now, Wait }
    static Action? waits, later;
    /// <summary>The game stands, so the other process no longer slows its start.</summary>
    internal static void Ready() { later?.Invoke(); later = null; }
    static void See(string engine, string cache, string table, SortedDictionary<string, byte[]> texts, Work work)
    {
        string next = Path.Combine(cache, "next"), note = Path.Combine(cache, "rays.txt"), done = Path.Combine(next, "done.txt"), wrong = Path.Combine(next, "wrong.txt"), first = Path.Combine(engine, "spirv", "araMirrorHitsCS.cso");
        void Put(string folder) { Write(Path.Combine(folder, "shaders", Table), System.Text.Encoding.UTF8.GetBytes(table)); foreach (var (name, text) in texts) Write(Path.Combine(folder, "shaders", "rays", name), text); }
        if (!File.Exists(first)) { Put(cache); return; } // whoever works on the engine has none yet
        static string Read(string file) { try { return File.ReadAllText(file); } catch (IOException) { return ""; } }
        static string Mark(params IEnumerable<byte[]> parts) { using var h = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256); foreach (var p in parts) { h.AppendData(BitConverter.GetBytes(p.Length)); h.AppendData(p); } return Convert.ToHexStringLower(h.GetHashAndReset())[..16]; }
        var sources = new DirectoryInfo(Path.Combine(engine, "shaders")).GetFiles("*.hlsl*").OrderBy(f => f.Name, StringComparer.Ordinal).ToArray(); var newest = sources.Max(f => f.LastWriteTimeUtc);
        string from = Mark(File.ReadAllBytes(first), File.ReadAllBytes(Path.Combine(engine, "shaders", Table)), System.Text.Encoding.UTF8.GetBytes(string.Join('\n', sources.Select(f => $"{f.Name} {f.Length} {f.LastWriteTimeUtc.Ticks}")))), want = $"{from} {Mark([System.Text.Encoding.UTF8.GetBytes(table), .. texts.SelectMany(t => new[] { System.Text.Encoding.UTF8.GetBytes(t.Key), t.Value })])}", have = Read(note);
        void Take(string folder, string mark)
        {
            Write(Path.Combine(cache, "shaders", Table), File.ReadAllBytes(Path.Combine(folder, "shaders", Table)));
            if (Path.Combine(folder, "shaders", "rays") is var kept && Directory.Exists(kept)) foreach (var f in Directory.GetFiles(kept)) Write(Path.Combine(cache, "shaders", "rays", Path.GetFileName(f)), File.ReadAllBytes(f));
            foreach (var name in seen) foreach (var end in (string[])[".wishadermeta", ".cso"]) if (Path.Combine(folder, "spirv", name + end) is var f && File.Exists(f) && (folder != engine || File.GetLastWriteTimeUtc(f) >= newest) /* else the engine has not compiled its own yet */) Replace(f, Path.Combine(cache, "spirv", name + end), DateTime.UtcNow);
            Write(note, System.Text.Encoding.UTF8.GetBytes(have = mark));
        }
        bool Finish() { if (Read(done) is not { Length: > 0 } made || made == have || !made.StartsWith(from)) return false; Take(next, made); return true; }
        if (work != Work.Now) { Finish(); if (!have.StartsWith(from)) Take(engine, from); }
        if (have == want || Read(wrong) == want || work == Work.Wait) return;
        if (work == Work.Later) { later = () => Another(cache); return; }
        Directory.CreateDirectory(next); FileStream? alone = null;
        for (int tries = 0; alone == null && tries < (waits == null ? 1 : 1200); ++tries) try { alone = new(Path.Combine(next, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); } catch (IOException) { if (waits != null) Thread.Sleep(100); }
        if (alone == null) return; using var _ = alone;
        if (Read(done) != want)
        {
            File.Delete(done); Mirror(Path.Combine(cache, "shaders"), Path.Combine(next, "shaders"), n => n != Table && !n.StartsWith("rays")); Put(next); int failed = 0;
            Parallel.ForEach(seers, new() { MaxDegreeOfParallelism = waits == null ? Math.Max(2, Environment.ProcessorCount / 2) : -1 }, s =>
            {
                if (Native.ara_compile(Path.Combine(next, "shaders", s.file + ".hlsl"), s.a, s.b, s.pixel ? 1 : 0, s.model, Path.Combine(next, "spirv", Compiled(s) + ".cso")) == 0) Interlocked.Increment(ref failed);
            });
            if (failed > 0) { File.WriteAllText(wrong, want); if (waits != null) Log.Error($"{failed} shaders for reflections and bounced light do not compile with the surfaces of this game"); return; }
            File.WriteAllText(done, want);
        }
        if (waits != null) Finish();
    }
    /// <summary>Start this program a second time, from a copy, so that the game can be built again meanwhile. It ends by itself.</summary>
    static void Another(string cache)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(cache, "next")); using (new FileStream(Path.Combine(cache, "next", "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) { } // nobody does it yet
            string here = AppContext.BaseDirectory, copy = Path.Combine(cache, "bin"), program = Path.GetFileName(Environment.ProcessPath!);
            if (!File.Exists(Path.Combine(here, program))) return;
            Mirror(here, copy, n => !n.Contains(Path.DirectorySeparatorChar) && !n.EndsWith(".xml") && !n.EndsWith(".pdb"));
            // Its output goes nowhere, and on Windows not through handles of ours: whoever started this game would wait for them
            var start = new ProcessStartInfo(Path.Combine(copy, program), ["--rays"]) { WorkingDirectory = cache, UseShellExecute = OperatingSystem.IsWindows(), WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = true };
            if (!OperatingSystem.IsWindows()) start.RedirectStandardOutput = start.RedirectStandardError = start.RedirectStandardInput = true;
            Process.Start(start)?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { } // somebody else is at it, or it has to wait for the next start
    }

    /// <summary>Fills an export with every compiled shader the game can use, so players never wait for or need a compiler.</summary>
    internal static int Cook(string to)
    {
        waits?.Invoke(); int failed = Native.ara_cook();
        var from = Path.Combine(cacheRoot != "" ? cacheRoot : App.EngineRoot, "spirv");
        Directory.CreateDirectory(Path.Combine(to, "spirv")); int count = 0;
        foreach (var file in Directory.EnumerateFiles(from, "*.cso", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(from, file); var own = Path.GetFileNameWithoutExtension(file).Split('-');
            if (own.Length > 1 && !entries.Exists(e => e.Compiled == own[1])) continue; // a surface that is gone
            var target = Path.Combine(to, "spirv", name); Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(file, target, true); ++count;
        }
        File.WriteAllLines(Path.Combine(to, "surfaces.txt"), entries.Select(e => $"{e.Name}\t{e.Include}\t{e.Traits}"));
        if (failed > 0) Log.Error($"{failed} shaders do not compile"); else Log.Info($"{count} shaders ready");
        return failed > 0 ? 1 : 0;
    }
    sealed record Entry(string Name, string Include, string? Source, int Traits)
    {
        /// <summary>What its compiled shaders are called. A game may have a Marble of its own beside that of the engine.</summary>
        public string Compiled => Include.StartsWith("game/") ? "game_" + Name : Name;
        public DateTime Time = Source != null ? File.GetLastWriteTimeUtc(Source) : default;
    }
    static readonly List<Entry> entries = [];
    static string cacheRoot = "";
    /// <summary>1 moves points, 2 keeps a map, 4 only glows: see ara_surface</summary>
    static int Traits(string code) => (code.Contains("void Vertex(") && !code.Contains("void Vertex(inout AraVertex v) {}") ? 1 : 0) | (code.Contains("float4 Keep(") && !code.Contains("float4 Keep(float3 way) { return 0; }") ? 2 : 0) | (code.Contains("s.color = 0;") ? 4 : 0);
    internal static void Register() { for (int i = 0; i < entries.Count; ++i) Native.ara_surface(i + 1, entries[i].Compiled, entries[i].Include, entries[i].Traits); }
    static double nextLook;
    /// <summary>Saving a file in Shaders/ changes the running game.</summary>
    internal static void Watch()
    {
        double now = Environment.TickCount64 / 1000.0;
        if (now < nextLook) return;
        nextLook = now + .5;
        for (int i = 0; i < entries.Count; ++i)
        {
            if (entries[i] is not { Source: { } source } e || !File.Exists(source)) continue;
            var time = File.GetLastWriteTimeUtc(source);
            if (time == e.Time) continue;
            e.Time = time;
            var code = Complete(File.ReadAllText(source));
            Write(Path.Combine(cacheRoot, "shaders", e.Include), System.Text.Encoding.UTF8.GetBytes(code));
            entries[i] = e with { Traits = Traits(code) };
            entries[i].Time = time;
            Native.ara_surface(i + 1, e.Name, e.Include, Traits(code));
            Native.ara_surface_reload(i + 1);
            Log.Info($"Reloading {e.Name}");
        }
    }
    /// <summary>A file may define only some of the functions.</summary>
    static string Complete(string code)
    {
        if (!code.Contains("void Surface(")) code += "\nvoid Surface(inout AraSurface s) {}\n";
        if (!code.Contains("void Vertex(")) code += "\nvoid Vertex(inout AraVertex v) {}\n";
        return code.Contains("float4 Keep(") ? code : code + "\nfloat4 Keep(float3 way) { return 0; }\n";
    }
    static void Write(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); // another copy of the game may be writing the same
        for (int tries = 0; ; ++tries) try { if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(data)) File.WriteAllBytes(path, data); break; } catch (IOException) when (tries < 50) { Thread.Sleep(20); }
    }
    /// <summary>newer: leave what is there unless the other is newer, instead of making both the same.</summary>
    static void Mirror(string from, string to, Func<string, bool> which, bool newer = false)
    {
        foreach (var source in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(from, source); if (!which(name)) continue;
            FileInfo target = new(Path.Combine(to, name)), info = new(source);
            if (target.Exists && (newer ? target.LastWriteTimeUtc >= info.LastWriteTimeUtc : target.Length == info.Length && target.LastWriteTimeUtc == info.LastWriteTimeUtc)) continue;
            Replace(source, target.FullName, info.LastWriteTimeUtc);
        }
    }
    /// <summary>Copy a file so that nobody ever sees half of it. Another copy of the game may be doing the same.</summary>
    static void Replace(string from, string to, DateTime time)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!); var part = $"{to}.{Environment.ProcessId}";
        for (int tries = 0; ; ++tries) try { File.Copy(from, part, true); File.SetLastWriteTimeUtc(part, time); File.Move(part, to, true); break; } catch (Exception e) when (e is IOException or UnauthorizedAccessException && tries < 50) { Thread.Sleep(20); }
    }
}
