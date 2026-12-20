using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;
public enum LiquifyMode { Push, SwirlLeft, SwirlRight, Pinch, Expand, Crystal, Edge, Restore }
public sealed partial class Paper
{
    public bool Liquify(Vector2 center,Vector2 delta,float radius,float strength,LiquifyMode mode,
        IReadOnlyCollection<(int shape,int point)>? selection=null, IReadOnlyList<VectorShape>? original=null)
    {
        if(!IsVector || Locked || !Visible || draft!=null || radius<=0)return true;
        var mask=selection is {Count:>0}?new HashSet<(int,int)>(selection):null;
        var chosen=mask==null?null:new HashSet<int>();
        if(chosen!=null)foreach(var (i,_) in selection!)chosen.Add(i);
        var old=shapes.ToArray();var next=(VectorShape[])old.Clone();bool changed=false;
        float power=Math.Clamp(strength,0,1);
        for(int i=0;i<old.Length;i++){
            if(chosen!=null && chosen.Count>0 && !chosen.Contains(i))continue;
            bool whole=mask==null || mask.Contains((i,-1));
            var s=old[i];var pts=new List<InkPoint>();bool touched=false;
            for(int j=0;j<s.Points.Count;j++){
                var p=s.Points[j];
                if(!whole && !mask!.Contains((i,j))){pts.Add(p);continue;}
                var pos=Position(p);var d=pos-center;
                float distance=d.Length(),w=Math.Clamp(1-distance/radius,0,1)*power;
                if(w<=0){pts.Add(p);continue;}
                var q=pos;
                switch(mode){
                    case LiquifyMode.Push:q+=delta*w;break;
                    case LiquifyMode.SwirlLeft:
                    case LiquifyMode.SwirlRight:
                        float angle=w*2*(mode==LiquifyMode.SwirlLeft?1:-1);
                        q=center+new Vector2(d.X*MathF.Cos(angle)-d.Y*MathF.Sin(angle),d.X*MathF.Sin(angle)+d.Y*MathF.Cos(angle));break;
                    case LiquifyMode.Pinch:q=center+d*(1-w*.8f);break;
                    case LiquifyMode.Expand:q=center+d*(1+w*.8f);break;
                    case LiquifyMode.Crystal:
                        float step=Math.Max(1,radius/12);
                        q=Vector2.Lerp(pos,new(MathF.Round(pos.X/step)*step,MathF.Round(pos.Y/step)*step),w);break;
                    case LiquifyMode.Edge:q+=d*(w*(1-w)*2);break;
                    case LiquifyMode.Restore:
                        if(original!=null && i<original.Count && s.Points.Count==original[i].Points.Count && original[i].Id==s.Id)
                            q=Vector2.Lerp(pos,Position(original[i].Points[j]),w);
                        break;
                }
                touched|=q!=pos;pts.Add(p with {X=q.X,Y=q.Y});
            }
            if(!touched)continue;
            if(s.Nodes!=null)return false; // Reject the entire edit before applying sampled geometry.
            next[i]=new(s.Style,pts,new List<int>(s.Rings).ToArray(),s.Id);changed=true;
        }
        if(!changed)return true;
        var edit=new Edit(0,null,null,old,next);ApplyEdit(edit,true);RecordVector(edit);return true;
    }
}


// Immutable shape references identify edits made outside this tool, including undo.
public sealed class WarpSession
{
    private readonly Paper owner;
    private readonly HashSet<(int shape,int point)> mask;
    private readonly List<VectorShape> baseline;
    private readonly List<VectorShape> current;
    public WarpSession(Paper paper,IEnumerable<(int shape,int point)> selection)
    {
        owner=paper;
        mask=new(selection);
        baseline=new(paper.Shapes);
        current=new(baseline);
    }
    public bool Matches(Paper paper)
    {
        if(owner!=paper || current.Count!=paper.Shapes.Count)return false;
        for(int i=0;i<current.Count;i++)
            if(current[i]!=paper.Shapes[i])return false;
        return true;
    }
    public IReadOnlyList<VectorShape>? Preview(Paper paper,Vector2 center,Vector2 delta,float radius,float strength,LiquifyMode mode)
    {
        if(!Matches(paper))return null;
        var scratch=paper.VectorSnapshot();
        if(!scratch.Liquify(center,delta,radius,strength,mode,mask,baseline))return null;
        return scratch.Shapes;
    }
    public bool Apply(Paper paper,Vector2 center,Vector2 delta,float radius,float strength,LiquifyMode mode)
    {
        if(!Matches(paper))return false;
        if(!paper.Liquify(center,delta,radius,strength,mode,mask,baseline))return false;
        for(int i=0;i<current.Count;i++)current[i]=paper.Shapes[i];
        return true;
    }
}
