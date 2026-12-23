namespace Ara;

/// <summary>The bones of a human figure, whatever its file calls them. Model.Part finds them.</summary>
public enum Bone
{
    Hips, Spine, Chest, UpperChest, Neck, Head,
    LeftShoulder, LeftUpperArm, LeftLowerArm, LeftHand, LeftThigh, LeftCalf, LeftFoot, LeftToes,
    RightShoulder, RightUpperArm, RightLowerArm, RightHand, RightThigh, RightCalf, RightFoot, RightToes,
    LeftThumb1, LeftThumb2, LeftThumb3, LeftIndex1, LeftIndex2, LeftIndex3, LeftMiddle1, LeftMiddle2, LeftMiddle3, LeftRing1, LeftRing2, LeftRing3, LeftLittle1, LeftLittle2, LeftLittle3,
    RightThumb1, RightThumb2, RightThumb3, RightIndex1, RightIndex2, RightIndex3, RightMiddle1, RightMiddle2, RightMiddle3, RightRing1, RightRing2, RightRing3, RightLittle1, RightLittle2, RightLittle3,
    Jaw, LeftEye, RightEye
}

public sealed unsafe partial class Model
{
    /// <summary>Hip, knee, foot and toes, by index. Toes may be -1.</summary>
    internal readonly record struct Leg(int Hip, int Knee, int Foot, int Toe);
    int[]? human; Leg[]? legs;
    int[] Places { get { if (human == null) { var list = new int[55]; int n; fixed (int* p = list) n = Native.ara_model_human(Id, p, list.Length); human = n > 0 ? list : []; } return human; } }
    /// <summary>Left, right, and for animals the front ones.</summary>
    internal Leg[] Legs { get { if (legs == null) { var l = stackalloc int[16]; int n = Native.ara_model_legs(Id, l, 16); legs = new Leg[Math.Min(n, 4)]; for (int i = 0; i < legs.Length; ++i) legs[i] = new(l[i * 4], l[i * 4 + 1], l[i * 4 + 2], l[i * 4 + 3]); } return legs; } }
    /// <summary>It has the bones of a human figure, so that it can use the movements of any other one.</summary>
    public bool Human => Places.Length > 0;
    /// <summary>A bone of a human figure by what it is. Null when it has none.</summary>
    public Part? PartOf(Bone bone) => Places is { Length: > 0 } p && p[(int)bone] >= 0 ? nodes[p[(int)bone]] : null;
    /// <summary>"left hand" and "LeftHand" work on every human figure, beside the names in the file.</summary>
    Part? Named(string name) => Human && Enum.TryParse<Bone>(name.Replace(" ", ""), true, out var b) ? PartOf(b) : null;

    /// <summary>The shapes its meshes can take on, for ModelView.Morph: smiles, blinks, dents.</summary>
    public IReadOnlyList<string> Morphs { get { if (field == null) { var l = new List<string>(); while (Text(Native.ara_model_morph(Id, l.Count)) is { Length: > 0 } n) l.Add(n); field = [.. l.Distinct()]; } return field; } }

    static readonly HashSet<string> tried = [];
    /// <summary>Take the movements of the engine's own figures, for a human figure that comes without any. Gait and Animator do it by themselves.</summary>
    public bool Borrow()
    {
        if (!Human || !tried.Add($"{Source}*{Bounds.Size.Y}") || Source.StartsWith("engine/models/")) return false;
        using var clock = new App.Timed("models"); int before = clips.Count; AddClips("engine/models/man.glb"); return clips.Count > before;
    }

    /// <summary>The movements for close combat, which come only when somebody asks for one.</summary>
    internal bool Fights()
    {
        if (!Human || !tried.Add($"{Source}*{Bounds.Size.Y}*fight")) return false; Scan.Saw("fight"); // ara pack brings what was seen
        using var clock = new App.Timed("models"); int before = clips.Count; AddClips("engine/models/fight.glb"); return clips.Count > before;
    }

    readonly Dictionary<string, float[]?> masks = new(StringComparer.OrdinalIgnoreCase);
    bool Under(int node, int top) { for (; node >= 0; node = nodes[node].Parent) if (node == top) return true; return false; }
    /// <summary>How much of a layer each bone takes: 1 for a bone and all that hangs on it. The upper body comes in over the length of the spine.</summary>
    internal float[]? Mask(string names)
    {
        if (masks.TryGetValue(names, out var known)) return known;
        var mask = GC.AllocateArray<float>(nodes.Count, true);
        foreach (var word in names.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            bool less = word.StartsWith('-'); var name = word.TrimStart('-', ' ').ToLowerInvariant();
            void Take(int top, float share = 1) { if (top < 0) { Log.Warn($"{Source} has no {name}"); return; } for (int i = top; i < nodes.Count; ++i) if (Under(i, top)) mask[i] = less ? 0 : share; }
            int Of(Bone b) => PartOf(b)?.Index ?? -1;
            if (nodes.FindIndex(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is >= 0 and var exact) { Take(exact); continue; }
            switch (Human ? name : "")
            {
                case "body": Take(0); break;
                case "upper body":
                    var back = new List<int>(); for (int i = Of(Bone.UpperChest) is >= 0 and var u ? u : Of(Bone.Neck) is >= 0 and var k ? k : Of(Bone.Head); i >= 0 && i != Of(Bone.Hips) && !Legs.Any(l => Under(l.Hip, i)); i = nodes[i].Parent) back.Insert(0, i);
                    for (int i = 0; i < back.Count; ++i) Take(back[i], less ? 1 : (i + 1f) / back.Count);
                    break;
                case "lower body": Take(Of(Bone.Hips)); less = !less; name = "upper body"; goto case "upper body";
                case "arms": Take(Of(Bone.LeftShoulder) is >= 0 and var ls ? ls : Of(Bone.LeftUpperArm)); Take(Of(Bone.RightShoulder) is >= 0 and var rs ? rs : Of(Bone.RightUpperArm)); break;
                case "left arm": Take(Of(Bone.LeftShoulder) is >= 0 and var la ? la : Of(Bone.LeftUpperArm)); break;
                case "right arm": Take(Of(Bone.RightShoulder) is >= 0 and var ra ? ra : Of(Bone.RightUpperArm)); break;
                case "hands": Take(Of(Bone.LeftHand)); Take(Of(Bone.RightHand)); break;
                case "legs": Take(Of(Bone.LeftThigh)); Take(Of(Bone.RightThigh)); break;
                case "head": Take(Of(Bone.Head)); break;
                default: Take(Find(name)?.Index ?? -1); break;
            }
        }
        return masks[names] = mask;
    }
}
