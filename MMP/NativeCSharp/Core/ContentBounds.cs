namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    // Half-open bounds of pixels with nonzero alpha, including rasterized vector strokes.
    public (int x,int y,int width,int height)? ContentBounds()
    {
        int minX=Width,minY=Height,maxX=-1,maxY=-1;
        foreach(var (key,tile) in Pixels){
            int ox=key.x*Tile,oy=key.y*Tile,w=System.Math.Min(Tile,Width-ox),h=System.Math.Min(Tile,Height-oy);
            if(ox<0 || oy<0 || w<=0 || h<=0)continue;
            if(ox>=minX && oy>=minY && ox+w-1<=maxX && oy+h-1<=maxY)continue;
            int top=0;
            for(;top<h;top++){
                int x=0;for(;x<w && (tile[top*Tile+x]>>24)==0;x++){}
                if(x<w)break;
            }
            if(top==h)continue;
            int bottom=h-1;
            for(;bottom>top;bottom--){
                int x=0;for(;x<w && (tile[bottom*Tile+x]>>24)==0;x++){}
                if(x<w)break;
            }
            int left=0,right=w-1;
            for(;left<right;left++){
                int y=top;for(;y<=bottom && (tile[y*Tile+left]>>24)==0;y++){}
                if(y<=bottom)break;
            }
            for(;right>left;right--){
                int y=top;for(;y<=bottom && (tile[y*Tile+right]>>24)==0;y++){}
                if(y<=bottom)break;
            }
            minX=System.Math.Min(minX,ox+left);maxX=System.Math.Max(maxX,ox+right);
            minY=System.Math.Min(minY,oy+top);maxY=System.Math.Max(maxY,oy+bottom);
        }
        return maxX<minX?null:(minX,minY,maxX-minX+1,maxY-minY+1);
    }
}
