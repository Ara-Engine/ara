namespace Ara;

/// <summary>Keys by position on the keyboard, so WASD is in the same place on every layout.</summary>
public enum Key
{
    None = 0,
    A = 4, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D1 = 30, D2, D3, D4, D5, D6, D7, D8, D9, D0,
    Enter = 40, Escape, Backspace, Tab, Space, Minus, Equals, LeftBracket, RightBracket, Backslash,
    Semicolon = 51, Quote, Backquote, Comma, Period, Slash, CapsLock,
    F1 = 58, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    PrintScreen = 70, ScrollLock, Pause, Insert, Home, PageUp, Delete, End, PageDown, Right, Left, Down, Up,
    NumLock, NumDivide, NumMultiply, NumMinus, NumPlus, NumEnter, Num1, Num2, Num3, Num4, Num5, Num6, Num7, Num8, Num9, Num0, NumPeriod,
    LeftCtrl = 224, LeftShift, LeftAlt, LeftSuper, RightCtrl, RightShift, RightAlt, RightSuper,
    // Mouse buttons share the enum so that every binding takes one type.
    Mouse1 = 600, Mouse2, Mouse3, Mouse4, Mouse5
}
/// <summary>Gamepad buttons, named after an Xbox pad.</summary>
public enum Pad { A, B, X, Y, Back, Guide, Start, LeftStick, RightStick, LeftShoulder, RightShoulder, Up, Down, Left, Right, LeftTrigger = 40, RightTrigger }

/// <summary>Keyboard, mouse and gamepads. Pressed and Released are true once, in ticks and in frames alike.</summary>
public static unsafe class Input
{
    const int Count = 608;
    static readonly bool[] down = new bool[Count], held = new bool[Count], frameOld = new bool[Count], tickOld = new bool[Count];
    static readonly int[] frameTaps = new int[Count], tickTaps = new int[Count];
    struct Controller { public bool connected; public uint buttons, frameOld, tickOld; public Vector2 left, right, triggers; }
    static readonly Controller[] pads = new Controller[4];
    static bool InTick => World.phase == World.Phase.Tick;

    public static Vector2 Mouse { get; private set; }
    /// <summary>Mouse travel in pixels since the last frame.</summary>
    public static Vector2 MouseDelta { get => Muted ? default : field; private set; }
    public static Vector2 Wheel { get => Muted ? default : field; private set; }
    /// <summary>Characters typed this frame.</summary>
    public static string Typed { get; private set; } = "";
    /// <summary>What an input method for Chinese, Japanese or Korean is still working on. It becomes Typed once the player accepts it.</summary>
    public static string Composing { get; private set; } = "";
    public static bool Focused { get; private set; } = true;
    /// <summary>True while an interface element uses the mouse, so the game should not.</summary>
    public static bool MouseTaken { get; internal set; }
    public static bool KeysTaken { get; internal set; }
    /// <summary>True after a gamepad was used last, false after keyboard or mouse. For button prompts.</summary>
    public static bool UsingPad { get; private set; }

    /// <summary>The console or a free camera has the keys, so the game gets none.</summary>
    internal static bool Muted;
    public static bool Down(Key k) => !Muted && down[(int)k];
    public static bool Pressed(Key k) => !Muted && (InTick ? tickTaps : frameTaps)[(int)k] > 0;
    public static bool Released(Key k) => !Muted && !down[(int)k] && (InTick ? tickOld[(int)k] || tickTaps[(int)k] > 0 : frameOld[(int)k]);
    static uint Bit(Pad b) => 1u << (int)b;
    static bool Trigger(in Controller c, Pad b) => (b == Pad.LeftTrigger ? c.triggers.X : c.triggers.Y) > .5f;
    static uint Buttons(in Controller c) => c.buttons | (Trigger(c, Pad.LeftTrigger) ? 1u << 24 : 0) | (Trigger(c, Pad.RightTrigger) ? 1u << 25 : 0);
    static uint Code(Pad b) => b >= Pad.LeftTrigger ? 1u << (24 + (b - Pad.LeftTrigger)) : Bit(b);
    public static bool Down(Pad b, int player = 0) => !Muted && (Buttons(pads[player]) & Code(b)) != 0;
    public static bool Pressed(Pad b, int player = 0) => Down(b, player) && ((InTick ? pads[player].tickOld : pads[player].frameOld) & Code(b)) == 0;
    public static bool Released(Pad b, int player = 0) => !Down(b, player) && ((InTick ? pads[player].tickOld : pads[player].frameOld) & Code(b)) != 0;
    public static bool HasPad(int player = 0) => pads[player].connected;
    static Vector2 Dead(Vector2 v) { float l = v.Length(); return l < .14f ? default : v / l * MathF.Min(1, (l - .14f) / .82f); }
    public static Vector2 LeftStick(int player = 0) => Muted ? default : Dead(pads[player].left);
    public static Vector2 RightStick(int player = 0) => Muted ? default : Dead(pads[player].right);
    /// <summary>Left and right trigger, 0 to 1.</summary>
    public static Vector2 Triggers(int player = 0) => pads[player].triggers;
    public static void Rumble(float low, float high, float seconds, int player = 0) => Native.ara_rumble(player, low, high, seconds);

