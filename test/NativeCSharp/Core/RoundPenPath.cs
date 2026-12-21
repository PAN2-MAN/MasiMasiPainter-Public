using System;
namespace MasiMasiPainter.Core;

public sealed class RoundPenPath(Paper paper,float width,RoundPenSettings settings)
{
    private bool started;
    private float x,y,pressure,ema,remaining;
    private uint random=1;
    private float Interval=>Math.Max(.5f,width*.125f)*(1+settings.Ooze);
    private float Angle(){
        random=unchecked(random*1664525+1013904223);
        return (random/4294967296f*2-1)*MathF.PI;
    }
    private static float Pressure(float p)=>p>0?Math.Clamp(p,0,1):1;
    private void Stamp(float px,float py,float force,float nx,float ny){
        StampCount++;ema=force*.5f+ema*.5f;
        float low=width*Math.Clamp(settings.MinimumPercent,0,100)/100;
        float radius=Math.Max(.5f,(low+(width-low)*ema)*.5f);
        bool ooze=settings.Ooze>0;
        float angle=ooze?Angle():0;
        if(settings.PressureAlpha)paper.StampPressure(ema);
        try{
            paper.EllipseStamp(px,py, radius*(ooze?.45f:1),radius,angle);
            for(int i=1;i<=Math.Clamp(settings.Lines,0,5);i++){
                float d=i*Math.Clamp(settings.Spacing,0,500);
                paper.EllipseStamp(px+nx*d,py+ny*d,radius*(ooze?.45f:1),radius,ooze?Angle():0);
                paper.EllipseStamp(px-nx*d,py-ny*d,radius*(ooze?.45f:1),radius,ooze?Angle():0);
            }
        }finally{if(settings.PressureAlpha)paper.StampPressure(1);}
    }
    // Zero keeps legacy distance sampling for existing vectors and recordings.
    private float phase;
    internal int StampCount {get;private set;}
    public void Add(float px,float py,float force,int clock=0){
        float p=Pressure(force);
        if(!started){
            started=true;x=px;y=py;pressure=p;remaining=Interval;return;
        }
        float dx=px-x,dy=py-y,len=MathF.Sqrt(dx*dx+dy*dy);
        if(len<.001f)return;
        float nx=-dy/len,ny=dx/len;
        // The first sample uses the first segment's direction for the parallel lines.
        if(ema==0){Stamp(x,y,pressure,nx,ny);}
        if(clock>0){
            float elapsed=Math.Clamp(clock-1,0,250000)/1000000f;
            float stride=Math.Clamp(len*(1+settings.Ooze)/Math.Max(.001f,720*elapsed),
                Math.Max(.25f,width*.05f),Math.Max(.5f,width*.35f));
            float units=len/stride;
            for(float u=1-phase;u<=units;u++){
                float t=u/units;
                Stamp(x+dx*t,y+dy*t,pressure+(p-pressure)*t,nx,ny);
            }
            phase=(phase+units)%1;
            x=px;y=py;pressure=p;return;
        }
        while(remaining<=len){
            float t=remaining/len;
            Stamp(x+dx*t,y+dy*t,pressure+(p-pressure)*t,nx,ny);
            remaining+=Interval;
        }
        remaining-=len;x=px;y=py;pressure=p;
    }
    public void FinishDot(){
        if(started && ema==0)Stamp(x,y,pressure,0,1);
    }
}

public sealed partial class Paper
{
    internal void EllipseStamp(float x,float y,float rx,float ry,float angle)
    {
        float c=MathF.Cos(angle),s=MathF.Sin(angle);
        float extent=MathF.Sqrt(rx*rx*s*s+ry*ry*c*c);
        float a=c*c/(rx*rx)+s*s/(ry*ry);
        float b=2*c*s*(1/(rx*rx)-1/(ry*ry));
        float d=s*s/(rx*rx)+c*c/(ry*ry);
        int top=Math.Max(0,(int)MathF.Ceiling(y-extent-.5f));
        int bottom=Math.Min(Height-1,(int)MathF.Floor(y+extent-.5f));
        for(int row=top;row<=bottom;row++){
            float v=row+.5f-y,disc=b*b*v*v-4*a*(d*v*v-1);
            if(disc<0)continue;
            float root=MathF.Sqrt(disc);
            int left=Math.Max(0,(int)MathF.Ceiling(x+(-b*v-root)/(2*a)-.5f));
            int right=Math.Min(Width,(int)MathF.Floor(x+(-b*v+root)/(2*a)-.5f)+1);
            if(left<right)WriteRow(row,left,right,Tip.Round);
        }
    }
}
