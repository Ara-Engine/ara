// Everything drawn over the game: goals, power and season, stock, the toolbar, signs over buildings, title and end.
using Ara;
using System;
using System.Collections.Generic;
using System.Numerics;

public sealed class Interface : Component
{
    Works works = null!;
    string toast = ""; float toastFor; Goal? done; float doneFor;
    public bool FocusMenu;
    bool controls, calm, erase, tips;
    /// <summary>What had reached the Lander at each of the last twenty seconds.</summary>
    readonly Queue<int[]> history = new(); int sampled = -1;

    static readonly Color Panel = "#1c100ccc", Ink = "#fff0e2", Dim = "#c9a993", Accent = "#ff9a3c", Good = "#7ee08a", Bad = "#ff6a55";
    public static Color Tone(Item i) => i switch
    {
        Item.IronOre => "#7d8db0", Item.CopperOre => "#d98a4a", Item.Ice => "#bfe9ff", Item.IronPlate => "#c3cad3", Item.CopperPlate => "#f09a58",
        Item.Steel => "#5d9ad8", Item.Gear => "#f0c232", Item.Wire => "#e8803c", Item.Circuit => "#4fc79c", Item.Fuel => "#2fc4b4",
        Item.Hull => "#f2eee4", Item.Engine => "#ff8a3c", _ => "#8dff9d"
    };
    static string Icon(Kind k) => k switch
    {
        Kind.Belt => "move-right", Kind.Miner => "pickaxe", Kind.Smelter => "flame", Kind.Assembler => "cog", Kind.Solar => "sun",
        Kind.Turbine => "wind", Kind.Battery => "battery-full", Kind.Splitter => "split", Kind.Crossing => "plus", Kind.Pad => "rocket", _ => "package"
    };

    public override void Start() => works = Get<Works>()!;
    public void Clear() { toast = ""; toastFor = 0; done = null; doneFor = 0; controls = false; erase = false; history.Clear(); sampled = -1; tips = false; }
    public void Toast(string text) { toast = text; toastFor = 4; }
    public void GoalDone(Goal g) { done = g; doneFor = 4; }

    public override void Draw()
    {
        var hand = works.Hand;
        hand.Covered.Clear();
        float dt = App.FrameStep; toastFor -= dt; doneFor -= dt;
        if (works.Mode == Mode.Title) { Title(); return; }
        if (works.Mode == Mode.Over) { EndScreen(); return; }
        if (works.Launching > 0) { Ui.Text("LIFT-OFF", Ui.Width / 2, 130, 76, Ink, Align.Center, Font.Bold, 8); return; }
        if (PauseMenu.Showing) return;
        Pointers(); Signs(); Goals(); TopBar(); Stock(); Toolbar(); Inspect(); RocketPanel(); Messages();
        if (Input.Pressed("Tips")) tips = !tips;
        if (tips) Tips(new Rect((Ui.Width - 980) / 2, 190, 980, 460));
        else Ui.Text(works.Hand.Gamepad ? "D-pad left: how the factory works" : "H: how the factory works", 24, 1080 - 36, 17, Dim);
    }

    Rect Card(Rect r) { Ui.Shadow(r, "#00000066", 20, 12); Ui.Box(r, Panel, 12); works.Hand.Covered.Add(r); return r.Shrink(16); }

    void Goals()
    {
        var f = works.F;
        if (f.GoalIndex >= Rules.Goals.Length) return;
        var g = Rules.Goals[f.GoalIndex];
        float height = Ui.ParagraphHeight(g.Hint, 388, 20) + 108;
        var r = Card(new Rect(20, 20, 420, height));
        Ui.Text($"GOAL {f.GoalIndex + 1} OF {Rules.Goals.Length}", r.X, r.Y - 2, 19, Accent, font: Font.Bold, spacing: 1.5f);
        Ui.Text(g.Title, r.X, r.Y + 24, 28, Ink, font: Font.Bold);
        Ui.Paragraph(g.Hint, new(r.X, r.Y + 60, r.W, height), 20, Dim);
        var (have, need) = g.Progress(f);
        var bar = new Rect(r.X, r.Bottom - 10, r.W - 90, 8);
        Ui.Box(bar, "#ffffff22", 4); if (have > 0) Ui.Box(new(bar.X, bar.Y, bar.W * have / need, 8), Accent, 4);
        Ui.Text($"{have}/{need}", r.Right, bar.Y - 8, 20, Ink, Align.Right, Font.Bold);
    }

