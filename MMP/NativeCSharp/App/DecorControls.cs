using Godot;
using MasiMasiPainter.Core;
using System.Collections.Generic;
namespace MasiMasiPainter.App;
public partial class Main
{
    private readonly Dictionary<Tip,VBoxContainer> decorPanels=new();
    private readonly SpinBox pencilDensity=new(){Value=65},weakDensity=new(){Value=2},strongDensity=new(){Value=30},
        rainbowPeriod=new(){MinValue=50,MaxValue=5000,Value=600},rainbowEdge=new(){MaxValue=500,Value=20},
        softWidth=new(){MinValue=.1,MaxValue=200,Step=.1,Value=50},stepCount=new(){MinValue=2,MaxValue=16,Value=5};
    private readonly SpinBox bubbleFillRatio=new(){MinValue=0,MaxValue=100,Value=80};
    private readonly CheckBox densityPressure=new(){Text="筆圧で濃度を変える",ButtonPressed=true},
        rainbowBoth=new(){Text="フチも虹色にする"},stepAlpha=new(){Text="筆圧不透明度"};
    private readonly Dictionary<Tip,ColorPickerButton> decorSub=new();
    private void AddDecorControls(Node box){
        foreach(var kind in new[]{Tip.Pencil,Tip.Rainbow,Tip.Bubble,Tip.SoftOutline,Tip.Stepped}){
            var panel=Put(box,new VBoxContainer{Visible=false});
            decorPanels[kind]=panel;
            void Field(string label,SpinBox spin){Put(panel,new Label{Text=label});Put(panel,spin);}
            if(kind==Tip.Pencil){
                Put(panel,densityPressure);Field("固定濃度（%）",pencilDensity);
                Field("弱い筆圧の濃度（%）",weakDensity);Field("強い筆圧の濃度（%）",strongDensity);
            }else if(kind==Tip.Stepped){
                Field("筆圧の段階数",stepCount);Put(panel,stepAlpha);
            }else{
                if(kind==Tip.Bubble)Field("内側の不透明度（輪郭比 %）",bubbleFillRatio);
                if(kind==Tip.Rainbow){
                    Field("色の周期（px）",rainbowPeriod);Field("フチ幅（%）",rainbowEdge);
                    Put(panel,rainbowBoth);Put(panel,new Label{Text="彩度のある色を選択"});
                }
                if(kind==Tip.SoftOutline)Field("フチの太さ（%）",softWidth);
                else Put(panel,new Label{Text=kind==Tip.Bubble?"内側の色":"フチの色"});
                decorSub[kind]=Put(panel,new ColorPickerButton{Color=Colors.White,EditAlpha=false,
                    Visible=kind!=Tip.SoftOutline,CustomMinimumSize=new(80,34)});
            }
        }
    }
    private static int SoftEdgePixels(float size,double percent)=>System.Math.Max(1,(int)System.Math.Round(size*percent/100));
    private AirbrushSettings DecorMedium(Tip kind)=>new(100,0,false,kind,Decor:new(
        TwoColor&&tip==kind?DetailSubColor():decorSub.TryGetValue(kind,out var c)?c.Color.ToAbgr32():0,
        kind==Tip.Rainbow?(rainbowEdge.Value==0?0:System.Math.Max(1,(int)System.Math.Round(EffectiveWidth*rainbowEdge.Value/100))):
        kind==Tip.SoftOutline?SoftEdgePixels(EffectiveWidth,softWidth.Value):0,(int)rainbowPeriod.Value,rainbowBoth.ButtonPressed,
        (int)stepCount.Value,pressure.ButtonPressed,stepAlpha.ButtonPressed,
        (int)pencilDensity.Value,densityPressure.ButtonPressed,(int)weakDensity.Value,(int)strongDensity.Value,(int)bubbleFillRatio.Value,
        kind==Tip.Pencil&&DetailProfile.AdjustWidth&&DetailProfile.WidthTilt.Enabled?DetailProfile.PencilTiltSpread:0));
    private string DecorLog(Tip kind){
        var d=DecorMedium(kind).Decor;
        return System.FormattableString.Invariant($" {d.Sub} {d.Edge} {d.Period} {d.Both} {d.Steps} {d.StepWidth} {d.StepAlpha} {d.Density} {d.ByPressure} {d.Weak} {d.Strong}")+
            (kind==Tip.Bubble?" fill"+d.FillRatio:kind==Tip.Pencil&&d.TiltSpread>0?System.FormattableString.Invariant($" tilt{d.TiltSpread:R}"):"");
    }
}
