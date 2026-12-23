using Godot;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private bool straightActive;
    private Vector2 straightStart,straightEnd;
    private uint straightColor;
    private int straightOpacity;
    private float straightRadius,straightForce;

    private void ResetStraightPreview()
    {
        paper.RewindLiveRaster();
        paper.Begin(straightColor,straightOpacity);
        paper.Paths.Add(new(){new(straightStart.X,straightStart.Y)});
    }

    private void PreviewStraightPen(Vector2 end,float radius,float force)
    {
        straightEnd=end;straightRadius=radius;straightForce=force;
        ResetStraightPreview();
        paper.Line(straightStart.X,straightStart.Y,lastRadius,end.X,end.Y,radius,Tip.DirectionSquare);
        QueueRedraw();
    }

    private void FinishStraightPen()
    {
        // Commit the final segment through the normal stroke and diagnostic path.
        ResetStraightPreview();
        straightActive=false;
        last=straightStart;pending=true;
        Stroke(straightEnd,straightRadius,straightForce);
    }
}
