using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace Ara;

/// <summary>
/// Keeps what a player did, so that the same can be seen again. Every game in a window writes its input to last.play: in the .ara folder of the project, or beside the saves of a shipped game.
/// --replay last plays it again, in a window or for pictures, films and sound: "--replay last --shot a.png --at 63", and "--at -5" is five seconds before its end.
/// </summary>
static unsafe class Recording
{
    /// <summary>What else a game depends on: how it was started, the numbers its chance began with, and what was saved before.</summary>
    sealed record Head(string Title, string Build, DateTime At, ulong Seed, int Width, int Height, string[] Arguments, string? Scene, string[] Do, string[] Set, string? Command, string Language, Dictionary<string, string> Saves);
    const int Mark = 0x59414c50, Check = 60; static readonly int words = sizeof(AraInput) / 8;
    static string Build => App.Game.ManifestModule.ModuleVersionId.ToString();
    static string Last => App.Shipped ? Path.Combine(App.Home, "last.play") : Path.Combine(App.Root, ".ara", "last.play");
    static string Saved => Path.Combine(App.DataRoot, "saves");

    // ---- writing
    static BinaryWriter? to; static DeflateStream? packed; static ulong[] old = []; static int frame; static Dictionary<string, string> saves = [];
    /// <summary>Before the game starts, because it may write its saves at once.</summary>
    internal static void Prepare() => saves = Directory.Exists(Saved) ? Directory.GetFiles(Saved, "*.json", SearchOption.AllDirectories).Where(f => new FileInfo(f).Length < 4 << 20).ToDictionary(f => Path.GetRelativePath(Saved, f), File.ReadAllText) : [];
    internal static void Begin(ulong seed, App.Options o)
    {
        try
        {
            if (File.Exists(Last)) File.Move(Last, Path.ChangeExtension(Last, ".before"), true);
            var file = new FileStream(Last, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); to = new(packed = new(file, CompressionLevel.Fastest)); old = new ulong[words]; frame = 0;
            to.Write(Mark); to.Write(JsonSerializer.Serialize(new Head(App.Title, Build, DateTime.UtcNow, seed, App.Width, App.Height, [.. App.Arguments], o.Scene, [.. o.Do], [.. o.Overrides], o.Command, Settings.Now.Language, saves))); saves = [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { to = null; } // nobody has to know
    }
    internal static void Add(AraInput* s, float dt)
    {
        if (to == null) return;
        try
        {
            var now = new ReadOnlySpan<ulong>(s, words); int changed = 0; for (int i = 0; i < words; ++i) if (now[i] != old[i]) ++changed;
            to.Write(dt); if (frame++ % Check == 0) to.Write(State()); to.Write((ushort)changed); for (int i = 0; i < words; ++i) if (now[i] != old[i]) { to.Write((ushort)i); to.Write(old[i] = now[i]); }
            if (frame % 120 == 0) packed!.Flush(); // so it can be looked at while the game runs, or after it crashed
        }
        catch (IOException) { to = null; }
    }
    internal static void End() { try { to?.Dispose(); } catch (IOException) { } to = null; }

    // ---- playing it again
    static BinaryReader? from; static Head? head; static AraInput input; static double length, passed; static string path = "";
    /// <summary>The player's input comes from a file.</summary>
    internal static bool On => from != null;
    internal static ulong Seed => (head ?? throw new InvalidOperationException("Nothing is replayed")).Seed;
    internal static double Left => On ? length - passed : 0; internal static double Passed => passed;
    static BinaryReader Read(out Head h)
    {
        var r = new BinaryReader(new DeflateStream(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), CompressionMode.Decompress));
        if (r.ReadInt32() != Mark) throw new InvalidDataException(); h = JsonSerializer.Deserialize<Head>(r.ReadString())!; return r;
    }
    internal static bool Open(string name, App.Options o)
    {
        path = name == "last" ? Last : name == "before" ? Path.ChangeExtension(Last, ".before") : Path.GetFullPath(name);
        if (!File.Exists(path)) { Log.Error($"There is no recording {path}. A game that runs in a window makes one: ara run"); return false; }
        length = passed = frame = 0; input = default; astray = false;
        try
        {
            using (var r = Read(out _)) try { while (true) { length += r.ReadSingle(); if (frame++ % Check == 0) r.ReadUInt32(); for (int n = r.ReadUInt16(); n > 0; --n) { r.ReadUInt16(); r.ReadUInt64(); } } } catch (EndOfStreamException) { }
            from = Read(out head); frame = 0;
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or JsonException) { Log.Error($"{path} is not a recording"); return false; }
        if (App.Arguments.Count == 0) App.Arguments.AddRange(head.Arguments);
        if (o.Width == 0) (o.Width, o.Height) = (head.Width, head.Height); o.Scene ??= head.Scene; if (o.Do.Count == 0) o.Do.AddRange(head.Do); o.Overrides.InsertRange(0, head.Set); o.Command ??= head.Command; o.Language ??= head.Language;
        foreach (var (file, text) in head.Saves) { var full = Path.GetFullPath(Path.Combine(Saved, file)); if (!full.StartsWith(Path.GetFullPath(Saved))) continue; Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllText(full, text); }
        Log.Info($"Replaying {length:0.0} s of {head.Title}, played {head.At.ToLocalTime():yyyy-MM-dd HH:mm}"); return true;
    }
    /// <summary>The input of the next frame, and how long that frame took. When the recording is over the game goes on by itself, or in the hands of whoever sits there.</summary>
    internal static AraInput* Next(AraInput* real, ref float dt)
    {
        try
        {
            dt = from!.ReadSingle(); if (frame++ % Check == 0 && from.ReadUInt32() is var then && then != State() && !astray) { astray = true; Log.Warn($"From {Time.Now:0} s on this is not what was played{(head!.Build != Build ? ": the code is another now" : ". Something in the game depends on more than its input: System.Random, the clock, the network")}"); }
            fixed (AraInput* s = &input) { for (int n = from.ReadUInt16(); n > 0; --n) { int i = from.ReadUInt16(); ((ulong*)s)[i] = from.ReadUInt64(); } if (!App.Headless && real->closed != 0) s->closed = 1; else s->closed = 0; }
            passed += dt; return Kept(real);
        }
        catch (EndOfStreamException) { Stop(); Log.Info($"The recording ends at {Time.Now:0.0} s"); return real; }
    }
    static bool astray; static AraInput* kept;
    /// <summary>The window may have another size now: the pointer goes to the same place in it.</summary>
    static AraInput* Kept(AraInput* real)
    {
        if (kept == null) kept = (AraInput*)NativeMemory.Alloc((nuint)sizeof(AraInput)); *kept = input; if (real->width <= 0 || input.width <= 0) return kept;
        kept->mouse *= new Vector2((float)real->width / input.width, (float)real->height / input.height); (kept->width, kept->height) = (real->width, real->height); return kept;
    }
    /// <summary>Somebody else takes over.</summary>
    internal static void Stop() { from?.Dispose(); from = null; }
    /// <summary>One number for where everything that moves is, to notice when a replay goes another way.</summary>
    static uint State()
    {
        uint h = 2166136261; void Take(Vector3 p) { h = (h ^ (uint)(int)MathF.Round(p.X * 50)) * 16777619; h = (h ^ (uint)(int)MathF.Round(p.Y * 50)) * 16777619; h = (h ^ (uint)(int)MathF.Round(p.Z * 50)) * 16777619; }
        foreach (var c in World.All<Character>()) Take(c.Node.LocalPosition); int left = 400; foreach (var b in World.All<Body>()) if (b.Kind == BodyKind.Dynamic && --left >= 0) Take(b.Node.LocalPosition); return h;
    }
}
