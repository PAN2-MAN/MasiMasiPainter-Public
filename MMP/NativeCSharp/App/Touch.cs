using Godot;
using System;
using System.Collections.Generic;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private readonly CheckBox tapFill=new(){Text="指タップ塗り", ButtonPressed=true};
    private Button bucketTool=null!,brushTool=null!,rubberTool=null!;
    private readonly Dictionary<int,Vector2> contacts=new();
    private readonly List<string> timings=new();
    private int penId=-1;
    private int penSamples,mouseDuringPen;
    private float penPeak,penLatest;
    private ulong guardUntil;
    private readonly HashSet<int> ignored=new();
    // Signal-based estimate only. A stationary touch has no pressure/tilt metadata.
    private static bool PenSignal(InputEventScreenDrag d)=>
        InputPressure.PenEvidence(d.Pressure,d.Tilt.LengthSquared(),d.PenInverted);
    private int members,active=-1;
    private bool invalid,gesture,waiting,second,touchFill;
    private ulong down,release,started;
    private Vector2 first,queued;
    private const int Tap=400, Hold=550, Move=12, Double=160, Near=24;
    private void ResetTouches()
    {
        if(fingerErasing)EndFingerErase(true,"reset");
        EndFingerPicker(default,"reset");CancelTap();rejectedDrags.Clear();touchOps.Clear();penId=-1;guardUntil=0;ignored.Clear();contacts.Clear();origins.Clear();
        active=-1;
        waiting=invalid=gesture=second=false;
        members=0;
    }
    public override void _Process(double delta)
    {
        PollFilter();ScrollBrushList(delta);PollBrushSet();SyncColorAndQuickControls();
        roundPenOptions.Visible=tip==Tip.Round;
        squareOptions.Visible=tip==Tip.Square;airOptions.Visible=tip is Tip.Airbrush or Tip.GrainAir or Tip.CopicMarker or Tip.CopicBrush;materialOptions.Visible=tip!=Tip.Airbrush;
        foreach(var (kind,panel) in decorPanels)panel.Visible=tip==kind;
        saiOptions.Visible=tip==Tip.SaiWater;waterOptions.Visible=tip==Tip.Water;edgeOptions.Visible=tip==Tip.Outline;PollLayerLongPress();
        if(!suspended)diagnostics?.Beat();
        SampleFrame();
        PollPhoto();PollImageImport();
        if(!reportedRecovery && diagnostics?.PreviousInterrupted is string prior){
            reportedRecovery=true;
            status.Text="前回の正常終了を確認できません　"+(prior=="unknown"?"":prior[33..]);
        }
        if(!reportedFailure && diagnostics!=null && (diagnostics.Failure!=null || diagnostics.MarkerIssue!=null || diagnostics.Lost>0)){
            reportedFailure=true;status.Text="ログの記録に欠落があります。作品は保存できます";
        }
        ulong now=Time.GetTicksMsec(); ApplyReady();PollCorrection(now);
        if(drawing && (tip is Tip.Airbrush or Tip.GrainAir) && now-lastAirMotion>=100 && now-lastAirHold>=33){
            using var trace=diagnostics?.Use(strokeOp);
            Stroke(last,lastRadius,lastAirPressure,hold:true);lastAirHold=now;
        }
        if(waiting && !second && now-release>=Double)ConfirmTap();
        PollFingerPicker(now);
    }
    private bool toolContact;
    private int previousNodeCount,previousNode;
    private bool TouchTool=>lassoPaint||bezMode||redrawMode||warpMode||lineErase!=null||pickingColor;
    private void ToolTouch(Vector2 position,bool releaseTool)
    {
        if(!toolContact){
            if(!CaptionMode&&!pickingColor && !CanPaint()&&!CanSelectEffect()){Result("rejected",BlockedLayer()??"blocked");invalid=true;return;}
            previousNodeCount=nodes.Count;previousNode=activeNode;
            toolContact=true;
            Pointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=first});
        }
        if(releaseTool){
            toolContact=false;
            Pointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=false,Position=position});
        }else Pointer(new InputEventMouseMotion{Position=position});
    }
    private void AbortGesture()
    {
        if(fingerErasing)EndFingerErase(true,"gesture_interrupted");
        CancelBrushDrag();
        if(warpBaseline!=null||gridIndex>=0){
            if(warpBaseline!=null){
                gridPreview=warpBaseline;
                if(regionShape.Selected==6){
                    shift=initialShift;
                    regionScaleX.SetValueNoSignal(startX);regionScaleY.SetValueNoSignal(startY);
                    regionAngle.SetValueNoSignal(startAngle);
                }
            }
            warpBaseline=null;gridIndex=-1;QueueRedraw();
            diagnostics?.Write("grid_cancel",0,"interrupted");
        }
        if(toolContact){
            if(bezMode && handle>=0 && handle<nodes.Count){
                if(nodes.Count>previousNodeCount)nodes.RemoveAt(handle);else nodes[handle]=dragNode;
                handle=-1;activeNode=previousNode;
            }
            if(warpDrag){warpDrag=drawing=false;warpPreview=null;}
            redrawPoints.Clear();toolContact=false;
            diagnostics?.Write("tool_touch_cancel",0,"interrupted");
        }
        CancelSmooth("gesture_interrupted");
        if(lassoDragging || erasingVector)drawing=false;
        lassoDragging=erasingVector=selectDrag=movingSelection=false;
        lassoPoints.Clear();eraseGesture.Clear();outline.Clear();moveDelta=Vector2.Zero;
        QueueRedraw();
    }
    private readonly HashSet<int> rejectedDrags=new();
    private readonly Dictionary<int,long> touchOps=new();
    private long tapOp;
    private void ConfirmTap()
    {
        using var trace=diagnostics?.Use(tapOp);
        diagnostics?.Write("tap_decision",0,analysis!=null||vectorAnalysis!=null?"speculative":"direct");
        waiting=false;decision=Time.GetTicksMsec();
        if(analysis!=null || vectorAnalysis!=null){confirmed=true;ApplyReady();return;}
        if(!bucket && !tapFill.ButtonPressed){Result("rejected","tap_fill_disabled");return;}
        bool prior=bucket;
        bucket=touchFill=true;
        try{Pointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=queued});}
        finally{bucket=prior;touchFill=false;}
    }
    private void Contact(InputEventScreenTouch t,ulong now)
    {
        int id=t.Index;
        // Some backends can repeat a press without a matching release.
        // Keep the active stroke and its original operation ownership.
        if(t.Pressed && !t.Canceled && active==id && drawing && contacts.ContainsKey(id)){
            using var owner=diagnostics?.Use(touchOps.GetValueOrDefault(id));
            diagnostics?.Write("input_ignored",0,"duplicate_touch_press");
            GetViewport().SetInputAsHandled();
            return;
        }
        rejectedDrags.Remove(id);
        if(t.Pressed && !t.Canceled && View.HasPoint(t.Position)){
            long parent=waiting && now>=release && now-release<=Double && t.Position.DistanceTo(queued)<=Near?tapOp:0;
            foreach(int key in contacts.Keys)if(touchOps.TryGetValue(key,out parent))break;
            touchOps[id]=RecordAttempt("touch-"+id,t.Position,parent);
        }
        touchOps.TryGetValue(id,out var op);
        using var trace=diagnostics?.Use(op);
        try{ProcessContact(t,now,id);}catch(Exception ex){diagnostics?.Error("touch",ex);throw;}
        finally{if(!t.Pressed||t.Canceled)touchOps.Remove(id);}
    }
    private void ProcessContact(InputEventScreenTouch t,ulong now,int id)
    {
        if(View.HasPoint(t.Position)||contacts.ContainsKey(id)||ignored.Contains(id)){
            if(t.Pressed){

                RecordState("touch");
            }
            RecordPoint(t.Canceled?7:t.Pressed?4:5,id,t.Position,flags:ignored.Contains(id)?32:0);
        }
        if(ignored.Contains(id))
        {
            if(!t.Pressed || t.Canceled)ignored.Remove(id);
            GetViewport().SetInputAsHandled();
            return;
        }
        if(t.Pressed && !t.Canceled)
        {
            if(palm.ButtonPressed && penId>=0 && id!=penId)
            {
                diagnostics?.Write("input_ignored",0,"palm_guard");ignored.Add(id);GetViewport().SetInputAsHandled();return;
            }
            EndFingerPicker(default,"multi");
            if(confirmed)FinishConfirmed();
            if(!View.HasPoint(t.Position))
            {
                CancelTap("outside_canvas");
                return;
            }
            GetViewport().SetInputAsHandled();
            if(contacts.Count==0)
            {
                second=waiting && now-release<=Double && t.Position.DistanceTo(queued)<=Near;
                if(waiting&&!second){ConfirmTap();if(confirmed)FinishConfirmed();}
                first=t.Position;down=now;members=0;
                invalid=gesture=false;
            }
            else
            {
                AbortGesture();
                CancelTap("multi_touch");
                if(active>=0){Finish("multi_touch");active=-1;invalid=true;}
                foreach(var other in contacts.Values)if(t.Position.DistanceTo(other)<16){
                    invalid=true;diagnostics?.Write("tap_rejected",0,"contacts_too_close");break;
                }
            }
            contacts[id]=origins[id]=t.Position;
            if(++members>3){invalid=true;diagnostics?.Write("tap_rejected",0,"too_many_contacts");}
            return;
        }
        if(!t.Canceled&&contacts.ContainsKey(id)&&t.Position.DistanceTo(first)<=Move)PollFingerPicker(now);
        if(pickerId==id)EndFingerPicker(t.Position,t.Canceled?"os_cancel":null);
        if(!contacts.Remove(id,out var old))return;
        GetViewport().SetInputAsHandled();
        if(t.Canceled){diagnostics?.Write("gesture_cancel",0,"os_cancel");AbortGesture();}
        if((TouchTool || toolContact) && members==1 && !invalid && !t.Canceled){
            if(!toolContact && (now-down>Tap || (palm.ButtonPressed && down<guardUntil)))Result("rejected","tool_touch_guard");
            else if(!toolContact && (lineErase!=null || pickingColor) && gesture)Result("rejected","tool_drag");
            else ToolTouch(t.Position,true);
            invalid=true;
        }
        if(smoothMode && members==1 && !invalid && !t.Canceled){
            if(!smoothDrag)SmoothPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=first});
            SmoothPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=t.Position});
            invalid=true;
        }
        if(selecting && members==1 && !invalid && !t.Canceled)
        {
            if(!selectDrag)SelectionPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=first});
            SelectionPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=t.Position});
            invalid=true;
        }
        if(lassoPaint)invalid=true;
        if(id==penId)
        {
            penId=-1;guardUntil=now+160;
            invalid=true;
        }
        origins.Remove(id);if(t.Canceled)invalid=true;
        if(active==id){
            if(fingerErasing)EndFingerErase(t.Canceled,t.Canceled?"os_cancel":"release");
            else Finish(t.Canceled?"os_cancel":"release");
            active=-1;invalid=true;
        }
        if(contacts.Count!=0)return;
        if(invalid || gesture || now-down>Tap || (members==1 && first.DistanceTo(t.Position)>Move))
        {
            string reason=t.Canceled?"os_cancel":gesture?"gesture":invalid?"invalid":now-down>Tap?"timeout":"movement";
            if(!gesture && !invalid)diagnostics?.Write("tap_rejected",0,reason);
            CancelTap(reason);return;
        }
        if(members>1){History(members==3);return;}
        if(second)
        {
            CancelTap("double_tap");
            bucket=!bucket;
            (bucket?bucketTool:tip==Tip.Eraser?rubberTool:brushTool).ButtonPressed=true;
            return;
        }
        if(palm.ButtonPressed && down<guardUntil){diagnostics?.Write("tap_rejected",0,"after_pen");CancelTap("after_pen");return;}
        tapOp=diagnostics?.Current??0;
        queued=t.Position;started=down;release=now;waiting=true;
        diagnostics?.Write("tap_wait");
        PrepareTap();
    }
    private void Drag(InputEventScreenDrag d)
    {
        touchOps.TryGetValue(d.Index,out var op);
        using var trace=diagnostics?.Use(op);
        if(contacts.ContainsKey(d.Index)||ignored.Contains(d.Index))
            RecordPoint(6,d.Index,d.Position,d.Pressure,d.Tilt,(d.PenInverted?16:0)|(ignored.Contains(d.Index)?32:0)|(PenSignal(d)?64:0));
        if(ignored.Contains(d.Index)){GetViewport().SetInputAsHandled();return;}
        if(!contacts.TryGetValue(d.Index,out var old))return;
        if(fingerErasing&&active==d.Index&&PenSignal(d)){
            EndFingerErase(true,"pen_identified");gesture=false;invalid=false;
        }
        if(pickerId==d.Index){
            contacts[d.Index]=d.Position;GetViewport().SetInputAsHandled();
            PreviewFingerColor(d.Position);return;
        }
        bool latePen=members==1 && !invalid && !bucket && rejectedDrags.Contains(d.Index);
        if(PenSignal(d) && penId<0 && (!gesture || latePen || (active==d.Index && members==1 && drawing)) && (members==1 || (palm.ButtonPressed && (d.PenInverted || d.Tilt.LengthSquared()>.0001f))))
        {
            CancelTap("pen_signal");
            penId=d.Index;
            diagnostics?.Write("pen_identified",0,latePen?"after_finger_rejection":gesture?"during_stroke":"before_stroke");
            foreach(int id in contacts.Keys)if(id!=penId)ignored.Add(id);
            foreach(int id in ignored){contacts.Remove(id);origins.Remove(id);}
            first=origins[penId];members=1;invalid=false;
        }
        GetViewport().SetInputAsHandled();
        contacts[d.Index]=d.Position;
        if(invalid)return;
        if(contacts.Count==2)
        {
            foreach(var (id,p) in contacts)
            {
                if(id==d.Index)continue;
                float a=p.DistanceTo(old),b=p.DistanceTo(d.Position);
                if(a<2||b<2)continue;
                if(!gesture && d.Position.DistanceTo(origins[d.Index])<=Move)continue;
                gesture=true;
                var anchor=((old+p)/2-Origin)/CanvasScale;
                zoom=Math.Clamp(zoom*b/a,.25f,64);
                offset+=(p+d.Position)/2-Origin-anchor*CanvasScale;
                RecordPoint(9,0,Origin,zoom,offset,radius:CanvasScale);
                QueueRedraw();
            }
            return;
        }
        if(members!=1){if(d.Position.DistanceTo(origins[d.Index])>Move)gesture=true;return;}
        if(TouchTool || toolContact){
            if(!toolContact && penId<0 && first.DistanceTo(d.Position)<=Move)return;
            gesture=true;
            if(lineErase==null && !pickingColor)ToolTouch(d.Position,false);
            return;
        }
        if(smoothMode){
            if(!smoothDrag)SmoothPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=first});
            SmoothPointer(new InputEventMouseMotion{Position=d.Position});gesture=true;return;
        }
        if(selecting)
        {
            if(!selectDrag)SelectionPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=first});
            SelectionPointer(new InputEventMouseMotion{Position=d.Position});
            gesture=true;return;
        }
        if(active<0)
        {
            if(penId<0 && first.DistanceTo(d.Position)<=Move)return;
            gesture=true;CancelTap("drag");
            if(penId<0&&!allowFinger.ButtonPressed&&(!palm.ButtonPressed||down>=guardUntil)){
                if(BeginFingerErase(d.Index,first)){
                    Stroke(SnapGuide((d.Position-Origin)/CanvasScale),Radius(1),1);
                    return;
                }
            }
            if(bucket || (penId<0 && !allowFinger.ButtonPressed)){
                if(rejectedDrags.Add(d.Index))Result("rejected",bucket?"bucket_drag":"finger_disabled");
                return;
            }
            Pointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=first});
            if(!drawing)return;
            active=d.Index;
            penSamples=mouseDuringPen=0;penPeak=0;
        }
        float force=penId==d.Index?InputPressure.NormalizeStylus(d.Pressure):InputPressure.Normalize(d.Pressure);
        penSamples++;penLatest=d.Pressure;penPeak=Math.Max(penPeak,penLatest);
        Stroke(SnapGuide((d.Position-Origin)/CanvasScale),Radius(force),force);
    }
    private readonly Dictionary<int,Vector2> origins=new();

    private void ReportFill(int pixels,double ms,ulong mouseStart,bool speculative=false,double analysisMs=0)
    {
        bool touch=touchFill;
        ulong begin=touch?started:mouseStart;
        ulong up=touch?release:begin;
        ulong waitMs=touch && decision>=release?decision-release:0;
        string mode=paper.IsVector?"vector-face":vector.ButtonPressed?"vector":"raster";
        int distance=gaps[gap.Selected];
        bool composite=!paper.IsVector && all.ButtonPressed;
        var log=diagnostics;
        long sourceOp=log?.Current??0;
        log?.Write("bucket_ready",ms,$"pixels={pixels} mode={mode}");
        ulong ready=Time.GetTicksMsec();
        ulong accepted=touch?decision:begin;
        void Completed()
        {
            RenderingServer.FramePostDraw-=Completed;
            if(log!=diagnostics)return;
            using var trace=log?.Use(sourceOp);
            ulong end=Time.GetTicksMsec();
            if(end<begin || end<up || ready<accepted || accepted<up || up<begin){
                log?.Write("bucket_clock_invalid",ms);return;
            }
            log?.Write("bucket_phases",end-begin,FormattableString.Invariant($"contact_ms={up-begin} decision_ms={waitMs} accepted_to_ready_ms={ready-accepted} ready_to_frame_ms={end-ready} analysis_ms={analysisMs:F3} apply_ms={ms-analysisMs:F3} speculative={speculative} pixels={pixels} mode={mode}"));
            string line=FormattableString.Invariant($"{BuildId},{OS.GetName()},{mode},{distance},{composite},{pixels},{ms:F3},{(touch?"touch":"mouse")},{end-begin},{(touch?(end-up).ToString():"")},unknown,{speculative},{waitMs}");
            if(log==diagnostics)log?.Write("bucket",ms,line);
            timings.Add(line);
            GD.Print(line);
            status.Text=$"{mode}  {pixels} px   計算 {ms:F1} ms   入力→フレーム終了 {end-begin} ms"+(touch?$"   離指後 {end-up} ms":"");
        }
        RenderingServer.FramePostDraw+=Completed;
    }
    private void SaveTimes()
    {
        if(timings.Count==0){Result("unchanged","no_timings");status.Text="計測結果がありません";return;}
        string folder=OS.HasFeature("editor")?System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"),"../Results/CSharp"))+"/":"user://";
        string path=folder+"MMP-"+Time.GetUnixTimeFromSystem().ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+".csv";
        System.IO.Directory.CreateDirectory(ProjectSettings.GlobalizePath(folder));
        using var f=Godot.FileAccess.Open(ProjectSettings.GlobalizePath(path),Godot.FileAccess.ModeFlags.Write);
        if(f==null){Result("failed","timing_file_open");status.Text="保存失敗 "+Godot.FileAccess.GetOpenError();return;}
        f.StoreLine("build,os,mode,gap,all_layers,pixels,compute_ms,input,down_to_frame_ms,up_to_frame_ms,contact_area,speculation,decision_after_up_ms");
        foreach(string record in timings)f.StoreLine(record);
        f.Flush();
        Result(f.GetError()==Error.Ok?"saved":"failed","timings");
        status.Text=f.GetError()==Error.Ok?$"{timings.Count}件保存 {path}":"保存失敗";
    }
}