    void TopBar()
    {
        var f = works.F;
        float w = 560;
        var r = Card(new Rect((Ui.Width - w) / 2, 16, w, 92));
        int m = f.Minute;
        Ui.Icon(f.Sun > 0 ? "sun" : "moon", new(r.X, r.Y - 2, 30, 30), 26, f.Sun > 0 ? "#ffcf5a" : "#a8bcff");
        Ui.Text($"Sol {f.Sol}  {m / 60:00}:{m % 60 / 10 * 10:00}", r.X + 38, r.Y + 2, 24, Ink, font: Font.Bold);
        if (!f.Calm)
        {
            int left = Math.Max(0, Factory.Deadline - f.Time) / 60;
            Ui.Text($"Season closes in {left / 60}:{left % 60:00}", r.Right, r.Y + 4, 21, left < 300 ? Bad : Dim, Align.Right, Font.Bold);
        }
        else Ui.Text("Calm season", r.Right, r.Y + 4, 21, Good, Align.Right);
        bool shortage = f.Demand > f.Supply;
        Ui.Icon("zap", new(r.X, r.Y + 34, 30, 30), 24, shortage ? Bad : "#ffe35a");
        var bar = new Rect(r.X + 38, r.Y + 45, 250, 10);
        Ui.Box(bar, "#ffffff22", 5);
        if (f.Demand > 0) Ui.Box(new(bar.X, bar.Y, bar.W * MathF.Min(1, f.Supply / (float)f.Demand), 10), shortage ? Bad : Good, 5);
        Ui.Text(shortage ? $"Low power {f.Supply}/{f.Demand} kW: build Solar or Wind" : $"Power {f.Demand} of {f.Supply} kW", r.X + 298, r.Y + 41, shortage ? 16 : 18, shortage ? Bad : Dim);
        int batteries = f.CountOf(Kind.Battery);
        if (batteries > 0) { var b = new Rect(bar.X, bar.Y + 14, bar.W * f.Battery / (batteries * Factory.BatteryCap), 4); if (b.W > 1) Ui.Box(b, "#59c8ff", 2); }
        int storm = f.NextStorm;
        if (f.Dust > 0) Banner("DUST STORM  -  solar panels are covered", "#ff9a3c", 116);
        else if (storm >= 0 && storm <= 30 * 60) Banner($"Dust storm in {storm / 60} s", "#ffd08a", 116);
        if (works.Speed > 1) Ui.Text(">> 3x", r.Right + 34, r.Y + 26, 30, Accent, font: Font.Bold);
    }

    static void Banner(string text, Color color, float y)
    {
        float w = Ui.Measure(text, 22, Font.Bold) + 40;
        var r = new Rect((Ui.Width - w) / 2, y, w, 40);
        Ui.Box(r, "#2a120aee", 20); Ui.Text(text, r, 22, color, Align.Center, Font.Bold);
    }

