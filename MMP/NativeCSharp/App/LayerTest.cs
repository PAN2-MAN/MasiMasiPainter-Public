using Godot;
using System;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestLayers(){
        try{
            void Check(bool ok,string name){if(!ok)throw new Exception(name);}
            foreach(bool vector in new[]{false,true}){
                var target=new Paper(vector,256,256){Name="target"};
                if(vector){target.StartVector(new(255,255,Tip.Round,12,0));target.ExtendVector(new(10,10,6,1));target.ExtendVector(new(40,10,6,1));target.FinishVector();}
                else{target.Begin(255,255);target.Line(10,10,6,40,10,6,Tip.Round);target.End();}
                var untouched=new Paper(false,256,256);
                var stack=new System.Collections.Generic.List<Paper>{untouched,target};
                var history=new WorkHistory();int selection=1;
                LayerHistory.Change(stack,history,()=>selection,i=>selection=i,()=>stack[1]=LayerHistory.EmptyLayer(stack[1]));
                Check(stack[1].At(20,10)==0 && ReferenceEquals(stack[0],untouched) && stack[1].GroupId==target.GroupId,"clear target");
                history.Travel(false);
                Check(ReferenceEquals(stack[1],target) && target.At(20,10)!=0,"clear undo");
                history.Travel(true);Check(stack[1].At(20,10)==0,"clear redo");
            }
            var bottom=paper;
            var thumbnailProbe=new Paper();
            Check(thumbnailProbe.ContentBounds()==null,"empty bounds");
            var tileProbe=new uint[Paper.Tile*Paper.Tile];tileProbe[7*Paper.Tile+9]=0xff0000ff;
            thumbnailProbe.Pixels[(38,2)]=tileProbe;
            var bounds=thumbnailProbe.ContentBounds();
            Check(bounds==(38*Paper.Tile+9,2*Paper.Tile+7,1,1),"content bounds");
            using(var iconImage=MakeIcon(thumbnailProbe).GetImage())
                Check(iconImage.GetPixel(36,36).A>0,"cropped thumbnail");
            tileProbe[7*Paper.Tile+9]=0;
            Check(thumbnailProbe.ContentBounds()==null,"erased bounds");
            var faint=new Paper();var strong=new Paper();
            faint.Begin(255,255);new StampPath(faint,Tip.MarkerPressure,40,0,1).Start(100,100,20,.2f);faint.End();
            strong.Begin(255,255);new StampPath(strong,Tip.MarkerPressure,40,0,1).Start(100,100,20,1);strong.End();
            Check((faint.At(100,100)>>24)<(strong.At(100,100)>>24),"marker pressure opacity");
            var penProbe=new Paper();
            var penConfig=new RoundPenSettings(100,true,0,1,20);
            penProbe.Begin(255,255);
            var penPath=new RoundPenPath(penProbe,12,penConfig);
            penPath.Add(100,100,.5f);penPath.Add(140,100,.5f);penPath.FinishDot();penProbe.End();
            Check(penProbe.At(110,100)!=0 && penProbe.At(110,120)!=0 && penProbe.At(110,140)==0,"round pen parallel lines");
            Check((penProbe.At(110,100)>>24)<255,"round pen pressure alpha");
            var penVector=new Paper(true);
            penVector.StartVector(new(255,255,Tip.MediRound,12,0,penConfig));
            penVector.ExtendVector(new(100,100,6,.5f));penVector.ExtendVector(new(140,100,6,.5f));penVector.FinishVector();
            using(var stream=new System.IO.MemoryStream()){
                Paper.SaveWork(stream,new[]{penVector},0);stream.Position=0;
                var restored=Paper.LoadWork(stream).layers[0];
                Check(restored.Shapes[0].Style.Pen==penConfig && restored.At(110,120)==penVector.At(110,120),"round pen save");
            }
            var fillProbe=new Paper();
            fillProbe.Begin(255,255);fillProbe.Line(20,20,2,30,20,2,Tip.Round);fillProbe.End();
            fillProbe.Dirty.Clear();
            int filled=fillProbe.FillConnected(400,400,0xff00,255,null,0,false);
            Check(filled>0 && System.Linq.Enumerable.All(fillProbe.Pixels.Keys,k=>fillProbe.Dirty.Contains(k)),"fill texture invalidation");
            bottom.Begin(255,255);bottom.Line(40,40,8,60,40,8,Tip.Round);bottom.End();
            LayerChange(AddVector);
            var top=paper;
            top.SetBezier(-1,new[]{new BezierNode(new(40,40),new(40,40),new(40,40),false),
                new BezierNode(new(60,40),new(60,40),new(60,40),false)},false);
            LayerChange(()=>{top.BlendMode=LayerBlend.Screen;top.Visible=false;top.LayerOpacity=.5f;});
            RasterizeCurrent();
            Check(!paper.Visible && !paper.IsVector && paper.At(50,40)!=0 && paper.LayerOpacity==.5f && paper.BlendMode==LayerBlend.Screen,"hidden");
            MergeCurrent();Check(layers.Count==2,"hidden merge");
            History(false);Check(paper==top && top.Shapes[0].Nodes!=null,"restore");
            LayerChange(()=>{top.Visible=true;top.BlendMode=LayerBlend.Multiply;});
            var flat=CompositeView(VisibleLayers());
            Check(flat.At(50,40)==Paper.Flatten(layers).At(50,40),"blend");
            var tile=flat.Pixels[(0,0)];
            var watch=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<100;i++)Check(CompositeView(VisibleLayers()).Pixels[(0,0)]==tile,"reuse");
            GD.Print("100 unchanged composites ms ",watch.Elapsed.TotalMilliseconds);
            bottom.Begin(0xff00,255);bottom.Line(45,40,4,50,40,4,Tip.Round);bottom.End();
            Check(CompositeView(VisibleLayers()).At(50,40)==Paper.Flatten(layers).At(50,40),"update");
            Check(flat.Pixels[(0,0)]==tile,"reuse changed tile");
            MergeCurrent();Check(layers.Count==1 && paper.At(50,40)==flat.At(50,40),"merge");
            History(false);Check(paper==top && top.Shapes[0].Nodes!=null && blend.Selected==1,"merge undo");
            History(true);Check(layers.Count==1,"redo");History(false);
            var folder=new Paper{IsFolder=true,Visible=false};
            LayerChange(()=>{layers.Add(folder);top.FolderId=folder.GroupId;});
            Check(!CanPaint() && VisibleLayers().Count==1,"folder");
            TransformWork(CanvasTransform.Clockwise);
            Check(!CanPaint() && paper.BlendMode==LayerBlend.Multiply && layers[2].IsFolder,"rotate");
            History(false);Check(paper==top,"rotation undo");
            using(var stream=new System.IO.MemoryStream()){
                Paper.SaveWork(stream,layers,selected);stream.Position=0;
                var loaded=Paper.LoadWork(stream);
                Check(loaded.layers.Count==3 && loaded.selected==selected,"S4 saved selection");
                var restored=loaded.layers[selected];
                Check(restored.IsVector && restored.FolderId==folder.GroupId &&
                    restored.BlendMode==LayerBlend.Multiply && restored.Shapes[0].Nodes!=null,
                    "S4 editable folder roundtrip");
                Check(!loaded.layers[2].Visible && loaded.layers[2].IsFolder,"S4 folder visibility");
            }
            LayerChange(()=>folder.Visible=true);
            Check(CanPaint() && VisibleLayers().Contains(top),"S4 folder shown");
            LayerChange(()=>folder.Locked=true);
            Check(!CanPaint(),"S4 folder lock");
            long lockedRevision=journal.Revision;
            RasterizeCurrent();MergeCurrent();
            Check(paper==top && journal.Revision==lockedRevision,"locked conversion");
            History(false);Check(CanPaint(),"S4 folder lock undo");
            RasterizeCurrent();
            Check(!paper.IsVector && paper.FolderId==folder.GroupId,"S4 rasterized parent");
            History(false);Check(paper==top && paper.Shapes[0].Nodes!=null,"S4 rasterize undo");
            var child=new Paper();var group=new Paper{IsFolder=true};var other=new Paper();
            child.FolderId=group.GroupId;
            var order=new System.Collections.Generic.List<Paper>{child,group,other};
            Paper? deleted=null;
            int moved=LayerConversion.Structure(order,1,"move",2,group.GroupId,ref deleted);
            Check(moved==2 && order[0]==other && order[1]==child && order[2]==group &&
                child.FolderId==group.GroupId,"folder move with contents");
            var screen=new Paper();
            screen.FillConnected(0,0,255,255);
            var tiles=UploadTiles(screen,new Rect2I(0,0,2,1));
            Check(tiles.Count==2 && tiles[(0,0)]==tiles[(1,0)],"shared upload");
            screen.Begin(0,255);screen.Line(5,5,3,10,5,3,Tip.Round);screen.End();
            UploadTiles(screen,new Rect2I(0,0,2,1));
            Check(tiles[(0,0)]!=tiles[(1,0)],"detach edited texture");
            UploadTiles(screen,new Rect2I(2,0,1,1));
            Check(tiles.ContainsKey((2,0)),"pan uploads");
            TestLayerMasks();GD.Print("S4 PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
