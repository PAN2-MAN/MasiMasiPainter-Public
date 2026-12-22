using Godot;
using System;
using System.IO;
using System.IO.Compression;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestMultiFill(bool properties)
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            void Add(){
                foreach(var node in FindChildren("*","Button",true,false))
                    if(node is Button b && b.Text=="＋通常"){b.EmitSignal(BaseButton.SignalName.Pressed);return;}
                throw new Exception("missing add");
            }
            void Select(int i){
                selector.Select(i);
                selector.EmitSignal(OptionButton.SignalName.ItemSelected,i);
                if(selected!=i)throw new Exception("selection");
            }
            Vector2 Pos(float x,float y)=>Origin+new Vector2(x,y)*CanvasScale;
            var center=Pos(2500,2500);
            void ButtonAt(Vector2 p,bool down)=>_Input(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=down});
            spin.Value=12;gap.Select(3);Add();
            var inkLayer=paper;
            ButtonAt(Pos(2514,2300),true);
            foreach(var pt in new[]{Pos(2700,2300),Pos(2700,2700),Pos(2300,2700),Pos(2300,2300),Pos(2486,2300)})
                _Input(new InputEventMouseMotion{Position=pt,Pressure=1});
            ButtonAt(Pos(2486,2300),false);
            var line=new System.Collections.Generic.Dictionary<(int,int),uint[]>();
            foreach(var (k,data) in inkLayer.Pixels)line[k]=(uint[])data.Clone();
            if(inkLayer.At(2500,2300)!=0 || inkLayer.At(2460,2300)==0)throw new Exception("gap");
            if(properties){
                layerAlpha.Value=45;layerLocked.ButtonPressed=true;
                long rev=journal.Revision;
                ButtonAt(center,true);ButtonAt(center,false);
                if(journal.Revision!=rev || !paper.Locked || paper.LayerOpacity!=.45f)throw new Exception("locked stroke");
            }
            Select(0);bucket=true;all.ButtonPressed=true;early.ButtonPressed=true;ink.Color=Colors.Red;
            var paint=paper;
            ulong now=Time.GetTicksMsec();
            Contact(new InputEventScreenTouch{Index=1,Pressed=true,Position=center},now);
            Contact(new InputEventScreenTouch{Index=1,Pressed=false,Position=center},now);
            if(analysis==null)throw new Exception("missing analysis");
            ConfirmTap();FinishConfirmed();
            if(paint.At(2500,2500)!=Colors.Red.ToAbgr32() || paint.At(2500,2300)==0 || paint.At(2500,2250)!=0)
                throw new Exception($"all reference center={paint.At(2500,2500):X8} gap={paint.At(2500,2300):X8} outside={paint.At(2500,2250):X8} outcome={paint.FillOutcome}");
            Add();
            if(layers.Count!=3 || layers[2]!=inkLayer || selected!=1)throw new Exception("insert");
            if(properties){
                Select(2);layerLocked.ButtonPressed=false;layerVisible.ButtonPressed=false;
                long rev=journal.Revision;
                ButtonAt(center,true);ButtonAt(center,false);
                if(journal.Revision!=rev || paper.Visible)throw new Exception("hidden bucket");
                Select(0);layerVisible.ButtonPressed=false;
                Select(1);
            }
            all.ButtonPressed=properties;ink.Color=Colors.Blue;bucket=true;
            ButtonAt(center,true);ButtonAt(center,false);
            if(paper.At(0,0)!=Colors.Blue.ToAbgr32() || paper.At(4999,4999)!=Colors.Blue.ToAbgr32() ||
                paint.At(2500,2500)!=Colors.Red.ToAbgr32() || paint.At(0,0)!=0)throw new Exception("local reference");
            Select(2);
            if(properties)layerVisible.ButtonPressed=true;
            if(paper!=inkLayer || line.Count!=paper.Pixels.Count)throw new Exception("ink target");
            foreach(var (key,data) in line)if(!data.AsSpan().SequenceEqual(paper.Pixels[key]))throw new Exception("ink changed");
            RenderingServer.ForceDraw();
            diagnostics!.Begin("export_start","current=True saved_work=False lost=0");
            var archive=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult());
            EndLog();
            using var zip=ZipFile.OpenRead(archive.Path);
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            var replay=new RasterReplay();
            while(reader.ReadLine() is string row)replay.Read(row);
            if(!replay.Ready || replay.Strokes!=1 || replay.Fills!=2 || replay.Layers.Count!=3 || replay.Selected!=2)
                throw new Exception($"replay {replay.Problem} strokes={replay.Strokes} fills={replay.Fills}");
            if(properties && (replay.PropertyChanges!=6 || replay.Refusals!=2))throw new Exception("missing property or rejection");
            for(int i=0;i<3;i++){
                var source=layers[i];var actual=replay.Layers[i];
                if(source.Visible!=actual.Visible || source.Locked!=actual.Locked || source.LayerOpacity!=actual.LayerOpacity)
                    throw new Exception("property mismatch "+i);
                if(source.GroupId!=actual.GroupId || source.Pixels.Count!=actual.Pixels.Count || source.Paths.Count!=actual.Paths.Count)
                    throw new Exception("layer mismatch "+i);
                foreach(var (key,data) in source.Pixels)
                    if(!data.AsSpan().SequenceEqual(actual.Pixels[key]))throw new Exception("pixel mismatch "+i);
            }
            GD.Print("S3V12R multifill PASS properties=",properties," ",archive.Path);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
