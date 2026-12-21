using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;

public readonly record struct AirbrushSettings(float Flow,float Softness,bool PressureAlpha,
    Tip Kind=Tip.Airbrush,float GrainSize=1.6f,float Grain=65,float Bleed=20,float Angle=30,WetSettings Wet=default,SaiSettings Sai=default,DecorSettings Decor=default);

public sealed class AirbrushPath(Paper paper,float width,AirbrushSettings settings)
{
    private readonly Dictionary<(int,int),float[]> coverage=new();
    private bool started;
    private float x,y,r,pressure,remaining;
    private readonly Paper.SaiStroke? sai=settings.Kind==Tip.SaiWater?new(paper,width,settings.Sai):null;
    private readonly Paper.WetStroke? wet=settings.Kind is Tip.Water or Tip.Outline?new(paper,settings.Kind,settings.Wet):null;
    private readonly Paper.DecorStroke? decor=settings.Kind is Tip.Pencil or Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Stepped?new(paper,width,settings.Kind,settings.Decor):null;
    public void Finish(){wet?.Finish(width);decor?.Finish();}
    private float Step=>wet!=null||sai!=null?Math.Max(.5f,r*.18f):Math.Max(.2f,width*.1f);
    private static float Pressure(float p)=>p>0?Math.Clamp(p,0,1):1;
    private int index;
    private float direction=settings.Angle*MathF.PI/180,smoothed;
    private void Stamp(float px,float py,float radius,float p){
        if(sai!=null){sai.Dab(px,py,radius,p,settings.PressureAlpha);return;}
        if(wet!=null){wet.Dab(px,py,radius,p,settings.PressureAlpha);return;}
        smoothed=index==0?p:.6f*p+.4f*smoothed;
        paper.AirStamp(px,py,radius,settings.Flow/100*(settings.PressureAlpha?(settings.Kind==Tip.Airbrush?p:smoothed):1),
            settings.Softness/100,coverage,settings,index++,direction);
    }
    public void Add(float px,float py,float radius,float force)
    {
        float p=Pressure(force);
        if(decor!=null){decor.Add(px,py,radius,p);return;}
        if(!started){started=true;x=px;y=py;r=radius;pressure=p;remaining=Step;Stamp(x,y,r,p);return;}
        float dx=px-x,dy=py-y,len=MathF.Sqrt(dx*dx+dy*dy);
        if(settings.Kind==Tip.CopicBrush&&len>.001f)direction=MathF.Atan2(dy,dx);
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
    private static float GrainNoise(int x,int y,uint seed){
        unchecked{
            uint h=(uint)x*374761393u+(uint)y*668265263u+seed;
            h=(h^(h>>13))*1274126177u;
            return ((h^(h>>16))&65535)/65535f;
        }
    }
    internal void AirStamp(float x,float y,float radius,float flow,float softness,Dictionary<(int,int),float[]> coverage,
        AirbrushSettings settings=default,int stamp=0,float angle=0)
    {
        if(flow<=0 || before==null)return;
        radius=Math.Max(.5f,radius);
        int left=Math.Max(0,(int)MathF.Floor(x-radius)),right=Math.Min(Width,(int)MathF.Ceiling(x+radius));
        int top=Math.Max(0,(int)MathF.Floor(y-radius)),bottom=Math.Min(Height,(int)MathF.Ceiling(y+radius));
        float core=(1-Math.Clamp(softness,0,1))*.65f;
        bool copic=settings.Kind is Tip.CopicBrush or Tip.CopicMarker;
        float cs=MathF.Cos(angle),sn=MathF.Sin(angle),ratio=settings.Kind==Tip.CopicMarker?.28f:.8f;
        uint seed=unchecked(1u+(uint)(stamp+1)*1013904223u);
        for(int row=top;row<bottom;row++)for(int col=left;col<right;){
            var key=(col/Tile,row/Tile);
            int end=Math.Min(right,(col/Tile+1)*Tile);
            if(!coverage.TryGetValue(key,out var mask))coverage[key]=mask=new float[Tile*Tile];
            uint[]? dst=null,original=null;
            for(int px=col;px<end;px++){
                if(Region!=null&&!Region[row*Width+px])continue;
                float dx=(px+.5f-x)/radius,dy=(row+.5f-y)/radius;
                float u=dx*cs+dy*sn,v=dy*cs-dx*sn;
                float dist=MathF.Sqrt(copic?u*u+v*v/(ratio*ratio):dx*dx+dy*dy);if(dist>=1)continue;
                float t=Math.Clamp((dist-core)/(1-core),0,1),fall=(1-t*t)*(1-t*t);
                if(settings.Kind==Tip.GrainAir){
                    float g=settings.GrainSize,gx=(px+.5f)/g,gy=(row+.5f)/g;
                    int cx=(int)gx,cy=(int)gy;
                    if(GrainNoise(cx,cy,seed)>.55f-.004f*settings.Grain)continue;
                    float ox=gx-cx-.15f-.7f*GrainNoise(cx,cy,seed+97);
                    float oy=gy-cy-.15f-.7f*GrainNoise(cx,cy,seed+193);
                    fall*=Math.Clamp((.38f-MathF.Sqrt(ox*ox+oy*oy))*g+.5f,0,1);
                }else if(copic){
                    float bleed=settings.Bleed/100,z=(dist-.87f)/.09f;
                    float edge=Math.Clamp((1-dist)/(.025f+.12f*bleed),0,1);
                    float grain=GrainNoise((int)((px+.5f)/.8f),(int)((row+.5f)/.8f),104729);
                    float fiber=GrainNoise((int)MathF.Floor(u*radius/.75f),(int)MathF.Floor(v*radius/5),1);
                    fall=edge*(.88f+.22f*bleed*MathF.Exp(-z*z))*(1-settings.Grain/100*(1-.65f*grain-.35f*fiber));
                }
                int i=row%Tile*Tile+px%Tile;
                float amount=copic?Math.Max(mask[i],flow*fall):Math.Min(1,mask[i]+flow*fall);
                if(amount==mask[i])continue;
                mask[i]=amount;
                if(dst==null){
                    if(!Pixels.TryGetValue(key,out var existing))Pixels[key]=existing=new uint[Tile*Tile];
                    if(!before.TryGetValue(key,out original)){
                        original=existing;before[key]=original;Pixels[key]=existing=(uint[])existing.Clone();
                    }
                    dst=existing;Dirty.Add(key);
                }
                opacity=BrushAlpha(row*Width+px,(int)MathF.Round(strokeOpacity*amount));
                dst[i]=opacity==0?original![i]:!AlphaLock&&opacity==255?rgb|0xff000000u:Blend(original![i],false);
            }
            col=end;
        }
        opacity=strokeOpacity;
    }
}
