using System.Buffers.Binary;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
namespace Ara;

/// <summary>Values as few bytes, for the network. Reading trusts nothing: whatever does not fit throws, and the sender is dropped.</summary>
sealed class Wire
{
    public byte[] Data; public int At; int end;
    public Wire(int room = 256) => Data = new byte[room];
    public Wire(byte[] data, int from, int length) { Data = data; At = from; end = from + length; }
    public int Left => end - At;
    public byte[] Taken => Data.AsSpan(0, At).ToArray();
    public void Restart() => At = 0;
    Span<byte> Room(int n) { if (At + n > Data.Length) Array.Resize(ref Data, Math.Max(Data.Length * 2, At + n)); var s = Data.AsSpan(At, n); At += n; return s; }
    public ReadOnlySpan<byte> Take(int n) { if (n < 0 || n > Left) throw new InvalidDataException("cut short"); var s = Data.AsSpan(At, n); At += n; return s; }

    public void Byte(int v) => Room(1)[0] = (byte)v;
    public int Byte() => Take(1)[0];
    public void Short(int v) => BinaryPrimitives.WriteUInt16LittleEndian(Room(2), (ushort)v);
    public ushort Short() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
    public void Long(ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(Room(8), v);
    public ulong Long() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));
    /// <summary>Seconds to a tenth of a millisecond. Good for five days.</summary>
    public void Time(double t) { uint v = (uint)(long)(t * 10000); Short((int)(v & 0xffff)); Short((int)(v >> 16)); }
    public double Time() => (Short() | (uint)Short() << 16) / 10000.0;
    public void Float(float v) => BinaryPrimitives.WriteSingleLittleEndian(Room(4), v);
    public float Float() { float v = BinaryPrimitives.ReadSingleLittleEndian(Take(4)); return float.IsFinite(v) ? v : 0; }
    /// <summary>Small numbers take one byte.</summary>
    public void Count(ulong v) { while (v > 127) { Byte((int)(v & 127) | 128); v >>= 7; } Byte((int)v); }
    public ulong Count() { ulong v = 0; for (int shift = 0; shift < 64; shift += 7) { int b = Byte(); v |= (ulong)(b & 127) << shift; if (b < 128) return v; } throw new InvalidDataException("a number without end"); }
    /// <summary>How many things follow, which cannot be more than there are bytes.</summary>
    public int Many() { ulong n = Count(); return n <= (ulong)Left ? (int)n : throw new InvalidDataException("cut short"); }
    public void Bytes(ReadOnlySpan<byte> b) { Count((ulong)b.Length); b.CopyTo(Room(b.Length)); }
    public ReadOnlySpan<byte> Bytes() => Take(Many());
    public void Text(string s) => Bytes(Encoding.UTF8.GetBytes(s));
    public string Text() => Encoding.UTF8.GetString(Bytes());
    public void Point(Vector3 v) { Float(v.X); Float(v.Y); Float(v.Z); }
    public Vector3 Point() => new(Float(), Float(), Float());
    /// <summary>A rotation in four bytes, right to about a tenth of a degree.</summary>
    public void Turn(Quaternion q)
    {
        Span<float> c = [q.X, q.Y, q.Z, q.W]; int big = 0; for (int i = 1; i < 4; ++i) if (MathF.Abs(c[i]) > MathF.Abs(c[big])) big = i;
        uint v = (uint)big; float sign = c[big] < 0 ? -1 : 1; for (int i = 0; i < 4; ++i) if (i != big) v = v << 10 | (uint)Math.Clamp((int)MathF.Round((c[i] * sign * MathF.Sqrt(.5f) + .5f) * 1023), 0, 1023);
        BinaryPrimitives.WriteUInt32LittleEndian(Room(4), v);
    }
    public Quaternion Turn()
    {
        uint v = BinaryPrimitives.ReadUInt32LittleEndian(Take(4)); int big = (int)(v >> 30); Span<float> c = stackalloc float[4]; float left = 1;
        for (int i = 3; i >= 0; --i) if (i != big) { c[i] = ((v & 1023) / 1023f - .5f) / MathF.Sqrt(.5f); v >>= 10; left -= c[i] * c[i]; }
        c[big] = MathF.Sqrt(MathF.Max(0, left)); return Quaternion.Normalize(new(c[0], c[1], c[2], c[3]));
    }

    // ---- any value, by its type. Both sides know the type, so only the values travel.
    public void Value(object? v, Type t)
    {
        if (Nullable.GetUnderlyingType(t) is { } inner) { Byte(v == null ? 0 : 1); if (v != null) Value(v, inner); return; }
        if (t.IsEnum) { Whole(Convert.ToInt64(v)); return; }
        switch (v)
        {
            case bool b: Byte(b ? 1 : 0); return;
            case float f: Float(f); return;
            case double d: Long(BitConverter.DoubleToUInt64Bits(d)); return;
            case ulong u: Count(u); return;
            case char c: Count(c); return;
            case byte or sbyte or short or ushort or int or uint or long: Whole(Convert.ToInt64(v)); return;
            case Vector2 a: Float(a.X); Float(a.Y); return;
            case byte[] a: Bytes(a); return;
            case Vector3 a: Point(a); return;
            case Vector4 a: Float(a.X); Float(a.Y); Float(a.Z); Float(a.W); return;
            case Quaternion q: Turn(q); return;
            case Color k: Float(k.R); Float(k.G); Float(k.B); Float(k.A); return;
        }
        if (t == typeof(string)) { Byte(v == null ? 0 : 1); if (v != null) Text((string)v); return; }
        if (t == typeof(Node)) { Thing(v as Node, null, t); return; }
        if (typeof(Component).IsAssignableFrom(t)) { Thing((v as Component)?.node, v as Component, t); return; }
        if (Element(t) is { } e) { var list = (IList?)v; Count((ulong)(list?.Count ?? 0)); for (int i = 0; i < (list?.Count ?? 0); ++i) Value(list![i], e); return; }
        if (!t.IsValueType) Byte(v == null ? 0 : 1);
        if (v != null) foreach (var m in Members(t)) Value(m.Get(v), m.Type);
    }
    public object? Value(Type t, int depth = 0)
    {
        if (depth > 12) throw new InvalidDataException("too deep");
        if (Nullable.GetUnderlyingType(t) is { } inner) return Byte() == 0 ? null : Value(inner, depth + 1);
        if (t.IsEnum) return Enum.ToObject(t, Whole());
        if (t == typeof(bool)) return Byte() != 0;
        if (t == typeof(float)) return Float();
        if (t == typeof(double)) return BitConverter.UInt64BitsToDouble(Long());
        if (t == typeof(ulong)) return Count();
        if (t == typeof(char)) return (char)Count();
        if (t.IsPrimitive) { long w = Whole(); unchecked { return t == typeof(int) ? (int)w : t == typeof(uint) ? (uint)w : t == typeof(long) ? w : t == typeof(byte) ? (byte)w : t == typeof(short) ? (short)w : t == typeof(ushort) ? (ushort)w : (object)(sbyte)w; } }
        if (t == typeof(Vector2)) return new Vector2(Float(), Float());
        if (t == typeof(Vector3)) return Point();
        if (t == typeof(Vector4)) return new Vector4(Float(), Float(), Float(), Float());
        if (t == typeof(Quaternion)) return Turn();
        if (t == typeof(Color)) return new Color(Float(), Float(), Float(), Float());
        if (t == typeof(string)) return Byte() == 0 ? null : Text();
        if (t == typeof(Node) || typeof(Component).IsAssignableFrom(t)) return Thing(t);
        if (t == typeof(byte[])) return Bytes().ToArray();
        if (Element(t) is { } e)
        {
            int n = Many(); var array = Array.CreateInstance(e, n); for (int i = 0; i < n; ++i) array.SetValue(Value(e, depth + 1), i);
            if (t.IsArray) return array; var list = (IList)Activator.CreateInstance(t)!; foreach (var x in array) list.Add(x); return list;
        }
        if (!t.IsValueType && Byte() == 0) return null;
        var o = RuntimeHelpers.GetUninitializedObject(t); foreach (var m in Members(t)) m.Set(o, Value(m.Type, depth + 1)); return o;
    }
    void Whole(long v) => Count((ulong)(v << 1 ^ v >> 63));
    long Whole() { ulong u = Count(); return (long)(u >> 1) ^ -(long)(u & 1); }
    static Type? Element(Type t) => t.IsArray ? t.GetElementType() : t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) ? t.GetGenericArguments()[0] : null;

    /// <summary>A shared node, or a component on or below one: its number, and which of its kind it is.</summary>
    void Thing(Node? n, Component? c, Type t)
    {
        var s = n is { Alive: true } ? n.Above<Shared>() : null; Count(s?.id ?? 0); if (s == null || c == null) return;
        int i = 0; foreach (var other in s.Node.Below<Component>()) if (t.IsInstanceOfType(other)) { if (other == c) break; ++i; }
        Byte(i);
    }
    object? Thing(Type t)
    {
        uint id = (uint)Count(); if (id == 0) return null;
        var s = Net.Find(id); if (t == typeof(Node)) return s?.Node;
        int which = Byte(); return s?.Node.Below<Component>().Where(t.IsInstanceOfType).ElementAtOrDefault(which);
    }

    static readonly Dictionary<Type, Property[]> members = [];
    static Property[] Members(Type t)
    {
        if (members.TryGetValue(t, out var known)) return known;
        var found = t.GetMembers(BindingFlags.Public | BindingFlags.Instance).Where(m => m is FieldInfo || m is PropertyInfo { CanRead: true, CanWrite: true } p && p.GetIndexParameters().Length == 0).OrderBy(m => m.MetadataToken).Select(m => new Property(m)).ToArray();
        foreach (var m in found) if (Unknown(m.Type)) throw new NotSupportedException($"{t.Name}.{m.Name}: a {m.Type.Name} cannot travel over the network");
        return members[t] = found.Length > 0 ? found : t.GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Length == 0 ? found : throw new NotSupportedException($"{t.Name} has no public fields to send");
    }
    static bool Unknown(Type t) => t.IsAbstract && !t.IsArray || t.IsPointer || typeof(Delegate).IsAssignableFrom(t) || t == typeof(object) || t == typeof(nint) || t == typeof(nuint);
    /// <summary>The same for a name in every build of a game.</summary>
    public static uint Hash(string s) { uint h = 2166136261; foreach (char c in s) h = (h ^ c) * 16777619; return h; }
}
