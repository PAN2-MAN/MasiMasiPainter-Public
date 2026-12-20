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
    }
    private void AddRoundPenOptions(Node parent)
    {
        Put(parent,roundPenOptions);
        void Field(string name,SpinBox value){
            var row=Put(roundPenOptions,new HBoxContainer());
            Put(row,new Label{Text=name,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});
            Put(row,value);
        }
        Field("最小太さ（%）",roundMinimum);
        Put(roundPenOptions,roundAlpha);
        Field("滲み",roundOoze);Field("平行線",roundLines);Field("平行線間隔",roundSpacing);
    }
    private RoundPenSettings CurrentRoundPen()=>new(pressure.ButtonPressed?(float)roundMinimum.Value:100,
        roundAlpha.ButtonPressed,(int)roundOoze.Value,(int)roundLines.Value,(float)roundSpacing.Value);
}
