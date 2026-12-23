using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace MasiMasiPainter.Core;
public enum FilterKind { Brightness, Hsv, Invert, Gray, Sepia, Posterize, Blur, Sharpen, Gradient, Mosaic, Black, Vhs, Outline, ColorEdge, Fish, FishCubic, LineContour, ColorNoise, Shadows, Exposure, Tint, Glow, Degrade, NightSet }
public sealed record RasterFilter(FilterKind Kind,int A=0,int B=0,int C=0,int Strength=100,uint[]? Colors=null,int[]? Positions=null)
{
    public void Validate(){
        if(Strength is <0 or >100||B is <-100 or >100||C is <-100 or >100||
           !(Kind switch{
               FilterKind.LineContour=>A is >=1 and <=500&&Positions is {Length:2}&&Positions[0] is >=0 and <=255&&Positions[1] is >=1 and <=500&&Colors is {Length:2},
               FilterKind.Outline or FilterKind.ColorEdge=>A is >=1 and <=500&&Positions is {Length:1}&&Positions[0] is >=0 and <=255&&Colors is {Length:1},
               FilterKind.Fish or FilterKind.FishCubic=>A is >=0 and <=100&&B>=0&&C>=0&&Positions is {Length:1}&&Positions[0] is >=5 and <=200&&Colors is {Length:1},
               FilterKind.Brightness=>A is >=-100 and <=100,
               FilterKind.Hsv=>A is >=-180 and <=180,
               FilterKind.Posterize=>A is >=2 and <=32,
               FilterKind.Blur=>A is >=0 and <=100,
               FilterKind.Sharpen=>A is >=0 and <=200,
               FilterKind.Mosaic=>A is >=1 and <=250,
               FilterKind.Vhs=>A is >=0 and <=50,
               FilterKind.ColorNoise=>A is >=0 and <=100&&B is >=1 and <=8,
               FilterKind.Shadows=>A is >=0 and <=100&&B is >=1 and <=100,
               FilterKind.Exposure=>A is >=-100 and <=100,
               FilterKind.Tint=>A is >=0 and <=100,
               FilterKind.Glow=>A is >=0 and <=100&&B is >=1 and <=100&&C is >=0 and <=100,
               FilterKind.Degrade=>A is >=0 and <=100&&B is >=1 and <=32,
               FilterKind.NightSet=>Positions is {Length:6}&&Array.TrueForAll(Positions,v=>v is >=0 and <=100),
               FilterKind.Black=>true,
               FilterKind.Gradient=>Colors?.Length is >=2 and <=12&&Positions?.Length==Colors.Length,
               FilterKind.Invert or FilterKind.Gray or FilterKind.Sepia=>true,_=>false
           }))throw new InvalidDataException("filter_settings");
        if(Kind==FilterKind.Gradient){
            int prior=-1;
            foreach(int p in Positions!){
                if(p<prior||p>100||p<0)throw new InvalidDataException("filter_stops");
                prior=p;
            }
        }
    }
    internal bool IsSpatial=>Kind is >=FilterKind.Outline and <=FilterKind.LineContour;
    public string Encode(){
        Validate();
        string s=FormattableString.Invariant($"{(int)Kind} {A} {B} {C} {Strength}");
        if(Kind==FilterKind.NightSet){foreach(int v in Positions!)s+=FormattableString.Invariant($" {v}");return s;}
        if(IsSpatial||Kind==FilterKind.Gradient)for(int i=0;i<Colors!.Length;i++)s+=FormattableString.Invariant($" {Positions![i]} {Colors[i]}");
        return s;
    }
    public static RasterFilter Decode(string[] s){
        if(s.Length==11&&s[0]==((int)FilterKind.NightSet).ToString(CultureInfo.InvariantCulture)){
            var values=new int[6];for(int i=0;i<6;i++)values[i]=int.Parse(s[5+i],CultureInfo.InvariantCulture);
            var preset=new RasterFilter(FilterKind.NightSet,int.Parse(s[1],CultureInfo.InvariantCulture),int.Parse(s[2],CultureInfo.InvariantCulture),int.Parse(s[3],CultureInfo.InvariantCulture),int.Parse(s[4],CultureInfo.InvariantCulture),Positions:values);preset.Validate();return preset;
        }
        if(s.Length<5||s.Length>29||s.Length%2==0)throw new InvalidDataException("filter_fields");
        int N(int i)=>int.Parse(s[i],CultureInfo.InvariantCulture);
        int n=(s.Length-5)/2;
        var colors=new uint[n];var positions=new int[n];
        for(int i=0;i<n;i++){positions[i]=N(5+i*2);colors[i]=uint.Parse(s[6+i*2],CultureInfo.InvariantCulture);}
        var f=new RasterFilter((FilterKind)N(0),N(1),N(2),N(3),N(4),colors,positions);
        f.Validate();return f;
    }
    private static uint Byte(double n)=>(uint)Math.Clamp(Math.Round(n),0,255);
    private static uint Pack(double r,double g,double b)=>Byte(r)|(Byte(g)<<8)|(Byte(b)<<16);
    private static uint Mix(uint x,uint y,double t){
        double F(int k)=>((x>>k)&255)*(1-t)+((y>>k)&255)*t;
        return Pack(F(0),F(8),F(16));
    }
    internal uint[]? Table(){
        if(Kind!=FilterKind.Gradient)return null;
        var table=new uint[256];
        for(int i=0;i<256;i++){
            double p=i*100d/255;int k=0;
            while(k<Colors!.Length&&Positions![k]<p)k++;
            table[i]=k==0?Colors[0]:k==Colors.Length?Colors[^1]:
                Mix(Colors[k-1],Colors[k],(p-Positions![k-1])/(Positions[k]-Positions[k-1]));
        }
        return table;
    }
    internal uint Map(uint src,uint[]? table,Paper layer,int x,int y,uint blur){
        double r=src&255,g=(src>>8)&255,b=(src>>16)&255,l=.2126*r+.7152*g+.0722*b;
        uint dst;
        switch(Kind){
            case FilterKind.Brightness:
                double f=1+(B>=0?4:1)*B/100d;
                double Adjust(double n)=>(n-127.5)*f+127.5+A/100d*255;
                dst=Pack(Adjust(r),Adjust(g),Adjust(b));break;
            case FilterKind.Hsv:
                double max=Math.Max(r,Math.Max(g,b)),d=max-Math.Min(r,Math.Min(g,b));
                double h=d==0?0:max==r?(g-b)/d:max==g?(b-r)/d+2:(r-g)/d+4;
                h=(h+A/60d+6)%6;
                double sat=Math.Clamp((max==0?0:d/max)+B/100d,0,1),v=Math.Clamp(max/255+C/100d,0,1);
                double Channel(int n){double k=(n+h)%6;return 255*v*(1-sat*Math.Clamp(Math.Min(k,4-k),0,1));}
                dst=Pack(Channel(5),Channel(3),Channel(1));break;
            case FilterKind.Invert:dst=~src;break;
            case FilterKind.Gray:dst=Pack(l,l,l);break;
            case FilterKind.Sepia:dst=Pack(.393*r+.769*g+.189*b,.349*r+.686*g+.168*b,.272*r+.534*g+.131*b);break;
            case FilterKind.Posterize:
                double Quant(double n)=>Math.Floor(n/255*(A-1)+.5)*255/(A-1);
                dst=Pack(Quant(r),Quant(g),Quant(b));break;
            case FilterKind.Gradient:dst=table![(int)(l+.5)];break;
            case FilterKind.Black:dst=0;break;
            case FilterKind.ColorNoise:
                uint hash=unchecked((uint)(x/Math.Max(1,B))*374761393u+(uint)(y/Math.Max(1,B))*668265263u+0x9e3779b9u);
                hash=(hash^(hash>>13))*1274126177u;hash^=hash>>16;
                double noise=A*1.5*(1+Math.Clamp(C,0,100)/100d*(1-l/255));
                dst=Pack(r+((hash&255)/127.5-1)*noise,g+(((hash>>8)&255)/127.5-1)*noise,b+(((hash>>16)&255)/127.5-1)*noise);break;
            case FilterKind.Shadows:
                double threshold=B*2.55;
                double factor=1-A/100d*Math.Clamp(1-l/threshold,0,1);
                dst=Pack(r*factor,g*factor,b*factor);break;
            case FilterKind.Exposure:
                double gain=Math.Pow(2,A/25d);
                dst=Pack(r*gain,g*gain,b*gain);break;
            case FilterKind.Tint:
                double tint=A/100d;
                dst=Pack(r+(190-r)*tint*.5,g+(165-g)*tint*.5,b+(75-b)*tint*.5);break;
            case FilterKind.Glow:
                double glow=Math.Clamp(((((blur&255)*.2126+((blur>>8)&255)*.7152+((blur>>16)&255)*.0722)-C*2.55)/Math.Max(1,255-C*2.55)),0,1)*A/100d;
                dst=Pack(r+(255-r)*glow,g+(255-g)*glow,b+(255-b)*glow);break;
            case FilterKind.Degrade:
                int block=Math.Max(1,B);
                uint sample=layer.At(Math.Min(layer.Width-1,x/block*block+block/2),Math.Min(layer.Height-1,y/block*block+block/2));
                if(sample>>24==0)sample=src;
                double step=1+A*.30;
                double QuantBlock(double v)=>Math.Round(v/step)*step;
                dst=Mix(src,Pack(QuantBlock(sample&255),QuantBlock((sample>>8)&255),QuantBlock((sample>>16)&255)),A/100d);break;
            case FilterKind.Vhs:
                int band=Math.Max(1,(int)(layer.Height*.006+.5));
                uint vhsNoise=unchecked((uint)(y/band*band+2718)*1664525u+1013904223u);
                int shift=(int)Math.Floor((vhsNoise/(double)uint.MaxValue*2-1)*layer.Width*A/100+.5);
                dst=layer.At((x+layer.Width-shift)%layer.Width,y);break;
            case FilterKind.Mosaic:case FilterKind.Blur:dst=blur;break;
            case FilterKind.Sharpen:
                uint Near(int i,int j){
                    uint p=layer.At(Math.Clamp(i,0,layer.Width-1),Math.Clamp(j,0,layer.Height-1));
                    return p>>24==0?src:p;
                }
                uint left=Near(x-1,y),right=Near(x+1,y),up=Near(x,y-1),down=Near(x,y+1);
                double Sharp(double n,int k)=>n+A/100d*(4*n-((left>>k)&255)-((right>>k)&255)-((up>>k)&255)-((down>>k)&255));
                dst=Pack(Sharp(r,0),Sharp(g,8),Sharp(b,16));break;
            default:throw new InvalidDataException();
        }
        if(Strength<100)dst=Mix(src,dst,Strength/100d);
        return (src&0xff000000)|(dst&0xffffff);
    }
}

