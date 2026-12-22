using System;
using System.Globalization;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    internal static string GradientCode(InkStyle style,InkPoint a,InkPoint b,uint? second,bool radial,bool reverse,uint? middle,float position)
        =>FormattableString.Invariant($"{style.Color} {style.Alpha} {a.X:R} {a.Y:R} {b.X:R} {b.Y:R} {second?.ToString()??"-"} {radial} {reverse} {middle?.ToString()??"-"} {position:R}");
    internal int ReplayGradient(string code){
        var v=code.Split(' ');var c=CultureInfo.InvariantCulture;
        if(v.Length!=11)throw new System.IO.InvalidDataException("gradient_fields");
        float F(int i){float x=float.Parse(v[i],c);if(!float.IsFinite(x)||Math.Abs(x)>100000)throw new System.IO.InvalidDataException("gradient_coordinate");return x;}
        uint? Color(int i)=>v[i]=="-"?null:uint.Parse(v[i],c);
        var style=new InkStyle(uint.Parse(v[0],c),byte.Parse(v[1],c),Tip.Round,1,0);
        float pos=F(10);if(pos<.01f||pos>.99f)throw new System.IO.InvalidDataException("gradient_position");
        return RegionPaint(style,from:new(F(2),F(3),1,1),to:new(F(4),F(5),1,1),second:Color(6),
            radial:bool.Parse(v[7]),reverse:bool.Parse(v[8]),middle:Color(9),middleAt:pos);
    }
}
