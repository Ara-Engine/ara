namespace Ara.Editor;

/// <summary>Digs and builds with the mouse in the view of the editor: on landscapes, on volumes and in worlds of blocks. The brush of the terrain shows these tools in its second row.</summary>
static class Digger
{
    internal static readonly (string name, string icon)[] Modes = [("Dig", "shovel"), ("Fill", "circle-plus"), ("Soften", "blend"), ("Change the ground", "paintbrush")];
    static float size = 3; static int kind; static Component? ground; static bool working; static object? was; static double due; static Vector2 mouse;

    /// <summary>Is there anything to dig in this scene?</summary>
    internal static bool Any => Some != null;
    static Component? Some => Terrain.Main ?? (Component?)World.All<Volume>().FirstOrDefault() ?? Blocks.Main;
    static Component? Of(Node? n) => n?.Above<Blocks>() ?? (Component?)n?.Above<Volume>() ?? n?.Above<Terrain>();
    static List<Earth> Earths(Component of) => [Earth.Soil, Earth.Rock, .. of is Terrain t ? t.Ores : ((Volume)of).Ores];

    /// <summary>Size, and what to fill or paint with. Returns the height it needs.</summary>
    internal static float Panel(Rect i, int mode)
    {
        ground ??= Some; if (ground is not { Alive: true }) { ground = null; return 0; } float top = i.Y;
        Ui.Slider(i.CutTop(40, 2), "Size", ref size, .5f, 20, "0.# m"); if (mode is 0 or 2) return i.Y - top;
        const float box = 26; const int across = 7; int n = ground is Blocks b ? b.Kinds.Count : Earths(ground).Count; kind = Math.Min(kind, n - 1);
        for (int k = 0; k < n; ++k)
        {
            var r = new Rect(i.X + k % across * box, i.Y + k / across * box, box - 2, box - 2); var id = Ui.Id($"ground{k}"); var a = Ui.Press(id, r); if (a.Clicked) kind = k; string name;
            if (ground is Blocks all) { var one = all.Kinds[k]; name = one.Name; if (all.Picture(one) is { } uv) Ui.Image(r, all.Pictures, uv: uv, radius: 4); else Ui.Box(r, one.Color, 4); }
            else { var one = Earths(ground)[k]; name = one.Name; Ui.Box(r, one.Color, 4); }
            if (kind == k) Ui.Outline(r, Skin.Accent, 2, 4); else if (a.Hover) Ui.Outline(r, Color.White.Fade(.5f), 1, 4);
            Skin.Tip(id, a, r, name);
        }
        return i.Y - top + (n + across - 1) / across * box;
    }

    internal static void Work(int mode, float strength)
    {
        var hit = Stage.Under(); if (Input.Down(Key.LeftCtrl) && Input.Wheel.Y != 0) size = Math.Clamp(size * MathF.Pow(1.12f, Input.Wheel.Y), .5f, 20);
        var over = Of(hit.node); if (!working && over != null) ground = over;
        if (over != null && over == ground)
        {
            var blocks = ground as Blocks; var at = blocks?.Middle(hit.at + hit.normal * (mode == 1 ? .5f : -.5f)) ?? hit.at; if (blocks != null && size < 1) Sketch.Box(at, Vector3.One * 1.02f, null, Skin.Warm, 2); else Sketch.Ball(at, size, Skin.Warm);
            if (Input.Pressed(Key.Mouse1) && !Input.Down(Key.LeftAlt)) { working = true; was = ground.Keep(); due = 0; mouse = new(float.MaxValue); }
            // Never fill the place where one looks from
            if (working && App.Clock >= due && (mode != 1 || Vector3.Distance(at, Stage.Pointer().from) > size + 1.2f))
            {
                due = App.Clock + .05;
                if (blocks != null) { if (mouse != Input.Mouse) { mouse = Input.Mouse; due += .07; Step(blocks, mode, Form.Ball(at, size)); } }
                else
                {
                    // A little deeper with every step, half along the surface's own direction and half the way one looks
                    float step = size * (.01f + strength * .1f); var way = (hit.normal - Stage.Pointer().direction).Unit(hit.normal); at += way * ((size - step) * (mode == 0 ? 1 : -1)); if (mode > 1) at = hit.at;
                    Step(ground, mode, Form.Ball(at, size), strength);
                }
            }
        }
        if (!working || Input.Down(Key.Mouse1)) return;
        working = false; if (ground is not { Alive: true }) return; var (before, after) = (was!, ground.Keep()!); var find = History.Find(ground);
        History.Add(Modes[mode].name.ToLowerInvariant(), () => (find() as Component)?.Return(before), () => (find() as Component)?.Return(after));
    }
    static void Step(Component ground, int mode, Form form, float strength = 1)
    {
        switch (ground)
        {
            case Blocks b: if (mode == 0) b.Dig(form); else if (mode == 1) b.Fill(form, b.Kinds[kind]); else if (mode == 3) b.Paint(form, b.Kinds[kind]); break;
            case Terrain t: if (mode == 0) t.Dig(form); else if (mode == 1) t.Fill(form, Earths(t)[kind]); else if (mode == 2) t.Soften(form.Bounds.Center, size, strength); else t.Paint(form, Earths(t)[kind]); break;
            case Volume v: if (mode == 0) v.Dig(form); else if (mode == 1) v.Fill(form, Earths(v)[kind]); else if (mode == 2) v.Soften(form.Bounds.Center, size, strength); else v.Paint(form, Earths(v)[kind]); break;
        }
    }
}
