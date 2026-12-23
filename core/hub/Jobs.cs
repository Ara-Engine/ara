using System.Diagnostics;
using System.Text;

/// <summary>A command of the engine that runs beside the Hub: an editor, a game, a package being made. What it says is kept.</summary>
sealed class Job
{
    static readonly List<Job> all = [];
    public static bool Working => all.Any(j => !j.Done && !j.Up);
    /// <summary>The newest thing that goes on for a game.</summary>
    public static Job? Of(string about) => all.FindLast(j => j.About == about && !j.Done);

    public string About { get; } public string Title { get; }
    /// <summary>The game says it is running. Until then it is being built.</summary>
    public bool Up { get; private set; }
    public bool Done { get; private set; } public int Code { get; private set; }
    public string Last { get; private set; } = ""; public float Share { get; private set; } = -1;
    public string Text { get { lock (text) return text.ToString().Trim(); } }
    readonly StringBuilder text = new(); Process? process; Action<Job>? then;
    Job(string about, string title) { About = about; Title = title; all.Add(this); }

    /// <summary>Start a command line of an engine. then runs on the thread that draws, when it has ended.</summary>
    public static Job Start(string about, string title, Book.Installed engine, IEnumerable<string> args, Action<Job>? then = null)
    {
        var job = new Job(about, title) { then = then };
        var info = new ProcessStartInfo(engine.Tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = engine.Root };
        foreach (var a in args) info.ArgumentList.Add(a);
        try
        {
            job.process = Process.Start(info)!; job.process.OutputDataReceived += (_, e) => job.Hear(e.Data); job.process.ErrorDataReceived += (_, e) => job.Hear(e.Data);
            job.process.BeginOutputReadLine(); job.process.BeginErrorReadLine();
        }
        catch (System.ComponentModel.Win32Exception e) { job.Hear(e.Message); job.Code = 1; job.Ended = true; }
        return job;
    }
    /// <summary>Work of the Hub itself that takes long, such as a download. What it writes to the console is heard here.</summary>
    public static Job Start(string about, string title, Action work, Action<Job>? then = null)
    {
        var job = new Job(about, title) { then = then };
        Task.Run(() =>
        {
            using var _ = Hearing.On(job);
            try { work(); } catch (Exception e) when (e is Stop or IOException or HttpRequestException or UnauthorizedAccessException or InvalidDataException or TaskCanceledException) { job.Hear(e.Message); job.Code = 1; }
            job.Ended = true;
        });
        return job;
    }
    volatile bool Ended;
    void Hear(string? line)
    {
        if (line == null) return;
        lock (text) { text.Append(line).Append('\n'); if (text.Length > 200_000) text.Remove(0, 50_000); }
        if (line.Trim() != "") Last = line.Trim();
        if (System.Text.RegularExpressions.Regex.Match(line, @"(\d+) %") is { Success: true } m) Share = float.Parse(m.Groups[1].Value) / 100;
        if (line.StartsWith("Ready after")) Up = true;
    }
    /// <summary>Called every frame.</summary>
    public static void Pump()
    {
        foreach (var j in all.ToArray())
        {
            if (j.Done || !(j.Ended || j.process is { HasExited: true })) continue;
            if (j.process != null) { j.process.WaitForExit(); j.Code = j.process.ExitCode; j.process.Dispose(); j.process = null; }
            j.Done = true; all.Remove(j); j.then?.Invoke(j); Hub.Refresh(false); App.Wake(1);
        }
    }

    /// <summary>Console output of one thread of work goes to its job.</summary>
    sealed class Hearing : TextWriter
    {
        static readonly AsyncLocal<Job?> who = new(); static readonly TextWriter usual = Console.Out; readonly StringBuilder line = new();
        static Hearing() => Console.SetOut(new Hearing());
        public override Encoding Encoding => Encoding.UTF8;
        public static IDisposable On(Job job) { who.Value = job; return new Off(); }
        sealed class Off : IDisposable { public void Dispose() => who.Value = null; }
        public override void WriteLine(string? value) { if (who.Value is { } j) j.Hear(value); else usual.WriteLine(value); }
        public override void Write(char value) { if (who.Value == null) usual.Write(value); }
        public override void Write(string? value) { if (who.Value == null) usual.Write(value); }
    }
}
