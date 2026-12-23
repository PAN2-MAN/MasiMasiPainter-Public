using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private int pickerId=-1;
    private long pickerOperation;
    private Color pickerOriginal;
    private int pickerMoves;
    private void PollFingerPicker(ulong now){
        if(suspended||contacts.Count!=1||active>=0||toolContact||smoothDrag||selectDrag||invalid||gesture||
            drawing||moving||now<down||now-down<Hold)return;
        int id=-1;Vector2 position=first;
        foreach(var pair in contacts){id=pair.Key;position=pair.Value;}
        touchOps.TryGetValue(id,out pickerOperation);
        using var trace=diagnostics?.Use(pickerOperation);
        invalid=true;
        CancelTap("finger_hold");
        string reason=members!=1?"multiple":penId>=0?"pen":palm.ButtonPressed&&down<guardUntil?"palm":
            first.DistanceTo(position)>Move?"movement":TouchTool&&!pickingColor||selecting||smoothMode?"tool":
            !bucket&&fingerHold.Selected!=0?"disabled":"pick";
        diagnostics?.Write("finger_hold",now-down,reason);
        if(reason!="pick"){Result("ignored","finger_hold_"+reason);return;}
        pickerId=id;pickerOriginal=ink.Color;pickerMoves=0;
        status.Text="長押し：色を取得";
        PreviewFingerColor(position);
    }
    private void PreviewFingerColor(Vector2 position){
        var p=(position-Origin)/CanvasScale;
        if(!View.HasPoint(position)||p.X<0||p.Y<0||p.X>=paper.Width||p.Y>=paper.Height)return;
        pickFeedbackPosition=position;pickFeedbackVisible=true;pickFeedbackSecondary=false;QueueRedraw();
        uint c=Paper.SampleStack(WithBackdrop(layers),(int)p.X,(int)p.Y);
        pickerMoves++;
        if((c>>24)==0)return;
        var color=new Color((c&255)/255f,((c>>8)&255)/255f,((c>>16)&255)/255f,1);
        if(ink.Color!=color){ink.Color=color;refreshWheel?.Invoke();}
    }
    private void EndFingerPicker(Vector2 position,string? cancel=null){
        if(pickerId<0)return;
        using var trace=diagnostics?.Use(pickerOperation);
        pickerId=-1;
        pickFeedbackVisible=false;QueueRedraw();
        ink.Color=pickerOriginal;refreshWheel?.Invoke();
        diagnostics?.Write("finger_pick_end",0,$"samples={pickerMoves} outcome={cancel??"release"}");
        if(cancel!=null){Result("cancelled","finger_"+cancel);return;}
        if(!View.HasPoint(position)){Result("rejected","outside_view");return;}
        var p=(position-Origin)/CanvasScale;
        PickColor(Mathf.FloorToInt(p.X),Mathf.FloorToInt(p.Y),false);
    }
}