    void Stock()
    {
        var f = works.F;
        if (f.Time / 60 != sampled)
        {
            sampled = f.Time / 60; history.Enqueue([.. f.Delivered]);
            while (history.Count > 21) history.Dequeue();
        }
        var then = history.Peek(); int seconds = Math.Max(1, history.Count - 1);
        var rows = new List<Item>();
        for (int i = 1; i < 14; ++i) if (f.Stock[i] > 0 || i is (int)Item.IronPlate or (int)Item.CopperPlate) rows.Add((Item)i);
        var r = Card(new Rect(Ui.Width - 370, 20, 350, 52 + rows.Count * 30));
        Ui.Text("LANDER STOCK", r.X, r.Y - 2, 19, Accent, font: Font.Bold, spacing: 1.5f);
        float y = r.Y + 28;
        foreach (var item in rows)
        {
            Ui.Box(new(r.X, y + 2, 16, 16), Tone(item), 4);
            Ui.Text(Rules.Name(item), r.X + 26, y + 1, 19, Ink);
            int coming = (f.Delivered[(int)item] - then[(int)item]) * 60 / seconds;
            if (coming > 0 && history.Count > 5) Ui.Text($"+{coming}/min", r.Right - 58, y + 1, 17, Good, Align.Right);
            Ui.Text(f.Stock[(int)item].ToString(), r.Right, y, 21, f.Stock[(int)item] > 0 ? Ink : Bad, Align.Right, Font.Bold);
            y += 30;
        }
    }

    void Toolbar()
    {
        var hand = works.Hand; var f = works.F;
        const float cell = 104, gap = 6;
        float w = (Player.Tools.Length + 2) * (cell + gap) - gap + 24;
        var bar = new Rect((Ui.Width - w) / 2, 1080 - 122, w, 108);
        Card(bar);
        float x = bar.X + 12;
        for (int i = 0; i < Player.Tools.Length + 2; ++i, x += cell + gap)
        {
            var slot = new Rect(x, bar.Y + 10, cell, 88);
            var act = Ui.Press(Ui.Id($"tool{i}"), slot, false);
            bool build = i < Player.Tools.Length, remove = i == Player.Tools.Length;
            var kind = build ? Player.Tools[i] : Kind.None;
            bool on = build ? hand.Tool == kind : remove && hand.Removing;
            Ui.Box(slot, on ? "#ff9a3c" : act.Hover ? "#ffffff30" : "#ffffff12", 8);
            var ink = on ? new Color(.12f, .05f, .02f) : build && !f.CanPay(kind) ? "#8d7568" : Ink;
            string name = build ? Rules.Of(kind).Name : remove ? "Demolish" : "Undo";
            if (kind == Kind.Solar) name = "Solar"; else if (kind == Kind.Turbine) name = "Wind"; else if (kind == Kind.Pad) name = "Pad";
            string key = works.Hand.Gamepad ? build ? "" : remove ? "X" : "Back" : build ? ((i + 1) % 10).ToString() : remove ? "X" : "Z";
            Ui.Icon(build ? Icon(kind) : remove ? "trash-2" : "undo-2", new(slot.X, slot.Y + 5, cell, 36), 31, ink);
            Ui.Text(name, slot.X + cell / 2, slot.Y + 43, 17, ink, Align.Center, Font.Bold);
            Ui.Text(key, slot.X + 7, slot.Y + 6, 17, on ? ink : Dim);
            if (build)
            {
                // The price under the name, as coloured squares and numbers.
                var cost = Rules.Of(kind).Cost; float px = slot.X + (cell - cost.Length * 32) / 2;
                foreach (var (item, n) in cost) { Ui.Box(new(px, slot.Y + 68, 8, 8), Tone(item), 2); Ui.Text(n.ToString(), px + 11, slot.Y + 62, 17, f.Stock[(int)item] >= n ? ink : on ? ink : Bad); px += 32; }
            }
            if (act.Hover && build) Tooltip(Rules.Of(kind).Name, Rules.Of(kind).Hint + Power(kind), slot.X + cell / 2, bar.Y - 12);
            if (act.Clicked)
            {
                if (build) hand.Choose(kind); else if (remove) { hand.Removing = !hand.Removing; hand.Tool = Kind.None; } else if (f.Undo()) works.View.Sync();
            }
        }
        // What the hand is doing, and how to work it.
        string help;
        bool pad = works.Hand.Gamepad;
        if (hand.Removing) help = pad ? "Hold A to take away   B stop" : "Hold the left button to take away   Esc stop";
        else if (hand.Tool == Kind.Belt) help = pad ? "Hold A and move to draw a line   Y turn   B stop" : "Drag to lay a line   R turns it   Right button cancels";
        else if (hand.Tool != Kind.None) help = pad ? "A to place (hold for a row)   B stop" : "Click to place, drag for a row   R turn   Right button cancels";
        else help = pad ? "LB/RB build   X take away   sticks move and turn   LT/RT zoom" : "WASD move   wheel zoom   Q/E turn   right drag takes away   F speed";
        float hw = Ui.Measure(help, 18) + 30;
        Ui.Box(new((Ui.Width - hw) / 2, bar.Y - 40, hw, 30), "#1c100cb0", 15);
        Ui.Text(help, Ui.Width / 2, bar.Y - 33, 18, Ink, Align.Center);
        if (hand.Plans.Count > 1)
        {
            int good = hand.Plans.FindAll(p => p.Problem == null).Count;
            var why = hand.Plans.Find(p => p.Problem != null).Problem;
            int price = 0; foreach (var p in hand.Plans) if (p.Problem == null) price += f.Price(p.Kind, Item.IronPlate);
            Ui.Text(why == null ? $"{good} to place  -  {price} iron plates" : $"{good} of {hand.Plans.Count}: {why}", Ui.Mouse.X + 26, Ui.Mouse.Y + 16, 20, why == null ? Good : Bad, font: Font.Bold);
        }
        else if (hand.Plans.Count == 1 && hand.Plans[0].Problem is { } problem)
        {
            var at = works.Hand.Gamepad ? new Vector2(Ui.Width / 2, 540) : Ui.Mouse;
            Ui.Text(problem, at.X + 26, at.Y + 16, 20, Bad, font: Font.Bold);
        }
        if (works.Hand.Gamepad) { Ui.Circle(new(Ui.Width / 2, 540), 5, "#ffffffcc"); }
        if (hand.Tool == Kind.Assembler || hand.Picked is { Kind: Kind.Assembler }) Recipes(bar.Y - 54);
    }

