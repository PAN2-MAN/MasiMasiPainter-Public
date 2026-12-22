using System;
using System.IO;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private async void TestLibrary(){
        try{
            testFolder=Path.Combine(Path.GetTempPath(),"R10",Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Position=Vector2.Zero;Size=new Vector2(1152,1000);Position=Vector2.Zero;LayoutStudio();StartLog();ShowOptions("ブラシ");
            WatchInputPreferences();
            tapFill.ButtonPressed=allowFinger.ButtonPressed=autoHold.ButtonPressed=false;
            fingerHold.Select(1);holdStrength.Value=73;
            if(!inputDirty)throw new Exception("missing input setting signal");
            await ToSignal(GetTree().CreateTimer(.75),SceneTreeTimer.SignalName.Timeout);
            if(inputDirty||!File.Exists(InputFile))throw new Exception("input timer");
            tapFill.ButtonPressed=allowFinger.ButtonPressed=autoHold.ButtonPressed=true;
            fingerHold.Select(0);holdStrength.Value=50;LoadInputPreferences();
            if(InputFlags!=6||holdStrength.Value!=73||inputLoadState!="loaded")throw new Exception("input restore");
            File.WriteAllBytes(InputFile,new byte[]{0,1,2});
            LoadInputPreferences();
            if(!inputLoadState.StartsWith("rejected")||InputFlags!=6||holdStrength.Value!=73)throw new Exception("input corruption");
            inputDirty=true;SaveInputPreferences();
            Directory.CreateDirectory(DataPath("設定"));
            using(var output=new BinaryWriter(File.Create(Path.Combine(DataPath("設定"),"brushes-v1.bin")))){
                output.Write(0x31504d4d);output.Write(1);output.Write((int)Tip.Round);
                output.Write(63d);output.Write(52d);output.Write(false);
            }
            LoadBrushPreferences();
            if(spin.Value!=63||alpha.Value!=52||pressure.ButtonPressed)throw new Exception("v1 import");
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var list=brushSlots.GetParent<ScrollContainer>();
            var source=brushButtons[(int)Tip.Round];
            var to=brushButtons[(int)Tip.Marker];
            int sourceIndex=source.GetIndex(),targetIndex=to.GetIndex();
            var start=source.GetGlobalRect().GetCenter();
            var end=to.GetGlobalRect().GetCenter();
            var toggle=new Button();
            ArrangeBrushes(toggle);
            void Touch(Vector2 p,bool down,bool cancel=false)=>_Input(new InputEventScreenTouch{Index=3,Position=p,Pressed=down,Canceled=cancel});
            Touch(start,true);Touch(((Button)setRail.GetChild(1)).GetGlobalRect().GetCenter(),false);
            if(!brushSets[1].Keys.Contains((int)Tip.Round))throw new Exception("set drop");
            Touch(start,true);Touch(end,false,true);
            if(source.GetIndex()!=sourceIndex)throw new Exception("cancel sort");
            Touch(start,true);Touch(end,false);
            if(source.GetIndex()!=targetIndex)throw new Exception("touch sort");
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            foreach(var button in brushButtons.Values)button.Visible=true;
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            Touch(source.GetGlobalRect().GetCenter(),true);
            _Input(new InputEventScreenDrag{Index=3,Position=list.GetGlobalRect().End-new Vector2(50,9)});
            for(int i=0;i<20;i++)ScrollBrushList(.016);
            if(list.ScrollVertical<40)throw new Exception("scroll");
            AbortGesture();
            var firstSet=((Button)setRail.GetChild(0)).GetGlobalRect().GetCenter();
            var secondSet=((Button)setRail.GetChild(1)).GetGlobalRect().GetCenter();
            Touch(firstSet,true);Touch(secondSet,false);
            if(activeSet!=1||brushSets[1].Name!="基本")throw new Exception("set drag");
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            Touch(((Button)setRail.GetChild(1)).GetGlobalRect().GetCenter(),true);
            Touch(((Button)setRail.GetChild(0)).GetGlobalRect().GetCenter(),false);
            if(activeSet!=0||brushSets[0].Name!="基本")throw new Exception("restore set drag");
            ArrangeBrushes(toggle);toggle.Free();
            ChangeSet("delete",0);if(brushSets.Count!=7)throw new Exception("builtin deleted");
            ChangeSet("duplicate",1);ChangeSet("rename",activeSet,"確認セット");
            ChangeSet("reorder",activeSet,key:6);ChangeSet("add",0);ChangeSet("delete",activeSet);
            ChangeSet("select",6);brushDirty=true;SaveBrushPreferences();
            ChangeSet("select",0);
            brushSlots.MoveChild(source,0);LoadBrushPreferences();
            if(source.GetIndex()!=targetIndex||activeSet!=6||brushSets[6].Name!="確認セット"||!brushSets[6].Keys.Contains(0))throw new Exception("order restore");
            ChangeSet("select",0);
            EndLog();GD.Print("R10 PASS ",testFolder);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}








