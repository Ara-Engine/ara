using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
namespace Ara;

/// <summary>A request with everything there is to say about it, for Web.Send.</summary>
public sealed class Ask(string url)
{
    public string Url => url;
    public string Method { get; init; } = "GET";
    /// <summary>An object goes as JSON, a string as text, bytes as they are. HttpContent works too, such as FormUrlEncodedContent.</summary>
    public object? Body { get; init; }
    public (string name, string value)[] Headers { get; init; } = [];
    /// <summary>It ends with this component, and nothing after the await runs then.</summary>
    public Component? By { get; init; }
    /// <summary>Seconds without a word from the other side until it gives up.</summary>
    public float Timeout { get; init; } = 30;
    /// <summary>Ends it by hand. The answer then says so.</summary>
    public CancellationToken Cancel { get; init; }
    /// <summary>Called in every frame that brought something, with 0 to 1, or -1 while the size is unknown.</summary>
    public Action<float>? Progress { get; init; }
    /// <summary>Write what comes into this file instead of keeping it in memory. It appears once it is complete.</summary>
    public string File { get; init; } = "";
}

/// <summary>What came back. Nothing is ever thrown: look at Ok, and Error says in a sentence what went wrong.</summary>
public sealed class Answer
{
    public bool Ok => Error == "";
    /// <summary>200 for fine, 404 for not there and so on. 0 when nothing came back.</summary>
    public int Status { get; internal set; }
    public string Error { get; internal set; } = "";
    public byte[] Bytes { get; internal set; } = [];
    public string Text => text ??= Encoding.UTF8.GetString(Bytes); string? text;
    /// <summary>Seconds it took.</summary>
    public float Seconds { get; internal set; }
    internal HttpResponseMessage? from; internal string url = ""; internal bool dropped;
    /// <summary>A header by name, or an empty text.</summary>
    public string this[string header] => from == null ? "" : from.Headers.TryGetValues(header, out var v) || from.Content.Headers.TryGetValues(header, out v) ? string.Join(", ", v) : "";
    /// <summary>JSON as an object or a record. Names match however they are written: playerName, PlayerName or player_name. Null, and an Error, when it does not fit.</summary>
    public T? Read<T>()
    {
        try { using var json = JsonDocument.Parse(Bytes, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); return json.RootElement.Deserialize<T>(Snake(json.RootElement) ? Web.Snake : Web.Json_); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { if (Ok) Error = $"{url} did not send what {typeof(T).Name} needs: {e.Message}"; return default; }
    }
    static bool Snake(JsonElement j) => j.ValueKind switch { JsonValueKind.Object => j.EnumerateObject().Any(p => p.Name.IndexOf('_') > 0 || Snake(p.Value)), JsonValueKind.Array => j.EnumerateArray().Take(3).Any(Snake), _ => false };
}

/// <summary>Things from the internet. Everything arrives on the main thread, in the middle of your method, and nothing arrives any more once the component is gone:
/// <code>public override async void Start()
/// {
///     var best = await Web.Json&lt;Score[]>("https://example.com/scores", this);
///     if (best != null) Show(best); // null: it failed, and the log says why
/// }</code></summary>
public static class Web
{
    /// <summary>JSON as an object, a record or an array of them.</summary>
    public static Task<T?> Json<T>(string url, Component? by = null) => Run<T?>(new(url) { By = by }, a => { var v = a.Ok ? a.Read<T>() : default; Tell(a); return () => v; });
    public static Task<string?> Text(string url, Component? by = null) => Run<string?>(new(url) { By = by }, a => { Tell(a); return () => a.Ok ? a.Text : null; });
    /// <summary>An image, for materials and Ui.Image: PNG, JPG and the others that Texture.Load reads. A copy stays on this computer, so next time it only asks whether there is a new one, and shows the copy when there is no connection.</summary>
    public static Task<Texture?> Texture(string url, Component? by = null) => Kept(url, by, images, [".png", ".jpg", ".bmp", ".dds", ".hdr", ".ktx2"], p => Native.ara_texture_load(p, 1, 2), id => new Texture(id), t => t.Id != 0);
    /// <summary>A sound: OGG, WAV, MP3 or FLAC. A copy stays on this computer too.</summary>
    public static Task<Sound?> Sound(string url, Component? by = null) => Kept(url, by, sounds, [".ogg", ".wav", ".mp3", ".flac"], Native.ara_sound_load, id => new Sound(id), _ => true);
    /// <summary>Into a file, such as "levels/moon.zip" in the game's own folder for data. Gives the full path, or null when it failed.</summary>
    public static Task<string?> Download(string url, string path, Component? by = null, Action<float>? progress = null)
    {
        var full = Path.Combine(App.DataRoot, path); return Run<string?>(new(url) { By = by, File = full, Progress = progress }, a => { Tell(a); return () => a.Ok ? full : null; });
    }
    /// <summary>Send an object as JSON. The answer has the rest: <code>if (!(await Web.Post(url, new { name, points }, this)).Ok) …</code></summary>
    public static Task<Answer> Post(string url, object? body, Component? by = null) => Send(new(url) { Method = "POST", Body = body, By = by });
    /// <summary>Any request, with headers, another method, progress and so on.</summary>
    public static Task<Answer> Send(Ask ask) => Run<Answer>(ask, a => () => a);

