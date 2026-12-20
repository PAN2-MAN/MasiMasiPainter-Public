using Godot;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestVectorFillReplay()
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
            Box(200,14);Box(50,0);
            if(paper.At(2500,2300)!=0 || paper.At(2460,2300)==0)throw new Exception("opening");
            bucket=true;ink.Color=Colors.Red;protectEdge.ButtonPressed=true;
            splitPaint.ButtonPressed=false;transparentPaint.ButtonPressed=false;
            var seed=Pos(2370,2500);
            void Tap(bool pre,bool cancel=false){
                early.ButtonPressed=pre;
                ulong t=Time.GetTicksMsec();
                Contact(new InputEventScreenTouch{Index=2,Position=seed,Pressed=true},t);
                Contact(new InputEventScreenTouch{Index=2,Position=seed,Pressed=false},t);
                if(!waiting || (vectorAnalysis!=null)!=pre)throw new Exception("route");
                if(cancel){CancelTap("probe");return;}
                ConfirmTap();FinishConfirmed();
            }
            void Click(){Mouse(seed,true);Mouse(seed,false);}
            gap.Select(0);Click();
            if(paper.FillOutcome!="edge_protection" || paper.Shapes.Count!=2)throw new Exception("edge protection");
            gap.Select(3);Tap(true,true);
            if(paper.Shapes.Count!=2)throw new Exception("cancel");
            Tap(true);
            if(paper.Shapes.Count!=3 || paper.Shapes[0].Rings.Count!=2 || paper.At(2370,2500)!=Colors.Red.ToAbgr32() ||
                paper.At(2500,2500)!=0 || paper.At(2500,2200)!=0 || paper.At(2500,2300)==0)throw new Exception("gap or hole");
            Press("取り消し");Press("やり直し");
            alpha.Value=0;Click();
            if(paper.FillOutcome!="zero_opacity")throw new Exception("zero");
            alpha.Value=100;ink.Color=Colors.Blue;splitPaint.ButtonPressed=true;Tap(false);
            if(paper.At(2370,2500)!=Colors.Blue.ToAbgr32())throw new Exception("split");
            transparentPaint.ButtonPressed=true;Click();
            if(paper.At(2370,2500)!=0)throw new Exception("erase");
            Press("取り消し");
            RenderingServer.ForceDraw();
            diagnostics!.Begin("export_start","current=True saved_work=False lost=0");
            var bundle=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult());
            EndLog();
            using var zip=ZipFile.OpenRead(bundle.Path);
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            var replay=new RasterReplay(zip);
            var missing=new RasterReplay(zip);
            var altered=new RasterReplay(zip);
            var wrongArea=new RasterReplay(zip);
            while(reader.ReadLine() is string line){
                replay.Read(line);
                if(replay.Problem!="")throw new Exception(replay.Problem+" "+line[..Math.Min(line.Length,210)]);
                missing.Read(line.Replace("vector_fill_end","omitted_end"));
                altered.Read(line.Contains("vector_fill_end")?line.Replace("3:","4:"):line);
                wrongArea.Read(line.Replace("reason=area_found area=","reason=area_found area=9"));
                if(line.Contains("vector_fill_end") && replay.Fills==1 && (replay.Canvas.Shapes[0].Rings.Count!=2 ||
                    replay.Canvas.At(2370,2500)!=Colors.Red.ToAbgr32() || replay.Canvas.At(2500,2500)!=0))throw new Exception("early geometry");
            }
            if(missing.Problem!="vector_fill_incomplete" || !replay.Ready || replay.VectorFills!=5 || replay.UnchangedFills!=2 || altered.Problem!="vector_fill_geometry" ||
                wrongArea.Problem!="fill_result_mismatch")throw new Exception($"verification {replay.VectorFills} {altered.Problem} {wrongArea.Problem}");
            var copy=replay.Canvas;
            if(copy.Shapes.Count!=paper.Shapes.Count || copy.Pixels.Count!=paper.Pixels.Count)throw new Exception("size");
            for(int i=0;i<copy.Shapes.Count;i++){
                var a=copy.Shapes[i];var b=paper.Shapes[i];
                if(a.Id!=b.Id || a.Style!=b.Style || !a.Points.SequenceEqual(b.Points) || !a.Rings.SequenceEqual(b.Rings))
                    throw new Exception("geometry");
            }
            foreach(var (k,data) in paper.Pixels)
                if(!data.AsSpan().SequenceEqual(copy.Pixels[k]))throw new Exception("pixels");
            GD.Print("S3V12R vector fill PASS ",bundle.Path);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
