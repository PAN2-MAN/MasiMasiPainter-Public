using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    // Vector geometry is translated intact and clipped by the canvas bounds.
    public Paper CropCanvas(int left,int top,int width,int height)
    {
        if(width<1||height<1||width>Limit||height>Limit||HasEffect||Frame!=null)
            throw new ArgumentOutOfRangeException(nameof(width));
        var result=new Paper(IsVector,width,height){
            Name=Name,IsFolder=IsFolder,GroupId=GroupId,FolderId=FolderId,Clipping=Clipping,
            AlphaLock=AlphaLock,BlendMode=BlendMode,Visible=Visible,Locked=Locked,LayerOpacity=LayerOpacity,
            Caption=Caption is {} text?text with{X=text.X-left,Y=text.Y-top}:null
        };
        Vector2 Map(Vector2 p)=>p-new Vector2(left,top);
        if(IsVector){
            foreach(var shape in shapes){
                var points=new List<InkPoint>();
                foreach(var p in shape.Points)points.Add(p with{X=p.X-left,Y=p.Y-top});
                List<BezierNode>? nodes=null;
                if(shape.Nodes!=null){
                    nodes=new();
                    foreach(var n in shape.Nodes)nodes.Add(n with{Position=Map(n.Position),In=Map(n.In),Out=Map(n.Out)});
                }
                result.shapes.Add(new(shape.Style,points,new List<int>(shape.Rings).ToArray(),shape.Id){
                    Nodes=nodes?.AsReadOnly(),BezierClosed=shape.BezierClosed});
            }
            result.Rebuild();return result;
        }
        foreach(var (key,data) in Pixels){
            bodies.TryGetValue(key,out var mask);
            for(int i=0;i<data.Length;i++){
                if(data[i]==0)continue;
                int x=key.x*Tile+i%Tile-left,y=key.y*Tile+i/Tile-top;
                if((uint)x>=width||(uint)y>=height)continue;
                var k=(x/Tile,y/Tile);int pos=y%Tile*Tile+x%Tile;
                if(!result.Pixels.TryGetValue(k,out var dest))result.Pixels[k]=dest=new uint[Tile*Tile];
                dest[pos]=data[i];result.Dirty.Add(k);
                if(mask?[i]==true){
                    if(!result.bodies.TryGetValue(k,out var bits))result.bodies[k]=bits=new(Tile*Tile);
                    bits[pos]=true;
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
