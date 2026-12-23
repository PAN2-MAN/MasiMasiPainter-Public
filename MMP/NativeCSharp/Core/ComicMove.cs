using System;
using System.Collections;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public ComicGrid? Frame {get;internal set;}
    public int ChangeFrame(bool move,int x,int y,int dx,int dy,bool white){
        if(Frame is not {} f||IsFolder||IsVector||Locked||AlphaLock||Region!=null||Caption!=null)return -1;
        if(move&&(x<0||x>=Width||y<0||y>=Height||Math.Abs((long)dx)>=Width||Math.Abs((long)dy)>=Height||dx==0&&dy==0))return -1;
        if(!move&&(white==f.White||f.Stroke==0||(f.Color&0xffffff)==0xffffff))return -1;
        var seen=new BitArray(Width*Height);
        var rows=new List<(int j,int l,int r)>();
        bool Match(int i,int j)=>!seen[j*Width+i]&&(!move&&f.White?At(i,j)==f.OutsideColor:At(i,j)>>24<128);
        void Seed(int i,int j){
            if(!Match(i,j))return;
            int l=i,r=i;
            while(l>0&&Match(l-1,j))l--;
            while(r+1<Width&&Match(r+1,j))r++;
            for(int k=l;k<=r;k++)seen[j*Width+k]=true;
            rows.Add((j,l,r));
        }
        if(move)Seed(x,y);
        else{
            for(int k=0;k<Width;k++){Seed(k,0);Seed(k,Height-1);}
            for(int j=1;j<Height-1;j++){Seed(0,j);Seed(Width-1,j);}
        }
        int left=Width,right=0,top=Height,bottom=0;
        for(int n=0;n<rows.Count;n++){
            var (j,l,r)=rows[n];
            left=Math.Min(l,left);right=Math.Max(r,right);top=Math.Min(top,j);bottom=Math.Max(bottom,j);
            if(move&&(j==0||j==Height-1||l==0||r==Width-1))return -1;
            for(int h=j-1;h<=j+1;h+=2)if(h>=0&&h<Height)
                for(int k=l;k<=r;k++)if(Match(k,h)){Seed(k,h);k=rows[^1].r;}
        }
        if(rows.Count==0)return -1;
        int pad=f.Stroke;
        if(move&&(Math.Max(0,left-pad)+dx<0||Math.Max(0,top-pad)+dy<0||
            Math.Min(Width-1,right+pad)+dx>=Width||Math.Min(Height-1,bottom+pad)+dy>=Height))return -1;
        int count=0;
        void Set(int i,int j,uint value){
            var key=(i/Tile,j/Tile);
            int p=j%Tile*Tile+i%Tile;
            var data=Pixels.GetValueOrDefault(key,EmptyTile);
            if(data[p]==value)return;
            if(!before!.ContainsKey(key)){
                before[key]=data;Pixels[key]=data=(uint[])data.Clone();Dirty.Add(key);
            }
            data[p]=value;
        }
        Begin(0,255);
        try{
            if(!move){
                foreach(var (j,l,r) in rows)for(int k=l;k<=r;k++)Set(k,j,white?f.OutsideColor:0);
                var next=f with{White=white};
                before!.Frame=(f,next);Frame=next;
            }else{
                // Merge expanded scan lines before touching the source pixels.
                var bands=new List<(int l,int r)>[Height];
                foreach(var (j,l,r) in rows)
                    for(int h=Math.Max(0,j-pad);h<=Math.Min(Height-1,j+pad);h++)
                        (bands[h]??=new()).Add((Math.Max(0,l-pad),Math.Min(Width-1,r+pad)));
                var mask=new List<(int j,int l,int r)>();
                for(int h=0;h<Height;h++)if(bands[h] is {} line){
                    line.Sort();int a=line[0].l,b=line[0].r;
                    foreach(var (l,r) in line){
                        if(l>b+1){mask.Add((h,a,b));a=l;}
                        b=Math.Max(b,r);
                    }
                    mask.Add((h,a,b));
                }
                foreach(var (j,l,r) in mask)for(int k=l;k<=r;k++){
                    uint old=At(k,j);
                    if(old>>24>=128)Set(k,j,f.White?f.OutsideColor:0);
                    else if(seen[j*Width+k]&&f.White)Set(k,j,f.OutsideColor);
                }
                foreach(var (j,l,r) in mask)for(int k=l;k<=r;k++){
                    uint old=before!.TryGetValue((k/Tile,j/Tile),out var orig)?orig[j%Tile*Tile+k%Tile]:At(k,j);
                    if(seen[j*Width+k]||old>>24>=128)Set(k+dx,j+dy,old);
                }
            }
            foreach(var (key,data) in before!){
                var tile=Pixels[key];
                for(int i=0;i<data.Length;i++)if(data[i]!=tile[i])count++;
            }
        }finally{End();}
        return count;
    }
}
