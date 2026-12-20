using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;

public readonly record struct AirbrushSettings(float Flow,float Softness,bool PressureAlpha);

public sealed class AirbrushPath(Paper paper,float width,AirbrushSettings settings)
{
    private readonly Dictionary<(int,int),float[]> coverage=new();
    private bool started;
    private float x,y,r,pressure,remaining;
    private float Step=>Math.Max(.2f,width*.1f);
    private static float Pressure(float p)=>p>0?Math.Clamp(p,0,1):1;
    private void Stamp(float px,float py,float radius,float p)=>
        paper.AirStamp(px,py,radius,settings.Flow/100*(settings.PressureAlpha?p:1),settings.Softness/100,coverage);
    public void Add(float px,float py,float radius,float force)
    {
        float p=Pressure(force);
        if(!started){started=true;x=px;y=py;r=radius;pressure=p;remaining=Step;Stamp(x,y,r,p);return;}
        float dx=px-x,dy=py-y,len=MathF.Sqrt(dx*dx+dy*dy);
        if(len<.001f){Stamp(px,py,radius,p);r=radius;pressure=p;return;}
        while(remaining<=len){
            float t=remaining/len;
            Stamp(x+dx*t,y+dy*t,r+(radius-r)*t,pressure+(p-pressure)*t);
            remaining+=Step;
        }
        remaining-=len;x=px;y=py;r=radius;pressure=p;
    }
}

public sealed partial class Paper
{
    internal void AirStamp(float x,float y,float radius,float flow,float softness,Dictionary<(int,int),float[]> coverage)
    {
        if(flow<=0 || before==null)return;
        radius=Math.Max(.5f,radius);
        int left=Math.Max(0,(int)MathF.Floor(x-radius)),right=Math.Min(Width,(int)MathF.Ceiling(x+radius));
        int top=Math.Max(0,(int)MathF.Floor(y-radius)),bottom=Math.Min(Height,(int)MathF.Ceiling(y+radius));
        float core=(1-Math.Clamp(softness,0,1))*.65f;
        for(int row=top;row<bottom;row++)for(int col=left;col<right;){
            var key=(col/Tile,row/Tile);
            int end=Math.Min(right,(col/Tile+1)*Tile);
            if(!coverage.TryGetValue(key,out var mask))coverage[key]=mask=new float[Tile*Tile];
            uint[]? dst=null,original=null;
            for(int px=col;px<end;px++){
                float dx=(px+.5f-x)/radius,dy=(row+.5f-y)/radius;
                float dist=MathF.Sqrt(dx*dx+dy*dy);if(dist>=1)continue;
                float t=Math.Clamp((dist-core)/(1-core),0,1),fall=(1-t*t)*(1-t*t);
                int i=row%Tile*Tile+px%Tile;
                float amount=Math.Min(1,mask[i]+flow*fall);
                if(amount==mask[i])continue;
                mask[i]=amount;
                if(dst==null){
                    if(!Pixels.TryGetValue(key,out var existing))Pixels[key]=existing=new uint[Tile*Tile];
                    if(!before.TryGetValue(key,out original)){
                        original=existing;before[key]=original;Pixels[key]=existing=(uint[])existing.Clone();
                    }
                    dst=existing;Dirty.Add(key);
                }
                opacity=(int)MathF.Round(strokeOpacity*amount);
                dst[i]=opacity==0?original![i]:opacity==255?rgb|0xff000000u:Blend(original![i],false);
            }
            col=end;
        }
        opacity=strokeOpacity;
    }
}
