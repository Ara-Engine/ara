using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
namespace Ara;

/// <summary>Someone in a network game, yourself included. Number 0 is the host.</summary>
public sealed class Peer
{
    public int Number { get; internal init; }
    public string Name { get; internal set; } = "";
    public bool Me => Number == Net.Me;
    /// <summary>Seconds until an answer comes back. The host knows it for everyone, a guest for the host.</summary>
    public float Ping { get; internal set; }
    public override string ToString() => Name;
}

/// <summary>A game somewhere in the local network.</summary>
public readonly record struct Found(string Address, int Port, string Name, int Players, int Room);

/// <summary>Games for several people. One of them hosts and plays along, the others join by address or pick from Nearby.
/// Every machine runs the whole game. Things with a Shared component belong to somebody: their machine moves them and decides about them, and all others see the same.
/// Alone, you are the host and own everything, so a game written for the network also works without one.</summary>
public static class Net
{
    public const int Port = 7777;
    enum Mode { Alone, Joining, Host, Guest }
    static Mode state;
    /// <summary>In a game with others, or open to them.</summary>
    public static bool On => state is Mode.Host or Mode.Guest;
    /// <summary>This one opened the game that the others joined.</summary>
    public static bool Hosting => state == Mode.Host;
    /// <summary>Trying to join.</summary>
    public static bool Joining => state == Mode.Joining;
    /// <summary>This machine decides what belongs to nobody: rounds, scores, monsters. True for the host, and when you play alone.</summary>
    public static bool Decides => state != Mode.Guest;
    /// <summary>Your number. The host is 0.</summary>
    public static int Me { get; private set; }
    /// <summary>What others call you.</summary>
    public static string Name { get; set { field = value.Trim() is { Length: > 0 } s ? s[..Math.Min(24, s.Length)] : "Player"; if (peers.Find(p => p.Me) is { } me) me.Name = field; } } = "Player";
    /// <summary>How many may play, the host included.</summary>
    public static int Room { get; set; } = 8;
    /// <summary>Raise it when old and new builds of your game do not understand each other. They cannot meet then.</summary>
    public static int Version { get; set; }
    static readonly List<Peer> peers = [new() { Number = 0, Name = "Player" }];
    /// <summary>Everyone in the game. Only you when you play alone.</summary>
    public static IReadOnlyList<Peer> Peers => peers;
    public static Peer? Who(int number) => peers.Find(p => p.Number == number);
    /// <summary>Somebody else came or went.</summary>
    public static event Action<Peer>? Came, Went;
    /// <summary>You are in: as the host, or as a guest whose host said yes.</summary>
    public static event Action? Began;
    /// <summary>The game with the others is over for you, with the reason in words. "" when you left yourself.</summary>
    public static event Action<string>? Ended;

    // ---- starting and leaving
    static Socket? socket; static readonly Dictionary<SocketAddress, Line> lines = []; static readonly SocketAddress from = new(AddressFamily.InterNetwork);
    static readonly byte[] buffer = new byte[2048]; static readonly Stopwatch clock = Stopwatch.StartNew(); internal static double Now => clock.Elapsed.TotalSeconds;
    static ulong ticket; static double asked, began, sent; static IPEndPoint? host; static ulong Game => Wire.Hash(App.Title + "/1/" + Version);
    const uint Magic = 0x314C_4E45; enum Packet : byte { Hello = 1, Welcome, Refuse, Data, Bye, Look, Here }
    /// <summary>The port others join, once you host.</summary>
    public static int HostPort { get; private set; }

