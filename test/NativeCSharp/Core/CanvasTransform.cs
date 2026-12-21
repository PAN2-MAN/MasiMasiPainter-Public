using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;
public enum CanvasTransform { Clockwise, Counterclockwise, FlipHorizontal, FlipVertical }
public sealed partial class Paper
{
    // A new layer keeps the original intact for document undo.
    public Paper TransformCanvas(CanvasTransform operation)
    {
        if(HasEffect)return TransformEffect(operation);
        Vector2 Map(Vector2 p)=>operation switch{
            CanvasTransform.Clockwise=>new(Height-p.Y,p.X),
            CanvasTransform.Counterclockwise=>new(p.Y,Width-p.X),
            CanvasTransform.FlipHorizontal=>new(Width-p.X,p.Y),
            _=>new(p.X,Height-p.Y)
        };
        bool rotate=operation is CanvasTransform.Clockwise or CanvasTransform.Counterclockwise;
        var result=new Paper(IsVector,rotate?Height:Width,rotate?Width:Height){Frame=rotate&&Frame is {} grid?grid with{GapX=grid.GapY,GapY=grid.GapX,Columns=grid.Rows,Rows=grid.Columns,Strip=false}:Frame,Caption=Caption?.Transform(operation,Width,Height),Name=Name,IsFolder=IsFolder,GroupId=GroupId,FolderId=FolderId,Clipping=Clipping,AlphaLock=AlphaLock,BlendMode=BlendMode,Visible=Visible,Locked=Locked,LayerOpacity=LayerOpacity};
        if(IsVector){
            foreach(var s in shapes){
                var pts=new List<InkPoint>();
                foreach(var p in s.Points){var q=Map(Position(p));pts.Add(p with {X=q.X,Y=q.Y});}
                var style=s.Style;
                float angle=style.Angle;
                if(operation==CanvasTransform.Clockwise)angle+=MathF.PI/2;
                else if(operation==CanvasTransform.Counterclockwise)angle-=MathF.PI/2;
                else if(operation==CanvasTransform.FlipHorizontal)angle=MathF.PI-angle;
                else angle=-angle;
                List<BezierNode>? nodes=null;
                if(s.Nodes!=null){
                    nodes=new();foreach(var n in s.Nodes)nodes.Add(n with {Position=Map(n.Position),In=Map(n.In),Out=Map(n.Out)});
                }
                result.shapes.Add(new(style with {Angle=angle},pts,new List<int>(s.Rings).ToArray(),s.Id){Nodes=nodes?.AsReadOnly(),BezierClosed=s.BezierClosed});
            }
            result.Rebuild();return result;
        }
        foreach(var (key,data) in Pixels){
            bodies.TryGetValue(key,out var mask);
            for(int i=0;i<data.Length;i++){
                uint color=data[i];if(color==0)continue;
                int x=key.x*Tile+i%Tile,y=key.y*Tile+i/Tile;
                if(x>=Width || y>=Height)continue;
                // Pixel centers follow the same transform as vector coordinates.
                var q=Map(new(x+.5f,y+.5f));int u=(int)q.X,v=(int)q.Y;
                if((uint)u>=result.Width || (uint)v>=result.Height)continue;
                var k=(u/Tile,v/Tile);
                if(!result.Pixels.TryGetValue(k,out var dest))result.Pixels[k]=dest=new uint[Tile*Tile];
                dest[v%Tile*Tile+u%Tile]=color;result.Dirty.Add(k);
                if(mask?[i]==true){
                    if(!result.bodies.TryGetValue(k,out var mapped))result.bodies[k]=mapped=new(Tile*Tile);
                    mapped[v%Tile*Tile+u%Tile]=true;
                }
            }
        }
        foreach(var path in Paths){
            var copy=new InkPath();foreach(var p in path)copy.Add(Map(p));
            copy.Radii.AddRange(path.Radii);result.Paths.Add(copy);
        }
        return result;
    }
}
