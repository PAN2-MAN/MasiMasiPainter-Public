using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private bool pickingColor;
    private void PickColor(int x,int y,bool secondaryColor)
    {
        if(x<0 || y<0 || x>=paper.Width || y>=paper.Height){Result("rejected","outside_canvas");return;}
        uint color=0;
        foreach(var layer in VisibleLayers())
            color=Paper.Composite(color,layer.At(x,y),layer.LayerOpacity,layer.BlendMode);
        diagnostics?.Write("color_pick_v1",0,$"x={x} y={y} color={color:X8} secondary={secondaryColor}");
        if((color>>24)==0){Result("unchanged","transparent_sample");return;}
        var picked=new Color((color&255)/255f,((color>>8)&255)/255f,((color>>16)&255)/255f,1);
        bool same=(secondaryColor?secondary.Color:ink.Color)==picked;
        if(secondaryColor)secondary.Color=picked;
        else {ink.Color=picked;refreshWheel?.Invoke();}

        Result(same?"unchanged":"changed","color_sample");
    }
}
