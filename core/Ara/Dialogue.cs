using System.Reflection;
namespace Ara;

/// <summary>
/// A conversation with choices, written as a plain text file: Dialogue.Open("dialogue/runa.txt"). It types what is said, moves the lips of the Speaker with that name, brings the camera close and offers the choices.
/// Conditions and effects in the file name fields, properties and methods of Facts, or of the object given to Open. Everything else they name is kept in Memory.
/// </summary>
public sealed class Dialogue : Component
{
    /// <summary>The conversation going on, or null. Games hide their own displays meanwhile. Look and named controls answer nothing.</summary>
    public static Dialogue? Now { get; private set; }
    /// <summary>What conversations may ask and change: usually the object that holds the state of the game.</summary>
    public static object? Facts { get; set; }
    /// <summary>What conversations remember: their own values, the parts that were reached and the choices that were made. Save it with the game: Save.Write("talks", Dialogue.Memory).</summary>
    public static Dictionary<string, double> Memory { get; set; } = [];
    /// <summary>Bring the camera close to whoever speaks.</summary>
    public static bool CloseUp { get; set; } = true;
    /// <summary>Draw the usual interface. Without it, draw your own from Now.</summary>
    public static bool Interface { get; set; } = true;

    /// <summary>Start a conversation, from its first part or a named one. Another one that is going on ends.</summary>
    public static Dialogue? Open(string path, object? with = null, string part = "", Action? done = null)
    {
        return Script.Load(path) is { } script ? Open(script, with, part, done) : null;
    }
    internal static Dialogue? Open(Script script, object? with, string part = "", Action? done = null)
    {
        Now?.Close(); Subtitles.Clear(); var d = World.Spawn("Dialogue").Add<Dialogue>(d => { d.script = script; d.facts = with ?? Facts; d.done = done; });
        Now = d; foreach (var p in script.Problems.Concat(script.Unknown(d))) Log.Error(p);
        d.looked = App.MouseLook; App.MouseLook = false; d.began = Time.Now; d.Go(part != "" ? part : script.First); d.Run(); return d.leaving ? null : d;
    }

    /// <summary>Who speaks, as players read it. Empty for what nobody says.</summary>
    [Hide] public string Who { get; private set; } = "";
    /// <summary>What is said, in the player's language.</summary>
    [Hide] public string Text { get; private set; } = "";
    /// <summary>What can be answered, once everything is said.</summary>
    [Hide] public IReadOnlyList<string> Choices => choices.ConvertAll(c => c.text);
    /// <summary>The words are still appearing.</summary>
    [Hide] public bool Typing => typing is { Done: false };

    sealed class Place(List<Script.Step> steps) { public readonly List<Script.Step> Steps = steps; public int At; public bool Met; }
    Script script = null!; object? facts; Action? done; readonly List<Place> places = []; readonly List<(string text, Script.Step step, bool known)> choices = [];
    Typing? typing; Speaker? speaker, other; Voice? voice; Script.Role? role; Rng rng = new(7); double began; float pause, hush; bool looked, leaving, silent, asked; string? moving; string part = "";

