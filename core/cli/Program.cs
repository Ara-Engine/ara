using System.Text;
namespace Ara.Tool;

static class Program
{
    const string Help = """
        Ara

          ara new NAME [--from EXAMPLE]     start a game in a new folder
          ara edit [GAME]                   open it in the editor
          ara run  [GAME]                   play it
          ara build [GAME]                  only compile it, and say what is wrong
          ara shot [GAME] OUT.png           save a picture    --at 2, or --at 1,2.5,4 for several   --size 1920x1080
                                            --at 1..3 is nine moments on one picture, --sheet puts several times on one too
          ara film [GAME] OUT.mp4           save a film with sound    --at 0   --seconds 10   --fps 60   --size 1920x1080
          ara hear [GAME] OUT.wav           what it sounds like: the sound, a picture of it, what was played when, and how loud    --at 0   --seconds 10
          ara check [GAME] [OUT.png]        look for what is wrong: things twice in one place, flickering, in the air, under the ground, without a body, missing files,
                                            texts that are cut or lie on each other. OUT.png shows each one    --at 3   --do METHOD   --scene FILE
          ara frame [GAME] [OUT.png]        take one picture apart: every pass of the renderer with its time, triangles, how often it drew over a pixel and what it wrote.
                                            OUT.png shows what each one wrote    --at 3   --pass 77 one of them in full   --pixel 960,540 what that pixel shows, which lamps
                                            reach it, and what every pass did to it: why something is dark, flickers or is slow
          ara test [GAME] [FILTER]          run its [Test] methods, with a filter such as Door,Lamp only those
          ara pack [GAME]                   make a folder and a zip that run on any PC    --for linux|windows   --to FOLDER
          ara guide [TOPIC]                 how to make games with it: the idea and a list of topics, or all about one, such as ara guide sea
          ara api WORDS                     exact names of types and methods, such as ara api Vehicle or ara api spawn particles
          ara find [WORDS] [OUT.png]        search free models: props, plants, rocks, furniture, people of every trade, animals. With OUT.png also what they look like
                                            ara find surface WORDS searches 870 scanned surfaces: brick, planks, moss, asphalt, leather, denim
          ara get [GAME] NAME...            add some of them to a game    --detail 1k|2k|4k   (textures: 1k for models and 2k for surfaces unless told otherwise)
          ara surface [GAME] PHOTO NAME [OUT.png]   grow a surface without seams or repeats from one photo of it, with its relief and gloss
                                            --metres 2 (what the photo shows across)   --size 2048   --seed 1   --relief .02 (metres deep)   --rough .8   --even .8 (evens out its light)
          ara sounds [WORDS]                the sounds that come with the engine and what they are, such as ara sounds sword
          ara show [GAME] MODEL [OUT.png]   a model from four sides, its size, parts, materials and movements. MODEL is a file or an engine figure such as knight,
                                            or a surface: Surfaces/NAME, or one of the engine's such as cobbles
          ara games                         list the examples
          ara mcp                           the engine as tools for an AI agent: claude mcp add ara -- ara mcp
          ara engine [get [VERSION|FILE]]   the engines on this computer, and more of them
          ara upgrade [GAME]                move a game to this engine
          ara setup                         get what is missing on this computer

        GAME is a folder with a .csproj, the name of an example, or nothing for the current folder. Anything after it goes to the game.
          --input "W@0-3,Space@1.2,Mouse=4:0@1-2"   scripted input: keys, buttons and mouse with the seconds they are held
          --input "Click=Play@1"            the button with that name, or Click=960:540@1 a place on a screen 1080 units high. Double= clicks twice
          --input "At=960:540@1-1.5,Wheel=-1@2,Type=Ada@3"   the pointer glides there, the wheel, typing
          --replay last --at -5             what was played last in a window, five seconds before its end: for pictures, films, sound and in a window. Or a file last.play
          --eye 0,+20,-40,25,0,60           look from x,y,z with pitch,yaw,fov instead of the game's camera; +20 is above the ground there
          --look Robot                      a picture of one thing: a node, a component or x,y,z. With --eye x,y,z from there
          --bare                            without the interface
          --do Night.Dawn                   call a static method of the game first, one that brings it to the moment you want to see
          --command "speed .5; god"         lines for the console of the game, which the key left of 1 opens too. help lists what there is
          --set Weather.Rain=1 --set Picture.Exposure=1.4 --set Robot.Speed=4   --scene Assets/Level.scene
          --quality low|medium|high|ultra   (a window chooses by itself, pictures and films use high)
          --language ar                     the game in another language
          --stats                           times per pass      --sketch  what the code draws with Sketch      --flaws   pixels that are not a number, and black holes
          --buffer colours|normals|roughness|metal|light   the same picture once more with only that, also ao, gi, shadow, reflections, velocity, depth, hdr
          --truth [PATHS]                   the same moment beside it as a path tracer lights it, which takes a minute: what light does in truth, how far the game's picture
                                            is from that, and where. For whoever judges light, materials or a change to the renderer
          --noise                           plays the moment twice with other random numbers: how much grain and flicker the light leaves in the picture, and where. With --at
                                            while something moves. --seed N alone takes other numbers, --settle N lets N more pictures pass before the moment is saved
          --saves                           pictures and tests start without saved progress and settings; this uses the player's own
          --fullscreen  --no-vsync  --no-audio  --validate
        An option nobody knows is an error. Words for the game itself have no dashes, or come after a lone --.
        """;

