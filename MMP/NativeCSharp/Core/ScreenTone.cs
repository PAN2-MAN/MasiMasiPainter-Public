using System;
namespace MasiMasiPainter.Core;
public sealed class ScreenTone
{
    private const int Size=128;
    private static readonly float[]?[] ranks=new float[6][];
    private readonly bool[] ink=new bool[Size*Size];
    private readonly int[] positions;
    public ScreenTone(int width,int height,int count,int density,int shape){
        if(count is <1 or >1000||density is <0 or >100||shape is <0 or >5)throw new ArgumentOutOfRangeException();
        var rank=ranks[shape]??=Build(shape);
        var sorted=(float[])rank.Clone();Array.Sort(sorted);
        float limit=density==0?-1:sorted[(sorted.Length*density-1)/100];
        for(int i=0;i<rank.Length;i++)ink[i]=rank[i]<=limit;
        positions=new int[Math.Max(width,height)];
        int span=Math.Min(width,height);
        for(int i=0;i<positions.Length;i++)positions[i]=(int)(((2L*i+1)*count*Size/(2*span))%Size);
    }
    public bool Contains(int x,int y)=>ink[positions[y]*Size+positions[x]];
    private static float[] Build(int shape){
        // Rank each point by the first radius at which a repeating mark covers it.
        var rank=new float[Size*Size];
        float Measure(float x,float y){
            switch(shape){
                case 0:return x*x+y*y;
                case 1:return Math.Max(Math.Abs(x),Math.Abs(y));
                case 2:return Math.Abs(x)+Math.Abs(y);
                case 3:
                    float a=MathF.Abs(MathF.IEEERemainder(MathF.Atan2(x,-y),MathF.Tau/5));
                    return MathF.Sqrt(x*x+y*y)*(MathF.Cos(a)+2.404f*MathF.Sin(a));
                case 4:
                    x=Math.Abs(x);
                    float lo=0,hi=1;
                    for(int i=0;i<15;i++){
                        float t=(lo+hi)/2,u=1-t;
                        float bx=6*u*u*t+3*u*t*t,by=u*u*u-.75f*u*u*t-4.5f*u*t*t-.65f*t*t*t;
                        if(by*x>bx*y)lo=t;else hi=t;
                    }
                    float v=1-hi;
                    return x/(6*v*v*hi+3*v*hi*hi);
                default:
                    float u0=Math.Abs(x),v0=Math.Abs(y);
                    return Math.Max(Math.Max(u0,v0),Math.Min(u0,v0)/.3f);
            }
        }
        for(int j=0;j<Size;j++)for(int i=0;i<Size;i++){
            float x=(i+.5f)/Size-.5f,y=(j+.5f)/Size-.5f;
            float value=Measure(x,y);
            if(shape is 3 or 4)
                for(int u=-1;u<=1;u++)for(int v=-1;v<=1;v++)
                    if(u!=0||v!=0)value=Math.Min(value,Measure(x+u,y+v));
            rank[j*Size+i]=value;
        }
        return rank;
    }
}
