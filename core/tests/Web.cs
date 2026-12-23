using System.Net;
using System.Net.Sockets;
using System.Text;
using Ara;

/// <summary>Web requests against a server that lives inside the test and answers what the test tells it to.</summary>
static class WebTests
{
    sealed class Server : IDisposable
    {
        readonly TcpListener door = new(IPAddress.Loopback, 0); public readonly List<string> Asked = []; public Func<string, (int status, string headers, byte[] body)> Say = _ => (404, "", []); public int Wait;
        public string At(string path) => $"http://127.0.0.1:{((IPEndPoint)door.LocalEndpoint).Port}/{path}";
        public Server() { door.Start(); _ = Task.Run(async () => { try { while (true) { var c = await door.AcceptTcpClientAsync(); _ = Task.Run(() => Serve(c)); } } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } }); }
        async Task Serve(TcpClient c)
        {
            using var _ = c; var s = c.GetStream(); var room = new byte[1 << 16]; var all = new StringBuilder(); int need = -1;
            while (need < 0 || all.Length < need) { int n = await s.ReadAsync(room); if (n == 0) return; all.Append(Encoding.UTF8.GetString(room, 0, n)); int end = all.ToString().IndexOf("\r\n\r\n"); if (end >= 0 && need < 0) need = end + 4 + (System.Text.RegularExpressions.Regex.Match(all.ToString(), @"Content-Length: (\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0); }
            var asked = all.ToString(); lock (Asked) Asked.Add(asked); await Task.Delay(Wait); var (status, headers, body) = Say(asked.Split(' ')[1][1..]);
            try { await s.WriteAsync(Encoding.UTF8.GetBytes($"HTTP/1.1 {status} So\r\nContent-Length: {body.Length}\r\nConnection: close\r\n{headers}\r\n")); if (status != 304) await s.WriteAsync(body); } catch (IOException) { }
        }
        public void Dispose() => door.Dispose();
    }
    static T Get<T>(Task<T> task) { var clock = System.Diagnostics.Stopwatch.StartNew(); while (!task.IsCompleted && clock.Elapsed.TotalSeconds < 5) { App.Simulate(Time.Step); Thread.Sleep(2); } Check.That(task.IsCompleted, "Nothing came back in 5 seconds"); return task.Result; }
    record Score(string PlayerName, int Points, Place Where = Place.Hill); enum Place { Hill, Lake }

    [Test] static void JsonBecomesRecordsAndMistakesBecomeSentences()
    {
        using var server = new Server { Say = path => path switch
        {
            "scores" => (200, "", "[{\"player_name\":\"Runa\",\"points\":7,\"where\":\"Lake\"},{\"player_name\":\"Åse\",\"points\":3}]"u8.ToArray()), "camel" => (200, "", "{\"playerName\":\"Runa\",\"points\":7}"u8.ToArray()),
            "post" => (201, "X-Id: 42\r\n", "thanks"u8.ToArray()), "page" => (200, "", "<html>"u8.ToArray()), _ => (404, "", "no such thing"u8.ToArray())
        } };
        var all = Get(Web.Json<Score[]>(server.At("scores"))); Check.That(all is [{ PlayerName: "Runa", Points: 7, Where: Place.Lake }, { PlayerName: "Åse", Points: 3 }], $"The scores are {string.Join(", ", all ?? [])}"); Check.That(Get(Web.Json<Score>(server.At("camel"))) is { PlayerName: "Runa" }, "Names in the other style");
        var a = Get(Web.Send(new(server.At("post")) { Method = "POST", Body = new Score("Runa", 9), Headers = [("Authorization", "Bearer abc")] })); var asked = server.Asked[^1];
        Check.That(a is { Ok: true, Status: 201, Text: "thanks" } && a["x-id"] == "42", $"The answer is {a.Status} {a.Error}"); Check.That(asked.StartsWith("POST /post") && asked.Contains("Authorization: Bearer abc") && asked.EndsWith("{\"playerName\":\"Runa\",\"points\":9,\"where\":\"Hill\"}"), asked);
        a = Get(Web.Send(new(server.At("none")))); Check.That(a is { Ok: false, Status: 404, Text: "no such thing" } && a.Error.Contains("404"), a.Error); Check.That(Get(Web.Json<Score>(server.At("page"))) == null, "A page is no score");
        a = Get(Web.Send(new("scores"))); Check.That(a.Error.Contains("is not an address"), a.Error); server.Wait = 600; a = Get(Web.Send(new(server.At("scores")) { Timeout = .2f })); Check.That(a.Error.Contains("said nothing for 0.2 seconds"), a.Error);
        server.Dispose(); a = Get(Web.Send(new(server.At("scores")))); Check.That(a.Error.Contains("does not answer"), a.Error);
    }
    [Test] static void ImagesSoundsAndFilesArriveAndACopyStays()
    {
        var name = Guid.NewGuid().ToString("N"); var image = File.ReadAllBytes(Assets.Full("engine/surfaces/Grid.png")); var sound = File.ReadAllBytes(Assets.Full("engine/sounds/ui_ok.ogg")); var big = new byte[3 << 20]; new Random(1).NextBytes(big); string tag = "\"one\"";
        using var server = new Server(); server.Say = path => path.StartsWith("image") ? server.Asked[^1].Contains("If-None-Match: " + tag) ? (304, "", []) : (200, $"ETag: {tag}\r\n", image) : path.StartsWith("sound") ? (200, "", sound) : (200, "", big);
        var t = Get(Web.Texture(server.At("image" + name))); Check.That(t is { Width: > 8 }, "The image is there"); Check.That(Get(Web.Texture(server.At("image" + name))) == t && server.Asked.Count == 1, "The same image is asked for once");
        t!.Free(); Check.That(Get(Web.Texture(server.At("image" + name))) is { Width: > 8 } && server.Asked.Count == 2 && server.Asked[^1].Contains("If-None-Match"), "Later it only asks for a new one, and uses its copy"); Check.That(Get(Web.Texture(server.At("sound" + name))) == null, "A sound is no image");
        Check.That(Get(Web.Sound(server.At("sound" + name))) is { Seconds: > .02f }, "The sound is there"); float most = 0; var file = Get(Web.Download(server.At("big"), "test/big.bin", null, p => { Check.That(p >= most, "Progress goes forward"); most = p; }));
        Check.That(file != null && File.ReadAllBytes(file).AsSpan().SequenceEqual(big) && most > .3f, $"The file came whole, progress {most}"); File.Delete(file!);
    }
    [Test] static void NothingArrivesForWhatIsGoneAndAwaitComesBackToTheMainThread()
    {
        using var server = new Server { Say = _ => (200, "", "7"u8.ToArray()), Wait = 150 }; int here = Environment.CurrentManagedThreadId, failures = App.Failures; var w = World.Spawn<Waiting>(default, w => w.Url = server.At("n")); World.Spawn<Waiting>(default, x => { x.Url = server.At("n"); x.Node.Name = "stays"; });
        App.Simulate(.05f); w.Node.Destroy(); var stays = World.All<Waiting>().First(x => x.Node.Name == "stays"); Get(Task.Run(() => { while (stays.Number == 0) Thread.Sleep(2); return 0; }));
        for (int i = 0; i < 60 && stays.Thread == 0; ++i) { App.Simulate(Time.Step); Thread.Sleep(2); } Check.That(w.Number == 0 && stays.Number == 7, "Only the one that is still there hears it"); Check.That(stays.Thread == here, "After Task.Delay it is on the main thread again");
        for (int i = 0; i < 60 && App.Failures == failures; ++i) { App.Simulate(Time.Step); Thread.Sleep(2); } Check.That(App.Failures == failures + 1, "What goes wrong after an await is in the log, and the game goes on"); App.Failures = failures;
    }
    public class Waiting : Component
    {
        public string Url = ""; public int Number, Thread;
        public override async void Start() { Number = await Web.Json<int>(Url, this); await Task.Delay(20); Thread = Environment.CurrentManagedThreadId; await Task.Delay(1); throw new InvalidOperationException("on purpose"); }
    }
}