    const string Handed = "ARA_HANDED_OVER";
    /// <summary>Let the command line of another engine do it. It never hands over again: two that each take the other for the right one would go on forever.</summary>
    static int HandOver(string tool, string[] args)
    {
        if (handed) throw new Stop($"Another Ara handed this over to the one in {(Engine.Root == "" ? AppContext.BaseDirectory : Engine.Root)}, which would hand it on to {tool}. Please report this");
        Environment.SetEnvironmentVariable(Handed, "1"); return Shell.Run(tool, args);
    }
    static bool handed;

    static int Main(string[] args)
    {
        handed = Environment.GetEnvironmentVariable(Handed) != null; Environment.SetEnvironmentVariable(Handed, null); // not for what this one starts
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0 || args[0] is "help" or "-h" or "--help") { Console.WriteLine(Help); return 0; }
        var rest = args[1..].ToList(); if (rest.TakeWhile(a => a != "--").Any(a => a is "--help" or "-h")) { Console.WriteLine(About(args[0])); return 0; }
        Dotnet.Beside = Engine.Root;
        try
        {
            if (Engine.Root == "" && args[0] is not ("engine" or "setup")) return HandOver(Book.Installs.FirstOrDefault()?.Tool ?? throw new Stop("There is no engine on this computer yet. Run: ara setup"), args);
            // A game that belongs to another engine is that engine's work.
            if (args[0] is "edit" or "run" or "build" or "shot" or "film" or "hear" or "check" or "frame" or "test" or "pack" && Game.Elsewhere(rest) is { } other) return HandOver(other, args);
            switch (args[0])
            {
                case "new": Game.New(rest); break;
                case "edit": return Game.Take(rest).Remember().Play(["--edit", .. rest]);
                case "run": return Game.Take(rest).Play(rest);
                case "build": Game.Take(rest).Build(); Console.WriteLine("It compiles"); break;
                case "test": return Game.Take(rest).Play(["--test", .. rest]);
                case "shot": return Picture(rest, "--shot", ".png", ".jpg");
                case "film": return Picture(rest, "--film", ".mp4", ".webm");
                case "hear": return Picture(rest, "--hear", ".wav");
                case "check": var seen = rest.Find(a => a.EndsWith(".png") || a.EndsWith(".jpg")); if (seen != null) rest.Remove(seen); return Game.Take(rest).Play(["--check", .. seen != null ? [Path.GetFullPath(seen)] : Array.Empty<string>(), .. rest]);
                case "frame": var sheet = rest.Find(a => a.EndsWith(".png") || a.EndsWith(".jpg")); if (sheet != null) rest.Remove(sheet); return Game.Take(rest).Play(["--frame", .. sheet != null ? [Path.GetFullPath(sheet)] : Array.Empty<string>(), .. rest]);
                case "pack": Pack.Run(rest); break;
                case "find": var wall = rest.Find(a => a.EndsWith(".png") || a.EndsWith(".jpg")); if (wall != null) rest.Remove(wall); var found = Models.Find(rest); if (wall != null) Models.Wall(found, Path.GetFullPath(wall)); break;
                case "get": Models.Get(rest); break;
                case "show": return Shown(rest, Models.Show);
                case "surface": return Shown(rest, Models.Grow);
                case "guide": Console.WriteLine(Manual.Guide(string.Join(' ', rest), Engine.Core)); break;
                case "api": Console.WriteLine(rest.Count > 0 ? Manual.Api(string.Join(' ', rest), Engine.Core).TrimEnd() : "Give a type or some words: ara api Vehicle, ara api spawn particles"); break;
                case "sounds": Console.WriteLine(Manual.Sounds(string.Join(' ', rest), Path.Combine(Engine.Built, "assets", "sounds"))); break;
                case "games": foreach (var e in Game.Examples) Console.WriteLine($"  {e.Name,-12}{e.About}"); break;
                case "mcp": return new Mcp().Serve();
                case "engine": Engine.Command(rest); break;
                case "upgrade": Game.Take(rest).Upgrade(); break;
                case "setup": return Engine.Setup();
                case "version" or "--version": Console.WriteLine(Engine.Version); break;
                default: throw new Stop($"No command {args[0]}. See: ara help");
            }
            return 0;
        }
        catch (Stop e) { Console.Error.WriteLine(e.Message); return 1; }
        catch (HttpRequestException e) { Console.Error.WriteLine($"No answer from the network: {e.Message}"); return 1; }
    }

    /// <summary>The lines about one command, or all of them.</summary>
    static string About(string command)
    {
        var lines = Help.Split('\n').ToList(); int first = lines.FindIndex(l => l.StartsWith($"  ara {command} ")); if (first < 0) return Help;
        int end = lines.FindIndex(first + 1, l => l.StartsWith("  ara ") || l.Trim() == ""); return string.Join('\n', lines[first..end].Select(l => l[2..])) + "\n\nAll commands and options: ara help";
    }
    static int Shown(List<string> args, Func<List<string>, string, (int, string)> make)
    {
        var photo = make == Models.Grow ? args.Find(File.Exists) : null; var file = args.FindLast(a => (a.EndsWith(".png") || a.EndsWith(".jpg")) && a != photo); if (file != null) args.Remove(file); file = Path.GetFullPath(file ?? Path.Combine(Path.GetTempPath(), "ara-model.png"));
        var (code, text) = make(args, file); Console.WriteLine(Mcp.Clean(text)); if (code == 0) Console.WriteLine($"Picture: {file}");
        return code;
    }
    /// <summary>shot and film take the output file by its ending, wherever it stands.</summary>
    static int Picture(List<string> args, string option, params string[] ends)
    {
        var file = args.Find(a => ends.Any(e => a.EndsWith(e, StringComparison.OrdinalIgnoreCase))); if (file != null) args.Remove(file);
        var full = Path.GetFullPath(file ?? Path.Combine(Path.GetTempPath(), $"ara-{option.TrimStart('-')}{ends[0]}"));
        if (file == null) Console.WriteLine($"No name was given, so it goes to {full}");
        return Game.Take(args).Play([option, full, .. args]);
    }

    /// <summary>Take "--name value" out of the arguments.</summary>
    public static string? Option(this List<string> args, string name)
    {
        int i = args.IndexOf(name);
        if (i < 0) return null;
        if (i + 1 >= args.Count) throw new Stop($"{name} needs a value");
        var value = args[i + 1]; args.RemoveRange(i, 2);
        return value;
    }
}
