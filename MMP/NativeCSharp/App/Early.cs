using Godot;
using System;
using System.Threading;
using System.Threading.Tasks;
using MasiMasiPainter.Core;
using Clock=System.Diagnostics.Stopwatch;
namespace MasiMasiPainter.App;

public partial class Main
{
    private readonly CheckBox early=new(){Text="先行計算",ButtonPressed=true};
    private readonly CheckBox palm=new(){Text="手のひら対策",ButtonPressed=true};
    private readonly CheckBox allowFinger=new(){Text="指でも描画",ButtonPressed=false};
    private CancellationTokenSource? stop;
    private Task<(Paper.Plan plan,double ms)>? analysis;
    private Task<(Paper result,int count,double ms)>? vectorAnalysis;
    private bool confirmed;
    private ulong decision;
    private void CancelTap([System.Runtime.CompilerServices.CallerMemberName] string reason="")
    {
        if((waiting || analysis!=null || vectorAnalysis!=null) && reason!=nameof(ApplyReady))
        {
            long by=diagnostics?.Current??0;
            using var trace=diagnostics?.Use(tapOp);
            diagnostics?.Write("tap_cancel",0,reason);
            if(by!=0 && by!=tapOp)diagnostics?.Write("cancel_source",0,$"op={by}");
        }
        tapOp=0;
        waiting=second=confirmed=false;
        stop?.Cancel();stop?.Dispose();stop=null;
        analysis=null;vectorAnalysis=null;earlyTrace=null;
    }
    private void OnFatal(object sender,UnhandledExceptionEventArgs args){
        if(args.IsTerminating && args.ExceptionObject is Exception ex)diagnostics?.Fatal(ex);
    }
    public override void _ExitTree(){SaveInputPreferences();SaveBrushPreferences();AppDomain.CurrentDomain.UnhandledException-=OnFatal;CancelTap();EndLog();}