    // ---- the course of it
    void Go(string to)
    {
        if (to.Equals("end", StringComparison.OrdinalIgnoreCase) || !script.Parts.TryGetValue(to, out var steps)) { Close(); return; }
        places.Clear(); places.Add(new(steps)); part = to; Count($"{script.Name}/{to}".ToLowerInvariant());
    }
    internal static void Fresh() { Memory = []; Facts = null; CloseUp = Interface = true; Subtitles.Clear(); }
    internal static int Count(string key) => (int)(Memory[key] = Memory.GetValueOrDefault(key) + 1);
    /// <summary>On to the next line or choice.</summary>
    void Run()
    {
        for (int steps = 0; !leaving; ++steps)
        {
            if (steps > 5000) { Log.Error($"{script.Path}: goes round in circles without saying anything"); Close(); return; }
            if (places.Count == 0) { Close(); return; }
            var here = places[^1]; if (here.At >= here.Steps.Count) { places.RemoveAt(places.Count - 1); continue; }
            var s = here.Steps[here.At]; if (s.Kind == Script.Kind.Choice) { if (Offer(here)) return; continue; }
            ++here.At; if (!Wanted(s, here)) continue;
            switch (s.Kind)
            {
                case Script.Kind.Block: places.Add(new(s.Inside)); break;
                case Script.Kind.Go: Go(s.Target); break;
                case Script.Kind.Do: s.Act!(this); if (pause > 0) { Hush(); Text = Who = ""; typing = null; return; } break;
                default: Begin(s); return;
            }
        }
    }
    bool Wanted(Script.Step s, Place here)
    {
        if (s.Else) { if (here.Met) return false; } else if (s.If == null) return true;
        return here.Met = s.If == null || Script.Truth(s.If(this));
    }
    bool Offer(Place here)
    {
        choices.Clear();
        for (; here.At < here.Steps.Count && here.Steps[here.At] is { Kind: Script.Kind.Choice } s; ++here.At) if ((s.Always || !Memory.ContainsKey(s.Key)) && Wanted(s, here)) choices.Add((Script.Say(s, this), s, Memory.ContainsKey(s.Key)));
        if (choices.Count == 0) return false;
        moving = null; at = 0; Ui.Navigation = false; return true;
    }
    void Begin(Script.Step s)
    {
        Text = Script.Say(s, this); speaker = s.Who == "" ? null : Speaker.Find(s.Who); role = s.Who == "" ? null : script.Cast.GetValueOrDefault(s.Who); if (speaker != null && speaker != other) { if (last != null && last != speaker) other = last; last = speaker; }
        Who = s.Who == "" ? "" : role != null ? Language.Quiet(role.Title).ToString() : speaker?.Shown ?? Language.Quiet(s.Who).ToString(); moving = s.Target == "" ? null : s.Target;
        var recording = s.Voice == "" ? null : Recording(s.Voice); typing = new(Text, recording != null ? Text.Length / MathF.Max(.5f, recording.Seconds) : 44); silent = recording != null; asked = false; Hush();
        if (speaker != null) speaker.Begin(Text, recording, s.Mood); else voice = recording?.Play(1, 1, Bus.Voices); mood = s.Mood; if (speaker != null) foreach (var one in Talkers()) one.Listener = Listens(one);
    }
    /// <summary>"voices/runa_1.ogg", or "voices/ar/runa_1.ogg" when that is there and Arabic is spoken.</summary>
    static Sound? Recording(string path) { int cut = path.LastIndexOf('/') + 1; var local = path[..cut] + Language.Now + "/" + path[cut..]; return Sound.Load(Language.Now != Language.Own && Assets.Exists(local) ? local : path); }
    void Hush() { voice?.Stop(.08f); voice = null; last?.Hush(); other?.Hush(); }

    /// <summary>Show the whole line, or go on when it is there. Does nothing while there is a choice to make.</summary>
    public void Next()
    {
        if (leaving || choices.Count > 0 || pause > 0) return;
        if (Typing) { typing!.Finish(); if (!silent) speaker?.Hush(); return; }
        Hush(); Onward();
    }
    void Onward() { if (moving is { } to) { moving = null; Go(to); } Run(); }
    /// <summary>Take a choice, counted from 0.</summary>
    public void Choose(int index)
    {
        if (leaving || index < 0 || index >= choices.Count) return;
        var s = choices[index].step; Memory[s.Key] = Memory.GetValueOrDefault(s.Key) + 1; choices.Clear(); began = Time.Now; Settings.Click();
        if (s.Inside.Count > 0) places.Add(new(s.Inside)); else if (s.Target != "") Go(s.Target);
        Run();
    }
    /// <summary>End it here.</summary>
    public void Close()
    {
        if (leaving) return;
        leaving = true; Hush(); choices.Clear(); foreach (var one in Talkers()) { one.Listener = null; one.Mood = ""; } if (Now == this) { Now = null; if (!PauseMenu.Showing) App.MouseLook = looked; } gone = 0; done?.Invoke();
    }
    public override void Stop() { Close(); if (head != null) { head.Into?.Free(); head = null; } }

