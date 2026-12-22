using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;

// Raster-only brush stamps. Coverage is accumulated against the stroke's original pixels.
public sealed class TextureBrushPath(Paper paper,Tip tip,float width,float angle,BrushMaterial? material,BrushMaterial? grain,float spacing=25,float density=1,bool pressureAlpha=false,bool modern=true)
{
    private readonly Dictionary<(int,int),byte[]> coverage=new();
    private float x,y,r,remaining,force=1;
    private bool started;
    private int lastOpacity;
    private float previousDensity,previousRoll;
    public TextureBrushPath Restart()=>new(paper,tip,width,angle,material,grain,spacing,density,pressureAlpha,modern);
    public void Finish(){
        if(started&&modern&&material!=null&&remaining<Step(r)-.001f){
            int previous=paper.TextureOpacity;
            try{paper.TextureOpacity=lastOpacity;Stamp(x,y,r,force,previousDensity,previousRoll);}
            finally{paper.TextureOpacity=previous;}
        }
        started=false;
    }
    private float Step(float radius)=>Math.Max(.5f,width*(tip==Tip.FixedSquare?Math.Clamp(spacing,5,300):20)/100);
    public void Add(float px,float py,float radius,float pressure=1,float? sampleDensity=null,float roll=0){
        float current=sampleDensity??density;
        lastOpacity=paper.TextureOpacity;
        if(!started){started=true;x=px;y=py;r=radius;force=pressure;previousDensity=current;previousRoll=roll;Stamp(x,y,r,force,current,roll);remaining=Step(r);return;}
        float dx=px-x,dy=py-y,len=MathF.Sqrt(dx*dx+dy*dy);
        if(len>0){
            while(remaining<=len){
                float t=remaining/len,rr=r+(radius-r)*t;
                Stamp(x+dx*t,y+dy*t,rr,force+(pressure-force)*t,previousDensity+(current-previousDensity)*t,
                    previousRoll==roll?roll:StampPath.MixRoll(previousRoll,roll,t));remaining+=Step(rr);
            }
            remaining-=len;
        }
        x=px;y=py;r=radius;force=pressure;previousDensity=current;previousRoll=roll;
    }
    private void Stamp(float cx,float cy,float radius,float pressure,float amount,float roll){
        if(radius<=0)return;
        float side=material==null?1:Math.Max(material.Width,material.Height);
        float rx=radius*(material==null?1:material.Width/side),ry=radius*(material==null?1:material.Height/side);
        if(material==null&&tip is Tip.Marker or Tip.MarkerPressure)rx*=.45f;
        paper.TextureStamp(cx,cy,rx,ry,tip is Tip.FixedSquare or Tip.Square||modern&&material!=null&&tip is not (Tip.Marker or Tip.MarkerPressure)?0:angle+(tip is Tip.Marker or Tip.MarkerPressure?roll*(MathF.PI/180):0),tip==Tip.FixedSquare||tip==Tip.Square,
            material,grain,coverage,amount,pressureAlpha?Math.Clamp(pressure,0,1):1);
    }
}

public sealed partial class Paper
{
    internal int TextureOpacity {get=>strokeOpacity;set=>strokeOpacity=value;}
    internal void TextureStamp(float cx,float cy,float rx,float ry,float angle,bool square,BrushMaterial? tip,BrushMaterial? grain,
        Dictionary<(int,int),byte[]> coverage,float density,float alpha){
        if(before==null||rx<=0||ry<=0)return;
        float c=MathF.Cos(angle),s=MathF.Sin(angle);
        float pad=Math.Abs(rx*c)+Math.Abs(ry*s)+1;
        int left=Math.Max(0,(int)MathF.Floor(cx-pad)),right=Math.Min(Width,(int)MathF.Ceiling(cx+pad));
        pad=Math.Abs(rx*s)+Math.Abs(ry*c)+1;
        int top=Math.Max(0,(int)MathF.Floor(cy-pad)),bottom=Math.Min(Height,(int)MathF.Ceiling(cy+pad));
        for(int ty=top/Tile;ty*Tile<bottom;ty++)
        for(int tx=left/Tile;tx*Tile<right;tx++){
            var key=(tx,ty);
            coverage.TryGetValue(key,out var mask);
            uint[]? dst=null,original=null;
            int stopX=Math.Min(right,(tx+1)*Tile),stopY=Math.Min(bottom,(ty+1)*Tile);
            for(int y=Math.Max(top,ty*Tile);y<stopY;y++)
            for(int x=Math.Max(left,tx*Tile);x<stopX;x++){
            int i=(y-ty*Tile)*Tile+x-tx*Tile;
            if(mask!=null&&mask[i]>=strokeOpacity)continue;
            if(Region!=null&&!Region[y*Width+x])continue;
            float dx=x+.5f-cx,dy=y+.5f-cy,u=(dx*c+dy*s)/rx,v=(dy*c-dx*s)/ry;
            float edge=tip!=null?tip.TipAt(u,v):square?
                (Math.Abs(u)<=1&&Math.Abs(v)<=1?1:0):
                BrushAntialias?Math.Clamp((1-MathF.Sqrt(u*u+v*v))*Math.Min(rx,ry)+.5f,0,1):
                u*u+v*v<=1?1:0;
            if(edge<=0)continue;
            float deposit=grain==null?density:grain.Graded?Math.Clamp((density-.74f*grain.PaperAt(x,y))*4,0,1):
                (density>grain.PaperAt(x,y)?1:0);
            int amount=BrushAlpha(y*Width+x,(int)MathF.Round(strokeOpacity*edge*deposit*alpha));
            if(amount<=0)continue;
            if(mask==null)coverage[key]=mask=new byte[Tile*Tile];
            if(mask[i]>=amount)continue;
            mask[i]=(byte)amount;
            if(dst==null){
                if(!before.TryGetValue(key,out original)){
                    original=Pixels.GetValueOrDefault(key,EmptyTile);before[key]=original;Pixels[key]=(uint[])original.Clone();
                }
                dst=Pixels[key];Dirty.Add(key);
            }
            opacity=amount;
            dst[i]=!AlphaLock&&BrushBlend is "default" or "source-over"&&(amount==255||original![i]>>24==0)?rgb|((uint)amount<<24):Blend(original![i],false);
            }
        }
        opacity=strokeOpacity;
    }
}
