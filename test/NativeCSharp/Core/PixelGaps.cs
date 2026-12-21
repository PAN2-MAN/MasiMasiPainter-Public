using System;
using System.Collections.Generic;
using System.Threading;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    // Match flat, aligned stroke ends. Only the central stop blocks traversal.
    private void PixelGaps(int gap,HashSet<int> walls,List<(int key,System.Numerics.Vector2 point,float radius)> patches,CancellationToken token,bool curved,Func<int,int,uint>? composite=null)
    {
        bool Ink(int x,int y)=>(uint)x<Width&&(uint)y<Height&&(composite==null?At(x,y):composite(x,y))>>24!=0;
        // Track short cross sections behind each end to estimate the tangent.
        void TryCurve(int x,int y,bool swap)
        {
            bool AtOffset(int u,int v)=>swap?Ink(x+v,y+u):Ink(x+u,y+v);
            if(AtOffset(0,-1)||AtOffset(1,0)||!AtOffset(0,0))return;
            bool Section(int u,int v,out float center,out int width){
                center=0;width=0;
                if(!AtOffset(u,v)){
                    if(AtOffset(u,v-1))v--;
                    else if(AtOffset(u,v+1))v++;
                    else return false;
                }
                int a=v,b=v;
                while(v-a<32&&AtOffset(u,a-1))a--;
                while(b-v<32&&AtOffset(u,b+1))b++;
                center=(a+b)*.5f;width=b-a+1;
                return width<=32;
            }
            bool TipAt(int u,int v,int inward,out float center,out int width,out float slope){
                slope=0;
                if(!Section(u,v,out center,out width))return false;
                for(int j=0;j<width;j++)if(AtOffset(u-inward,v+j))return false;
                float c=center;
                int reach=Math.Max(8,width);
                for(int i=1;i<=reach;i++){
                    if(!Section(u+i*inward,(int)MathF.Round(c),out float next,out int w)||
                       Math.Abs(w-width)>1||Math.Abs(next-c)>1.5f)return false;
                    c=next;
                }
                slope=(c-center)/(reach*inward);
                return Math.Abs(slope)<=1.1f;
            }
            if(!TipAt(0,0,-1,out float start,out int w0,out float s0))return;
            for(int d=2;d<=gap+1;d++){
                int predicted=(int)MathF.Round(d*s0),range=1+d/3;
                for(int v=predicted-range;v<=predicted+range;v++){
                    if(!AtOffset(d,v)||AtOffset(d,v-1)||!TipAt(d,v,1,out float end,out int w1,out float s1))continue;
                    float slope=(end-start)/d;
                    if(Math.Abs(w1-w0)>1||Math.Abs(slope)>1||Math.Abs(slope-s0)>.32f||
                       Math.Abs(slope-s1)>.32f||Math.Abs(slope-(s0+s1)*.5f)>.14f||
                       (d-1)*MathF.Sqrt(1+slope*slope)>gap||s0==0&&s1==0)continue;
                    float Center(float t)=>start+t*(end-start)+d*t*(1-t)*((1-t)*(s0-slope)-t*(s1-slope));
                    float radius=(Math.Min(w0,w1)-1)*.5f/MathF.Sqrt(1+slope*slope);
                    for(int i=1;i<=d;i++){
                        float c=Center((float)i/d);
                        int cross=(swap?x:y)+(int)MathF.Round(c);
                        if(cross<0||cross>=(swap?Width:Height))return;
                        if(Math.Abs(MathF.Round(c)-MathF.Round(Center((float)(i-1)/d)))>1)return;
                        if(i==d)break;
                        for(int j=(int)MathF.Floor(c-radius);j<=MathF.Ceiling(c+radius);j++)
                            if(AtOffset(i,j))return;
                    }
                    for(int i=1;i<d;i++){
                        float c=Center((float)i/d);
                        float px=x+(swap?c:i),py=y+(swap?i:c);
                        int offset=(int)MathF.Round(c);
                        int key=(y+(swap?i:offset))*Limit+x+(swap?offset:i);
                        if(walls.Add(key))patches.Add((key,new(px+.5f,py+.5f),radius));
                    }
                    return;
                }
            }
        }
        void TryEnd(int x,int y,int dx,int dy)
        {
            bool Has(int along,int across)=>Ink(x+along*dx+across*dy,y+along*dy+across*dx);
            if((composite!=null&&!Has(0,0))||Has(1,0)||Has(0,-1)||!Has(-1,0))return;
            int width=1;
            while(width<=32&&Has(0,width))width++;
            if(width>32)return;
            int end=1;
            while(end<=gap&&!Has(end,0))end++;
            if(!Has(end,0)||Has(end,-1)||Has(end,width))return;
            // Reject sides of parallel lines and incomplete cuts.
            int support=Math.Max(3,width);
            for(int i=0;i<=support;i++){
                if(Has(-i,-1)||Has(-i,width)||Has(end+i,-1)||Has(end+i,width))return;
                for(int j=0;j<width;j++)if(!Has(-i,j)||!Has(end+i,j))return;
            }
            for(int i=1;i<end;i++)for(int j=0;j<width;j++)if(Has(i,j))return;
            for(int i=1;i<end;i++){
                int u=x+i*dx,v=y+i*dy;
                int key=(v+width/2*dx)*Limit+u+width/2*dy;
                walls.Add(key);
                patches.Add((key,new(u+.5f+(width-1)*.5f*dy,v+.5f+(width-1)*.5f*dx),(width-1)*.5f));
            }
        }
        foreach(var ((tx,ty),tile) in Pixels){
            token.ThrowIfCancellationRequested();
            for(int i=0;i<tile.Length;i++){
                if(tile[i]>>24==0)continue;
                int x=tx*Tile+i%Tile,y=ty*Tile+i/Tile;
                if(x>=Width||y>=Height)continue;
                if(i%Tile==Tile-1||tile[i+1]>>24==0){TryEnd(x,y,1,0);if(curved)TryCurve(x,y,false);}
                if(i>=tile.Length-Tile||tile[i+Tile]>>24==0){TryEnd(x,y,0,1);if(curved)TryCurve(x,y,true);}
            }
        }
    }
}