    static string Power(Kind k) => Rules.Of(k).Power switch { > 0 and var p => $" Uses {p} kW.", < 0 and var p => $" Gives up to {-p} kW.", _ => "" };

    void Tooltip(string title, string text, float x, float bottom)
    {
        Ui.Layer = 2;
        float h = Ui.ParagraphHeight(text, 308, 18) + 54;
        var r = new Rect(Math.Clamp(x - 170, 10, Ui.Width - 350), bottom - h - 40, 340, h);
        Ui.Box(r, "#1c100cf4", 10); Ui.Text(title, r.X + 16, r.Y + 14, 22, Ink, font: Font.Bold);
        Ui.Paragraph(text, new(r.X + 16, r.Y + 44, 308, h), 18, Dim);
        Ui.Layer = 0;
    }

    void Recipes(float bottom)
    {
        var hand = works.Hand; var f = works.F;
        int current = hand.Picked is { } m ? m.Recipe : hand.Recipe;
        var r = new Rect((Ui.Width - 7 * 138 - 20) / 2, bottom - 108, 7 * 138 + 20, 102);
        Card(r);
        for (int i = 0; i < Rules.Assembling.Length; ++i)
        {
            var recipe = Rules.Assembling[i];
            var slot = new Rect(r.X + 12 + i * 138, r.Y + 10, 132, 82);
            var act = Ui.Press(Ui.Id($"recipe{i}"), slot, false);
            Ui.Box(slot, i == current ? "#ff9a3c55" : act.Hover ? "#ffffff28" : "#ffffff10", 8);
            if (i == current) Ui.Outline(slot, Accent, 2, 8);
            Ui.Box(new(slot.X + 10, slot.Y + 10, 14, 14), Tone(recipe.Out), 4);
            Ui.Text(recipe.Out == Item.Computer ? "Computer" : recipe.Out == Item.Hull ? "Hull" : Rules.Name(recipe.Out), slot.X + 30, slot.Y + 10, 17, Ink, font: Font.Bold);
            float y = slot.Y + 36;
            foreach (var (item, n) in recipe.In)
            {
                Ui.Box(new(slot.X + 10, y + 3, 9, 9), Tone(item), 2);
                Ui.Text($"{n} {Rules.Name(item).ToLowerInvariant()}", slot.X + 24, y, 16, Dim);
                y += 20;
            }
            if (act.Clicked) { hand.Recipe = i; if (hand.Picked is { } picked) { f.SetRecipe(picked, i); works.View.Sync(); } Sound.Play("engine/sounds/ui_click", .5f); }
        }
    }

