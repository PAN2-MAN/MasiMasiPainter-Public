using Godot;
using System;
using System.Collections.Generic;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main : Control
{
    private readonly List<Paper> layers=new(){new Paper()};
    private int selected;
    private Paper paper=>layers[selected];
    private readonly OptionButton selector=new();
    private readonly CheckBox all=new(){Text="全層参照",ButtonPressed=false};
    private readonly Label status=new();
    private bool bucket;
    private readonly CheckBox vector=new(){Text="ベクター（直線分割）"};
    private readonly OptionButton gap=new();
    private readonly CheckBox protectEdge=new(){Text="外周に届く塗りを防ぐ"};
    private readonly int[] gaps={0,8,16,32,64,128};
    private Paper? removed;
    private int removedIndex;
    private void RefreshLayers()
    {
        if(IsComicDrawingLayer(paper))lastComicDrawingLayer=paper;
        compositeView=null;
        foreach(var l in layers){l.Journal=journal;if(!cache.ContainsKey(l))l.Dirty.UnionWith(l.Pixels.Keys);}
        foreach(var l in new List<Paper>(cache.Keys))if(l!=bottomPaper&&!layers.Contains(l))cache.Remove(l);
        if(bottomPaper!=null&&(bottomPaper.Width!=paper.Width||bottomPaper.Height!=paper.Height))UseBackdrop(backdrop,PrepareBackdrop(backdrop,paper));
        ClearSelection();ClearLasso();selector.Clear();
        for(int i=0;i<layers.Count;i++)selector.AddItem(string.IsNullOrWhiteSpace(layers[i].Name)?(layers[i].IsVector?"ベクター ":"レイヤー ")+(i+1):layers[i].Name);
        all.Disabled=vector.Disabled=paper.IsVector;
        protectEdge.Visible=paper.IsVector;
        transparentPaint.Visible=splitPaint.Visible=paper.IsVector;
        selector.Select(selected);
        RebuildLayerRows();
        status.Text=$"{paper.Width} × {paper.Height}     "+selector.GetItemText(selected);
        RefreshLayerControls();SyncFrame();RecordLayers();
        SyncBrushChoices?.Invoke();
        if(shownOptions=="テキスト"){
            regionTool="テキスト";lassoPaint=true;bucket=pickingColor=false;
        }else if(!paper.IsVector&&!paper.IsFolder&&shownOptions is "通常選択" or "グラデ" or "投げ縄塗り"){
            regionTool=shownOptions=="投げ縄塗り"?"paint":shownOptions;
            lassoPaint=true;bucket=pickingColor=false;
        }
        QueueRedraw();
    }
    private readonly Dictionary<Paper,Dictionary<(int x,int y),ImageTexture>> cache = new();
    private readonly byte[] rgba = new byte[Paper.Tile*Paper.Tile*4];
    private Tip currentTip;
    private (double size,double opacity,bool pressure) beforeEraser=(12,100,true);
    private (double size,double opacity,bool pressure) eraserSettings=(12,100,true);
    private Tip tip
    {
        get=>currentTip;
        set
        {
            if(value==currentTip)return;
            if(value==Tip.Eraser){
                beforeEraser=(spin.Value,alpha.Value,pressure.ButtonPressed);
                currentTip=value;
                spin.Value=eraserSettings.size;alpha.Value=eraserSettings.opacity;pressure.ButtonPressed=eraserSettings.pressure;
                pressure.Visible=true;markerPressure.Visible=false;angle.Visible=false;
            }else if(currentTip==Tip.Eraser){
                eraserSettings=(spin.Value,alpha.Value,pressure.ButtonPressed);
                currentTip=value;
                angle.Visible=markerPressure.Visible=value==Tip.Marker;pressure.Visible=value!=Tip.Marker;
                spin.Value=beforeEraser.size;alpha.Value=beforeEraser.opacity;pressure.ButtonPressed=beforeEraser.pressure;
            }else currentTip=value;
            SyncVectorEraserControls();
        }
    }
    private StampPath? stamps;
    private RoundPenPath? roundPen;
    private AirbrushPath? airPath;
    private TextureBrushPath? texturePath;
    private ulong lastAirMotion,lastAirHold;
    private float lastAirPressure;
    private readonly ColorPickerButton ink=new(){Color=Colors.Black,EditAlpha=false,CustomMinimumSize=new Vector2(60,36)};
    private readonly CheckBox pressure=new(){Text="筆圧",ButtonPressed=true};
    private readonly CheckBox markerPressure=new(){Text="筆圧で透明度を変える",Visible=false};
    private readonly SpinBox alpha=new(){MinValue=0,MaxValue=100,Value=100};
    private readonly SpinBox angle=new(){MinValue=0,MaxValue=90,Value=0};
    private bool pending;
    private float EffectiveWidth=>width*DetailProfile.Multiplier;
    private float Radius(float force){
        if(tip==Tip.Eraser)return Math.Max(.5f,width*.5f*(pressure.ButtonPressed?Math.Clamp(InputPressure.Normalize(force)*100/nonBrushMax,0,1):1));
        if(!DetailProfile.AdjustWidth)return Math.Max(.5f,EffectiveWidth*.5f);
        float minimum=tip==Tip.Round?DetailProfile.MinimumWidth/100:
            tip is Tip.Airbrush or Tip.GrainAir or Tip.CopicMarker or Tip.CopicBrush?(float)airMinimum.Value/100:
            DetailProfile.MinimumWidth/100;
        float factor=tip!=Tip.Marker && pressure.ButtonPressed
            ?minimum+(1-minimum)*Math.Clamp(InputPressure.Normalize(force)*100/(tip==Tip.Eraser?nonBrushMax:DetailProfile.WidthPressureMax),0,1):1;
        return Math.Max(.5f,EffectiveWidth*.5f*factor);
    }
    private void Finish([System.Runtime.CompilerServices.CallerMemberName] string reason="")
    {
        bool trace=drawing;long start=trace?System.Diagnostics.Stopwatch.GetTimestamp():0;
        using var owner=diagnostics?.Use(strokeOp!=0?strokeOp:diagnostics.Current);
        if(trace && active>=0)diagnostics?.Write("touch_stroke_end",0,FormattableString.Invariant($"reason={reason} tip={tip} samples={penSamples} last={penLatest:R} peak={penPeak:R} mouse={mouseDuringPen}"));
        if(warpDrag)FinishWarp(warpEnd);
        FinishLasso();
        EndVectorErase();
        if(holdActive)FinishCorrection();
        if(rollStroke)diagnostics?.Write("marker_roll_result",0,$"matched {rollHits} missed {rollMisses}");
        if(straightActive)FinishStraightPen();
        if(pending) Stroke(last,lastRadius);
        rollStroke=false;
        pending=false;
        drawing=false;
        if(paper.IsVector){
            bool draft=paper.HasDraft;
            int first=paper.Shapes.Count;
            paper.FinishVector();
            if(draft)diagnostics?.Write("vector_commit_v1",0,VectorTrace.Describe(paper,first));
            if(draft && bezDraw && tip!=Tip.Eraser && paper.Shapes.Count>first)
                ConvertWithTrace(first,bezTolerance);
        }
        else {roundPen?.FinishDot();roundPen=null;airPath?.Finish();airPath=null;texturePath?.Finish();texturePath=null;materialDensityActive=false;paper.End();paper.BrushBlend="default";paper.BrushAntialias=false;}
        UpdateThumbnail();
        if(trace && strokeOp!=0){
            if(journal.Revision!=strokeRevision)Result("changed","stroke_data");
            else Result("unchanged",tip==Tip.Eraser?"eraser_no_delta":alpha.Value<=0?"zero_opacity":"no_edit_delta");
        }
        strokeOp=0;
        // Decorative fills and other finishing work can change pixels after
        // the last motion frame has already been rendered.
        if(trace)QueueRedraw();
        if(trace)diagnostics?.Write("finish",System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds,$"layer={selected} undo={journal.UndoCount}");
    }
    private void History(bool forward)
    {
        ClearSelection();
        CancelTap(); Finish();
        diagnostics?.Write("history_v1",0,(forward?"redo ":"undo ")+LayerHistory.State(journal,selected,paper));
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var target=journal.Travel(forward);
        diagnostics?.Write(forward?"redo":"undo",timer.Elapsed.TotalMilliseconds,journal.TravelResult);
        Result(journal.TravelResult switch{"empty"=>"unchanged","hidden" or "locked"=>"rejected",_=>"changed"},"history_"+journal.TravelResult);
        if(target!=null)selected=layers.IndexOf(target);
        diagnostics?.Write("history_after",0,LayerHistory.State(journal,selected,paper));
        RefreshLayers();
        QueueRedraw();
    }
    public override void _Notification(int what)
    {
        if(what==NotificationApplicationPaused){EndFingerPicker(default,"pause");SaveInputPreferences();SaveBrushPreferences();FlushMetrics(System.Diagnostics.Stopwatch.GetTimestamp());suspended=true;diagnostics?.Beat(true);diagnostics?.Write("paused");}
        if(what==NotificationApplicationResumed){suspended=false;diagnostics?.Beat();frameWindow.Reset(System.Diagnostics.Stopwatch.GetTimestamp());diagnostics?.Write("resumed");}
        if(what==NotificationWMWindowFocusOut) {rightPicking=false;rightPickPoint=null;pickFeedbackVisible=false;AbortGesture();Finish(); moving=false; ResetTouches();}
    }
    public override void _Input(InputEvent e)
    {
        if(homeVisible)return;
        if(e is InputEventKey {Pressed:true,Echo:false,CtrlPressed:true,Keycode:Key.V} &&
            OS.GetName()=="Windows" && GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit)){
            GetViewport().SetInputAsHandled();PasteExternalImage();return;
        }
        ReadRollInput(e);
        if(e is InputEventScreenDrag sd)brushTilt=sd.Tilt;
        else if(e is InputEventMouseMotion mm)brushTilt=mm.Tilt;
        else if(e is InputEventScreenTouch or InputEventMouseButton)brushTilt=Vector2.Zero;
        if(e is InputEventKey && GetViewport().GuiGetFocusOwner() is TextEdit)return;
        if(sortingBrushes&&SortPointer(e)){GetViewport().SetInputAsHandled();return;}
        if(HandleLayerIconInput(e)){GetViewport().SetInputAsHandled();return;}
        if(HandleLayerGestureInput(e)){GetViewport().SetInputAsHandled();return;}
        if(IsHighlightPress(e))return; // Leave GUI handling intact and do not cancel pending taps.
        if(e is InputEventMouse && e.Device==-1)return;
        using var inputTrace=diagnostics?.Use(MouseOp(e));
        try{DispatchInput(e);}catch(Exception ex){diagnostics?.Error("input",ex);throw;}
    }
    private void DispatchInput(InputEvent e)
    {
        if(active>=0 && drawing && e is InputEventMouse){
            if(++mouseDuringPen==1)diagnostics?.Write("input_ignored",0,"mouse_during_touch_stroke");
            return;
        }
        if(e is InputEventScreenTouch touch){Contact(touch,Time.GetTicksMsec());return;}
        if(e is InputEventScreenDrag drag){Drag(drag);return;}
        if(e is InputEventMouse && e.Device==-1)return;
        TraceMouse(e);
        if(e is InputEventMouseButton {Pressed:true} || e is InputEventKey {Pressed:true}){FinishConfirmed();CancelTap();}
        var beforeZoom=zoom;var beforeOffset=offset;
        Pointer(e);
        if(beforeZoom!=zoom || beforeOffset!=offset)RecordPoint(9,0,Origin,zoom,offset,radius:CanvasScale);
    }
    private void Pointer(InputEvent e)
    {
        if(SmoothPointer(e))return;
        if(BezierPointer(e))return;
        if(RightPickPointer(e))return;
        if(RedrawPointer(e))return;
        if(WarpPointer(e))return;
        if(LineErasePointer(e))return;
        if(LassoPointer(e))return;
        if(SelectionPointer(e))return;
        if(e is InputEventKey {Pressed:true, Echo:false, CtrlPressed:true} k && (k.Keycode==Key.Z || k.Keycode==Key.Y))
        {
            History(k.ShiftPressed || k.Keycode==Key.Y);
            GetViewport().SetInputAsHandled();
            return;
        }
        if(e is InputEventMouseButton b)
        {
            if(!b.Pressed)
            {
                if(b.ButtonIndex==MouseButton.Left && drawing) Finish();
                if(b.ButtonIndex==MouseButton.Middle) moving=false;
                return;
            }
            if(!View.HasPoint(b.Position) || drawing || moving){
                if(diagnostics?.Current>0)Result("rejected",drawing?"stroke_active":moving?"pan_active":"outside_view");
                return;
            }
            var p=(b.Position-Origin)/CanvasScale;
            if(b.ButtonIndex==MouseButton.Middle) moving=true;
            if(b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                float oldZoom=zoom;
                zoom=Math.Clamp(zoom*(b.ButtonIndex==MouseButton.WheelUp?1.25f:.8f),.25f,64);
                offset+=b.Position-Origin-p*CanvasScale;
                Result(oldZoom==zoom?"unchanged":"changed",oldZoom==zoom?"zoom_limit":"zoom");
                QueueRedraw();
            }
            if(b.ButtonIndex==MouseButton.Left)
            {
                if(pickingColor){
                    PickColor(Mathf.FloorToInt(p.X),Mathf.FloorToInt(p.Y),b.ShiftPressed);return;
                }
                if(!CanPaint()){
                    if(paper.HasEffect)status.Text="調整やマスクを外すか、ラスタライズして描画してください";
                    else if(paper.Caption!=null)status.Text="文字はテキストツールで編集できます。描き込むにはラスタライズしてください";
                    if(!paper.IsFolder)
                        diagnostics?.Write(paper.IsVector?"vector_block_v1":"raster_block_v1",0,$"{selected} {paper.GroupId:N}");
                    Result("rejected",BlockedLayer()??"not_paintable");return;
                }
                if(!new Rect2(0,0,paper.Width,paper.Height).HasPoint(p)){Result("rejected","outside_canvas");return;}
                if(!bucket&&paper.AlphaLock&&tip==Tip.Eraser){
                    status.Text="消去するにはαロックを解除してください";Result("rejected","alpha_lock");return;
                }
                if(bucket)
                {
                    diagnostics?.Write("bucket_start",0,paper.IsVector?"vector":"raster");
                    uint fillColor=ink.Color.ToAbgr32();
                    int fillAlpha=(int)Math.Round(alpha.Value*255/100);
                    var input=CaptureFill(p);
                    VectorFillTrace? fillTrace=null;
                    if(paper.IsVector){
                        var args=VectorInput(input,fillColor,fillAlpha);
                        TraceVectorFill(input,args,touchFill?"tap":"mouse");
                        fillTrace=new VectorFillTrace(args);
                    }else TraceFill(input,touchFill?"tap":"mouse",fillColor,fillAlpha);
                    ulong mouseStart=Time.GetTicksMsec(); var start=System.Diagnostics.Stopwatch.GetTimestamp();
                    long beforeFill=journal.Revision;
                    int n;
                    try{n=paper.IsVector
                        ?fillTrace!.Apply(paper)
                        :paper.FillConnected((int)p.X,(int)p.Y,fillColor,fillAlpha,all.ButtonPressed?Paper.RenderStack(WithBackdrop(layers)):null,gaps[gap.Selected],vector.ButtonPressed);
                    }catch(InvalidOperationException ex){diagnostics?.Error("bucket",ex);Result("failed","bucket_exception");status.Text=ex.Message;return;}
                    var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    if(fillTrace!=null)EndVectorFill(fillTrace);
                    FillResult(beforeFill,n,paper.FillOutcome);
                    ReportFill(n,elapsed,mouseStart);
                    UpdateThumbnail();
                    status.Text=paper.IsVector && n==0?"塗りなし　外周保護・不透明度を確認":(paper.IsVector?"ベクター領域 ":"ラスター ")+$"{n} px  計算 {elapsed:F1} ms";
                    QueueRedraw();
                    return;
                }
                drawing=true;sampleTime=Time.GetTicksUsec();previousMotion=Vector2.Zero;responseSpeed=0;
                strokeRandomOpacity=DetailProfile.AdjustOpacity&&DetailProfile.RandomOpacity?
                    Mathf.Lerp(DetailProfile.RandomOpacityMin/100,1,GD.Randf()):1;
                mappedAlpha=!paper.IsVector&&((DetailProfile.AdjustOpacity&&tip!=Tip.Round&&Response.HasAlphaEffect)||DetailOpacityActive);
                vectorMappedAlpha=paper.IsVector&&((DetailProfile.AdjustOpacity&&tip!=Tip.Round&&Response.HasAlphaEffect)||DetailOpacityActive);
                strokeOp=diagnostics?.Current??0;strokeRevision=journal.Revision;diagnostics?.Write("stroke_start");
                guideStart=p;
                p=SnapGuide(p);
                last=p;
                lastRadius=EffectiveWidth/2;
                Tip strokeTip=tip==Tip.Round?Tip.MediRound:tip==Tip.Square?Tip.FixedSquare:tip==Tip.Marker && markerPressure.ButtonPressed?Tip.MarkerPressure:tip;
                var penSettings=CurrentRoundPen();
                string penClock=penSettings.TimeSpacing!=100?FormattableString.Invariant($"clock4:{penSettings.TimeSpacing:R}:{penSettings.Mapped}"):(penSettings.Mapped?"clock3":"clock2");
                string penLog=strokeTip==Tip.MediRound?FormattableString.Invariant($" {penSettings.MinimumPercent:R} {penSettings.PressureAlpha} {penSettings.Ooze} {penSettings.Lines} {penSettings.Spacing:R} {penClock}"):
                    strokeTip==Tip.FixedSquare?FormattableString.Invariant($" {squareSpacing.Value:R} {squareAlpha.ButtonPressed}"):
                    strokeTip is Tip.Pencil or Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Stepped?DecorLog(strokeTip):
                    strokeTip is Tip.SaiWater or Tip.Water or Tip.Outline?WetLog(strokeTip):
                    strokeTip is Tip.GrainAir or Tip.CopicBrush or Tip.CopicMarker?FormattableString.Invariant($" {airFlow.Value:R} {airSoftness.Value:R} {airAlpha.ButtonPressed} {grainSize.Value:R} {grainAmount.Value:R} {bleed.Value:R} {nibAngle.Value:R}"):
                    strokeTip==Tip.Airbrush?FormattableString.Invariant($" {airFlow.Value:R} {airSoftness.Value:R} {airAlpha.ButtonPressed} adaptive3"):"";
                if(paper.IsVector)
                {
                    if(tip==Tip.Eraser){BeginVectorErase(p);return;}
                    paper.Symmetry=symmetryMode;
                    rollStroke=tip==Tip.Marker&&DetailProfile.MarkerRollSync;
                    rollHits=rollMisses=0;
                    var brush=new InkStyle(ink.Color.ToAbgr32(),(byte)Math.Round(alpha.Value*255/100),strokeTip,EffectiveWidth,Mathf.DegToRad((float)angle.Value),strokeTip==Tip.MediRound?penSettings:default,strokeTip==Tip.FixedSquare?(float)squareSpacing.Value:25,strokeTip==Tip.FixedSquare && squareAlpha.ButtonPressed,vectorMappedAlpha);
                    diagnostics?.Write("vector_v1",0,FormattableString.Invariant($"{selected} {(int)strokeTip} {p.X:R} {p.Y:R} {brush.Width:R} {brush.Angle:R} {brush.Color} {brush.Alpha} {(int)paper.Symmetry}")+penLog+(rollStroke?" roll1":"")+(vectorMappedAlpha?" alpha5":""));
                    paper.StartVector(brush);
                    pending=true;return;
                }
                uint rgba=DetailMainColor();
                int opacity=(int)Math.Round(alpha.Value*2.55);
                float radians=Mathf.DegToRad((float)angle.Value);
                var materials=ActiveMaterials();
                materialDensityActive=materials.Paper!=null;
                rollStroke=tip==Tip.Marker&&DetailProfile.MarkerRollSync;
                rollHits=rollMisses=0;
                string materialLog=MaterialLog(materials.Tip,materials.Paper);
                diagnostics?.Write("raster_v1",0,FormattableString.Invariant($"{selected} {(int)strokeTip} {p.X:R} {p.Y:R} {EffectiveWidth:R} {radians:R} {rgba} {opacity}")+penLog+materialLog+(rollStroke?(materialLog.Length>0?" roll2":" roll1"):"")+(mappedAlpha?" alpha4":"")+DetailLogSuffix());
                ArmCorrection(p,new(rgba,(byte)opacity,strokeTip,EffectiveWidth,radians,penSettings,(float)squareSpacing.Value,squareAlpha.ButtonPressed));
                paper.BrushBlend=tip is Tip.Eraser or Tip.Water or Tip.SaiWater?"default":DetailProfile.Blend;
                paper.BrushAntialias=DetailProfile.Antialias;
                paper.Begin(rgba,opacity);
                if(tip!=Tip.Eraser)paper.Paths.Add(new(){new(p.X,p.Y)});
                pending=true;
                if(strokeTip==Tip.DirectionSquare){
                    straightActive=true;straightStart=straightEnd=p;
                    straightColor=rgba;straightOpacity=opacity;
                    straightRadius=lastRadius;straightForce=1;
                }
                stamps=strokeTip is Tip.Square or Tip.FixedSquare or Tip.Marker or Tip.MarkerPressure ? new StampPath(paper,strokeTip,EffectiveWidth,radians,1u,(float)squareSpacing.Value,squareAlpha.ButtonPressed):null;
                roundPen=strokeTip==Tip.MediRound?new RoundPenPath(paper,EffectiveWidth,penSettings):null;
                airPath=strokeTip is Tip.Pencil or Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Stepped or Tip.Airbrush or Tip.GrainAir or Tip.CopicBrush or Tip.CopicMarker or Tip.Outline or Tip.Water or Tip.SaiWater?new AirbrushPath(paper,EffectiveWidth,CurrentMedium(strokeTip)):null;
                texturePath=materials.Tip!=null||materials.Paper!=null?
                    new TextureBrushPath(paper,strokeTip,EffectiveWidth,radians,materials.Tip,materials.Paper,(float)squareSpacing.Value,
                        materials.Paper!=null&&DetailProfile.AdjustDensity?DetailProfile.Density/100:1,
                        strokeTip==Tip.FixedSquare&&squareAlpha.ButtonPressed||strokeTip==Tip.MarkerPressure||strokeTip==Tip.MediRound&&penSettings.PressureAlpha):null;
                if(texturePath!=null){stamps=null;roundPen=null;airPath=null;}
                lastAirMotion=lastAirHold=Time.GetTicksMsec();lastAirPressure=0;
            }
        }
        if(e is InputEventMouseMotion m)
        {
            if(moving){offset+=m.Relative;QueueRedraw();}
            if(drawing)
            {
                // Pressed desktop mouse motion reports 1. Zero is a valid pen
                // sample even before tilt or intermediate pressure is available.
                float force=InputPressure.NormalizeStylus(m.Pressure);
                Stroke(SnapGuide((m.Position-Origin)/CanvasScale),Radius(force),force);
            }
        }
    }
    private void TestStroke()
    {
        SetAnchorsPreset(LayoutPreset.TopLeft); Position=Vector2.Zero;Size=new Vector2(1152,648); LayoutStudio(); bool controls=width==12; slider.Value=slider.MaxValue; controls &= width==5000 && spin.Value==5000; spin.Value=1000; controls &= slider.Value==1000; var point=Origin+Vector2.One*2500*CanvasScale;
        // The 1000 px bound assumes a single nib at 1x, independent of user presets.
        tip=Tip.Round;DetailProfile.Multiplier=1;roundLines.Value=0;roundOoze.Value=0;
        _Input(new InputEventMouseButton {ButtonIndex=MouseButton.Left,Position=point,Pressed=true});
        _Input(new InputEventMouseMotion {Position=point+new Vector2(40,0),Pressure=1});
        _Input(new InputEventMouseButton {ButtonIndex=MouseButton.Left,Position=point,Pressed=false});
        uint Center()=>paper.At(2500,2500);
        int min=2500,max=2500;
        for(int y=1999;y<=3001;y++)if(paper.At(2500,y)!=0){min=Math.Min(min,y);max=Math.Max(max,y);}
        // The round pen's pressure response changes the initial stamp size.
        bool ok=controls && Center()==0xff000000 && width==1000 && min<2500 && max>2500 && min>=2000 && max<=3000;
        GD.Print($"stroke controls={controls} width={width} center={Center():X8} bounds={min}-{max} view={View} point={point}");
        History(false);
        ok &= Center()==0;
        History(true);
        ok &= Center()==0xff000000;
        GD.Print("Input and history: ",ok);
        GetTree().Quit(ok?0:1);
    }
    private ulong sampleTime;
    private Vector2 previousMotion;
    private float responseSpeed;
    private bool mappedAlpha;
    private bool vectorMappedAlpha;
    private void Stroke(Vector2 p,float r,float force=0,bool hold=false)
    {
        if(straightActive){
            PreviewStraightPen(p,r,force);
            return;
        }
        var delta=p-last;
        var now=Time.GetTicksUsec();
        ulong elapsed=now-sampleTime;
        int us=(int)Math.Min(250000UL,elapsed);
        responseSpeed=BrushInputSpeed.FromMotion(delta.Length(),CanvasScale,elapsed);
        sampleTime=now;
        bool timed=!repainting&&(paper.IsVector?tip==Tip.Round&&paper.HasDraft:roundPen!=null);
        var start=last;float startRadius=lastRadius;
        float startForce=previousForce;
        int steps=1;
        Vector2 bend=Vector2.Zero;
        if(tip!=Tip.DirectionSquare&&!pending&&!repainting&&!warpDrag&&!lassoDragging&&!erasingVector&&corrected==null
            &&delta.Length()*CanvasScale>4&&previousMotion.Dot(delta)>0){
            bend=previousMotion.Normalized()*delta.Length()-delta;
            steps=Math.Clamp((int)MathF.Ceiling(bend.Length()*CanvasScale/3),1,8);
        }
        if(delta!=Vector2.Zero)previousMotion=delta;
        previousForce=InputPressure.Normalize(force);
        for(int i=1;i<=steps;i++){
            float t=(float)i/steps;
            var q=i==steps?p:start+delta*t+bend*(t*(1-t)*(1-t));
            PaintSample(q,i==steps?r:Mathf.Lerp(startRadius,r,t),i==steps?force:Mathf.Lerp(startForce,previousForce,t),
                hold && tip==Tip.Airbrush?1:timed?1+us*i/steps-us*(i-1)/steps:0);
        }
    }
    private float previousForce;
    private void PaintSample(Vector2 p,float r,float force,int clock)
    {
        force=InputPressure.Normalize(force);
        float rawForce=force;
        if(!repainting && tip==Tip.Round && (Response.Active||DetailWidthMapped||!DetailProfile.AdjustOpacity)){
            var response=Response;
            float minimum=pressure.ButtonPressed?(float)roundMinimum.Value/100:1;
            r=Radius(force);
            if(DetailProfile.AdjustWidth&&response.WidthPressure.Enabled)r=EffectiveWidth*.5f*response.WidthFactor(force,responseSpeed);
            else if(DetailProfile.AdjustWidth&&response.WidthSpeed.Enabled)r*=response.WidthFactor(force,responseSpeed);
            force=DetailProfile.AdjustOpacity?(response.AlphaPressure.Enabled?1:roundAlpha.ButtonPressed?force:1)*response.AlphaFactor(force,responseSpeed):1;
        }
        else if(!repainting&&DetailProfile.AdjustWidth&&(Response.WidthPressure.Enabled||Response.WidthSpeed.Enabled)){
            if(Response.WidthPressure.Enabled)r=EffectiveWidth*.5f*Response.WidthFactor(force,responseSpeed);
            else r*=Response.WidthFactor(force,responseSpeed);
        }
        float responseAlpha=mappedAlpha||vectorMappedAlpha
            ?repainting?correctionAlpha:tip==Tip.Round||!DetailProfile.AdjustOpacity?1:Response.AlphaFactor(force,responseSpeed):1;
        if(!repainting){r*=DetailWidthOrientation;responseAlpha*=DetailOpacityFactor(rawForce);}
        r=Math.Clamp(r,.5f,7500);
        float grainDensity=materialDensityActive?(repainting?correctionDensity:
            Math.Clamp(DetailProfile.DensityFactor(rawForce,TiltAmount,TiltAxis,responseSpeed),0,1)):0;
        float roll=rollStroke?(repainting?correctionRoll:sampleRoll):0;
        if(!repainting&&holdActive&&TrackCorrection(p,r,force,responseAlpha,grainDensity,roll))return;
        float packedPencilTilt=0;
        if(tip==Tip.Pencil&&DetailProfile.AdjustWidth&&DetailProfile.WidthTilt.Enabled){
            float magnitude=brushTilt.Length();
            if(magnitude>0.000001f){
                float mapped=DetailProfile.WidthTilt.Evaluate(TiltAmount)/magnitude;
                packedPencilTilt=PencilTiltCodec.Pack(brushTilt.X*mapped,brushTilt.Y*mapped);
            }
        }
        if(!repainting&&diagnostics!=null){
            var screen=Origin+p*CanvasScale;
            diagnostics.Point(new(8,active,screen.X,screen.Y,p.X,p.Y,force,mappedAlpha||vectorMappedAlpha?responseAlpha:0,rollStroke&&texturePath==null?roll:materialDensityActive?grainDensity:packedPencilTilt,r,
                rollStroke&&texturePath!=null?BitConverter.SingleToInt32Bits(roll):clock,selected));
        }
        if(warpDrag){warpEnd=p;QueueRedraw();return;}
        if(lassoDragging){lassoPoints.Add(new(p.X,p.Y,r,force));QueueRedraw();return;}
        if(erasingVector){ContinueVectorErase(p,r,force);return;}
        if(paper.IsVector)
        {
            if(pending)paper.ExtendVector(new(last.X,last.Y,r,force){ResponseAlpha=responseAlpha,MarkerRoll=roll});
            if(p!=last || !pending)paper.ExtendVector(new(p.X,p.Y,r,force){SampleClock=clock,ResponseAlpha=responseAlpha,MarkerRoll=roll});
            pending=false;last=p;lastRadius=r;QueueRedraw();return;
        }
        if(mappedAlpha)paper.ResponseOpacity(responseAlpha);
        bool firstSample=pending;
        if(pending)
        {
            pending=false;
            lastRadius=r;
            if(tip!=Tip.Eraser)paper.Paths[^1].Radii.Add(r); stamps?.Start(last.X,last.Y,r,force,roll);
        }
        if(texturePath!=null){
            if(firstSample)texturePath.Add(last.X,last.Y,lastRadius,force,materialDensityActive?grainDensity:null,roll);
            if(!firstSample||p!=last)texturePath.Add(p.X,p.Y,r,force,materialDensityActive?grainDensity:null,roll);
        }
        else if(airPath!=null){
            if(firstSample)airPath.Add(last.X,last.Y,lastRadius,force,false,packedPencilTilt);
            if(!firstSample || p!=last)airPath.Add(p.X,p.Y,r,force,clock==1,packedPencilTilt);
            if(p!=last)lastAirMotion=Time.GetTicksMsec();
            lastAirPressure=force;
        }
        else if(roundPen!=null){if(firstSample)roundPen.Add(last.X,last.Y,force,0,r);roundPen.Add(p.X,p.Y,force,clock,r);}
        else if(stamps!=null)stamps.Move(last.X,last.Y,lastRadius,p.X,p.Y,r,force,roll);
        else paper.Line(last.X,last.Y,lastRadius,p.X,p.Y,r,tip);
        last=p;lastRadius=r;
        if(tip!=Tip.Eraser){paper.Paths[^1].Add(new(p.X,p.Y));paper.Paths[^1].Radii.Add(r);}
        if(mappedAlpha)paper.ResponseOpacity(1);
        QueueRedraw();
    }
    public override void _Draw()
    {
        DrawSetTransform(Origin,0,Vector2.One*CanvasScale);
        DrawRect(new Rect2(0,0,paper.Width,paper.Height),Colors.White);
        var visible=WithBackdrop(DisplayLayers());
        if(visible.Exists(l=>l.StackFilter!=null)) { compositeView=null; DrawLayer(Paper.Flatten(visible)); }
        else if(visible.Exists(l=>l.Clipping||l.BlendMode!=LayerBlend.Normal))DrawLayer(CompositeView(visible));
        else {compositeView=null;foreach(var l in visible)DrawLayer(l);}
        DrawGuides();DrawSelection();DrawRedrawPreview();DrawBezierPreview();DrawMeshPreview();DrawWarpPreview();
        if(warpDrag)DrawArc(warpEnd,moveRadius,0,Mathf.Tau,64,Colors.DeepSkyBlue,1/CanvasScale);
        DrawLasso();DrawVectorErase();
        DrawSetTransform(Vector2.Zero);
        DrawPickFeedback();
        ObserveDraw();
        ShowHistory();scaleLabel.Text=CanvasScale.ToString("P1");
    }
    private bool CanPaint()=>!paper.HasEffect&&paper.StackFilter==null&&CanEditLayer();
    private bool CanEditLayer()=>paper.Caption==null&&!paper.Locked && VisibleLayers().Contains(paper) && !layers.Exists(l=>l.IsFolder && l.GroupId==paper.FolderId && l.Locked);
    private Paper? compositeView;
    private Paper CompositeView(List<Paper> visible)
    {
        // Composite rendering consumes layer dirty flags. Discard their GPU
        // textures so switching back uploads the current pixels.
        foreach(var layer in visible)cache.Remove(layer);
        if(compositeView==null){
            cache.Clear();compositeView=Paper.Flatten(visible);
            foreach(var layer in visible)layer.Dirty.Clear();
            return compositeView;
        }
        var dirty=new HashSet<(int,int)>();
        foreach(var layer in visible){dirty.UnionWith(layer.Dirty);layer.Dirty.Clear();}
        if(dirty.Count==0)return compositeView;
        visible=Paper.ResolveClips(visible,dirty);
        foreach(var key in dirty){
            compositeView.Pixels.Remove(key,out var buffer);compositeView.Dirty.Add(key);
            if(buffer!=null)Array.Clear(buffer);
            foreach(var layer in visible){
                if(layer.LayerOpacity<=0 || !layer.Pixels.TryGetValue(key,out var src))continue;
                if(!compositeView.Pixels.TryGetValue(key,out var dst))compositeView.Pixels[key]=dst=buffer??new uint[Paper.Tile*Paper.Tile];
                for(int i=0;i<src.Length;i++)dst[i]=Paper.Composite(dst[i],src[i],layer.LayerOpacity,layer.BlendMode);
            }
        }
        return compositeView;
    }
    private List<Paper> VisibleLayers()
    {
        var hidden=new HashSet<Guid>();
        foreach(var l in layers)if(l.IsFolder && !l.Visible)hidden.Add(l.GroupId);
        var result=new List<Paper>();
        foreach(var l in layers)if(!l.IsFolder && l.Visible && (!l.FolderId.HasValue || !hidden.Contains(l.FolderId.Value)))result.Add(l);
        return result;
    }
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ImageTexture,object> sharedTextures=new();
    private readonly uint[] displayPixels=new uint[Paper.Tile*Paper.Tile];
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Paper,Dictionary<(int,int),(uint l,uint r,uint t,uint b)>> displayEdges=new();
    private static (uint l,uint r,uint t,uint b) TileEdges(uint[] data)
    {
        const int n=Paper.Tile;
        uint l=2166136261,r=l,t=l,b=l;
        unchecked{
            for(int i=0;i<n;i++){
                l=(l^data[i*n])*16777619;r=(r^data[i*n+n-1])*16777619;
                t=(t^data[i])*16777619;b=(b^data[(n-1)*n+i])*16777619;
            }
        }
        return (l,r,t,b);
    }
    // Godot filters straight-alpha textures. Transparent black texels otherwise
    // darken the RGB of neighboring colored texels during interpolation.
    private bool PrepareDisplayTile(Paper paper,(int x,int y) key,uint[] data)
    {
        const int n=Paper.Tile;
        Array.Copy(data,displayPixels,data.Length);
        bool opaque=true;
        for(int i=0;i<data.Length;i++)if((data[i]>>24)!=255){opaque=false;break;}
        if(opaque)return true;
        for(int y=0;y<n;y++)for(int x=0;x<n;x++){
            int i=y*n+x;
            if((data[i]>>24)!=0)continue;
            int r=0,g=0,b=0,weight=0;
            for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
                if(dx==0&&dy==0)continue;
                int nx=x+dx,ny=y+dy;
                uint pixel;
                if(nx>=0&&nx<n&&ny>=0&&ny<n)pixel=data[ny*n+nx];
                else{
                    int tx=nx<0?-1:nx>=n?1:0,ty=ny<0?-1:ny>=n?1:0;
                    if(!paper.Pixels.TryGetValue((key.x+tx,key.y+ty),out var adjacent))continue;
                    pixel=adjacent[((ny+n)%n)*n+(nx+n)%n];
                }
                int a=(int)(pixel>>24);
                if(a==0)continue;
                r+=(int)(pixel&255)*a;g+=(int)((pixel>>8)&255)*a;b+=(int)((pixel>>16)&255)*a;weight+=a;
            }
            displayPixels[i]=weight==0?0u:(uint)(r/weight)|((uint)(g/weight)<<8)|((uint)(b/weight)<<16);
        }
        return false;
    }
    private void DrawLayer(Paper paper)
    {
        if(!paper.Visible)return;
        var visible=VisibleTiles();
        var textures=UploadTiles(paper,visible);
        var tint=new Color(1,1,1,paper.LayerOpacity);
        foreach(var pair in textures)
            if(visible.HasPoint(new Vector2I(pair.Key.x,pair.Key.y)))
                DrawTexture(pair.Value,new Vector2(pair.Key.x,pair.Key.y)*Paper.Tile,tint);
    }
    private Dictionary<(int x,int y),ImageTexture> UploadTiles(Paper paper,Rect2I visible)
    {
        if(!cache.TryGetValue(paper,out var textures))cache[paper]=textures=new();
        var uploads=new HashSet<(int x,int y)>(paper.Dirty);
        // A changed tile can also change the transparent edge colors of its
        // already-uploaded neighbors.
        var edges=displayEdges.GetValue(paper,static _=>new());
        foreach(var key in paper.Dirty){
            bool had=edges.TryGetValue(key,out var old);
            bool has=paper.Pixels.TryGetValue(key,out var data);
            var now=has?TileEdges(data!):default;
            if(has)edges[key]=now;else edges.Remove(key);
            for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
                if(dx==0&&dy==0)continue;
                bool changed=!had||!has||dx<0&&old.l!=now.l||dx>0&&old.r!=now.r||
                    dy<0&&old.t!=now.t||dy>0&&old.b!=now.b;
                if(changed&&textures.ContainsKey((key.x+dx,key.y+dy)))uploads.Add((key.x+dx,key.y+dy));
            }
        }

        foreach(var key in paper.Pixels.Keys)if(!textures.ContainsKey(key) && visible.HasPoint(new Vector2I(key.x,key.y)))uploads.Add(key);
        var batch=uploads.Count>1?new Dictionary<uint[],ImageTexture>():null;
        foreach(var key in uploads)
        {
            if(!visible.HasPoint(new Vector2I(key.x,key.y)) || !paper.Pixels.TryGetValue(key,out var data)){textures.Remove(key);continue;}
            if(batch!=null && batch.TryGetValue(data,out var shared)){
                sharedTextures.GetValue(shared,static _=>new object());
                textures[key]=shared;continue;
            }
            bool opaque=PrepareDisplayTile(paper,key,data);
            Buffer.BlockCopy(displayPixels,0,rgba,0,rgba.Length);
            using var image=Image.CreateFromData(Paper.Tile,Paper.Tile,false,Image.Format.Rgba8,rgba);
            if(textures.TryGetValue(key,out var tex) && !sharedTextures.TryGetValue(tex,out _)) tex.Update(image);
            else textures[key]=ImageTexture.CreateFromImage(image);
            if(batch!=null&&opaque)batch[data]=textures[key];
        }
        paper.Dirty.Clear();
        return textures;
    }
    private Rect2I VisibleTiles()
    {
        float tile=CanvasScale*Paper.Tile;
        var lo=(-Origin-Vector2.One)/tile;
        var hi=(Size-Origin+Vector2.One)/tile;
        var min=new Vector2I(Mathf.FloorToInt(lo.X),Mathf.FloorToInt(lo.Y));
        var max=new Vector2I(Mathf.CeilToInt(hi.X),Mathf.CeilToInt(hi.Y));
        return new Rect2I(min,max-min);
    }
}










