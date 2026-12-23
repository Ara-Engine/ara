using System.Globalization; using System.Reflection;
namespace Ara;

/// <summary>
/// --set on the command line: a value of the weather, of the picture, or of every component of a kind, those that come later included.
/// Weather.Rain=1, Picture.Exposure=1.4, Robot.Speed=4, or only the ones of nodes with a name: Boss.Health.Max=900. Exposure=1.4 alone does for the picture and the weather.
/// </summary>
static class Overrides
{
    sealed record One(string Text, string Node, string Kind, string Field, string Value)
    {
        public bool Met => On.Count > 0; public bool Bad; public readonly HashSet<string> On = [];
        public bool Fits(Component c) => !Bad && c.GetType().Name.Equals(Kind, StringComparison.OrdinalIgnoreCase) && (Node == "" || c.Node.Name.Equals(Node, StringComparison.OrdinalIgnoreCase));
    }
    static readonly List<One> all = [];

    /// <summary>Once the game has built its world.</summary>
    public static void Take(IEnumerable<string> texts)
    {
        foreach (var text in texts)
        {
            var parts = text.Split('=', 2); var names = parts[0].Split('.');
            if (names is [var alone] && new object[] { World.Picture, World.Weather }.FirstOrDefault(o => Property.Of(o.GetType()).Any(p => p.Name.Equals(alone, StringComparison.OrdinalIgnoreCase))) is { } owner) names = [owner.GetType().Name, alone];
            if (parts.Length < 2 || names.Length < 2) { Log.Error($"--set {text}: write Weather.Rain=1, Picture.Exposure=1.4, or a component and its value: Robot.Speed=4"); continue; }
            var one = new One(text, string.Join('.', names[..^2]), names[^2], names[^1], parts[1]);
            if (one.Kind.ToLowerInvariant() is "weather" or "picture" && one.Node == "") { Set(one, one.Kind.Equals("weather", StringComparison.OrdinalIgnoreCase) ? World.Weather : World.Picture); continue; }
            var kind = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a.GetReferencedAssemblies().Append(a.GetName()).Any(r => r.Name == typeof(App).Assembly.GetName().Name)).SelectMany(a => a.GetTypes())
                .FirstOrDefault(t => t.IsSubclassOf(typeof(Component)) && t.Name.Equals(one.Kind, StringComparison.OrdinalIgnoreCase));
            if (kind == null) { Log.Error($"--set {text}: there is no component {one.Kind}"); continue; }
            if (kind.GetProperty(one.Field, BindingFlags.Public | BindingFlags.Static | BindingFlags.IgnoreCase) is { } shared) { Try(one, shared.PropertyType, v => shared.SetValue(null, v)); continue; } // one value for the whole kind, such as Mind.Show
            all.Add(one);
        }
        if (all.Count > 0) foreach (var c in World.Everything().SelectMany(n => n.Components).ToList()) Apply(c);
    }
    /// <summary>Before a component starts, so that it starts with the value, and after, in case its start set another.</summary>
    public static void Apply(Component c) { for (int i = 0; i < all.Count; ++i) if (all[i].Fits(c)) { all[i].On.Add(c.Node.Name); Set(all[i], c); } }
    /// <summary>At the end: a value that found nobody is a mistake, and the picture does not show what was asked for.</summary>
    public static void Close()
    {
        foreach (var one in all) if (!one.Met) Log.Error($"--set {one.Text}: nothing in this world had a {one.Kind}{(one.Node == "" ? "" : $" on a node called {one.Node}")}, until the end");
            else if (one.On.Count > 1 && one.Node == "") Log.Info($"--set {one.Text} changed every {one.Kind}: {string.Join(", ", one.On.Take(8))}{(one.On.Count > 8 ? $" and {one.On.Count - 8} more" : "")}. Only one of them: {one.On.First()}.{one.Kind}.{one.Field}={one.Value}");
        all.Clear();
    }

    static void Set(One one, object target)
    {
        var known = Property.Of(target.GetType()); var p = known.FirstOrDefault(p => p.Name.Equals(one.Field, StringComparison.OrdinalIgnoreCase));
        if (p == null) { one.Bad = true; Log.Error($"--set {one.Text}: {one.Kind} has no {one.Field}. It has {string.Join(", ", known.Select(k => k.Name))}"); return; }
        Try(one, p.Type, v => { if (target is Picture picture && v is Quality q) picture.Apply(q); else p.Set(target, v); }); // the quality decides about all the others
    }
    static void Try(One one, Type type, Action<object> set)
    {
        try
        {
            var v = one.Value; float F(string t) => float.Parse(t, CultureInfo.InvariantCulture);
            set(type == typeof(float) ? F(v) : type == typeof(int) ? int.Parse(v) : type == typeof(bool) ? v is "1" or "true" : type == typeof(string) ? v : type.IsEnum ? Enum.TryParse(type, v, true, out var e) ? e : throw new ArgumentException($"{one.Field} is one of {string.Join(", ", Enum.GetNames(type))}")
                : type == typeof(Color) ? Color.Parse(v) : type == typeof(Vector3) ? new Vector3([.. v.Split(':').Select(F)]) : throw new ArgumentException($"{one.Field} cannot be set from the command line"));
        }
        catch (Exception wrong) when (wrong is FormatException or ArgumentException) { one.Bad = true; Log.Error($"--set {one.Text}: {wrong.Message}"); }
    }
}
