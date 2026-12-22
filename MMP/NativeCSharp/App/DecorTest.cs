using Godot;
using System;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestDecor(){
        const uint red=0xff0000ff,blue=0xffff0000;
        var settings=new DecorSettings(blue,4,120,false,4,true,false,65,true,2,65);
        Paper StrokeOf(Tip kind){
            var p=new Paper(false,256,180);
            p.Begin(red,255);
            var path=new AirbrushPath(p,20,new(100,0,false,kind,Decor:settings));
            path.Add(20,40,10,.02f);path.Add(210,40,10,1);
            if(kind==Tip.Bubble){path.Add(210,130,10,1);path.Add(20,130,10,1);}
            path.Finish();p.End();
            if(p.Journal.UndoCount!=1)throw new Exception("history "+kind);
            return p;
        }
        var bubble=StrokeOf(Tip.Bubble);
        if(bubble.At(20,80)!=red||bubble.At(128,80)!=blue||bubble.At(240,80)!=0)throw new Exception("bubble");
        bubble.Travel(false);if(bubble.At(20,80)!=0||bubble.At(128,80)!=0)throw new Exception("bubble undo");
        foreach(int ratio in new[]{0,40,100}){
            var sampleBubble=new Paper(false,256,180);sampleBubble.Begin(red,255);
            var path=new AirbrushPath(sampleBubble,20,new(100,0,false,Tip.Bubble,Decor:settings with {FillRatio=ratio}));
            path.Add(20,40,10,1);path.Add(210,40,10,1);path.Add(210,130,10,1);path.Add(20,130,10,1);
            path.Finish();sampleBubble.End();
            if(sampleBubble.At(128,80)>>24!=(uint)((255*ratio+50)/100)||sampleBubble.At(20,80)!=red)
                throw new Exception("bubble fill ratio "+ratio);
        }
        var soft=StrokeOf(Tip.SoftOutline);
        if(soft.At(120,40)!=red||soft.At(120,51)>>24<=soft.At(120,59)>>24||soft.At(120,59)==0)throw new Exception("halo");
        var rainbow=StrokeOf(Tip.Rainbow);
        if((rainbow.At(60,40)>>8&255)<245||(rainbow.At(100,40)>>16&255)<245||rainbow.At(90,52)!=blue)throw new Exception("hue");
        var pen=StrokeOf(Tip.Stepped);
        if(pen.At(25,47)!=0||pen.At(200,47)!=red)throw new Exception("steps");
        var pencil=StrokeOf(Tip.Pencil);
        var tilt=PencilTiltCodec.Unpack(PencilTiltCodec.Pack(1,0));
        if(tilt.X!=1||tilt.Y!=0)throw new Exception("pencil tilt codec");
        var tilted=new Paper(false,120,120);tilted.Begin(red,255);
        var tiltedPath=new AirbrushPath(tilted,20,new(100,0,false,Tip.Pencil,
            Decor:settings with {ByPressure=false,Density=100,TiltSpread=200}));
        tiltedPath.Add(60,60,10,1,false,PencilTiltCodec.Pack(1,0));tiltedPath.Finish();tilted.End();
        bool extended=false;
        for(int y=55;y<65;y++)for(int x=72;x<80;x++)extended|=tilted.At(x,y)!=0;
        if(!extended)throw new Exception("pencil tilt spread");
        int lo=0,hi=0;
        for(int y=30;y<50;y++)for(int x=30;x<80;x++){
            if(pencil.At(x,y)!=0)lo++;if(pencil.At(x+120,y)!=0)hi++;
        }
        if(hi<=lo)throw new Exception("density");
        for(int shape=0;shape<6;shape++){
            var tone=new ScreenTone(256,256,2,20,shape);
            int count=0;
            for(int y=0;y<128;y++)for(int x=0;x<128;x++){
                if(tone.Contains(x,y))count++;
                if(tone.Contains(x,y)!=tone.Contains(x+128,y+128))throw new Exception("tone phase");
            }
            if(count<3100||count>3500)throw new Exception("density "+shape+" "+count);
        }
        var sample=new Paper(false,256,256);
        var style=new InkStyle(red,255,Tip.Round,5,0);
        if(sample.RegionPaint(style,tone:new ScreenTone(256,256,2,0,0))!=0||
           sample.RegionPaint(style,tone:new ScreenTone(256,256,2,100,0))!=65536)throw new Exception("extremes");
        GD.Print("R06 PASS");
    }
}
