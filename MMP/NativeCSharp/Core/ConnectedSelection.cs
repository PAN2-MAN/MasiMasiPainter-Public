using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;

public static class ConnectedSelection
{
    private static Vector2 P(InkPoint p)=>new(p.X,p.Y);
    private static float Distance(Vector2 p,Vector2 a,Vector2 b){
        var d=b-a;
        return Vector2.Distance(p,a+d*(d.LengthSquared()==0?0:Math.Clamp(Vector2.Dot(p-a,d)/d.LengthSquared(),0,1)));
    }
    private static float Cross(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
    public static bool Touches(VectorShape a,VectorShape b,float margin){
        if(a.IsFill || b.IsFill || margin<0)return false;
        for(int i=0;i<a.Points.Count;i++)for(int j=0;j<b.Points.Count;j++){
            var p=a.Points[i];var q=a.Points[Math.Min(i+1,a.Points.Count-1)];
            var u=b.Points[j];var v=b.Points[Math.Min(j+1,b.Points.Count-1)];
            var x=P(p);var y=P(q);var z=P(u);var w=P(v);
            float den=Cross(y-x,w-z);
            if(Math.Abs(den)>1e-6f){
                float t=Cross(z-x,w-z)/den,s=Cross(z-x,y-x)/den;
                if(t>=0 && t<=1 && s>=0 && s<=1)return true;
            }
            float r=Math.Max(p.Radius,q.Radius)+Math.Max(u.Radius,v.Radius)+margin;
            if(Math.Min(Math.Min(Distance(x,z,w),Distance(y,z,w)),Math.Min(Distance(z,x,y),Distance(w,x,y)))<=r)return true;
        }
        return false;
    }
    public static HashSet<int> Expand(IReadOnlyList<VectorShape> shapes,IEnumerable<int> seeds,float margin){
        var found=new HashSet<int>();var queue=new Queue<int>();
        foreach(int i in seeds)if(i>=0 && i<shapes.Count && !shapes[i].IsFill && found.Add(i))queue.Enqueue(i);
        while(queue.TryDequeue(out int i))
            for(int j=0;j<shapes.Count;j++)
                if(!found.Contains(j) && Touches(shapes[i],shapes[j],margin)){found.Add(j);queue.Enqueue(j);}
        return found;
    }
}
