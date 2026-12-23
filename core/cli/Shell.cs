using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace Ara.Tool;

/// <summary>A message for the person at the keyboard that ends the command.</summary>
sealed class Stop(string message) : Exception(message);

/// <summary>Other programs, files and downloads.</summary>
static class Shell
{
    static ProcessStartInfo Start(string program, IEnumerable<string> args, bool quiet)
    {
        var info = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = quiet, RedirectStandardError = quiet, RedirectStandardInput = quiet };
        if (quiet) info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
        foreach (var a in args) info.ArgumentList.Add(a);
        Dotnet.Environment(info.Environment);
        return info;
    }
    /// <summary>Run a program that talks to the terminal itself. Returns its exit code.</summary>
    public static int Run(string program, IEnumerable<string> args)
    {
        ConsoleCancelEventHandler wait = (_, e) => e.Cancel = true; // Ctrl C is for the program that runs
        Console.CancelKeyPress += wait;
        using var p = Process.Start(Start(program, args, false))!;
        p.WaitForExit(); Console.CancelKeyPress -= wait;
        return p.ExitCode;
    }
    /// <summary>Run a program and keep what it says.</summary>
    public static (int Code, string Text) Read(string program, IEnumerable<string> args, int seconds = 900)
    {
        using var p = Process.Start(Start(program, args, true))!;
        p.StandardInput.Close();
        var text = new StringBuilder();
        DataReceivedEventHandler keep = (_, e) => { if (e.Data != null) lock (text) text.Append(e.Data).Append('\n'); };
        p.OutputDataReceived += keep; p.ErrorDataReceived += keep; p.BeginOutputReadLine(); p.BeginErrorReadLine();
        if (!p.WaitForExit(seconds * 1000)) { p.Kill(true); return (124, text + $"Stopped after {seconds} seconds"); }
        p.WaitForExit();
        return (p.ExitCode, text.ToString());
    }

    public static readonly HttpClient Web = new() { Timeout = TimeSpan.FromMinutes(60), DefaultRequestHeaders = { { "User-Agent", "asset-fetch/1.0" } } };
    public static byte[] Fetch(string url) => Web.GetByteArrayAsync(url).GetAwaiter().GetResult();
    /// <summary>Download to a file that only gets its name once it is complete and has the expected hash. Prints how far it is when it is large.</summary>
    public static void Fetch(string url, string file, string? digest = null, string? title = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var part = file + ".part";
        using (var answer = Web.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
        {
            answer.EnsureSuccessStatusCode();
            using var from = answer.Content.ReadAsStream(); using var to = File.Create(part);
            long all = answer.Content.Headers.ContentLength ?? 0, done = 0; int said = -1; var block = new byte[1 << 17];
            for (int n; (n = from.Read(block)) > 0;)
            {
                to.Write(block, 0, n); done += n;
                if (title != null && all > 0 && (int)(done * 20 / all) is var now && now != said) { said = now; Console.WriteLine($"{title}  {now * 5} %  of {all / 1e6:0} MB"); }
            }
        }
        if (digest != null && !Digest(part, digest).Equals(digest, StringComparison.OrdinalIgnoreCase)) { File.Delete(part); throw new Stop($"{Path.GetFileName(file)} arrived damaged. Try again"); }
        File.Move(part, file, true);
    }
    /// <summary>The hash of a file, of the kind that has as many letters as the expected one.</summary>
    public static string Digest(string file, string like)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexStringLower(like.Length switch { 32 => System.Security.Cryptography.MD5.HashData(s), 64 => System.Security.Cryptography.SHA256.HashData(s), _ => System.Security.Cryptography.SHA512.HashData(s) });
    }

    public static void Copy(string from, string to)
    {
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(f, target, true);
        }
    }
    public static string Pretty(this JsonNode node)
    {
        using var s = new MemoryStream();
        using (var w = new Utf8JsonWriter(s, new() { Indented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })) node.WriteTo(w);
        return Encoding.UTF8.GetString(s.ToArray()) + "\n";
    }
}
