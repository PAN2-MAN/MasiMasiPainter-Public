using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private readonly VBoxContainer roundPenOptions=new();
    private readonly SpinBox roundMinimum=new(){MinValue=0,MaxValue=100,Step=1,Value=0};
    private readonly CheckBox roundAlpha=new(){Text="筆圧不透明度"};
    private readonly SpinBox roundOoze=new(){MinValue=0,MaxValue=5,Step=1,Value=3};
    private readonly SpinBox roundLines=new(){MinValue=0,MaxValue=5,Step=1,Value=0};
    private readonly SpinBox roundSpacing=new(){MinValue=0,MaxValue=500,Step=1,Value=20};
    private readonly VBoxContainer squareOptions=new(),airOptions=new();
    private readonly SpinBox squareSpacing=new(){MinValue=5,MaxValue=300,Step=1,Value=25};
    private readonly CheckBox squareAlpha=new(){Text="筆圧不透明度"};
    private readonly SpinBox airFlow=new(){MinValue=1,MaxValue=100,Step=1,Value=12};
    private readonly SpinBox airSoftness=new(){MinValue=0,MaxValue=100,Step=1,Value=90};
    private readonly SpinBox airMinimum=new(){MinValue=0,MaxValue=100,Step=1,Value=5};
    private readonly CheckBox airAlpha=new(){Text="筆圧不透明度",ButtonPressed=true};
    private readonly VBoxContainer materialOptions=new();
    private readonly SpinBox grainSize=new(){MinValue=.3,MaxValue=8,Step=.1,Value=1.6},
        grainAmount=new(){MaxValue=100,Value=65},bleed=new(){MaxValue=100,Value=20},
        nibAngle=new(){MinValue=-180,MaxValue=180,Value=30};
    private AirbrushSettings CurrentMedium(Tip kind)=>kind is Tip.Pencil or Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Stepped?DecorMedium(kind):kind is Tip.SaiWater or Tip.Water or Tip.Outline?WetMedium(kind):new((float)airFlow.Value,(float)airSoftness.Value,airAlpha.ButtonPressed,kind,
        (float)grainSize.Value,(float)grainAmount.Value,(float)bleed.Value,(float)nibAngle.Value);
    private readonly System.Collections.Generic.Dictionary<Tip,AirbrushSettings> media=new();
    private Tip currentMedia=Tip.Airbrush;
    private void SwitchMedia(Tip kind){
        media[currentMedia]=CurrentMedium(currentMedia);currentMedia=kind;ShowMedia(kind);
    }
    private void ShowMedia(Tip kind){
        if(!media.TryGetValue(kind,out var value))value=kind switch{
            Tip.GrainAir=>new(30,80,true,kind),
            Tip.CopicBrush=>new(70,80,false,kind,1.2f,24,20),
            Tip.CopicMarker=>new(65,80,false,kind,1.2f,28,15),
            _=>new(12,90,true)};
        airFlow.Value=value.Flow;airSoftness.Value=value.Softness;airAlpha.ButtonPressed=value.PressureAlpha;
        grainSize.Value=value.GrainSize;grainAmount.Value=value.Grain;bleed.Value=value.Bleed;nibAngle.Value=value.Angle;
        bool pen=kind is Tip.CopicBrush or Tip.CopicMarker;
        airSoftness.GetParent<Control>().Visible=!pen;grainSize.GetParent<Control>().Visible=!pen;
        bleed.GetParent<Control>().Visible=pen;nibAngle.GetParent<Control>().Visible=pen;
        ((Label)airFlow.GetParent().GetChild(0)).Text=pen?"インク濃度（%）":"吹き付け量（%）";
    }
    private void AddSquareAirOptions(Node parent)
    {
        Put(parent,squareOptions);Put(parent,airOptions);
        void Field(Node box,string name,SpinBox value){
            var row=Put(box,new HBoxContainer());
            Put(row,new Label{Text=name,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});Put(row,value);
        }
        Field(squareOptions,"スタンプ間隔（%）",squareSpacing);Put(squareOptions,squareAlpha);
        Field(airOptions,"吹き付け量（%）",airFlow);Field(airOptions,"柔らかさ（%）",airSoftness);
        Field(airOptions,"最小太さ（%）",airMinimum);Put(airOptions,airAlpha);
        Put(airOptions,materialOptions);
        Field(materialOptions,"粒の大きさ",grainSize);Field(materialOptions,"粒子量（%）",grainAmount);
        Field(materialOptions,"滲み（%）",bleed);Field(materialOptions,"ペン先角度",nibAngle);
    }
    private void AddRoundPenOptions(Node parent)
    {
        Put(parent,roundPenOptions);
        void Field(string name,SpinBox value){
            var row=Put(roundPenOptions,new VBoxContainer());
            Put(row,new Label{Text=name,AutowrapMode=TextServer.AutowrapMode.WordSmart});
            Put(row,value);
        }
        Field("滲み",roundOoze);Field("平行線",roundLines);Field("平行線間隔",roundSpacing);
    }
    private RoundPenSettings CurrentRoundPen()=>new(DetailProfile.AdjustWidth&&pressure.ButtonPressed?DetailProfile.MinimumWidth:100,
        DetailProfile.AdjustOpacity&&roundAlpha.ButtonPressed,(int)roundOoze.Value,(int)roundLines.Value,(float)roundSpacing.Value,true,
        tip==Tip.Round&&(Response.Active||DetailWidthMapped||!DetailProfile.AdjustOpacity),DetailProfile.RoundSpacing);
}