    /// <summary>A choice follows, so the words stay while it is made. Effects and jumps on the way there do not count.</summary>
    bool Chooses()
    {
        var way = places.Select(p => (p.Steps, p.At)).ToList(); var to = moving;
        for (int i = 0; i < 40; ++i)
        {
            if (to != null) { if (!script.Parts.TryGetValue(to, out var next)) return false; way.Clear(); way.Add((next, 0)); to = null; }
            if (way.Count == 0) return false; var (steps, at) = way[^1]; if (at >= steps.Count) { way.RemoveAt(way.Count - 1); continue; }
            var s = steps[at]; way[^1] = (steps, at + 1); if (s.Kind == Script.Kind.Choice) return true; if (s.If != null || s.Else || s.Kind is Script.Kind.Line or Script.Kind.Block) return false;
            if (s.Kind == Script.Kind.Go) to = s.Target;
        }
        return false;
    }
    public override void Tick()
    {
        if (leaving) return;
        if (pause > 0) { if ((pause -= Time.Step) <= 0) { pause = 0; Run(); } return; }
        if (typing != null)
        {
            hush -= Time.Step; bool before = typing.Done; var (from, to) = typing.Step(Time.Step);
            if (!silent) { if (speaker != null) speaker.Letters(from, to); else if (Who != "") for (int i = from; i < to && i < Text.Length; ++i) if (hush <= 0 && Syllables.Voiced(Text[i])) { hush = Syllables.Gap; Syllables.Speak(Text, i, role?.Pitch ?? 1, rng, null, .38f); } }
            if (typing.Done && !before && !silent) speaker?.Hush();
            if (typing.Done && !asked && choices.Count == 0) { asked = true; if (Chooses()) Onward(); }
        }
        if (leaving || Time.Now - began < .15 || PauseMenu.Showing || Terminal.Open) return; // the key that began it is still going down
        if (choices.Count > 0) return;
        if (Input.Pressed(Key.Space) || Input.Pressed(Key.Enter) || Input.Pressed(Key.E) || Input.Pressed(Key.Mouse1) || Input.Pressed(Pad.A)) { Input.Taken(); Next(); }
    }

    // ---- what the file names
    static readonly string[] own = ["seen", "chance", "wait", "sound", "play"]; static readonly Dictionary<(Type, string), MemberInfo?> members = [];
    static MemberInfo? Member(Type type, string name) => members.TryGetValue((type, name), out var m) ? m : members[(type, name)] = type.GetMember(name, MemberTypes.Field | MemberTypes.Property | MemberTypes.Method, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase | BindingFlags.FlattenHierarchy).FirstOrDefault();
    static Type Holds(MemberInfo m) => m switch { FieldInfo f => f.FieldType, PropertyInfo p => p.PropertyType, MethodInfo c => c.ReturnType, _ => typeof(object) };
    static object? Read(MemberInfo m, object? of) => m switch { FieldInfo f => f.GetValue(of), PropertyInfo p => p.GetValue(of), MethodInfo c when c.GetParameters().Length == 0 => c.Invoke(of, null), _ => null };
    internal bool Knows(string name, bool call)
    {
        if (own.Contains(name.ToLowerInvariant()) || Memory.ContainsKey(name.ToLowerInvariant())) return true;
        var type = facts as Type ?? facts?.GetType(); foreach (var word in name.Split('.')) { if (type == null || Member(type, word) is not { } m) return false; type = Holds(m); if (call && m is MethodInfo) return true; }
        return type != null && !call;
    }
    /// <summary>The object that has the last word of a path, and that member.</summary>
    (object? of, MemberInfo m)? Find(string name)
    {
        object? of = facts is Type ? null : facts; var type = facts as Type ?? facts?.GetType(); var words = name.Split('.');
        for (int i = 0; type != null; ++i) { if (Member(type, words[i]) is not { } m) return null; if (i == words.Length - 1) return (of, m); of = Read(m, of); type = of?.GetType(); }
        return null;
    }
    internal object? Get(string name) => Find(name) is var (of, m) ? Read(m, of) : Memory.GetValueOrDefault(name.ToLowerInvariant());
    internal void Set(string name, object? value, string place)
    {
        if (Find(name) is not var (of, m)) { if (value is string) Log.Error($"{place}: only numbers, yes and no can be remembered"); else Memory[name.ToLowerInvariant()] = Script.Number(value); return; }
        try { if (m is FieldInfo f) f.SetValue(of, Script.Fit(value, f.FieldType)); else if (m is PropertyInfo { CanWrite: true } p) p.SetValue(of, Script.Fit(value, p.PropertyType)); else Log.Error($"{place}: {name} cannot be changed"); }
        catch (Exception e) when (e is FormatException or InvalidCastException or ArgumentException) { Log.Error($"{place}: {name} cannot become \"{value}\""); }
    }
    internal object? Call(string name, object?[] with, string place)
    {
        var first = with.Length > 0 ? with[0] : null;
        switch (name.ToLowerInvariant())
        {
            case "seen": return Memory.GetValueOrDefault((first is string s && s.Contains('/') ? s : $"{script.Name}/{first}").ToLowerInvariant()) > 0;
            case "chance": return Rng.Game.Value * 100 < Script.Number(first);
            case "wait": pause = (float)Script.Number(first); return null;
            case "sound": Sound.Play(first?.ToString() ?? ""); return null;
            case "play": (with.Length > 1 ? Speaker.Find(with[1]?.ToString() ?? "") : last)?.View?.Get<Animator>()?.Overlay(first?.ToString() ?? "", fade: .3f); return null;
        }
        if (Find(name) is not var (of, m) || m is not MethodInfo method) { Log.Error($"{place}: there is no {name} to call"); return null; }
        var want = method.GetParameters(); if (with.Length > want.Length || want.Skip(with.Length).Any(p => !p.IsOptional)) { Log.Error($"{place}: {name} takes {want.Length} values, not {with.Length}"); return null; }
        try { return method.Invoke(of, [.. want.Select((p, i) => i < with.Length ? Script.Fit(with[i], p.ParameterType) : p.DefaultValue)]); }
        catch (Exception e) when (e is FormatException or InvalidCastException) { Log.Error($"{place}: {name} cannot take \"{string.Join(", ", with)}\""); return null; }
        catch (TargetInvocationException e) { Log.Error($"{place}: {name} failed: {e.InnerException?.Message}"); return null; }
    }