    public static string Trouble(Machine m, Factory f) => m.Status switch
    {
        Status.NoPower => "Not enough power", Status.NoOre => "No ore under it",
        Status.NoBelt => m.Kind == Kind.Miner ? "Lay a belt beside it" : "Lay a belt leading away from it",
        Status.OutputBlocked => "Belt is full: all is well",
        Status.NoInput => m.Kind == Kind.Assembler ? "Waiting for " + Missing(m) : "Lead ore or plates into it",
        Status.Working => "Working", _ => "Idle"
    };
    static string Missing(Machine m)
    {
        var r = Rules.Assembling[m.Recipe];
        return m.InA < r.In[0].Count ? Rules.Name(r.In[0].Item).ToLowerInvariant() + "s" : r.In.Length > 1 ? Rules.Name(r.In[1].Item).ToLowerInvariant() + "s" : "room";
    }

    void Inspect()
    {
        var hand = works.Hand; var f = works.F;
        var m = hand.Picked ?? (hand.Tool == Kind.None && !hand.Removing && hand.Over is { } c ? f.MachineAt(Factory.Index(c.X, c.Z)) : null);
        if (m == null) return;
        var r = Card(new Rect(20, 1080 - 330, 340, 180));
        Ui.Icon(Icon(m.Kind), new(r.X, r.Y - 4, 30, 30), 26, Accent);
        Ui.Text(Rules.Of(m.Kind).Name, r.X + 38, r.Y, 24, Ink, font: Font.Bold);
        float y = r.Y + 38;
        void Line(string text, Color color) { Ui.Text(text, r.X, y, 19, color); y += 28; }
        switch (m.Kind)
        {
            case Kind.Lander: Line("Belts leading in here fill your stock.", Dim); Line("Free reactor: 200 kW.", Dim); break;
            case Kind.Solar: Line($"Giving {100 * f.Sun / 1000 * (1000 - f.Dust * 850 / 1000) / 1000} kW now", Ink); Line(f.Sun == 0 ? "Sleeping: it is night." : f.Dust > 0 ? "Covered in dust." : "Sun on the glass.", Dim); break;
            case Kind.Turbine: Line($"Giving {60 + 60 * f.Dust / 1000} kW now", Ink); Line("Turns day and night.", Dim); break;
            case Kind.Battery: Line($"All batteries hold {f.Battery / 60} of {f.CountOf(Kind.Battery) * Factory.BatteryCap / 60} kJ", Ink); break;
            case Kind.Pad: Line("See the rocket list on the right.", Dim); break;
            default:
                Line(Trouble(m, f), m.Status is Status.Working or Status.OutputBlocked ? Good : Bad);
                if (m.Kind == Kind.Miner) Line($"Digging {Rules.Name(m.Ore).ToLowerInvariant()}" + (m.Rich < 3 ? " (poor spot, slower)" : ""), Dim);
                else if (f.RecipeOf(m) is { } recipe)
                {
                    Line($"Making {Rules.Name(recipe.Out).ToLowerInvariant()}", Ink);
                    var has = $"Holds {m.InA} {Rules.Name(recipe.In[0].Item).ToLowerInvariant()}";
                    if (recipe.In.Length > 1) has += $", {m.InB} {Rules.Name(recipe.In[1].Item).ToLowerInvariant()}";
                    Line(has, Dim);
                }
                break;
        }
    }

