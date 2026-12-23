using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Numerics;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public BitArray? Region {get;private set;}
    public bool RememberRegion(BitArray? previous){
        var current=Region;
        if(ReferenceEquals(previous,current))return false;
        if(previous!=null&&current!=null&&!new BitArray(previous).Xor(current).HasAnySet()){
            var a=EdgeOf(previous);var b=EdgeOf(current);
            if(a==b||a!=null&&b!=null&&a.Count==b.Count&&System.Linq.Enumerable.All(a,p=>b.GetValueOrDefault(p.Key)==p.Value))return false;
        }
        Journal.Record(this,MaskBytes(previous,current),forward=>Region=forward?current:previous,new WorkHistory.ChangeInfo("selection"));
        return true;
    }
    private static long MaskBytes(BitArray? a,BitArray? b)=>128L+32L*((EdgeOf(a)?.Count??0)+(EdgeOf(b)?.Count??0))+((a?.Length??0)+(b?.Length??0)+7)/8;
    public sealed record Clip(int Left,int Top,int W,int H,uint[] Ink,BitArray Selected,BitArray? Body=null){
        internal WeakReference<BitArray>? OriginalSelection {get;init;}
    }
    internal bool LegacySelectionTransfer;
    private Dictionary<int,byte>? TransferWeights=>LegacySelectionTransfer?null:EdgeOf(Region);
    private static uint Portion(uint pixel,int weight,bool remainder=false){
        uint a=pixel>>24,part=(a*(uint)weight+8)/16;
        if(remainder)part=a-part;
        return part==0?0:(pixel&0xffffff)|(part<<24);
    }
    public Clip? CopyRegion(){
        if(Region==null)return null;
        int left=Width,right=-1,top=Height,bottom=-1;
        var bits=CollectionsMarshal.AsBytes(Region);
        bool solid=true;
        for(int y=0;y<Height;y++){
            int first=y*Width,last=first+Width-1;
            int lo=first>>3,hi=last>>3;
            int start=lo,stop=hi;
            int lowMask=255<<(first&7),highMask=255>>(7-(last&7));
            int ByteAt(int i)=> (i==start?lowMask:255)&(i==stop?highMask:255);
            while(lo<=hi&&(bits[lo]&ByteAt(lo))==0)lo++;
            if(lo>hi)continue;
            while(hi>lo&&(bits[hi]&ByteAt(hi))==0)hi--;
            int x0=lo*8+BitOperations.TrailingZeroCount((uint)(bits[lo]&ByteAt(lo)))-first;
            int x1=hi*8+31-BitOperations.LeadingZeroCount((uint)(bits[hi]&ByteAt(hi)))-first;
            if(bottom>=0&&(bottom+1!=y||left!=x0||right!=x1))solid=false;
            if(solid){
                int a=255<<((first+x0)&7),b=255>>(7-((first+x1)&7));
                solid=lo==hi?(bits[lo]&a&b)==(a&b):
                    (bits[lo]&a)==(a&255)&&(bits[hi]&b)==b&&!bits.Slice(lo+1,hi-lo-1).ContainsAnyExcept((byte)255);
            }
            left=Math.Min(left,x0);right=Math.Max(right,x1);
            top=Math.Min(top,y);bottom=y;
        }
        if(right<left)return null;
        int w=right-left+1,h=bottom-top+1;
        var clip=new Clip(left,top,w,h,new uint[w*h],new(w*h,solid),bodies.Count==0?null:new BitArray(w*h));
        for(int y=0;y<h;y++)for(int x=0;x<w;){
            int row=y+top,col=x+left,end=Math.Min(w,x+Tile-col%Tile);
            var src=Pixels.GetValueOrDefault((col/Tile,row/Tile),EmptyTile);
            if(clip.Body!=null&&bodies.TryGetValue((col/Tile,row/Tile),out var body))
                for(int j=x;j<end;j++)clip.Body[y*w+j]=body[row%Tile*Tile+(left+j)%Tile]&&Region[row*Width+j+left];
            if(solid){
                src.AsSpan(row%Tile*Tile+col%Tile,end-x).CopyTo(clip.Ink.AsSpan(y*w+x));
                x=end;continue;
            }
            for(;x<end;x++)if(Region[row*Width+x+left]){
                clip.Selected[y*w+x]=true;clip.Ink[y*w+x]=src[row%Tile*Tile+(left+x)%Tile];
            }
        }
        if(TransferWeights is {} weights){
            foreach(var (pos,weight) in weights){
                int i=(pos/Width-top)*w+pos%Width-left;
                clip.Ink[i]=Portion(clip.Ink[i],weight);
            }
            return clip with {OriginalSelection=new(Region)};
        }
        return clip;
    }
    public int PlaceRegion(Clip clip,int dx,int dy,bool move,bool flipX=false,bool flipY=false){
        if(AlphaLock||IsVector||Locked||IsFolder||!Visible||before!=null)return 0;
        var weights=move?TransferWeights:null;
        if(weights!=null&&dx==0&&dy==0&&!flipX&&!flipY&&clip.OriginalSelection!=null&&clip.OriginalSelection.TryGetTarget(out var origin)&&ReferenceEquals(origin,Region))return 0;
        int x0=clip.Left+dx,y0=clip.Top+dy;
        var next=new BitArray(Width*Height);
        bool any=false;
        for(int y=0;y<clip.H;y++)for(int x=0;x<clip.W;x++){
            if((uint)(x0+x)>=Width||(uint)(y0+y)>=Height)continue;
            int i=(flipY?clip.H-1-y:y)*clip.W+(flipX?clip.W-1-x:x);
            if(clip.Selected[i])any=next[(y0+y)*Width+x0+x]=true;
        }
        if(!any)return 0;
        var previous=Region;
        int left=Math.Max(0,x0),top=Math.Max(0,y0),right=Math.Min(Width,x0+clip.W),bottom=Math.Min(Height,y0+clip.H);
        if(move&&previous!=null){left=0;top=0;right=Width;bottom=Height;}
        ReadOnlySpan<byte> oldBits=move&&previous!=null?CollectionsMarshal.AsBytes(previous):default;
        ReadOnlySpan<byte> newBits=CollectionsMarshal.AsBytes(next);
        Begin(0,255);
        int changed=0;
        try{
            for(int ty=top/Tile*Tile;ty<bottom;ty+=Tile)for(int tx=left/Tile*Tile;tx<right;tx+=Tile){
              var key=(tx/Tile,ty/Tile);
              var data=Pixels.GetValueOrDefault(key,EmptyTile);
              bool written=false;
              var prior=bodies.GetValueOrDefault(key);
              byte[]? transfer=null;
              int endY=Math.Min(Height,ty+Tile),endX=Math.Min(Width,tx+Tile);
              for(int y=ty;y<endY;y++)for(int x=tx;x<endX;x++){
                int pos=y*Width+x;
                if((pos&7)==0&&x+8<=endX&&newBits[pos>>3]==0&&(oldBits.IsEmpty||oldBits[pos>>3]==0)){
                    x+=7;continue;
                }
                bool clear=move&&Region!=null&&Region[pos];
                if(!clear&&!next[pos])continue;
                int index=(y-ty)*Tile+x-tx;
                uint old=data[index],value=clear?0:old;
                bool was=prior?[index]??false,body=!clear&&was;
                if(clear&&weights!=null&&weights.TryGetValue(pos,out var weight)){
                    value=Portion(old,weight,true);body=was&&value!=0;
                }
                if(next[pos]){
                    int u=x-x0,v=y-y0;
                    int source=(flipY?clip.H-1-v:v)*clip.W+(flipX?clip.W-1-u:u);
                    uint src=clip.Ink[source];
                    if(src>>24!=0)body=clip.Body?[source]??false;
                    if(value==0)value=src;
                    else if(src>>24!=0){rgb=src&0xffffff;opacity=(int)(src>>24);value=Blend(value,false);}
                }
                if(body!=was){
                    if(transfer==null)(before!.Transferred??=new())[key]=transfer=new byte[Tile*Tile];
                    transfer[index]=body?(byte)2:(byte)1;
                }else if(value==old)continue;
                if(!written){
                    before![key]=data;Pixels[key]=data=(uint[])data.Clone();Dirty.Add(key);written=true;
                }
                data[index]=value;changed++;
              }
            }
            Region=next;
            if(changed>0)before!.Selection=(previous,next);
            else RememberRegion(previous);
        }finally{End();}
        return changed;
    }
    public void ResizeRegion(int distance){
        if(Region==null||distance==0)return;
        int r=Math.Clamp(Math.Abs(distance),1,500);
        BitArray Pass(BitArray src,int lines,int length,int step,int stride){
            var dst=new BitArray(src.Length);
            for(int j=0;j<lines;j++){
                int start=j*stride,count=0;
                for(int k=0;k<Math.Min(r,length);k++)if(src[start+k*step])count++;
                for(int i=0;i<length;i++){
                    if(i+r<length&&src[start+(i+r)*step])count++;
                    if(i>r&&src[start+(i-r-1)*step])count--;
                    dst[start+i*step]=distance>0?count>0:count==r*2+1;
                }
            }
            return dst;
        }
        Region=Pass(Pass(Region,Height,Width,1,Width),Width,Height,Width,1);
    }
    public bool SelectConnected(int x,int y,string mode,int tolerance=0,bool transparent=true){
        if(IsVector||IsFolder||(uint)x>=Width||(uint)y>=Height)return false;
        if(!transparent&&At(x,y)>>24==0){
            int best=256,sx=x,sy=y;
            for(int v=Math.Max(0,y-16);v<=Math.Min(y+16,Height-1);v++)
            for(int u=Math.Max(0,x-16);u<=Math.Min(x+16,Width-1);u++){
                int d=(x-u)*(x-u)+(y-v)*(y-v);
                if(d<best&&At(u,v)>>24!=0){best=d;sx=u;sy=v;}
            }
            if(best==256)return false;
            x=sx;y=sy;
        }
        uint seed=At(x,y);
        int limit=Math.Clamp(tolerance,0,100)*255/100;
        var seen=new BitArray(Width*Height);
        int columns=(Width+Tile-1)/Tile;
        var grid=new uint[columns*((Height+Tile-1)/Tile)][];
        foreach(var (key,tile) in Pixels)
            if((uint)key.x<columns&&(uint)key.y<(Height+Tile-1)/Tile)grid[key.y*columns+key.x]=tile;
        bool Matches(int u,int v){
            if(seen[v*Width+u])return false;
            uint c=(grid[v/Tile*columns+u/Tile]??EmptyTile)[v%Tile*Tile+u%Tile];
            if(c==seed)return true;
            if(seed>>24==0)return c>>24==0;
            if(c>>24==0)return false;
            for(int k=0;k<24;k+=8)
                if(Math.Abs((int)(c>>k&255)-(int)(seed>>k&255))>limit)return false;
            return true;
        }
        var stack=new Stack<(int left,int right,int row)>();
        int Span(int u,int v){
            int left=u;
            while(left>0&&Matches(left-1,v))left--;
            while(u+1<Width&&Matches(u+1,v))u++;
            for(int i=left;i<=u;i++)seen[v*Width+i]=true;
            stack.Push((left,u,v));return u;
        }
        Span(x,y);
        while(stack.TryPop(out var s)){
            for(int row=s.row-1;row<=s.row+1;row+=2){
                if((uint)row>=Height)continue;
                for(int i=Math.Max(0,s.left-1);i<=Math.Min(Width-1,s.right+1);i++)
                    if(Matches(i,row))i=Span(i,row);
            }
        }
        var mask=mode=="replace"?seen:new BitArray(Region??new BitArray(Width*Height));
        if(mode=="add")mask.Or(seen);
        if(mode=="subtract")mask.And(seen.Not());
        Region=mask;
        return true;
    }
    public void SelectRegion(string mode,IReadOnlyList<InkPoint>? points=null,bool smooth=false)
    {
        if(IsVector||IsFolder)return;
        int n=Width*Height;
        switch(mode){
            case "clear":Region=null;return;
            case "all":Region=new(n,true);return;
            case "invert":
                var oldEdge=EdgeOf(Region);
                Region=new BitArray(Region??new(n)).Not();
                if(oldEdge!=null){
                    var inverted=new Dictionary<int,byte>();
                    foreach(var (pos,v) in oldEdge){Region[pos]=true;inverted[pos]=(byte)(16-v);}
                    edges.Add(Region,inverted);
                }
                return;
            case "opaque":
                Region=new(n);
                foreach(var (key,tile) in Pixels)
                    for(int i=0;i<tile.Length;i++){
                        int x=key.x*Tile+i%Tile,y=key.y*Tile+i/Tile;
                        if(x<Width&&y<Height&&tile[i]>>24!=0)Region[y*Width+x]=true;
                    }
                return;
        }
        if(points==null||points.Count<3)return;
        if(smooth||EdgeOf(Region)!=null&&mode!="replace"){SelectSmooth(mode,points);return;}
        var mask=mode=="replace"||Region==null?new BitArray(n):new BitArray(Region);
        PaintRings(new(default,points,new[]{points.Count}),(y,x,end)=>{
            for(;x<end;x++)mask[y*Width+x]=mode!="subtract";
        });
        Region=mask;
    }
    public int RegionPaint(InkStyle style,bool erase=false,IReadOnlyList<InkPoint>? polygon=null,
        InkPoint? from=null,InkPoint? to=null,uint? second=null,bool radial=false,bool reverse=false,InkStyle? border=null,ScreenTone? tone=null,uint? middle=null,float middleAt=.5f,bool hardCut=false,bool nonZero=false)
    {
        if(IsVector||IsFolder||Locked||!Visible||before!=null||style.Alpha==0||polygon is {Count:<3})return 0;
        var a=from.GetValueOrDefault();var b=to.GetValueOrDefault();
        float dx=b.X-a.X,dy=b.Y-a.Y,len=dx*dx+dy*dy;
        if(from!=null&&len<.0001f)return 0;
        int changed=0;
        var coverage=hardCut?null:EdgeOf(Region);
        var cutWeights=hardCut?TransferWeights:null;
        Begin(style.Color,style.Alpha);
        void Row(int y,int x,int end){
            uint[]? data=null;
            int tileX=-1;
            bool writable=false;
            for(;x<end;x++){
                if(Region!=null&&!Region[y*Width+x])continue;
                if(tone!=null&&!tone.Contains(x,y))continue;
                if(from!=null){
                    float u=x+.5f-a.X,v=y+.5f-a.Y;
                    float t=Math.Clamp(radial?MathF.Sqrt((u*u+v*v)/len):(u*dx+v*dy)/len,0,1);
                    if(reverse)t=1-t;
                    if(second is uint c){
                        uint start=style.Color,finishColor=c;float blend=t;
                        if(middle is uint m){
                            float pos=Math.Clamp(middleAt,.01f,.99f);
                            if(t<pos){finishColor=m;blend=t/pos;}
                            else{start=m;blend=(t-pos)/(1-pos);}
                        }
                        rgb=0;
                        for(int k=0;k<24;k+=8){
                            float p=(start>>k)&255,q=(finishColor>>k)&255;
                            rgb|=(uint)MathF.Round(p+(q-p)*blend)<<k;
                        }
                    }else opacity=(int)MathF.Round(style.Alpha*(1-t));
                }
                if(coverage!=null){
                    if(from==null||second!=null)opacity=style.Alpha;
                    if(coverage.TryGetValue(y*Width+x,out var weight))opacity=(opacity*weight+8)/16;
                }
                if(opacity==0)continue;
                var key=(x/Tile,y/Tile);
                if(tileX!=key.Item1){
                    tileX=key.Item1;data=Pixels.GetValueOrDefault(key,EmptyTile);
                    writable=before!.ContainsKey(key);
                }
                int index=y%Tile*Tile+x%Tile;
                uint old=data![index],next=!AlphaLock&&opacity==255?(erase?0:rgb|0xff000000):Blend(old,erase);
                if(cutWeights is {} cut&&cut.TryGetValue(y*Width+x,out var fraction))
                    next=Portion(old,fraction,true);
                if(old==next)continue;
                if(!writable){
                    before![key]=data;Pixels[key]=data=(uint[])data.Clone();Dirty.Add(key);writable=true;
                }
                data[index]=next;changed++;
            }
        }
        try{
            if(polygon!=null)PaintRings(new(style,polygon,new[]{polygon.Count}),Row,nonZero);
            else for(int y=0;y<Height;y++)Row(y,0,Width);
            if(polygon!=null&&border is InkStyle pen&&!erase){
                rgb=pen.Color&0xffffff;opacity=pen.Alpha;
                for(int i=0;i<polygon.Count;i++){
                    var p=polygon[i];var q=polygon[(i+1)%polygon.Count];
                    Line(p.X,p.Y,pen.Width/2,q.X,q.Y,pen.Width/2,Tip.Round);
                }
            }
        }finally{End();}
        return changed;
    }
}
