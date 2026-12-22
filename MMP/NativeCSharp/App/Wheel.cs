using Godot;
using System;
namespace MasiMasiPainter.App;

public partial class Main
{
    private void AddWheel(Control parent)
    {
        const int diameter=200;
        var aspect=Put(parent,new AspectRatioContainer{Ratio=1,StretchMode=AspectRatioContainer.StretchModeEnum.Fit,CustomMinimumSize=new(0,Math.Min(200,Size.X<=1000?164:204))});
        var wheel=Put(aspect,new TextureRect{ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.Scale,MouseFilter=MouseFilterEnum.Stop});
        aspect.Resized+=()=>aspect.CustomMinimumSize=new(0,aspect.Size.X);
        float hue=0;
        int mode=0;
        float renderedHue=-1;
        int renderedMode=-1;
        var honey=new System.Collections.Generic.List<(float x,float y,float r,float h,float s,float v,bool ring)>();
        void HoneyLayout(){
            if(honey.Count!=0)return;
            for(int i=0;i<24;i++){
                float t=i/4f;int side=(int)t;float f=t-side;
                var a=Vector2.FromAngle(side*Mathf.Pi/3);var b=Vector2.FromAngle((side+1)*Mathf.Pi/3);
                var p=(a*(1-f)+b*f)*(48*MathF.Sqrt(3));
                honey.Add((100+p.X,100+p.Y,9,(i+.5f)/24,0,1,true));
            }
            int radius=5;float r=Math.Min(134/(MathF.Sqrt(3)*(2*radius+1)),Math.Min(134f/(3*radius+2),58/(1.5f*radius+.94f)))*.94f;
            for(int y=-radius;y<=radius;y++){
                int first=Math.Max(-radius,-y-radius),end=Math.Min(radius,-y+radius);
                for(int x=first;x<=end;x++)honey.Add((100+MathF.Sqrt(3)*r*(x+y/2f),100+1.5f*r*y,r,0,(float)(x-first)/(end-first),1-(float)(y+radius)/(radius*2),false));
            }
        }
        void Refresh()
        {
            Color c=WheelColor;
            if(c.S>.001f)hue=c.H;
            if(wheel.Texture!=null&&renderedHue==hue&&renderedMode==pickerMode){
                wheel.QueueRedraw();return;
            }
            renderedHue=hue;renderedMode=pickerMode;
            using var img=Image.CreateEmpty(diameter,diameter,false,Image.Format.Rgba8);
            if(pickerMode==2){
                HoneyLayout();
                foreach(var q in honey){
                    var color=q.ring?Color.FromHsv(q.h,1,1):Color.FromHsv(hue,q.s,q.v);
                    for(int y=Math.Max(0,(int)(q.y-q.r));y<Math.Min(diameter,q.y+q.r+1);y++)
                    for(int x=Math.Max(0,(int)(q.x-q.r));x<Math.Min(diameter,q.x+q.r+1);x++){
                        float dx=Math.Abs(x-q.x),dy=Math.Abs(y-q.y);
                        if(dx<=MathF.Sqrt(3)*q.r/2&&dy<=q.r-dx/MathF.Sqrt(3))img.SetPixel(x,y,color);
                    }
                }
            }else
            for(int y=0;y<diameter;y++)
            for(int x=0;x<diameter;x++)
            {
                Vector2 p=new(x-100,y-100);
                float distance=p.Length();
                if(distance>=76 && distance<=98){
                    float h=Mathf.PosMod(p.Angle()/Mathf.Tau,1f);
                    if(pickerMode==1)h=(MathF.Floor(h*24)+.5f)/24;
                    int covered=0;
                    for(int sy=0;sy<4;sy++)for(int sx=0;sx<4;sx++){
                        float dx=p.X+(sx+.5f)/4-.5f,dy=p.Y+(sy+.5f)/4-.5f;
                        float d2=dx*dx+dy*dy;
                        if(d2>=78*78 && d2<=96*96)covered++;
                    }
                    // Keep the hue in transparent edge pixels for texture filtering.
                    var ring=Color.FromHsv(h,1,1);ring.A=covered/16f;
                    img.SetPixel(x,y,ring);
                }
                else if(Math.Abs(p.X)<=52 && Math.Abs(p.Y)<=52)
                    img.SetPixel(x,y,Color.FromHsv(hue,pickerMode==1?Math.Min(9,MathF.Floor((p.X+52)/104*10))/9:(p.X+52)/104,
                        pickerMode==1?1-Math.Min(9,MathF.Floor((p.Y+52)/104*10))/9:(52-p.Y)/104));
            }
            if(wheel.Texture is ImageTexture t)t.Update(img);
            else wheel.Texture=ImageTexture.CreateFromImage(img);
            wheel.QueueRedraw();
        }
        wheel.Draw+=()=>{
            wheel.DrawSetTransform(Vector2.Zero,0,wheel.Size/diameter);
            foreach(var point in new[]{new Vector2(100,100)+Vector2.FromAngle(hue*Mathf.Tau)*87,new Vector2(48+WheelColor.S*104,152-WheelColor.V*104)})
            {
                wheel.DrawArc(point,5,0,Mathf.Tau,32,Colors.White,3,true);
                wheel.DrawArc(point,5,0,Mathf.Tau,32,new Color("28334a"),1,true);
            }
            wheel.DrawSetTransform(Vector2.Zero,0,Vector2.One);
        };
        wheel.GuiInput+=e=>{
            if(e is not InputEventMouse mouse)return;
            if(wheel.Size.X<=0||wheel.Size.Y<=0)return;
            var p=mouse.Position/wheel.Size*diameter-new Vector2(100,100);
            if(e is InputEventMouseButton b && b.ButtonIndex==MouseButton.Left)
                mode=!b.Pressed?0:p.Length() is >=78 and <=96?1:Math.Max(Math.Abs(p.X),Math.Abs(p.Y))<=52?2:0;
            if(mode==0 || !mouse.ButtonMask.HasFlag(MouseButtonMask.Left))return;
            if(mode==1)
            {
                hue=Mathf.PosMod(p.Angle()/Mathf.Tau,1f);
                if(pickerMode==1)hue=(MathF.Floor(hue*24)+.5f)/24;
                if(pickerMode==2){HoneyLayout();float best=float.MaxValue;foreach(var q in honey)if(q.ring){float d=new Vector2(q.x-100-p.X,q.y-100-p.Y).LengthSquared();if(d<best){best=d;hue=q.h;}}}
                SetWheelColor(Color.FromHsv(hue,WheelColor.S,WheelColor.V));
                Refresh();
            }
            else {
                float s=Math.Clamp((p.X+52)/104,0,1),v=Math.Clamp((52-p.Y)/104,0,1);
                if(pickerMode==1){s=Math.Min(9,MathF.Floor(s*10))/9;v=1-Math.Min(9,MathF.Floor((1-v)*10))/9;}
                if(pickerMode==2){HoneyLayout();float best=float.MaxValue;foreach(var q in honey)if(!q.ring){float d=new Vector2(q.x-100-p.X,q.y-100-p.Y).LengthSquared();if(d<best){best=d;s=q.s;v=q.v;}}}
                SetWheelColor(Color.FromHsv(hue,s,v));
            }
            diagnostics?.Write("setting",0,"wheel color="+WheelColor.ToAbgr32().ToString("X8"));
            wheel.QueueRedraw();
        };
        ink.ColorChanged+=_=>Refresh();
        refreshWheel=Refresh;
        Refresh();
    }
    private Action? refreshWheel;
}

