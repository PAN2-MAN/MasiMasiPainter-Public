using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public void Restyle(IEnumerable<(int shape,int point)> selection,uint color,float width,byte alpha,Tip? brush=null)
    {
        if(!IsVector || Locked || !Visible || draft!=null || width<=0 || brush==Tip.Eraser)return;
        var ids=new HashSet<int>();
        foreach(var item in selection)ids.Add(item.shape);
        var after=shapes.ToArray();bool changed=false;
        foreach(int i in ids)
        {
            if((uint)i>=after.Length || after[i].IsFill)continue;
            var s=after[i];float ratio=width/Math.Max(.01f,s.Style.Width);
            var pts=new List<InkPoint>(s.Points.Count);
            foreach(var p in s.Points)pts.Add(p with {Radius=p.Radius*ratio});
            after[i]=new(s.Style with {Color=color,Alpha=alpha,Width=width,Tip=brush??s.Style.Tip},pts,null,s.Id){Nodes=s.Nodes,BezierClosed=s.BezierClosed};
            changed=true;
        }
        if(!changed)return;
        var edit=new Edit(0,null,null,shapes.ToArray(),after);
        ApplyEdit(edit,true);RecordVector(edit);
    }
    public void Transform(IReadOnlyCollection<(int shape,int point)> selection,Matrix3x2 matrix,float radiusScale=1)
    {
        if(!IsVector || draft!=null || selection.Count==0 || !float.IsFinite(radiusScale) || radiusScale<=0)
            return;
        var chosen=new HashSet<(int,int)>(selection);
        var before=shapes.ToArray();
        var after=(VectorShape[])before.Clone();
        bool changed=false;
        for(int i=0;i<after.Length;i++)
        {
            var s=before[i];var points=new InkPoint[s.Points.Count];bool edited=false;
            for(int j=0;j<points.Length;j++)
            {
                var p=s.Points[j];
                if(chosen.Contains((i,-1)) || chosen.Contains((i,j)))
                {
                    var q=Vector2.Transform(new(p.X,p.Y),matrix);
                    if(!float.IsFinite(q.X)||!float.IsFinite(q.Y))throw new ArgumentException("Invalid transform");
                    p=p with {X=q.X,Y=q.Y,Radius=p.Radius*radiusScale};edited=true;
                }
                points[j]=p;
            }
            if(!edited)continue;
            var style=chosen.Contains((i,-1))?s.Style with {Width=s.Style.Width*radiusScale}:s.Style;
            var mapped=new VectorShape(style,points,new List<int>(s.Rings).ToArray(),s.Id);
            if(s.Nodes!=null && chosen.Contains((i,-1))){
                var nodes=new List<BezierNode>();
                foreach(var n in s.Nodes)nodes.Add(n with {Position=Vector2.Transform(n.Position,matrix),In=Vector2.Transform(n.In,matrix),Out=Vector2.Transform(n.Out,matrix)});
                // Fragment maps sample indices to cubic parameters using the transformed lengths.
                mapped=new(style,SampleBezier(nodes,style.Width/2,s.BezierClosed),null,s.Id){Nodes=nodes.AsReadOnly(),BezierClosed=s.BezierClosed};
            }
            after[i]=mapped;changed=true;
        }
        if(!changed)return;
        var edit=new Edit(0,null,null,before,after);
        ApplyEdit(edit,true);RecordVector(edit);
    }
    public void ReplacePoint(int shape,int point,InkPoint replacement)
    {
        if(!IsVector || draft!=null)return;
        var s=shapes[shape];
        var points=new List<InkPoint>(s.Points);points[point]=replacement;
        SetShape(shape,new(s.Style,points,new List<int>(s.Rings).ToArray(),s.Id));
    }
}


