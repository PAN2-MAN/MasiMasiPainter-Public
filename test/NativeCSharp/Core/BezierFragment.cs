using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    private static int CurveSteps(BezierNode a,BezierNode b)
    {
        float length=Vector2.Distance(a.Position,a.Out)+Vector2.Distance(a.Out,b.In)+Vector2.Distance(b.In,b.Position);
        return Math.Clamp((int)MathF.Ceiling(length/3),1,2048);
    }

    // Convert a fractional polyline index back to its original cubic parameter.
    private static VectorShape Fragment(VectorShape s,List<InkPoint> samples,double start,double end,Guid? id)
    {
        var nodes=s.Nodes;
        if(nodes==null || nodes.Count<2 || start>=end)return new(s.Style,samples,null,id);
        var result=new List<BezierNode>();
        int offset=0;
        int count=s.BezierClosed?nodes.Count:nodes.Count-1;
        for(int i=0;i<count;i++){
            var a=nodes[i];var b=nodes[(i+1)%nodes.Count];
            int steps=CurveSteps(a,b);
            float lo=(float)Math.Clamp((start-offset)/steps,0,1);
            float hi=(float)Math.Clamp((end-offset)/steps,0,1);
            offset+=steps;
            if(hi<=lo)continue;
            // A restricted cubic has the same endpoint tangents scaled by its interval.
            (Vector2 point,Vector2 tangent) Eval(float t){
                var x=Vector2.Lerp(a.Position,a.Out,t);
                var y=Vector2.Lerp(a.Out,b.In,t);
                var z=Vector2.Lerp(b.In,b.Position,t);
                var u=Vector2.Lerp(x,y,t);var v=Vector2.Lerp(y,z,t);
                return (Vector2.Lerp(u,v,t),(v-u)*(hi-lo));
            }
            var left=Eval(lo);var right=Eval(hi);
            if(result.Count==0)result.Add(new(left.point,left.point,left.point+left.tangent,a.Smooth));
            else result[^1]=result[^1] with {Out=left.point+left.tangent};
            result.Add(new(right.point,right.point-right.tangent,right.point,b.Smooth));
        }
        if(result.Count<2 || offset!=s.Points.Count-1)return new(s.Style,samples,null,id);
        return new(s.Style,SampleBezier(result,s.Style.Width/2,false),null,id){Nodes=result.AsReadOnly()};
    }
}
