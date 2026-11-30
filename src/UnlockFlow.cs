using System;

namespace FocusMode;

internal sealed class UnlockFlow
{
    private readonly int[] waits;
    private readonly TimeProvider clock;
    private long stageStart;

    public UnlockFlow(int[] waits, TimeProvider? clock = null)
    {
        this.waits = (int[])waits.Clone();
        this.clock = clock ?? TimeProvider.System;
        stageStart = this.clock.GetTimestamp();
    }

    public int Stage { get; private set; }
    public int Count => waits.Length;
    public int SecondsLeft => Math.Max(0, (int)Math.Ceiling(waits[Stage] - clock.GetElapsedTime(stageStart).TotalSeconds));
    public bool Complete { get; private set; }

    public bool Advance()
    {
        if (Complete || SecondsLeft != 0)
        {
            return false;
        }

        if (Stage == Count - 1)
        {
            Complete = true;
        }
        else
        {
            Stage++;
            stageStart = clock.GetTimestamp();
        }

        return true;
    }
}
