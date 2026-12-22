using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;

public readonly record struct WetSettings(int Edge,uint EdgeColor,float Pickup,float Refill,float Fringe,float Pressure,bool Join=true);
public sealed partial class Paper
{
    internal sealed class WetStroke(Paper page, Tip tip, WetSettings s,WaterMixSettings mixing=default,bool snapshot=false,float width=0)
    {
        private readonly Dictionary<(int,int),byte[]> masks=new();
        private readonly Vector3 paint=ColorOf(page.rgb);
        private Vector3 carrier=ColorOf(page.rgb);
        private bool loaded;
        private static Vector3 ColorOf(uint c)=>new(c&255,c>>8&255,c>>16&255);
        private static uint PackColor(Vector3 c,int a)=>(uint)MathF.Round(c.X)|((uint)MathF.Round(c.Y)<<8)|((uint)MathF.Round(c.Z)<<16)|((uint)a<<24);
        private float pigmentAlpha=1;
        private Vector3 fresh=ColorOf(page.rgb);
        private float mixX,mixY;
        private readonly WetSource? source=snapshot&&mixing.Active?new(page,mixing.SampleSteps==3):null;
        private bool hasSample;
        private float sampleX,sampleY,sampleAlpha;
        private Vector3 sampleColor;
        private void Pickup(float x,float y,float r,float force){
            Vector3 sum=default;float weight=0;int count=0;
            int reach=mixing.SampleSteps;
            if(mixing.Active&&mixing.SampleV2&&hasSample&&mixing.ReuseSample(x-sampleX,y-sampleY,source==null?r:width/2)){
                sum=sampleColor;weight=sampleAlpha;count=1;
            }else{
            float sampleRadius=mixing.Active&&mixing.SampleV2?mixing.SampleRadius(r):r*.22f*reach;
            for(int j=-reach;j<=reach;j++)for(int i=-reach;i<=reach;i++){
                if(mixing.Active&&mixing.SampleV2?!WaterMixSettings.InSampleDisk(i,j,reach):i*i+j*j>reach*reach+1)continue;count++;
                float sx=x+i*sampleRadius/reach,sy=y+j*sampleRadius/reach;
                if(source!=null){
                    var cell=source.Read(sx,sy);
                    sum+=new Vector3(cell.X,cell.Y,cell.Z);weight+=cell.W;continue;
                }
                int u=(int)MathF.Floor(sx),v=(int)MathF.Floor(sy);
                if((uint)u>=page.Width||(uint)v>=page.Height)continue;
                uint c=page.At(u,v);float w=c>>24;
                weight+=w;sum+=ColorOf(c)*w;
            }
            if(mixing.Active&&mixing.SampleV2){hasSample=true;sampleX=x;sampleY=y;sampleColor=sum/count;sampleAlpha=weight/count;sum=sampleColor;weight=sampleAlpha;count=1;}
            }
            if(mixing.Active){
                float sourceAlpha=weight/(255*Math.Max(1,count));
                float distance=MathF.Sqrt((x-mixX)*(x-mixX)+(y-mixY)*(y-mixY));
                var result=mixing.Carry(fresh,sum/(255*Math.Max(1,count)),sourceAlpha,
                    carrier,loaded?pigmentAlpha:0,distance,source==null?r*2:width);
                mixX=x;mixY=y;
                carrier=result.Color;pigmentAlpha=result.Alpha;
                loaded=true;return;
            }
            float p=force*s.Pressure/100,refill=s.Refill/100;
            carrier=Vector3.Lerp(carrier,paint,refill+(1-refill)*p*p);
            if(weight>0)carrier=Vector3.Lerp(carrier,sum/weight,s.Pickup/100*(1-.85f*p)*(loaded?.24f:1));
            loaded=true;
        }
        public void Dab(float x,float y,float radius,float force,bool pressureAlpha){
            if(page.before==null||page.strokeOpacity==0)return;
            bool water=tip==Tip.Water;
            int alpha=(int)MathF.Round(page.strokeOpacity*(pressureAlpha?force:1));
            if(alpha==0)return;
            if(!water&&s.Join)page.before.Outline=masks;
            if(water)Pickup(x,y,radius,force);
            if(mixing.Active)alpha=(int)MathF.Round(alpha*pigmentAlpha);
            if(alpha<=0)return;
            float outer=water?radius+(mixing.Mode==3?Math.Min(48,radius*.28f*mixing.Bleed/100):0):radius+s.Edge;
            int bottom=Math.Min(page.Height,(int)MathF.Ceiling(y+outer));
            for(int v=Math.Max(0,(int)MathF.Floor(y-outer));v<bottom;v++){
                float dy=v+.5f-y,half=MathF.Sqrt(Math.Max(0,outer*outer-dy*dy));
                int end=Math.Min(page.Width,(int)MathF.Floor(x+half-.5f)+1);
                for(int u=Math.Max(0,(int)MathF.Ceiling(x-half-.5f));u<end;){
                    var key=(u/Tile,v/Tile);
                    var prior=!water&&s.Join?page.bodies.GetValueOrDefault(key):null;
                    int stop=Math.Min(end,(key.Item1+1)*Tile);
                    if(!masks.TryGetValue(key,out var mask))masks[key]=mask=new byte[Tile*Tile];
                    uint[]? dst=null,original=null;
                    for(;u<stop;u++){
                        if(page.Region!=null&&!page.Region[v*page.Width+u])continue;
                        int edgeAlpha=page.BrushAlpha(v*page.Width+u,alpha);
                        if(edgeAlpha==0)continue;
                        int i=v%Tile*Tile+u%Tile;float dx=u+.5f-x;
                        // Active mixing only adds new coverage. Edge falloff can only reduce it.
                        if(water&&mixing.Active&&mask[i]>=edgeAlpha)continue;
                        if(water&&mixing.Mode==3&&outer>radius){
                            float t=Math.Clamp((MathF.Sqrt(dx*dx+dy*dy)-radius)/(outer-radius),0,1);
                            edgeAlpha=(int)MathF.Round(edgeAlpha*(1-t*t*(3-2*t)));
                            if(edgeAlpha==0)continue;
                        }
                        bool body=dx*dx+dy*dy<=radius*radius;
                        if(!body&&prior?[i]==true)continue;
                        if(!water&&mask[i]>=(body?2:1))continue;
                        if(dst==null){
                            if(!page.before.TryGetValue(key,out original)){
                                original=page.Pixels.GetValueOrDefault(key,EmptyTile);
                                page.before[key]=original;page.Pixels[key]=(uint[])original.Clone();
                            }
                            dst=page.Pixels[key];page.Dirty.Add(key);
                        }
                        if(page.AlphaLock&&original![i]>>24==0)continue;
                        if(!water){
                            mask[i]=(byte)(body?2:1);
                            uint oldRgb=page.rgb;page.opacity=edgeAlpha;
                            if(!body)page.rgb=s.EdgeColor&0xffffff;
                            dst[i]=page.Blend(original![i],false);
                            page.rgb=oldRgb;page.opacity=page.strokeOpacity;
                        }else{
                            int old=mask[i],next=Math.Max(old,edgeAlpha);
                            float mix=Math.Max((next-old)/(float)Math.Max(1,255-old),mixing.Active?0:s.Pickup*.0014f*edgeAlpha/255);
                            float a=(dst[i]>>24)/255f,den=mix+a*(1-mix);
                            if(den<=0)continue;
                            int baseAlpha=(int)(original![i]>>24);
                            dst[i]=PackColor(Vector3.Lerp(ColorOf(dst[i]),carrier,mix/den),page.AlphaLock?baseAlpha:baseAlpha+((255-baseAlpha)*next+127)/255);
                            mask[i]=(byte)next;
                        }
                    }
                }
            }
        }
        public void Finish(float width){
            if(tip!=Tip.Water||s.Fringe<=0||mixing.Active)return;
            int radius=Math.Clamp((int)MathF.Round(width*.035f),1,8);
            int Coverage(int x,int y)=>x>=0&&y>=0&&masks.TryGetValue((x/Tile,y/Tile),out var m)?m[y%Tile*Tile+x%Tile]:0;
            foreach(var (key,mask) in masks){
                if(!page.Pixels.TryGetValue(key,out var dst))continue;
                for(int i=0;i<mask.Length;i++){
                    int c=mask[i];if(c==0)continue;
                    int x=key.Item1*Tile+i%Tile,y=key.Item2*Tile+i/Tile;
                    int min=Math.Min(Math.Min(Coverage(x-radius,y),Coverage(x+radius,y)),Math.Min(Coverage(x,y-radius),Coverage(x,y+radius)));
                    if(min>=c)continue;
                    float amount=s.Fringe*.006f*(c-min)/c;
                    int a=(int)(dst[i]>>24);
                    dst[i]=PackColor(ColorOf(dst[i])*(1-amount),page.AlphaLock?a:a+(int)MathF.Round((255-a)*c/255f*amount));
                    page.Dirty.Add(key);
                }
            }
        }
    }
}



