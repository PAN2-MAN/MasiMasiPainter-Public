using Godot;
using System;
using System.Collections.Generic;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private void ApplySmooth(IEnumerable<(int shape,int point)> targets,float strength,bool simplify)
    {
        if(diagnostics!=null){
            var points=new List<(int shape,int point)>(targets);
            points.Sort();
            diagnostics.Write("smooth_apply_v1",0,FormattableString.Invariant($"{layers.IndexOf(paper)} {strength:R} {simplify} ")+
                string.Join(",",points.ConvertAll(p=> $"{p.shape}:{p.point}")));
        }
        paper.SmoothLines(targets,strength,simplify);
        diagnostics?.Write("smooth_end_v1",0,VectorFillTrace.Geometry(paper,true));
    }
    private bool smoothMode,smoothDrag;
    private long smoothOp;
    private void CancelSmooth(string reason){
        if(!smoothDrag)return;
        using var owner=diagnostics?.Use(smoothOp);
        smoothDrag=false;smoothPoints.Clear();
        diagnostics?.Write("smooth_cancel",0,reason);
        Result("cancelled",reason);
    }
    private float smoothRadius=100,smoothStrength=.5f;
    private readonly HashSet<(int shape,int point)> smoothPoints=new();
    private void AddSmoothBrush(Node parent)
    {
        var radius=Put(parent,new SpinBox{MinValue=1,MaxValue=5000,Value=100,TooltipText="スムース半径 px"});
        var strength=Put(parent,new HSlider{MinValue=0,MaxValue=100,Value=50,TooltipText="スムースの強さ %"});
        Btn(parent,"なぞりスムース",()=>{
            ClearLasso();CancelTap();Finish();ClearSelection();
            if(!paper.IsVector || paper.Locked || !paper.Visible){Result("rejected","vector_unavailable");return;}
            smoothRadius=(float)radius.Value;smoothStrength=(float)strength.Value/100;
            smoothMode=true;status.Text="線をなぞってスムース";
        });
        Btn(parent,"最後の線を整形",()=>{
            if(!paper.IsVector || paper.Locked || !paper.Visible){Result("rejected","vector_unavailable");return;}
            int i=paper.Shapes.Count-1;
            while(i>=0 && paper.Shapes[i].IsFill)i--;
            if(i>=0 && paper.Shapes[i].Nodes!=null){Result("rejected","bezier_unsupported");return;}
            if(i<0){Result("unchanged","no_line");return;}
            long rev=journal.Revision;
            ApplySmooth(new[]{(i,-1)},(float)strength.Value/100,false);
            diagnostics?.Write("smooth_last_v1",0,$"index={i} strength={strength.Value}");
            Result(journal.Revision==rev?"unchanged":"changed","smooth_last");
            UpdateThumbnail();QueueRedraw();
        });
    }
    private void SmoothSample(Vector2 p)
    {
        for(int i=0;i<paper.Shapes.Count;i++){
            var shape=paper.Shapes[i];if(shape.IsFill || shape.Nodes!=null)continue;
            for(int j=1;j<shape.Points.Count-1;j++){
                var q=shape.Points[j];
                if(new Vector2(q.X,q.Y).DistanceTo(p)<=smoothRadius)smoothPoints.Add((i,j));
            }
        }
    }
    private bool SmoothPointer(InputEvent e)
    {
        if(!smoothMode)return false;
        if(e is InputEventMouseButton b && b.ButtonIndex==MouseButton.Left){
            var p=(b.Position-Origin)/CanvasScale;
            if(b.Pressed && View.HasPoint(b.Position) && CanPaint()){
                smoothOp=diagnostics?.Current??0;
                diagnostics?.Write("smooth_start",0,$"layer={selected}");
                smoothPoints.Clear();smoothDrag=true;SmoothSample(p);
            }else if(!b.Pressed && smoothDrag){
                using var owner=diagnostics?.Use(smoothOp);
                SmoothSample(p);smoothDrag=false;
                long stamp=System.Diagnostics.Stopwatch.GetTimestamp();
                long rev=journal.Revision;
                ApplySmooth(smoothPoints,smoothStrength,false);
                diagnostics?.Write("smooth_brush_v1",System.Diagnostics.Stopwatch.GetElapsedTime(stamp).TotalMilliseconds,System.FormattableString.Invariant($"radius={smoothRadius} strength={smoothStrength} points={smoothPoints.Count}"));
                Result(journal.Revision==rev?"unchanged":"changed","smooth_brush");
                smoothPoints.Clear();UpdateThumbnail();QueueRedraw();
            }
            return true;
        }
        if(e is InputEventMouseMotion m && smoothDrag){SmoothSample((m.Position-Origin)/CanvasScale);return true;}
        return false;
    }
}