public sealed partial class Paper
{
    internal Paper FilterSnapshot(){
        var copy=Snapshot();copy.GroupId=GroupId;copy.Region=Region;copy.Name=Name;
        copy.Original=Original;copy.HiddenPixels=HiddenPixels;copy.Adjustment=Adjustment;copy.effectArea=effectArea;
        return copy;
    }
    public Paper FilterPreview(RasterFilter filter,out int changed,Action<string>? stage=null,System.Threading.CancellationToken token=default){
        filter.Validate();
        if(IsVector||IsFolder||Caption!=null||Locked||before!=null)throw new InvalidOperationException("filter_target");
        var output=new Paper(false,Width,Height){GroupId=GroupId,FolderId=FolderId,Clipping=Clipping,BlendMode=BlendMode,LayerOpacity=LayerOpacity};
        if(filter.Kind==FilterKind.Glow)return GlowPreview(filter,output,out changed,stage,token);
        if(filter.Kind==FilterKind.NightSet){
            Paper current=this;
            int[] v=filter.Positions!;
            var stages=new RasterFilter[]{new(FilterKind.Exposure,-v[2]),new(FilterKind.Tint,v[3]),
                new(FilterKind.Shadows,v[1],55),new(FilterKind.Glow,v[4],5,70),
                new(FilterKind.Degrade,v[5],3),new(FilterKind.ColorNoise,v[0],1,50)};
            foreach(var f in stages){
                token.ThrowIfCancellationRequested();stage?.Invoke("night_"+f.Kind);
                var next=current.FilterPreview(f,out _,stage,token);next.Region=Region;current=next;
            }
            if(filter.Strength<100){
                var mixed=new Paper(false,Width,Height){GroupId=GroupId,FolderId=FolderId,Clipping=Clipping,BlendMode=BlendMode,LayerOpacity=LayerOpacity};
                var keys=new HashSet<(int,int)>(Pixels.Keys);keys.UnionWith(current.Pixels.Keys);
                foreach(var key in keys){
                    token.ThrowIfCancellationRequested();
                    Pixels.TryGetValue(key,out var tile);
                    var data=new uint[Tile*Tile];current.Pixels.TryGetValue(key,out var after);
                    for(int i=0;i<data.Length;i++)data[i]=MixAdjustment(tile?[i]??0,after?[i]??tile?[i]??0,filter.Strength/100f);
                    mixed.Pixels[key]=data;mixed.Dirty.Add(key);
                }
                current=mixed;
            }
            changed=Difference(current);return current;
        }
        if(filter.IsSpatial)return SpatialFilter(filter,output,out changed,stage,token);
        var table=filter.Table();
        changed=0;
        bool skip=filter.Strength==0||filter.Kind==FilterKind.Blur&&filter.A==0;
        int blurX=0,blurY=0,blurWidth=0;
        skip|=Pixels.Count==0;
        var blur=filter.Kind==FilterKind.Blur&&!skip?BlurColors(filter.A,stage,token,out blurX,out blurY,out blurWidth):null;
        if(filter.Kind==FilterKind.Glow&&!skip)blur=BlurColors(filter.B,stage,token,out blurX,out blurY,out blurWidth);
        uint[]? blocks=null;int cols=0,rows=0;
        if(filter.Kind==FilterKind.Mosaic&&!skip){
            stage?.Invoke("mosaic");
            double cell=Math.Max(1,Math.Max(Width,Height)*filter.A/1000d);
            cols=(int)Math.Ceiling(Width/cell);rows=(int)Math.Ceiling(Height/cell);
            if(cols==Width&&rows==Height)skip=true;
            else{
                blocks=new uint[cols*rows];
                for(int j=0;j<rows;j++){
                    token.ThrowIfCancellationRequested();
                    int y0=(j*Height+rows-1)/rows,endY=((j+1)*Height+rows-1)/rows;
                    for(int i=0;i<cols;i++){
                        int x0=(i*Width+cols-1)/cols,endX=((i+1)*Width+cols-1)/cols;
                        long red=0,green=0,blue=0,alpha=0;
                        for(int y=y0;y<endY;y++)for(int x=x0;x<endX;x++){
                            uint p=At(x,y),a=p>>24;
                            red+=(p&255)*a;green+=((p>>8)&255)*a;blue+=((p>>16)&255)*a;alpha+=a;
                        }
                        if(alpha!=0)blocks[j*cols+i]=(uint)(((red+alpha/2)/alpha)|((green+alpha/2)/alpha<<8)|((blue+alpha/2)/alpha<<16));
                    }
                }
            }
        }
        stage?.Invoke("pixels");
        foreach(var (key,tile) in Pixels){
            token.ThrowIfCancellationRequested();
            uint[] dest=tile;
            int x0=key.x*Tile,y0=key.y*Tile;
            if(!skip)for(int y=y0;y<Math.Min(y0+Tile,Height);y++)
                for(int x=x0;x<Math.Min(x0+Tile,Width);x++){
                    int k=(y-y0)*Tile+x-x0;
                    uint src=tile[k];
                    if(src>>24==0||Region!=null&&!Region[y*Width+x])continue;
                    uint sample=blocks!=null?blocks[y*rows/Height*cols+x*cols/Width]:blur?[(y-blurY)*blurWidth+x-blurX]??src;
                    uint next=filter.Map(src,table,this,x,y,sample);
                    if(src==next)continue;
                    if(ReferenceEquals(dest,tile))dest=(uint[])tile.Clone();
                    dest[k]=next;changed++;
                }
            output.Pixels[key]=dest;output.Dirty.Add(key);
        }
        return output;
    }
    internal void CommitFilter(Paper output){
        if(output.GroupId!=GroupId||before!=null||Locked||IsFolder||IsVector||Caption!=null)throw new InvalidOperationException("filter_target");
        Begin(0,255);
        try{
            before!.KeepBodies=true;
            foreach(var (key,tile) in output.Pixels){
                var old=Pixels.GetValueOrDefault(key,EmptyTile);
                if(ReferenceEquals(old,tile))continue;
                before[key]=old;Pixels[key]=tile;Dirty.Add(key);
            }
        }finally{End();}
    }
    // Three sliding box passes approximate a Gaussian. Weight RGB by coverage,
    // retaining the original alpha when the filtered color is applied.
    private uint[] BlurColors(int amount,Action<string>? stage,System.Threading.CancellationToken token,out int left,out int top,out int stridePixels){
        int size=Math.Max(Width,Height);
        double sigma=amount*size/1000d;
        int radius=Math.Max(1,(int)Math.Round((Math.Sqrt(4*sigma*sigma+1)-1)/2));
        int margin=3*radius+1,right=0,bottom=0;
        left=Width;top=Height;
        foreach(var key in Pixels.Keys){
            left=Math.Min(left,key.x*Tile);top=Math.Min(top,key.y*Tile);
            right=Math.Max(right,(key.x+1)*Tile);bottom=Math.Max(bottom,(key.y+1)*Tile);
        }
        left=Math.Max(0,left-margin);top=Math.Max(0,top-margin);
        int w=Math.Min(Width,right+margin)-left,h=Math.Min(Height,bottom+margin)-top;
        stridePixels=w;
        stage?.Invoke($"blur_area {w}x{h}");
        var pixels=new uint[w*h];
        foreach(var (key,tile) in Pixels){
            int x=key.x*Tile-left,y=key.y*Tile-top;
            for(int j=0;j<Tile&&j+y<h;j++)
                Array.Copy(tile,j*Tile,pixels,(y+j)*w+x,Math.Min(Tile,w-x));
        }
        var row=new uint[size];
        void Pass(int start,int stride,int length){
            token.ThrowIfCancellationRequested();
            for(int i=0;i<length;i++)row[i]=pixels[start+i*stride];
            int r=0,g=0,b=0,a=0;
            void Sum(uint p,int sign){
                int weight=(int)(p>>24)*sign;
                a+=weight;r+=(int)(p&255)*weight;g+=(int)((p>>8)&255)*weight;b+=(int)((p>>16)&255)*weight;
            }
            for(int i=0;i<Math.Min(length,radius);i++)Sum(row[i],1);
            for(int i=0;i<length;i++){
                if(i+radius<length)Sum(row[i+radius],1);
                if(i>radius)Sum(row[i-radius-1],-1);
                int width=Math.Min(length-1,i+radius)-Math.Max(0,i-radius)+1;
                pixels[start+i*stride]=a==0?0:(uint)(((r+a/2)/a)|((g+a/2)/a<<8)|((b+a/2)/a<<16)|(Math.Max(1,(a+width/2)/width)<<24));
            }
        }
        for(int n=0;n<3;n++){
            stage?.Invoke("blur_"+n);
            for(int y=0;y<h;y++)Pass(y*w,1,w);
            for(int x=0;x<w;x++)Pass(x,w,h);
        }
        return pixels;
    }
}







