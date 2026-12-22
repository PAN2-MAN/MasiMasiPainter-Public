using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public void MoveNearby(Vector2 center,Vector2 delta,float radius,float strength)
    {
        if(!IsVector || Locked || !Visible || draft!=null || radius<=0)return;
        var before=shapes.ToArray();var after=(VectorShape[])before.Clone();bool changed=false;
        for(int i=0;i<before.Length;i++)
        {
            var s=before[i];var pts=new List<InkPoint>();bool moved=false;
            foreach(var p in s.Points)
            {
                float weight=Math.Clamp(1-Vector2.Distance(Position(p),center)/radius,0,1)*Math.Clamp(strength,0,1);
                pts.Add(p with {X=p.X+delta.X*weight,Y=p.Y+delta.Y*weight});
                moved|=weight>0;
            }
            if(!moved)continue;
            after[i]=new(s.Style,pts,new List<int>(s.Rings).ToArray(),s.Id);changed=true;
        }
        if(!changed)return;
        var edit=new Edit(0,null,null,before,after);
        ApplyEdit(edit,true);RecordVector(edit);
    }
    public void SmoothLines(IEnumerable<(int shape,int point)> selection,float strength,bool simplify)
    {
        if(!IsVector || Locked || !Visible || draft!=null)return;
        strength=Math.Clamp(strength,0,1);
        if(strength==0)return;
        var selected=new HashSet<(int,int)>(selection);
        var before=shapes.ToArray();var after=(VectorShape[])before.Clone();bool changed=false;
        for(int i=0;i<before.Length;i++)
        {
            var s=before[i];if(s.IsFill || s.Nodes!=null || s.Points.Count<3)continue;
            bool whole=selected.Contains((i,-1));
            bool any=whole;
            for(int j=1;j<s.Points.Count-1;j++)any|=selected.Contains((i,j));
            if(!any)continue;
            var pts=new List<InkPoint>(s.Points);
            if(simplify && whole)
            {
                var keep=new bool[pts.Count];keep[0]=keep[^1]=true;
                var stack=new Stack<(int a,int b)>();stack.Push((0,pts.Count-1));
                float tolerance=strength*strength*8;
                while(stack.TryPop(out var range))
                {
                    var (a,b)=range;float max=tolerance;int index=-1;
                    for(int j=a+1;j<b;j++)
                    {
                        float d=DistanceToSegment(Position(pts[j]),Position(pts[a]),Position(pts[b]));
                        if(d>max){max=d;index=j;}
                    }
                    if(index<0)continue;
                    keep[index]=true;stack.Push((a,index));stack.Push((index,b));
                }
                var reduced=new List<InkPoint>();
                for(int j=0;j<pts.Count;j++)if(keep[j])reduced.Add(pts[j]);
                pts=reduced;
            }
            else if(!simplify)
            {
                for(int j=1;j<pts.Count-1;j++)
                {
                    if(!whole && !selected.Contains((i,j)))continue;
                    var p=s.Points[j];
                    pts[j]=p with {X=p.X+((s.Points[j-1].X+s.Points[j+1].X)*.5f-p.X)*strength,
                        Y=p.Y+((s.Points[j-1].Y+s.Points[j+1].Y)*.5f-p.Y)*strength};
                }
            }
            else continue;
            if(pts.Count==s.Points.Count && System.Linq.Enumerable.SequenceEqual(pts,s.Points))continue;
            after[i]=new(s.Style,pts,null,s.Id);changed=true;
        }
        if(!changed)return;
        var edit=new Edit(0,null,null,before,after);
        ApplyEdit(edit,true);RecordVector(edit);
    }
}