    /// <summary>Open the game to others. What already exists stays, and guests get to see it. False when the network refuses.</summary>
    public static bool Host(int port = Port)
    {
        Leave();
        // The next ports too, so that two games can run on one computer
        for (int p = port; p < port + Ports; ++p) try { socket = Make(p); HostPort = ((IPEndPoint)socket.LocalEndPoint!).Port; break; } catch (SocketException) when (p < port + Ports - 1) { } catch (SocketException e) { Log.Warn($"Cannot host on port {port}: {e.Message}"); return false; }
        state = Mode.Host; began = Now; Began?.Invoke(); return true;
    }
    const int Ports = 4;
    static Socket Make(int port)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false, ReceiveBufferSize = 1 << 20, SendBufferSize = 1 << 20, EnableBroadcast = true };
        if (OperatingSystem.IsWindows()) s.IOControl(-1744830452, [0], null); // a player who is gone must not close the socket
        try { s.Bind(new IPEndPoint(IPAddress.Any, port)); return s; } catch { s.Dispose(); throw; }
    }
    /// <summary>Join a game: "192.168.1.20", "play.example.org" or with a port, "10.0.0.5:7778". Began or Ended tells how it went. Over the internet the host's router has to pass the port on, or everyone uses a virtual network.</summary>
    public static void Join(string address, int port = Port)
    {
        Leave(); state = Mode.Joining; began = Now; asked = 0; host = null; ticket = (ulong)Random.Shared.NextInt64(1, long.MaxValue);
        if (address.LastIndexOf(':') is > 0 and var colon && int.TryParse(address[(colon + 1)..], out int given)) (address, port) = (address[..colon], given);
        var mine = ticket;
        Task.Run(async () =>
        {
            try { var found = await Dns.GetHostAddressesAsync(address, AddressFamily.InterNetwork); if (mine == ticket) host = new(found[0], port); }
            catch (Exception) { if (mine == ticket) reason = $"There is no {address}"; }
        });
        try { socket = Make(0); } catch (SocketException e) { End(e.Message); }
    }
    static volatile string? reason;
    /// <summary>Go back to playing alone. What belonged to the others goes with them.</summary>
    public static void Leave() { if (state != Mode.Alone) End(""); }
    static void End(string why)
    {
        var was = state; if (was == Mode.Alone) return;
        var trouble = Trouble; Trouble = null; sent = 0; Speak(); // the last words still go out
        foreach (var (to, line) in lines) for (int i = 0; i < 3; ++i) Plain(Packet.Bye, line.Ticket, to, w => w.Text(was == Mode.Host ? "The host left" : ""));
        Trouble = trouble;
        socket?.Dispose(); socket = null; lines.Clear(); inbox.Clear(); waiting.Clear(); state = Mode.Alone; reason = null; ticket = 0; HostPort = 0; int old = Me; Me = 0;
        if (was != Mode.Joining)
        {
            foreach (var t in things.Values.ToArray()) { if (t.Owner != old && t.kind != null && !t.Stays) t.Node.Destroy(); else { t.Owner = 0; t.Settle(); } }
            var gone = peers.Where(p => p.Number != old).ToArray(); clocks.Clear(); peers.Clear(); peers.Add(new() { Number = 0, Name = Name }); foreach (var p in gone) Went?.Invoke(p);
        }
        Ended?.Invoke(why);
    }
    /// <summary>For a program that starts over.</summary>
    internal static void Reset() { Leave(); kinds.Clear(); hearers.Clear(); things.Clear(); Came = Went = null; Began = null; Ended = null; placed = made = 0; Own(); }

    // ---- games nearby
    static Socket? eyes; static double looked; static readonly Dictionary<(string, int), (Found game, double seen)> nearby = [];
    /// <summary>Open games in the local network and on this computer. Reading it keeps it up to date, so just list it in your menu.</summary>
    public static IEnumerable<Found> Nearby
    {
        get
        {
            wanted = Now; try { eyes ??= Make(0); } catch (SocketException) { return []; }
            return nearby.Values.Where(n => Now - n.seen < 3.5).Select(n => n.game).OrderBy(g => g.Name, StringComparer.Ordinal).ToArray();
        }
    }
    static double wanted = -9;
    static void Look()
    {
        if (eyes == null) return;
        if (Now - wanted > 5) { eyes.Dispose(); eyes = null; nearby.Clear(); return; }
        if (Now - looked > 1) { looked = Now; for (int p = Port; p < Port + Ports; ++p) foreach (var a in (IPAddress[])[IPAddress.Broadcast, IPAddress.Loopback]) Plain(Packet.Look, 0, new IPEndPoint(a, p).Serialize(), w => w.Long(Game), eyes); }
        while (Get(eyes) is { } r && r.kind == Packet.Here) try
        {
            var at = (IPEndPoint)new IPEndPoint(0, 0).Create(from); if (r.w.Long() != Game) continue; var g = new Found(at.Address.ToString(), at.Port, r.w.Text(), r.w.Byte(), r.w.Byte());
            // The same game answers by several ways: the one through this computer is the best
            if (g.Address == "127.0.0.1") foreach (var k in nearby.Keys.Where(k => k.Item2 == g.Port && nearby[k].game.Name == g.Name && k.Item1 != g.Address).ToArray()) nearby.Remove(k); else if (nearby.TryGetValue(("127.0.0.1", g.Port), out var near) && Now - near.seen < 3.5 && near.game.Name == g.Name) continue;
            nearby[(g.Address, g.Port)] = (g, Now);
        } catch (InvalidDataException) { }
    }

    // ---- packets. Every one starts with four letters, what it is and the number both sides agreed on.
    static readonly Wire packet = new(1400);
    static void Plain(Packet kind, ulong ticket, SocketAddress to, Action<Wire>? more = null, Socket? through = null) { Head(kind, ticket); more?.Invoke(packet); Put(through ?? socket, packet, to); }
    static Wire Head(Packet kind, ulong ticket) { packet.Restart(); packet.Short(unchecked((int)Magic)); packet.Short((int)(Magic >> 16)); packet.Byte((int)kind); packet.Long(ticket); return packet; }
    static void Put(Socket? s, Wire w, SocketAddress to)
    {
        if (s == null) return; Traffic += w.At;
        if (Trouble is { } t && s != eyes) { if (Random.Shared.NextSingle() < t.Loss) return; if (t.Delay > 0) { late.Enqueue((Now + t.Delay, w.Taken, to), Now + t.Delay * (1 + Random.Shared.NextDouble() * .3)); return; } }
        try { s.SendTo(w.Data.AsSpan(0, w.At), SocketFlags.None, to); } catch (SocketException) { }
    }
    /// <summary>Bytes sent so far.</summary>
    public static long Traffic { get; private set; }
    /// <summary>Makes the network worse on purpose, to see how your game feels far away: seconds every packet takes longer, and the share that never arrives.</summary>
    public static (float Delay, float Loss)? Trouble { get; set; }
    static readonly PriorityQueue<(double at, byte[] data, SocketAddress to), double> late = new();
    static (Packet kind, ulong ticket, Wire w)? Get(Socket s)
    {
        while (true)
        {
            int n; try { if (s.Available == 0) return null; n = s.ReceiveFrom(buffer, SocketFlags.None, from); } catch (SocketException) { continue; } catch (ObjectDisposedException) { return null; }
            if (n < 13 || BinaryPrimitives.ReadUInt32LittleEndian(buffer) != Magic) continue;
            var w = new Wire(buffer, 4, n - 4); return ((Packet)w.Byte(), w.Long(), w);
        }
    }

    /// <summary>Once a frame: take in what has arrived.</summary>
    internal static void Receive()
    {
        Look(); if (socket == null) return;
        if (state == Mode.Joining)
        {
            if (reason is { } no) { End(no); return; }
            if (host != null && asked == 0) began = Now; // loading does not count as waiting for an answer
            if (host != null && Now - asked > .25) { asked = Now; Plain(Packet.Hello, ticket, host.Serialize(), w => { w.Long(Game); w.Text(Name); }); }
        }
        while (late.TryPeek(out var l, out var due) && due <= Now) { late.Dequeue(); try { socket.SendTo(l.data, SocketFlags.None, l.to); } catch (SocketException) { } }
        while (socket != null && Get(socket) is { } r)
        {
            lines.TryGetValue(from, out var line); if (line != null && line.Ticket != r.ticket && r.kind is Packet.Data or Packet.Bye) continue;
            try
            {
                switch (r.kind)
                {
                    case Packet.Look when state == Mode.Host && r.w.Long() == Game: Plain(Packet.Here, 0, from, w => { w.Long(Game); w.Text(Name); w.Byte(peers.Count); w.Byte(Room); }); break;
                    case Packet.Hello when state == Mode.Host: Hello(line, r.ticket, r.w); break;
                    case Packet.Welcome when state == Mode.Joining && r.ticket == ticket: Welcome(r.w); break;
                    case Packet.Refuse when state == Mode.Joining && r.ticket == ticket: End(r.w.Text()); return;
                    case Packet.Data when line != null: line.Take(r.w, inbox); break;
                    case Packet.Bye when line != null: Drop(from, line, r.w.Text()); break;
                }
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException) { if (line != null) Drop(from, line, "The connection broke"); }
        }
        if (state == Mode.Joining && asked > 0 && Now - began > 8) { End("No answer"); return; }
        foreach (var (to, line) in lines.ToArray()) if (Now - line.Heard > 10) Drop(to, line, "The connection was lost");
    }
    static void Hello(Line? line, ulong ticket, Wire w)
    {
        if (w.Long() != Game) { Plain(Packet.Refuse, ticket, from, w => w.Text("The host plays another version")); return; }
        var name = w.Text(); if (name.Length > 24) name = name[..24];
        if (line != null && line.Ticket != ticket) { Drop(from, line, ""); line = null; }
        if (line == null)
        {
            if (peers.Count >= Room) { Plain(Packet.Refuse, ticket, from, w => w.Text("The game is full")); return; }
            int number = 1; while (peers.Exists(p => p.Number == number)) ++number;
            var to = new SocketAddress(AddressFamily.InterNetwork, from.Size); from.Buffer.CopyTo(to.Buffer);
            var peer = new Peer { Number = number, Name = name }; lines[to] = line = new(ticket, peer);
            peers.Add(peer); People();
            foreach (var t in things.Values) { if (t.kind != null) line.Say(Birth(t)); else if (t.Owner != 0) line.Say(Ownership(t)); line.Owe(t, ulong.MaxValue); }
            foreach (uint id in lost) line.Say(Of(Op.Gone, w => w.Count(id)));
            Came?.Invoke(peer);
        }
        Plain(Packet.Welcome, ticket, from, w => w.Byte(line.Peer.Number));
    }
    static void Welcome(Wire w)
    {
        Me = w.Byte(); state = Mode.Guest; made = (uint)Random.Shared.Next(1 << 22); // numbers of somebody who was here before must not come back
        // What this machine made while it was alone gives way to the host's
        foreach (var t in things.Values.ToArray()) if (t.kind != null) { t.over = true; t.Node.Destroy(); } else t.Settle();
        var to = new SocketAddress(AddressFamily.InterNetwork, from.Size); from.Buffer.CopyTo(to.Buffer);
        var line = new Line(ticket, new() { Number = 0, Name = "Host" }); lines[to] = line; peers.Clear(); peers.Add(line.Peer); peers.Add(new() { Number = Me, Name = Name }); Together.Joined(); Began?.Invoke();
    }
    static void Drop(SocketAddress to, Line line, string why)
    {
        if (state != Mode.Host) { End(why == "" ? "The host left" : why); return; }
        if (why != "") Plain(Packet.Bye, line.Ticket, to, w => w.Text(why));
        lines.Remove(lines.Keys.First(k => k.Equals(to))); inbox.RemoveAll(m => m.line == line); peers.Remove(line.Peer); People();
        foreach (var t in things.Values.Where(t => t.Owner == line.Peer.Number).ToArray()) if (t.kind != null && !t.Stays) t.Node.Destroy(); else Hand(t, 0);
        clocks.Remove(line.Peer.Number); Went?.Invoke(line.Peer);
    }

    // ---- what is said for sure and in order
    enum Op : byte { People = 1, Born, Gone, Owner, Call }
    static readonly List<(Line line, byte[] data)> inbox = []; static readonly Wire scratch = new();
    static byte[] Of(Op op, Action<Wire> write) { scratch.Restart(); scratch.Byte((int)op); write(scratch); return scratch.Taken; }
    static void Tell(byte[] data, Line? except = null) { foreach (var l in lines.Values) if (l != except) l.Say(data); }
    static void People() => Tell(Of(Op.People, w => { w.Count((ulong)peers.Count); foreach (var p in peers) { w.Byte(p.Number); w.Text(p.Name); } }));
    static byte[] Birth(Shared t) => Of(Op.Born, w => { w.Count(t.id); w.Byte(t.Owner); w.Byte(t.Stays ? 1 : 0); w.Text(t.kind!); w.Point(t.Node.Position); w.Turn(t.Node.Rotation); t.Tell(w); });
    static byte[] Ownership(Shared t) => Of(Op.Owner, w => { w.Count(t.id); w.Byte(t.Owner); });

    /// <summary>At the start of a tick: do what the others said.</summary>
    internal static void Tick()
    {
        foreach (var c in clocks.Values) c.Tick();
        if (inbox.Count == 0) return;
        var now = inbox.ToArray(); inbox.Clear();
        foreach (var (line, data) in now)
            try { Do(line, new(data, 0, data.Length), data); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException) { if (lines.FirstOrDefault(l => l.Value == line).Key is { } to) Drop(to, line, "The connection broke"); }
    }
    static void Do(Line line, Wire w, byte[] data)
    {
        int who = line.Peer.Number; var op = (Op)w.Byte();
        switch (op)
        {
            case Op.People when state == Mode.Guest:
                var now = new List<(int number, string name)>(); for (int n = w.Many(); n > 0; --n) now.Add((w.Byte(), w.Text()));
                foreach (var p in peers.Where(p => !now.Exists(n => n.number == p.Number)).ToArray()) { peers.Remove(p); clocks.Remove(p.Number); Went?.Invoke(p); }
                foreach (var (number, name) in now) if (Who(number) is { } known) known.Name = name; else { var p = new Peer { Number = number, Name = name }; peers.Add(p); Came?.Invoke(p); }
                peers.Sort((a, b) => a.Number - b.Number); break;
            case Op.Born:
                uint id = (uint)w.Count(); int owner = w.Byte(); bool stays = w.Byte() != 0; var kind = w.Text(); var at = w.Point(); var turn = w.Turn();
                if (things.ContainsKey(id) || state == Mode.Host && (id >> 24 != who || owner != who)) break;
                var with = new Dictionary<ushort, byte[]>(); for (int n = w.Many(); n > 0; --n) { ushort key = w.Short(); with[key] = w.Bytes().ToArray(); }
                if (Make(kind, id, owner, stays, at, turn) is { } born) { foreach (var (key, value) in with) born.Hear(key, value); if (state == Mode.Host) Tell(data, line); } break;
            case Op.Gone:
                id = (uint)w.Count(); waiting.Remove(id); if (Find(id) is not { } t) { if (state == Mode.Guest && (id & 0xff80_0000) == 0x80_0000) Wait(id).gone = true; break; } if (state == Mode.Host && t.Owner != who) break;
                t.over = true; t.Node.Destroy(); if (state == Mode.Host) { if (t.kind == null) lost.Add(id); Tell(data, line); } break;
            case Op.Owner:
                id = (uint)w.Count(); owner = w.Byte(); if (Find(id) is not { } mine) { if (state == Mode.Guest) Wait(id).owner = owner; break; }
                if (state == Mode.Host) { if (Who(owner) != null && (owner == who || mine.Owner == who)) Hand(mine, owner); break; }
                // Granted: what the host was told while it did not know yet counts again
                if (owner == Me) { waiting.Remove(id); line.Owe(mine, ulong.MaxValue); }
                mine.Belongs(owner); break;
            case Op.Call:
                uint type = (uint)w.Long(); int by = w.Byte(), to = w.Byte(); if (state == Mode.Host) { by = who; data[9] = (byte)who; }
                if (state == Mode.Host && to != 0) { if (to == All) Tell(data, line); else { lines.Values.FirstOrDefault(l => l.Peer.Number == to)?.Say(data); break; } }
                Heard(type, w, by); break;
        }
    }

    // ---- messages
    const int All = 255; static readonly Dictionary<uint, (Type type, List<(Component? by, Delegate act, Action<object, int> call)> list)> hearers = [];
    /// <summary>Do something whenever a message of this type arrives, with the number of whoever sent it. Components use their own Hear, which ends with them.
    /// A message is any small record: record struct Goal(int Team, Node Ball).</summary>
    public static void Hear<T>(Action<T, int> act) where T : notnull => Hear(act, null);
    internal static void Hear<T>(Action<T, int> act, Component? by) where T : notnull
    {
        uint key = Wire.Hash(typeof(T).FullName!); if (!hearers.TryGetValue(key, out var h)) hearers[key] = h = (typeof(T), []);
        h.list.Add((by, act, (o, from) => act((T)o, from)));
    }
    /// <summary>Tell everyone, yourself included, or only the player with that number. It arrives for sure, and in the order it was sent.
    /// Shared nodes and their components can be part of a message. They are null for whoever does not have them any more.</summary>
    public static void Send<T>(T message, int? to = null) where T : notnull
    {
        uint key = Wire.Hash(typeof(T).FullName!);
        if (On && to != Me) { var data = Of(Op.Call, w => { w.Long(key); w.Byte(Me); w.Byte(to ?? All); w.Value(message, typeof(T)); }); if (state == Mode.Guest || to == null) Tell(data); else lines.Values.FirstOrDefault(l => l.Peer.Number == to)?.Say(data); }
        if ((to ?? Me) == Me) Raise(key, message, Me);
    }
    /// <summary>Tell everyone but yourself. For the engine, which has done its part already.</summary>
    internal static void Others<T>(T message) where T : notnull { if (On) { uint key = Wire.Hash(typeof(T).FullName!); Tell(Of(Op.Call, w => { w.Long(key); w.Byte(Me); w.Byte(All); w.Value(message, typeof(T)); })); } }
    static void Heard(uint key, Wire w, int by)
    {
        if (own.TryGetValue(key, out var mine)) mine(w, by); else if (hearers.TryGetValue(key, out var h) && w.Value(h.type) is { } message) Raise(key, message, by);
    }
    static void Raise(uint key, object message, int by)
    {
        if (own.ContainsKey(key) || !hearers.TryGetValue(key, out var h)) return;
        h.list.RemoveAll(l => l.by is { Alive: false });
        foreach (var l in h.list.ToArray()) if (l.by != null) World.Guard(l.by, () => l.call(message, by)); else try { l.call(message, by); } catch (Exception e) { Log.Error($"Hearing {h.type.Name}: {e}"); App.Failures++; }
    }

    // ---- what the engine tells by itself: blows, shots, blasts and what breaks
    /// <summary>True while something is shown that happened on another machine. It looks and sounds the same but hurts nobody: whoever did it says who was hurt.</summary>
    internal static bool Echo;
    static readonly Dictionary<uint, Action<Wire, int>> own = [];
    internal static void Own<T>(Action<T, int> act) where T : struct => own[Wire.Hash(typeof(T).FullName!)] = (w, by) => { var m = (T)w.Value(typeof(T))!; bool was = Echo; Echo = true; try { act(m, by); } finally { Echo = was; } };
    static void Own() { if (own.Count == 0) { Combat.Listen(); Together.Listen(); } }
    /// <summary>Tell one of the others something that the engine does by itself.</summary>
    internal static void Only<T>(T message, int to) where T : struct { if (On && to != Me) { uint key = Wire.Hash(typeof(T).FullName!); var data = Of(Op.Call, w => { w.Long(key); w.Byte(Me); w.Byte(to); w.Value(message, typeof(T)); }); if (state == Mode.Guest) Tell(data); else lines.Values.FirstOrDefault(l => l.Peer.Number == to)?.Say(data); } }

    // ---- things
    internal static readonly Dictionary<uint, Shared> things = []; static readonly Dictionary<string, Action<Node>> kinds = []; static uint made, placed; static readonly HashSet<uint> lost = [];
    internal sealed class Early { public int owner = -1; public bool gone; public readonly Dictionary<ushort, byte[]> slots = []; }
    static readonly Dictionary<uint, Early> waiting = [];
    internal static Shared? Find(uint id) => things.GetValueOrDefault(id);
    static Early Wait(uint id) { if (waiting.Count > 20000) waiting.Clear(); if (!waiting.TryGetValue(id, out var e)) waiting[id] = e = new(); return e; }
    internal static Early? Waited(uint id) => waiting.Remove(id, out var e) ? e : null;
    /// <summary>Say how something is made that can appear during the game: a player, a monster, a ball. Do this at the start, the same on every machine.
    /// The node already has its Shared, so Mine tells whether it is yours.</summary>
    public static void Kind(string name, Action<Node> make) => kinds[name] = make;
    /// <summary>Make one of a kind on every machine. It belongs to you, or to the player you name if you are the host. What setup gives to its Synced values, a name or a colour, is there from the start for everyone.</summary>
    public static Node Spawn(string kind, Vector3 at, Quaternion? turn = null, int? owner = null, Action<Node>? setup = null)
    {
        if (owner is { } o && o != Me && !Decides) throw new InvalidOperationException("Only the host makes things for others");
        var t = Make(kind, (uint)Me << 24 | ++made & 0x7fffff, owner ?? Me, false, at, turn ?? Quaternion.Identity) ?? throw new ArgumentException($"There is no kind called {kind}. Say how it is made with Net.Kind first");
        setup?.Invoke(t.Node); Tell(Birth(t)); foreach (var l in lines.Values) l.Owe(t, ulong.MaxValue); return t.Node;
    }
    static Shared? Make(string kind, uint id, int owner, bool stays, Vector3 at, Quaternion turn)
    {
        if (!kinds.TryGetValue(kind, out var make)) { Log.Error($"Another machine made a {kind}, but nothing here says how: Net.Kind(\"{kind}\", …)"); return null; }
        var n = World.Spawn(kind, at, turn); var t = n.Add<Shared>(s => { s.id = id; s.kind = kind; s.Owner = owner; s.Stays = stays; }); things[id] = t; make(n); t.Prepare(); return t;
    }
    /// <summary>Things that every machine makes by itself, such as the doors of a level, are known by the order they start in.</summary>
    internal static uint Place(Shared t) { uint id = 0x80_0000 | ++placed; things[id] = t; return id; }
    internal static void Cleared() { placed = 0; lost.Clear(); waiting.Clear(); }
    internal static void Lost(Shared t)
    {
        if (!things.TryGetValue(t.id, out var known) || known != t) return; things.Remove(t.id); foreach (var l in lines.Values) l.Forget(t);
        if (!On || t.over || !t.Mine) return; if (state == Mode.Host && t.kind == null) lost.Add(t.id); uint id = t.id; Tell(Of(Op.Gone, w => w.Count(id)));
    }
    /// <summary>The host gives something to somebody, a guest asks for it.</summary>
    internal static void Hand(Shared t, int to) { t.Belongs(to); if (On) Tell(Ownership(t)); }

    // ---- what changes all the time
    internal sealed class Clock
    {
        double offset = double.NaN, uneven, play = double.NaN;
        public void Heard(double t) { double d = Now - t; if (double.IsNaN(offset)) offset = d; offset = d < offset ? d : offset + (d - offset) * .003; uneven += (Math.Abs(d - offset) - uneven) * .06; }
        /// <summary>The moment that is shown: a little in the past, so that there is always a next place to move to.</summary>
        public double At => play;
        public void Tick() { double want = Now - offset - Math.Min(.3, 1.6 / Rate + uneven * 2); if (double.IsNaN(play) || Math.Abs(want - play) > .3) play = want; else play += Time.Step * (1 + Math.Clamp((want - play) * 2, -.12, .12)); }
    }
    internal const double Rate = 30; static readonly Dictionary<int, Clock> clocks = [];
    internal static Clock ClockOf(int owner) => clocks.TryGetValue(owner, out var c) ? c : clocks[owner] = new();
    /// <summary>State of a thing that arrived: from its owner, or from the host for all others.</summary>
    internal static void State(Line line, Wire w)
    {
        uint id = (uint)w.Count(); int n = w.Byte(); var t = Find(id); bool good = t != null && (state == Mode.Host ? t.Owner == line.Peer.Number : !t.Mine);
        for (int i = 0; i < n; ++i)
        {
            ushort slot = w.Short(); var data = w.Bytes(); if (t == null || !t.started) { if (state == Mode.Guest || id >> 24 == line.Peer.Number) Wait(id).slots[slot] = data.ToArray(); continue; }
            if (state == Mode.Guest && t.Mine) { Wait(id).slots[slot] = data.ToArray(); continue; } // it went to somebody else, and that news is still on its way
            if (good && t.Hear(slot, data.ToArray()) is >= 0 and var k) foreach (var l in lines.Values) if (l != line) l.Owe(t, 1ul << k);
        }
    }
    /// <summary>Once a frame: tell the others, thirty times a second.</summary>
    internal static void Speak()
    {
        if (!On || Now - sent < 1 / Rate - .004) return;
        sent = Now; foreach (var t in things.Values) if (t.started && t.Mine) { ulong news = t.News(); if (news != 0) foreach (var l in lines.Values) l.Owe(t, news); }
        foreach (var (to, line) in lines) { line.Speak(w => Put(socket, w, to), () => Head(Packet.Data, line.Ticket)); line.Peer.Ping = line.Ping; }
    }
    /// <summary>Captures run as fast as they can, but with others there is only real time.</summary>
    internal static void Pace(float dt) { if (state == Mode.Alone) { pace = Now; return; } pace = Math.Max(pace + dt, Now - .1); while (pace > Now) Thread.Sleep(1); }
    static double pace;
}

