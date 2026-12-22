using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    // A lazy area-filtered view of the layer as it was at pen-down.
    internal sealed class WetSource
    {
        private readonly Paper page;
        private readonly int width,height;
        private readonly Dictionary<int,Vector4> cells=new();
        internal WetSource(Paper page,bool high){
            this.page=page;
            int longest=Math.Max(page.Width,page.Height),limit=Math.Min(longest,high?768:384);
            width=(page.Width*limit+longest-1)/longest;
            height=(page.Height*limit+longest-1)/longest;
        }
        // RGB weighted by byte alpha, with mean byte alpha in W.
        internal Vector4 Read(float x,float y){
            if(x<0||y<0||x>=page.Width||y>=page.Height)return default;
            int u=(int)(x*width/page.Width),v=(int)(y*height/page.Height);
            int id=v*width+u;
            if(cells.TryGetValue(id,out var value))return value;
            int left=u*page.Width,right=left+page.Width,top=v*page.Height,bottom=top+page.Height;
            long red=0,green=0,blue=0,alpha=0;
            for(int j=top/height;j*height<bottom;j++){
                int dy=Math.Min(bottom,(j+1)*height)-Math.Max(top,j*height);
                for(int i=left/width;i*width<right;){
                    var key=(i/Tile,j/Tile);
                    int end=Math.Min((right+width-1)/width,(key.Item1+1)*Tile);
                    if((page.before==null||!page.before.TryGetValue(key,out var pixels))&&!page.Pixels.TryGetValue(key,out pixels)
                        ||ReferenceEquals(pixels,EmptyTile)){i=end;continue;}
                    for(;i<end;i++){
                        uint c=pixels[j%Tile*Tile+i%Tile];
                        long w=(long)(c>>24)*dy*(Math.Min(right,(i+1)*width)-Math.Max(left,i*width));
                        alpha+=w;red+=(c&255)*w;green+=(c>>8&255)*w;blue+=(c>>16&255)*w;
                    }
                }
            }
            value=new Vector4(red,green,blue,alpha)/(page.Width*page.Height);
            if(cells.Count>=4096)cells.Clear();
            cells[id]=value;
            return value;
        }
    }
}