    static void Tell(Answer a) { if (!a.Ok && !a.dropped) Log.Warn(a.Error); }

    // ---- images and sounds with a copy on this computer
    static readonly Dictionary<string, Task<Texture?>> images = []; static readonly Dictionary<string, Task<Sound?>> sounds = [];
    static async Task<T?> Kept<T>(string url, Component? by, Dictionary<string, Task<T?>> known, string[] types, Func<string, uint> load, Func<uint, T> make, Func<T, bool> there) where T : class
    {
        // Whoever asks shares the same load, so it belongs to nobody. The one who asked still hears nothing once it is gone.
        if (!known.TryGetValue(url, out var task) || task.IsCompleted && (task.Result is not { } last || !there(last))) known[url] = task = Fetch();
        var got = await task; if (by is { Alive: false }) await new TaskCompletionSource().Task; return got;

        Task<T?> Fetch()
        {
            var name = App.KeptNew("web-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..24]); var old = types.Select(t => name + t).FirstOrDefault(File.Exists); var tag = name + ".tag";
            return Run<T?>(new(url) { Headers = old != null && File.Exists(tag) ? [("If-None-Match", File.ReadAllText(tag))] : [] }, a =>
            {
                string? file = old; uint id = 0;
                if (a.Ok)
                {
                    file = Kind(a.Bytes) is { } kind && types.Contains(kind) ? name + kind : null; if (file == null) { Log.Warn($"{url} is not one of {string.Join(", ", types)}{(Kind(a.Bytes) is { } other ? $", but {other}" : "")}"); return () => null; }
                    try { if (old != null) File.Delete(old); File.WriteAllBytes(file, a.Bytes); if (a["ETag"] != "") File.WriteAllText(tag, a["ETag"]); else File.Delete(tag); } catch (IOException e) { Log.Warn(e.Message); }
                }
                else if (old == null) Tell(a);
                if (file != null && (id = load(file)) == 0) Log.Warn($"Cannot read {url}");
                return () => id == 0 ? null : make(id);
            });
        }
    }
    static string? Kind(ReadOnlySpan<byte> b) => b.Length > 4 && b[0] == 0x89 && b[1..].StartsWith("PNG"u8) ? ".png" : b.Length > 2 && b[0] == 0xff && b[1] == 0xd8 ? ".jpg" : b.StartsWith("DDS "u8) ? ".dds" : b.StartsWith("BM"u8) ? ".bmp" : b.StartsWith("#?"u8) ? ".hdr"
        : b.Length > 6 && b[1..].StartsWith("KTX 20"u8) ? ".ktx2" : b.StartsWith("OggS"u8) ? ".ogg" : b.StartsWith("fLaC"u8) ? ".flac" : b.StartsWith("ID3"u8) || b.Length > 2 && b[0] == 0xff && (b[1] & 0xe0) == 0xe0 ? ".mp3"
        : b.Length > 12 && b.StartsWith("RIFF"u8) ? b[8..].StartsWith("WAVE"u8) ? ".wav" : ".webp" : b.StartsWith("<"u8) ? "a web page" : null;

    // ---- the work itself
    internal static readonly JsonSerializerOptions Json_ = new(JsonSerializerDefaults.Web) { IncludeFields = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } }, Snake = new(Json_) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    static readonly HttpClient client = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, MaxAutomaticRedirections = 10, ConnectTimeout = TimeSpan.FromSeconds(15), PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = Timeout.InfiniteTimeSpan, DefaultRequestHeaders = { { "User-Agent", "Ara" } } };
    static readonly SemaphoreSlim gate = new(8); const int most = 64 << 20; static readonly ConcurrentDictionary<string, bool> told = [];
    static readonly List<(Component by, CancellationTokenSource stop)> watched = [];

