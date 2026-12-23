using System;
using Godot;
using MasiMasiPainter.Core;
using Clock=System.Diagnostics.Stopwatch;
namespace MasiMasiPainter.App;

public partial class Main
{
    private void RecordState(string reason)
    {
        diagnostics?.Write("state",0,FormattableString.Invariant($"{reason} layer={selected} vector={paper.IsVector} tip={tip} bucket={bucket} width={width} opacity={alpha.Value} color={ink.Color.ToAbgr32():X8} angle={angle.Value} pressure={pressure.ButtonPressed} gap={gaps[gap.Selected]} all={all.ButtonPressed} zoom={zoom} offset_x={offset.X} offset_y={offset.Y} scale={CanvasScale} undo={journal.UndoCount}"));
    }
    private void RecordLayers()
    {
        if(diagnostics==null)return;
        for(int i=0;i<layers.Count;i++){
            var l=layers[i];
            diagnostics.Write("layer",0,FormattableString.Invariant($"index={i} layer_id={l.GroupId:N} count={layers.Count} active={i==selected} vector={l.IsVector} folder={l.IsFolder} visible={l.Visible} locked={l.Locked} opacity={l.LayerOpacity} blend={l.BlendMode}{(l.AlphaLock?" alpha_lock=1":"")}{(l.Clipping?" clip=1":"")}"));
        }
    }
    private void RecordPoint(int kind,int id,Vector2 pos,float force=0,Vector2 tilt=default,int flags=0,float radius=0)
    {
        if(diagnostics==null)return;
        var p=(pos-Origin)/CanvasScale;

        diagnostics.Point(new(kind,id,pos.X,pos.Y,p.X,p.Y,force,tilt.X,tilt.Y,radius,flags,selected));
    }
    private readonly System.Collections.Generic.Dictionary<MouseButton,long> mouseOps=new();
    private long MouseOp(InputEvent e)
    {
        if(e is InputEventMouseButton b){
            if(!b.Pressed)return mouseOps.Remove(b.ButtonIndex,out var id)?id:0;
            if(!View.HasPoint(b.Position) && !drawing && !moving && !selectDrag)return 0;
            long op=RecordAttempt(b.ButtonIndex.ToString(),b.Position);
            mouseOps[b.ButtonIndex]=op;
            return op;
        }
        if(e is InputEventMouseMotion){
            return mouseOps.TryGetValue(rightPicking?MouseButton.Right:moving?MouseButton.Middle:MouseButton.Left,out var id)?id:0;
        }
        if(e is InputEventKey {Pressed:true,Echo:false} k && GetViewport().GuiGetFocusOwner() is not LineEdit &&
            (k.Keycode is Key.Enter or Key.Escape or Key.Backspace || k.CtrlPressed && k.Keycode is Key.Z or Key.Y))
            return diagnostics?.Begin("shortcut",$"{k.Keycode} ctrl={k.CtrlPressed} shift={k.ShiftPressed}")??0;
        return 0;
    }
    private void TraceMouse(InputEvent e)
    {
        if(e is InputEventMouseButton b && (diagnostics?.Current>0||View.HasPoint(b.Position)||drawing||moving||selectDrag)){
            if(b.Pressed)RecordState("down");
            RecordPoint(b.Pressed?1:2,(int)b.ButtonIndex,b.Position,flags:(b.ShiftPressed?1:0)|(b.CtrlPressed?2:0)|(b.AltPressed?4:0)|(b.DoubleClick?8:0));
        }else if(e is InputEventMouseMotion m && (drawing||moving||selectDrag||m.ButtonMask!=0 && View.HasPoint(m.Position))){
            RecordPoint(3,(int)m.ButtonMask,m.Position,m.Pressure,m.Tilt,m.PenInverted?16:0);
        }
    }
    private void WatchSettings(Node parent,string path="")
    {
        foreach(var child in parent.GetChildren()){
            if(child==selector || child==layerVisible || child==layerLocked || child==layerAlpha || child==blend || child==slider)continue;
            string id=path+"/"+child.GetIndex();
            if(child==spin)id="width";

            else if(child==angle)id="marker_angle";
            else if(child==alpha)id="alpha";
            else if(child==gap)id="gap";

            else if(child==ink)id="color";

            string previous="";
            void Change(string value){
                string old=previous;previous=value;
                if(syncing || diagnostics==null)return;
                using var context=diagnostics.Use(diagnostics.Current!=0?diagnostics.Current:diagnostics.Begin("setting",id+" "+value));
                diagnostics.Write("setting_value",0,id+" from="+old+" to="+value+" changed="+(old!=value));
            }
            switch(child){
                case OptionButton o:
                    previous="option="+o.Selected;o.ItemSelected+=i=>Change("option="+i);break;
                case CheckBox box:
                    previous=box.Text+"="+box.ButtonPressed;box.Toggled+=v=>Change(box.Text+"="+v);break;
                case ColorPickerButton color:
                    previous="color="+color.Color.ToAbgr32().ToString("X8");
                    color.ColorChanged+=v=>Change("color="+v.ToAbgr32().ToString("X8"));break;
                case Godot.Range range when range is SpinBox or HSlider:
                    previous="value="+range.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    range.ValueChanged+=v=>Change("value="+v.ToString(System.Globalization.CultureInfo.InvariantCulture));break;
                case LineEdit:case Button:case Window:break;
                default:WatchSettings(child,id);break;
            }
        }
    }
    private void LayerSetting(string label,Action apply)
    {
        if(syncing)return;
        var log=diagnostics;
        long id=log?.Begin("setting",label+" layer_id="+paper.GroupId.ToString("N"),log.Current)??0;
        using var trace=log?.Use(id);
        var previous=Observe();
        try{apply();CompareState(previous);Result(previous==Observe()?"unchanged":"changed","layer_setting");}catch(Exception ex){log?.Error("layer_setting",ex);throw;}
    }
    private void RunCommand(Button button,string label,Action click)
    {
        var log=diagnostics;
        string key=label.Length>0?label:"swatch-"+button.GetIndex();
        long op=log?.Begin("command",key,log.Current,log.Current==0)??0;
        using var trace=log?.Use(op);
        long start=Clock.GetTimestamp();
        var previous=Observe();
        try{click();}catch(Exception ex){diagnostics?.Error("command",ex);Result("failed","command_exception");throw;}
        if(log!=diagnostics)return;
        CompareState(previous);
        log?.Write("command_end",Clock.GetElapsedTime(start).TotalMilliseconds,key);
        RecordState("command");
    }
}
