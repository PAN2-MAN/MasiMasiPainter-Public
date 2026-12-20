using System;
using System.Diagnostics;
using static System.Buffers.Binary.BinaryPrimitives;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace MasiMasiPainter.Core;

public static class WorkNames
{
    public static string New(string works,string data,DateTimeOffset now)
    {
        string stem=now.ToOffset(TimeSpan.FromHours(9)).ToString("yyyy-MMdd-HHmm",System.Globalization.CultureInfo.InvariantCulture);
        for(int n=1;;n++){
            string name=n==1?stem:stem+"-"+n.ToString("D2",System.Globalization.CultureInfo.InvariantCulture);
            if(!File.Exists(Path.Combine(works,name+".mmp")) && !File.Exists(Path.Combine(data,name+".jsonl")))return name;
        }
    }
}

// Only the worker formats and writes records. No Godot objects cross threads.
public readonly record struct InputSample(int Kind,int Id,float X,float Y,float CanvasX,float CanvasY,
    float Pressure,float TiltX,float TiltY,float Radius,int Flags,int Layer);

public sealed partial class WorkLog : IDisposable
{
    private readonly record struct Entry(long Seq,long Stamp,string Kind,double Ms,string Detail,InputSample Sample=default,long Op=0,long Parent=0,TaskCompletionSource<long>? Snapshot=null);
    private readonly Channel<Entry> queue=Channel.CreateBounded<Entry>(2048);
    private readonly Task writer;
    internal double DataSyncMs {get;private set;}
    internal double MarkerSyncMs {get;private set;}
    private readonly long origin=Stopwatch.GetTimestamp();
    private readonly string session=Guid.NewGuid().ToString("N");
    private long sequence,lost;
    private volatile string? failure;
    public string? Failure=>failure;
    public long Lost=>Interlocked.Read(ref lost);
    public WorkLog(string path,string platform,string build,string? marker=null)
    {
        Write("session",0,DateTimeOffset.UtcNow.ToString("O")+" "+platform+" "+build);
        writer=Task.Run(()=>Drain(path,marker));
    }
    // UI thread only. Frame statistics, errors and prior highlights never replace the target.
    private long actionSeq,actionStamp;
    private string actionLabel="";
    private int markNumber;
    // Operation IDs are the start sequence within this log session. A scope is
    // synchronous only. Capture the number, never the scope, across callbacks.
    public long Current {get;private set;}
    public string OperationKey=>session+"/"+Current;
    public readonly struct Scope : IDisposable
    {
        private readonly WorkLog? owner;
        private readonly long prior;
        internal Scope(WorkLog log,long id){owner=log;prior=log.Current;log.Current=id;}
        public void Dispose(){if(owner!=null)owner.Current=prior;}
    }
    public Scope Use(long id)=>new(this,id);
    public long Begin(string kind,string detail,long parent=0,bool highlightable=true)
    {
        long seq=Interlocked.Increment(ref sequence);
        long stamp=Stopwatch.GetTimestamp();
        if(highlightable){actionSeq=seq;actionStamp=stamp;actionLabel=kind+" "+detail;}
        if(!queue.Writer.TryWrite(new(seq,stamp,kind,0,detail,Op:seq,Parent:parent)))
            Interlocked.Increment(ref lost);
        return seq;
    }
    public void Write(string kind,double ms=0,string detail="")
    {
        if(Current==0 && kind is ("command" or "setting" or "shortcut" or "attempt" or "open")){
            Begin(kind,detail);return;
        }
        long id=kind is "frames" or "frame_gap" or "environment" or "close" or "paused" or "resumed"?0:Current;
        var e=new Entry(Interlocked.Increment(ref sequence),Stopwatch.GetTimestamp(),kind,ms,detail,Op:id);
        if(!queue.Writer.TryWrite(e))Interlocked.Increment(ref lost);
    }
    public string Highlight()
    {
        if(failure!=null)return "ログの記録に失敗しています";
        long stamp=Stopwatch.GetTimestamp();
        long seq=Interlocked.Increment(ref sequence);
        var elapsed=actionSeq==0?0:Stopwatch.GetElapsedTime(actionStamp,stamp).TotalMilliseconds;
        string detail=FormattableString.Invariant($"mark={markNumber+1} target_seq={actionSeq} through_seq={seq-1} elapsed_ms={elapsed:F3} lost={Lost} action={actionLabel}");
        if(!queue.Writer.TryWrite(new(seq,stamp,"highlight",0,detail,Op:actionSeq))){
            Interlocked.Increment(ref lost);return "ハイライトを記録できませんでした";
        }
        markNumber++;
        return actionSeq==0?$"ハイライト #{markNumber}　直前の操作なし（時刻のみ）"
            :$"ハイライト #{markNumber}　操作 {actionSeq}"+(Lost>0?"　ログに欠落あり":"");
    }
    public void Point(InputSample sample)
    {
        if(!queue.Writer.TryWrite(new(Interlocked.Increment(ref sequence),Stopwatch.GetTimestamp(),"",0,"",sample,Current)))
            Interlocked.Increment(ref lost);
    }
    private static void EncodePoint(Span<byte> b,in Entry e,double time)
    {
        // Preserve the points64 layout on both Windows and iOS.
        var p=e.Sample;
        WriteInt64LittleEndian(b,e.Seq);WriteDoubleLittleEndian(b[8..],time);
        WriteInt32LittleEndian(b[16..],p.Kind);WriteInt32LittleEndian(b[20..],p.Id);
        WriteSingleLittleEndian(b[24..],p.X);WriteSingleLittleEndian(b[28..],p.Y);
        WriteSingleLittleEndian(b[32..],p.CanvasX);WriteSingleLittleEndian(b[36..],p.CanvasY);
        WriteSingleLittleEndian(b[40..],p.Pressure);WriteSingleLittleEndian(b[44..],p.TiltX);
        WriteSingleLittleEndian(b[48..],p.TiltY);WriteSingleLittleEndian(b[52..],p.Radius);
        WriteInt32LittleEndian(b[56..],p.Flags);WriteInt32LittleEndian(b[60..],p.Layer);
    }
    private async Task Drain(string path,string? marker)
    {
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var stream=new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.Read);
            bool torn=false;
            if(stream.Length>0){
                stream.Position=stream.Length-1;
                torn=stream.ReadByte()!=10;
                if(torn)stream.WriteByte(10); // preserve partial bytes and isolate the next session
            }
            using var status=marker==null?null:StartMarker(marker,path);
            using var output=new StreamWriter(stream,new UTF8Encoding(false),4096,true);
            if(previous!=null || torn || markerIssue!=null){
                output.WriteLine($"{{\"v\":1,\"session\":\"{session}\",\"seq\":0,\"event\":\"recovery\",\"previous\":\"{JsonEncodedText.Encode(previous??"")}\",\"tail_unterminated\":{(torn?"true":"false")},\"marker_error\":\"{markerIssue}\"}}");
                output.Flush();
            }
            if(previous!=null)RecoverStages(output,path,previous);
            int pendingPoints=0;
            using var tick=new Timer(_=>{
                PollPulse();
                if(Volatile.Read(ref pendingPoints)!=0)queue.Writer.TryWrite(new(0,0,"tick",0,""));
            },null,250,250);
            var packet=new byte[64*128];
            var encoded=new char[4*((packet.Length+2)/3)];
            int used=0;
            long first=0,packetOp=0;
            void FlushPoints(){
                if(used==0)return;
                int length=Convert.ToBase64CharArray(packet,0,used,encoded,0);
                output.Write($"{{\"v\":1,\"session\":\"{session}\",\"seq\":{first},\"op\":{packetOp},\"event\":\"points64\",\"count\":{used/64},\"data\":\"");
                output.Write(encoded,0,length);
                output.WriteLine("\"}");
                used=0;Volatile.Write(ref pendingPoints,0);
            }
            while(await queue.Reader.WaitToReadAsync().ConfigureAwait(false)){
                while(queue.Reader.TryRead(out var e)){
                    if(e.Seq==0){
                        if(e.Snapshot!=null){FlushPoints();output.Flush();e.Snapshot.TrySetResult(stream.Position);}
                        else if(e.Kind!="tick"){FlushPoints();ReportStages(output,e.Kind,e.Stamp,e.Ms);output.Flush();}
                        else if(used>0){FlushPoints();output.Flush();}
                        continue;
                    }
                    if(e.Kind.Length!=0 && Volatile.Read(ref pulse)!=0)stages.Observe(e.Op,e.Kind,e.Detail);
                    double time=Stopwatch.GetElapsedTime(origin,e.Stamp).TotalMilliseconds;
                    if(e.Kind.Length==0){
                        if(used!=0 && packetOp!=e.Op)FlushPoints();
                        if(used==0){first=e.Seq;packetOp=e.Op;Volatile.Write(ref pendingPoints,1);}
                        EncodePoint(packet.AsSpan(used,64),e,time);
                        used+=64;
                        if(used==64*128){FlushPoints();output.Flush();}
                        continue;
                    }
                    FlushPoints();
                    output.WriteLine(FormattableString.Invariant($"{{\"v\":1,\"session\":\"{session}\",\"seq\":{e.Seq},\"op\":{e.Op},\"parent\":{e.Parent},\"at_ms\":{time:F3},\"event\":\"{JsonEncodedText.Encode(e.Kind)}\",\"duration_ms\":{e.Ms:F3},\"detail\":\"{JsonEncodedText.Encode(e.Detail)}\"{(e.Kind=="highlight"?HighlightFields(e.Op):"")}}}"));
                }
                if(used==0)output.Flush();
            }
            FlushPoints();
            ReportStages(output,"unfinished",Stopwatch.GetTimestamp(),0);
            if(Lost>0)output.WriteLine($"{{\"session\":\"{session}\",\"lost\":{Lost}}}");
            output.Flush();
            long syncStart=Stopwatch.GetTimestamp();
            stream.Flush(true);
            DataSyncMs=Stopwatch.GetElapsedTime(syncStart).TotalMilliseconds;
            if(status!=null && !fatal){
                syncStart=Stopwatch.GetTimestamp();
                status.SetLength(0);status.Flush(true);
                MarkerSyncMs=Stopwatch.GetElapsedTime(syncStart).TotalMilliseconds;
            }
        }catch(Exception ex){failure=ex.GetType().Name;queue.Writer.TryComplete();}
    }
    public void Dispose()
    {
        if(!queue.Writer.TryComplete() && writer.IsCompleted)return;
        writer.GetAwaiter().GetResult();
    }
}







