using Godot;
using System;
namespace MasiMasiPainter.App;

public partial class Main
{
    // Temporary test default only.
    private float width=12, lastRadius, zoom=1;
    private Vector2 offset,last;
    private bool drawing,moving;
    private readonly SpinBox spin=new(){MinValue=1,MaxValue=5000,Step=1,Value=12,CustomMinimumSize=new(75,32)};
    private readonly HSlider slider=new(){MinValue=1,MaxValue=5000,Step=1,Value=12,ExpEdit=true,SizeFlagsHorizontal=SizeFlags.ExpandFill};
    private static void Link(SpinBox number,HSlider track)
    {
        track.ValueChanged+=v=>number.Value=v;
        number.ValueChanged+=v=>track.SetValueNoSignal(v);
    }
    private Rect2 View;
    private float CanvasScale=>Math.Max(1,Math.Min(View.Size.X,View.Size.Y)-32)/Math.Max(paper.Width,paper.Height)*zoom;
    private Vector2 Origin=>View.GetCenter()-new Vector2(paper.Width,paper.Height)*.5f*CanvasScale+offset;
}
