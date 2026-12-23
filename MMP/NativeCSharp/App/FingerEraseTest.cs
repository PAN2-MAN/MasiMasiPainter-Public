using Godot;
using System;
using System.IO;
using System.IO.Compression;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestFingerEraseReplay()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();
            allowFinger.SetPressedNoSignal(false);StartLog();
            Vector2 Pos(int x,int y)=>Origin+new Vector2(x,y)*CanvasScale;
            void Mouse(Vector2 p,bool down)=>_Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=down,Position=p});
            void Finger(Vector2 p,bool cancel){
                Contact(new InputEventScreenTouch{Index=0,Pressed=true,Position=p},1000);
                Drag(new InputEventScreenDrag{Index=0,Position=p+new Vector2(20,0),Pressure=1});
                if(!fingerErasing)throw new Exception("erase did not start");
                Contact(new InputEventScreenTouch{Index=0,Pressed=false,Canceled=cancel,Position=p+new Vector2(20,0)},1050);
                if(fingerErasing||drawing)throw new Exception("erase did not end");
            }
            for(int layer=0;layer<2;layer++){
                if(layer==1){
                    bool found=false;
                    foreach(var node in FindChildren("*","Button",true,false))
                        if(node is Button b&&b.Text=="＋ベクター"){b.EmitSignal(BaseButton.SignalName.Pressed);found=true;break;}
                    if(!found)throw new Exception("vector button");
                }
                tip=Tip.Round;spin.Value=30;
                var p=Pos(2200,2500);
                Mouse(p,true);_Input(new InputEventMouseMotion{Position=Pos(3000,2500),Pressure=1});Mouse(Pos(3000,2500),false);
                var hit=Pos(2500,2500);uint before=paper.At(2500,2500);
                if(before==0)throw new Exception("seed");
                Finger(hit,true);
                if(paper.At(2500,2500)!=before)throw new Exception("cancel changed pixels");
                Finger(hit,false);
            }
            RenderingServer.ForceDraw();
            diagnostics!.Begin("export_start","current=True saved_work=False lost=0");
            var bundle=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult());
            EndLog();
            using var zip=ZipFile.OpenRead(bundle.Path);
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            var replay=new RasterReplay(zip);int cancelled=0;
            while(reader.ReadLine() is string line){
                if(line.Contains("finger_erase_cancel_v1"))cancelled++;
                replay.Read(line);
                if(replay.Problem!="")throw new Exception(replay.Problem+" "+line[..Math.Min(line.Length,200)]);
            }
            if(!replay.Ready||cancelled!=2)throw new Exception("replay "+replay.Problem+" cancels="+cancelled);
            GD.Print("FINGER ERASE PASS");GetTree().Quit();
        }catch(Exception ex){GD.PrintErr(ex);GetTree().Quit(1);}
    }
}
