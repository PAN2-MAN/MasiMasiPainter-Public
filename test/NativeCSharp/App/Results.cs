using Godot;
using System;
using System.Collections.Generic;
using MasiMasiPainter.Core;
using Clock=System.Diagnostics.Stopwatch;

namespace MasiMasiPainter.App;

public partial class Main
{
    private long strokeOp,strokeRevision;
    private readonly List<(long op,long revision,long stamp)> pendingDraws=new();
    private int drawnCount;
    private void Result(string outcome,string reason)
    {
        diagnostics?.Write("result",0,$"{outcome} reason={reason} revision={journal.Revision}");
    }
    private string? BlockedLayer()
    {
        if(paper.IsFolder)return "folder";
        if(paper.HasEffect)return "effect_layer";
        if(paper.Caption!=null)return "text_layer";
        if(paper.Locked)return "locked";
        if(!paper.Visible)return "hidden";
        if(paper.FolderId is Guid id){
            foreach(var l in layers)if(l.IsFolder && l.GroupId==id){
                if(l.Locked)return "folder_locked";
                if(!l.Visible)return "folder_hidden";
            }
        }
        return null;
    }
    private void OnEdit(Paper? target,WorkHistory.ChangeInfo info,string direction)
    {
        if(gridPreview!=null)ResetGrid();
        if(target!=null)icons.Remove(target);
        var log=diagnostics;
        if(log==null)return;
        log.Write("data_change",0,LayerHistory.Delta(journal,target,info,direction));
        if(log.Current==0)return;
        if(pendingDraws.Count>=512){log.Write("draw_untracked",0,"queue_full");return;}
        pendingDraws.Add((log.Current,journal.Revision,Clock.GetTimestamp()));
    }
    // Multiple edits may be reflected by the same draw. Never claim physical presentation.
    private void ObserveDraw()
    {
        if(pendingDraws.Count==0)return;
        if(drawnCount==0)RenderingServer.FramePostDraw+=OnDrawnFrame;
        drawnCount=pendingDraws.Count;
    }
    private void OnDrawnFrame()
    {
        RenderingServer.FramePostDraw-=OnDrawnFrame;
        long end=Clock.GetTimestamp();
        for(int i=0;i<drawnCount;i++){
            var item=pendingDraws[i];
            using var scope=diagnostics?.Use(item.op);
            diagnostics?.Write("draw_frame",Clock.GetElapsedTime(item.stamp,end).TotalMilliseconds,$"revision={item.revision} batch={drawnCount}");
        }
        pendingDraws.RemoveRange(0,drawnCount);
        drawnCount=0;
    }
    private void EndDrawTracking()
    {
        if(drawnCount>0)RenderingServer.FramePostDraw-=OnDrawnFrame;
        foreach(var item in pendingDraws){
            using var scope=diagnostics?.Use(item.op);
            diagnostics?.Write("draw_unconfirmed",0,$"revision={item.revision} session_end");
        }
        drawnCount=0;pendingDraws.Clear();strokeOp=0;
    }
    private void FillResult(long before,int count,string reason)
    {
        string outcome=journal.Revision!=before?"changed":"unchanged";
        Result(outcome,$"{reason} {(paper.IsVector?"area":"pixels")}={count}");
    }

    private readonly record struct Observed(long Revision,int Layer,int Selected,int Clips,
        float Zoom,Vector2 Offset,Tip Tip,bool Bucket,bool Selecting,bool Warp,bool Lasso,bool Bezier,bool Redraw,
        float Width,double Alpha,uint Color);
    private Observed Observe()=>new(journal.Revision,selected,selection.Count,clipboard.Count,
        zoom,offset,tip,bucket,selecting,warpMode,lassoPaint,bezMode,redrawMode,width,alpha.Value,ink.Color.ToAbgr32());
    private void CompareState(Observed old)
    {
        var now=Observe();
        diagnostics?.Write("observed",0,FormattableString.Invariant($"revision={old.Revision}->{now.Revision} layer={old.Layer}->{now.Layer} selected={old.Selected}->{now.Selected} clips={old.Clips}->{now.Clips} zoom={old.Zoom}->{now.Zoom} offset={old.Offset.X},{old.Offset.Y}->{now.Offset.X},{now.Offset.Y} state_diff={old!=now}"));
    }
}
