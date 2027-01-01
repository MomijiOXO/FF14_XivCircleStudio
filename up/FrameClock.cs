using System;
using System.Diagnostics;
namespace XivCircle;

internal struct FrameClock {
    static readonly long Interval=Stopwatch.Frequency/60;
    long next;
    internal bool Due(long stamp)=>stamp+Stopwatch.Frequency/1000>=next;
    // Preserve fractional scheduling slack instead of adding a full delay to late frames.
    internal void Present(long stamp)=>next=(next==0||stamp-next>=Interval?stamp:next)+Interval;
    internal static bool NeedsSeek(long target,long local)=>Math.Abs(target-Math.Max(0,local))>=250;
}