    private readonly record struct FillInput(int X,int Y,int Gap,bool All,bool Geometry,int Layer,int Layers,long Revision,Guid Target);
    private FillInput preparedFill;
    private (uint color,double alpha) preparedInk;
    private VectorFillInput earlyInput;
    private VectorFillTrace? earlyTrace;
    private VectorFillInput VectorInput(FillInput f,uint color,int opacity)=>new(f.X,f.Y,f.Gap,color,(byte)opacity,protectEdge.ButtonPressed,transparentPaint.ButtonPressed,splitPaint.ButtonPressed);
    private void TraceVectorFill(FillInput f,VectorFillInput v,string route)
    {
        bool stable=f.Revision==journal.Revision && f.Target==paper.GroupId && f.Layer==selected && f.Layers==layers.Count;
        diagnostics?.Write("vector_fill_v1",0,FormattableString.Invariant($"{f.Layer} {f.Target:N} {v.X} {v.Y} {v.Gap} {v.Color} {v.Alpha} {v.Protect} {v.Erase} {v.Split} {route} {stable}"));
    }
    private void EndVectorFill(VectorFillTrace trace)
    {
        diagnostics?.Write("vector_fill_end",0,VectorFillTrace.Geometry(paper)+" "+trace.Ids);
    }
    private FillInput CaptureFill(Vector2 p)=>new((int)p.X,(int)p.Y,gaps[gap.Selected],all.ButtonPressed,vector.ButtonPressed,selected,layers.Count,journal.Revision,paper.GroupId);
    private void TraceFill(FillInput input,string route,uint color,int opacity)
    {
        bool stable=input.Revision==journal.Revision && input.Target==paper.GroupId && input.Layer==selected && input.Layers==layers.Count;
        diagnostics?.Write("fill_v4",0,FormattableString.Invariant($"{input.Layer} {input.Layers} {input.X} {input.Y} {input.Gap} {input.All} {input.Geometry} {color} {opacity} {route} {stable}"));
    }
    private void PrepareTap()
    {
        if(!CanPaint() || !early.ButtonPressed || (!bucket && !tapFill.ButtonPressed))return;
        if(alpha.Value<=0 && !(paper.IsVector && transparentPaint.ButtonPressed))return;
        var point=(queued-Origin)/CanvasScale;
        if(point.X<0||point.Y<0||point.X>=paper.Width||point.Y>=paper.Height)return;
        int distance=gaps[gap.Selected];
        preparedInk=(ink.Color.ToAbgr32(),alpha.Value);
        if(paper.IsVector)
        {
            diagnostics?.Write("analysis_start",0,"vector");
            var snapshot=paper.VectorSnapshot();
            uint color=ink.Color.ToAbgr32();
            byte opacity=(byte)Math.Round(alpha.Value*255/100);
            preparedFill=CaptureFill(point);
            earlyInput=VectorInput(preparedFill,color,opacity);
            var traceJob=earlyTrace=new VectorFillTrace(earlyInput);
            stop=new();var cancellation=stop.Token;
            vectorAnalysis=Task.Run(()=>{
                cancellation.ThrowIfCancellationRequested();
                long stamp=Clock.GetTimestamp();
                int count=traceJob.Apply(snapshot,cancellation);
                cancellation.ThrowIfCancellationRequested();
                return (snapshot,count,Clock.GetElapsedTime(stamp).TotalMilliseconds);
            },cancellation);
            return;
        }
        if(alpha.Value<=0)return;
        preparedFill=CaptureFill(point);
        bool geometry=preparedFill.Geometry;
        diagnostics?.Write("analysis_start",0,"raster");
        var target=paper.Snapshot();
        var refs=all.ButtonPressed?Paper.RenderStack(WithBackdrop(layers)).ConvertAll(layer=>layer==paper?target:layer.Snapshot()):null;
        stop=new();
        var token=stop.Token;
        analysis=Task.Run(()=>{
            long stamp=Clock.GetTimestamp();
            var plan=target.Analyze((int)point.X,(int)point.Y,refs,distance,geometry,token);
            return (plan,Clock.GetElapsedTime(stamp).TotalMilliseconds);
        },token);
    }
    // Serialize an already accepted edit before a subsequent operation reads its pixels.
    private void FinishConfirmed()
    {
        using var trace=diagnostics?.Use(tapOp);
        if(confirmed && vectorAnalysis!=null)
        {
            try{vectorAnalysis.GetAwaiter().GetResult();}catch(Exception) when(vectorAnalysis.IsFaulted || vectorAnalysis.IsCanceled){} // ApplyReady reports the task result once.
            ApplyReady();return;
        }
        if(!confirmed || analysis==null)return;
        try{analysis.GetAwaiter().GetResult();}
        catch(Exception ex){GD.PushError(ex.Message);}
        ApplyReady();
    }
    private void ApplyReady()
    {
        using var trace=diagnostics?.Use(tapOp);
        if(confirmed && (analysis!=null || vectorAnalysis!=null)){
            string? blocked=BlockedLayer();
            if(blocked!=null || preparedInk!=(ink.Color.ToAbgr32(),alpha.Value) ||
                preparedFill!=CaptureFill(new Vector2(preparedFill.X,preparedFill.Y)) ||
                (vectorAnalysis!=null && earlyInput!=VectorInput(preparedFill,ink.Color.ToAbgr32(),(int)Math.Round(alpha.Value*255/100)))){
                string reason=blocked??"stale_fill_input";
                CancelTap(reason);
                Result("rejected",reason);
                status.Text="塗りつぶしを中止しました。レイヤーや設定をご確認ください";
                return;
            }
        }
        if(confirmed && vectorAnalysis!=null)
        {
            if(!vectorAnalysis.IsCompleted)return;
            var vectorJob=vectorAnalysis;
            var fillTrace=earlyTrace!;
            CancelTap();
            if(!vectorJob.IsCompletedSuccessfully){
                if(vectorJob.Exception!=null)diagnostics?.Error("vector_analysis",vectorJob.Exception);
                else diagnostics?.Write("analysis_cancel",0,"vector");
                status.Text="先行計算を中止";return;}
            var (result,vectorCount,vectorMs)=vectorJob.Result;
            TraceVectorFill(preparedFill,earlyInput,"early");
            long vectorStamp=Clock.GetTimestamp();
            long beforeVector=journal.Revision;
            if(vectorCount>0)paper.CommitVectorPreview(result);
            double duration=vectorMs+Clock.GetElapsedTime(vectorStamp).TotalMilliseconds;
            EndVectorFill(fillTrace);
            FillResult(beforeVector,vectorCount,result.FillOutcome);
            UpdateThumbnail();touchFill=true;
            ReportFill(vectorCount,duration,0,true,vectorMs);
            touchFill=false;QueueRedraw();return;
        }
        if(!confirmed || analysis==null || !analysis.IsCompleted)return;
        var job=analysis;
        CancelTap();
        if(!job.IsCompletedSuccessfully)
        {
            status.Text="先行計算を中止";
            if(job.Exception!=null){diagnostics?.Error("raster_analysis",job.Exception);GD.PushError(job.Exception.ToString());}
            else diagnostics?.Write("analysis_cancel",0,"raster");
            return;
        }
        var (plan,ms)=job.Result;
        uint fillColor=ink.Color.ToAbgr32();
        int fillAlpha=(int)Math.Round(alpha.Value*255/100);
        TraceFill(preparedFill,"early",fillColor,fillAlpha);
        long stamp=Clock.GetTimestamp();
        long beforeRaster=journal.Revision;
        int count=paper.Apply(plan,fillColor,fillAlpha);
        touchFill=true;
        FillResult(beforeRaster,count,paper.FillOutcome);
        double elapsed=Clock.GetElapsedTime(stamp).TotalMilliseconds;
        if(journal.Revision!=beforeRaster)UpdateThumbnail();
        ReportFill(count,ms+elapsed,0,true,ms);
        touchFill=false;
        QueueRedraw();
    }
}
