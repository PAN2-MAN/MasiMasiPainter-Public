using Godot;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestVectorEraseReplay()
    {
        try{
            // Intersection detection must not turn a surviving stroke into
            // hundreds of synthetic brush inputs.
            var geometry=new Paper(true);
            var style=new InkStyle(0xff000000,255,Tip.MediRound,12,0,
                new RoundPenSettings(10,true,3,0,20,true));
            geometry.StartVector(style);
            for(int i=0;i<=10;i++)geometry.ExtendVector(new InkPoint(100+i*20,100,6,.7f){SampleClock=1400,ResponseAlpha=.7f});
            geometry.FinishVector();
            var original=geometry.Shapes[0];
            geometry.EraseVector(new[]{new InkPoint(200,100,3,1)});
            if(geometry.Shapes.Count!=2||
                geometry.Shapes.Any(s=>s.Points.Count>original.Points.Count+2)||
                !geometry.Shapes[0].Points.Contains(original.Points[2])||
                !geometry.Shapes[1].Points.Contains(original.Points[8]))
                throw new Exception("partial erase preserved samples");
            geometry=new Paper(true);
            geometry.StartVector(style);
            for(int i=0;i<=10;i++)geometry.ExtendVector(new InkPoint(100+i*20,100,6,.7f){SampleClock=1400,ResponseAlpha=.7f});
            geometry.FinishVector();
            geometry.EraseLineGesture(new[]{new InkPoint(200,100,3,1)},LineEraseMode.ToIntersection);
            // With no crossings, the entire stroke is removed.
            if(geometry.Shapes.Count!=0)throw new Exception("uncrossed stroke");
            geometry.StartVector(style);
            for(int i=0;i<=10;i++)geometry.ExtendVector(new InkPoint(100+i*20,100,6,.7f){SampleClock=1400,ResponseAlpha=.7f});
            geometry.FinishVector();
            geometry.StartVector(new InkStyle(0xff000000,255,Tip.Round,2,0));
            geometry.ExtendVector(new(160,60,1,1));geometry.ExtendVector(new(160,140,1,1));geometry.FinishVector();
            geometry.EraseToCenterIntersection(new[]{new InkPoint(240,100,2,1)});
            if(geometry.Shapes.Count!=2||geometry.Shapes[0].Points.Count>original.Points.Count+2)
                throw new Exception("preserved samples");
            if(Math.Abs(geometry.Shapes[0].Points[^1].X-160)>.001f)
                throw new Exception("centerline intersection");
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            void Press(string title){
                foreach(var node in FindChildren("*","Button",true,false))
                    if(node is Button b && b.Text==title){b.EmitSignal(BaseButton.SignalName.Pressed);return;}
                throw new Exception(title);
            }
            Press("⌘追加");spin.Value=12;
            Vector2 Pos(int x,int y)=>Origin+new Vector2(x,y)*CanvasScale;
            void Mouse(Vector2 p,bool down)=>_Input(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=down});
            void Drag(int x,int y,int u,int v){
                Mouse(Pos(x,y),true);
                _Input(new InputEventMouseMotion{Position=Pos(u,v),Pressure=1});
                Mouse(Pos(u,v),false);
            }
            Drag(2000,2500,3000,2500);Drag(2300,2200,2300,2800);Drag(2700,2200,2700,2800);
            tip=Tip.Eraser;spin.Value=24;
            if(shownOptions!="ベクター消しゴム"||commonPanel.Visible||options["ブラシ"].Visible)
                throw new Exception("vector eraser panel");
            ShowOptions("バケツ");
            if(shownOptions!="バケツ"||!commonPanel.Visible||options["ベクター消しゴム"].Visible||tip==Tip.Eraser)
                throw new Exception("vector eraser panel exit");
            tip=Tip.Eraser;
            Drag(2500,2450,2500,2550);
            if(paper.Shapes.Count!=4 || paper.At(2500,2500)!=0)throw new Exception("partial");
            Mouse(Pos(2050,2100),true);Mouse(Pos(2050,2100),false);
            Press("取り消し");Press("やり直し");Press("取り消し");
            void Hit(LineEraseMode mode,int x,int y,int count){
                lineErase=mode;Mouse(Pos(x,y),true);Mouse(Pos(x,y),false);
                if(paper.Shapes.Count!=count)throw new Exception(mode+" "+paper.Shapes.Count);
            }
            Hit(LineEraseMode.ToIntersection,2500,2500,4);
            if(paper.At(2500,2500)!=0 || paper.At(2150,2500)==0)throw new Exception("intersection");
            Press("取り消し");Hit(LineEraseMode.Stroke,2500,2500,2);
            Hit(LineEraseMode.Stroke,2500,2500,2);
            Press("取り消し");Hit(LineEraseMode.Connected,2500,2500,0);
            Press("取り消し");
            lineErase=null;
            vectorEraserMode.Select(2);
            Drag(2100,2450,2100,2550);
            if(paper.At(2150,2500)!=0)throw new Exception("eraser stroke mode");
            Press("取り消し");
            vectorEraserMode.Select(1);
            Drag(2500,2450,2500,2550);
            if(paper.At(2500,2500)!=0||paper.At(2150,2500)==0)throw new Exception("eraser intersection mode");
            Press("取り消し");
            vectorEraserMode.Select(0);
            RenderingServer.ForceDraw();
            diagnostics!.Begin("export_start","current=True saved_work=False lost=0");
            var bundle=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult());
            EndLog();
            using var zip=ZipFile.OpenRead(bundle.Path);
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            var replay=new RasterReplay(zip);
            var missing=new RasterReplay(zip);
            var altered=new RasterReplay(zip);
            while(reader.ReadLine() is string line){
                replay.Read(line);
                if(replay.Problem!="")throw new Exception(replay.Problem+" "+line[..Math.Min(line.Length,220)]);
                altered.Read(line.Contains("erase_end_v1")?line.Replace("4:","5:"):line);
                missing.Read(line.Replace("erase_end_v1","omitted_end"));
            }
            if(!replay.Ready || replay.VectorErases!=8 || replay.UnchangedErases!=2 || altered.Problem!="erase_geometry" ||
                missing.Problem!="erase_incomplete")throw new Exception($"verification {replay.VectorErases} {replay.UnchangedErases} {altered.Problem}");
            var copy=replay.Canvas;
            if(copy.Shapes.Count!=paper.Shapes.Count || copy.Pixels.Count!=paper.Pixels.Count)throw new Exception("size");
            for(int i=0;i<copy.Shapes.Count;i++){
                var a=copy.Shapes[i];var b=paper.Shapes[i];
                if(a.Id!=b.Id || a.Style!=b.Style || !a.Points.SequenceEqual(b.Points) || !a.Rings.SequenceEqual(b.Rings))
                    throw new Exception("geometry");
            }
            foreach(var (k,data) in paper.Pixels)
                if(!data.AsSpan().SequenceEqual(copy.Pixels[k]))throw new Exception("pixels");
            GD.Print("S3V12R vector erase PASS ",bundle.Path);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
