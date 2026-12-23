using Godot;
using System;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private async void TestToolTouch(){
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
            void Press(string title){
                foreach(var child in FindChildren("*","Button",true,false))
                    if(child is Button b && b.Text==title){b.EmitSignal(BaseButton.SignalName.Pressed);return;}
                throw new Exception(title);
            }
            var c=View.GetCenter();var a=c-new Vector2(60,50);var b=c+new Vector2(60,-50);
            void Touch(Vector2 p,bool down,bool cancel=false)=>_Input(new InputEventScreenTouch{Index=3,Position=p,Pressed=down,Canceled=cancel});
            void MoveTo(Vector2 p)=>_Input(new InputEventScreenDrag{Index=3,Position=p,Pressure=.6f});
            void TapAt(Vector2 p){Touch(p,true);Touch(p,false);Check(!waiting,"unexpected bucket");}
            Press("⌘追加");
            var layer=paper;Press("削除");Press("取り消し");Check(paper==layer,"undo deletion");
            foreach(int screenWidth in new[]{1024,1152,1366}){
                Size=new(screenWidth,768);LayoutStudio();
                foreach(var label in new[]{"設定","バケツ","ベジェ","メッシュ","選択"}){
                    Press(label);
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    Check(options[label].IsVisibleInTree() && options[label].GetGlobalRect().Position.X<View.Position.X,"left "+label);
                    Check(layerRows.ItemCount==2 && layerRows.GetItemIcon(0)!=null && layerRows.GetItemIcon(1)!=null,"layer previews");
                    Check(historyInfo.GetGlobalRect().End.X<=saveTimingButton.GetGlobalRect().Position.X,"status overlap");
                    Check(options[label].GetGlobalRect().End.X<=View.Position.X,"width "+label+" "+options[label].Size);
                }
            }
            layerRows.EmitSignal(ItemList.SignalName.ItemSelected,1);Check(selected==0,"row bottom");
            layerRows.EmitSignal(ItemList.SignalName.ItemSelected,0);Check(paper==layer,"row top");
            Size=new(1152,648);LayoutStudio();Press("投げ縄\n塗り");Press("投げ縄塗り");
            Touch(a,true);MoveTo(b);MoveTo(c+new Vector2(60,50));Touch(a,false,true);
            Check(paper.Shapes.Count==0 && !drawing,"cancel lasso");
            guardUntil=0;
            Touch(a,true);MoveTo(b);MoveTo(c+new Vector2(60,50));Touch(c+new Vector2(-60,50),false);
            Check(paper.Shapes.Count>=1 && paper.At(2500,2500)!=0,"fill lasso");
            guardUntil=0;Press("スポイト");TapAt(c);
            Press("ブラシ");Press("ベジェ作成");
            TapAt(a);Touch(b,true);MoveTo(b+new Vector2(20,20));Touch(b,false,true);
            Check(nodes.Count==1 && handle<0,"cancel handle");
            guardUntil=0;TapAt(b);Press("ベジェ確定");
            Check(paper.Shapes[^1].Nodes!=null,"curve");
            Press("丸ペン");Touch(a,true);MoveTo(c);MoveTo(b);Touch(b,false);
            var original=paper.Shapes[^1];selection.Add((paper.Shapes.Count-1,-1));BeginRedraw();
            Touch(a,true);MoveTo(c+new Vector2(0,30));Touch(b,false);
            Check(!redrawMode && paper.Shapes[^1]!=original,"redraw");
            Press("歪みを開始");Touch(a,true);MoveTo(a+new Vector2(30,0));Touch(a,false,true);
            Check(!warpDrag && !drawing,"cancel warp");
            Press("設定");
            Check(options["設定"].IsVisibleInTree()&&options["設定"].IsAncestorOf(tapFill)&&
                options["設定"].IsAncestorOf(holdStrength)&&options["設定"].IsAncestorOf(fingerHold),"settings controls");
            RenderingServer.ForceDraw();EndLog();
            var content=File.ReadAllText(Path.Combine(LogFolder,workName+".jsonl"));
            foreach(var key in new[]{"tool_options","tool_touch_cancel","redraw_apply_v1","color_pick_v1"})
                Check(content.Contains(key),key);
            GD.Print("tool touch PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}


