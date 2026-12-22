using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public enum SymmetryMode { Off, Vertical, Horizontal, Four, RadialFour }
public sealed partial class Paper
{
    public SymmetryMode Symmetry {get;set;}
    private VectorShape Mirror(VectorShape s,bool x,bool y,Guid? id)
    {
        InkPoint Map(InkPoint p)=>p with {X=x?Width-p.X:p.X,Y=y?Height-p.Y:p.Y,MarkerRoll=StampPath.RollDegrees(p.MarkerRoll,x!=y)};
        var pts=new List<InkPoint>();foreach(var p in s.Points)pts.Add(Map(p));
        List<BezierNode>? nodes=null;
        if(s.Nodes!=null){
            System.Numerics.Vector2 V(System.Numerics.Vector2 p)=>new(x?Width-p.X:p.X,y?Height-p.Y:p.Y);
            nodes=new();foreach(var n in s.Nodes)nodes.Add(n with {Position=V(n.Position),In=V(n.In),Out=V(n.Out)});
        }
        return new(s.Style,pts,new List<int>(s.Rings).ToArray(),id){Nodes=nodes?.AsReadOnly(),BezierClosed=s.BezierClosed};
    }
    private void AppendSymmetry(VectorShape shape,Guid[]? replayIds)
    {
        var before=shapes.ToArray();shapes.Add(shape);
        if(Symmetry==SymmetryMode.RadialFour){
            for(int turn=1;turn<4;turn++){
                System.Numerics.Vector2 Rotate(System.Numerics.Vector2 p){
                    var d=p-new System.Numerics.Vector2(Width/2f,Height/2f);
                    for(int k=0;k<turn;k++)d=new(-d.Y,d.X);
                    return d+new System.Numerics.Vector2(Width/2f,Height/2f);
                }
                var pts=new List<InkPoint>();
                foreach(var p in shape.Points){var q=Rotate(new(p.X,p.Y));pts.Add(p with {X=q.X,Y=q.Y});}
                List<BezierNode>? nodes=null;
                if(shape.Nodes!=null){nodes=new();foreach(var n in shape.Nodes)nodes.Add(n with {Position=Rotate(n.Position),In=Rotate(n.In),Out=Rotate(n.Out)});}
                var style=shape.Style with {Angle=shape.Style.Angle+turn*MathF.PI/2};
                shapes.Add(new(style,pts,new List<int>(shape.Rings).ToArray(),replayIds?[turn]){Nodes=nodes?.AsReadOnly(),BezierClosed=shape.BezierClosed});
            }
        }
        if(Symmetry is SymmetryMode.Vertical or SymmetryMode.Four)shapes.Add(Mirror(shape,true,false,replayIds?[shapes.Count-before.Length]));
        if(Symmetry is SymmetryMode.Horizontal or SymmetryMode.Four)shapes.Add(Mirror(shape,false,true,replayIds?[shapes.Count-before.Length]));
        if(Symmetry==SymmetryMode.Four)shapes.Add(Mirror(shape,true,true,replayIds?[shapes.Count-before.Length]));
        // The live stroke is already painted. Render only the new copies.
        for(int i=before.Length+1;i<shapes.Count;i++){
            var copy=shapes[i];StartPaint(copy.Style);
            foreach(var p in copy.Points)PaintPoint(p);
            End();sampler=null;
        }
        RecordRange(before,shapes.ToArray());
    }
}