    void RocketPanel()
    {
        var f = works.F;
        if (f.CountOf(Kind.Pad) == 0) return;
        var r = Card(new Rect(Ui.Width - 290, 1080 - 400, 270, f.Ready ? 260 : 190));
        Ui.Text("THE ROCKET", r.X, r.Y - 2, 19, Accent, font: Font.Bold, spacing: 1.5f);
        float y = r.Y + 28;
        foreach (var (item, need) in Rules.Rocket)
        {
            int have = f.Loaded[(int)item];
            Ui.Box(new(r.X, y + 2, 14, 14), Tone(item), 4);
            Ui.Text(Rules.Name(item), r.X + 24, y, 18, Ink);
            Ui.Text($"{have}/{need}", r.Right, y, 20, have >= need ? Good : Ink, Align.Right, Font.Bold);
            Ui.Box(new(r.X, y + 24, r.W, 4), "#ffffff22", 2); if (have > 0) Ui.Box(new(r.X, y + 24, r.W * have / need, 4), Tone(item), 2);
            y += 36;
        }
        if (f.Ready)
        {
            float pulse = .5f + .5f * MathF.Sin((float)Time.Now * 5);
            var b = new Rect(r.X, y + 8, r.W, 56);
            Ui.Shadow(b, Color.Mix("#ff7a20", "#ffd060", pulse), 30, 10, true);
            if (Ui.Button(b, works.Hand.Gamepad ? "LAUNCH (D-pad up)" : "LAUNCH (L)", strong: true)) works.Launch();
        }
    }

    /// <summary>A marker over the field that the goal is about, until something digs there.</summary>
    void Pointers()
    {
        var f = works.F;
        var ore = f.GoalIndex switch { 0 => Item.IronOre, 4 => Item.CopperOre, 9 => Item.Ice, _ => Item.None };
        if (ore == Item.None) return;
        foreach (var m in f.Machines) if (m.Kind == Kind.Miner && m.Ore == ore) return;
        var field = Array.Find(MapGen.Fields, x => x.Ore == ore);
        Hud.Mark(FactoryView.Center(Factory.N / 2 + field.X, Factory.N / 2 + field.Z) + new Vector3(0, 2, 0), "pickaxe", Color.White, label: Rules.Name(ore));
    }

    void Signs()
    {
        var f = works.F;
        var cam = Camera.Main; if (cam == null) return;
        foreach (var m in f.Machines)
        {
            if (works.View.StuckFor(m) < 1.5f) continue;
            var p = Camera.ToScreen(FactoryView.Center(m) + new Vector3(0, m.Kind == Kind.Assembler ? 5 : 4, 0));
            if (p.Z < 0 || p.X < 0 || p.Y < 0 || p.X > Ui.Width || p.Y > 1080) continue;
            var c = new Vector2(p.X, p.Y);
            float size = Math.Clamp(1100 / Math.Max(30, works.Hand.Map.Distance), 11, 24);
            Ui.Circle(c, size + 2, "#000000aa");
            var color = m.Status == Status.NoPower ? (Color)"#ffd23c" : m.Status == Status.NoBelt ? (Color)"#ff5a48" : (Color)"#ff9a3c";
            Ui.Circle(c, size, color);
            Ui.Icon(m.Status switch { Status.NoPower => "zap", Status.NoBelt => "arrow-up-from-line", Status.NoOre => "pickaxe", _ => "package-open" }, new(c.X - size, c.Y - size, size * 2, size * 2), size * 1.35f, "#1c0c04");
            // Which thing is missing, as its colour in the corner.
            if (m.Status == Status.NoInput && m.Kind == Kind.Assembler)
            {
                var r = Rules.Assembling[m.Recipe];
                var need = m.InA < r.In[0].Count ? r.In[0].Item : r.In[^1].Item;
                Ui.Circle(c + new Vector2(size * .8f, size * .8f), size * .48f, "#1c0c04"); Ui.Circle(c + new Vector2(size * .8f, size * .8f), size * .36f, Tone(need));
            }
        }
    }

