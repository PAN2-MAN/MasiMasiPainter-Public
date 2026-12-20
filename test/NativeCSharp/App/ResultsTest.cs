using Godot;
using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
namespace MasiMasiPainter.App;
public partial class Main
{
    private async void TestResults()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            string file=Path.Combine(LogFolder,workName+".jsonl");
            var center=View.GetCenter();
            void Click(){
                foreach(bool down in new[]{true,false})_Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=center,Pressed=down});
            }
            void Press(string text){
                foreach(var node in FindChildren("*","Button",true,false))
                    if(node is Button b && b.Text==text){b.EmitSignal(BaseButton.SignalName.Pressed);return;}
                throw new Exception("button "+text);
            }
            spin.Value=39;
            Press("取り消し");Press("削除");Press("切り取り");
            paper.Locked=true;Click();paper.Locked=false;
            allowFinger.ButtonPressed=false;
            Contact(new InputEventScreenTouch{Index=1,Position=center,Pressed=true},500);
            Drag(new InputEventScreenDrag{Index=1,Position=center+new Vector2(50,0),Pressure=0});
            Contact(new InputEventScreenTouch{Index=1,Position=center+new Vector2(50,0),Pressed=false},600);
            if(paper.Pixels.Count!=0)throw new Exception("unexpected paint");
            Click();
            if(paper.At(2500,2500)==0)throw new Exception("missing paint");
            for(int i=0;i<3 && pendingDraws.Count>0;i++){
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                RenderingServer.ForceDraw();
            }
            Press("＋通常");Press("取り消し");
            if(layers.Count!=1)throw new Exception("work undo");
            Press("＋ベクター");bucket=true;protectEdge.ButtonPressed=true;
            Click();
            if(paper.Shapes.Count!=0)throw new Exception("edge");
            using(diagnostics!.Use(diagnostics.Begin("command","work_probe")))WorkAction(()=>throw new IOException("probe"));
            EndLog();
            var expected=new HashSet<string>{"history_empty","last_layer","vector_required","locked","finger_disabled","stroke_data","history_work","edge_protection","work_exception"};
            var started=new HashSet<long>();
            bool setting=false,unconfirmed=false;
            long paint=0;var edits=new HashSet<long>();var frames=new HashSet<long>();
            foreach(string line in File.ReadLines(file)){
                using var doc=JsonDocument.Parse(line);
                var row=doc.RootElement;
                if(!row.TryGetProperty("op",out var id))continue;
                long op=id.GetInt64();if(op==row.GetProperty("seq").GetInt64())started.Add(op);
                var kind=row.GetProperty("event").GetString();
                if(kind=="setting_value" && row.GetProperty("detail").GetString()!.Contains("width from=value=12 to=value=39"))setting=true;
                if(kind=="draw_unconfirmed" && op!=paint)unconfirmed=true;
                if(kind=="data_change")edits.Add(op);
                if(kind=="draw_frame")frames.Add(op);
                if(kind!="result")continue;
                var text=row.GetProperty("detail").GetString()!;
                string reason=text.Split("reason=")[1].Split(' ')[0];
                if(reason=="stroke_data")paint=op;
                if(!started.Contains(op))throw new Exception("missing op "+reason);
                expected.Remove(reason);
            }
            if(expected.Count!=0 || paint==0 || !edits.Contains(paint))throw new Exception("missing "+string.Join(",",expected));
            if(!setting || !unconfirmed)throw new Exception("setting or pending draw");
            if(!frames.Contains(paint))throw new Exception("missing draw_frame");
            GD.Print("S3V12R PASS frame=",frames.Contains(paint)," ",file);GetTree().Quit();
        }catch(Exception e){GD.Print(e);GetTree().Quit(1);}
    }
}