/// <summary>One connection. Every packet has a number, and the other side says which ones it got. Nothing is sent again blindly:
/// of a message that was lost every byte is repeated, of a place or a value only what it is by now.</summary>
sealed class Line(ulong ticket, Peer peer)
{
    const int Most = 1200, Window = 600, Piece = 1000;
    public readonly ulong Ticket = ticket; public readonly Peer Peer = peer; public double Heard = Net.Now; public float Ping;
    sealed class Part { public ushort id; public byte[] data = []; public int from, length; public bool last, away, done; }
    sealed class Sent { public int number = -1; public double at; public readonly List<Part> parts = []; public readonly List<(Shared thing, ulong slots)> states = []; }
    readonly Sent[] log = [.. Enumerable.Range(0, 1024).Select(_ => new Sent())]; readonly List<Part> parts = []; readonly Dictionary<Shared, ulong> owed = []; readonly List<Shared> order = [];
    int next = 1, checkedTo = 1, latest, turn; ulong got; ushort nextPart, wanted; bool answer; double spoke;
    readonly Dictionary<ushort, (byte[] data, bool last)> early = []; readonly List<byte> whole = [];

    public void Say(byte[] data) { for (int at = 0; at < data.Length || at == 0; at += Piece) { int n = Math.Min(Piece, data.Length - at); parts.Add(new() { id = nextPart++, data = data, from = at, length = n, last = at + n >= data.Length }); } }
    public void Owe(Shared t, ulong slots) { slots &= t.All; if (!t.started) slots = ulong.MaxValue; if (owed.TryGetValue(t, out var had)) owed[t] = had | slots; else { owed[t] = slots; order.Add(t); } }
    public void Forget(Shared t) { if (owed.Remove(t)) order.Remove(t); }

