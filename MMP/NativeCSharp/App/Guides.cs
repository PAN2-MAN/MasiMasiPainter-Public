using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private SymmetryMode symmetryMode;
    private bool showGuides=true;
    private int guideMode;
    private void AddGuides(Node parent){
        Put(parent,new Label{Text="対称描画"});
        var symmetry=Put(parent,new OptionButton());
        foreach(string s in new[]{"なし","左右","上下","四方向","放射4方向"})symmetry.AddItem(s);
        symmetry.ItemSelected+=i=>{symmetryMode=(SymmetryMode)i;QueueRedraw();};
        var guide=Put(parent,new OptionButton());
        foreach(string s in new[]{"自由線","水平・垂直","45度刻み","中心への集中線","楕円定規"})guide.AddItem(s);
        guide.ItemSelected+=i=>{guideMode=(int)i;diagnostics?.Write("guide_mode_v1",0,"mode="+guideMode);QueueRedraw();};
        var visible=Put(parent,new CheckBox{Text="ガイドを表示",ButtonPressed=true});
        visible.Toggled+=v=>{showGuides=v;QueueRedraw();};
    }
    private Vector2 SnapGuide(Vector2 p){
        if(guideMode==0 || !drawing || warpMode || selecting || tip==Tip.Eraser)return p;
        var center=new Vector2(paper.Width,paper.Height)*.5f;
        if(guideMode==3){
            var q=DrawingGuide.Radial(new(p.X,p.Y),new(guideStart.X,guideStart.Y),new(center.X,center.Y));
            return new(q.X,q.Y);
        }
        if(guideMode==4){
            var q=DrawingGuide.Ellipse(new(p.X,p.Y),new(center.X,center.Y),2000,1200);
            return new(q.X,q.Y);
        }
        var start=guideStart;
        var delta=p-start;
        float step=guideMode==1?Mathf.Pi/2:Mathf.Pi/4;
        float a=Mathf.Round(delta.Angle()/step)*step;
        var dir=Vector2.FromAngle(a);
        return start+dir*delta.Dot(dir);
    }
    private Vector2 guideStart;
    private void DrawGuides(){
        if(!showGuides)return;
        var c=new Color(.2f,.65f,.95f,.55f);
        float cx=paper.Width*.5f,cy=paper.Height*.5f;
        if(symmetryMode==SymmetryMode.RadialFour){
            DrawLine(new(cx,0),new(cx,paper.Height),c,1/CanvasScale);
            DrawLine(new(0,cy),new(paper.Width,cy),c,1/CanvasScale);
        }
        if(guideMode==3){
            for(int i=0;i<24;i++)DrawLine(new(cx,cy),new Vector2(cx,cy)+Vector2.FromAngle(i*Mathf.Tau/24)*Mathf.Max(cx,cy),c,1/CanvasScale);
        }
        if(guideMode==4){
            for(int i=0;i<128;i++){
                var a=Vector2.FromAngle(i*Mathf.Tau/128);
                var b=Vector2.FromAngle((i+1)*Mathf.Tau/128);
                DrawLine(new(cx+a.X*cx*.8f,cy+a.Y*cy*.48f),new(cx+b.X*cx*.8f,cy+b.Y*cy*.48f),c,1/CanvasScale);
            }
        }
        if(symmetryMode is SymmetryMode.Vertical or SymmetryMode.Four)
            DrawLine(new(cx,0),new(cx,paper.Height),c,1/CanvasScale);
        if(symmetryMode is SymmetryMode.Horizontal or SymmetryMode.Four)
            DrawLine(new(0,cy),new(paper.Width,cy),c,1/CanvasScale);
    }
}
