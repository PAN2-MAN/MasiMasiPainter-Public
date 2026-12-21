using System;
using System.IO;
namespace MasiMasiPainter.Core;
public sealed record TextSpec(string Content,int X,int Y,int Size,bool Vertical,int Leading,int Spacing,int Align,
    bool Bold,bool Italic,bool Underline,bool Strike,int Outline,uint Color,uint Edge,int Angle=0,bool Mirror=false)
{
    public TextSpec Transform(CanvasTransform op,int w,int h){
        return op switch{
            CanvasTransform.Clockwise=>this with{X=h-Y,Y=X,Angle=(Angle+1)%4},
            CanvasTransform.Counterclockwise=>this with{X=Y,Y=w-X,Angle=(Angle+3)%4},
            CanvasTransform.FlipHorizontal=>this with{X=w-X,Angle=(4-Angle)%4,Mirror=!Mirror},
            _=>this with{Y=h-Y,Angle=(6-Angle)%4,Mirror=!Mirror}
        };
    }
    internal void Save(BinaryWriter w){
        w.Write(Content);w.Write(X);w.Write(Y);w.Write(Size);w.Write(Vertical);w.Write(Leading);w.Write(Spacing);w.Write(Align);
        w.Write(Bold);w.Write(Italic);w.Write(Underline);w.Write(Strike);w.Write(Outline);w.Write(Color);w.Write(Edge);w.Write(Angle);w.Write(Mirror);
    }
    internal static TextSpec Read(BinaryReader r){
        var t=new TextSpec(r.ReadString(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),r.ReadBoolean(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),
            r.ReadBoolean(),r.ReadBoolean(),r.ReadBoolean(),r.ReadBoolean(),r.ReadInt32(),r.ReadUInt32(),r.ReadUInt32(),r.ReadInt32(),r.ReadBoolean());
        if(t.Content.Length is <1 or >10000||t.Size is <1 or >1000||t.Angle is <0 or >3||t.Align is <0 or >2||
            t.Leading is <50 or >400||t.Spacing is <-900 or >3000||t.Outline is <0 or >100||
            Math.Abs((long)t.X)>10000000||Math.Abs((long)t.Y)>10000000)throw new InvalidDataException("文字設定が不正です");
        return t;
    }
}
public sealed partial class Paper
{
    public TextSpec? Caption {get;set;}
    public void TextPixel(int x,int y,uint color,byte coverage){
        if((uint)x>=Width||(uint)y>=Height||coverage==0)return;
        var key=(x/Tile,y/Tile);
        if(!Pixels.TryGetValue(key,out var tile)){
            Pixels[key]=tile=new uint[Tile*Tile];Dirty.Add(key);
        }
        int i=y%Tile*Tile+x%Tile;
        tile[i]=coverage==255?color|0xff000000:Composite(tile[i],color|0xff000000,coverage/255f,LayerBlend.Normal);
    }
}