    public void Take(Wire w, List<(Line, byte[])> inbox)
    {
        int number = Near(w.Short(), latest); int heardOf = Near(w.Short(), next - 1); ulong which = w.Long(); if (number <= latest) return; // late ones count as lost and come again
        int step = number - latest; got = step > 63 ? 1 : got << step | 1; latest = number; Heard = Net.Now;
        if (heardOf < next)
        {
            for (int i = 0; i < 64 && heardOf - i > 0; ++i) if ((which >> i & 1) != 0 && log[(heardOf - i) & 1023] is var s && s.number == heardOf - i) { Ping = Ping == 0 ? (float)(Net.Now - s.at) : Maths.Lerp(Ping, (float)(Net.Now - s.at), .1f); foreach (var p in s.parts) p.done = true; s.number = -1; s.parts.Clear(); s.states.Clear(); }
            // Older than the newest that arrived, and not on the list: it never will
            for (; checkedTo <= heardOf; ++checkedTo) if (log[checkedTo & 1023] is var s && s.number == checkedTo) Lose(s);
            parts.RemoveAll(p => p.done);
        }
        while (w.Left > 0)
        {
            answer = true;
            if (w.Byte() == 2) { Net.State(this, w); continue; }
            ushort id = w.Short(); bool last = w.Byte() != 0; var data = w.Bytes(); if ((short)(id - wanted) is < 0 or > 2000) continue; early.TryAdd(id, (data.ToArray(), last));
        }
        while (early.Remove(wanted, out var e)) { ++wanted; whole.AddRange(e.data); if (whole.Count > 1 << 21) throw new InvalidDataException("too long"); if (e.last) { inbox.Add((this, whole.ToArray())); whole.Clear(); } }
    }
    static int Near(ushort low, int near) { int v = near & ~0xffff | low; return v - near > 32768 ? v - 65536 : near - v > 32768 ? v + 65536 : v; }
    void Lose(Sent s) { foreach (var p in s.parts) if (!p.done) p.away = false; foreach (var (t, slots) in s.states) if (t.Alive) Owe(t, slots); s.number = -1; s.parts.Clear(); s.states.Clear(); }

