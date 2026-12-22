using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;
public readonly record struct SaiSettings(float Blend,float Water,float Stretch,float Hardness,float Blur);
public sealed partial class Paper
{
    internal sealed class SaiStroke
    {
        private readonly Paper page;
        private readonly SaiSettings s;
        private readonly Vector4[] field;
        private Vector4[] strip=Array.Empty<Vector4>();
        private readonly int n;
        private readonly float width;
        private readonly Vector3 color;
        private bool started;
        private Vector2 last;
        public SaiStroke(Paper paper,float size,SaiSettings settings){
            page=paper;width=size;s=settings;n=Math.Clamp((int)MathF.Ceiling(width/8),8,16);
            field=new Vector4[n*n];color=Rgb(page.rgb);
        }
        private static Vector3 Rgb(uint c)=>new(c&255,c>>8&255,c>>16&255);
        private static uint Byte(float c)=>(uint)Math.Clamp(MathF.Round(c),0,255);
        public void Dab(float x,float y,float r,float pressure,bool pressureAlpha){
            float alpha=page.strokeOpacity/255f*(pressureAlpha?pressure:1);
            if(page.before==null||alpha<=0||x+r<0||y+r<0||x-r>=page.Width||y-r>=page.Height)return;
            float water=s.Water/100,blend=s.Blend/100,stretch=s.Stretch/100,hard=s.Hardness/100;
            float blur=s.Blur/100*MathF.Pow(1-pressure,1.3f);
            float paint=(1-water)*(1-.65f*blend)*(1-.85f*blur);
            if(paint<=0&&blend<=0)return;
            var center=new Vector2(x,y);
            float travel=started?Vector2.Distance(center,last)/width:.2f;
            float refresh=started?1-MathF.Exp(-travel*(.15f+14*(1-stretch)*(1-stretch))):1;
            float flow=1-MathF.Exp(-Math.Max(.01f,travel)*7);
            started=true;last=center;
            // Snapshot the spatial pigment field before depositing any of this dab.
            int reach=blur>.001f?1:0;
            for(int j=0;j<n;j++)for(int i=0;i<n;i++){
                float px=x+((2*i+1f)/n-1)*r,py=y+((2*j+1f)/n-1)*r;
                float mass=0,total=0;
                Vector3 sum=default;
                for(int v=-reach;v<=reach;v++)for(int u=-reach;u<=reach;u++){
                    float weight=(u==0?2:1)*(v==0?2:1);total+=weight;
                    int col=(int)MathF.Floor(px+u*r*blur*.3f),row=(int)MathF.Floor(py+v*r*blur*.3f);
                    if((uint)col>=page.Width||(uint)row>=page.Height)continue;
                    uint c=page.At(col,row);float a=(c>>24)*weight/255;
                    sum+=Rgb(c)*a;mass+=a;
                }
                float deposit=paint*alpha,mix=deposit+mass/total*blend,target=Math.Max(mass/total,deposit);
                Vector3 weighted=mix==0?default:(color*deposit+sum*(blend/total))*(target/mix);
                int index=j*n+i;
                field[index]=Vector4.Lerp(field[index],new Vector4(weighted,target),refresh);
            }
            int left=Math.Max(0,(int)MathF.Floor(x-r)),right=Math.Min(page.Width,(int)MathF.Ceiling(x+r));
            int columns=right-left;
            if(columns<=0)return;
            if(strip.Length<columns*n)strip=new Vector4[columns*n];
            for(int col=left;col<right;col++){
                float fx=Math.Clamp(((col+.5f-x)/r+1)*n*.5f-.5f,0,n-1);
                int u=(int)fx,v=Math.Min(u+1,n-1);fx-=u;
                for(int j=0;j<n;j++)strip[j*columns+col-left]=Vector4.Lerp(field[j*n+u],field[j*n+v],fx);
            }
            int bottom=Math.Min(page.Height,(int)MathF.Ceiling(y+r));
            for(int row=Math.Max(0,(int)MathF.Floor(y-r));row<bottom;row++){
                float dy=(row+.5f-y)/r;
                float half=r*MathF.Sqrt(Math.Max(0,1-dy*dy));
                int end=Math.Min(right,(int)MathF.Floor(x+half-.5f)+1);
                float fy=Math.Clamp((dy+1)*n*.5f-.5f,0,n-1);
                int a=(int)fy*columns,b=Math.Min(a+columns,(n-1)*columns);fy-=MathF.Floor(fy);
                for(int col=Math.Max(left,(int)MathF.Ceiling(x-half-.5f));col<end;){
                    var key=(col/Tile,row/Tile);
                    int stop=Math.Min(end,(key.Item1+1)*Tile);
                    var data=page.Pixels.GetValueOrDefault(key,EmptyTile);
                    bool saved=page.before.ContainsKey(key);
                    bool touched=false;
                    for(;col<stop;col++){
                        if(page.Region!=null&&!page.Region[row*page.Width+col])continue;
                        float dx=(col+.5f-x)/r;
                        float ramp=Math.Clamp((MathF.Sqrt(dx*dx+dy*dy)-hard)/Math.Max(.001f,1-hard),0,1);
                        float coverage=alpha*(1-ramp*ramp*(3-2*ramp));
                        if(page.brushEdges!=null&&page.brushEdges.TryGetValue(row*page.Width+col,out var weight))coverage*=weight/16f;
                        if(coverage<=0)continue;
                        var src=Vector4.Lerp(strip[a+col-left],strip[b+col-left],fy);
                        int pos=row%Tile*Tile+col%Tile;
                        uint old=data[pos];
                        float q=coverage*flow,baseA=(old>>24)/255f,keep=baseA*(1-q),mixed=keep+src.W*q;
                        float next=paint>0?Math.Max(baseA,coverage*(1-.8f*water)):mixed;
                        if(next<=0&&baseA==0)continue;
                        Vector3 rgb=mixed==0?default:(Rgb(old)*keep+new Vector3(src.X,src.Y,src.Z)*q)/mixed;
                        uint opacity=page.AlphaLock?old>>24:Byte(next*255);
                        uint value=opacity==0?0:Byte(rgb.X)|Byte(rgb.Y)<<8|Byte(rgb.Z)<<16|opacity<<24;
                        if(value==old)continue;
                        if(!saved){
                            page.before[key]=data;page.Pixels[key]=data=(uint[])data.Clone();saved=true;
                        }
                        data[pos]=value;touched=true;
                    }
                    if(touched)page.Dirty.Add(key);
                }
            }
        }
    }
}
