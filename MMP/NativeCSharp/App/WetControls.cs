using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private readonly VBoxContainer waterOptions=new(),edgeOptions=new();
    private readonly SpinBox edgeWidth=new(){MinValue=1,MaxValue=500,Value=4},pickupInk=new(){Value=75},refillInk=new(){Value=12},
        fringeInk=new(){Value=45},pressureInk=new(){Value=100};
    private readonly ColorPickerButton edgeInk=new(){Color=Colors.White,EditAlpha=false,CustomMinimumSize=new(80,34)};
    private readonly CheckBox waterAlpha=new(){Text="筆圧不透明度"};
    private readonly VBoxContainer saiOptions=new();
    private readonly SpinBox saiBlend=new(){Value=55},saiWater=new(){Value=40},saiStretch=new(){Value=50},
        saiHardness=new(){Value=65},saiBlur=new(){Value=40};
    private readonly CheckBox saiAlpha=new(){Text="筆圧不透明度"};
    private void AddWetControls(Node box){
        Put(box,saiOptions);
        foreach(var (title,field) in new[]{("混色",saiBlend),("水分量",saiWater),("色の伸び",saiStretch),("硬さ",saiHardness),("弱い筆圧でぼかす",saiBlur)}){
            Put(saiOptions,new Label{Text=title+"（%）"});Put(saiOptions,field);
        }
        Put(saiOptions,saiAlpha);
        Put(box,edgeOptions);Put(box,waterOptions);
        Put(edgeOptions,new Label{Text="フチ幅（px）"});Put(edgeOptions,edgeWidth);
        Put(edgeOptions,new Label{Text="フチの色"});Put(edgeOptions,edgeInk);
        foreach(var (title,value) in new[]{("下色を拾う（%）",pickupInk),("絵の具の補充（%）",refillInk),("水彩の縁（%）",fringeInk),("筆圧の影響（%）",pressureInk)}){
            Put(waterOptions,new Label{Text=title});Put(waterOptions,value);
        }
        Put(waterOptions,waterAlpha);
    }
    private AirbrushSettings WetMedium(Tip kind)=>kind==Tip.SaiWater?new(100,0,saiAlpha.ButtonPressed,kind,
        Mix:DetailProfile.Mix with{SampleV2=true},Sai:new((float)saiBlend.Value,(float)saiWater.Value,(float)saiStretch.Value,(float)saiHardness.Value,(float)saiBlur.Value)):new(100,0,kind==Tip.Water&&waterAlpha.ButtonPressed,kind,
        Mix:kind==Tip.Water?DetailProfile.Mix with{SampleV2=true}:default,Wet:new((int)edgeWidth.Value,kind==Tip.Outline&&tip==kind?DetailSubColor():edgeInk.Color.ToAbgr32(),(float)pickupInk.Value,(float)refillInk.Value,(float)fringeInk.Value,(float)pressureInk.Value));
    private string WetLog(Tip kind){
        var m=WetMedium(kind);var w=m.Wet;
        if(kind==Tip.SaiWater)return System.FormattableString.Invariant($" {m.Sai.Blend} {m.Sai.Water} {m.Sai.Stretch} {m.Sai.Hardness} {m.Sai.Blur} {m.PressureAlpha}");
        return System.FormattableString.Invariant($" {w.Edge} {w.EdgeColor} {w.Pickup:R} {w.Refill:R} {w.Fringe:R} {w.Pressure:R} {m.PressureAlpha}")+(kind==Tip.Outline?" join1":"");
    }
}


