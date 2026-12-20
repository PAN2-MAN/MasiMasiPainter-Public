using Godot;
using System;
namespace MasiMasiPainter.App;

public partial class Main
{
    private void AddWheel(Control parent)
    {
        var center=Put(parent,new CenterContainer());
        var wheel=Put(center,new TextureRect{CustomMinimumSize=new(144,144),MouseFilter=MouseFilterEnum.Stop});
        float hue=0;
        int mode=0;
        void Refresh()
        {
            Color c=ink.Color;
            if(c.S>.001f)hue=c.H;
            using var img=Image.CreateEmpty(144,144,false,Image.Format.Rgba8);
            for(int y=0;y<144;y++)
            for(int x=0;x<144;x++)
            {
                Vector2 p=new(x-72,y-72);
                if(p.LengthSquared()>=3600 && p.LengthSquared()<5041)
                    img.SetPixel(x,y,Color.FromHsv(Mathf.PosMod(p.Angle()/Mathf.Tau,1f),1,1));
                else if(Math.Abs(p.X)<=41 && Math.Abs(p.Y)<=41)
                    img.SetPixel(x,y,Color.FromHsv(hue,(p.X+41)/82,(41-p.Y)/82));
            }
            if(wheel.Texture is ImageTexture t)t.Update(img);
            else wheel.Texture=ImageTexture.CreateFromImage(img);
            wheel.QueueRedraw();
        }
        wheel.Draw+=()=>{
            foreach(var point in new[]{new Vector2(72,72)+Vector2.FromAngle(hue*Mathf.Tau)*65,new Vector2(31+ink.Color.S*82,113-ink.Color.V*82)})
            {
                wheel.DrawArc(point,4,0,Mathf.Tau,24,Colors.Black,3,true);
                wheel.DrawArc(point,4,0,Mathf.Tau,24,Colors.White,1,true);
            }
        };
        wheel.GuiInput+=e=>{
            if(e is not InputEventMouse mouse)return;
            var p=mouse.Position-new Vector2(72,72);
            if(e is InputEventMouseButton b && b.ButtonIndex==MouseButton.Left)
                mode=!b.Pressed?0:p.Length() is >=59 and <=72?1:Math.Max(Math.Abs(p.X),Math.Abs(p.Y))<=41?2:0;
            if(mode==0 || !mouse.ButtonMask.HasFlag(MouseButtonMask.Left))return;
            if(mode==1)
            {
                hue=Mathf.PosMod(p.Angle()/Mathf.Tau,1f);
                ink.Color=Color.FromHsv(hue,ink.Color.S,ink.Color.V);
                Refresh();
            }
            else ink.Color=Color.FromHsv(hue,Math.Clamp((p.X+41)/82,0,1),Math.Clamp((41-p.Y)/82,0,1));
            diagnostics?.Write("setting",0,"wheel color="+ink.Color.ToAbgr32().ToString("X8"));
            wheel.QueueRedraw();
        };
        ink.ColorChanged+=_=>Refresh();
        refreshWheel=Refresh;
        Refresh();
    }
    private Action? refreshWheel;
}

