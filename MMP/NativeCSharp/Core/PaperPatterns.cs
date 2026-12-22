using System;
namespace MasiMasiPainter.Core;

// Deterministic paper height maps, following the Web paper-patterns.js recipe.
public static class PaperPatterns
{
    public static BrushMaterial Create(bool washi){
        const int side=1024,mask=side-1;
        uint seed=washi?87371u:32051u;
        float Random(){seed=unchecked(seed*1664525u+1013904223u);return (float)(seed/4294967296.0);}
        float Clamp(float n)=>Math.Clamp(n,0,1);
        float Ease(float n)=>n*n*(3-2*n);
        int Offset(int x,int y)=>(y&mask)*side+(x&mask);
        float[] Field(int cells){
            var grid=new float[cells*cells];for(int i=0;i<grid.Length;i++)grid[i]=Random();
            var result=new float[side*side];
            for(int y=0;y<side;y++){
                float gy=y*(cells/(float)side);int row=(int)gy;float ty=Ease(gy-row);
                int y0=row*cells,y1=((row+1)&(cells-1))*cells;
                for(int x=0;x<side;x++){
                    float gx=x*(cells/(float)side);int col=(int)gx,next=(col+1)&(cells-1);float tx=Ease(gx-col);
                    float a=grid[y0+col]+(grid[y0+next]-grid[y0+col])*tx;
                    float b=grid[y1+col]+(grid[y1+next]-grid[y1+col])*tx;
                    result[y*side+x]=a+(b-a)*ty;
                }
            }
            return result;
        }
        var output=new byte[side*side];
        if(washi){
            var cloudy=Field(32);var pulp=Field(128);var fine=Field(512);var fibers=new float[side*side];
            for(int i=0;i<290*16;i++){
                float x=Random()*side,y=Random()*side,angle=Random()*MathF.Tau;
                float ux=MathF.Cos(angle),uy=MathF.Sin(angle),length=7+36*MathF.Pow(Random(),2),
                    radius=.45f+.7f*Random(),bend=(Random()-.5f)*length*.28f,ax=x,ay=y;
                for(int step=1;step<=4;step++){
                    float t=step/4f,arc=bend*MathF.Sin(t*MathF.PI);
                    float bx=x+ux*length*t-uy*arc,by=y+uy*length*t+ux*arc,dx=bx-ax,dy=by-ay,len=dx*dx+dy*dy,pad=radius+1;
                    if(len>0)for(int py=(int)MathF.Floor(Math.Min(ay,by)-pad);py<=MathF.Ceiling(Math.Max(ay,by)+pad);py++)
                    for(int px=(int)MathF.Floor(Math.Min(ax,bx)-pad);px<=MathF.Ceiling(Math.Max(ax,bx)+pad);px++){
                        float ox=px+.5f-ax,oy=py+.5f-ay,s=Clamp((ox*dx+oy*dy)/len);
                        float dist=MathF.Sqrt((ox-s*dx)*(ox-s*dx)+(oy-s*dy)*(oy-s*dy));
                        float taper=.6f+.4f*MathF.Sin((step-1+s)/4*MathF.PI);
                        int p=Offset(px,py);fibers[p]=Math.Max(fibers[p],Clamp(1-dist/(radius*taper+.55f)));
                    }
                    ax=bx;ay=by;
                }
            }
            for(int i=0;i<output.Length;i++)output[i]=(byte)MathF.Round(255*Clamp(.46f+(cloudy[i]-.5f)*.3f+(pulp[i]-.5f)*.39f+(fine[i]-.5f)*.19f+fibers[i]*.36f));
        }else{
            var broad=Field(64);var fine=Field(512);var pits=new float[side*side];
            for(int i=0;i<2500*16;i++){
                float x=Random()*side,y=Random()*side,angle=Random()*MathF.PI,ux=MathF.Cos(angle),uy=MathF.Sin(angle);
                float radius=1.1f+4.7f*MathF.Pow(Random(),2),minor=radius*(.55f+.45f*Random()),depth=(.22f+.78f*Random())/2;
                for(int py=(int)MathF.Floor(y-radius);py<=MathF.Ceiling(y+radius);py++)
                for(int px=(int)MathF.Floor(x-radius);px<=MathF.Ceiling(x+radius);px++){
                    float dx=px+.5f-x,dy=py+.5f-y,a=(dx*ux+dy*uy)/radius,b=(dy*ux-dx*uy)/minor,amount=1-a*a-b*b;
                    if(amount<=0)continue;
                    int p=Offset(px,py);pits[p]=Math.Max(pits[p],amount*amount*depth);
                }
            }
            for(int y=0;y<side;y++)for(int x=0;x<side;x++){
                int i=Offset(x,y);float pit=pits[i],relief=(pit-pits[Offset(x-1,y-1)])*.18f;
                output[i]=(byte)MathF.Round(255*Clamp(.36f+(broad[i]-.5f)*.27f+(fine[i]-.5f)*.19f+pit*.97f+relief));
            }
        }
        return new BrushMaterial("paper",side,side,output);
    }
}
