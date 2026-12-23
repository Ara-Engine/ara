namespace Ara;

/// <summary>
/// Brings a face to life: it blinks and glances by itself, the mouth follows what it says, and it shows a mood. Say("words") moves the lips by the letters,
/// Say(sound) by how loud it is. A Speaker on the same figure moves it too. Works with the bones in the faces of the engine's people, and with morph targets by their usual names. Gait adds it to every figure that has a face.
/// </summary>
[Menu("Visual", "smiley")]
public sealed unsafe class Face : Component
{
    /// <summary>Blinks and looks around a little.</summary>
    public bool Lively { get; set; } = true;
    /// <summary>1 smiles, -1 looks sad.</summary>
    [Range(-1, 1)] public float Smile { get; set; }
    /// <summary>1 raises the brows, -1 looks angry.</summary>
    [Range(-1, 1)] public float Brows { get; set; }
    /// <summary>calm, happy, sad, angry, afraid or surprised. Smile and Brows come on top of it.</summary>
    public string Mood { get; set; } = "calm";
    /// <summary>What the eyes rest on, in the world. Null lets them wander.</summary>
    [Hide] public Vector3? Eyes { get; set; }
    /// <summary>How far the mouth is open, on top of what it says.</summary>
    [Range(0, 1)] public float Open { get; set; }
    /// <summary>1 closes the eyes.</summary>
    [Range(0, 1)] public float Closed { get; set; }
    /// <summary>Further away from the camera nobody sees it.</summary>
    public float Distance { get; set; } = 14;
    /// <summary>Whether it is saying something.</summary>
    [Hide] public bool Talking => Time.Now < ends;

    // ---- saying something
    /// <summary>A Speaker moves the lips: open, round and pressed together, see Mouth.</summary>
    internal Vector3? Lips;
    string words = ""; Sound? sound; double began, ends = -1; float loud = 1;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Sound, object> loudest = [];
    /// <summary>Moves the lips as if it said these words, in this time or as long as they take to say. The sound, if there is one, comes from the game.</summary>
    public void Say(string text, float seconds = 0) => Follow(text, null, Time.Now, seconds > 0 ? seconds : Length(text));
    /// <summary>Plays the sound from its mouth and moves the lips with it.</summary>
    public Voice? Say(Sound s, float gain = 1, float range = 40) { Follow("", s, Time.Now, s.Seconds); return s.Play(Node.Position + Vector3.UnitY * (Get<ModelView>()?.Model?.Bounds.Size.Y ?? 1.7f) * .9f, gain, range: range, bus: Bus.Voices); }
    public void Hush() => ends = -1;
    /// <summary>About as long as somebody takes to say it.</summary>
    public static float Length(string text) => .4f + text.Length * .062f;
    internal void Follow(string text, Sound? s, double from, float seconds)
    {
        words = text; sound = s; began = from; ends = from + seconds;
        if (s != null) loud = (float)loudest.GetValue(s, static s => { float most = .01f; for (float t = 0; t < s.Seconds; t += .05f) most = MathF.Max(most, Native.ara_sound_loudness(s.Id, t, .06f)); return most; });
    }
    /// <summary>What the mouth does now: open, round as in o (or wide as in e when it is negative), and pressed together as in m.</summary>
    Vector3 Mouth()
    {
        if (Lips is { } l) return l; if (!Talking) return default; float t = (float)(Time.Now - began);
        if (sound != null)
        {
            // How far it opens is heard. Whether it is round or wide is not, so each syllable gets one of its own
            float now = Native.ara_sound_loudness(sound.Id, t, .05f) / loud, open = Maths.Smooth(.06f, .75f, now); return new(open, Noise.At(new Vector3(t * 5.2f, 7.7f, 0)) * 1.3f, now < .05f ? .4f : 0);
        }
        float length = (float)(ends - began), at = t / length * words.Length; int i = (int)at; if (i < 0 || i >= words.Length) return default;
        Vector3 a = Shape(words[i]), b = Shape(i + 1 < words.Length ? words[i + 1] : ' '); return Vector3.Lerp(a, b, at - i);
    }
    static Vector3 Shape(char c) => char.ToLowerInvariant(c) switch
    {
        'a' or 'ä' or 'á' or 'à' => new(1, -.1f, 0), 'e' or 'é' or 'è' => new(.55f, -.6f, 0), 'i' or 'y' or 'j' => new(.35f, -.9f, 0), 'o' or 'ö' => new(.65f, .9f, 0), 'u' or 'ü' or 'w' or 'q' => new(.3f, 1, 0),
        'm' or 'b' or 'p' => new(0, 0, 1), 'f' or 'v' => new(.08f, 0, .5f), 's' or 'z' or 'c' or 't' or 'd' or 'n' => new(.16f, -.35f, 0), 'l' or 'r' or 'k' or 'g' or 'h' or 'x' => new(.28f, 0, 0),
        ' ' => new(.1f, 0, .1f), _ => new(0, 0, .15f)
    };

