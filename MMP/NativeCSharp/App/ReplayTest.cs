using Godot;
using System;
using System.IO;
using System.IO.Compression;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestReplay()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            spin.Value=43;angle.Value=35;alpha.Value=73;
            int index=0;
            foreach(var tool in new[]{Tip.Round,Tip.Square,Tip.Marker,Tip.Eraser,Tip.Marker,Tip.Airbrush,Tip.GrainAir,Tip.CopicBrush,Tip.CopicMarker,Tip.Outline,Tip.Water,Tip.SaiWater,Tip.Outline,Tip.Pencil,Tip.Rainbow,Tip.Bubble,Tip.SoftOutline,Tip.Stepped,Tip.DirectionSquare,Tip.RoundBrush}){
                if(index==1||index==2)alphaLockButton.EmitSignal(Button.SignalName.Pressed);
                markerPressure.ButtonPressed=index==4;
                squareAlpha.ButtonPressed=index==1;squareSpacing.Value=43;
                tip=tool;
                if(tool==Tip.Round){DetailProfile.RoundSpacing=35;DetailProfile.Blend="multiply";DetailProfile.Antialias=true;}
                if(tool==Tip.Square||tool==Tip.Marker&&index==2){
                    var stamp=new BrushMaterial("tip",2,2,new byte[]{255,0,0,255});
                    var paperGrain=new BrushMaterial("paper",2,2,new byte[]{0,255,0,255});
                    materialLibrary[stamp.Id]=("test",stamp);materialLibrary[paperGrain.Id]=("test",paperGrain);
                    DetailProfile.TipMaterial=stamp.Id;DetailProfile.PaperMaterial=paperGrain.Id;
                    DetailProfile.AdjustDensity=true;DetailProfile.Density=50;DetailProfile.DensityPressure.Enabled=true;
                }
                if(tool==Tip.Water)DetailProfile.Mix=new(3,35,70,50,35,true);
                Response.AlphaPressure.Enabled=Response.AlphaSpeed.Enabled=tool is Tip.Round or Tip.Square or Tip.Marker or Tip.Airbrush;
                if(tool==Tip.Round){DetailProfile.AdjustOpacity=true;Response.WidthPressure.Enabled=true;}
                Response.AlphaSpeed.Set(new[]{new CurvePoint(0,100),new CurvePoint(100,40)});
                if(tool is Tip.GrainAir or Tip.CopicBrush or Tip.CopicMarker)SwitchMedia(tool);
                if(tool==Tip.Marker){
                    DetailProfile.MarkerRollSync=true;
                    int step=0;rollFixture=()=> (350+step++*25)%360;
                }
                var pos=View.GetCenter()+new Vector2(0,index++);
                _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=pos,Pressed=true});
                void CheckZero(float dx){
                    _Input(new InputEventMouseMotion{Position=pos+new Vector2(dx,0),Pressure=0,ButtonMask=MouseButtonMask.Left});
                    if(previousForce!=InputPressure.NormalizeStylus(0)||previousForce>.00001f)
                        throw new Exception("zero pressure "+tool+" "+dx);
                }
                CheckZero(0);
                if(tool==Tip.Round){
                    _Input(new InputEventMouseMotion{Position=pos+new Vector2(2,0),Pressure=.1f});
                    PollCorrection(stillSince+1000);
                    if(corrected!=null)throw new Exception("short hold");
                }
                for(int i=1;i<=8;i++)_Input(new InputEventMouseMotion{Position=pos+new Vector2(i*3,i%3),Pressure=.1f*i});
                CheckZero(25);
                if(tool==Tip.Square&&holdActive)throw new Exception("square hold");
                if(tool is Tip.Round or Tip.Marker or Tip.Eraser){

                    PollCorrection(stillSince+999);if(corrected!=null)throw new Exception("early hold");
                    PollCorrection(stillSince+1000);if(corrected==null)throw new Exception("missing hold "+tool);
                    _Input(new InputEventMouseMotion{Position=pos+new Vector2(28,4),Pressure=.8f});
                }
                  if(tool==Tip.Airbrush){using var trace=diagnostics?.Use(strokeOp);Stroke(last,lastRadius,lastAirPressure);Stroke(last,lastRadius,lastAirPressure,hold:true);}
                _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=pos,Pressed=false});
                if(tool is Tip.Square or Tip.Marker){DetailProfile.TipMaterial="";DetailProfile.PaperMaterial="";DetailProfile.Density=100;DetailProfile.DensityPressure.Enabled=false;}
                if(tool==Tip.Marker){
                    if(rollFixture!=null&&rollHits==0)throw new Exception("missing roll samples");
                    rollFixture=null;DetailProfile.MarkerRollSync=false;
                    var heldRevision=journal.Revision;
                    using(var scope=diagnostics!.Use(diagnostics.Begin("command","undo")))History(false);
                    using(var scope=diagnostics.Use(diagnostics.Begin("command","redo")))History(true);
                    if(journal.Revision!=heldRevision+2)throw new Exception("history after hold");
                }
            }
            Response.AlphaPressure.Enabled=Response.AlphaSpeed.Enabled=false;
            var priorInk=ink.Color;
            ink.Color=Colors.Red;
            Vector2 ColoredPoint(){
                foreach(var (key,data) in paper.Pixels)
                    for(int i=0;i<data.Length;i++)if(data[i]>>24!=0&&(data[i]&0xffffff)!=255)
                        return Origin+new Vector2(key.x*Paper.Tile+i%Paper.Tile+.5f,key.y*Paper.Tile+i/Paper.Tile+.5f)*CanvasScale;
                throw new Exception("no ink for hold");
            }
            var hit=ColoredPoint();
            void Finger(bool press,ulong ms,bool cancel=false)=>Contact(new InputEventScreenTouch{Pressed=press,Index=23,Position=hit,Canceled=cancel},ms);
            long rev=journal.Revision;
            Finger(true,100);PollFingerPicker(649);if(pickerId!=-1)throw new Exception("hold early");
            PollFingerPicker(650);if(pickerId!=23)throw new Exception("hold missing");
            Finger(false,670,true);if(ink.Color!=Colors.Red)throw new Exception("cancel color");
            var colored=hit;
            hit=Origin+new Vector2(500,500)*CanvasScale;
            Finger(true,700);Finger(false,1300);
            if(ink.Color!=Colors.Red)throw new Exception("transparent hold");
            hit=colored;
            fingerHold.Select(1);Finger(true,1400);Finger(false,2000);
            if(ink.Color!=Colors.Red||waiting)throw new Exception("disabled");
            bucket=true;Finger(true,2200);PollFingerPicker(2800);
            Drag(new InputEventScreenDrag{Index=23,Position=hit+Vector2.Right});
            Finger(false,2850);bucket=false;fingerHold.Select(0);
            if(ink.Color==Colors.Red||journal.Revision!=rev||waiting||drawing)throw new Exception("long pick");
            ink.Color=priorInk;
            StartLasso();enableTone.ButtonPressed=true;toneShape.Selected=3;
            Vector2 TonePosition(int i){
                float t=i*MathF.Tau/96;
                return Origin+new Vector2(2000+210*MathF.Cos(t),1900+220*MathF.Sin(t))*CanvasScale;
            }
            _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=TonePosition(0),Pressed=true});
            for(int i=1;i<96;i++)_Input(new InputEventMouseMotion{Position=TonePosition(i)});
            _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=TonePosition(0),Pressed=false});
            var original=paper;
            regionShape.Selected=1;
            SetRegion("replace",new(){new(1950,1850,1,1),new(2050,1850,1,1),new(2050,1950,1,1),new(1950,1950,1,1)});
            using(var scope=diagnostics!.Use(diagnostics.Begin("command","filter"))){
                var spec=new RasterFilter(FilterKind.Invert);
                filterImage=paper.FilterPreview(spec,out filterCount);filterCode=spec.Encode();
                if(filterCount==0)throw new Exception("filter selection empty");ApplyFilter();
            }
            TransferRegion("copy");TransferRegion("move",5,0);TransferRegion("cut");
            using(var scope=diagnostics!.Use(diagnostics.Begin("command","paste")))TransferRegion("paste");
            using(var scope=diagnostics!.Use(diagnostics.Begin("command","preview_copy"))){
                StartRegion("通常選択");regionShape.Selected=6;
                regionScaleX.Value=150;regionScaleY.Value=150;
                if(!PrepareGrid())throw new Exception("preview missing");
                var revision=journal.Revision;
                TransferRegion("copy");
                if(journal.Revision!=revision||rasterClipboard?.W!=150)throw new Exception("preview altered source");
                TransferRegion("paste");
            }
            var folderId=Guid.NewGuid();
            LayerSetting("folder",()=>Structure("folder",3,folderId));
            selector.EmitSignal(OptionButton.SignalName.ItemSelected,2);
            LayerSetting("attach",()=>Structure("attach",3,folderId));
            selector.EmitSignal(OptionButton.SignalName.ItemSelected,3);
            using(var scope=diagnostics.Use(diagnostics.Begin("command","folder_copy"))){
                TransferRegion("copy");TransferRegion("paste");
                if(selected!=3||paper.FolderId!=folderId||layers.Count!=5)throw new Exception("folder paste");
            }
            using(var scope=diagnostics.Use(diagnostics.Begin("command","comic"))){
                SetComicCreateMode(true);
                if(comicPage.Visible||!comicStrip.Visible)throw new Exception("comic tabs");
                SetComicCreateMode(false);
                var sample=new ComicGrid(1,1,10,5,5,2,true,0xff000000) {OutsideColor=0xff332211};
                var comicSample=sample.Create(80,80)??throw new Exception("comic color create");
                if(comicSample.At(0,0)!=sample.OutsideColor)throw new Exception("comic outside color");
                using(var stream=new MemoryStream()){
                    Paper.SaveWork(stream,new[]{comicSample},0);stream.Position=0;
                    var loaded=Paper.LoadWork(stream,out int version);
                    if(version!=21||loaded.layers[0].Frame?.OutsideColor!=sample.OutsideColor||
                        loaded.layers[0].ChangeFrame(false,0,0,0,0,false)<=0)throw new Exception("comic color roundtrip");
                }
                var previousDrawing=paper;
                comicX.Value=2;comicY.Value=3;comicWhite.SetPressedNoSignal(false);CreateGrid();
                ReturnAfterComic(previousDrawing);
                if(paper!=previousDrawing||shownOptions!="ブラシ")throw new Exception("comic return");
            }
            selector.EmitSignal(OptionButton.SignalName.ItemSelected,4);
            using(var scope=diagnostics.Use(diagnostics.Begin("command","comic_edit"))){
                if(ComicReturnLayer().Frame!=null)throw new Exception("comic return layer");
                FrameAction(false,0,0,0,0);
                if(paper.At(1,1)!=uint.MaxValue)throw new Exception("outside");
                FrameAction(false,0,0,0,0);
                StartComic(false,true);EditFrame(800,800,800,800);EditFrame(800,800,760,760);
                if(paper.At(260,500)==0||paper.At(300,500)!=0)throw new Exception("move");
                EditFrame(760,760,800,800);
                StartComic(false);EditFrame(280,700,2500,1300);
                if(paper.At(1400,1003)==0)throw new Exception("comic split");
                EditFrame(700,500,701,501);
                StartComic(true);EditFrame(900,500,900,500);
                if(paper.At(900,300)!=0)throw new Exception("comic remove");
                ClearLasso();
            }
            selector.EmitSignal(OptionButton.SignalName.ItemSelected,3);
            using(var scope=diagnostics.Use(diagnostics.Begin("command","test_adjustment"))){
                var fx=new RasterFilter(FilterKind.Invert);
                var adjusted=paper.AdjustFilter(fx,null,default);
                ReplaceEffect(adjusted,"filter "+fx.Encode());
            }
            using(var scope=diagnostics.Use(diagnostics.Begin("command","test_mask_erase_empty")))
                ChangeEffect("mask_restore",Paper.MaskCommand(new[]{new InkPoint(30,30,1,1)},true,30,128));
            using(var scope=diagnostics.Use(diagnostics.Begin("command","test_mask_brush"))){
                StartLasso();regionTool="mask_hide";lassoDragging=drawing=true;
                int indexMask=0;
                while(paper.Region!=null&&!paper.Region[indexMask])indexMask++;
                int mx=indexMask%paper.Width,my=indexMask/paper.Width;
                lassoPoints.Add(new(mx,my,1,1));lassoPoints.Add(new(mx+35,my+35,1,1));
                FinishLasso();ClearLasso();
                if(paper.HiddenPixels==null)throw new Exception("brush mask");
            }
            using(var scope=diagnostics.Use(diagnostics.Begin("command","test_mask")))ChangeEffect("hide_all");
            using(var scope=diagnostics.Use(diagnostics.Begin("command","test_restore")))ChangeEffect("remove_mask");
            if(paper.Adjustment==null||paper.HiddenPixels!=null)throw new Exception("effect stack");
            AddStackAdjustment();
            SetStackFilter(new RasterFilter(FilterKind.Gray));
            using(var scope=diagnostics!.Use(diagnostics.Begin("command","undo_adjustment")))History(false);
            using(var scope=diagnostics.Use(diagnostics.Begin("command","undo_add_adjustment")))History(false);
            diagnostics!.Highlight();
            diagnostics.Begin("export_start","current=True saved_work=False");
            long length=diagnostics.SnapshotLength().GetAwaiter().GetResult();
            var archive=LogBundle.Create(WorkRoot,workName,false,length);
            EndLog();
            using var zip=ZipFile.OpenRead(archive.Path);
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            var badWater=new RasterReplay();
            var badRoll=new RasterReplay();bool awaitingRoll=false,corrupted=false;
            var replay=new RasterReplay();var gapReplay=new RasterReplay();var missingTone=new RasterReplay();var wrongSelection=new RasterReplay();
            bool skip=true;
            while(reader.ReadLine() is string line){
                replay.Read(line);
                if(badWater.Problem!="brush_detail")badWater.Read(line.Replace(":sample3",":sample9"));
                if(!corrupted){
                    awaitingRoll|=line.Contains(" roll2");
                    string testLine=line;
                    if(awaitingRoll&&line.Contains("points64")){
                        using var json=System.Text.Json.JsonDocument.Parse(line);
                        var encoded=json.RootElement.GetProperty("data").GetString()!;
                        var bytes=Convert.FromBase64String(encoded);
                        for(int j=0;j+64<=bytes.Length;j+=64){
                            if(BitConverter.ToInt32(bytes,j+16)!=8)continue;
                            BitConverter.GetBytes(360f).CopyTo(bytes,j+56);
                            testLine=line.Replace(encoded,Convert.ToBase64String(bytes));
                            corrupted=true;break;
                        }
                    }
                    badRoll.Read(testLine);
                }
                wrongSelection.Read(line.Contains("select_apply_v4")?line.Replace("replace 4 ","replace 3 "):line);
                if(!line.Contains("tone_points"))missingTone.Read(line);
                if(skip && line.Contains("points64")){skip=false;continue;}
                gapReplay.Read(line);
            }
            if(badWater.Problem!="brush_detail")throw new Exception("water version "+badWater.Problem);
            if(!corrupted||badRoll.Problem!="material_roll_angle")throw new Exception("roll validation "+badRoll.Problem);
            if(wrongSelection.Ready||wrongSelection.Problem!="selection_count")throw new Exception("selection validation "+wrongSelection.Problem);
            if(missingTone.Ready||missingTone.Problem!="sequence")throw new Exception("missing tone "+missingTone.Problem);
            if(!replay.Ready || replay.Tones!=1||replay.Strokes!=20 || gapReplay.Ready || gapReplay.Problem!="sequence")
                throw new Exception($"replay {replay.Problem} {replay.Strokes} gap={gapReplay.Problem}");
            if(replay.Cuts!=1||replay.Pastes!=3||replay.Layers.Count!=6||replay.Selected!=3||replay.Canvas.Pixels.Count!=paper.Pixels.Count||replay.Canvas.Pixels.Count==0)throw new Exception("paste missing");
            for(int i=1;i<layers.Count;i++){
                if(layers[i].Pixels.Count!=replay.Layers[i].Pixels.Count||layers[i].FolderId!=replay.Layers[i].FolderId)throw new Exception("paste structure");
                foreach(var (k,data) in layers[i].Pixels)
                    if(!data.AsSpan().SequenceEqual(replay.Layers[i].Pixels[k]))throw new Exception("paste mismatch");
            }
            var copy=replay.Layers[0];
            if(copy.Pixels.Count!=original.Pixels.Count || copy.Paths.Count!=original.Paths.Count || copy.Pixels.Count==0)throw new Exception("size");
            foreach(var (key,pixels) in original.Pixels)
                if(!pixels.AsSpan().SequenceEqual(copy.Pixels[key]))throw new Exception("pixel mismatch");
            GD.Print("S3V12R replay PASS strokes=20 tiles=",copy.Pixels.Count," ",archive.Path);
            GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
