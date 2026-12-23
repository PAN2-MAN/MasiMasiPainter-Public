using System;
using System.IO;
using System.Collections.Generic;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private VBoxContainer brushSlots=null!;
    private readonly Dictionary<int,Button> brushButtons=new();
    private bool sortingBrushes;
    private Action? scheduleBrushSave;
    private SpinBox[] DetailNumbers()=>new[]{roundMinimum,roundOoze,roundLines,roundSpacing,squareSpacing,angle,
        airMinimum,edgeWidth,pickupInk,refillInk,fringeInk,pressureInk,saiBlend,saiWater,saiStretch,saiHardness,saiBlur,
        pencilDensity,weakDensity,strongDensity,rainbowPeriod,rainbowEdge,softWidth,stepCount};
    private CheckBox[] DetailChecks()=>new[]{roundAlpha,squareAlpha,markerPressure,waterAlpha,saiAlpha,densityPressure,stepAlpha};
    private ColorPickerButton[] DetailColors()=>new[]{edgeInk,decorSub[Tip.Rainbow],decorSub[Tip.Bubble],decorSub[Tip.SoftOutline]};
    private SpinBox[] MediaNumbers()=>new[]{airFlow,airSoftness,grainSize,grainAmount,bleed,nibAngle};
    private static readonly Tip[] MediaKinds={Tip.Airbrush,Tip.GrainAir,Tip.CopicBrush,Tip.CopicMarker};
    private void WatchBrushDetails(Action schedule){
        scheduleBrushSave=schedule;
        bubbleFillRatio.ValueChanged+=_=>schedule();
        foreach(var field in DetailNumbers())field.ValueChanged+=_=>schedule();
        foreach(var field in MediaNumbers())field.ValueChanged+=_=>schedule();
        foreach(var field in DetailChecks())field.Toggled+=_=>schedule();
        airAlpha.Toggled+=_=>schedule();
        foreach(var field in DetailColors())field.ColorChanged+=_=>schedule();
    }
    private void WriteDetails(BinaryWriter w){
        foreach(var field in DetailNumbers())w.Write(field.Value);
        foreach(var field in DetailChecks())w.Write(field.ButtonPressed);
        foreach(var field in DetailColors())w.Write(field.Color.ToAbgr32());
        media[currentMedia]=CurrentMedium(currentMedia);
        foreach(var kind in MediaKinds){
            bool has=media.TryGetValue(kind,out var v);w.Write(has);
            if(!has)continue;
            foreach(float f in new[]{v.Flow,v.Softness,v.GrainSize,v.Grain,v.Bleed,v.Angle})w.Write((double)f);
            w.Write(v.PressureAlpha);
        }
        foreach(Node node in brushSlots.GetChildren())w.Write(brushKeys[((Button)node).Text]);
    }
    private Action ReadDetails(BinaryReader r,double? legacySoftSize=null){
        bool Flag()=>r.ReadByte() switch{0=>false,1=>true,_=>throw new InvalidDataException()};
        double Number(SpinBox field){
            double n=r.ReadDouble();
            bool legacyWidth=legacySoftSize.HasValue&&field==softWidth;
            if(!double.IsFinite(n)||n<(legacyWidth?1:field.MinValue)-1e-5||n>(legacyWidth?500:field.MaxValue)+1e-5)throw new InvalidDataException();
            return n;
        }
        var numbers=DetailNumbers();var checks=DetailChecks();var colors=DetailColors();
        var a=Array.ConvertAll(numbers,Number);var b=Array.ConvertAll(checks,_=>Flag());
        if(legacySoftSize is double size){
            int i=Array.IndexOf(numbers,softWidth);
            a[i]=Math.Clamp(a[i]*100/Math.Max(1,size),softWidth.MinValue,softWidth.MaxValue);
        }
        var c=Array.ConvertAll(colors,_=>r.ReadUInt32());
        var restored=new Dictionary<Tip,AirbrushSettings>();
        foreach(var kind in MediaKinds){
            if(!Flag())continue;
            var v=Array.ConvertAll(MediaNumbers(),field=>(float)Number(field));
            restored.Add(kind,new(v[0],v[1],Flag(),kind,v[2],v[3],v[4],v[5]));
        }
        var order=new List<int>();
        for(int i=0;i<brushButtons.Count;i++){
            int id=r.ReadInt32();
            if(!brushButtons.ContainsKey(id)||order.Contains(id))throw new InvalidDataException();
            order.Add(id);
        }
        return ()=>{
            for(int i=0;i<a.Length;i++)numbers[i].Value=a[i];
            for(int i=0;i<b.Length;i++)checks[i].SetPressedNoSignal(b[i]);
            for(int i=0;i<c.Length;i++)colors[i].Color=new Color((c[i]&255)/255f,((c[i]>>8)&255)/255f,((c[i]>>16)&255)/255f);
            media.Clear();foreach(var pair in restored)media.Add(pair.Key,pair.Value);
            ShowMedia(currentMedia);
            for(int i=0;i<order.Count;i++)brushSlots.MoveChild(brushButtons[order[i]],i);
        };
    }
    private void ArrangeBrushes(Button toggle){
        CancelBrushDrag();sortingBrushes=!sortingBrushes;
        toggle.Text=sortingBrushes?"並べ替え完了":"並べ替え";
        foreach(var pair in brushButtons){
            var button=pair.Value;
            button.MouseFilter=sortingBrushes?MouseFilterEnum.Ignore:MouseFilterEnum.Stop;
        }
        diagnostics?.Write("brush_sort",0,sortingBrushes?"start":"end");
    }
    private int brushPointer=-2;
    private Button? draggedBrush;
    private int draggedSet=-1;
    private long brushDragId;
    private Vector2 brushPosition;
    private Button? brushTarget;
    private void ResetBrushDrag(){
        if(brushTarget!=null)brushTarget.SelfModulate=Colors.White;
        draggedBrush=null;draggedSet=-1;brushPointer=-2;brushTarget=null;brushDragId=0;
    }
    private void CancelBrushDrag(){
        if(draggedBrush==null)return;
        using var trace=diagnostics?.Use(brushDragId);
        Result("cancelled","brush_drag");
        ResetBrushDrag();
    }
    private Button? BrushAt(Vector2 point){
        foreach(var b in brushButtons.Values)
            if(b.Visible&&b.GetGlobalRect().HasPoint(point))return b;
        return null;
    }
    private void ScrollBrushList(double delta){
        if(draggedBrush==null)return;
        if(homeVisible||!brushSlots.IsVisibleInTree()||!draggedBrush.Visible){CancelBrushDrag();return;}
        var list=brushSlots.GetParent<ScrollContainer>();
        var rail=setRail.GetParent<ScrollContainer>();
        var railBounds=rail.GetGlobalRect();
        if(rail.Visible&&railBounds.HasPoint(brushPosition)){
            int step=Math.Clamp((int)Math.Round(delta*230),1,18);
            if(brushPosition.Y<railBounds.Position.Y+19)rail.ScrollVertical-=step;
            if(brushPosition.Y>railBounds.End.Y-19)rail.ScrollVertical+=step;
        }
        var bounds=list.GetGlobalRect();
        int direction=!bounds.HasPoint(brushPosition)?0:brushPosition.Y<bounds.Position.Y+20?-1:brushPosition.Y>bounds.End.Y-20?1:0;
        if(direction!=0)list.ScrollVertical+=direction*Math.Clamp((int)Math.Round(delta*230),1,18);
        var hover=draggedSet<0&&bounds.HasPoint(brushPosition)?BrushAt(brushPosition):null;
        if(rail.Visible&&railBounds.HasPoint(brushPosition))
            for(int i=0;i<brushSets.Count;i++)if(((Button)setRail.GetChild(i)).GetGlobalRect().HasPoint(brushPosition))hover=(Button)setRail.GetChild(i);
        if(hover==brushTarget)return;
        if(brushTarget!=null)brushTarget.SelfModulate=Colors.White;
        brushTarget=hover;
        if(hover!=null)hover.SelfModulate=new Color(.59f,.82f,1);
    }
    private bool SortPointer(InputEvent e){
        if(!brushSlots.IsVisibleInTree())return false;
        if(e is InputEventMouse&&e.Device==-1)return false;
        if(e is InputEventMouseMotion motion&&brushPointer==-1){brushPosition=motion.Position;return true;}
        if(e is InputEventScreenDrag drag&&brushPointer==drag.Index){brushPosition=drag.Position;return true;}
        Vector2 p;bool down,cancel;int id;
        if(e is InputEventMouseButton m&&m.ButtonIndex==MouseButton.Left){p=m.Position;id=-1;down=m.Pressed;cancel=m.Canceled;}
        else if(e is InputEventScreenTouch t){p=t.Position;id=t.Index;down=t.Pressed;cancel=t.Canceled;}
        else return false;
        if(down&&draggedBrush!=null||!down&&id!=brushPointer)return false;
        if(down&&setRail.IsVisibleInTree()&&setRail.GetParent<Control>().GetGlobalRect().HasPoint(p)){
            for(int i=0;i<brushSets.Count;i++){
                var slot=(Button)setRail.GetChild(i);
                if(!slot.GetGlobalRect().HasPoint(p))continue;
                draggedSet=i;draggedBrush=slot;brushPointer=id;brushPosition=p;
                brushDragId=diagnostics?.Begin("brush_set_drag","index="+i)??0;
                return true;
            }
        }
        if(!down&&draggedSet>=0){
            using var scope=diagnostics?.Use(brushDragId);
            int fromSet=draggedSet;ResetBrushDrag();
            if(!cancel&&setRail.GetParent<Control>().GetGlobalRect().HasPoint(p))
                for(int i=0;i<brushSets.Count;i++)if(((Button)setRail.GetChild(i)).GetGlobalRect().HasPoint(p)){
                    ChangeSet(fromSet==i?"select":"reorder",fromSet,key:i);return true;
                }
            Result("cancelled","brush_set_drag");return true;
        }
        if(!down&&!cancel&&draggedBrush!=null&&setRail.IsVisibleInTree()&&setRail.GetParent<Control>().GetGlobalRect().HasPoint(p)){
            for(int i=0;i<brushSets.Count;i++)if(((Button)setRail.GetChild(i)).GetGlobalRect().HasPoint(p)){
                using var scope=diagnostics?.Use(brushDragId);
                int key=brushKeys[draggedBrush.Text];ResetBrushDrag();
                ChangeSet("register",i,key:key);return true;
            }
        }
        if(!brushSlots.GetParent<Control>().GetGlobalRect().HasPoint(p)){
            if(down)return false;
            cancel=true;
        }
        var target=BrushAt(p);
        if(down){
            draggedBrush=target;brushPointer=target==null?-2:id;
            if(target!=null){
                brushPosition=p;
                brushDragId=diagnostics?.Begin("brush_drag","id="+brushKeys[target.Text])??0;
            }
        }else{
            using var trace=diagnostics?.Use(brushDragId);
            var source=draggedBrush;ResetBrushDrag();
            if(source==null)return false;
            if(cancel||target==null){Result("cancelled","brush_drag");return true;}
            if(source==target){Result("unchanged","brush_order");return true;}
            int from=source.GetIndex(),to=target.GetIndex();
            brushSlots.MoveChild(source,to);scheduleBrushSave?.Invoke();
            diagnostics?.Write("brush_order",0,$"id={brushKeys[source.Text]} from={from} to={to}");
            Result("changed","brush_order");
        }
        return !down||target!=null;
    }
}