    // ---- what the face is made of
    enum Part { Blink, Open, Round, Wide, Press, Smile, Sad, Brow, Angry, Count }
    static readonly string[][] names =
    [
        ["blink", "eyeblink", "fcleyeclose", "eyesclosed", "eyeclosed", "closedeyes"], ["open", "jawopen", "mouthopen", "visemeaa", "phonemea", "aa", "a", "fclmtha", "vrcvaa"], ["round", "mouthfunnel", "visemeo", "phonemeo", "oh", "o", "ou", "u", "fclmtho", "vrcvoh"],
        ["wide", "mouthstretch", "visemee", "phonemee", "visemei", "ee", "e", "ih", "i", "fclmthe", "vrcve"], ["press", "mouthpress", "visemepp", "mouthclose", "vrcvpp"], ["smile", "mouthsmile", "happy", "joy", "fun", "fclalljoy"], ["sad", "mouthfrown", "sorrow", "fclallsorrow"],
        ["brow", "browinnerup", "browup", "surprised", "fclbrwsurprised"], ["angry", "browdown", "fclallangry"]
    ];
    /// <summary>"blendShape3.BLINK_L1" and "eyeBlinkLeft" are both blink.</summary>
    static string Plain(string name)
    {
        name = name[(name.LastIndexOf('.') + 1)..]; name = System.Text.RegularExpressions.Regex.Replace(name, "(_[LRlr]|Left|Right|_left|_right)(?=\\d*$)", ""); return string.Concat(name.Where(char.IsLetter)).ToLowerInvariant();
    }
    static readonly Dictionary<Model, string[]?[]> morphs = [];
    static string[]?[] Morphs(Model model) => morphs.TryGetValue(model, out var ready) ? ready : Learn(model);
    static string[]?[] Learn(Model model)
    {
        var all = model.Morphs.Select(m => (m, plain: Plain(m))).ToArray();
        return morphs[model] = [.. names.Select(list => list.Select(n => all.Where(a => a.plain == n).Select(a => a.m).ToArray()).FirstOrDefault(found => found.Length > 0))];
    }
    /// <summary>The bones in the faces of the engine's people.</summary>
    sealed class Skull
    {
        public int Jaw = -1, Bottom, Upper, CornerL, CornerR, InnerL, InnerR, OuterL, OuterR, CheekL, CheekR, EyeL, EyeR, TopL, TopR, LowL, LowR; public Vector3 AtL, AtR; public Vector3 TipL, TipR, SillL, SillR; public float Size;
    }
    static readonly Dictionary<Model, Skull?> skulls = [];
    static Skull? Bones(Model model)
    {
        if (skulls.TryGetValue(model, out var known)) return known; int At(string n) => model.Parts.FirstOrDefault(p => p.Name.EndsWith(n, StringComparison.Ordinal))?.Index ?? -1; Vector3 Is(int i) => model.Parts[i].Matrix.Translation;
        if (At("LEyeBlinkTop") < 0 || At("MJaw") < 0 || At("LEye") < 0) return skulls[model] = null;
        var s = new Skull { Jaw = At("MJaw"), Bottom = At("MBottomLip"), Upper = At("MUpperLip"), CornerL = At("LMouthCorner"), CornerR = At("RMouthCorner"), InnerL = At("LInnerEyebrow"), InnerR = At("RInnerEyebrow"), OuterL = At("LOuterEyebrow"), OuterR = At("ROuterEyebrow"), CheekL = At("LCheek"), CheekR = At("RCheek"), EyeL = At("LEye"), EyeR = At("REye"), TopL = At("LEyeBlinkTop"), TopR = At("REyeBlinkTop"), LowL = At("LEyeBlinkBottom"), LowR = At("REyeBlinkBottom") };
        s.AtL = Is(s.EyeL); s.AtR = Is(s.EyeR); s.TipL = Is(s.TopL) - s.AtL; s.TipR = Is(s.TopR) - s.AtR; s.SillL = Is(s.LowL) - s.AtL; s.SillR = Is(s.LowR) - s.AtR; s.Size = Vector3.Distance(s.AtL, s.AtR) / .0638f; return skulls[model] = s;
    }
    /// <summary>Whether there is something in this model that it could move.</summary>
    internal static bool Any(Model model) => Bones(model) != null || Morphs(model)[(int)Part.Blink] != null || Morphs(model)[(int)Part.Open] != null;

