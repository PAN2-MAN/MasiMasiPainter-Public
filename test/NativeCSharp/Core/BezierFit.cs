using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public static List<BezierNode> FitBezier(IReadOnlyList<InkPoint> points,float tolerance)
    {
        var result=new List<BezierNode>();
        if(points.Count==0)return result;
        var p=new Vector2[points.Count];
        for(int i=0;i<p.Length;i++)p[i]=new(points[i].X,points[i].Y);
        var keep=new SortedSet<int>{0,p.Length-1};
        var stack=new Stack<(int,int)>();stack.Push((0,p.Length-1));
        while(stack.TryPop(out var range)){
            var (a,b)=range;var d=p[b]-p[a];float len=d.LengthSquared(),best=Math.Max(.1f,tolerance);int split=-1;
            for(int i=a+1;i<b;i++){
                float t=len==0?0:Math.Clamp(Vector2.Dot(p[i]-p[a],d)/len,0,1);
                float distance=Vector2.Distance(p[i],p[a]+t*d);
                if(distance>best){best=distance;split=i;}
            }
            if(split<0)continue;
            keep.Add(split);stack.Push((a,split));stack.Push((split,b));
        }
        var indices=new List<int>(keep);
        for(int j=0;j<indices.Count;j++){
            var pos=p[indices[j]];
            if(j==0 || j==indices.Count-1){result.Add(new(pos,pos,pos,false));continue;}
            var prev=p[indices[j-1]];var next=p[indices[j+1]];
            var a=pos-prev;var b=next-pos;
            bool smooth=a.LengthSquared()>0 && b.LengthSquared()>0 && Vector2.Dot(Vector2.Normalize(a),Vector2.Normalize(b))>.5f;
            var tangent=smooth?(next-prev)/6:Vector2.Zero;
            result.Add(new(pos,pos-tangent,pos+tangent,smooth));
        }
        return result;
    }
    public void ConvertBezier(int index,float tolerance){
        if(!IsVector || Locked || !Visible || draft!=null || (uint)index>=shapes.Count || shapes[index].IsFill)return;
        var shape=shapes[index];if(shape.Nodes!=null)return;
        var pts=shape.Points;
        bool closed=pts.Count>=4 && Vector2.Distance(new(pts[0].X,pts[0].Y),new(pts[^1].X,pts[^1].Y))<=Math.Max(1,tolerance*2);
        var input=new List<InkPoint>(pts);
        if(closed)input.RemoveAt(input.Count-1);
        var fitted=FitBezier(input,tolerance);
        if(fitted.Count<2)return;
        if(closed && fitted.Count>=3){
            // Use neighbors across the seam to keep a smooth loop tangent.
            var first=fitted[0].Position;
            var prev=fitted[^1].Position;
            var next=fitted[1].Position;
            var a=first-prev;var b=next-first;
            if(a.LengthSquared()>0 && b.LengthSquared()>0 &&
               Vector2.Dot(Vector2.Normalize(a),Vector2.Normalize(b))>.5f){
                var tangent=(next-prev)/6;
                fitted[0]=new(first,first-tangent,first+tangent,true);
            }
        }
        SetBezier(index,fitted,closed && fitted.Count>=3);
    }
}

