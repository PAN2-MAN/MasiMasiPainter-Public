using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public readonly record struct DecorSettings(uint Sub,int Edge,int Period,bool Both,int Steps,bool StepWidth,
    bool StepAlpha,int Density,bool ByPressure,int Weak,int Strong,int FillRatio=100,float TiltSpread=0);

// Exact integer representation in a float for the existing points64 format.
public static class PencilTiltCodec
{
    public static float Pack(float x,float y){
        if(!float.IsFinite(x)||!float.IsFinite(y))return 0;
        int Q(float n)=>(int)MathF.Round(Math.Clamp(n,-1,1)*2047)+2047;
        return 1+Q(x)+(Q(y)<<12);
    }
    public static (float X,float Y) Unpack(float value){
        if(!float.IsFinite(value)||value<1||value>16777215)return (0,0);
        int n=(int)value-1;
        return (((n&4095)-2047)/2047f,((n>>12)-2047)/2047f);
    }
}

public sealed partial class Paper
{
    internal sealed class DecorStroke(Paper p,float width,Tip kind,DecorSettings s)
    {
        private readonly Dictionary<(int,int),byte[]> cover=new();
        private (int,int) cached=(-1,-1);
        private byte[] mask=null!;
        private uint[] original=null!,dst=null!;
        private bool dirty;
        private readonly List<InkPoint> bubble=new();
        private readonly uint primary=p.rgb;
        private InkPoint? last;
        private (float X,float Y) lastTilt;
        private float length;
        private static float Clamp(float v)=>Math.Clamp(v,0,1);
        private static uint Rotate(uint c,float turns){
            float r=c&255,g=c>>8&255,b=c>>16&255;
            float hi=Math.Max(r,Math.Max(g,b)),lo=Math.Min(r,Math.Min(g,b)),delta=hi-lo;
            if(delta==0)return c&0xffffff;
            float hue=(hi==r?(g-b)/delta:hi==g?2+(b-r)/delta:4+(r-g)/delta)+turns*6;
            uint Channel(float shift){
                float k=(hue+shift+6)%6;
                return (uint)MathF.Round(hi-delta*Clamp(Math.Min(k,4-k)));
            }
            return Channel(5)|Channel(3)<<8|Channel(1)<<16;
        }
        private void Write(int x,int y,uint color,int amount,bool fringe=false){
            if(amount<=0||p.before==null||p.Region!=null&&!p.Region[y*p.Width+x])return;
            amount=p.BrushAlpha(y*p.Width+x,amount);if(amount==0)return;
            var key=(x/Tile,y/Tile);
            int i=y%Tile*Tile+x%Tile;
            if(cached!=key){
                cached=key;
                if(!cover.TryGetValue(key,out var coverage))cover[key]=coverage=new byte[Tile*Tile];
                mask=coverage;dirty=false;
                if(!p.before.TryGetValue(key,out var source)){
                    source=p.Pixels.GetValueOrDefault(key,EmptyTile);p.before[key]=source;
                    p.Pixels[key]=(uint[])source.Clone();
                }
                original=source;dst=p.Pixels[key];
            }
            int priority=kind is Tip.Rainbow or Tip.SoftOutline?fringe?(amount+1)/2:128+amount/2:amount;
            if(mask[i]>=priority)return;
            mask[i]=(byte)priority;
            p.rgb=color&0xffffff;p.opacity=amount;
            dst[i]=!p.AlphaLock&&amount==255?p.rgb|0xff000000:p.Blend(original[i],false);
            if(!dirty){p.Dirty.Add(key);dirty=true;}
        }
        public void Add(float x,float y,float radius,float force,float packedTilt=0){
            dirty=false;
            var b=new InkPoint(x,y,radius,force);
            var a=last??b;
            if(kind==Tip.Bubble&&(last==null||x!=a.X||y!=a.Y))bubble.Add(b);
            if(kind==Tip.Stepped){
                int n=s.Steps-1;
                float change=b.Pressure-a.Pressure,from=0;
                void Part(float to){
                    float q=MathF.Round((a.Pressure+change*(from+to)*.5f)*n)/n;
                    float r=Math.Max(.5f,width*.5f*(s.StepWidth?.1f+.9f*q:1));
                    var start=new InkPoint(a.X+(b.X-a.X)*from,a.Y+(b.Y-a.Y)*from,r,q);
                    var end=new InkPoint(a.X+(b.X-a.X)*to,a.Y+(b.Y-a.Y)*to,r,q);
                    Segment(start,end);from=to;
                }
                if(change!=0)for(int i=0;i<n;i++){
                    float cut=(((change>0?i:n-1-i)+.5f)/n-a.Pressure)/change;
                    if(cut>0&&cut<1)Part(cut);
                }
                Part(1);
            }else {
                var tilt=PencilTiltCodec.Unpack(packedTilt);
                if(last!=null)tilt=((tilt.X+lastTilt.X)*.5f,(tilt.Y+lastTilt.Y)*.5f);
                Segment(a,b,tilt);
            }
            lastTilt=PencilTiltCodec.Unpack(packedTilt);
            last=b;p.rgb=primary;p.opacity=p.strokeOpacity;
        }
        private void Segment(InkPoint a,InkPoint b,(float X,float Y) tilt=default){
            float dx=b.X-a.X,dy=b.Y-a.Y,square=dx*dx+dy*dy,len=MathF.Sqrt(square);
            float extra=kind==Tip.SoftOutline?s.Edge*3:kind==Tip.Rainbow?s.Edge:0;
            float tx=kind==Tip.Pencil?tilt.X:0,ty=kind==Tip.Pencil?tilt.Y:0;
            float tiltLength=MathF.Sqrt(tx*tx+ty*ty);
            float reach=s.TiltSpread/200*Math.Min(1,tiltLength);
            if(tiltLength>0){tx/=tiltLength;ty/=tiltLength;}
            float pad=Math.Max(a.Radius,b.Radius)*(1+reach*2)+extra+1;
            int top=Math.Max(0,(int)MathF.Floor(Math.Min(a.Y,b.Y)-pad)),bottom=Math.Min(p.Height,(int)MathF.Ceiling(Math.Max(a.Y,b.Y)+pad));
            for(int y=top;y<bottom;y++){
                float f=dy==0?0:Clamp((y+.5f-a.Y)/dy);
                float slack=dy==0?1:Math.Min(1,pad/Math.Abs(dy));
                float left=a.X+dx*Clamp(f-slack),right=a.X+dx*Clamp(f+slack);
                int stop=Math.Min(p.Width,(int)MathF.Ceiling(Math.Max(left,right)+pad));
                for(int x=Math.Max(0,(int)MathF.Floor(Math.Min(left,right)-pad));x<stop;x++){
                    float u=x+.5f-a.X,v=y+.5f-a.Y,t=square==0?1:Clamp((u*dx+v*dy)/square);
                    u-=dx*t;v-=dy*t;
                    float r=a.Radius+(b.Radius-a.Radius)*t;
                    if(reach>0){
                        float along=(u*tx+v*ty-r*reach)/(1+reach);
                        v=v*tx-u*ty;u=along;
                    }
                    float dist=MathF.Sqrt(u*u+v*v);
                    if(dist>r+extra+.5f)continue;
                    float amount=Clamp(r+.5f-dist);
                    uint color=primary;
                    if(kind==Tip.Pencil){
                        float pressure=Clamp((a.Pressure+(b.Pressure-a.Pressure)*t-.01f)/.99f);
                        float density=s.ByPressure?(s.Weak+(s.Strong-s.Weak)*pressure)/100:s.Density/100f;
                        float grain=GrainNoise(x,y,31)*.72f+GrainNoise(x/3,y/3,31)*.28f;
                        amount=Clamp((density*Clamp((r+.5f-dist)/Math.Max(.5f,r/1.75f))-grain*.82f)*4);
                    }else if(kind==Tip.Stepped&&s.StepAlpha)amount*=a.Pressure;
                    else if(kind==Tip.SoftOutline&&dist>r){
                        float fade=Clamp((r+extra-dist)/Math.Max(1,extra));
                        amount=fade*fade*(3-2*fade);color=s.Sub;
                    }else if(kind==Tip.Rainbow){
                        float turns=(length+t*len)/s.Period;
                        if(dist>r&&s.Edge>0){
                            color=s.Both?Rotate(s.Sub,turns):s.Sub;
                            amount=Clamp(r+extra+.5f-dist);
                        }else color=Rotate(primary,turns);
                    }
                    Write(x,y,color,(int)MathF.Round(p.strokeOpacity*amount),dist>r);
                }
            }
            length+=len;
        }
        public void Finish(){
            if(kind!=Tip.Bubble||bubble.Count<3)return;
            dirty=false;
            Segment(bubble[^1],bubble[0]);
            p.PaintRings(new(default,bubble,new[]{bubble.Count}),(y,x,end)=>{
                int fill=(p.strokeOpacity*Math.Clamp(s.FillRatio,0,100)+50)/100;
                for(;x<end;x++)Write(x,y,s.Sub,fill);
            });
            p.rgb=primary;p.opacity=p.strokeOpacity;
        }
    }
}