    void Messages()
    {
        if (doneFor > 0 && done != null)
        {
            using var fade = Ui.Fade(Maths.Clamp01(doneFor));
            string reward = done.Reward.Length == 0 ? "" : "Sent down to you: " + string.Join(", ", Array.ConvertAll(done.Reward, x => $"{x.Count} {Rules.Name(x.Item).ToLowerInvariant()}s"));
            var r = new Rect((Ui.Width - 760) / 2, 170, 760, 90);
            Ui.Box(r, "#163820ee", 14);
            Ui.Text("Goal done: " + done.Title, r.X + r.W / 2, r.Y + 20, 30, Good, Align.Center, Font.Bold);
            Ui.Text(reward, r.X + r.W / 2, r.Y + 58, 18, Ink, Align.Center);
        }
        if (toastFor > 0) Banner(toast, Ink, 270);
    }

    // ---------------------------------------------------------------- title and end

    void Title()
    {
        Ui.Shade(new(0, 0, 900, 1080), "#140804f0", "#14080400");
        float x = 130;
        Ui.Text("RED WORKS", x, 150, 108, "#fff0e2", font: Font.Bold, spacing: 4);
        Ui.Box(new(x + 4, 272, 190, 7), Accent, 3);
        Ui.Paragraph("Dig, smelt and assemble on a red planet, and get a rocket off the ground before the dust season closes the sky.", new(x, 306, 560, 120), 26, Dim);
        var r = new Rect(x, 450, 380, 600);
        if (controls)
        {
            Controls(new Rect(x, 450, 800, 500));
            if (Ui.Button(new(x, 960, 240, 58), "Back", strong: true)) { controls = false; FocusMenu = true; }
            if (Input.Pressed(Key.Escape) || Input.Pressed(Pad.B)) { controls = false; FocusMenu = true; }
            return;
        }
        if (FocusMenu) { Ui.Focus(Save.Exists(Works.Slot) ? "Continue" : "New game"); FocusMenu = false; }
        if (Save.Exists(Works.Slot) && Ui.Button(r.CutTop(62, 14), "Continue", strong: true)) works.Continue();
        // A saved factory is only given up on the second press.
        if (Ui.Button(r.CutTop(62, 14), erase ? "Erase save and start?" : "New game", strong: !Save.Exists(Works.Slot)))
        {
            if (Save.Exists(Works.Slot) && !erase) erase = true; else { erase = false; works.NewGame(calm); }
        }
        Ui.Toggle(r.CutTop(54, 14), "Calm season (no deadline)", ref calm);
        if (Ui.Button(r.CutTop(54, 14), "How to play")) controls = true;
        if (Ui.Button(r.CutTop(54, 14), "Quit")) App.Quit();
        Ui.Text(works.Hand.Gamepad ? "A choose" : "Mouse or arrows and Enter", x, 1020, 18, "#8d7568");
    }

    static readonly (string, string)[] Rules_ =
    [
        ("Belts", "Drag from one building to another: the line starts and ends beside them."),
        ("Branch", "Drag a new line off a belt. A Splitter appears and shares what comes."),
        ("Merge", "Drag a line into the side of a belt. Both streams go on together."),
        ("Cross", "Drag straight over a belt and a Crossing is laid, so they do not mix."),
        ("Miners", "They drop ore on any belt beside them. One belt serves a whole row."),
        ("Feeding", "A belt that points into a machine feeds it. So does a Splitter next to it."),
        ("Output", "Smelters and Assemblers need a belt that leads away from them."),
        ("Lander", "What arrives there is your stock. You build with it, and the pad takes from it."),
        ("Power", "Solar sleeps at night and in storms. Wind and Batteries carry you through."),
        ("Mistakes", "Undo, or take things away. Everything is paid back in full."),
    ];
    void Tips(Rect r)
    {
        Ui.Layer = 2;
        Ui.Box(r, "#1c100cf6", 16);
        Ui.Text("How the factory works", r.X + 32, r.Y + 26, 32, Ink, font: Font.Bold);
        float y = r.Y + 82;
        foreach (var (what, how) in Rules_) { Ui.Text(what, r.X + 32, y, 21, Accent, font: Font.Bold); Ui.Text(how, r.X + 180, y, 21, Ink); y += 36; }
        Ui.Layer = 0;
        works.Hand.Covered.Add(r);
    }

