using System;
using System.Text;
namespace MasiMasiPainter.Core;

internal static class VectorTrace
{
    // Diagnostic checksum over exact float bits. Avoid another copy of the input stream.
    internal static string Describe(Paper paper,int first)
    {
        var text=new StringBuilder().Append(first);
        for(int index=first;index<paper.Shapes.Count;index++){
            var s=paper.Shapes[index];
            ulong check=14695981039346656037UL;
            void Add(uint bits)=>check=unchecked((check^bits)*1099511628211UL);
            void Number(float n)=>Add(BitConverter.SingleToUInt32Bits(n));
            Add(s.Style.Color);Add(s.Style.Alpha);Add((uint)s.Style.Tip);
            Number(s.Style.Width);Number(s.Style.Angle);
            if(s.Style.Tip==Tip.MediRound){
                Number(s.Style.Pen.MinimumPercent);Add(s.Style.Pen.PressureAlpha?1u:0u);
                Add((uint)s.Style.Pen.Ooze);Add((uint)s.Style.Pen.Lines);Number(s.Style.Pen.Spacing);
            }
            if(s.Style.Tip==Tip.FixedSquare){Number(s.Style.SquareSpacing);Add(s.Style.SquarePressureAlpha?1u:0u);}
            if(s.Style.ResponseMapped)Add(0xa51fa51fu);
            for(int i=0;i<s.Points.Count;i++){
                var p=s.Points[i];Number(p.X);Number(p.Y);Number(p.Radius);Number(p.Pressure);if(p.SampleClock!=0)Add((uint)p.SampleClock);
                if(s.Style.ResponseMapped)Number(p.ResponseAlpha);
                if(p.MarkerRoll!=0)Number(p.MarkerRoll);
            }
            text.Append(FormattableString.Invariant($" {s.Id:N}:{s.Points.Count}:{check:X16}"));
        }
        return text.ToString();
    }
}