    static Task<T> Run<T>(Ask ask, Func<Answer, Func<T>> work)
    {
        var done = new TaskCompletionSource<T>(); var stop = CancellationTokenSource.CreateLinkedTokenSource(ask.Cancel); if (ask.By != null) watched.Add((ask.By, stop)); var body = Content(ask.Body);
        Task.Run(async () =>
        {
            var answer = await Fetch(ask, body, stop); Func<T> last; try { last = work(answer); } catch (Exception e) { Log.Error($"{ask.Url}: {e.Message}"); last = () => default!; }
            Main.Do(() => { watched.RemoveAll(w => w.stop == stop); if (ask.By is not { Alive: false }) done.SetResult(last()); });
        });
        return done.Task;
    }
    static HttpContent? Content(object? body) => body switch
    {
        null => null, HttpContent c => c, byte[] b => new ByteArrayContent(b), string s => new StringContent(s), _ => new StringContent(JsonSerializer.Serialize(body, body.GetType(), Json_), Encoding.UTF8, "application/json")
    };
    static async Task<Answer> Fetch(Ask ask, HttpContent? body, CancellationTokenSource stop)
    {
        var a = new Answer { url = ask.Url }; var clock = System.Diagnostics.Stopwatch.StartNew(); using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); string host = ask.Url, part = ask.File + ".part"; bool held = false;
        try
        {
            if (!Uri.TryCreate(ask.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) { a.Error = $"{ask.Url} is not an address. It starts with https://"; return a; }
            host = uri.Host; if (uri.Scheme == "http" && !Near(uri) && told.TryAdd(host, true)) Log.Warn($"{host} is asked over http, where everybody on the way can read and change what is sent. Use https");
            await gate.WaitAsync(stop.Token); held = true; void Wait() => quiet.CancelAfter(ask.Timeout > 0 ? TimeSpan.FromSeconds(ask.Timeout) : Timeout.InfiniteTimeSpan); Wait();
            using var send = new HttpRequestMessage(new(ask.Method), uri) { Content = body }; foreach (var (name, value) in ask.Headers) if (!send.Headers.TryAddWithoutValidation(name, value)) { send.Content?.Headers.Remove(name); send.Content?.Headers.TryAddWithoutValidation(name, value); }
            var got = a.from = await client.SendAsync(send, HttpCompletionOption.ResponseHeadersRead, quiet.Token); a.Status = (int)got.StatusCode; bool good = got.IsSuccessStatusCode, file = good && ask.File != "";
            if (file) Directory.CreateDirectory(Path.GetDirectoryName(ask.File)!);
            await using (var from = await got.Content.ReadAsStreamAsync(quiet.Token)) await using (Stream to = file ? File.Create(part) : new MemoryStream())
            {
                long size = got.Content.Headers.ContentLength ?? -1, sum = 0; var room = new byte[1 << 16]; int telling = 0;
                for (int n; (n = await from.ReadAsync(room, quiet.Token)) > 0;)
                {
                    Wait(); await to.WriteAsync(room.AsMemory(0, n), quiet.Token); sum += n; if (!file && sum > most) { a.Error = $"{ask.Url} sends more than {most >> 20} MB. Use Web.Download"; return a; }
                    if (ask.Progress != null && Interlocked.Exchange(ref telling, 1) == 0) Main.Do(() => { telling = 0; if (ask.By is not { Alive: false }) ask.Progress(size > 0 ? sum / (float)size : -1); });
                }
                if (size >= 0 && sum < size) { a.Error = $"{ask.Url} ended after {sum} of {size} bytes"; return a; }
                if (to is MemoryStream m) a.Bytes = m.ToArray();
            }
            if (file) File.Move(part, ask.File, true); else if (!good) a.Error = $"{ask.Url} answered {a.Status} {got.ReasonPhrase}";
        }
        catch (OperationCanceledException) { a.Error = (a.dropped = stop.IsCancellationRequested) ? $"{ask.Url} was cancelled" : $"{host} said nothing for {ask.Timeout:0.#} seconds"; }
        catch (HttpRequestException e) { a.Error = e.HttpRequestError switch { HttpRequestError.NameResolutionError => $"{host} is not known, or there is no connection to the internet", HttpRequestError.ConnectionError => $"{host} does not answer", HttpRequestError.SecureConnectionError => $"{host} has no certificate that can be trusted", _ => $"{ask.Url}: {e.Message}" }; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException) { a.Error = $"{ask.Url}: {e.Message}"; }
        finally { if (held) gate.Release(); a.Seconds = (float)clock.Elapsed.TotalSeconds; if (ask.File != "" && !a.Ok && File.Exists(part)) try { File.Delete(part); } catch (IOException) { } }
        return a;
    }
    /// <summary>This computer or one in the same house.</summary>
    static bool Near(Uri uri) => uri.IsLoopback || uri.Host.EndsWith(".local") || IPAddress.TryParse(uri.Host, out var ip) && ip.GetAddressBytes() is [10, ..] or [192, 168, ..] or [172, >= 16 and < 32, ..] or [169, 254, ..];
    /// <summary>Every frame: end what belonged to components that are gone.</summary>
    internal static void Update() { for (int i = watched.Count - 1; i >= 0; --i) if (!watched[i].by.Alive) { watched[i].stop.Cancel(); watched.RemoveAt(i); } }
}

/// <summary>Brings a method that waited with await back to the main thread, whatever it waited for: a request, a file, Task.Delay. What goes wrong in an async void lands in the log instead of ending the game.</summary>
sealed class Main : SynchronizationContext
{
    static readonly ConcurrentQueue<Action> queue = [];
    internal static void Do(Action action) => queue.Enqueue(action);
    public override void Post(SendOrPostCallback d, object? state) => Do(() => d(state));
    public override void Send(SendOrPostCallback d, object? state) { if (Current == this) d(state); else { using var done = new ManualResetEventSlim(); Do(() => { try { d(state); } finally { done.Set(); } }); done.Wait(); } }
    public override SynchronizationContext CreateCopy() => this;
    /// <summary>Once a frame, and only what is there now: what comes back in turn waits for the next.</summary>
    internal static void Run()
    {
        Web.Update();
        for (int n = queue.Count; n > 0 && queue.TryDequeue(out var a); --n) try { using (new App.Timed("await")) a(); } catch (Exception e) { Log.Error(e.ToString()); App.Failures++; }
    }
}
