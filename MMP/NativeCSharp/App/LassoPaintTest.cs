using Godot;
using System;
using System.IO;
using System.IO.Compression;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestLassoPaint()
    {
        try{
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);
            layers.Clear();layers.Add(new Paper(false,640,480));selected=0;RefreshLayers();LayoutStudio();
            if(lassoBorder.ButtonPressed)throw new Exception("lasso border default");
            ink.Color=Colors.Black;alpha.Value=100;
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));StartLog();StartLasso();
            var shape=new Vector2[]{new(100,80),new(500,80),new(500,180),new(260,180),
                new(260,280),new(500,280),new(500,400),new(100,400)};
            Vector2 Screen(Vector2 p)=>Origin+p*CanvasScale;
            void Mouse(Vector2 p,bool down)=>_Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=down,Position=Screen(p)});
            Mouse(shape[0],true);
            for(int i=1;i<shape.Length;i++)_Input(new InputEventMouseMotion{Position=Screen(shape[i])});
            _Input(new InputEventMouseMotion{Position=Screen(shape[0])});
            for(int i=1;i<shape.Length;i++)_Input(new InputEventMouseMotion{Position=Screen(shape[i])});
            Mouse(shape[^1],false);
            for(int y=0;y<480;y++)for(int x=0;x<640;x++){
                bool expected=false;
                for(int i=0,j=shape.Length-1;i<shape.Length;j=i++){
                    var a=shape[i];var b=shape[j];float py=y+.5f,px=x+.5f;
                    if((a.Y>py)!=(b.Y>py)&&px<a.X+(b.X-a.X)*(py-a.Y)/(b.Y-a.Y))expected=!expected;
                }
                if((paper.At(x,y)!=0)!=expected)throw new Exception($"lasso mismatch {x},{y} expected={expected}");
            }
            RenderingServer.ForceDraw();
            diagnostics!.Begin("export_start","current=True saved_work=False lost=0");
            var bundle=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult());
            EndLog();
            using var zip=ZipFile.OpenRead(bundle.Path);
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            var replay=new RasterReplay(zip);
            while(reader.ReadLine() is string line){replay.Read(line);if(replay.Problem!="")throw new Exception(replay.Problem+" "+line[..Math.Min(180,line.Length)]);}
            if(!replay.Ready||replay.Canvas.At(150,150)!=paper.At(150,150))throw new Exception("lasso replay ready="+replay.Ready+" pixels="+replay.Canvas.At(150,150)+"/"+paper.At(150,150));
            GD.Print("LASSO PASS");GetTree().Quit();
        }catch(Exception ex){GD.PrintErr(ex);GetTree().Quit(1);}
    }
}
