using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public static class VectorSelection
{
    private static Vector2 Pos(InkPoint p)=>new(p.X,p.Y);
    private static float Distance(Vector2 p,Vector2 a,Vector2 b)
    {
        var d=b-a;
        float t=d.LengthSquared()==0?0:Math.Clamp(Vector2.Dot(p-a,d)/d.LengthSquared(),0,1);
        return Vector2.Distance(p,a+d*t);
    }
    private static bool Inside(Vector2 p,IReadOnlyList<InkPoint> points,int start,int count)
    {
        bool inside=false;
        for(int i=0,j=count-1;i<count;j=i++)
        {
            var a=points[start+i];var b=points[start+j];
            if((a.Y>p.Y)!=(b.Y>p.Y) && p.X<(b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X)inside=!inside;
        }
        return inside;
    }
    public static bool Hit(Vector2 p,VectorShape shape,float margin)
    {
        var pts=shape.Points;
        if(shape.IsFill)
        {
            bool inside=false;int start=0;
            foreach(int count in shape.Rings){inside ^= Inside(p,pts,start,count);start+=count;}
            return inside;
        }
        for(int i=0;i<pts.Count;i++)
        {
            var a=pts[i];var b=pts[Math.Min(i+1,pts.Count-1)];
            if(Distance(p,Pos(a),Pos(b))<=margin+Math.Max(a.Radius,b.Radius))return true;
        }
        return false;
    }
    public static int Pick(IReadOnlyList<VectorShape> shapes,Vector2 p,float margin)
    {
        for(int i=shapes.Count-1;i>=0;i--)if(Hit(p,shapes[i],margin))return i;
        return -1;
    }
    public static bool InLasso(InkPoint p,IReadOnlyList<InkPoint> polygon)=>
        polygon.Count>=3 && Inside(Pos(p),polygon,0,polygon.Count);
    public static List<(int shape,int point)> PointsIn(IReadOnlyList<VectorShape> shapes,IReadOnlyList<InkPoint> polygon)
    {
        var result=new List<(int,int)>();
        for(int i=0;i<shapes.Count;i++)
            for(int j=0;j<shapes[i].Points.Count;j++)
                if(InLasso(shapes[i].Points[j],polygon))result.Add((i,j));
        return result;
    }
}
