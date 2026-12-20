using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace MasiMasiPainter.Core;

public sealed partial class WorkLog
{
    private readonly object pulseLock=new();
    private long pulse;
    private double nextReport=1000;
    private bool stalled,paused;
    public void Beat(bool pause=false)
    {
        lock(pulseLock){
            long now=Stopwatch.GetTimestamp();
            if(stalled)Signal(pause?"stall_pause":"stall_end",now);
            pulse=now;paused=pause;stalled=false;nextReport=1000;
        }
    }
    private void Signal(string kind,long now)
    {
        if(!queue.Writer.TryWrite(new(0,now,kind,Stopwatch.GetElapsedTime(pulse,now).TotalMilliseconds,"")))
            Interlocked.Increment(ref lost);
    }
    private void PollPulse()
    {
        lock(pulseLock){
            if(pulse==0 || paused)return;
            long now=Stopwatch.GetTimestamp();
            double gap=Stopwatch.GetElapsedTime(pulse,now).TotalMilliseconds;
            if(gap<nextReport)return;
            Signal(stalled?"stall_pending":"stall_start",now);
            stalled=true;nextReport=gap+2000;
        }
    }

    // Only the writer owns these stages. Replay uses the same transition rules.
    private sealed class Stages
    {
        internal readonly Dictionary<long,string> Active=new();
        internal void Observe(long op,string kind,string detail)
        {
            if(op<=0)return;
            switch(kind){
                case "command" when detail!="open_cancel":
                case "export_start":case "stroke_start":case "tap_wait":case "tap_decision":case "analysis_start":
                case "bucket_start":case "bucket_ready":
                    Active[op]=kind;break;
                case "export_end":case "command_end":case "load_switch":case "finish":case "tap_cancel":
                case "analysis_cancel":case "bucket_phases":case "bucket_clock_invalid":
                    Active.Remove(op);break;
                case "error" when detail.StartsWith("vector_analysis ") || detail.StartsWith("raster_analysis "):
                case "result" when detail.StartsWith("failed ") || detail.StartsWith("rejected "):
                    if(Active.GetValueOrDefault(op) is "command" or "tap_wait" or "tap_decision" or "analysis_start" or "bucket_start")Active.Remove(op);
                    break;
            }
        }
    }
    private readonly Stages stages=new();
    // Writer only. Keep the latest interruption, never an unbounded list of operations.
    private long stallId;
    private readonly HashSet<long> lastStallOps=new();
    private string HighlightFields(long op)
    {
        string stage=stages.Active.GetValueOrDefault(op)??"";
        long related=lastStallOps.Contains(op)?stallId:0;
        return $",\"target_stage\":\"{stage}\",\"stall_id\":{related}";
    }
    private void ReportStages(StreamWriter output,string kind,long stamp,double duration)
    {
        if(kind=="stall_start"){stallId++;lastStallOps.Clear();}
        if(kind is "stall_start" or "stall_pending")lastStallOps.UnionWith(stages.Active.Keys);
        long incident=kind=="unfinished"?0:stallId;
        double at=Stopwatch.GetElapsedTime(origin,stamp).TotalMilliseconds;
        void Emit(long op,string stage)=>output.WriteLine(FormattableString.Invariant(
            $"{{\"v\":1,\"session\":\"{session}\",\"seq\":0,\"op\":{op},\"stall_id\":{incident},\"event\":\"{kind}\",\"at_ms\":{at:F3},\"duration_ms\":{duration:F3},\"detail\":\"{stage}\",\"lost\":{Lost}}}"));
        if(kind.StartsWith("stall_"))Emit(0,"frame");
        if(kind is "stall_start" or "stall_pending" or "unfinished")
            foreach(var pair in stages.Active)Emit(pair.Key,pair.Value);
    }
    private void RecoverStages(StreamWriter output,string path,string old)
    {
        if(old.Length<=33)return;
        string prior=old[..32];
        var snapshot=new Stages();
        bool incomplete=false,seen=false;
        try{
            using var input=new FileStream(Path.Combine(Path.GetDirectoryName(path)!,old[33..]+".jsonl"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
            using var reader=new StreamReader(input);
            while(reader.ReadLine() is string line){
                if(!line.Contains(prior,StringComparison.Ordinal))continue;
                try{
                    using var doc=JsonDocument.Parse(line);
                    var r=doc.RootElement;
                    if(r.GetProperty("session").GetString()!=prior)continue;
                    seen=true;
                    if(r.TryGetProperty("lost",out var loss) && loss.GetInt64()>0)incomplete=true;
                    if(!r.TryGetProperty("op",out var id) || id.GetInt64()==0)continue;
                    snapshot.Observe(id.GetInt64(),r.GetProperty("event").GetString()??"",r.TryGetProperty("detail",out var d)?d.GetString()??"":"");
                }catch(Exception){incomplete=true;}
            }
        }catch(Exception){incomplete=true;}
        void Emit(long id,string stage)=>output.WriteLine($"{{\"v\":1,\"session\":\"{session}\",\"seq\":0,\"event\":\"previous_unfinished_check\",\"previous_session\":\"{prior}\",\"previous_op\":{id},\"stage\":\"{stage}\",\"incomplete\":{(incomplete||!seen?"true":"false")}}}");
        Emit(0,"summary");
        foreach(var pair in snapshot.Active)Emit(pair.Key,pair.Value);
    }
}
