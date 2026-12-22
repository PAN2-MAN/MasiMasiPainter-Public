using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public void MeshWarp(IReadOnlyCollection<(int shape,int point)> selection,Vector2 tl,Vector2 tr,Vector2 bl,Vector2 br)
    {
        var next=MeshPreview(selection,tl,tr,bl,br);
        if(next==null)return;
        var old=shapes.ToArray();
        var edit=new Edit(0,null,null,old,next);ApplyEdit(edit,true);RecordVector(edit);
    }
    public VectorShape[]? MeshPreview(IReadOnlyCollection<(int shape,int point)> selection,Vector2 tl,Vector2 tr,Vector2 bl,Vector2 br)
    {
        if(!IsVector || Locked || !Visible || draft!=null)return null;
        var ids=new HashSet<int>();foreach(var (i,_) in selection)if((uint)i<shapes.Count)ids.Add(i);
        if(ids.Count==0)return null;
        float l=float.MaxValue,t=float.MaxValue,r=float.MinValue,b=float.MinValue;
        foreach(int i in ids)foreach(var p in shapes[i].Points){
            l=Math.Min(l,p.X);r=Math.Max(r,p.X);t=Math.Min(t,p.Y);b=Math.Max(b,p.Y);
        }
        if(r-l<.001f || b-t<.001f)return null;
        Vector2 Map(Vector2 p){
            float u=(p.X-l)/(r-l),v=(p.Y-t)/(b-t);
            return Vector2.Lerp(Vector2.Lerp(tl,tr,u),Vector2.Lerp(bl,br,u),v);
        }
        var old=shapes.ToArray();var next=(VectorShape[])old.Clone();
        foreach(int i in ids){
            var s=old[i];var pts=new List<InkPoint>();
            foreach(var p in s.Points){var q=Map(new(p.X,p.Y));pts.Add(p with {X=q.X,Y=q.Y});}
            List<BezierNode>? nodes=null;
            if(s.Nodes!=null){
                nodes=new();
                foreach(var n in s.Nodes)nodes.Add(n with {Position=Map(n.Position),In=Map(n.In),Out=Map(n.Out)});
                pts=SampleBezier(nodes,s.Style.Width/2,s.BezierClosed);
            }
            next[i]=new(s.Style,pts,new List<int>(s.Rings).ToArray(),s.Id){Nodes=nodes?.AsReadOnly(),BezierClosed=s.BezierClosed};
        }
        return next;
    }
}
