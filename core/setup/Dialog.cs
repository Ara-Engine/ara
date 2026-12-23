using System.Runtime.InteropServices;
using System.Text;
namespace Ara.Setup;

/// <summary>The dialogs Windows itself has: a question with buttons, and one with a progress bar.</summary>
static unsafe partial class Dialog
{
    /// <summary>Returns which button was pressed, or -1 when it was closed.</summary>
    public static int Show(string title, string text, string[] buttons) { bool unused = false; return Show(title, text, buttons, ref unused, null); }
    public static int Show(string title, string text, string[] buttons, ref bool check, string? label) => Open(title, text, buttons, ref check, label, 0, null);

    /// <summary>Do work while a bar shows how far it is. Returns nothing when all went well, an empty text when it was cancelled, or what went wrong.</summary>
    public static string? Progress(string title, Action<CancellationToken> work, Func<Exception, bool> known)
    {
        using var stop = new CancellationTokenSource(); var heard = new Heard(); var usual = Console.Out; string? trouble = null; bool unused = false;
        Console.SetOut(heard);
        var task = Task.Run(() => { try { work(stop.Token); } catch (OperationCanceledException) { trouble = ""; } catch (Exception e) when (known(e)) { trouble = e.Message; } });
        Open(title, "Starting", ["Cancel"], ref unused, null, 0x200 | 0x800, (window, message, value) =>
        {
            if (message == 2 && !task.IsCompleted) { stop.Cancel(); return 1; } // stays open until the work has really ended
            if (message != 4) return 0;
            if (task.IsCompleted) { SendMessageW(window, 0x466, 100, 0); return 0; }
            fixed (char* t = heard.Line) SendMessageW(window, 0x472, 0, (nint)t); SendMessageW(window, 0x46A, heard.Percent, 0);
            return 0;
        });
        task.Wait(); Console.SetOut(usual); return trouble;
    }
    sealed class Heard : TextWriter
    {
        public volatile string Line = "Starting"; public volatile int Percent;
        public override Encoding Encoding => Encoding.UTF8;
        public override void WriteLine(string? value)
        {
            if (value == null) return;
            var i = value.IndexOf(" %"); if (i > 0 && int.TryParse(value[(value.LastIndexOf(' ', i - 1) + 1)..i], out var n)) Percent = n;
            Line = value;
        }
    }

    delegate int Heed(nint window, uint message, nint value);
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Button { public int Id; public char* Text; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Config
    {
        public uint Size; public nint Parent, Instance; public uint Flags, Common; public char* Title; public nint Icon; public char* Main, Content; public uint Count; public Button* Buttons; public int Default;
        public uint Radios; public void* Radio; public int DefaultRadio; public char* Check, More, MoreOpen, MoreClosed; public nint FootIcon; public char* Foot; public delegate* unmanaged<nint, uint, nint, nint, nint, int> Callback; public nint Data; public uint Width;
    }
    static Heed? heed;
    [UnmanagedCallersOnly] static int Called(nint window, uint message, nint value, nint more, nint data) => heed?.Invoke(window, message, value) ?? 0;

    static int Open(string title, string text, string[] buttons, ref bool check, string? label, uint flags, Heed? listen)
    {
        const int first = 100; var hold = new List<nint>(); char* Text(string? s) { if (s == null) return null; var p = Marshal.StringToHGlobalUni(s); hold.Add(p); return (char*)p; }
        var all = stackalloc Button[buttons.Length]; for (int i = 0; i < buttons.Length; ++i) all[i] = new() { Id = first + i, Text = Text(buttons[i]) };
        var instance = GetModuleHandleW(null);
        var c = new Config { Size = (uint)sizeof(Config), Instance = instance, Flags = flags | 0x2 | 0x8 | (check ? 0x100u : 0), Title = Text("Ara"), Icon = LoadIconW(instance, 32512), Main = Text(title), Content = Text(text), Count = (uint)buttons.Length, Buttons = all, Default = first, Check = Text(label), Callback = &Called, Width = 260 };
        heed = listen; int pressed, ticked, code = TaskDialogIndirect(&c, &pressed, null, &ticked); foreach (var p in hold) Marshal.FreeHGlobal(p);
        if (code != 0) throw new System.ComponentModel.Win32Exception(code);
        check = ticked != 0; return pressed >= first ? pressed - first : -1;
    }

    /// <summary>Let running programs know that a setting changed.</summary>
    public static void Tell(string what) { nint result; fixed (char* w = what) SendMessageTimeoutW(0xffff, 0x1A, 0, (nint)w, 2, 2000, &result); }

    [LibraryImport("comctl32")] private static partial int TaskDialogIndirect(Config* config, int* button, int* radio, int* check);
    [LibraryImport("user32")] private static partial nint SendMessageW(nint window, uint message, nint a, nint b);
    [LibraryImport("user32")] private static partial nint SendMessageTimeoutW(nint window, uint message, nint a, nint b, uint flags, uint wait, nint* result);
    [LibraryImport("user32")] private static partial nint LoadIconW(nint instance, nint name);
    [LibraryImport("kernel32")] private static partial nint GetModuleHandleW(char* name);
}

/// <summary>Writes the files behind icons on the desktop and in the start menu.</summary>
static unsafe partial class Shortcut
{
    public static void Make(string file, string program, string about)
    {
        static void Check(int code) { if (code < 0) throw new System.ComponentModel.Win32Exception(code, "The shortcut could not be made"); }
        Guid link = new("00021401-0000-0000-C000-000000000046"), shell = new("000214F9-0000-0000-C000-000000000046"), save = new("0000010b-0000-0000-C000-000000000046"); void* p, s;
        CoInitializeEx(0, 2); Check(CoCreateInstance(&link, 0, 1, &shell, &p)); var calls = *(void***)p;
        // IShellLinkW by position: 7 SetDescription, 9 SetWorkingDirectory, 20 SetPath. IPersistFile: 6 Save.
        fixed (char* t = program) Check(((delegate* unmanaged<void*, char*, int>)calls[20])(p, t));
        fixed (char* t = Path.GetDirectoryName(program)) Check(((delegate* unmanaged<void*, char*, int>)calls[9])(p, t));
        fixed (char* t = about) Check(((delegate* unmanaged<void*, char*, int>)calls[7])(p, t));
        Check(((delegate* unmanaged<void*, Guid*, void**, int>)calls[0])(p, &save, &s));
        fixed (char* t = file) Check(((delegate* unmanaged<void*, char*, int, int>)(*(void***)s)[6])(s, t, 1));
        ((delegate* unmanaged<void*, uint>)(*(void***)s)[2])(s); ((delegate* unmanaged<void*, uint>)calls[2])(p);
    }
    [LibraryImport("ole32")] private static partial int CoInitializeEx(nint reserved, uint kind);
    [LibraryImport("ole32")] private static partial int CoCreateInstance(Guid* kind, nint outer, uint context, Guid* shape, void** result);
}
