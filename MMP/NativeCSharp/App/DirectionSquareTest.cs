using System;
using System.Linq;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestDirectionSquare(){
        const uint ink=0xff000000;
        foreach(var line in new[]{(20f,20f,120f,85f,8f,8f),(120f,20f,25f,95f,4f,12f),
            (30f,80f,130f,80f,12f,4f),(80f,15f,80f,100f,8f,8f)}){
            var (x,y,ex,ey,r,er)=line;
            var p=new Paper(false,160,125);p.Begin(ink,255);
            p.Line(x,y,r,ex,ey,er,Tip.DirectionSquare);p.End();
            float dx=ex-x,dy=ey-y,len=MathF.Sqrt(dx*dx+dy*dy),ux=dx/len,uy=dy/len;
            for(int py=0;py<125;py++)for(int px=0;px<160;px++){
                float ax=px+.5f-x,ay=py+.5f-y;
                float t=Math.Clamp((ax*dx+ay*dy)/(len*len),0,1);
                float ox=ax-dx*t,oy=ay-dy*t;
                float d=Math.Max(Math.Abs(ox*ux+oy*uy),Math.Abs(-ox*uy+oy*ux));
                float radius=r+(er-r)*t;
                if(Math.Abs(d-radius)<.001f)continue;
                if((p.At(px,py)!=0)!=(d<radius))
                    throw new Exception($"direction square {line} at {px},{py} distance={d} radius={radius}");
            }
        }
        Console.WriteLine("Direction square PASS");
    }

    private void TestDirectionSquareInput(){
        SetAnchorsPreset(LayoutPreset.TopLeft);Position=Vector2.Zero;Size=new(1152,648);LayoutStudio();
        home?.Hide();tip=Tip.DirectionSquare;spin.Value=40;pressure.ButtonPressed=false;
        var center=View.GetCenter();
        var screen=new[]{center+new Vector2(-70,-30),center+new Vector2(0,-30),
            center+new Vector2(55,30),center+new Vector2(-35,45)};
        var points=Array.ConvertAll(screen,s=>(s-Origin)/CanvasScale);
        _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=screen[0],Pressed=true});
        for(int i=1;i<screen.Length;i++){
            _Input(new InputEventMouseMotion{Position=screen[i],Pressure=1,ButtonMask=MouseButtonMask.Left});
            var mid=(points[0]+points[i])*.5f;
            if(paper.At((int)mid.X,(int)mid.Y)==0)
                throw new Exception("straight pen preview missing");
        }
        _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=screen[^1],Pressed=false});
        float radius=Radius(1);
        int checkedPixels=0;
        int x0=Math.Max(0,(int)points.Min(p=>p.X)-100),x1=Math.Min(paper.Width,(int)points.Max(p=>p.X)+101);
        int y0=Math.Max(0,(int)points.Min(p=>p.Y)-100),y1=Math.Min(paper.Height,(int)points.Max(p=>p.Y)+101);
        for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++){
            float distance=float.PositiveInfinity;
            // A bent input path must produce only the start-to-end segment.
            var a=points[0];var d=points[^1]-a;var u=d.Normalized();
            var v=new Vector2(x+.5f,y+.5f)-a-d*Math.Clamp((new Vector2(x+.5f,y+.5f)-a).Dot(d)/d.LengthSquared(),0,1);
            var normal=new Vector2(-u.Y,u.X);
            distance=Math.Max(Math.Abs(v.Dot(u)),Math.Abs(v.Dot(normal)));
            if(Math.Abs(distance-radius)<.05f)continue;
            if((paper.At(x,y)!=0)!=(distance<radius))
                throw new Exception($"direction square input at {x},{y}: distance={distance}, radius={radius}");
            checkedPixels++;
        }
        if(checkedPixels==0)throw new Exception("direction square input empty");
        GD.Print("Direction square input PASS");
    }
}