    void Controls(Rect r)
    {
        (string, string, string)[] rows =
        [
            ("Move the view", "W A S D", "left stick"), ("Zoom", "mouse wheel", "LT / RT"), ("Turn the view", "Q  E  or middle drag", "right stick"),
            ("Choose what to build", "1 - 9, 0", "LB / RB"), ("Build, drag a line", "left button", "hold A"), ("Turn what you place", "R", "Y"),
            ("Take away", "right drag, or X", "hold X"), ("Undo", "Z", "Back"), ("Copy a building", "C", "D-pad down"),
            ("Change a recipe", "click it, or Tab", "D-pad right"), ("Three times as fast", "F", "right stick click"), ("Factory tips", "H", "D-pad left"), ("Pause, save", "Esc", "Start"),
        ];
        Ui.Box(r.Shrink(-20), "#1c100ce8", 14);
        float y = r.Y;
        Ui.Text("Keyboard and mouse", r.X + 260, y, 18, Accent, font: Font.Bold); Ui.Text("Gamepad", r.X + 560, y, 18, Accent, font: Font.Bold); y += 40;
        foreach (var (what, key, pad) in rows)
        {
            Ui.Text(what, r.X, y, 22, Ink); Ui.Text(key, r.X + 260, y, 22, Dim); Ui.Text(pad, r.X + 560, y, 22, Dim); y += 36;
        }
    }

    void EndScreen()
    {
        var f = works.F;
        bool won = f.Outcome == Outcome.Launched;
        Ui.Box(Ui.Screen, won ? "#0a0814a8" : "#1e0a04c0");
        float x = Ui.Width / 2;
        Ui.Text(won ? "THE ROCKET IS AWAY" : "THE SKY HAS CLOSED", x, 210, 82, won ? "#fff0e2" : "#ff9a6a", Align.Center, Font.Bold, 3);
        Ui.Text(won ? "Red Works did it before the dust came down." : "The dust season began with your rocket still on the ground.", x, 320, 28, Dim, Align.Center);
        int sent = f.PadTotal, made = 0; for (int i = 1; i < 14; ++i) made += f.Made[i];
        var r = new Rect(x - 260, 390, 520, 250);
        Ui.Box(r, Panel, 14);
        (string, string)[] rows = [("Time", $"{f.Time / 3600}:{f.Time / 60 % 60:00}"), ("Sols on the planet", f.Sol.ToString()), ("Things made", made.ToString()), ("Buildings standing", f.Machines.Count.ToString()), (won ? "Season left" : "Rocket loaded", won ? f.Calm ? "calm" : $"{(Factory.Deadline - f.Time) / 3600}:{(Factory.Deadline - f.Time) / 60 % 60:00}" : $"{sent * 100 / f.PadNeed} %")];
        float y = r.Y + 28;
        foreach (var (a, b) in rows) { Ui.Text(a, r.X + 36, y, 24, Dim); Ui.Text(b, r.Right - 36, y, 26, Ink, Align.Right, Font.Bold); y += 42; }
        if (FocusMenu) { Ui.Focus("Play again"); FocusMenu = false; }
        if (Ui.Button(new(x - 170, 700, 340, 64), "Play again", strong: true)) works.NewGame(f.Calm);
        if (Ui.Button(new(x - 170, 778, 340, 58), "Title screen")) works.ToTitle();
    }
}
