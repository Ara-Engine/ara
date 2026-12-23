namespace Ara;

/// <summary>
/// What a sequence waits for before it goes on: "yield return 2f" is two seconds of game time, Wait.Until(() => door.Open) something that has to happen, Wait.Tick the next tick,
/// Wait.For(Other()) all of another sequence, and Wait.Tween(1, t => …) a value that is driven meanwhile. A Sequence that runs already can be waited for as well.
/// </summary>
public readonly struct Wait
{
    internal readonly float seconds; internal readonly Func<bool>? until; internal readonly IEnumerable<Wait>? inner; internal readonly (float seconds, Action<float> step, Ease ease)? tween;
    Wait(float seconds, Func<bool>? until, IEnumerable<Wait>? inner, (float, Action<float>, Ease)? tween = null) { this.seconds = seconds; this.until = until; this.inner = inner; this.tween = tween; }
    public static implicit operator Wait(float seconds) => new(seconds, null, null);
    public static implicit operator Wait(double seconds) => new((float)seconds, null, null);
    public static implicit operator Wait(int seconds) => new(seconds, null, null);
    /// <summary>To the end of a sequence that was started with Begin, so that several can go on side by side.</summary>
    public static implicit operator Wait(Sequence running) => new(0, () => !running.Running, null);
    /// <summary>As long as this is false. It is asked every tick.</summary>
    public static Wait Until(Func<bool> happened) => new(0, happened, null);
    /// <summary>To the end of another sequence, which runs as a part of this one.</summary>
    public static Wait For(IEnumerable<Wait> other) => new(0, null, other);
    /// <summary>Drive a value from 0 to 1, and go on when it is there.</summary>
    public static Wait Tween(float seconds, Action<float> step, Ease ease = Ease.InOut) => new(seconds, null, null, (seconds, step, ease));
    public static Wait Tick => default;
}

/// <summary>Something that happens step by step. Started with Begin in a component, or World.Begin.</summary>
public sealed class Sequence
{
    readonly Stack<IEnumerator<Wait>> stack = []; readonly Component? owner; readonly Node? node; double at = Time.Now; Func<bool>? until; bool inside; readonly int seat = Seats.Now;
    internal Sequence(IEnumerable<Wait> steps, Component? owner, Node? node) { this.owner = owner; this.node = node; stack.Push(steps.GetEnumerator()); }
    /// <summary>False once it came to its end, was stopped, or what it belongs to is gone.</summary>
    public bool Running { get; private set; } = true;
    /// <summary>End it here. Its finally blocks run.</summary>
    public void Stop() { Running = false; if (!inside) while (stack.TryPop(out var e)) e.Dispose(); }

    /// <summary>Go on as far as it can without waiting. False when there is nothing more.</summary>
    internal bool Step()
    {
        if (owner is { Alive: false } || node is { Alive: false }) Stop(); if (!Running) return false;
        if (owner is { started: true, running: false }) { at += Time.Step; return true; } // switched off, so it stands still
        inside = true; using var turn = Seats.As(seat);
        try
        {
            for (int n = 0; Running; ++n)
            {
                if (until != null) { if (!until()) return true; until = null; at = Time.Now; } else if (at > Time.Now + 1e-6) return true;
                if (n > 10000) throw new InvalidOperationException("A sequence goes round and round without waiting for anything");
                if (!stack.Peek().MoveNext()) { stack.Pop().Dispose(); if (stack.Count == 0) Running = false; continue; }
                var w = stack.Peek().Current;
                if (w.inner != null) stack.Push(w.inner.GetEnumerator()); else if (w.until != null) until = w.until; else if (w.seconds > 0) at += w.seconds; else at = Time.Now + Time.Step / 2;
                if (w.tween is { } t) World.Tween(t.seconds, t.step, t.ease, null, owner);
            }
        }
        catch (Exception e) { Running = false; if (owner != null) World.Failed(owner, e); else { Log.Error($"Sequence: {e}"); App.Failures++; } }
        finally { inside = false; }
        Stop(); return false;
    }
}
