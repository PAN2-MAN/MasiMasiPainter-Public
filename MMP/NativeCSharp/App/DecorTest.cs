using Godot;
using System;
using System.Linq;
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
        // Simulate the last outline frame having already uploaded before release.
        var released=new Paper(false,520,420);released.Begin(red,255);
        var releasePath=new AirbrushPath(released,20,new(100,0,false,Tip.Bubble,Decor:settings));
        releasePath.Add(20,20,10,1);releasePath.Add(500,20,10,1);
        releasePath.Add(500,400,10,1);releasePath.Add(20,400,10,1);
        var prior=released.Pixels.ToDictionary(k=>k.Key,k=>(uint[])k.Value.Clone());
        released.Dirty.Clear();releasePath.Finish();released.End();
        if(released.At(256,256)!=blue||!released.Dirty.Contains((2,2)))
            throw new Exception("bubble release interior upload");
        foreach(var (key,tile) in released.Pixels)
            if((!prior.TryGetValue(key,out var old)||!tile.AsSpan().SequenceEqual(old))&&!released.Dirty.Contains(key))
                throw new Exception("bubble release dirty tile "+key);
        released.Travel(false);
        if(released.At(256,256)!=0)throw new Exception("bubble release undo");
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
        foreach(bool both in new[]{false,true}){
            var sampleRainbow=new Paper(false,256,100);sampleRainbow.Begin(red,255);
            var path=new AirbrushPath(sampleRainbow,20,new(100,0,false,Tip.Rainbow,Decor:settings with {Both=both}));
            path.Add(20,40,10,1);path.Add(210,40,10,1);path.Finish();sampleRainbow.End();
            bool Near(uint a,uint b,int tolerance){
                for(int shift=0;shift<32;shift+=8)
                    if(Math.Abs((int)(a>>shift&255)-(int)(b>>shift&255))>tolerance)return false;
                return true;
            }
            if(!Near(sampleRainbow.At(20,52),both?0xffffff00u:blue,8)||sampleRainbow.At(20,56)!=0||
               !Near(sampleRainbow.At(20,40),red,8))throw new Exception("rainbow edge "+both);
            var seam=new Paper(false,256,100);seam.Begin(red,255);
            var seamPath=new AirbrushPath(seam,20,new(100,0,false,Tip.Rainbow,Decor:settings with {Both=both}));
            seamPath.Add(20,40.25f,10,1);seamPath.Add(210,40.25f,10,1);seamPath.Finish();seam.End();
            uint pixel=seam.At(40,50);
            if(pixel>>24!=255)throw new Exception("transparent rainbow seam "+both);
            var continuous=new Paper(false,256,100);continuous.Begin(red,255);
            var continuousPath=new AirbrushPath(continuous,20,new(100,0,false,Tip.Rainbow,Decor:settings with {Both=both}));
            continuousPath.Add(20,40,10,1);continuousPath.Add(210,40,10,1);continuousPath.Finish();continuous.End();
            var divided=new Paper(false,256,100);divided.Begin(red,255);
            var dividedPath=new AirbrushPath(divided,20,new(100,0,false,Tip.Rainbow,Decor:settings with {Both=both}));
            for(int x=20;x<210;x+=5)dividedPath.Add(x,40,10,1);
            dividedPath.Add(210,40,10,1);dividedPath.Finish();divided.End();
            for(int y=25;y<56;y++)for(int x=10;x<220;x++){
                uint a=continuous.At(x,y),b=divided.At(x,y);
                for(int shift=0;shift<32;shift+=8)
                    if(Math.Abs((int)(a>>shift&255)-(int)(b>>shift&255))>2)
                        throw new Exception($"rainbow subdivision {both} {x},{y}");
            }
            Paper Fold(bool subdivide){
                var p=new Paper(false,220,100);p.Begin(red,255);
                var path=new AirbrushPath(p,20,new(100,0,false,Tip.Rainbow,Decor:settings with {Both=both}));
                path.Add(20,30,10,1);path.Add(160,30,10,1);
                if(subdivide)for(int j=1;j<25;j++)path.Add(160-5*j,30+.6f*j,10,1);
                path.Add(35,45,10,1);path.Finish();p.End();return p;
            }
            var fold=Fold(false);var splitFold=Fold(true);
            for(int y=17;y<60;y++)for(int x=10;x<176;x++){
                uint a=fold.At(x,y),b=splitFold.At(x,y);
                for(int shift=0;shift<32;shift+=8)
                    if(Math.Abs((int)(a>>shift&255)-(int)(b>>shift&255))>12)
                        throw new Exception($"rainbow fold {both} {x},{y} {a:X8} {b:X8}");
            }
            var crossing=new Paper(false,240,130);crossing.Begin(red,255);
            var crossPath=new AirbrushPath(crossing,20,new(100,0,false,Tip.Rainbow,Decor:settings with {Both=both}));
            crossPath.Add(20,60,10,1);crossPath.Add(200,60,10,1);crossPath.Add(200,100,10,1);
            crossPath.Add(30,20,10,1);crossPath.Finish();crossing.End();
            for(int y=58;y<=62;y++)for(int x=111;x<119;x++){
                uint a=crossing.At(x,y),b=crossing.At(x+1,y);
                for(int shift=0;shift<24;shift+=8)
                    if(Math.Abs((int)(a>>shift&255)-(int)(b>>shift&255))>30)
                        throw new Exception($"rainbow crossing {both} {x},{y}");
            }
            var first=new Paper(false,240,110);first.Begin(red,255);
            var firstPath=new AirbrushPath(first,20,new(100,0,false,Tip.Rainbow,Decor:settings with {Both=both}));
            firstPath.Add(20,40,10,1);firstPath.Add(210,40,10,1);firstPath.Finish();first.End();
            var overlap=new Paper(false,240,110);overlap.Begin(red,255);
            var overlapPath=new AirbrushPath(overlap,20,new(100,0,false,Tip.Rainbow,Decor:settings with {Both=both}));
            overlapPath.Add(20,40,10,1);overlapPath.Add(210,40,10,1);
            overlapPath.Add(210,54,10,1);overlapPath.Add(20,54,10,1);
            overlapPath.Finish();overlap.End();
            // The second segment's outline reaches this pixel, its body does not.
            if(overlap.At(100,40)!=first.At(100,40))throw new Exception("rainbow outline covers body "+both);
            for(int x=50;x<180;x++)for(int y=31;y<=63;y++)
                if(overlap.At(x,y)>>24!=255)throw new Exception("rainbow overlap hole "+both+" "+x+","+y);
        }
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
