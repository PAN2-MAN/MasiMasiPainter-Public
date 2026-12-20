using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    // The join is temporary. Only the selected face gets an extended paint edge.
    private Dictionary<(Vector2,Vector2),(float,float)> JoinGaps(Faces faces,int gap)
    {
        var joins=new Dictionary<(Vector2,Vector2),(float,float)>();
        static Vector2 SnapPoint(Vector2 p)=>new(MathF.Round(p.X*100)/100,MathF.Round(p.Y*100)/100);
        if(gap<=0)return joins;
        foreach(var line in shapes)
        {
            if(line.IsFill || line.Style.Alpha==0 || line.Points.Count<2)continue;
            var pts=line.Points;
            if(Position(pts[0])==Position(pts[^1]))continue;
            for(int side=0;side<2;side++)
            {
                var end=side==0?pts[0]:pts[^1];
                var a=Position(end);
                float best=float.PositiveInfinity,otherRadius=0;
                Vector2 b=default;
                void Consider(Vector2 q,float radius)
                {
                    float distance=Vector2.Distance(a,q);
                    float space=distance-end.Radius-radius;
                    if(space>gap+.001f || space>=best)return;
                    best=space;b=q;otherRadius=radius;
                }
                if(pts.Count>=4)
                {
                    var opposite=side==0?pts[^1]:pts[0];
                    Consider(Position(opposite),opposite.Radius);
                }
                foreach(var other in shapes)
                {
                    if(other==line || other.IsFill || other.Style.Alpha==0)continue;
                    var path=other.Points;
                    for(int k=1;k<path.Count;k++)
                    {
                        var u=path[k-1];var v=path[k];
                        var start=Position(u);var d=Position(v)-start;
                        float length=d.LengthSquared();
                        if(length==0)continue;
                        float t=Math.Clamp(Vector2.Dot(a-start,d)/length,0,1);
                        Consider(start+d*t,u.Radius+(v.Radius-u.Radius)*t);
                    }
                }
                if(float.IsInfinity(best))continue;
                a=SnapPoint(a);b=SnapPoint(b);
                if(a==b || joins.ContainsKey((a,b)))continue;
                faces.Add(a,b);
                joins[(a,b)]=(end.Radius,otherRadius);
                joins[(b,a)]=(otherRadius,end.Radius);
            }
        }
        return joins;
    }

    private static void ExtendJoins(List<Vector2> ring,Dictionary<(Vector2,Vector2),(float,float)> joins)
    {
        if(joins.Count==0)return;
        var result=new List<Vector2>();
        for(int i=0;i<ring.Count;i++)
        {
            var a=ring[i];var b=ring[(i+1)%ring.Count];
            result.Add(a);
            if(!joins.TryGetValue((a,b),out var radii))continue;
            // Faces are walked with the selected region on the left, including holes.
            var normal=Vector2.Normalize(new Vector2(b.Y-a.Y,a.X-b.X));
            result.Add(a+normal*radii.Item1);
            result.Add(b+normal*radii.Item2);
        }
        ring.Clear();ring.AddRange(result);
    }
}
