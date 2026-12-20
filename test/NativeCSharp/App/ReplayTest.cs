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
            foreach(var tool in new[]{Tip.Round,Tip.Square,Tip.Marker,Tip.Eraser,Tip.Marker,Tip.Airbrush}){
                markerPressure.ButtonPressed=index==4;
                squareAlpha.ButtonPressed=index==1;squareSpacing.Value=43;
                tip=tool;
                var pos=View.GetCenter()+new Vector2(0,index++);
                _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=pos,Pressed=true});
                for(int i=1;i<=8;i++)_Input(new InputEventMouseMotion{Position=pos+new Vector2(i*3,i%3),Pressure=.1f*i});
                  if(tool==Tip.Airbrush){using var trace=diagnostics?.Use(strokeOp);Stroke(last,lastRadius,lastAirPressure);Stroke(last,lastRadius,lastAirPressure);}
                _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=pos,Pressed=false});
            }
            diagnostics!.Highlight();
            diagnostics.Begin("export_start","current=True saved_work=False");
            long length=diagnostics.SnapshotLength().GetAwaiter().GetResult();
            var archive=LogBundle.Create(WorkRoot,workName,false,length);
            EndLog();
            using var zip=ZipFile.OpenRead(archive.Path);
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            var replay=new RasterReplay();var gapReplay=new RasterReplay();
            bool skip=true;
            while(reader.ReadLine() is string line){
                replay.Read(line);
                if(skip && line.Contains("points64")){skip=false;continue;}
                gapReplay.Read(line);
            }
            if(!replay.Ready || replay.Strokes!=6 || gapReplay.Ready || gapReplay.Problem!="sequence")
                throw new Exception($"replay {replay.Problem} {replay.Strokes} gap={gapReplay.Problem}");
            var copy=replay.Canvas;
            if(copy.Pixels.Count!=paper.Pixels.Count || copy.Paths.Count!=paper.Paths.Count || copy.Pixels.Count==0)throw new Exception("size");
            foreach(var (key,pixels) in paper.Pixels)
                if(!pixels.AsSpan().SequenceEqual(copy.Pixels[key]))throw new Exception("pixel mismatch");
            GD.Print("S3V12R replay PASS strokes=6 tiles=",copy.Pixels.Count," ",archive.Path);
            GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