    // ---- named controls. Games ask for "jump", players decide what that is.
    sealed class Binding { public Key[] keys = []; public Pad[] pads = []; public bool used; }
    static readonly Dictionary<string, Binding> actions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Forward"] = new() { keys = [Key.W, Key.Up] }, ["Back"] = new() { keys = [Key.S, Key.Down] }, ["Left"] = new() { keys = [Key.A, Key.Left] }, ["Right"] = new() { keys = [Key.D, Key.Right] },
        ["Jump"] = new() { keys = [Key.Space], pads = [Pad.A] }, ["Run"] = new() { keys = [Key.LeftShift], pads = [Pad.LeftStick] }, ["Crouch"] = new() { keys = [Key.LeftCtrl, Key.C], pads = [Pad.B] }
    };
    /// <summary>Give a control its keys. The ones for moving, "Forward", "Back", "Left", "Right", "Jump", "Run" and "Crouch", exist already.
    /// Players can move every control to another key in the settings.</summary>
    public static void Bind(string action, params Key[] keys) { var b = actions.TryGetValue(action, out var o) ? o : actions[action] = new(); b.keys = keys; b.used = true; }
    public static void Bind(string action, params Pad[] buttons) => (actions.TryGetValue(action, out var b) ? b : actions[action] = new()).pads = buttons;
    /// <summary>Keys and a gamepad button at once: Input.Bind("Reload", Pad.X, Key.R).</summary>
    public static void Bind(string action, Pad button, params Key[] keys) { Bind(action, keys); actions[action].pads = [button]; }
    static Binding Need(string action)
    {
        if (!actions.TryGetValue(action, out var b)) throw new KeyNotFoundException($"No control named {action}. Call Input.Bind(\"{action}\", ...) first");
        b.used = true; return b;
    }
    static Key[] For(string action, Binding b) => Settings.Now.Keys.TryGetValue(action, out var own) ? own : b.keys;
    /// <summary>Names of the controls this game uses.</summary>
    public static IEnumerable<string> Actions => actions.Where(a => a.Value.used).Select(a => a.Key);
    /// <summary>What to press for a control, for prompts: "E", "Left Shift", or the gamepad button while one is in use.</summary>
    public static string Keys(string action)
    {
        var b = Need(action); if (UsingPad && b.pads.Length > 0) return Spaced(b.pads[0].ToString());
        var keys = For(action, b); return keys.Length == 0 ? "" : keys.Length == 1 ? Named(keys[0]) : Language.Say("{0} or {1}", Named(keys[0]), Named(keys[1]));
        static string Named(Key k) => k switch { >= Key.D1 and <= Key.D0 => k.ToString()[1..], Key.Mouse1 => Language.Say("Left mouse"), Key.Mouse2 => Language.Say("Right mouse"), Key.Mouse3 => Language.Say("Middle mouse"), _ => Spaced(k.ToString()) };
    }
    static string Spaced(string name) => string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1]) ? " " + char.ToLowerInvariant(c) : c.ToString()));
    /// <summary>The key or mouse button that went down just now.</summary>
    internal static Key? AnyPressed() { for (int i = 1; i < Count; ++i) if (frameTaps[i] > 0) return (Key)i; return null; }
    static bool Off => Muted || PauseMenu.Showing || Dialogue.Now != null || Film.Showing || Video.Showing;
    public static bool Down(string action) { var b = Need(action); if (Off) return false; foreach (var k in For(action, b)) if (Down(k)) return true; foreach (var p in b.pads) if (Down(p)) return true; return false; }
    public static bool Pressed(string action) { var b = Need(action); if (Off) return false; foreach (var k in For(action, b)) if (Pressed(k)) return true; foreach (var p in b.pads) if (Pressed(p)) return true; return false; }
    public static bool Released(string action) { var b = Need(action); if (Off) return false; foreach (var k in For(action, b)) if (Released(k)) return true; foreach (var p in b.pads) if (Released(p)) return true; return false; }

    /// <summary>-1 to 1 from two keys.</summary>
    public static float Axis(Key negative, Key positive) => (Down(positive) ? 1 : 0) - (Down(negative) ? 1 : 0);
    /// <summary>The moving controls, WASD and arrows unless changed, and the left stick as one direction, never longer than 1.</summary>
    public static Vector2 Move
    {
        get
        {
            if (Off) return default;
            var v = new Vector2((Down("Right") ? 1 : 0) - (Down("Left") ? 1 : 0), (Down("Forward") ? 1 : 0) - (Down("Back") ? 1 : 0)) + LeftStick();
            return v.LengthSquared() > 1 ? Vector2.Normalize(v) : v;
        }
    }
    /// <summary>Look motion in degrees for this frame, from the mouse or the right stick.</summary>
    public static Vector2 Look => Off ? default : (MouseDelta * .1f + RightStick() * new Vector2(1, -1) * 160 * Time.Delta) * new Vector2(1, InvertY ? -1 : 1) * LookSpeed;
    /// <summary>The player's choice, see Settings.</summary>
    public static float LookSpeed { get; set; } = 1;
    public static bool InvertY { get; set; }

    /// <summary>Somebody moved the mouse, pressed something or changed the window since the last look.</summary>
    internal static bool Stirred { get; private set; }
    static (bool, int, int) window;
    internal static void Begin(AraInput* s, float dt)
    {
        // Down and up again within one frame still counts as held for that frame, or nothing would ever be released.
        // Ctrl, Shift and Alt let go in the same frame as a key goes down still belong to that key.
        bool any = false; for (int i = 0; i < 512; ++i) any |= s->taps[i] != 0;
        for (int i = 0; i < 512; ++i)
        {
            bool now = s->keys[i] != 0, combines = any && i is >= (int)Key.LeftCtrl and <= (int)Key.LeftCtrl + 7;
            down[i] = now || s->taps[i] != 0 || combines && held[i]; held[i] = now;
            frameTaps[i] = s->taps[i]; tickTaps[i] += s->taps[i];
        }
        for (int i = 0; i < 5; ++i)
        {
            int k = (int)Key.Mouse1 + i;
            int taps = (int)(s->mouse_taps >> i & 1);
            down[k] = (s->mouse_buttons >> i & 1) != 0 || taps != 0;
            frameTaps[k] = taps; tickTaps[k] += taps;
        }
        if (!App.Headless || Recording.On) Mouse = s->mouse; // a capture's script moves it
        MouseDelta = s->mouse_delta; Wheel = s->wheel;
        var seen = (s->focused != 0, s->width, s->height); Stirred = MouseDelta != default || Wheel != default || s->text[0] != 0 || s->composing[0] != 0 || s->mouse_buttons != 0 || s->closed != 0 || seen != window || down.Contains(true) || frameTaps.Any(t => t > 0); window = seen;
        Typed = System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)s->text) ?? ""; Composing = System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)s->composing) ?? "";
        Focused = s->focused != 0;
        if (MouseDelta != default || frameTaps.Any(t => t > 0)) UsingPad = false;
        for (int i = 0; i < 4; ++i)
        {
            ref var p = ref pads[i];
            var n = s->pads[i];
            p.connected = n.connected != 0; p.buttons = n.buttons; p.left = n.left; p.right = n.right; p.triggers = n.triggers;
            if (n.buttons != 0 || n.left.Length() > .3f || n.right.Length() > .3f || n.triggers.Length() > .3f) UsingPad = true;
        }
        ref var pad = ref pads[0];
        var script = new Scripted.Result { mouse = Mouse, delta = MouseDelta, wheel = Wheel, left = pad.left, right = pad.right, triggers = pad.triggers, buttons = pad.buttons };
        Scripted.Apply(down, frameTaps, tickTaps, ref script);
        (Mouse, MouseDelta, Wheel, pad.left, pad.right, pad.triggers, pad.buttons) = (script.mouse, script.delta, script.wheel, script.left, script.right, script.triggers, script.buttons);
        Typed += script.typed;
    }
    /// <summary>What was pressed has done its work. Nothing else answers to it.</summary>
    internal static void Taken() { Array.Clear(tickTaps); Array.Clear(frameTaps); for (int i = 0; i < 4; ++i) pads[i].tickOld = pads[i].frameOld = Buttons(pads[i]); }
    internal static void EndTick()
    {
        Array.Clear(tickTaps);
        Array.Copy(down, tickOld, Count);
        for (int i = 0; i < 4; ++i) pads[i].tickOld = Buttons(pads[i]);
    }
    internal static void EndFrame()
    {
        Array.Clear(frameTaps);
        Array.Copy(down, frameOld, Count);
        for (int i = 0; i < 4; ++i) pads[i].frameOld = Buttons(pads[i]);
    }
    internal static void Reset() { Array.Clear(tickTaps); Array.Clear(frameTaps); Scripted.Load(null); }
    /// <summary>Play a script as captures and tests do: "W@0-3, Space@1.5, LX=0.5@2-4" holds or taps keys, buttons and sticks at these seconds from now. "Mouse=4:0@1-2" looks around,
    /// "Click=Play@1" clicks the button with that name, "Click=960:540@1" a place in interface units, Double= does it twice, "At=960:540@1-1.5" glides the pointer there, "Wheel=-1@2" scrolls, "Type=hello@3" types.</summary>
    public static void Script(string script) => Scripted.Load(script);
}

