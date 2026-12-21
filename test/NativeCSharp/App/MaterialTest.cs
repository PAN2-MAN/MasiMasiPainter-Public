using System;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private static void TestMaterials(){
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
