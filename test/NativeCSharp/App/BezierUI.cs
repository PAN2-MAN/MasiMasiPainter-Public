using Godot;
using System.Collections.Generic;
using Vector2=System.Numerics.Vector2;
using MasiMasiPainter.Core;
using V=Godot.Vector2;
namespace MasiMasiPainter.App;
public partial class Main
{
    private bool bezMode,bezClosed;
    private bool bezDraw;
    private float bezTolerance=2;
    private void ConvertWithTrace(int index,float tolerance){
        diagnostics?.Write("bezier_fit_apply_v1",0,System.FormattableString.Invariant($"{index} {tolerance:R}"));
        paper.ConvertBezier(index,tolerance);
        diagnostics?.Write("vector_action_end_v1",0,VectorFillTrace.Geometry(paper,true));
    }
    private int bezIndex=-1,handle=-1,handlePart;
    private int activeNode=-1;
    private Paper? bezLayer;
    private VectorShape? bezOriginal;
    private Vector2 dragStart;
    private BezierNode dragNode;
    private void TraceBezierCommand(string args,System.Action action){
        diagnostics?.Write("bezier_command_v1",0,args);
        action();
        diagnostics?.Write("vector_action_end_v1",0,VectorFillTrace.Geometry(paper,true));
    }
    private readonly List<BezierNode> nodes=new();
    private void StartBezier(bool edit)
    {
        if(!paper.IsVector || paper.Locked || !paper.Visible){Result("rejected",!paper.IsVector?"vector_required":paper.Locked?"locked":"hidden");return;}
        int index=-1;
        if(edit){
            foreach(var (i,_) in selection){if((uint)i<paper.Shapes.Count && !paper.Shapes[i].IsFill){index=i;break;}}
            if(index<0){Result("rejected","no_curve_selected");return;}
        }
        CancelTap();Finish();nodes.Clear();handle=-1;activeNode=-1;bezIndex=index;bezClosed=false;
        bezLayer=paper;bezOriginal=index>=0?paper.Shapes[index]:null;
        if(index>=0){
            var shape=paper.Shapes[index];
            if(shape.Nodes!=null){nodes.AddRange(shape.Nodes);bezClosed=shape.BezierClosed;}
            else{
                var pts=shape.Points;int step=System.Math.Max(1,pts.Count/16);
                for(int i=0;i<pts.Count;i+=step){var p=pts[i];var v=new Vector2(p.X,p.Y);nodes.Add(new(v,v,v,false));}
                if((pts.Count-1)%step!=0){var p=pts[^1];var v=new Vector2(p.X,p.Y);nodes.Add(new(v,v,v,false));}
            }
        }
        redrawMode=false;redrawPoints.Clear();bezMode=true;selecting=false;status.Text="クリックで点、ドラッグでハンドル。Enterで確定、Escで中止";
        QueueRedraw();
    }
    private void CommitBezier(){
        if(!bezMode)return;
        if(paper!=bezLayer || !CanPaint() || nodes.Count<2 ||
           (bezIndex>=0 && ((uint)bezIndex>=paper.Shapes.Count || paper.Shapes[bezIndex]!=bezOriginal))){
            diagnostics?.Write("bezier_cancel_v1",0,"invalid_target_or_nodes");
            Result("rejected","invalid_bezier");return;
        }
        var id=System.Guid.NewGuid();
        diagnostics?.Write("bezier_apply_v1",0,bezIndex+" "+bezClosed+" "+id+" "+ClipboardTrace.EncodeNodes(nodes));
        paper.SetBezier(bezIndex,nodes,bezClosed,id);
        diagnostics?.Write("vector_action_end_v1",0,VectorFillTrace.Geometry(paper,true));
        bezMode=false;nodes.Clear();ClearSelection();UpdateThumbnail();QueueRedraw();
    }
    private void ToggleNodeSmooth(){
        if(!bezMode || (uint)activeNode>=nodes.Count){Result("unchanged","no_active_node");return;}
        nodes[activeNode]=Paper.SetNodeSmooth(nodes[activeNode],!nodes[activeNode].Smooth);
        diagnostics?.Write("bezier_node_mode_v1",0,$"index={activeNode} smooth={nodes[activeNode].Smooth}");
        QueueRedraw();
    }
    private void ToggleBezierClosed(){
        if(!bezMode || nodes.Count<2){Result("unchanged","two_nodes_required");return;}
        bezClosed=!bezClosed;
        diagnostics?.Write("bezier_closed_v1",0,"closed="+bezClosed);
        QueueRedraw();
    }
    private void RemoveBezierNode(int index){
        if((uint)index>=nodes.Count)return;
        nodes.RemoveAt(index);handle=activeNode=-1;
        if(nodes.Count<2)bezClosed=false;
        diagnostics?.Write("bezier_remove_v1",0,"index="+index+" count="+nodes.Count);
        QueueRedraw();
    }
    private bool BezierPointer(InputEvent e)
    {
        if(!bezMode)return false;
        if(e is InputEventKey {Pressed:true} k){
            if(k.Keycode==Key.Escape){diagnostics?.Write("bezier_cancel_v1",0,"escape");bezMode=false;nodes.Clear();QueueRedraw();return true;}
            if(k.Keycode==Key.Enter){CommitBezier();return true;}
            if(k.Keycode==Key.Backspace && nodes.Count>0){RemoveBezierNode(nodes.Count-1);return true;}
        }
        bool kHandleSearch(Vector2 p,out int index,out int part){
            for(int i=0;i<nodes.Count;i++){
                var n=nodes[i];
                if(Vector2.Distance(n.Position,p)<6/CanvasScale){index=i;part=0;return true;}
                if(Vector2.Distance(n.In,p)<6/CanvasScale){index=i;part=2;return true;}
                if(Vector2.Distance(n.Out,p)<6/CanvasScale){index=i;part=1;return true;}
            }
            index=-1;part=0;return false;
        }
        Vector2 Pos(V p){var q=(p-Origin)/CanvasScale;return new(q.X,q.Y);}
        if(e is InputEventMouseButton {ButtonIndex:MouseButton.Right,Pressed:true} r){
            handle=-1;if(kHandleSearch(Pos(r.Position),out int idx,out _))RemoveBezierNode(idx);
            QueueRedraw();return true;
        }
        if(e is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:true,ShiftPressed:true} ins && View.HasPoint(ins.Position) && nodes.Count>=2){
            var (segment,t)=Paper.NearestBezierSegment(nodes,Pos(ins.Position),bezClosed);
            Paper.SplitBezierSegment(nodes,segment,t,bezClosed);
            activeNode=segment+1;QueueRedraw();return true;
        }
        if(e is InputEventMouseButton {ButtonIndex:MouseButton.Left} b){
            var p=Pos(b.Position);
            if(b.Pressed && View.HasPoint(b.Position)){
                handle=-1;handlePart=0;dragStart=p;
                if(kHandleSearch(p,out int found,out int kind)){handle=found;handlePart=kind;}
                if(handle<0){nodes.Add(new(p,p,p,false));handle=nodes.Count-1;handlePart=1;}

                activeNode=handle;dragNode=nodes[handle];
            }else if(!b.Pressed)handle=-1;
            QueueRedraw();return true;
        }
        if(e is InputEventMouseMotion m && handle>=0){
            var n=dragNode;var p=Pos(m.Position);
            if(handlePart==0){var d=p-dragStart;nodes[handle]=n with {Position=n.Position+d,In=n.In+d,Out=n.Out+d};}
            else nodes[handle]=Paper.MoveBezierHandle(n,handlePart==2,p,m.AltPressed);
            QueueRedraw();return true;
        }
        return false;
    }
    private void DrawBezierPreview(){
        if(!bezMode)return;
        var pts=Paper.SampleBezier(nodes,1,bezClosed);
        for(int i=1;i<pts.Count;i++)DrawLine(new(pts[i-1].X,pts[i-1].Y),new(pts[i].X,pts[i].Y),Colors.DeepSkyBlue,2/CanvasScale);
        for(int i=0;i<nodes.Count;i++){
            var n=nodes[i];
            V p=new(n.Position.X,n.Position.Y);
            foreach(var h in new[]{n.In,n.Out}){V v=new(h.X,h.Y);DrawLine(p,v,Colors.Orange,1/CanvasScale);DrawCircle(v,3/CanvasScale,Colors.Orange);}
            DrawCircle(p,4/CanvasScale,i==activeNode?Colors.Orange:Colors.DeepSkyBlue);
        }
    }
}






