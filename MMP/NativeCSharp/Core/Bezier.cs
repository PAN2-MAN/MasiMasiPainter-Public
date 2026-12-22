using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;
public readonly record struct BezierNode(Vector2 Position,Vector2 In,Vector2 Out,bool Smooth);
public sealed partial class Paper
{
    public static BezierNode MoveBezierHandle(BezierNode node,bool incoming,Vector2 position,bool independent)
    {
        if(independent)return incoming?node with {In=position,Smooth=false}:node with {Out=position,Smooth=false};
        var opposite=2*node.Position-position;
        return incoming?node with {In=position,Out=opposite,Smooth=true}:node with {Out=position,In=opposite,Smooth=true};
    }
    public static void SplitBezierSegment(List<BezierNode> nodes,int segment,float t,bool closed)
    {
        if(nodes.Count<2 || segment<0 || segment>=(closed?nodes.Count:nodes.Count-1))return;
        t=Math.Clamp(t,0.001f,0.999f);
        int next=(segment+1)%nodes.Count;
        var a=nodes[segment];var b=nodes[next];
        var q0=Vector2.Lerp(a.Position,a.Out,t);
        var q1=Vector2.Lerp(a.Out,b.In,t);
        var q2=Vector2.Lerp(b.In,b.Position,t);
        var r0=Vector2.Lerp(q0,q1,t);var r1=Vector2.Lerp(q1,q2,t);
        var p=Vector2.Lerp(r0,r1,t);
        nodes[segment]=a with {Out=q0};
        nodes[next]=b with {In=q2};
        nodes.Insert(segment+1,new(p,r0,r1,true));
    }
    public static (int segment,float t) NearestBezierSegment(IReadOnlyList<BezierNode> nodes,Vector2 point,bool closed)
    {
        int best=0;float bestT=.5f,dist=float.MaxValue;
        for(int i=0;i<(closed?nodes.Count:nodes.Count-1);i++){
            var a=nodes[i];var b=nodes[(i+1)%nodes.Count];
            for(int j=1;j<64;j++){
                float t=j/64f,u=1-t;
                var p=u*u*u*a.Position+3*u*u*t*a.Out+3*u*t*t*b.In+t*t*t*b.Position;
                float d=Vector2.DistanceSquared(point,p);
                if(d<dist){dist=d;best=i;bestT=t;}
            }
        }
        return (best,bestT);
    }
    public static BezierNode SetNodeSmooth(BezierNode node,bool smooth)
    {
        if(!smooth)return node with {Smooth=false};
        var direction=node.Out-node.Position;
        float length=(node.In-node.Position).Length();
        if(direction.LengthSquared()<1e-8f)direction=node.Position-node.In;
        if(direction.LengthSquared()<1e-8f)return node with {Smooth=true};
        direction=Vector2.Normalize(direction);
        return node with {In=node.Position-direction*length,Out=node.Position+direction*(node.Out-node.Position).Length(),Smooth=true};
    }
    public static List<InkPoint> SampleBezier(IReadOnlyList<BezierNode> nodes,float radius,bool closed)
    {
        var points=new List<InkPoint>();
        if(nodes.Count==0)return points;
        void Add(Vector2 p)=>points.Add(new(p.X,p.Y,radius,1));
        Add(nodes[0].Position);
        int count=closed?nodes.Count:nodes.Count-1;
        for(int i=0;i<count;i++){
            var a=nodes[i];var b=nodes[(i+1)%nodes.Count];
            int steps=CurveSteps(a,b);
            for(int j=1;j<=steps;j++){
                float t=(float)j/steps,u=1-t;
                Add(u*u*u*a.Position+3*u*u*t*a.Out+3*u*t*t*b.In+t*t*t*b.Position);
            }
        }
        return points;
    }
    public void SetBezier(int index,IReadOnlyList<BezierNode> nodes,bool closed,Guid? newId=null)
    {
        if(!IsVector || Locked || !Visible || draft!=null || nodes.Count<2)return;
        var old=shapes.ToArray();var next=new List<VectorShape>(old);
        var style=(uint)index<old.Length?old[index].Style:new InkStyle(0,255,Tip.Round,12,0);
        var pts=SampleBezier(nodes,style.Width/2,closed);
        var shape=new VectorShape(style,pts,null,(uint)index<old.Length?old[index].Id:newId){Nodes=new List<BezierNode>(nodes).AsReadOnly(),BezierClosed=closed};
        if((uint)index<old.Length)next[index]=shape;else next.Add(shape);
        var edit=new Edit(0,null,null,old,next.ToArray());ApplyEdit(edit,true);RecordVector(edit);
    }
}


