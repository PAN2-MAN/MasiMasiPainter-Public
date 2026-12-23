using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private bool pickingColor;
    private bool rightPicking;
    private Vector2I? rightPickPoint;
    private Vector2 pickFeedbackPosition;
    private bool pickFeedbackVisible;
    private bool pickFeedbackSecondary;
    private void DrawPickFeedback()
    {
        if(!pickFeedbackVisible)return;
        var p=(pickFeedbackPosition+new Vector2(26,-32)).Clamp(new Vector2(16,16),Size-new Vector2(16,16));
        DrawCircle(p,15,Colors.White);DrawCircle(p,13,Colors.DimGray);DrawCircle(p,11,pickFeedbackSecondary?secondary.Color:ink.Color);
    }
    private void RightPick(Vector2 position,bool secondaryColor)
    {
        if(!View.HasPoint(position))return;
        var p=(position-Origin)/CanvasScale;
        var point=new Vector2I(Mathf.FloorToInt(p.X),Mathf.FloorToInt(p.Y));
        if(point.X<0||point.Y<0||point.X>=paper.Width||point.Y>=paper.Height)return;
        pickFeedbackPosition=position;pickFeedbackVisible=true;pickFeedbackSecondary=secondaryColor;QueueRedraw();
        if(rightPickPoint==point)return;
        rightPickPoint=point;
        PickColor(point.X,point.Y,secondaryColor);
    }
    private bool RightPickPointer(InputEvent e)
    {
        if(e is InputEventMouseButton {ButtonIndex:MouseButton.Right} b){
            if(b.Pressed){
                if(!View.HasPoint(b.Position)||drawing||moving)return false;
                rightPicking=true;rightPickPoint=null;
                RightPick(b.Position,b.ShiftPressed);
            }else if(rightPicking){
                RightPick(b.Position,b.ShiftPressed);
                rightPicking=false;rightPickPoint=null;pickFeedbackVisible=false;QueueRedraw();
            }else return false;
            GetViewport().SetInputAsHandled();return true;
        }
        if(rightPicking&&e is InputEventMouseMotion m){
            RightPick(m.Position,m.ShiftPressed);
            GetViewport().SetInputAsHandled();return true;
        }
        return false;
    }
    private void PickColor(int x,int y,bool secondaryColor)
    {
        if(x<0 || y<0 || x>=paper.Width || y>=paper.Height){Result("rejected","outside_canvas");return;}
        uint color=Paper.SampleStack(WithBackdrop(layers),x,y);
        diagnostics?.Write("color_pick_v1",0,$"x={x} y={y} color={color:X8} secondary={secondaryColor}");
        if((color>>24)==0){Result("unchanged","transparent_sample");return;}
        var picked=new Color((color&255)/255f,((color>>8)&255)/255f,((color>>16)&255)/255f,1);
        bool same=(secondaryColor?secondary.Color:ink.Color)==picked;
        if(secondaryColor)secondary.Color=picked;
        else {ink.Color=picked;refreshWheel?.Invoke();}

        Result(same?"unchanged":"changed","color_sample");
    }
}
