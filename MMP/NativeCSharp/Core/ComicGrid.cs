using System;
namespace MasiMasiPainter.Core;
public sealed record ComicGrid(int Columns,int Rows,int Margin,int GapX,int GapY,int Stroke,bool White,uint Color,bool Strip=false)
{
    public uint OutsideColor {get;init;}=uint.MaxValue;
    public Paper? Create(int width,int height){
        if(Columns is <1 or >12||Rows is <1 or >12||Margin is <0 or >4500||GapX is <0 or >1000||
            GapY is <0 or >1000||Stroke is <0 or >100||Stroke==0&&!White)return null;
        int insideX=width-2*Margin-GapX*(Columns-1),insideY=height-2*Margin-GapY*(Rows-1);
        int left=Margin;
        if(Strip){
            if(Columns!=1||Rows is <3 or >6)return null;
            insideX=(int)Math.Round(2d*width*insideY/(height*Rows));
            if(insideX>width)return null;
            left=(width-insideX)/2;
        }
        if(insideX/Columns<=Math.Max(1,Stroke)||insideY/Rows<=Math.Max(1,Stroke))return null;
        var page=new Paper(false,width,height){Frame=this,Name="コマ割り"};
        int outer=Stroke/2,inner=Stroke-outer;
        // 0 = gutter, 1 = line, 2 = panel. The border wins where two frames meet.
        byte[] Bands(int length,int count,int inside,int gap,int offset){
            var mask=new byte[length];
            for(int i=0;i<count;i++){
                int start=offset+i*gap+i*inside/count,end=offset+i*gap+(i+1)*inside/count;
                for(int k=Math.Max(0,start-outer);k<Math.Min(length,end+outer);k++)
                    mask[k]=(byte)(k<start+inner||k>=end-inner?1:2);
            }
            return mask;
        }
        var xs=Bands(width,Columns,insideX,GapX,left);var ys=Bands(height,Rows,insideY,GapY,Margin);
        for(int y=0;y<height;y++){
            if(!White&&ys[y]==0)continue;
            for(int x=0;x<width;){
                int stop=Math.Min(width,(x/Paper.Tile+1)*Paper.Tile);
                var key=(x/Paper.Tile,y/Paper.Tile);
                page.Pixels.TryGetValue(key,out var tile);
                for(;x<stop;x++){
                    int kind=Math.Min(xs[x],ys[y]);
                    if(kind==2||kind==0&&!White)continue;
                    if(tile==null){page.Pixels[key]=tile=new uint[Paper.Tile*Paper.Tile];page.Dirty.Add(key);}
                    tile[y%Paper.Tile*Paper.Tile+x%Paper.Tile]=kind==0?OutsideColor:Color|0xff000000;
                }
            }
        }
        return page.Pixels.Count==0?null:page;
    }
}
