using System;
using System.Collections.Generic;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public string Name { get; set; } = "";
    public bool Visible { get; set; } = true;
    public bool Locked { get; set; }
    private float layerOpacity=1;
    public float LayerOpacity { get=>layerOpacity; set=>layerOpacity=Math.Clamp(value,0,1); }

    public Paper Duplicate(Guid? layerId=null)
    {
        var result=new Paper(IsVector,Width,Height){StackFilter=StackFilter,Original=Original,Unmasked=Unmasked,Adjustment=Adjustment,HiddenPixels=HiddenPixels,effectArea=effectArea,Frame=Frame,Caption=Caption,GroupId=layerId??Guid.NewGuid(),Name=Name+" のコピー",Visible=true,LayerOpacity=LayerOpacity,IsFolder=IsFolder,FolderId=FolderId,Clipping=Clipping,AlphaLock=AlphaLock,BlendMode=BlendMode};
        if(IsVector)
        {
            var bytes=result.GroupId.ToByteArray();
            int seed=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes);
            foreach(var shape in shapes){
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes,unchecked(seed+result.shapes.Count+1));
                result.shapes.Add(new VectorShape(shape.Style,shape.Points,new List<int>(shape.Rings).ToArray(),new Guid(bytes)){Nodes=shape.Nodes,BezierClosed=shape.BezierClosed});
            }
            result.Rebuild();
        }
        else
        {
            foreach(var pair in bodies)result.bodies.Add(pair.Key,pair.Value);
            foreach(var (key,data) in Pixels)
            {
                result.Pixels[key]=(uint[])data.Clone();
                result.Dirty.Add(key);
            }
            foreach(var path in Paths)
            {
                var copy=new InkPath();
                copy.AddRange(path);copy.Radii.AddRange(path.Radii);
                result.Paths.Add(copy);
            }
        }
        return result;
    }
}
