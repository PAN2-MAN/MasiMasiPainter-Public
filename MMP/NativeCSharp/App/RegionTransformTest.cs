using System;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestRegionTransform(){
        var p=new Paper(false,128,128);
        p.Pixels[(0,0)]=new uint[Paper.Tile*Paper.Tile];
        var tile=p.Pixels[(0,0)];
        tile[10*128+10]=0xff000001;tile[11*128+11]=0x8800000b;tile[12*128+12]=0xff00001f;
        if(!p.SelectConnected(10,10,"replace",4)||!p.Region![11*128+11]||p.Region[12*128+12])throw new Exception("tolerance");
        if(p.SelectConnected(80,80,"replace",0,false)||!p.SelectConnected(9,9,"replace",0,false))throw new Exception("near");
        p.SelectRegion("clear");
        for(int y=40;y<60;y++)for(int x=20;x<60;x++)tile[y*128+x]=0xff0000ff;
        p.SelectConnected(30,50,"replace");p.RememberRegion(null);
        p.Travel(false);if(p.Region!=null)throw new Exception("undo select");
        p.Travel(true);
        var clip=p.CopyRegion()!;
        int n=p.Journal.UndoCount;
        if(p.TransformRegion(clip,Paper.RegionGrid(clip,1,1,0))!=0||p.Journal.UndoCount!=n)throw new Exception("identity");
        if(p.TransformRegion(clip,Paper.RegionGrid(clip,1,1,90))!=800||p.At(40,32)==0||p.At(21,50)!=0)throw new Exception("rotation");
        p.Travel(false);if(!p.Region![50*128+21]||p.At(21,50)==0)throw new Exception("undo rotate");
        p.Travel(true);if(p.Region![50*128+21]||p.At(21,50)!=0)throw new Exception("redo rotate");
        p.Travel(false);
        if(p.TransformRegion(clip,Paper.RegionGrid(clip,.5f,1,0))!=400)throw new Exception("scale");
        p.Travel(false);
        var tilted=Paper.RegionGrid(clip,1,1,23);
        var aa=p.PreviewClip(clip,tilted)!;
        int edge=Array.FindIndex(aa.Ink,c=>(c>>24) is >0 and <255);
        if(edge<0||(aa.Ink[edge]&0xffffff)!=255)throw new Exception("AA edge");
        int ex=aa.Left+edge%aa.W,ey=aa.Top+edge/aa.W;
        uint oldEdge=p.At(ex,ey);
        if(p.TransformRegion(clip,tilted)<=0||p.At(ex,ey)!=aa.Ink[edge])throw new Exception("AA commit");
        p.Travel(false);if(p.At(ex,ey)!=oldEdge)throw new Exception("AA undo");
        p.Travel(true);if(p.At(ex,ey)!=aa.Ink[edge])throw new Exception("AA redo");
        p.Travel(false);
        var mesh=Paper.RegionGrid(clip,1,1,0);mesh[4]=mesh[0];
        if(p.TransformRegion(clip,mesh)!=-1||p.At(21,50)==0)throw new Exception("fold");
        mesh=Paper.RegionGrid(clip,1,1,0);mesh[0].X-=8;
        if(p.TransformRegion(clip,mesh)<=0||p.At(15,41)==0)throw new Exception("mesh");
        regionShape.Selected=6;regionScaleX.Value=50;PrepareGrid();ApplyGrid();
        if(paper.Region![100*256+25])throw new Exception("ui transform");
        paper.Travel(false);if(!paper.Region![100*256+25])throw new Exception("ui undo");
        foreach(int divisions in new[]{1,3,6,12}){
            var g=Paper.RegionGrid(clip,1,1,0,divisions);
            if(g.Length!=(divisions+1)*(divisions+1))throw new Exception("grid size");
            var test=new Paper(false,128,128);
            test.PlaceRegion(clip,0,0,false);
            if(test.TransformRegion(clip,g)!=0)throw new Exception("mesh identity");
        }
        View=new Godot.Rect2(0,0,288,288);offset=Godot.Vector2.Zero;zoom=1;
        paper.Begin(0x00ff00,255);paper.Line(119,120,1,121,120,1,Tip.Round);paper.End();
        uint marker=paper.At(120,120);
        regionShape.Selected=9;PrepareGrid();
        var center=Origin+new Godot.Vector2(120,120)*CanvasScale;
        warpRange.Value=80;
        GridPointer(new Godot.InputEventMouseButton{ButtonIndex=Godot.MouseButton.Left,Pressed=true,Position=center});
        GridPointer(new Godot.InputEventMouseMotion{Position=center+new Godot.Vector2(4,0)*CanvasScale});
        if(gridPreview![84].X<123)throw new Exception("warp drag");
        GridPointer(new Godot.InputEventMouseButton{ButtonIndex=Godot.MouseButton.Left,Position=center});
        ApplyGrid();
        if(paper.At(124,120)!=marker||paper.At(120,120)==marker)throw new Exception("warp pixels");
        paper.Travel(false);if(paper.At(120,120)!=marker)throw new Exception("warp undo");
        PrepareGrid();gridPreview![84]=gridPreview[0];ApplyGrid();
        if(paper.At(120,120)!=marker||gridPreview==null)throw new Exception("warp rejected");
        Godot.GD.Print("R02 PASS");
    }
}
