using Godot;
using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestBaseReplay()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            void Dot(int x){
                foreach(bool down in new[]{true,false})
                    _Input(new InputEventMouseButton{Position=Origin+new Vector2(x,2500)*CanvasScale,ButtonIndex=MouseButton.Left,Pressed=down});
            }
            void Click(string name){
                foreach(var node in FindChildren("*","Button",true,false))
                    if(node is Button b && b.Text==name){b.EmitSignal(BaseButton.SignalName.Pressed);return;}
                throw new Exception(name);
            }
            spin.Value=100;Dot(1000);Click("＋通常");ink.Color=Colors.Red;Dot(2000);
            SaveWorkFile(false);
            string file=Path.Combine(WorkFolder,workName+".mmp");
            OpenWork(file);Click("取り消し");ink.Color=Colors.Green;Dot(3000);
            OpenWork(file);
            if(paper.At(3000,2500)!=0 || journal.UndoCount!=0 || selected!=1)throw new Exception("reopen");
            ink.Color=Colors.Blue;Dot(4000);Click("取り消し");Click("やり直し");
            SaveWorkFile(false);SaveWorkFile(false);
            StartRegion("通常選択");regionShape.Selected=0;
            using(diagnostics!.Use(diagnostics.Begin("attempt","lasso")))
                SetRegion("replace",new(){new(100,100,1,1),new(180,100,1,1),new(100,180,1,1)});
            using(diagnostics.Use(diagnostics.Begin("attempt","selection_fill")))PaintSelection(false);
            if((paper.At(139,140)>>24) is 0 or 255)throw new Exception("lasso edge");
            regionShape.Selected=6;regionAngle.Value=23;
            if(!PrepareGrid())throw new Exception("grid");
            using(diagnostics.Use(diagnostics.Begin("attempt","preview_copy")))TransferRegion("copy");
            ApplyGrid();
            using(diagnostics.Use(diagnostics.Begin("attempt","paste")))TransferRegion("paste",200,0);
            if(selected!=2||paper.At(330,130)==0)throw new Exception("paste AA");
            regionShape.Selected=0;
            using(diagnostics.Use(diagnostics.Begin("attempt","lasso")))
                SetRegion("replace",new(){new(300,100,1,1),new(380,100,1,1),new(300,180,1,1)});
            using(diagnostics.Use(diagnostics.Begin("attempt","move")))TransferRegion("move",128,0);
            if(paper.At(458,130)==0)throw new Exception("move AA");
            var copies=Directory.GetFiles(ReplayBase.Folder(WorkRoot,workName),"*.mmp");
            if(copies.Length!=1)throw new Exception("snapshot reuse");
            diagnostics!.Begin("export_start","current=True saved_work=True bases=True lost=0");
            long length=diagnostics.SnapshotLength().GetAwaiter().GetResult();
            var bundle=LogBundle.Create(WorkRoot,workName,true,length,true);
            var plain=LogBundle.Create(WorkRoot,workName,false,length);
            EndLog();
            using var zip=ZipFile.OpenRead(bundle.Path);
            using var logs=ZipFile.OpenRead(plain.Path);
            if(logs.Entries.Count!=2 || zip.Entries.Count!=4)throw new Exception("privacy");
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            int session=0;
            RasterReplay? replay=null,without=null;
            void Check(){
                if(replay==null)return;
                if(!replay.Ready || replay.Layers.Count!=(session==3?3:2) || replay.Selected!=(session==3?2:1) ||
                    replay.Layers[1].At(2000,2500)!=Colors.Red.ToAbgr32() ||
                    replay.Layers[1].At(3000,2500)!=(session==2?Colors.Green.ToAbgr32():0) ||
                    replay.Layers[1].At(4000,2500)!=(session==3?Colors.Blue.ToAbgr32():0))
                    throw new Exception("session "+session+" "+replay.Problem);
                if(session>1 && without!.Problem!="snapshot_required")throw new Exception("missing base");
            }
            while(reader.ReadLine() is string line){
                using var doc=JsonDocument.Parse(line);
                var row=doc.RootElement;
                string? id=row.GetProperty("session").GetString();
                if(replay==null || replay.Session!=id){
                    Check();session++;replay=new(zip);without=new(logs);
                }
                replay.Read(line);without!.Read(line);
                if(replay.Problem!="")throw new Exception(replay.Problem+" "+line[..Math.Min(line.Length,200)]);
                if(row.GetProperty("event").GetString()=="replay_base")
                    GD.Print("base ",row.GetProperty("detail").GetString()," ms=",row.GetProperty("duration_ms").GetDouble());
            }
            Check();
            if(session!=3)throw new Exception("sessions");
            for(int i=0;i<layers.Count;i++){
                var actual=replay!.Layers[i];
                if(actual.Pixels.Count!=layers[i].Pixels.Count)throw new Exception("tiles");
                foreach(var (key,pixels) in layers[i].Pixels)
                    if(!pixels.AsSpan().SequenceEqual(actual.Pixels[key]))throw new Exception("pixels");
            }
            GD.Print("S3V12R base PASS sessions=3 bytes=",new FileInfo(copies[0]).Length," ",bundle.Path);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