    // ---- the camera
    Speaker? last; Camera? camera, head; (Vector3 at, Quaternion turn, float fov) from; (Vector3 at, Vector3 look)? shot; Speaker? framed; float blend, gone = -1, drift, side; string mood = "";
    IEnumerable<Speaker> Talkers() { if (last is { Alive: true }) yield return last; if (other is { Alive: true } && other != last) yield return other; }
    /// <summary>Where the game's own camera stands.</summary>
    Camera? Usual() { Camera? best = null; foreach (var c in World.All<Camera>()) if (c != camera && c.Into == null && c.Alive && (best == null || c.Priority > best.Priority)) best = c; return best; }
    Vector3? Listens(Speaker one) => (one == last ? other : last) is { Alive: true } to ? to.Head.at : Usual() is { } c ? Vector3.Lerp(c.Position, one.Head.at, .02f).WithY(MathF.Min(c.Position.Y, one.Head.at.Y + .1f)) : null;
    /// <summary>A place to see this face from, a little to the side of whom it speaks to, with nothing in between.</summary>
    (Vector3 at, Vector3 look)? Frame(Speaker who)
    {
        if (who.View == null || Listens(who) is not { } to) return null;
        var face = who.Head.at; var toward = (to - face).Flat().Unit(who.Head.ahead); var across = Vector3.Cross(Vector3.UnitY, toward);
        if (side == 0) side = Vector3.Dot((Usual()?.Position ?? to) - face, across) >= 0 ? 1 : -1; float hand = who == other || other == null ? side : -side; var body = who.Node.Get<Body>();
        foreach (float turn in (ReadOnlySpan<float>)[24, -24, 40, -40, 62, -62, 84, -84])
        {
            var way = Vector3.Transform(toward, Maths.Yaw(turn * hand)); var at = face + way * 1.35f + Vector3.UnitY * .03f;
            if (Physics.BallSweep(face + way * .42f, .16f, way * 1.1f, out _, ignore: body)) continue;
            return (at, face - Vector3.UnitY * .13f - Vector3.Cross(Vector3.UnitY, way) * (.1f * MathF.Sign(turn * hand)));
        }
        return null;
    }
    void Shoot(float dt)
    {
        if (!leaving && CloseUp && speaker != null && speaker != framed)
        {
            framed = speaker; var next = Frame(speaker);
            if (next != null && camera == null && Usual() is { } usual)
            {
                from = (usual.Position, usual.Node.Rotation, usual.Fov); camera = Node.Spawn("Close").Add<Camera>(c => { c.Priority = 1_000_000; c.Near = .05f; c.Far = usual.Far; c.Fov = usual.Fov; }); camera.Node.Position = from.at; camera.Node.Rotation = from.turn; blend = 0;
            }
            else if (next != null && camera != null) { camera.Cut(); blend = 1; }
            if (next != null) { shot = next; drift = 0; }
        }
        if (camera == null || shot is not { } to) return;
        if (leaving && Usual() is { } back) from = (back.Position, back.Node.Rotation, back.Fov);
        blend = Maths.Clamp01(blend + (leaving ? -dt / .55f : dt / .7f)); drift += dt; float k = Ease.InOut.At(blend);
        var look = to.look; var at = Vector3.Lerp(to.at, look, .1f * (1 - MathF.Exp(-drift * .12f))); // closer, so slowly that nobody sees it
        camera.Node.Position = Vector3.Lerp(from.at, at, k); camera.Node.Rotation = Quaternion.Slerp(from.turn, Maths.Look(look - at), k); camera.Fov = Maths.Lerp(from.fov, 38, k); camera.Focus = MathF.Max(.3f, (look - at).Length()); camera.Aperture = 1.5f * k;
    }
    /// <summary>The camera stands where the words are said, so no picture beside them is needed.</summary>
    bool Close_up => camera != null && framed == speaker && shot != null;

