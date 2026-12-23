using Godot;
using System.Collections.Generic;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private LineEraseMode? lineErase;
    private VBoxContainer? vectorEraserPanel;
    private readonly OptionButton vectorEraserMode=new();
    private SpinBox? vectorEraserSize;
    private CheckBox? vectorEraserPressure;
    private void AddVectorEraserControls(Node parent)
    {
        vectorEraserPanel=Put(parent,new VBoxContainer());
        Put(vectorEraserPanel,new Label{Text="ベクター消しゴム"});
        Put(vectorEraserPanel,vectorEraserMode);
        foreach(string label in new[]{"なぞった部分","交点まで","一筆全体"})vectorEraserMode.AddItem(label);
        vectorEraserMode.ItemSelected+=i=>diagnostics?.Write("vector_eraser_mode",0,i.ToString());
        Put(vectorEraserPanel,new Label{Text="消しゴムの太さ（px）"});
        vectorEraserSize=Put(vectorEraserPanel,new SpinBox{MinValue=1,MaxValue=15000,Step=1});
        vectorEraserSize.ValueChanged+=v=>spin.Value=v;
        vectorEraserPressure=Put(vectorEraserPanel,new CheckBox{Text="筆圧で太さを変える"});
        vectorEraserPressure.Toggled+=v=>pressure.ButtonPressed=v;
        SyncVectorEraserControls();
    }
    private void SyncVectorEraserControls()
    {
        if(vectorEraserPanel==null)return;
        if(paper.IsVector&&tip==Tip.Eraser){
            if(vectorEraserSize!=null)vectorEraserSize.SetValueNoSignal(spin.Value);
            vectorEraserPressure?.SetPressedNoSignal(pressure.ButtonPressed);
            if(shownOptions!="ベクター消しゴム")ShowOptions("ベクター消しゴム");
        }else if(shownOptions=="ベクター消しゴム")ShowOptions("ブラシ");
    }
    private int eraseModeAtStart;
    private void AddLineEraseControls(Node parent)
    {
        var options=Put(parent,new OptionButton());
        foreach(string name in new[]{"交点まで","一筆全体","つながった線"})options.AddItem(name);
        Btn(parent,"線消去",()=>{
            CancelTap();Finish();ClearSelection();ClearLasso();
            if(!paper.IsVector)return;
            lineErase=(LineEraseMode)options.Selected;
            status.Text="消す線をタップしてください";
        });
        options.ItemSelected+=i=>{if(lineErase!=null)lineErase=(LineEraseMode)i;};
    }
    private bool LineErasePointer(InputEvent e)
    {
        if(lineErase is not LineEraseMode mode || !paper.IsVector)return false;
        if(e is InputEventMouseButton b && b.ButtonIndex==MouseButton.Left)
        {
            if(b.Pressed && View.HasPoint(b.Position))
            {
                var p=(b.Position-Origin)/CanvasScale;
                float margin=3/CanvasScale;
                diagnostics?.Write("line_erase_v1",0,System.FormattableString.Invariant($"{selected} {paper.GroupId:N} {p.X:R} {p.Y:R} {margin:R} {(int)mode}"));
                var before=journal.Revision;
                RecordErase(next=>paper.EraseLine(new(p.X,p.Y),margin,mode,next));
                if(before!=journal.Revision)Result("changed","line_erase");
                else if(BlockedLayer() is string reason)Result("rejected",reason);
                else Result("unchanged","line_no_hit");
                UpdateThumbnail();QueueRedraw();
            }
            return true;
        }
        return false;
    }
    private readonly List<InkPoint> eraseGesture=new();
    private bool erasingVector;
    private void BeginVectorErase(Vector2 p)
    {
        erasingVector=true;drawing=true;eraseGesture.Clear();
        eraseGesture.Add(new(p.X,p.Y,width/2,1));
        eraseModeAtStart=vectorEraserMode.Selected;
        diagnostics?.Write(eraseModeAtStart==1?"brush_erase_center_v3":"brush_erase_mode_v2",0,System.FormattableString.Invariant($"{selected} {paper.GroupId:N} {p.X:R} {p.Y:R} {width/2:R} {eraseModeAtStart}"));
    }
    private void ContinueVectorErase(Vector2 p,float radius,float pressure)
    {
        eraseGesture.Add(new(p.X,p.Y,radius,pressure));QueueRedraw();
    }
    private void RecordErase(System.Action<System.Func<System.Guid>> apply)
    {
        var ids=new List<System.Guid>();
        System.Guid Next(){var id=System.Guid.NewGuid();ids.Add(id);return id;}
        long begin=System.Diagnostics.Stopwatch.GetTimestamp();
        apply(Next);
        diagnostics?.Write("erase_end_v1",System.Diagnostics.Stopwatch.GetElapsedTime(begin).TotalMilliseconds,
            VectorFillTrace.Geometry(paper,true)+" "+string.Join(",",ids));
    }
    private void EndVectorErase()
    {
        if(!erasingVector)return;
        erasingVector=false;
        try{RecordErase(next=>{
            if(eraseModeAtStart==0)paper.EraseVector(eraseGesture,next);
            else if(eraseModeAtStart==1)paper.EraseToCenterIntersection(eraseGesture,next);
            else paper.EraseLineGesture(eraseGesture,LineEraseMode.Stroke,next);
        });}
        catch(System.InvalidOperationException ex){diagnostics?.Error("erase",ex);status.Text=ex.Message;}
        eraseGesture.Clear();
        QueueRedraw();UpdateThumbnail();
    }
    private void DrawVectorErase()
    {
        if(!erasingVector || eraseGesture.Count==0)return;
        var p=eraseGesture[^1];
        DrawArc(new(p.X,p.Y),p.Radius,0,Mathf.Tau,48,Colors.Gray,1/CanvasScale);
    }
}