    public void Speak(Action<Wire> put, Func<Wire> head)
    {
        for (int packets = 0; packets < 6; ++packets)
        {
            Wire? w = null; Sent s = log[next & 1023];
            Wire Begin() { if (w != null) return w; if (s.number >= 0) Lose(s); w = head(); w.Short(next); w.Short(latest); w.Long(got); s.number = next; s.at = Net.Now; return w; }
            int window = parts.Count > 0 ? parts[0].id : 0;
            foreach (var p in parts)
            {
                if ((ushort)(p.id - window) > Window) break; if (p.away || p.done) continue;
                if (w != null && w.At + p.length + 8 > Most) break;
                Begin().Byte(1); w!.Short(p.id); w.Byte(p.last ? 1 : 0); w.Bytes(p.data.AsSpan(p.from, p.length)); p.away = true; s.parts.Add(p);
            }
            for (int tried = 0, all = order.Count; tried < all && order.Count > 0; ++tried)
            {
                turn = turn >= order.Count ? 0 : turn; var t = order[turn]; if (!t.started) { ++turn; continue; }
                ulong slots = owed[t] & t.All; Begin(); int before = w!.At; w.Byte(2); ulong done = t.Write(w, slots, Most); if (done == 0 && slots != 0) { w.At = before; break; }
                if (slots == 0) w.At = before; else s.states.Add((t, done)); if ((slots & ~done) != 0) { owed[t] = slots & ~done; break; }
                owed.Remove(t); order.RemoveAt(turn);
            }
            if (w == null) { if (packets > 0 || !answer && Net.Now - spoke < .1) return; Begin(); }
            put(w!); ++next; spoke = Net.Now; answer = false;
        }
    }
}

