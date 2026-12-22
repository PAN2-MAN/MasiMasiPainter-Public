using Godot;
using System;
using MasiMasiPainter.Core;
using Clock=System.Diagnostics.Stopwatch;

namespace MasiMasiPainter.App;
public partial class Main
{
    private const string BuildId="V22";
    private readonly FrameWindow frameWindow=new();
    private int gc0,gc1,gc2;
    private bool suspended;
    private void StartMetrics()
    {
        frameWindow.Reset(Clock.GetTimestamp());
        gc0=GC.CollectionCount(0);gc1=GC.CollectionCount(1);gc2=GC.CollectionCount(2);
        var size=DisplayServer.ScreenGetSize();
        diagnostics?.Write("environment",0,FormattableString.Invariant($"build={BuildId} debug={OS.IsDebugBuild()} os={OS.GetName()} version={OS.GetVersion()} cpu_threads={OS.GetProcessorCount()} gpu={RenderingServer.GetVideoAdapterName()} screen={size.X}x{size.Y} hz={DisplayServer.ScreenGetRefreshRate():F2} backend={DisplayServer.GetName()} runtime={System.Environment.Version}"));
    }
    private string MemorySample()=>FormattableString.Invariant($"managed_bytes={GC.GetTotalMemory(false)} godot_static_bytes={OS.GetStaticMemoryUsage()} gpu_bytes={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed)} undo_bytes={journal.Bytes} undo_count={journal.UndoCount} layers={layers.Count}");
    private void SampleFrame()
    {
        if(suspended || diagnostics==null)return;
        long now=Clock.GetTimestamp();
        bool due=frameWindow.Tick(now,out var interval);
        if(interval>=50)diagnostics.Write("frame_gap",interval,MemorySample());
        if(due)FlushMetrics(now);
    }
    private void FlushMetrics(long now)
    {
        if(diagnostics==null || !frameWindow.HasFrames)return;
        int a=GC.CollectionCount(0),b=GC.CollectionCount(1),c=GC.CollectionCount(2);
        diagnostics.Write("frames",0,frameWindow.Summary(now)+" "+MemorySample()+$" gc0={a-gc0} gc1={b-gc1} gc2={c-gc2} lost={diagnostics.Lost}");
        gc0=a;gc1=b;gc2=c;frameWindow.Reset(now);
    }
    private void TestMetrics()
    {
        try{
            testFolder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"V22",Guid.NewGuid().ToString("N"));
            StartLog();
            SampleFrame();
            ulong now=Time.GetTicksMsec();
            started=now-8;release=now-5;decision=now-2;touchFill=true;
            var file=System.IO.Path.Combine(LogFolder,workName+".jsonl");
            long firstOp=diagnostics!.Begin("attempt","probe fill");
            using(diagnostics.Use(firstOp))ReportFill(32,7,0,true,6);
            long laterOp=diagnostics.Begin("command","probe later");
            RenderingServer.ForceDraw();
            diagnostics.Highlight();
            touchFill=false;
            if(timings.Count!=1)throw new Exception("frame callback");
            ReportFill(42,1,now);
            StartLog();
            RenderingServer.ForceDraw();
            EndLog();
            if(timings.Count!=1)throw new Exception("cross-project timing");
            int hits=0;
            foreach(var line in System.IO.File.ReadLines(file)){
                using var json=System.Text.Json.JsonDocument.Parse(line);
                var row=json.RootElement;
                string? kind=row.GetProperty("event").GetString();
                if(kind is "bucket" or "bucket_phases" or "highlight"){
                    if(row.GetProperty("op").GetInt64()!=(kind=="highlight"?laterOp:firstOp))throw new Exception("callback identity");
                    hits++;
                }
            }
            if(hits!=3)throw new Exception("missing callback or mark");
            GD.Print(BuildId," metrics ",LogFolder);GetTree().Quit();
        }catch(Exception e){GD.Print(e);GetTree().Quit(1);}
    }
}







