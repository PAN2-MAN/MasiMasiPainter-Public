using Godot;
using System;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private async void TestNormalLayerMenu()
    {
        try{
            void Check(bool ok,string label){if(!ok)throw new Exception(label);}
            testFolder=Path.Combine(Directory.GetCurrentDirectory(),".cache","tmp","normal-menu-test",Guid.NewGuid().ToString("N"));
            StartLog();
            Button? button=null;
            foreach(var node in FindChildren("*","Button",true,false))
                if(node is Button b&&b.Text=="＋追加"){button=b;break;}
            int indicators=0;
            foreach(var node in FindChildren("LongPressIndicator","Control",true,false)){
                if(node is not Control mark)continue;
                Check(mark.MouseFilter==Control.MouseFilterEnum.Ignore&&mark.AnchorRight==1&&mark.AnchorBottom==1,"indicator");
                indicators++;
            }
            Check(indicators>=4,"all menu indicators");
            Check(button!=null,"button");
            int count=layers.Count;
            button!.EmitSignal(BaseButton.SignalName.ButtonDown);
            await ToSignal(GetTree().CreateTimer(.7),SceneTreeTimer.SignalName.Timeout);
            Check(normalLayerMenu.Visible&&!normalLayerMenu.IsItemDisabled(0)&&normalLayerMenu.IsItemDisabled(4),"hold menu");
            normalLayerMenu.Hide();button.EmitSignal(BaseButton.SignalName.ButtonUp);
            button.EmitSignal(BaseButton.SignalName.Pressed);
            Check(layers.Count==count,"hold does not add");
            button.EmitSignal(BaseButton.SignalName.ButtonDown);button.EmitSignal(BaseButton.SignalName.ButtonUp);
            button.EmitSignal(BaseButton.SignalName.Pressed);
            Check(layers.Count==count+1,"short press");
            normalLayerMenu.EmitSignal(PopupMenu.SignalName.IdPressed,1L);
            Check(filters.Visible&&filterKind.Selected==(int)FilterKind.NightSet,"finish");
            CancelFilter();
            normalLayerMenu.EmitSignal(PopupMenu.SignalName.IdPressed,3L);
            Check(paper.HiddenPixels!=null,"mask");
            EndLog();
            string log=File.ReadAllText(Path.Combine(LogFolder,workName+".jsonl"));
            Check(log.Contains("normal_layer_menu")&&log.Contains("effect_v1"),"diagnostics");
            GD.Print("normal layer menu PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}


