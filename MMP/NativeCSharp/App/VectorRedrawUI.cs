using Godot;
using System.Collections.Generic;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TraceVectorAction(string action,System.Action apply)
    {
        if(diagnostics==null){apply();return;}
        var targets=new List<(int shape,int point)>(selection);targets.Sort();
        diagnostics.Write("vector_action_v1",0,action+" "+ink.Color.ToAbgr32()+" "+
            (byte)System.Math.Round(alpha.Value*2.55)+" "+string.Join(",",targets.ConvertAll(t=>t.shape+":"+t.point)));
        apply();
        diagnostics.Write("vector_action_end_v1",0,VectorFillTrace.Geometry(paper,true));
    }
    private bool redrawMode;
    private int redrawIndex=-1;
    private Paper? redrawLayer;
    private VectorShape? redrawOriginal;
    private readonly List<InkPoint> redrawPoints=new();
    private void BeginRedraw()
    {
        if(!paper.IsVector || paper.Locked || !paper.Visible){Result("rejected",!paper.IsVector?"vector_required":paper.Locked?"locked":"hidden");return;}
        int index=-1;
        foreach(var (i,_) in selection){
            if((uint)i>=paper.Shapes.Count || paper.Shapes[i].IsFill)continue;
            if(index>=0 && index!=i){Result("rejected","multiple_lines");status.Text="一筆を選択してください";return;}
            index=i;
        }
        if(index<0){Result("rejected","no_line_selected");status.Text="描き直す線を選択してください";return;}
        CancelTap();Finish();selecting=false;redrawMode=true;redrawIndex=index;
        redrawLayer=paper;redrawOriginal=paper.Shapes[index];
        redrawPoints.Clear();status.Text="線を描き直してください。Escで中止";
    }
    private bool RedrawPointer(InputEvent e)
    {
        if(!redrawMode)return false;
        if(paper!=redrawLayer || !CanPaint() || (uint)redrawIndex>=paper.Shapes.Count || paper.Shapes[redrawIndex]!=redrawOriginal){
            redrawMode=false;redrawPoints.Clear();diagnostics?.Write("redraw_cancel_v1",0,"stale_target");
            Result("canceled","stale_target");QueueRedraw();return false;
        }
        if(e is InputEventKey {Pressed:true,Keycode:Key.Escape}){
            diagnostics?.Write("redraw_cancel_v1",0,"escape");
            redrawMode=false;redrawPoints.Clear();QueueRedraw();return true;
        }
        void AddPoint(Vector2 pos){
            var p=(pos-Origin)/CanvasScale;
            var s=paper.Shapes[redrawIndex].Style;
            redrawPoints.Add(new(p.X,p.Y,s.Width/2,1));
        }
        if(e is InputEventMouseButton {ButtonIndex:MouseButton.Left} b){
            if(b.Pressed && View.HasPoint(b.Position)){redrawPoints.Clear();AddPoint(b.Position);}
            else if(!b.Pressed && redrawPoints.Count>0){
                AddPoint(b.Position);
                diagnostics?.Write("redraw_apply_v1",0,redrawIndex+" "+ClipboardTrace.EncodePoints(redrawPoints));
                paper.RedrawShape(redrawIndex,redrawPoints);
                diagnostics?.Write("vector_action_end_v1",0,VectorFillTrace.Geometry(paper,true));
                redrawPoints.Clear();redrawMode=false;ClearSelection();UpdateThumbnail();
            }
            QueueRedraw();return true;
        }
        if(e is InputEventMouseMotion m && redrawPoints.Count>0){AddPoint(m.Position);QueueRedraw();return true;}
        return false;
    }
    private void DrawRedrawPreview(){
        for(int i=1;i<redrawPoints.Count;i++)
            DrawLine(new(redrawPoints[i-1].X,redrawPoints[i-1].Y),new(redrawPoints[i].X,redrawPoints[i].Y),Colors.DeepSkyBlue,2/CanvasScale);
    }
}