    // ---- how it looks
    float shown, top = -1, offered; int at; static readonly Dictionary<string, Texture?> portraits = [];
    public override void Frame()
    {
        float dt = App.FrameStep; Shoot(dt); if (gone >= 0 && (gone += dt) > .6f) Node.Destroy();
    }
    Texture? Portrait()
    {
        var source = speaker?.Portrait?.Source ?? role?.Portrait ?? ""; if (source == "") return speaker?.Portrait;
        if (mood != "") { int dot = source.LastIndexOf('.'); var felt = $"{source[..dot]}_{mood}{source[dot..]}"; if (!portraits.TryGetValue(felt, out var t)) portraits[felt] = t = Assets.Exists(felt) ? Texture.Load(felt) : null; if (t != null) return t; }
        return speaker?.Portrait ?? Texture.Load(source);
    }
    /// <summary>The face itself, filmed into the frame.</summary>
    Texture? Live()
    {
        if (speaker?.View == null) return null;
        head ??= Node.Spawn("Portrait").Add<Camera>(c => { c.Into = Texture.Canvas(384, 384, true); c.Near = .05f; c.Fov = 24; c.Far = 60; });
        var (face, ahead) = speaker.Head; var way = ahead.Flat().Unit(Vector3.UnitZ); head.Node.Position = face + Vector3.Transform(way, Maths.Yaw(18)) * 1.05f; head.Node.LookAt(face - Vector3.UnitY * .03f); return head.Into;
    }
    public override void Draw()
    {
        shown = Maths.Damp(shown, leaving ? 0 : 1, 12, App.FrameStep); if (!Interface || shown < .01f) return;
        var t = Ui.Theme; float large = Subtitles.Size is 0 ? 1 : MathF.Max(.9f, Subtitles.Size), size = 32 * large, row = 50 * large, wide = MathF.Min(1120 * MathF.Max(1, large * .95f), Ui.Width - 240); int layer = Ui.Layer; Ui.Layer = 2;
        using (Ui.Fade(shown))
        {
            var picture = Who == "" || Text == "" ? null : Portrait() ?? (Close_up ? null : Live()); float words = Text == "" ? 0 : Ui.ParagraphHeight(Text, wide, size, t.Font, 1.38f), name = Who == "" ? 0 : 50 * large;
            float height = MathF.Max(name + words, size * 2.8f + name) + (choices.Count > 0 ? 26 + choices.Count * (row + 6) : 0), want = Ui.Height - 76 - height; if (picture != null && choices.Count == 0) want = MathF.Min(want, Ui.Height - 76 - 190);
            top = top < 0 ? want : Maths.Damp(top, want, 13, App.FrameStep); offered = choices.Count > 0 ? Maths.Damp(offered, 1, 9, App.FrameStep) : 0;
            Ui.Box(new(0, top - 210, Ui.Width, 210), new(.012f, .014f, .02f, 0), 0, new(.012f, .014f, .02f, .72f)); Ui.Box(new(0, top, Ui.Width, Ui.Height - top), new(.012f, .014f, .02f, .72f), 0, new(.012f, .014f, .02f, .94f));
            float x = (Ui.Width - wide) / 2, y = top; var color = speaker?.Color ?? role?.Color ?? t.Accent;
            if (picture != null) { var f = new Rect(MathF.Max(40, x - 226), top - 6, 190, 190); Ui.Shadow(f, new(0, 0, 0, .6f), 30, 16); Ui.Box(f, "#20262c", 16); Ui.Image(f, picture, radius: 16); Ui.Outline(f, color.Fade(.55f), 2, 16); x = MathF.Max(x, f.Right + 36); }
            if (Who != "") { float w = Ui.Text(Who, x, y - 4, 40 * large, color, font: Font.Display, spacing: .6f); Ui.Shade(new(x, y + 49 * large - 4, MathF.Max(w * 1.6f, 200), 2), color.Fade(.7f), color.Fade(0)); y += name + 4; }
            if (Text != "") Ui.Paragraph(Text, new(x, y, wide, words), size, Who == "" ? t.Text.Fade(.82f) : t.Text, font: Who == "" ? t.Font.Lean : t.Font, leading: 1.38f, shown: typing is { Done: false } ? typing.At : float.MaxValue);
            if (choices.Count > 0) { if (offered > .02f) Offered(new(x - 16, y + MathF.Max(words, size * 1.4f) + 22, wide + 32, choices.Count * (row + 6)), row, 28 * large); }
            else if (typing is { Done: true } && pause <= 0 && !leaving) Ui.Icon("chevron-down", Rect.Around(new(x + wide + 30, Ui.Height - 84 + 5 * MathF.Sin((float)App.Clock * 4)), 34, 34), 30, t.Text.Fade(.6f + .25f * MathF.Sin((float)App.Clock * 4)));
        }
        Ui.Layer = layer;
    }
    void Offered(Rect r, float row, float size)
    {
        var t = Ui.Theme; int step = (Input.Pressed(Key.Down) || Input.Pressed(Key.S) || Input.Pressed(Pad.Down) ? 1 : 0) - (Input.Pressed(Key.Up) || Input.Pressed(Key.W) || Input.Pressed(Pad.Up) ? 1 : 0); bool live = !leaving && offered > .3f && !PauseMenu.Showing && !Terminal.Open;
        if (step != 0 && live) { at = (at + step + choices.Count) % choices.Count; Settings.Click("ui_move"); } int take = -1;
        for (int i = 0; i < choices.Count; ++i)
        {
            var (text, _, known) = choices[i]; var line = r.CutTop(row, 6); float late = Maths.Clamp01(offered * 1.6f - i * .16f); if (late <= 0) continue;
            var a = Ui.Press(Ui.Id("choice " + i), line, false); if (a.Hover && Ui.MouseDelta != default && at != i) { at = i; Settings.Click("ui_move"); } float k = Ui.Follow(Ui.Id("chosen " + i), at == i ? 1 : 0, 18);
            using (Ui.Fade(late))
            {
                line = line.Shift(14 * (1 - late), 0); if (k > .01f) { Ui.Shade(line, t.Accent.Fade(.2f * k), t.Accent.Fade(0)); Ui.Box(new(line.X, line.Y, 4, line.H), t.Accent.Fade(k), 2); }
                var number = new Rect(line.X + 18, line.Y + (row - 30) / 2, 30, 30); Ui.Box(number, Color.Mix(t.Fill, t.Accent, k), 7); Ui.Text((i + 1).ToString(), number, 20, Color.Mix(t.Dim, t.OnAccent, k), Align.Center, t.Strong);
                Ui.Text(text, new Rect(line.X + 64 + 6 * k, line.Y, line.W - 80, line.H), size, known ? Color.Mix(t.Dim, t.Text, k * .7f) : Color.Mix(t.Text.Fade(.86f), t.Text, k), font: k > .5f ? t.Strong : t.Font);
            }
            if (a.Clicked || i < 9 && Input.Pressed(Key.D1 + i)) take = i;
        }
        if (Input.Pressed(Key.Enter) || Input.Pressed(Key.Space) || Input.Pressed(Key.E) || Input.Pressed(Pad.A)) take = at;
        if (take >= 0 && live) { Input.Taken(); Choose(take); }
    }
}
