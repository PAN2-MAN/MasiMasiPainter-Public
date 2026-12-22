using System;
using System.Linq;
namespace MasiMasiPainter.Core;

public readonly record struct CurvePoint(float X,float Y);

// Monotone cubic Hermite interpolation, matching OpacityInfluences.compile.
public sealed class ResponseCurve
{
    private readonly CurvePoint[] points;
    private readonly float[] slopes;
    public CurvePoint[] Points => (CurvePoint[])points.Clone();
    public ResponseCurve(params CurvePoint[] values)
    {
        if(values.Length<2||values.Length>10||values[0].X!=0||values[^1].X!=100||
           values.Any(p=>!float.IsFinite(p.X)||!float.IsFinite(p.Y)||p.Y<0||p.Y>100)||
           values.Zip(values.Skip(1),(a,b)=>b.X>a.X).Any(ok=>!ok))
            throw new ArgumentException("Invalid response curve");
        points=(CurvePoint[])values.Clone();
        var gradients=points.Zip(points.Skip(1),(a,b)=>(b.Y-a.Y)/(b.X-a.X)).ToArray();
        slopes=new float[points.Length];slopes[0]=gradients[0];slopes[^1]=gradients[^1];
        for(int i=1;i<slopes.Length-1;i++){
            float a=gradients[i-1],b=gradients[i];
            slopes[i]=a*b>0?2*a*b/(a+b):0;
        }
    }
    public static ResponseCurve Linear()=>new(new(0,0),new(100,100));
    public static ResponseCurve Neutral()=>new(new(0,100),new(100,100));
    public float Evaluate(float input)
    {
        float x=100*Math.Clamp(input,0,1);int i=1;
        while(i<points.Length-1&&x>points[i].X)i++;
        var a=points[i-1];var b=points[i];float w=b.X-a.X,t=(x-a.X)/w,u=1-t;
        float y=(1+2*t)*u*u*a.Y+t*u*u*w*slopes[i-1]+t*t*(3-2*t)*b.Y-t*t*u*w*slopes[i];
        return Math.Clamp(y,Math.Min(a.Y,b.Y),Math.Max(a.Y,b.Y))/100;
    }
}
