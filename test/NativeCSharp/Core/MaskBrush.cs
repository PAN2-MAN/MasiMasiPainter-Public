using System;
using System.IO;
using System.Collections.Generic;

namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    internal static string MaskCommand(IReadOnlyList<InkPoint> points,bool restore,float size,byte amount){
        using var buffer=new MemoryStream();
        using var w=new BinaryWriter(buffer);
        w.Write(restore);w.Write(size);w.Write(amount);
        foreach(var p in points){w.Write(p.X);w.Write(p.Y);}
        return "brush "+Convert.ToBase64String(buffer.ToArray());
    }

    internal Paper BrushMask(string command){
        using var stream=new MemoryStream(Convert.FromBase64String(command[6..]));
        using var r=new BinaryReader(stream);
        bool restore=r.ReadBoolean();float size=r.ReadSingle();int amount=r.ReadByte();
        if(!float.IsFinite(size)||size<1||size>5000||stream.Length<14||(stream.Length-6)%8!=0)
            throw new InvalidDataException("mask_stroke");
        if(amount==0||restore&&HiddenPixels==null)return this;
        var stroke=new Paper(false,Width,Height);
        stroke.Begin(0,255);
        float px=0,py=0;
        while(stream.Position<stream.Length){
            float x=r.ReadSingle(),y=r.ReadSingle();
            if(!(Math.Abs(x)<=100000&&Math.Abs(y)<=100000))throw new InvalidDataException("mask_position");
            if(stream.Position==14){px=x;py=y;}
            stroke.Line(px,py,size/2,x,y,size/2,Tip.Round);
            px=x;py=y;
        }
        var edge=LegacyBrushEdges?null:EdgeOf(Region);
        LayerMask? next=null;
        foreach(var (key,tile) in stroke.Pixels){
            int x0=key.x*Tile,y0=key.y*Tile;
            for(int y=y0;y<Math.Min(y0+Tile,Height);y++)
            for(int x=x0;x<Math.Min(x0+Tile,Width);x++){
                int i=y*Width+x;
                if(tile[(y-y0)*Tile+x-x0]==0||Region!=null&&!Region[i])continue;
                int old=HiddenPixels?[i]??0;
                int strength=edge!=null&&edge.TryGetValue(i,out var weight)?(amount*weight+8)/16:amount;
                int value=(old*(255-strength)+(restore?0:255*strength)+127)/255;
                if(old==value)continue;
                next??=HiddenPixels==null?new LayerMask(Width*Height):HiddenPixels.Clone();
                next[i]=(byte)value;
            }
        }
        return next==null?this:WithMask(next);
    }
}
