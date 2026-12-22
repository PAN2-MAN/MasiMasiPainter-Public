using Godot;
using System;
using System.Collections.Generic;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private readonly CheckBox autoHold=new(){Text="ペンを止めて自動補正",ButtonPressed=true};
    private readonly SpinBox holdStrength=new(){MinValue=10,MaxValue=80,Value=50};
    private readonly List<InkPoint> holdSamples=new();
    private HeldGeometry? corrected;
    private InkPoint[]? heldPreview;
    private InkStyle heldInk;
    private Vector2 still,holdEnd,holdCursor,renderedCursor;
    private ulong stillSince;
    private bool holdActive,repainting;
    private float correctionAlpha=1,correctionDensity;
    private void ArmCorrection(Vector2 p,InkStyle style){
        holdSamples.Clear();corrected=null;heldPreview=null;
        holdActive=autoHold.ButtonPressed&&(contacts.Count==0||penId>=0)&&
            style.Tip is Tip.MediRound or Tip.Marker or Tip.MarkerPressure or Tip.RoundBrush or Tip.Eraser;
        if(!holdActive)return;
        heldInk=style;still=holdCursor=p;stillSince=Time.GetTicksMsec();
        holdSamples.Add(new(p.X,p.Y,style.Width/2,0));
    }
    private bool TrackCorrection(Vector2 p,float r,float force,float alpha,float density,float roll){
        holdCursor=p;
        if(corrected!=null)return true;
        if(holdSamples.Count==1)holdSamples[0]=holdSamples[0] with{Radius=r,Pressure=force,ResponseAlpha=alpha,PaperDensity=density,MarkerRoll=roll};
        if(still.DistanceTo(p)*CanvasScale>4){still=p;stillSince=Time.GetTicksMsec();}
        if(p!=last)holdSamples.Add(new(p.X,p.Y,r,force){ResponseAlpha=alpha,PaperDensity=density,MarkerRoll=roll});
        return false;
    }
    private void PollCorrection(ulong now){
        if(!holdActive||!drawing||suspended)return;
        using var owner=diagnostics?.Use(strokeOp);
        if(corrected!=null){if(holdCursor!=renderedCursor)RenderCorrection();return;}
        if(!autoHold.ButtonPressed){holdActive=false;diagnostics?.Write("hold_skip",0,"disabled");return;}
        if(now<stillSince+1000)return;
        Vector2 lo=still,hi=still;
        foreach(var sample in holdSamples){
            var p=new Vector2(sample.X,sample.Y);lo=lo.Min(p);hi=hi.Max(p);
        }
        if(holdSamples.Count<2||lo.DistanceTo(hi)*CanvasScale<12){
            diagnostics?.Write("hold_skip",now-stillSince,"short");stillSince=ulong.MaxValue-1000;return;
        }
        diagnostics?.Write("hold_detect",now-stillSince,$"samples={holdSamples.Count} strength={holdStrength.Value}");
        ulong start=Time.GetTicksUsec();
        holdEnd=holdCursor;
        corrected=new HeldGeometry(holdSamples,(float)holdStrength.Value/100);
        RenderCorrection();
        string name=corrected.Kind switch{"line"=>"直線","circle"=>"円","ellipse"=>"楕円","rectangle"=>"四角形",_=>"スムース"};
        diagnostics?.Write("hold_preview",(Time.GetTicksUsec()-start)/1000d,corrected.Kind);
        status.Text=name+"に補正しました。離すと確定します";
    }
    private void RenderCorrection(){
        var shift=holdCursor-holdEnd;
        var points=corrected!.Offset(shift.X,shift.Y);
        for(int i=0;i<points.Length;i++)if(Math.Abs(points[i].X)>20000||Math.Abs(points[i].Y)>20000){
            holdCursor=heldPreview==null?holdEnd:renderedCursor;
            diagnostics?.Write("hold_skip",0,"range");return;
        }
        renderedCursor=holdCursor;heldPreview=points;
        paper.RewindLiveRaster();paper.Begin(heldInk.Color,heldInk.Alpha);
        last=new(points[0].X,points[0].Y);pending=true;correctionAlpha=points[0].ResponseAlpha;
        if(heldInk.Tip!=Tip.Eraser)paper.Paths.Add(new(){new(last.X,last.Y)});
        stamps=heldInk.Tip is Tip.Marker or Tip.MarkerPressure?
            new StampPath(paper,heldInk.Tip,heldInk.Width,heldInk.Angle,1u,heldInk.SquareSpacing,heldInk.SquarePressureAlpha):null;
        roundPen=heldInk.Tip==Tip.MediRound?new RoundPenPath(paper,heldInk.Width,heldInk.Pen):null;
        if(texturePath!=null){texturePath=texturePath.Restart();stamps=null;roundPen=null;}
        repainting=true;
        try{
            for(int i=1;i<points.Length;i++){
                var v=points[i];correctionAlpha=v.ResponseAlpha;correctionDensity=v.PaperDensity;correctionRoll=v.MarkerRoll;Stroke(new(v.X,v.Y),Math.Max(.5f,v.Radius),v.Pressure);
            }
        }finally{repainting=false;correctionAlpha=1;}
    }
    private void FinishCorrection(){
        if(corrected!=null&&holdCursor!=renderedCursor)RenderCorrection();
        if(heldPreview is {} pts&&diagnostics!=null){
            diagnostics.Write("hold_replace_v1",0,FormattableString.Invariant($"{corrected!.Kind} {pts[0].X:R} {pts[0].Y:R} {pts.Length-1}"));
            for(int i=1;i<pts.Length;i++){
                var p=pts[i];var screen=Origin+new Vector2(p.X,p.Y)*CanvasScale;
                diagnostics.Point(new(8,active,screen.X,screen.Y,p.X,p.Y,p.Pressure,mappedAlpha?p.ResponseAlpha:0,rollStroke&&texturePath==null?p.MarkerRoll:p.PaperDensity,Math.Max(.5f,p.Radius),
                    rollStroke&&texturePath!=null?System.BitConverter.SingleToInt32Bits(p.MarkerRoll):0,selected));
            }
        }
        holdSamples.Clear();holdActive=false;corrected=null;heldPreview=null;
    }
}
