using System;
namespace MasiMasiPainter.Core;

// Distance sampling follows public/script-brush.js. Radius includes pressure.
public sealed class StampPath(Paper paper,Tip tip,float size,float angle,uint seed,float squareSpacing=25,bool squarePressureAlpha=false)
{
    private float remaining;
    private readonly float[] ratios=new float[3];
    private float lastPressure=1;
    private float Interval(float r)=>tip is Tip.Square or Tip.FixedSquare?Math.Max(.5f,size*Math.Clamp(squareSpacing,5,300)/100):r/(r>100?14:r>20?10:r>5?4:2);
    private void Emit(float x,float y,float r,float pressure)
    {
        if(tip is Tip.Square or Tip.FixedSquare){
            if(squarePressureAlpha)paper.StampPressure(pressure);
            try{paper.Line(x,y,r,x,y,r,Tip.Square);}
            finally{if(squarePressureAlpha)paper.StampPressure(1);}
            return;
        }
        if(tip==Tip.MarkerPressure)paper.StampPressure(pressure);
        try{
        for(int i=0;i<3;i++)
        {
            float d=(1-i)*r/2, a=x+MathF.Cos(angle)*d,b=y+MathF.Sin(angle)*d,w=r*ratios[i]/2;
            paper.Line(a,b,w,a,b,w,Tip.Round);
        }
        }finally{if(tip==Tip.MarkerPressure)paper.StampPressure(1);}
    }
    private static float Pressure(float p)=>p>0?Math.Clamp(p,0,1):1;
    public void Start(float x,float y,float r,float pressure=1)
    {
        for(int i=0;i<3;i++)
        {
            seed=unchecked(seed*1664525+1013904223);
            ratios[i]=.9f+.2f*seed/4294967296f;
        }
        lastPressure=Pressure(pressure);
        Emit(x,y,r,lastPressure);
        remaining=Interval(r);
    }
    public void Move(float x,float y,float r,float ex,float ey,float er,float pressure=1)
    {
        float nextPressure=Pressure(pressure);
        float dx=ex-x,dy=ey-y,len=MathF.Sqrt(dx*dx+dy*dy);
        if(len<.001f){lastPressure=nextPressure;return;}
        while(remaining<=len)
        {
            float t=remaining/len,w=Math.Max(.25f,r+(er-r)*t);
            Emit(x+dx*t,y+dy*t,w,lastPressure+(nextPressure-lastPressure)*t);
            remaining+=Interval(w);
        }
        remaining-=len;
        lastPressure=nextPressure;
    }
}
