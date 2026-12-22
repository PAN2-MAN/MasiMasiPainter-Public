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
    private void TestVectorCutReplay()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            void Press(string title){
                foreach(var node in FindChildren("*","Button",true,false))
                    if(node is Button b && b.Text==title){b.EmitSignal(BaseButton.SignalName.Pressed);return;}
                throw new Exception(title);
            }
            Press("＋ベクター");spin.Value=12;
            Vector2 Pos(int x,int y)=>Origin+new Vector2(x,y)*CanvasScale;
            void Mouse(Vector2 p,bool down)=>_Input(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=down});
            void Box(int size,int opening){
                var a=2500-size;var b=2500+size;
                Mouse(Pos(2500+opening,a),true);
                foreach(var p in new[]{Pos(b,a),Pos(b,b),Pos(a,b),Pos(a,a),Pos(2500-opening,a)})
                    _Input(new InputEventMouseMotion{Position=p,Pressure=1});
                Mouse(Pos(2500-opening,a),false);
            }
            Box(200,0);Box(50,0);
            bucket=true;ink.Color=Colors.Red;protectEdge.ButtonPressed=true;gap.Select(0);
            Mouse(Pos(2370,2500),true);Mouse(Pos(2370,2500),false);
            RenderingServer.ForceDraw();
            var red=Colors.Red.ToAbgr32();
            void CheckParts(int n){
                var fills=paper.Shapes.Where(s=>s.IsFill).ToArray();
                if(fills.Length!=n || fills.Count(s=>s.Rings.Count==2)!=1 ||
                    paper.Shapes.Select(s=>s.Id).Distinct().Count()!=paper.Shapes.Count ||
                    paper.At(2500,2500)!=0 || paper.At(2350,2500)!=red || paper.At(2650,2500)!=red ||
                    paper.At(2400,2500)!=(n>=2?0u:red) || paper.At(2600,2500)!=(n>=3?0u:red))
                    throw new Exception("parts "+n+" actual "+fills.Length);
            }
            void Cut(int x){
                bucket=false;tip=Tip.Eraser;spin.Value=24;
                Mouse(Pos(x,2200),true);
                _Input(new InputEventMouseMotion{Position=Pos(x,2800),Pressure=1});
                Mouse(Pos(x,2800),false);
            }
            void Verify(RasterReplay replay,int fills,int strokes){
                if(!replay.Ready || replay.VectorFills!=fills || replay.VectorStrokes!=strokes ||
                    replay.VectorErases!=1 || replay.UnchangedErases!=0 || replay.Undos!=1 || replay.Redos!=1)
                    throw new Exception("replay "+replay.Problem);
                var copy=replay.Canvas;
                if(copy.GroupId!=paper.GroupId || copy.Shapes.Count!=paper.Shapes.Count || copy.Pixels.Count!=paper.Pixels.Count)
                    throw new Exception("layer");
                for(int i=0;i<copy.Shapes.Count;i++){
                    var a=copy.Shapes[i];var b=paper.Shapes[i];
                    if(a.Id!=b.Id || a.Style!=b.Style || !a.Points.SequenceEqual(b.Points) || !a.Rings.SequenceEqual(b.Rings))
                        throw new Exception("geometry "+i);
                }
                foreach(var (k,data) in paper.Pixels)
                    if(!data.AsSpan().SequenceEqual(copy.Pixels[k]))throw new Exception("pixels");
            }
            void Cycle(int x,int n){
                CheckParts(n-1);var before=VectorFillTrace.Geometry(paper,true);
                Cut(x);CheckParts(n);var after=VectorFillTrace.Geometry(paper,true);
                Press("取り消し");CheckParts(n-1);
                if(before!=VectorFillTrace.Geometry(paper,true))throw new Exception("undo");
                Press("やり直し");CheckParts(n);
                if(after!=VectorFillTrace.Geometry(paper,true))throw new Exception("redo");
            }
            Cycle(2400,2);
            var saved=VectorFillTrace.Geometry(paper,true);
            SaveWorkFile(false);
            var initial=Export(false);
            using(var zip=ZipFile.OpenRead(initial.Path)){
                using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
                var replay=new RasterReplay(zip);var missing=new RasterReplay(zip);
                while(reader.ReadLine() is string row){
                    replay.Read(row);
                    if(row.Contains("erase_end_v1")){
                        using var json=JsonDocument.Parse(row);
                        var detail=json.RootElement.GetProperty("detail").GetString()!;
                        row=row.Replace(detail,detail[..(detail.IndexOf(' ')+1)]);
                    }
                    missing.Read(row);
                }
                Verify(replay,1,3);
                if(missing.Problem!="missing_erase_id")throw new Exception("missing ID "+missing.Problem);
            }
            OpenWork(Path.Combine(WorkFolder,workName+".mmp"));
            if(saved!=VectorFillTrace.Geometry(paper,true))throw new Exception("reload geometry");
            Cycle(2600,3);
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
            Verify(current!,0,1);
            GD.Print("S3V12R vector cut PASS shapes=",paper.Shapes.Count," ",bundle.Path);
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
