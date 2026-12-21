using System;
using System.Threading;
namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    private static uint FadePixel(uint src,uint dst,double t){
        if(t>=1)return dst;
        double a=(src>>24)*(1-t),b=(dst>>24)*t;
        if(a+b<.5)return 0;
        uint Channel(int k)=>(uint)Math.Round((((src>>k)&255)*a+((dst>>k)&255)*b)/(a+b));
        return Channel(0)|(Channel(8)<<8)|(Channel(16)<<16)|((uint)Math.Round(a+b)<<24);
    }
    private uint CubicSample(double x,double y){
        static double Weight(double v){
            v=Math.Abs(v);
            return v<=1?(1.5*v-2.5)*v*v+1:v<2?((-.5*v+2.5)*v-4)*v+2:0;
        }
        double r=0,g=0,b=0,a=0;
        int l=(int)Math.Floor(x),t=(int)Math.Floor(y);
        for(int j=Math.Max(0,t-1);j<=Math.Min(t+2,Height-1);j++)
            for(int i=Math.Max(0,l-1);i<=Math.Min(l+2,Width-1);i++){
                uint p=At(i,j);
                double w=Weight(i-x)*Weight(j-y)*(p>>24);
                a+=w;r+=(p&255)*w;g+=((p>>8)&255)*w;b+=((p>>16)&255)*w;
            }
        static uint Byte(double n)=>(uint)Math.Clamp(Math.Round(n),0,255);
        return a<.5?0:Byte(r/a)|(Byte(g/a)<<8)|(Byte(b/a)<<16)|(Byte(a)<<24);
    }
    private Paper SpatialFilter(RasterFilter f,Paper output,out int changed,Action<string>? stage,CancellationToken token){
        int count=0;
        foreach(var pair in Pixels){output.Pixels.Add(pair.Key,pair.Value);output.Dirty.Add(pair.Key);}
        changed=0;
        if(f.Strength==0||Pixels.Count==0)return output;
        void Write(int x,int y,uint src,uint dst,double scale=1){
            if(Region!=null&&!Region[y*Width+x])return;
            uint next=FadePixel(src,dst,scale*f.Strength/100d);
            if(AlphaLock)next=(next>>24)==0?src:(src&0xff000000)|(next&0xffffff);
            if(src==next||((src|next)>>24)==0)return;
            var key=(x/Tile,y/Tile);
            output.Pixels.TryGetValue(key,out var tile);
            if(tile==null||ReferenceEquals(tile,System.Collections.Generic.CollectionExtensions.GetValueOrDefault(Pixels,key))){
                output.Pixels[key]=tile=tile==null?new uint[Tile*Tile]:(uint[])tile.Clone();
                output.Dirty.Add(key);
            }
            tile[y%Tile*Tile+x%Tile]=next;count++;
        }
        if(f.Kind is FilterKind.Fish or FilterKind.FishCubic){
            if(f.A==0)return output;
            double cx=Width*f.B/100d-.5,cy=Height*f.C/100d-.5,rad=Math.Min(Width,Height)*f.Positions![0]/100d;
            double k=f.A*.03,angle=Math.Atan(k);
            for(int y=Math.Max(0,(int)(cy-rad));y<Height&&y<cy+rad;y++){
                token.ThrowIfCancellationRequested();
                if(y%256==0)stage?.Invoke("fish_row "+y);
                for(int x=Math.Max(0,(int)(cx-rad));x<Width&&x<cx+rad;x++){
                    double dx=x-cx,dy=y-cy,r=Math.Sqrt(dx*dx+dy*dy)/rad;
                    if(r>=1||r<1e-9||Region!=null&&!Region[y*Width+x])continue;
                    double factor=Math.Tan(r*angle)/(k*r);
                    double sx=cx+dx*factor,sy=cy+dy*factor;
                    uint dst=f.Kind==FilterKind.FishCubic?CubicSample(sx,sy):At(Math.Clamp((int)(sx+.5),0,Width-1),Math.Clamp((int)(sy+.5),0,Height-1));
                    Write(x,y,At(x,y),dst);
                }
            }
        }else{
            int l=Width,t=Height,right=0,bottom=0;
            foreach(var key in Pixels.Keys){
                l=Math.Min(l,key.x*Tile);t=Math.Min(t,key.y*Tile);
                right=Math.Max(right,(key.x+1)*Tile);bottom=Math.Max(bottom,(key.y+1)*Tile);
            }
            int margin=f.A+1+(f.Kind==FilterKind.LineContour?f.Positions![1]:0);
            l=Math.Max(0,l-margin);t=Math.Max(0,t-margin);
            int w=Math.Min(Width,right+margin)-l,h=Math.Min(Height,bottom+margin)-t;
            var distance=new ushort[w*h];
            bool Edge(uint a,uint b){
                int tolerance=f.Positions![0];
                if(b>>24==0)return false;
                for(int shift=0;shift<24;shift+=8)
                    if(Math.Abs((int)((a>>shift)&255)-(int)((b>>shift)&255))>tolerance)return true;
                return false;
            }
            bool line=f.Kind==FilterKind.LineContour;
            for(int pass=line?1:0;pass<=(f.Kind==FilterKind.ColorEdge||line?1:0);pass++){
                stage?.Invoke(pass==0?"outer_edge":"color_edge");
                Array.Fill(distance,(ushort)60000);
                if(line)SeedLines(distance,l,t,w,h,f.Positions![0],f.Positions[1],token);
                for(int j=0;j<h;j++){
                    token.ThrowIfCancellationRequested();
                    for(int i=0;i<w;i++){
                        int p=j*w+i;uint pixel=At(i+l,j+t);
                        if(!line&&pixel>>24!=0){
                            if(pass==0)distance[p]=0;
                            else{
                                if(i+1<w&&Edge(pixel,At(i+l+1,j+t)))distance[p]=distance[p+1]=0;
                                if(j+1<h&&Edge(pixel,At(i+l,j+t+1)))distance[p]=distance[p+w]=0;
                            }
                        }
                        int d=distance[p];
                        if(i>0)d=Math.Min(d,distance[p-1]+3);
                        if(j>0){
                            d=Math.Min(d,distance[p-w]+3);
                            if(i>0)d=Math.Min(d,distance[p-w-1]+4);
                            if(i+1<w)d=Math.Min(d,distance[p-w+1]+4);
                        }
                        distance[p]=(ushort)d;
                    }
                }
                double radius=pass==0?f.A:f.A*.5;
                for(int j=h-1;j>=0;j--){
                    token.ThrowIfCancellationRequested();
                    for(int i=w-1;i>=0;i--){
                        int p=j*w+i,d=distance[p];
                        if(i+1<w)d=Math.Min(d,distance[p+1]+3);
                        if(j+1<h){
                            d=Math.Min(d,distance[p+w]+3);
                            if(i>0)d=Math.Min(d,distance[p+w-1]+4);
                            if(i+1<w)d=Math.Min(d,distance[p+w+1]+4);
                        }
                        distance[p]=(ushort)d;
                        double amount=Math.Min(1,radius+.5-d/3d);
                        if(amount<=0)continue;
                        uint src=At(i+l,j+t);
                        if(!line&&(src>>24==0)!=(pass==0))continue;
                        uint ink=f.Colors![0]|0xff000000;
                        if(line){
                            amount=amount*amount*(3-2*amount);
                            Write(i+l,j+t,src,Composite(src,ink,(float)(amount*(src>>24==0?1:(src>>24)/255d)),LayerBlend.Normal));
                        }else if(pass==0)Write(i+l,j+t,src,ink,amount);
                        else Write(i+l,j+t,src,Composite(src,ink,(float)(amount*(src>>24)/255),LayerBlend.Normal));
                    }
                }
            }
        }
        changed=count;return output;
    }
}
