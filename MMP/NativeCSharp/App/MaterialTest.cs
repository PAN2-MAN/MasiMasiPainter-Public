using System;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private static void TestMaterials(){
        var background=new Paper(false,768,512);
        var tile=new uint[Paper.Tile*Paper.Tile];
        background.Pixels[(0,0)]=tile;
        tile[0]=tile[Paper.Tile]=0xff0000ff;
        tile[1]=tile[Paper.Tile+1]=0x8000ff00;
        background.Begin(0xffff0000,255);
        var source=new Paper.WetSource(background,false);
        var high=new Paper.WetSource(background,true);
        background.Line(1,1,10,1,1,10,Tip.Round);
        var sample=source.Read(0,0);
        if(sample.X!=32512.5f||sample.Y!=16320||sample.W!=191.5f||
           high.Read(0,0).W!=255||high.Read(1,1).W!=128||source.Read(6,6).W!=0||
           source.Read(-1,0).W!=0)throw new Exception("wet snapshot boundary");
        background.End();
        if(new Paper.WetSource(background,false).Read(0,0).Z!=65025)
            throw new Exception("wet source next stroke");
        var large=new Paper(false,3638,5102);
        large.Begin(255,255);
        long allocated=GC.GetAllocatedBytesForCurrentThread();
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var view=new Paper.WetSource(large,false);
        for(int i=0;i<1000;i++)view.Read(i,300);
        GD.Print("wet source blank 1000 reads ms=",timer.Elapsed.TotalMilliseconds," bytes=",GC.GetAllocatedBytesForCurrentThread()-allocated);
        large.End();
        if(StampPath.MixRoll(350,10,.5f)!=0||StampPath.MixRoll(10,350,.5f)!=0||
           StampPath.RollDegrees(90,true)!=270||StampPath.RollDegrees(float.NaN)!=0)
            throw new Exception("marker roll wrap");
        foreach(var tool in new[]{Tip.Marker,Tip.MarkerPressure}){
            var sheet=new Paper(false,160,120);sheet.Begin(255,255);
            var marker=new StampPath(sheet,tool,40,0,1);
            marker.Start(30,50,20);
            marker.Move(30,50,20,110,50,20,1,90);sheet.End();
            if(sheet.At(15,50)==0||sheet.At(30,65)!=0||sheet.At(110,65)==0||sheet.At(125,50)!=0)
                throw new Exception("marker roll pixels");
        }
        foreach(bool useTip in new[]{true,false})
        foreach(bool usePaper in new[]{true,false}){
            if(!useTip&&!usePaper)continue;
            var sheet=new Paper(false,140,100);sheet.Begin(255,180);
            var shape=useTip?new BrushMaterial("tip",1,3,new byte[]{255,255,255}):null;
            var tooth=usePaper?new BrushMaterial("paper",1,1,new byte[]{128}):null;
            var stroke=new TextureBrushPath(sheet,Tip.MarkerPressure,40,0,shape,tooth,pressureAlpha:true);
            stroke.Add(30,50,20,1,1,0);
            stroke.Add(100,50,20,1,1,90);
            stroke.Finish();sheet.End();
            if(sheet.At(30,65)==0||sheet.At(100,65)!=0||sheet.At(112,50)==0)
                throw new Exception("texture roll orientation");
        }
        var ramp=new Paper(false,120,120);ramp.Begin(255,180);
        var path=new TextureBrushPath(ramp,Tip.RoundBrush,20,0,null,new BrushMaterial("paper",1,1,new byte[]{128},false));
        path.Add(20,50,10,1,0);path.Add(80,50,10,1,1);path.Finish();ramp.End();
        if(ramp.At(20,50)!=0||ramp.At(40,50)!=0||(ramp.At(44,50)>>24)!=180||(ramp.At(80,50)>>24)!=180)
            throw new Exception("paper density interpolation");
        var graded=new Paper(false,120,120);graded.Begin(255,180);
        var gradedPath=new TextureBrushPath(graded,Tip.RoundBrush,20,0,null,new BrushMaterial("paper",1,1,new byte[]{128},true));
        gradedPath.Add(50,50,10,1,.5f);gradedPath.Finish();graded.End();
        if(Math.Abs((int)(graded.At(50,50)>>24)-93)>1)throw new Exception("graded paper opacity");
        var tip=new BrushMaterial("tip",2,2,new byte[]{255,0,0,255});
        var decoded=BrushMaterial.Decode(tip.Encode());
        if(decoded.Id!=tip.Id||decoded.TipAt(-.75f,-.75f)!=1||decoded.TipAt(.75f,-.75f)!=0)
            throw new Exception("material decoding");
        var grain=new BrushMaterial("paper",2,1,new byte[]{0,255});
        var textured=new Paper(false,100,100);textured.Begin(0xff0000ff,255);
        var stamps=new TextureBrushPath(textured,Tip.Round,20,0,tip,grain,25,.5f);
        stamps.Add(50,50,10);textured.End();
        if(textured.At(44,44)==0||textured.At(45,44)!=0||textured.At(56,44)!=0)
            throw new Exception("texture tip and paper");
        textured.Travel(false);if(textured.At(44,44)!=0)throw new Exception("texture undo");
        var endPaper=new Paper(false,120,120);endPaper.Begin(255,255);
        var endPath=new TextureBrushPath(endPaper,Tip.RoundBrush,20,1,new BrushMaterial("tip",1,1,new byte[]{255}),null);
        endPath.Add(50,50,10);endPath.Add(53,50,10);endPath.Finish();endPaper.End();
        if(endPaper.At(62,50)==0||endPaper.At(64,50)!=0)throw new Exception("material endpoint");
        foreach(bool washi in new[]{true,false}){
            var pattern=PaperPatterns.Create(washi);
            if(pattern.Width!=1024||!pattern.Graded||BrushMaterial.Decode(pattern.Encode()).Id!=pattern.Id)
                throw new Exception("paper pattern");
        }
        const uint blue=0xffff0000u,red=0xff0000ffu;
        void Pen(Paper target,bool horizontal,int offset=0){
            target.Begin(blue,255);
            var path=new AirbrushPath(target,12,new(100,0,false,Tip.Outline,Wet:new(4,red,0,0,0,0)));
            path.Add(horizontal?10:80+offset,horizontal?60:15,6,1);
            path.Add(horizontal?140:80+offset,horizontal?60:110,6,1);
            path.Finish();target.End();
        }
        void Cross(Paper target,bool joined,int offset=0){
            Pen(target,false,offset);
            if(target.At(88+offset,60)!=(joined?blue:red))throw new Exception("join mismatch "+joined);
            target.Travel(false);
        }
        var layer=new Paper(false,200,130);Pen(layer,true);
        Cross(layer,true);Cross(layer.Duplicate(),true);
        Cross(layer.TransformCanvas(CanvasTransform.Clockwise).TransformCanvas(CanvasTransform.Counterclockwise),true);
        Cross(layer.TransformCanvas(CanvasTransform.FlipHorizontal),true);
        Cross(Paper.Flatten(new[]{layer,new Paper(false,200,130)},keepOutline:true),true);
        using var stream=new System.IO.MemoryStream();
        Paper.SaveWork(stream,new[]{layer},0);stream.Position=0;
        var saved=Paper.LoadWork(stream,out int version);
        if(version!=8)throw new Exception("outline save");
        Cross(saved.layers[0],true);
        var plain=new Paper(false,200,130);
        plain.Begin(blue,255);plain.Line(10,60,6,140,60,6,Tip.Round);plain.End();Cross(plain,false);
        Cross(Paper.Flatten(new[]{layer,plain},keepOutline:true),false);
        using var oldFile=new System.IO.MemoryStream();
        Paper.SaveWork(oldFile,new[]{plain},0);oldFile.Position=0;
        var legacy=Paper.LoadWork(oldFile,out int oldVersion);
        if(oldVersion!=7)throw new Exception("plain save");
        Cross(legacy.layers[0],false);
        layer.Begin(0,255);layer.Line(88,40,4,88,80,4,Tip.Eraser);layer.End();
        Cross(layer,false);layer.Travel(false);Cross(layer,true);
        layer.SelectRegion("opaque");
        var clip=layer.CopyRegion()!;
        layer.PlaceRegion(clip,25,0,true);Cross(layer,true,25);
        layer.Travel(false);Cross(layer,true);
        layer.TransformRegion(clip,Paper.RegionGrid(clip,.8f,1,0));Cross(layer,true);
        var water=new Paper(false,200,130);
        void Stroke(SaiSettings settings){
            water.Begin(red,255);
            var path=new AirbrushPath(water,36,new(100,0,false,Tip.SaiWater,Sai:settings));
            path.Add(65,60,18,.55f);path.Add(150,60,18,.55f);path.Finish();water.End();
        }
        Stroke(new(0,100,0,100,0));
        if(water.Pixels.Count!=0||water.Journal.UndoCount!=0)throw new Exception("empty pigment");
        water.Begin(blue,255);water.Line(20,60,24,75,60,24,Tip.Round);water.End();
        Stroke(new(70,35,95,65,40));
        uint mixed=water.At(116,60);
        if((mixed&255)==0||(mixed&0xff0000)==0)throw new Exception("pigment carry");
        water.Travel(false);if(water.At(116,60)!=0)throw new Exception("pigment undo");
        water.Travel(true);if(water.At(116,60)!=mixed)throw new Exception("pigment redo");
        GD.Print("R05 PASS");
    }
}
