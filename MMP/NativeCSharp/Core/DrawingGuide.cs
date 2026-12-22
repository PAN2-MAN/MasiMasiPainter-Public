using System.Numerics;
namespace MasiMasiPainter.Core;
public static class DrawingGuide
{
    public static Vector2 Radial(Vector2 point,Vector2 start,Vector2 center)
    {
        var direction=start-center;
        if(direction.LengthSquared()<.01f)return point;
        direction=Vector2.Normalize(direction);
        return center+direction*Vector2.Dot(point-center,direction);
    }
    public static Vector2 Ellipse(Vector2 point,Vector2 center,float rx,float ry)
    {
        if(rx<=0 || ry<=0)return point;
        var d=point-center;
        float length=System.MathF.Sqrt(d.X*d.X/(rx*rx)+d.Y*d.Y/(ry*ry));
        return length<.0001f?point:center+d/length;
    }
}
