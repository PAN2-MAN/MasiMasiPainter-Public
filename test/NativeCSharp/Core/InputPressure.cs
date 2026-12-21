using System;
namespace MasiMasiPainter.Core;
public static class InputPressure
{
    // Godot may report zero when pressure is unavailable.
    public static float Normalize(float value)=>float.IsFinite(value)&&value>0?Math.Clamp(value,0,1):1;
    public static bool PenEvidence(float pressure,float tiltSquared,bool inverted)=>
        inverted || float.IsFinite(tiltSquared)&&tiltSquared>.0001f ||
        float.IsFinite(pressure)&&pressure>0&&pressure<1;
}