/// <summary>Marks a value that all machines agree on, in any component on a node with Shared. The owner's counts, everyone else receives it. After it changed, Apply runs.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)] public sealed class SyncedAttribute : Attribute;
/// <summary>For components that only run on the machine their Shared node belongs to: reading keys, moving the camera, thinking for a monster. Everywhere else they lie still. Without a network they always run.</summary>
[AttributeUsage(AttributeTargets.Class)] public sealed class OwnerOnlyAttribute : Attribute;

/// <summary>Makes a node the same thing on every machine of a network game. It belongs to one player, whose machine moves it and decides about it. The others see it glide along behind.
/// Net.Spawn adds it by itself. Add it yourself to things that every machine builds alike, such as a door or a crate of the level: those belong to the host until somebody takes them.</summary>
[Menu("Gameplay", "globe")]
public sealed class Shared : Component
{
    /// <summary>The number of the player it belongs to.</summary>
    [Hide] public int Owner { get; internal set; }
    /// <summary>It belongs to you. Always, when you play alone.</summary>
    [Hide] public new bool Mine => Owner == Net.Me;
    /// <summary>Everyone sees where it is. Off for things that never move, or that move the same way by themselves.</summary>
    public bool Moves { get; set; } = true;
    /// <summary>It stays when its owner leaves the game, and goes to the host.</summary>
    public bool Stays { get; set; }
    /// <summary>It went to another player, or came to you.</summary>
    public event Action? Handed;
    internal uint id; internal string? kind; internal bool over;
    /// <summary>Take it over: from now on your machine moves it. For a ball you kick, a car you get into, a crate you push.</summary>
    public void Take() { if (!Mine) Net.Hand(this, Net.Me); }
    /// <summary>Give it to somebody.</summary>
    public void Give(int player) { if (Mine && player != Owner) Net.Hand(this, player); }
    internal void Belongs(int to) { if (Owner != to) { Owner = to; Settle(); } }
    internal void Settle()
    {
        past.Clear(); foreach (var c in Node.Below<Component>()) if (c.hooks.OwnerOnly) c.RefreshEnabled();
        if (Mine) { if (Get<Character>() is { } p) p.Auto = auto; }
        else if (started) { Follow(); if (Net.Waited(id) is { } early) foreach (var (key, data) in early.slots) Hear(key, data); }
        Handed?.Invoke();
    }

