using System;
using System.Collections;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public static (int x,int y) SnapComic(int x,int y,int u,int v){
        double t=Math.Tan(Math.PI/18);
        if(Math.Abs(v-y)<=Math.Abs(u-x)*t)v=y;
        else if(Math.Abs(u-x)<=Math.Abs(v-y)*t)u=x;
        return (u,v);
    }
    public int EditComic(int x,int y,int u,int v,int tolerance,int gx,int gy,int stroke,bool white,uint color,bool remove){
        if(IsVector||IsFolder||Locked||AlphaLock||Caption!=null||Region!=null||stroke is <1 or >100||
            gx is <0 or >1000||gy is <0 or >1000||tolerance is <0 or >2000||
            Math.Abs((long)x)>100000||Math.Abs((long)y)>100000||Math.Abs((long)u)>100000||Math.Abs((long)v)>100000)return 0;
        (u,v)=SnapComic(x,y,u,v);
        double dx=u-x,dy=v-y,len=Math.Sqrt(dx*dx+dy*dy);
        if(!remove&&len<1)return 0;
        dx/=Math.Max(1,len);dy/=Math.Max(1,len);
        double gap=Math.Sqrt(dy*dy*gx*gx+dx*dx*gy*gy);
        double outer=(gap+stroke)/2,inner=(gap-stroke)/2;
        var seen=new BitArray(Width*Height);
        var spans=new List<(int row,int l,int r)>();
        bool Open(int a,int b)=>a>=0&&a<Width&&b>=0&&b<Height&&At(a,b)>>24<128;
        void Collect(int a,int b){
            if(!Open(a,b)||seen[b*Width+a])return;
            int start=spans.Count;
            void Row(int i,int j){
                int l=i,r=i;
                while(l>0&&Open(l-1,j))l--;
                while(r+1<Width&&Open(r+1,j))r++;
                for(int k=l;k<=r;k++)seen[j*Width+k]=true;
                spans.Add((j,l,r));
            }
            Row(a,b);
            for(int i=start;i<spans.Count;i++){
                var (j,l,r)=spans[i];
                if(l==0||r==Width-1||j==0||j==Height-1){spans.RemoveRange(start,spans.Count-start);return;}
                for(int h=j-1;h<=j+1;h+=2)
                    for(int k=l;k<=r;k++)if(!seen[h*Width+k]&&Open(k,h)){Row(k,h);k=spans[^1].r;}
            }
        }
        if(remove)Collect(x,y);
        else{
            double first=double.NaN;
            for(double s=-tolerance;s<=len+tolerance;s+=.5){
                if(Open((int)Math.Floor(x+s*dx),(int)Math.Floor(y+s*dy))){
                    if(double.IsNaN(first))first=s;
                }else if(!double.IsNaN(first)){
                    if(first> -tolerance+.5&&s<len+tolerance&&s-first>2){
                        double mid=(s+first)/2;
                        Collect((int)Math.Floor(x+mid*dx),(int)Math.Floor(y+mid*dy));
                    }
                    first=double.NaN;
                }
            }
        }
        if(spans.Count==0)return 0;
        int changed=0;
        uint background=white?uint.MaxValue:0;
        void Write(int a,int b,uint value){
            var key=(a/Tile,b/Tile);
            int index=b%Tile*Tile+a%Tile;
            var tile=Pixels.GetValueOrDefault(key,EmptyTile);
            if(tile[index]==value)return;
            if(!before!.ContainsKey(key)){
                before[key]=tile;Pixels[key]=tile=(uint[])tile.Clone();Dirty.Add(key);
            }
            tile[index]=value;changed++;
        }
        Begin(color,255);
        try{
            foreach(var (j,l,r) in spans){
                double origin=(j+.5-y)*dx+(x-.5)*dy;
                int Left(double w)=>Math.Abs(dy)<1e-9?0:(int)Math.Clamp(Math.Floor(origin/dy-w/Math.Abs(dy)),0,Width);
                int Right(double w)=>Math.Abs(dy)<1e-9?Width-1:(int)Math.Clamp(Math.Ceiling(origin/dy+w/Math.Abs(dy)),0,Width-1);
                if(!remove){
                    if(Math.Abs(dy)<1e-9&&Math.Abs(origin)>outer+stroke)continue;
                    int end=Math.Min(r,Right(outer));
                    for(int k=Math.Max(l,Left(outer));k<=end;k++){
                        double d=origin-k*dy;
                        if(d>=-outer&&d<outer)Write(k,j,d>=-inner&&d<inner?background:color|0xff000000);
                    }
                    if(inner<=0)continue;
                }
                // Only extend into the adjacent frame, never across another panel.
                void ClearEdge(int h,int left,int right){
                    if(!remove){left=Math.Max(left,Left(inner+stroke));right=Math.Min(right,Right(inner+stroke));}
                    for(int k=Math.Max(0,left);k<=Math.Min(Width-1,right);k++){
                        if(seen[(j+h)*Width+k])continue;
                        for(int n=1;n<=stroke;n++){
                            int row=j+n*h;
                            if(row<0||row>=Height||Open(k,row)&&!seen[row*Width+k])break;
                            double d=origin-k*dy+n*h*dx;
                            if(!seen[row*Width+k]&&(remove||d>=-inner&&d<inner))Write(k,row,background);
                        }
                    }
                }
                for(int side=-1;side<=1;side+=2){
                    int edge=side<0?l:r;
                    for(int n=1;n<=stroke;n++){
                        int k=edge+side*n;
                        if(k<0||k>=Width||Open(k,j))break;
                        double d=origin-k*dy;
                        if(remove||d>=-inner&&d<inner)Write(k,j,background);
                    }
                    ClearEdge(side,l,r);
                    if(remove){
                        // Include the outer corner squares where two borders meet.
                        foreach(int corner in new[]{l,r}){
                            if(seen[(j+side)*Width+corner])continue;
                            int sign=corner==l?-1:1;
                            for(int m=1;m<=stroke;m++){
                                int row=j+side*m;
                                if(row<0||row>=Height)break;
                                for(int n=1;n<=stroke;n++){
                                    int col=corner+sign*n;
                                    if(col<0||col>=Width||Open(col,row))break;
                                    Write(col,row,background);
                                }
                            }
                        }
                    }
                }
            }
            if(changed>0&&!remove&&Frame is {} f){
                var next=f with{GapX=gx,GapY=gy,Stroke=stroke};
                if(next!=f){before!.Frame=(f,next);Frame=next;}
            }
        }finally{End();}
        return changed;
    }
}