    // ---- every frame
    readonly float[] shown = new float[(int)Part.Count]; float lid, next = 1.5f, glance; Vector3 mouth, eyes, look; float smile, brows, wide; bool on, rests; readonly Rng dice = new((ulong)Random.Shared.NextInt64());
    public override void Stop() { if (on && Get<ModelView>() is { Root: not 0, Model: { } m } v) Rest(v, m); }
    void Rest(ModelView view, Model model) { on = false; lid = smile = brows = wide = 0; mouth = default; eyes = look = default; if (Bones(model) is { } s) Move(view, s); Send(view, model); }
    public override void LateFrame()
    {
        if (Get<ModelView>() is not { Root: not 0, Model: { } model } view) return; float dt = Time.Delta; if (dt <= 0) return;
        if (Vector3.DistanceSquared(Camera.Eye.at, Node.Position) > Distance * Distance || Get<Ragdoll>()?.Limp == true) { if (on) Rest(view, model); return; }
        on = true; mouth = Maths.Damp(mouth, Mouth(), 22, dt); var (s1, b1, w1) = Mood.ToLowerInvariant() switch { "happy" or "glad" or "amused" => (.9f, .15f, 0f), "sad" or "tired" => (-.7f, .05f, -.2f), "angry" or "stern" => (-.35f, -.85f, -.08f), "afraid" or "worried" => (-.5f, .65f, .5f), "surprised" => (.05f, 1f, .8f), _ => (.06f, 0f, 0f) };
        wide = Maths.Damp(wide, w1, 6, dt); smile = Maths.Damp(smile, Math.Clamp(Smile + s1, -1, 1), 6, dt); brows = Maths.Damp(brows, Math.Clamp(Brows + b1, -1, 1) + (Talking || Lips is { X: > .02f } ? MathF.Max(0, Noise.At(new Vector3((float)Time.Now * 1.3f, 3, 0))) * .5f : 0), 7, dt);
        // A blink closes in a twentieth of a second and opens in a tenth. Some come in pairs
        if (Lively && (next -= dt) < 0) { lid += dt / .055f; if (lid >= 1) { lid = 1; next = dice.Chance(.15f) ? .12f : dice.Range(1.6f, 5.5f); } } else lid = MathF.Max(0, lid - dt / .11f);
        if (Lively && (glance -= dt) < 0) { glance = dice.Range(.5f, 2.8f); look = dice.Chance(.45f) ? default : new(dice.Range(-9f, 9f), dice.Range(-4f, 4f), 0); if (MathF.Abs(look.X) > 7 && next > .1f && dice.Chance(.4f)) next = 0; }
        eyes = Lively ? Maths.Toward(eyes, Eyes != null ? look * .25f : look, dt * 260) : default;
        if (Bones(model) is { } s) Move(view, s); Send(view, model);
    }
    float Lids => Maths.Clamp01(MathF.Max(lid, MathF.Max(Closed, -wide)));
    void Send(ModelView view, Model model)
    {
        var m = Morphs(model); float open = Maths.Clamp01(mouth.X + Open);
        void Put(Part p, float v) { if (m[(int)p] is not { } list || MathF.Abs(shown[(int)p] - v) < .004f) return; shown[(int)p] = v; foreach (var n in list) view.Morph(n, v); }
        Put(Part.Blink, Lids); Put(Part.Open, open * (1 - .5f * MathF.Abs(mouth.Y))); Put(Part.Round, MathF.Max(0, mouth.Y) * (.35f + .65f * open)); Put(Part.Wide, MathF.Max(0, -mouth.Y) * (.35f + .65f * open)); Put(Part.Press, mouth.Z);
        Put(Part.Smile, MathF.Max(0, smile)); Put(Part.Sad, MathF.Max(0, -smile)); Put(Part.Brow, MathF.Max(0, brows)); Put(Part.Angry, MathF.Max(0, -brows));
    }
    void Move(ModelView view, Skull s)
    {
        ulong root = view.Root; float z = s.Size, open = Maths.Clamp01(mouth.X + Open), round = MathF.Max(0, mouth.Y), wide = MathF.Max(0, -mouth.Y), press = mouth.Z, down = Lids;
        void Nudge(int bone, Vector3 by, Quaternion turn) { if (bone >= 0) Native.ara_instance_nudge(root, bone, by, turn); }
        void By(int bone, float x, float y, float forward = 0) => Nudge(bone, new Vector3(x, y, forward) * (.001f * z), Quaternion.Identity);
        // The lids slide over the ball of the eye, but turn less than it: they would look down and be dark
        void Lid(int bone, Vector3 from, float degrees) { var q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * Maths.Degrees); Nudge(bone, Vector3.Transform(from, q) - from + new Vector3(0, 0, degrees > 6 ? .0012f * z * degrees / 38 : 0), Quaternion.Slerp(Quaternion.Identity, q, .25f)); }
        float squint = MathF.Max(0, smile) * 8, raise = MathF.Max(0, wide) * 9 * (1 - down); Lid(s.TopL, s.TipL, down * 38 + eyes.Y * .6f - raise); Lid(s.TopR, s.TipR, down * 38 + eyes.Y * .6f - raise); Lid(s.LowL, s.SillL, -down * 6 - squint); Lid(s.LowR, s.SillR, -down * 6 - squint);
        var gaze = Quaternion.CreateFromYawPitchRoll(eyes.X * Maths.Degrees, eyes.Y * Maths.Degrees, 0); var back = new Vector3(0, 0, -.014f * z * down); Nudge(s.EyeL, back, gaze); Nudge(s.EyeR, back, gaze); if (Eyes != null || rests) { rests = Eyes != null; foreach (int eye in (ReadOnlySpan<int>)[s.EyeL, s.EyeR]) Native.ara_instance_look(root, eye, Eyes ?? default, rests ? .9f : 0, 24 * Maths.Degrees); } // (goblins have eyes that stand out: they go in under the lids)
        Nudge(s.Jaw, new Vector3(0, -.002f * open * z, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitX, (open * 11 - press * 1.2f) * Maths.Degrees));
        float side = wide * 3.2f - round * 5.5f + MathF.Abs(smile) * (smile > 0 ? 7 : 1.5f), rise = smile * (smile > 0 ? 8.5f : 5) - open * 1.5f; By(s.CornerL, -side, rise, round * 2 - MathF.Max(0, smile) * 2); By(s.CornerR, side, rise, round * 2 - MathF.Max(0, smile) * 2);
        By(s.Upper, 0, open * 1.2f - press * 1.2f, round * 3 - press); By(s.Bottom, 0, press * 1.5f - open, round * 3 - press);
        By(s.CheekL, -MathF.Max(0, smile) * 3, MathF.Max(0, smile) * 5, MathF.Max(0, smile) * 2); By(s.CheekR, MathF.Max(0, smile) * 3, MathF.Max(0, smile) * 5, MathF.Max(0, smile) * 2);
        float sad = MathF.Max(0, -smile), angry = MathF.Max(0, -brows), raised = MathF.Max(0, brows); By(s.InnerL, angry * 4, raised * 9 + sad * 7 - angry * 8); By(s.InnerR, -angry * 4, raised * 9 + sad * 7 - angry * 8); By(s.OuterL, 0, raised * 9 - sad * 3 + angry * 3); By(s.OuterR, 0, raised * 9 - sad * 3 + angry * 3);
    }
}
