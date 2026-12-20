using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    private static IEnumerable<List<Vector2>> Loops(VectorShape s)
    {
        int i=0;
        foreach(int n in s.Rings)
        {
            var ring=new List<Vector2>(n);
            for(int j=0;j<n;j++)ring.Add(Position(s.Points[i++]));
            yield return ring;
        }
    }
    private static void AddLoop(Faces graph,List<Vector2> ring)
    {
        var a=ring[^1];
        foreach(var b in ring){graph.Add(a,b);a=b;}
    }
    private static List<VectorShape> BrushMasks(IReadOnlyList<InkPoint> gesture)
    {
        var masks=new List<VectorShape>();
        for(int i=0;i<Math.Max(1,gesture.Count-1);i++)
        {
            var a=gesture[i];var b=gesture[Math.Min(i+1,gesture.Count-1)];
            float radius=Math.Max(a.Radius,b.Radius);
            float angle=MathF.Atan2(b.Y-a.Y,b.X-a.X);
            int steps=Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(radius)*4),12,160);
            var pts=new List<InkPoint>();
            for(int side=0;side<2;side++)
            for(int j=0;j<=steps;j++)
            {
                float theta=angle+MathF.PI*(side-.5f+(float)j/steps);
                var p=side==0?b:a;
                pts.Add(new(p.X+radius*MathF.Cos(theta),p.Y+radius*MathF.Sin(theta),0,1));
            }
            masks.Add(new(new(0,255,Tip.Round,1,0),pts,new[]{pts.Count}));
        }
        return masks;
    }

    private static List<VectorShape> CutFill(VectorShape original,List<VectorShape> masks,Func<Guid>? newId=null)
    {
        static (Vector2 min,Vector2 max) Bounds(VectorShape shape)
        {
            var lo=Position(shape.Points[0]);var hi=lo;
            foreach(var pt in shape.Points){lo=Vector2.Min(lo,Position(pt));hi=Vector2.Max(hi,Position(pt));}
            return (lo,hi);
        }
        var bounds=Bounds(original);
        var active=new List<(VectorShape shape,Vector2 min,Vector2 max)>();
        foreach(var mask in masks)
        {
            var (lo,hi)=Bounds(mask);
            if(hi.X<=bounds.min.X || hi.Y<=bounds.min.Y || lo.X>=bounds.max.X || lo.Y>=bounds.max.Y)continue;
            active.Add((mask,lo,hi));
        }
        if(active.Count==0)return new(){original};
        var graph=new Faces();
        foreach(var loop in Loops(original))AddLoop(graph,loop);
        foreach(var m in active)foreach(var loop in Loops(m.shape))AddLoop(graph,loop);
        bool Keep(Vector2 p)
        {
            if(!VectorSelection.Hit(p,original,0))return false;
            foreach(var m in active)
                if(p.X>=m.min.X && p.Y>=m.min.Y && p.X<=m.max.X && p.Y<=m.max.Y &&
                    VectorSelection.Hit(p,m.shape,0))return false;
            return true;
        }
        var loops=graph.Boundaries(Keep);
        var parts=new List<(List<Vector2> ring,double area,List<int> sizes)>();
        var holes=new List<List<Vector2>>();
        foreach(var ring in loops)
        {
            double area=0;var a=ring[^1];
            foreach(var b in ring){area+=(double)a.X*b.Y-(double)b.X*a.Y;a=b;}
            if(area>0)parts.Add((ring,area,new(){ring.Count}));
            else holes.Add(ring);
        }
        parts.Sort((a,b)=>a.area.CompareTo(b.area));
        foreach(var hole in holes)
        {
            bool found=false;
            foreach(var part in parts)
            {
                if(!Faces.Contains(part.ring.GetRange(0,part.sizes[0]),hole[0]))continue;
                part.ring.AddRange(hole);part.sizes.Add(hole.Count);found=true;break;
            }
            if(!found)throw new InvalidOperationException("穴の外周を検出できません");
        }
        var result=new List<VectorShape>();
        foreach(var part in parts)
            result.Add(new(original.Style,part.ring.ConvertAll(p=>new InkPoint(p.X,p.Y,0,1)),part.sizes.ToArray(),result.Count==0?original.Id:newId?.Invoke()));
        return result;
    }

    private bool CutAndPaint(VectorShape mask,bool erase,int insert,VectorShape? border=null,bool cutLines=false,Func<Guid>? newId=null)
    {
        var next=new List<VectorShape>();
        var masks=new List<VectorShape>{mask};
        for(int i=0;i<=shapes.Count;i++)
        {
            if(i==insert && !erase)next.Add(mask);
            if(i==shapes.Count)break;
            var s=shapes[i];
            if(s.IsFill && (erase || i<insert))next.AddRange(CutFill(s,masks,newId));
            else if(cutLines && !s.IsFill)CutStroke(s,p=>VectorSelection.Hit(Position(p),mask,0),next);
            else next.Add(s);
        }
        if(!erase && border!=null)next.Add(border);
        var edit=new Edit(0,null,null,shapes.ToArray(),next.ToArray());
        ApplyEdit(edit,true);RecordVector(edit);return true;
    }
}
