using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    private static Vector2 Position(InkPoint p)=>new(p.X,p.Y);
    private static float DistanceToSegment(Vector2 p,Vector2 a,Vector2 b)
    {
        var d=b-a;
        float t=d.LengthSquared()==0?0:Math.Clamp(Vector2.Dot(p-a,d)/d.LengthSquared(),0,1);
        return Vector2.Distance(p,a+t*d);
    }
    private static InkPoint Interpolate(InkPoint a,InkPoint b,float t)=>new(
        a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t,
        a.Radius+(b.Radius-a.Radius)*t,a.Pressure+(b.Pressure-a.Pressure)*t){
            MarkerRoll=StampPath.MixRoll(a.MarkerRoll,b.MarkerRoll,t),
            ResponseAlpha=a.ResponseAlpha+(b.ResponseAlpha-a.ResponseAlpha)*t
        };

    // A gesture is one history entry. Filled contours are handled separately in V09.
    public void EraseVector(IReadOnlyList<InkPoint> gesture,Func<Guid>? newId=null,bool preserveSamples=true)
    {
        if(!IsVector || Locked || !Visible || draft!=null || gesture.Count==0)return;
        bool Removed(InkPoint p)
        {
            for(int k=0;k<gesture.Count;k++)
            {
                var a=gesture[k];var b=gesture[Math.Min(k+1,gesture.Count-1)];
                if(DistanceToSegment(Position(p),Position(a),Position(b))<=Math.Max(a.Radius,b.Radius)+p.Radius)return true;
            }
            return false;
        }
        var before=shapes.ToArray();
        var after=new List<VectorShape>();bool changed=false;
        List<VectorShape>? masks=null;
        foreach(var s in before)
        {
            if(s.IsFill)
            {
                var parts=CutFill(s,masks??=BrushMasks(gesture),newId);
                after.AddRange(parts);changed|=parts.Count!=1 || parts[0]!=s;
            }
            else changed|=CutStroke(s,Removed,after,newId,preserveSamples);
        }
        if(!changed)return;
        var edit=new Edit(0,null,null,before,after.ToArray());
        ApplyEdit(edit,true);RecordVector(edit);
    }
    private static bool CutStroke(VectorShape s,Func<InkPoint,bool> Removed,List<VectorShape> after,Func<Guid>? newId=null,bool preserveSamples=false)
    {
            var ranges=new List<(double start,double end)>();var pieces=new List<List<InkPoint>>();List<InkPoint>? current=null;
            bool cut=false;
            void Add(InkPoint p,double at)
            {
                if(Removed(p)){cut=true;current=null;return;}
                if(current==null){current=new();pieces.Add(current);ranges.Add((at,at));}
                current.Add(p);ranges[^1]=(ranges[^1].start,at);
            }
            Add(s.Points[0],0);
            for(int i=1;i<s.Points.Count;i++)
            {
                var a=s.Points[i-1];var b=s.Points[i];
                float length=Vector2.Distance(Position(a),Position(b));
                float radius=Math.Max(.5f,Math.Min(a.Radius,b.Radius));
                int steps=Math.Max(1,(int)MathF.Ceiling(length/Math.Clamp(radius*.25f,.5f,8)));
                for(int j=1;j<=steps;j++)Add(Interpolate(a,b,(float)j/steps),i-1+(double)j/steps);
            }
            if(!cut){after.Add(s);return false;}
            int index=0;
            foreach(var piece in pieces)
            {
                var range=ranges[index];var id=index++==0?s.Id:newId?.Invoke();
                after.Add(preserveSamples?PreservedLineFragment(s,range.start,range.end,id):Fragment(s,piece,range.start,range.end,id));
            }
            return true;
    }
}

