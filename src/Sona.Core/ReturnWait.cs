namespace Sona.Core;

public enum ReturnStep { Wait, Check, WindowClosed, TimedOut }

/// <summary>What Sona can see from the outside while a draft waits. Times and states only.</summary>
/// <param name="LastPressAt">When the owner last clicked or pressed a key. The same as Now while something is held down.</param>
public readonly record struct ReturnReading(long Now, bool WindowOpen, bool WindowInFront,
    long FocusEpoch, long FocusChangedAt, long LastPressAt);

/// <summary>
/// Decides when a waiting draft may look for its text box again. It never decides
/// that a box is the right one: that always needs a fresh look at the window.
/// </summary>
public sealed class ReturnWait(long startedAt)
{
    public const int LimitMilliseconds = 180_000;
    // Focus often passes through a few controls while a window comes back.
    public const int SettleMilliseconds = 600;
    // Never land in the middle of the owner's own typing, nor while a click is
    // still opening another chat in the same box.
    public const int PressPauseMilliseconds = 1_000;
    public const int MaximumRefusals = 3;
    private const int FirstRecheckMilliseconds = 1_000;
    private const int SlowestRecheckMilliseconds = 8_000;

    public long StartedAt => startedAt;
    private (long Focus, long Press)? seen;
    private long pressedAt;
    private long nextCheckAt;
    private int recheck = FirstRecheckMilliseconds;
    private int refusals;

    public ReturnStep Observe(ReturnReading reading)
    {
        if (!reading.WindowOpen) return ReturnStep.WindowClosed;
        if (reading.Now - startedAt >= LimitMilliseconds) return ReturnStep.TimedOut;
        pressedAt = Math.Max(pressedAt, reading.LastPressAt);
        // Every focus change, key and click earns a fresh look, so a wrong box never delays the right one.
        if (seen != (reading.FocusEpoch, pressedAt))
        { seen = (reading.FocusEpoch, pressedAt); nextCheckAt = 0; recheck = FirstRecheckMilliseconds; }
        return reading.WindowInFront
            && reading.Now - reading.FocusChangedAt >= SettleMilliseconds
            && reading.Now - pressedAt >= PressPauseMilliseconds
            && reading.Now >= nextCheckAt ? ReturnStep.Check : ReturnStep.Wait;
    }

    /// <summary>
    /// The focused box was not proven. A page can change on its own, so Sona looks
    /// again later, less and less often.
    /// </summary>
    public void NotProven(long now)
    {
        nextCheckAt = now + recheck;
        recheck = Math.Min(recheck * 2, SlowestRecheckMilliseconds);
    }

    /// <summary>An insertion was refused before any key was sent. True while another attempt makes sense.</summary>
    public bool Refused(long now)
    {
        NotProven(now);
        return ++refusals < MaximumRefusals;
    }
}
