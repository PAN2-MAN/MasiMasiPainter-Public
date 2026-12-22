using Godot;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestVectorReplay()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            void Press(string title){
                foreach(var node in FindChildren("*","Button",true,false))
                    if(node is Button b && b.Text==title){b.EmitSignal(BaseButton.SignalName.Pressed);return;}
                throw new Exception(title);
            }
            void Paint(Tip tool,SymmetryMode mode,int row,bool dot=false){
                tip=tool;symmetryMode=mode;spin.Value=34+row*4;angle.Value=27;
                var p=Origin+new Vector2(1300,900+row*200)*CanvasScale;
                _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=p,Pressed=true});
                if(!dot)for(int i=1;i<=7;i++)
                    _Input(new InputEventMouseMotion{Position=p+new Vector2(i*6,i%3),Pressure=.12f*i});
                _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=p,Pressed=false});
            }
            void Compare(RasterReplay replay,int strokes){
                if(!replay.Ready || replay.VectorStrokes!=strokes || !replay.Canvas.IsVector || replay.Selected!=1 ||
                    replay.Layers[0].Pixels.Count!=0)throw new Exception("replay "+replay.Problem);
                var copy=replay.Canvas;
                if(copy.GroupId!=paper.GroupId || copy.Shapes.Count!=paper.Shapes.Count || copy.Pixels.Count!=paper.Pixels.Count)
                    throw new Exception("layer");
                for(int i=0;i<copy.Shapes.Count;i++){
                    var a=copy.Shapes[i];var b=paper.Shapes[i];
                    if(a.Id!=b.Id || a.Style!=b.Style || !a.Points.SequenceEqual(b.Points))throw new Exception("geometry "+i);
                }
                foreach(var (k,data) in paper.Pixels)
                    if(!data.AsSpan().SequenceEqual(copy.Pixels[k]))throw new Exception("pixels");
            }
            Press("＋ベクター");
            alpha.Value=70;pressure.ButtonPressed=true;
            squareSpacing.Value=43;squareAlpha.ButtonPressed=true;
            Paint(Tip.Round,SymmetryMode.Off,0);
            Response.AlphaPressure.Enabled=true;Response.AlphaSpeed.Enabled=true;
            Response.AlphaSpeed.Set(new[]{new CurvePoint(0,100),new CurvePoint(100,35)});
            Paint(Tip.Square,SymmetryMode.Vertical,1);
            tip=Tip.Marker;DetailProfile.MarkerRollSync=true;
            foreach(float testAngle in new[]{0f,90f,360f}){
                var probe=new Paper(true,100,100);
                probe.StartVector(new(255,255,Tip.MarkerPressure,20,0));
                probe.ExtendVector(new(50,50,10,1){MarkerRoll=testAngle});probe.FinishVector();
                using var bytes=new MemoryStream();Paper.SaveWork(bytes,new[]{probe},0);bytes.Position=0;
                try{
                    var copy=Paper.LoadWork(bytes,out int format).layers[0];
                    if(testAngle==360||(testAngle==0?format>=20:format!=20)||copy.Shapes[0].Points[0].MarkerRoll!=testAngle)
                        throw new Exception("marker format");
                }catch(InvalidDataException)when(testAngle==360){}
            }
            int step=0;rollFixture=()=> (350+step++*25)%360;
            Paint(Tip.Marker,SymmetryMode.Horizontal,2);
            rollFixture=null;DetailProfile.MarkerRollSync=false;
            if(!paper.Shapes.Any(s=>s.Points.Any(p=>p.MarkerRoll!=0)))throw new Exception("missing vector roll");
            using(var stream=new MemoryStream()){
                Paper.SaveWork(stream,new[]{paper},0);stream.Position=0;
                var loaded=Paper.LoadWork(stream,out int version).layers[0];
                if(version!=20||!paper.Shapes.SelectMany(s=>s.Points).SequenceEqual(loaded.Shapes.SelectMany(s=>s.Points)))
                    throw new Exception("roll roundtrip");
                foreach(var (key,data) in paper.Pixels)
                    if(!data.AsSpan().SequenceEqual(loaded.Pixels[key]))throw new Exception("roll saved pixels");
            }
            Paint(Tip.RoundBrush,SymmetryMode.Four,3);
            Response.AlphaPressure.Enabled=Response.AlphaSpeed.Enabled=false;
            if(paper.Shapes.Count!=9 || paper.Shapes[0].Points[0].Radius==paper.Shapes[0].Points[^1].Radius)throw new Exception("pressure");
            Press("取り消し");Press("やり直し");
            selector.EmitSignal(OptionButton.SignalName.ItemSelected,0);
            selector.EmitSignal(OptionButton.SignalName.ItemSelected,1);
            SaveWorkFile(false);
            var initial=Export(false);
            using(var zip=ZipFile.OpenRead(initial.Path)){
                using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
                var replay=new RasterReplay(zip);
                var altered=new RasterReplay(zip);
                var missing=new RasterReplay(zip);
                while(reader.ReadLine() is string row){
                    replay.Read(row);
                    altered.Read(row.Contains("vector_commit_v1")?System.Text.RegularExpressions.Regex.Replace(row,@"(?<=[a-f0-9]{32}):\d+:",":0:"):row);
                    missing.Read(row.Replace("vector_commit_v1","removed"));
                    if(replay.Problem!="")throw new Exception(replay.Problem+" "+row[..Math.Min(row.Length,190)]);
                }
                Compare(replay,4);
                if(altered.Problem!="vector_geometry" || missing.Problem!="missing_vector_commit")throw new Exception("invalid commit accepted");
            }
            OpenWork(Path.Combine(WorkFolder,workName+".mmp"));
            Paint(Tip.Round,SymmetryMode.Off,4,true);
            if(paper.Shapes.Count!=10 || paper.Shapes[^1].Points.Count!=1)throw new Exception("dot");
            var bundle=Export(true);
            EndLog();
            using var archive=ZipFile.OpenRead(bundle.Path);
            using var lines=new StreamReader(archive.GetEntry(workName+".jsonl")!.Open());
            RasterReplay? current=null;
            while(lines.ReadLine() is string line){
                using var doc=JsonDocument.Parse(line);
                var session=doc.RootElement.GetProperty("session").GetString();
                if(current==null || session!=current.Session)current=new(archive);
                current.Read(line);
                if(current.Problem!="")throw new Exception("reload "+current.Problem);
            }
            Compare(current!,1);
            GD.Print("S3V12R vector replay PASS shapes=",paper.Shapes.Count," ",bundle.Path);
            GetTree().Quit();
            ExportSummary Export(bool bases){
                using var scope=diagnostics!.Use(diagnostics.Begin("export_start",$"current=True saved_work=False bases={bases} lost=0"));
                var result=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult(),bases);
                diagnostics.Write("export_end",0,"saved");
                return result;
            }
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
