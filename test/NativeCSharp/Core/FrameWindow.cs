using System;
using System.Diagnostics;
namespace MasiMasiPainter.Core;

public sealed class FrameWindow
{
    private long start,last;
    private int frames,stalls;
    private double peak;
    public void Reset(long now)
    {
        start=last=now;frames=stalls=0;peak=0;
    }
    public bool Tick(long now,out double interval)
    {
        interval=Stopwatch.GetElapsedTime(last,now).TotalMilliseconds;
        last=now;frames++;
        if(interval>=50)stalls++;
        peak=Math.Max(peak,interval);
        return now-start>=Stopwatch.Frequency;
    }
    public string Summary(long now)
    {
        double seconds=Stopwatch.GetElapsedTime(start,now).TotalSeconds;
        return FormattableString.Invariant($"frames={frames} fps={(seconds>0?frames/seconds:0):F2} max_interval_ms={peak:F3} over_50_ms={stalls}");
    }
    public bool HasFrames=>frames!=0;
}
