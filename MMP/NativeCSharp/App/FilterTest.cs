using Godot;
using System;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private async void TestFilters(){
        try{
            void Check(bool ok,string message){if(!ok)throw new Exception(message);}
            testFolder=Path.Combine(Path.GetTempPath(),"R18",Guid.NewGuid().ToString("N"));
            layers.Clear();layers.Add(new Paper(false,260,80));selected=0;journal.Clear();RefreshLayers();StartLog();
            var tile=new uint[Paper.Tile*Paper.Tile];paper.Pixels[(0,0)]=tile;
            tile[0]=0x800000ff;tile[1]=0xff808080;tile[2]=0xffffffff;tile[3]=0xff000000;
            tile[127]=0xff0000ff;paper.Pixels[(1,0)]=new uint[Paper.Tile*Paper.Tile];paper.Pixels[(1,0)][0]=0xffff0000;
            Paper Test(RasterFilter f){
                var spec=RasterFilter.Decode(f.Encode().Split(' '));
                var output=paper.FilterPreview(spec,out int count);
                Check(count>0&&output.At(4,0)==0&&output.At(0,0)>>24==128&&paper.At(0,0)==0x800000ff,f.Kind.ToString());
                return output;
            }
            Check(Test(new(FilterKind.Brightness,100)).At(0,0)==0x80ffffff,"bright");
            Check(Test(new(FilterKind.Hsv,120)).At(0,0)==0x8000ff00,"hsv");
            Check(Test(new(FilterKind.Gray)).At(0,0)==0x80363636,"gray");
            Check(Test(new(FilterKind.Sepia)).At(0,0)==0x80455964,"sepia");
            Check(Test(new(FilterKind.Posterize,2)).At(1,0)==0xffffffff,"levels");
            Check(Test(new(FilterKind.Sharpen,100)).At(1,0)!=tile[1],"sharp");
            var blur=Test(new(FilterKind.Blur,5));
            Check(blur.At(127,0)>>16!=0xff00&&blur.At(128,0)!=0xffff0000,"blur boundary");
            Check(Test(new(FilterKind.Black)).At(0,0)==0x80000000,"black");
            Check(Test(new(FilterKind.Mosaic,20)).At(0,0)!=tile[0],"mosaic");
            Check(Test(new(FilterKind.Vhs,8)).At(0,0)!=tile[0],"vhs");
            foreach(var effect in new RasterFilter[]{
                new(FilterKind.ColorNoise,35,1,50),new(FilterKind.Shadows,65,55),
                new(FilterKind.Exposure,-25),new(FilterKind.Tint,35),
                new(FilterKind.Degrade,35,3)}){
                var decoded=RasterFilter.Decode(effect.Encode().Split(' '));
                var result=paper.FilterPreview(decoded,out int n);
                Check(n>0 && result.At(0,0)>>24==128 && paper.At(0,0)==tile[0],effect.Kind.ToString());
            }
            var night=new RasterFilter(FilterKind.NightSet,Positions:new[]{35,65,25,35,35,35});
            var nightResult=paper.FilterPreview(RasterFilter.Decode(night.Encode().Split(' ')),out int nightCount);
            Check(nightCount>0&&nightResult.At(0,0)>>24==128,"night set");
            paper.FilterPreview(night with{Strength=0},out int nightZero);
            Check(nightZero==0,"night zero");
            using(var saved=new MemoryStream()){
                var effectLayer=paper.FilterPreview(night,out _);paper.AttachAdjustment(effectLayer,night);
                Paper.SaveWork(saved,new[]{effectLayer},0);saved.Position=0;
                Check(Paper.LoadWork(saved).layers[0].At(0,0)==nightResult.At(0,0),"night save");
            }
            var glowProbe=new Paper(false,260,80);
            var lightTile=new uint[Paper.Tile*Paper.Tile];for(int y=35;y<45;y++)for(int x=118;x<128;x++)lightTile[y*Paper.Tile+x]=0xffffffff;
            glowProbe.Pixels[(0,0)]=lightTile;
            var halo=glowProbe.FilterPreview(new(FilterKind.Glow,100,5,50),out int haloCount);
            Check(haloCount>0&&halo.At(128,40)!=0&&glowProbe.At(128,40)==0,"glow halo");
            var partial=glowProbe.FilterPreview(night with{Strength=50},out _);
            Check(partial.At(127,40)!=0,"night partial");
            OpenFilters();filterKind.Select((int)FilterKind.NightSet);ResetFilterFields();
            Check(ReadFilter().Positions?.Length==6,"night controls");
            CancelFilter();filterKind.Select(0);ResetFilterFields();
            var large=new Paper(false,5000,5000);
            large.Pixels[(30,21)]=tile;
            var sparse=large.FilterPreview(new(FilterKind.Blur,5),out int edits,s=>GD.Print(s));
            Check(edits>0&&sparse.At(3840,2688)>>24==128,"large alpha");
            var padded=new uint[Paper.Tile*Paper.Tile];large.Pixels[(27,18)]=padded;large.Pixels[(34,25)]=padded;
            var wide=large.FilterPreview(new(FilterKind.Blur,5),out int more);
            Check(more==edits&&wide.Pixels[(30,21)].AsSpan().SequenceEqual(sparse.Pixels[(30,21)]),"cropped blur");
            var map=Test(new(FilterKind.Gradient,Colors:new uint[]{0,255,0xffffff},Positions:new[]{0,50,100}));
            Check(map.At(1,0)==0xff0101ff&&map.At(3,0)==0xff000000,"map");
            paper.FilterPreview(new(FilterKind.Invert,Strength:0),out int none);Check(none==0,"zero");
            paper.SelectRegion("replace",new InkPoint[]{new(0,0,1,1),new(1,0,1,1),new(1,2,1,1),new(0,2,1,1)});
            var invert=Test(new(FilterKind.Invert));Check(invert.At(0,0)==0x80ffff00&&invert.At(1,0)==tile[1],"selection");
            async System.Threading.Tasks.Task Wait(){
                for(int i=0;i<300&&filterJob!=null;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                Check(filterJob==null,"timeout");
            }
            OpenFilters();filterKind.Select(8);ResetFilterFields();
            Check(ReadFilter().Colors?.Length==2,"gradient controls");CancelFilter();
            OpenFilters();filterKind.Select(6);ResetFilterFields();RequestFilter(true);CancelFilter();await Wait();
            Check(paper.At(0,0)==tile[0]&&filterImage==null,"cancel worker");
            OpenFilters();filterKind.Select(2);ResetFilterFields();RequestFilter(false);await Wait();
            Check(filterImage!=null&&DisplayLayers()[0].At(0,0)==0x80ffff00&&paper.At(0,0)==tile[0],"preview");
            CancelFilter();Check(filterImage==null&&paper.At(0,0)==tile[0],"cancel");
            OpenFilters();RequestFilter(true);await Wait();
            Check(paper.At(0,0)==0x80ffff00&&paper.At(1,0)==tile[1],"applied");
            History(false);Check(paper.At(0,0)==tile[0],"undo");History(true);Check(paper.At(0,0)==0x80ffff00,"redo");
            OpenFilters();filterAmount.Value=0;RequestFilter(true);await Wait();
            paper.SelectRegion("clear");
            var basePixel=paper.At(0,0);
            var adj=new Paper(false,260,80){StackFilter=new RasterFilter(FilterKind.Invert)};
            var stack=new System.Collections.Generic.List<Paper>{paper,adj};
            Check(Paper.Flatten(stack).At(0,0)!=basePixel&&Paper.Flatten(new[]{adj,paper}).At(0,0)==basePixel,"stack order");
            adj.LayerOpacity=.5f;
            Check(Paper.Flatten(stack).At(0,0)!=Paper.Flatten(new[]{paper}).At(0,0),"stack opacity");
            using(var savedStack=new MemoryStream()){
                Paper.SaveWork(savedStack,stack,1);savedStack.Position=0;
                var loaded=Paper.LoadWork(savedStack,out int sv);
                Check(sv==14&&Paper.Flatten(loaded.layers).At(0,0)==Paper.Flatten(stack).At(0,0),"stack save");
            }
            var largeMask=new LayerMask(5000*5000);
            largeMask[12]=128;
            var fork=largeMask.Clone();fork[12]=255;fork[9000]=64;
            Check(largeMask[12]==128&&largeMask[9000]==0&&largeMask.LongLength==4096&&fork.LongLength==8192,"mask sharing");
            fork.Invert();Check(fork[12]==0&&largeMask[12]==128,"mask isolation");
            var sample=new Paper(false,40,20);
            var area=new uint[Paper.Tile*Paper.Tile];sample.Pixels[(0,0)]=area;
            for(int y=0;y<20;y++)for(int x=0;x<40;x++)area[y*Paper.Tile+x]=x<20&&x!=6?0xffffffff:0xff111111;
            var line=new RasterFilter(FilterKind.LineContour,2,Colors:new[]{0xff0000ffu,0u},Positions:new[]{20,4});
            var contour=sample.FilterPreview(RasterFilter.Decode(line.Encode().Split(' ')),out var drawn);
            Check(drawn>0&&contour.At(19,10)==0xff0000ff&&contour.At(6,10)==0xff111111,"line contour");
            var path=new InkPoint[]{new(0,0,1,1),new(30,0,1,1)};
            var hide=Paper.MaskCommand(path,false,6,128);
            var faded=sample.ModifyEffect(hide);
            Check(faded.At(5,0)>>24==127&&faded.At(5,10)==sample.At(5,10),"mask opacity");
            var shown=faded.ModifyEffect(Paper.MaskCommand(path,true,6,128));
            Check(shown.At(5,0)>>24==191&&shown.ModifyEffect("invert").At(5,0)>>24==64,"mask restore");
            using(var buf=new MemoryStream()){
                Paper.SaveWork(buf,new[]{shown},0);buf.Position=0;
                Check(Paper.LoadWork(buf,out _).layers[0].Difference(shown)==0,"gray mask save");
            }
            var outer=new RasterFilter(FilterKind.Outline,3,Colors:new[]{0xff0000ffu},Positions:new[]{0});
            var edged=paper.FilterPreview(outer,out var edgeCount);
            Check(edgeCount>0&&edged.At(0,1)==0xff0000ff&&edged.At(0,0)==basePixel,"outer contour");
            var border=paper.FilterPreview(outer with{Kind=FilterKind.ColorEdge},out _);
            Check(border.At(1,0)==0xff0000ff,"color edge");
            paper.AlphaLock=true;Check(paper.FilterPreview(outer,out _).At(0,1)==0,"locked alpha");paper.AlphaLock=false;
            foreach(var kind in new[]{FilterKind.Fish,FilterKind.FishCubic}){
                var fish=new RasterFilter(kind,90,50,0,Colors:new uint[]{0},Positions:new[]{75});
                var image=paper.FilterPreview(fish,out var amount);
                Check(amount>0&&image.At(0,0)==basePixel,"fish");
            }
            OpenFilters();filterKind.Select((int)FilterKind.NightSet);ResetFilterFields();filterAmount.Value=100;
            RequestFilter(false);await Wait();Check(filterImage!=null,"night preview");
            CancelFilter();OpenFilters();RequestFilter(true);await Wait();
            Check(paper.At(0,0)!=basePixel,"night apply");History(false);Check(paper.At(0,0)==basePixel,"night undo");
            OpenFilters();filterKind.Select(12);ResetFilterFields();filterAmount.Value=100;
            preserveFilter.ButtonPressed=true;RequestFilter(true);await Wait();
            Check(paper.HasEffect&&!CanPaint()&&paper.Adjustment?.Kind==FilterKind.Outline,"adjustment");
            OpenFilters();Check(ReadFilter().Encode()==paper.Adjustment!.Encode(),"settings");
            filterValues[0].Value=3;RequestFilter(true);await Wait();
            Check(paper.Adjustment!.A==3&&paper.Original!.At(0,1)==0,"re-edit");
            paper.SelectRegion("replace",new InkPoint[]{new(0,0,1,1),new(2,0,1,1),new(2,2,1,1),new(0,2,1,1)});
            ChangeEffect("hide");Check(paper.At(0,0)==0&&paper.At(2,0)!=0,"hide");
            History(false);Check(paper.At(0,0)==basePixel,"undo mask");History(true);Check(paper.At(0,0)==0,"redo mask");
            var reversed=paper.ModifyEffect("invert");
            Check(paper.Unmasked!=null&&ReferenceEquals(paper.Unmasked,reversed.Unmasked)&&reversed.At(0,0)==basePixel,"reuse adjustment");
            paper.AlphaLock=true;
            using var stream=new MemoryStream();
            Paper.SaveWork(stream,new[]{paper,new Paper(true,260,80),paper.Duplicate()},0);stream.Position=0;
            var reopened=Paper.LoadWork(stream,out int ver);
            var restored=reopened.layers[0];
            Check(restored.AlphaLock&&restored.Original?.AlphaLock==false,"render lock");
            Check(ver==13&&restored.Difference(paper)==0&&restored.Adjustment?.A==3&&reopened.layers[2].HiddenPixels!=null,"save effects");
            Check(restored.TransformCanvas(CanvasTransform.Clockwise).At(79,0)==0,"rotate mask");
            Check(restored.ModifyEffect("remove_mask").ModifyEffect("remove_filter").At(0,0)==basePixel,"restore source");
            ChangeEffect("show");Check(paper.At(0,0)==basePixel,"show");
            ChangeEffect("remove_mask");ChangeEffect("remove_filter");
            Check(CanPaint()&&paper.At(0,1)==0,"restore layer");
            ChangeEffect("hide_all");RasterizeCurrent();Check(CanPaint()&&!paper.HasEffect&&paper.At(0,0)==0,"flatten");
            paper.Locked=true;OpenFilters();Check(!filters.Visible,"locked");
            EndLog();
            layers.Clear();var replaySource=new Paper(false,260,80);
            var replayTile=new uint[Paper.Tile*Paper.Tile];
            for(int y=20;y<40;y++)for(int x=110;x<128;x++)replayTile[y*Paper.Tile+x]=0xffe0e0e0;
            replaySource.Pixels[(0,0)]=replayTile;layers.Add(replaySource);selected=0;journal.Clear();RefreshLayers();
            using(var basis=new MemoryStream()){
                Paper.SaveWork(basis,layers,selected);basis.Position=0;
                StartLog(opened:basis,newName:"night-replay-test");
            }
            using(var trace=diagnostics!.Use(diagnostics.Begin("open","from="))){RecordLayers();RecordState("load");diagnostics.Write("load");Result("loaded","work_file");}
            OpenFilters();filterKind.Select((int)FilterKind.NightSet);ResetFilterFields();filterAmount.Value=100;
            RequestFilter(true);await Wait();
            uint expected=paper.At(120,30);
            EndLog();var bundle=LogBundle.Create(WorkRoot,workName,false,includeBases:true);
            using var archive=System.IO.Compression.ZipFile.OpenRead(bundle.Path);
            var replay=new RasterReplay(archive);
            using var logReader=new StreamReader(archive.GetEntry(workName+".jsonl")!.Open());
            while(logReader.ReadLine() is string record)replay.Read(record);
            Check(replay.Ready&&replay.Canvas.At(120,30)==expected,"night replay "+replay.Problem);
            GD.Print("R18 PASS ",testFolder);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}












