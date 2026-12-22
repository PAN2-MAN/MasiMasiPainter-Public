using Godot;
using System;
using System.IO;
using System.Text.Json;
namespace MasiMasiPainter.App;

public partial class Main
{
    private readonly Button highlight=new(){
        Text="ハイライト",TooltipText="直前の操作に調査用の印を付けます",
        FocusMode=FocusModeEnum.None
    };
    private void MarkPrevious()
    {
        status.Text=diagnostics?.Highlight()??"記録中の作品がありません";
    }
    private bool IsHighlightPress(InputEvent e)
    {
        if(!highlight.IsVisibleInTree())return false;
        if(e is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:true} b)
            return highlight.GetGlobalRect().HasPoint(b.Position);
        if(e is InputEventScreenTouch {Pressed:true} t)
            return highlight.GetGlobalRect().HasPoint(t.Position);
        return false;
    }
    private long RecordAttempt(string source,Vector2 position,long parent=0)
    {
        if(diagnostics==null)return 0;
        string mode=bezMode?"bezier":redrawMode?"redraw":warpMode?"warp":lineErase!=null?"line_erase":
            lassoPaint?"lasso":selecting?"selection":bucket?"bucket":tip.ToString();
        var p=(position-Origin)/CanvasScale;
        return diagnostics.Begin("attempt",FormattableString.Invariant($"source={source} tool={mode} x={p.X:F2} y={p.Y:F2} layer={selected} layer_id={paper.GroupId:N} locked={paper.Locked} visible={paper.Visible}"),parent);
    }

    private void TestHighlight()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),"S3V12R-highlight",Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);
            foreach(int w in new[]{768,1024,1152}){
                Size=new(w,648);LayoutStudio();
                var row=(HBoxContainer)works.GetParent();
                if(row.Position.X+row.GetCombinedMinimumSize().X>highlight.Position.X ||
                   highlight.Position.X+highlight.Size.X>w)throw new Exception("layout "+w);
            }
            GetWindow().Size=new Vector2I(1152,648);Position=Vector2.Zero;
            StartLog();
            string path=Path.Combine(LogFolder,workName+".jsonl");
            void Mark(){
                var pos=highlight.GetGlobalRect().GetCenter();
                GetViewport().PushInput(new InputEventMouseMotion{Position=pos,GlobalPosition=pos},true);
                foreach(bool held in new[]{true,false})
                    GetViewport().PushInput(new InputEventMouseButton{Pressed=held,ButtonIndex=MouseButton.Left,Position=pos,GlobalPosition=pos},true);
            }
            paper.Locked=true;
            foreach(bool held in new[]{true,false})_Input(new InputEventMouseButton{
                Pressed=held,ButtonIndex=MouseButton.Left,Position=View.GetCenter()});
            diagnostics!.Write("frames");
            Mark();Mark();GD.Print("target=",highlight.GetGlobalRect()," viewport=",GetViewportRect()," hover=",GetViewport().GuiGetHoveredControl()," status=",status.Text);
            if(paper.Pixels.Count!=0 || journal.UndoCount!=0)throw new Exception("edit");
            paper.Locked=false;
            var now=Time.GetTicksMsec();
            Contact(new InputEventScreenTouch{Index=4,Position=View.GetCenter(),Pressed=true},now);
            Contact(new InputEventScreenTouch{Index=4,Position=View.GetCenter(),Pressed=false},now+1);
            _Input(new InputEventScreenTouch{Index=5,Position=highlight.GetGlobalRect().GetCenter(),Pressed=true});
            Mark();
            if(!waiting)throw new Exception("pending tap canceled");
            CancelTap();EndLog();
            int marks=0;long target=0,refused=0,waitingOp=0,canceled=0;
            foreach(var line in File.ReadLines(path)){
                using var doc=JsonDocument.Parse(line);var row=doc.RootElement;
                var kind=row.GetProperty("event").GetString();
                if(kind=="attempt")target=row.GetProperty("seq").GetInt64();
                if(kind=="result" && row.GetProperty("detail").GetString()!.StartsWith("rejected reason=locked "))refused=row.GetProperty("op").GetInt64();
                if(kind=="tap_cancel" && marks==3)canceled=row.GetProperty("op").GetInt64();
                if(kind=="unfinished")throw new Exception("unexpected pending operation");
                if(kind!="highlight")continue;
                if(row.GetProperty("op").GetInt64()!=target || row.GetProperty("stall_id").GetInt64()!=0)throw new Exception("wrong link");
                var stage=row.GetProperty("target_stage").GetString();
                if(marks<2){
                    if(refused!=target || stage!="")throw new Exception("missing refusal");
                }else{
                    if(stage is not ("tap_wait" or "analysis_start"))throw new Exception("missing tap");
                    waitingOp=target;
                }
                var detail=row.GetProperty("detail").GetString()!;
                if(target==0 || !detail.Contains($"target_seq={target} ") ||
                    !detail.Contains(marks<2?"locked=True":"source=touch-4"))throw new Exception(detail);
                marks++;
            }
            if(marks!=3 || canceled!=waitingOp || waitingOp==0)throw new Exception("missing marks");
            GD.Print("S3V12R highlight PASS ",path);GetTree().Quit();
        }catch(Exception e){GD.Print(e);GetTree().Quit(1);}
    }
}




