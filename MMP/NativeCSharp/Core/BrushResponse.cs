using System;
using System.Linq;
using System.Text.Json.Serialization;
namespace MasiMasiPainter.Core;

public static class BrushInputSpeed
{
    // Curve coordinates use screen pixels per second, independent of zoom.
    public static float FromMotion(float canvasDistance,float canvasScale,ulong elapsedMicroseconds)=>
        elapsedMicroseconds==0?0:(float)(canvasDistance*canvasScale*1000000.0/elapsedMicroseconds);
}

public sealed class ResponseChannel
{
    public bool Enabled {get;set;}
    public float Limit {get;set;}=1000;
    public float Minimum {get;set;}
    private CurvePoint[] points=new[]{new CurvePoint(0,0),new CurvePoint(100,100)};
    public CurvePoint[] Points {get=>(CurvePoint[])points.Clone();set=>Set(value);}
    private ResponseCurve? compiled;
    public float Evaluate(float value)=>(compiled??=new ResponseCurve(Points)).Evaluate(value);
    public void Set(CurvePoint[] values){
        var next=new ResponseCurve(values);
        points=next.Points;
        compiled=next;
    }
}

public sealed class BrushResponse
{
    public bool WidthPressureCustom {get;set;}
    public ResponseChannel WidthPressure {get;set;}=new(){Points=new[]{new CurvePoint(0,10),new CurvePoint(40,100),new CurvePoint(100,100)}};
    public ResponseChannel WidthSpeed {get;set;}=new(){Points=new[]{new CurvePoint(0,100),new CurvePoint(100,100)}};
    public ResponseChannel AlphaPressure {get;set;}=new(){Minimum=1};
    public ResponseChannel AlphaSpeed {get;set;}=new();
    [JsonIgnore] public bool Active=>WidthPressure.Enabled||WidthSpeed.Enabled||AlphaPressure.Enabled||AlphaSpeed.Enabled;
    [JsonIgnore]
    public bool HasAlphaEffect=>
        (AlphaPressure.Enabled&&AlphaPressure.Points.Any(p=>p.Y!=100))||
        (AlphaSpeed.Enabled&&AlphaSpeed.Points.Any(p=>p.Y!=100));
    public float WidthFactor(float pressure,float speed)=>
        (WidthPressure.Enabled?WidthPressure.Evaluate(pressure):1)*
        (WidthSpeed.Enabled?WidthSpeed.Evaluate(speed/Math.Max(1,WidthSpeed.Limit)):1);
    public float AlphaFactor(float pressure,float speed)=>
        (AlphaPressure.Enabled?pressure<=0?0:WithMinimum(AlphaPressure,pressure):1)*
        (AlphaSpeed.Enabled?WithMinimum(AlphaSpeed,speed/Math.Max(1,AlphaSpeed.Limit)):1);
    private static float WithMinimum(ResponseChannel channel,float input)=>
        channel.Minimum/100+(1-channel.Minimum/100)*channel.Evaluate(input);
}