    // ---- values: the place is slot 0, the others follow in the order of their names
    sealed class Slot { public ushort key; public Component by = null!; public Property value = null!; public byte[] last = []; }
    Slot[] slots = []; bool ready; byte[] place = []; readonly Wire w = new(64); internal ulong All => slots.Length >= 63 ? ulong.MaxValue : (1ul << slots.Length + 1) - 1;
    /// <summary>Find the values. Before it starts, so that a new thing can be told with them.</summary>
    internal void Prepare()
    {
        if (ready) return; ready = true;
        var found = new List<Slot>();
        foreach (var c in Node.Components)
            for (var t = c.GetType(); t != typeof(Component); t = t!.BaseType)
                foreach (var m in t!.GetMembers(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) if (m.GetCustomAttribute<SyncedAttribute>() != null) found.Add(new() { key = (ushort)(Wire.Hash(t.Name + "." + m.Name) | 1), by = c, value = new(m) });
        slots = [.. found.OrderBy(s => s.key)]; if (slots.Length > 62) { Log.Warn($"{Node.Path}: only 62 values of a node can be Synced, not {slots.Length}"); slots = slots[..62]; }
        for (int i = 1; i < slots.Length; ++i) if (slots[i].key == slots[i - 1].key) Log.Warn($"{Node.Path}: rename {slots[i].by.GetType().Name}.{slots[i].value.Name}, its short name is taken");
    }
    /// <summary>All values as they are, for somebody who does not know this thing yet.</summary>
    internal void Tell(Wire to) { if (!started || Mine) News(); var known = slots.Where(s => s.last.Length > 0).ToArray(); to.Count((ulong)known.Length); foreach (var s in known) { to.Short(s.key); to.Bytes(s.last); } }
    public override void Start()
    {
        if (id == 0) id = Net.Place(this); Prepare();
        if (Net.Waited(id) is { } early) { if (early.gone) { over = true; Node.Destroy(); return; } if (early.owner >= 0) Owner = early.owner; if (!Mine) foreach (var (key, data) in early.slots) Hear(key, data); }
        if (Mine) News(); else Follow();
    }
    public override void Stop() => Net.Lost(this);
    /// <summary>Which values changed since they were last looked at.</summary>
    internal ulong News()
    {
        ulong news = 0; if (Moves) { var (p, r) = (Position, Rotation); if (Vector3.DistanceSquared(p, sentAt) > 2.5e-7f || MathF.Abs(Quaternion.Dot(r, sentTurn)) < .999999f || cut != sentCut) { (sentAt, sentTurn, sentCut) = (p, r, cut); w.Restart(); w.Time(Net.Now); w.Point(p); w.Turn(r); w.Byte(cut << 1 | (rested ? 1 : 0)); place = w.Taken; news = 1; rested = false; } else rested = true; }
        for (int i = 0; i < slots.Length; ++i) { w.Restart(); w.Value(slots[i].value.Get(slots[i].by), slots[i].value.Type); if (!w.Data.AsSpan(0, w.At).SequenceEqual(slots[i].last)) { slots[i].last = w.Taken; news |= 2ul << i; } }
        return news;
    }
    Vector3 sentAt = new(float.NaN); Quaternion sentTurn; int cut, sentCut; bool rested;
    internal override void Teleported() => cut = cut + 1 & 127;
    /// <summary>Write as many of these values as fit. Returns which.</summary>
    internal ulong Write(Wire w, ulong which, int most)
    {
        ulong done = 0; w.Count(id); int count = w.At, n = 0; w.Byte(0); count = w.At - 1;
        for (int i = 0; i <= slots.Length; ++i)
        {
            if ((which >> i & 1) == 0) continue; var data = i == 0 ? place : slots[i - 1].last; if (data.Length == 0) { done |= 1ul << i; continue; }
            if (w.At + data.Length + 6 > most) { if (data.Length > 1000) { Log.Warn($"{Node.Path}: {slots[i - 1].value.Name} is too large to be Synced, send it as a message"); done |= 1ul << i; } break; }
            w.Short(i == 0 ? 0 : slots[i - 1].key); w.Bytes(data); done |= 1ul << i; ++n;
        }
        w.Data[count] = (byte)n; return done;
    }
    /// <summary>A value from the owner. Returns its slot, or -1.</summary>
    internal int Hear(ushort key, byte[] data)
    {
        if (key == 0) { place = data; Place(new(data, 0, data.Length)); return 0; }
        int i = Array.FindIndex(slots, s => s.key == key); if (i < 0) return -1; var s = slots[i]; s.last = data; s.value.Set(s.by, new Wire(data, 0, data.Length).Value(s.value.Type)); s.by.Touched(); return i + 1;
    }

    // ---- moving along behind the owner
    readonly List<(double t, Vector3 at, Quaternion turn, int cut)> past = []; bool auto = true;
    void Follow() { if (Get<Character>() is { } p) { auto = p.Auto; p.Auto = false; } }
    void Place(Wire w)
    {
        double t = w.Time(); var at = w.Point(); var turn = w.Turn(); int flags = w.Byte(), cut = flags >> 1; if (past.Count > 0 && past[^1].t >= t) return;
        Net.ClockOf(Owner).Heard(t);
        // It stood still until just now
        if (past.Count > 0 && (flags & 1) != 0 && t - past[^1].t > 1.5 / Net.Rate) past.Add((t - 1 / Net.Rate, past[^1].at, past[^1].turn, past[^1].cut));
        past.Add((t, at, turn, cut)); if (past.Count > 40) past.RemoveRange(0, 10);
    }
    int seen = -1; Vector3 aim, pace, slip; bool steady;
    public override void Tick()
    {
        if (Mine || !Moves || past.Count == 0) return;
        double now = Net.ClockOf(Owner).At; while (past.Count > 2 && past[1].t <= now) past.RemoveAt(0);
        var a = past[0]; var at = a.at; var turn = a.turn; int cut = a.cut;
        if (past.Count > 1 && now > a.t)
        {
            var b = past[1]; float k = (float)((now - a.t) / Math.Max(1e-4, b.t - a.t)); if (a.cut != b.cut) k = k < 1 ? 0 : 1; else k = MathF.Min(k, 1 + (float)(.1 / Math.Max(.02, b.t - a.t))); // a moment past the last place known, no further
            at = Vector3.Lerp(a.at, b.at, k); turn = Quaternion.Slerp(a.turn, b.turn, MathF.Min(1, k)); if (k >= 1) cut = b.cut;
        }
        bool jump = cut != seen || Vector3.DistanceSquared(at, Position) > 25; seen = cut;
        if (jump) { Node.Teleport(at, turn); slip = default; steady = false; aim = at; return; }
        // After a hiccup of the line the place told next may lie well off the way it was going. It drifts over there instead of jumping.
        var miss = steady ? aim + pace - at : default; steady = miss.LengthSquared() < .01f; if (steady) pace = at - aim; else slip += miss;
        aim = at; slip *= MathF.Exp(-6 * Time.Step); if (slip.LengthSquared() < 1e-6f) slip = default; at += slip; var off = at - Position;
        if (Get<Character>() is { Enabled: true } c) { c.Velocity = off / Time.Step; Node.Rotation = turn; }
        else if (Get<Body>() is { Kind: BodyKind.Dynamic, Enabled: true } b)
        {
            // Pushed to where it should be, so that it still pushes others and its wheels still roll
            var way = Quaternion.Normalize(turn * Quaternion.Conjugate(Rotation)); if (way.W < 0) way = -way; float half = MathF.Acos(Math.Clamp(way.W, -1, 1)); var axis = new Vector3(way.X, way.Y, way.Z).Unit(); var spin = axis * (half * 2 / Time.Step);
            if (off.LengthSquared() < 1e-6f && half < .002f && b.Sleeping) return;
            var middle = b.Center - Position; b.Velocity = (off + Vector3.Transform(middle, way) - middle) / Time.Step - Physics.Gravity * b.Gravity * Time.Step; b.Spin = spin;
        }
        else { Node.Position = at; Node.Rotation = turn; }
    }
}
