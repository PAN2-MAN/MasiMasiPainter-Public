using Godot;
using System;
using System.IO;
using System.IO.Compression;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private async void TestFillReplay(bool full)
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            Vector2 Pos(float x,float y)=>Origin+new Vector2(x,y)*CanvasScale;
            var center=Pos(2500,2500);
            void Button(Vector2 p,bool down)=>_Input(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=down});
            void Click(){Button(center,true);Button(center,false);}
            if(all.ButtonPressed)throw new System.Exception("all layers default");
            gap.Select(3);all.ButtonPressed=true;vector.ButtonPressed=false;
            if(full){
                bucket=true;Click();
                if(paper.At(0,0)==0 || paper.At(4999,4999)==0)throw new Exception("blank fill");
            }else{
                spin.Value=12;
                Button(Pos(2514,2300),true);
                foreach(var pt in new[]{Pos(2700,2300),Pos(2700,2700),Pos(2300,2700),Pos(2300,2300),Pos(2486,2300)})
                    _Input(new InputEventMouseMotion{Position=pt,Pressure=1});
                Button(Pos(2486,2300),false);
                if(paper.At(2500,2300)!=0 || paper.At(2460,2300)==0)throw new Exception("missing gap");
                bucket=true;ink.Color=Colors.Red;
                void Tap(bool precompute){
                    early.ButtonPressed=precompute;
                    ulong now=Time.GetTicksMsec();
                    Contact(new InputEventScreenTouch{Index=5,Pressed=true,Position=center},now);
                    Contact(new InputEventScreenTouch{Index=5,Pressed=false,Position=center},now);
                    if(!waiting || (analysis!=null)!=precompute)throw new Exception("tap route");
                    ConfirmTap();FinishConfirmed();
                }
                ulong stamp=Time.GetTicksMsec();
                Contact(new InputEventScreenTouch{Index=5,Pressed=true,Position=center},stamp);
                Contact(new InputEventScreenTouch{Index=5,Pressed=false,Position=center},stamp);
                long original=journal.Revision;
                gap.Select(0);ConfirmTap();FinishConfirmed();
                if(journal.Revision!=original || waiting || confirmed || paper.At(2500,2500)!=0)throw new Exception("stale tap");
                gap.Select(3);
                stamp=Time.GetTicksMsec();
                Contact(new InputEventScreenTouch{Index=5,Pressed=true,Position=center},stamp);
                Contact(new InputEventScreenTouch{Index=5,Pressed=false,Position=center},stamp);
                while(waiting || confirmed){
                    if(Time.GetTicksMsec()-stamp>5000)throw new Exception("tap timeout");
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                }
                if(decision<stamp+Double)throw new Exception("premature tap");
                RenderingServer.ForceDraw();
                if(paper.At(2500,2500)!=Colors.Red.ToAbgr32() || paper.At(2500,2300)==0 || paper.At(2499,2200)!=0)
                    throw new Exception("gap fill");
                long rev=journal.Revision;
                all.ButtonPressed=false;Tap(false);
                if(journal.Revision!=rev || paper.FillOutcome!="same_pixels")throw new Exception("repeat");
                alpha.Value=0;Click();
                if(journal.Revision!=rev || paper.FillOutcome!="zero_opacity")throw new Exception("opacity");
            }
            RenderingServer.ForceDraw();
            diagnostics!.Begin("export_start","current=True saved_work=False lost=0");
            var archive=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult());
            EndLog();
            using var zip=ZipFile.OpenRead(archive.Path);
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            var replay=new RasterReplay();
            bool fullCount=false;
            long canceled=0;
            bool rejected=false;
            var pending=new System.Collections.Generic.HashSet<long>();
            while(reader.ReadLine() is string line){
                using var doc=System.Text.Json.JsonDocument.Parse(line);
                var row=doc.RootElement;
                long id=row.GetProperty("op").GetInt64();
                string? kind=row.GetProperty("event").GetString();
                if(kind=="tap_cancel" && line.Contains("stale_fill_input"))canceled=id;
                if(kind=="result" && id==canceled && line.Contains("rejected reason=stale_fill_input"))rejected=true;
                if(kind=="bucket_ready" && (id==0 || id==canceled || !pending.Add(id)))throw new Exception("ready owner");
                if(kind=="bucket_phases" && !pending.Remove(id))throw new Exception("frame owner");
                if(line.Contains("pixels=25000000 "))fullCount=true;
                replay.Read(line);
            }
            if(pending.Count!=0 || (!full && (!rejected || canceled==0)))throw new Exception("fill outcome tracking");
            if(!replay.Ready || replay.Fills!=(full?1:3) || replay.UnchangedFills!=(full?0:2) || fullCount!=full)
                throw new Exception($"replay {replay.Problem} fills={replay.Fills} unchanged={replay.UnchangedFills} full={fullCount}");
            if(replay.Canvas.Pixels.Count!=paper.Pixels.Count)throw new Exception("tile count");
            foreach(var (key,pixels) in paper.Pixels)
                if(!pixels.AsSpan().SequenceEqual(replay.Canvas.Pixels[key]))throw new Exception("pixel mismatch");
            GD.Print("S3V12R fill PASS full=",full," fills=",replay.Fills," ",archive.Path);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