/// <summary>
/// Input for captures and tests: "W@0-3, Space@1, Mouse=4:0@2-3, RT=1@0-5". Click=Play@1 clicks the button of that name and Click=960:540@1 a place, Double=Play@1 twice, At=960:540@1-2 glides the pointer to a place of the interface, which is 1080 high
/// (in the editor in pixels), Wheel=1@2 scrolls and Type=hello@3 types.
/// </summary>
static class Scripted
{
    struct Entry { public string name, text; public float from, to; public Vector2 value, begin; public bool tapped; public int step; }
    static readonly List<Entry> entries = [];
    static double offset;
    // An edited scene has no running time, so the editor counts frames.
    static double Now => App.Script;
    /// <summary>Something is still to come, or just happened.</summary>
    public static bool Busy => entries.Count > 0 && Now - offset < last + .3f; static float last;
    public static void Load(string? script)
    {
        entries.Clear(); last = 0;
        offset = Now;
        foreach (var part in (script ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var at = part.Split('@');
            if (at.Length != 2) throw new FormatException($"'{part}' needs a time, such as W@0-3");
            var span = at[1].Split('-');
            float from = float.Parse(span[0]), to = span.Length > 1 ? float.Parse(span[1]) : from + .05f;
            var named = at[0].Split('=', 2);
            named[0] = named[0].ToUpperInvariant() switch { "SHIFT" => "LeftShift", "CTRL" => "LeftCtrl", "ALT" => "LeftAlt", _ => named[0] };
            var value = Vector2.One;
            bool click = named[0].ToUpperInvariant() is "CLICK" or "DOUBLE", text = click || named[0].Equals("type", StringComparison.OrdinalIgnoreCase);
            if (click && span.Length == 1) to = from + 1; // it may still have to appear
            if (named.Length > 1 && !text) { var v = named[1].Split(':'); value = new(float.Parse(v[0]), v.Length > 1 ? float.Parse(v[1]) : 0); }
            if (!Known(named[0])) throw new FormatException($"Unknown input {named[0]}. Keys are named as in Key, such as {string.Join(", ", Enum.GetNames<Key>().Where(k => k[^1] == char.ToUpper(named[0][0]) || named[0].Length > 2 && k.StartsWith(named[0][..3], StringComparison.OrdinalIgnoreCase)).DefaultIfEmpty("LeftCtrl").Take(4))}");
            last = MathF.Max(last, to); entries.Add(new() { name = named[0], text = text ? named[1] : "", from = from, to = to, value = value });
        }
    }
    // Over the control in one frame, down in the next, up in the third
    static void Click(ref Entry e, ref Result r, bool[] down, int[] frameTaps, int[] tickTaps, float now)
    {
        if (e.step == 0 && e.text.Split(':') is [var x, var y] && float.TryParse(x, out var px) && float.TryParse(y, out var py)) { e.value = App.Editing ? new(px, py) : Ui.ToPixels(new(px, py)); e.step = 2; r.delta += e.value - r.mouse; r.mouse = e.value; return; }
        if (e.step == 0) { Ui.Seek(e.text); e.step = 1; return; }
        if (e.step == 1 && Ui.Sought != e.text) { Ui.Seek(e.text); return; }
        if (e.step == 1)
        {
            if (Ui.SoughtAt is not { } at)
            {
                if (now + Time.Step * 1.5f < e.to) return;
                var there = string.Join(", ", Ui.Offered); Ui.Seek(null); e.step = 9;
                throw new InvalidOperationException($"The script finds nothing to click called '{e.text}' at {e.from} s. {(there == "" ? "There is no button on the screen" : $"There is: {there}")}.");
            }
            e.value = at; Ui.Seek(null);
        }
        r.delta += e.value - r.mouse; r.mouse = e.value;
        if (e.step is 2 or 4) { down[(int)Key.Mouse1] = true; frameTaps[(int)Key.Mouse1]++; tickTaps[(int)Key.Mouse1]++; }
        e.step++;
    }
    static bool Known(string name) => name.ToUpperInvariant() is "LX" or "LY" or "RX" or "RY" or "LT" or "RT" or "MOUSE" or "AT" or "WHEEL" or "TYPE" or "CLICK" or "DOUBLE"
        || name.StartsWith("PAD", StringComparison.OrdinalIgnoreCase) && Enum.TryParse<Pad>(name[3..], true, out _) || Enum.TryParse<Key>(name, true, out _);
    public struct Result { public Vector2 mouse, wheel, delta, left, right, triggers; public uint buttons; public string? typed; }
    public static void Apply(bool[] down, int[] frameTaps, int[] tickTaps, ref Result r)
    {
        float now = (float)(Now - offset); bool clicking = false; // one after the other
        for (int i = 0; i < entries.Count; ++i)
        {
            var e = entries[i];
            if (now < e.from - 1e-4f || now >= e.to - 1e-4f) continue;
            bool first = !e.tapped;
            if (first) { e.tapped = true; e.begin = r.mouse; entries[i] = e; }
            switch (e.name.ToUpperInvariant())
            {
                case "LX": r.left.X = e.value.X; break;
                case "LY": r.left.Y = e.value.X; break;
                case "RX": r.right.X = e.value.X; break;
                case "RY": r.right.Y = e.value.X; break;
                case "LT": r.triggers.X = e.value.X; break;
                case "RT": r.triggers.Y = e.value.X; break;
                case "MOUSE": r.delta = e.value; break;
                case "AT": var to = Vector2.Lerp(e.begin, App.Editing ? e.value : Ui.ToPixels(e.value), Maths.Clamp01((now + Time.Step * 1.5f - e.from) / (e.to - e.from))); r.delta += to - r.mouse; r.mouse = to; break;
                case "WHEEL": if (first) r.wheel.Y += e.value.X; break;
                case "CLICK" or "DOUBLE": int end = e.name.Length == 5 ? 4 : 6; if (!clicking && e.step < end) { Click(ref e, ref r, down, frameTaps, tickTaps, now); entries[i] = e; clicking = e.step < end; } break;
                case "TYPE": if (first) r.typed += e.text; break;
                case var n when n.StartsWith("PAD") && Enum.TryParse<Pad>(n[3..], true, out var b): r.buttons |= 1u << (int)b; break;
                default:
                    var k = Enum.Parse<Key>(e.name, true);
                    down[(int)k] = true;
                    if (first) { frameTaps[(int)k]++; tickTaps[(int)k]++; }
                    break;
            }
        }
    }
}
