using System;
using System.Collections.Generic;
using System.Threading;
namespace MasiMasiPainter.Core;

internal readonly record struct VectorFillInput(int X,int Y,int Gap,uint Color,byte Alpha,bool Protect,bool Erase,bool Split)
{
    internal int Apply(Paper paper,Func<Guid> next,CancellationToken token=default)=>
        paper.VectorBucket(X,Y,Color,Alpha,Protect,Gap,Erase,Split,token,next);
}

// Each job owns its IDs. A canceled preview cannot supply IDs to another tap.
internal sealed class VectorFillTrace(VectorFillInput input)
{
    private readonly List<Guid> ids=new();
    private Guid Allocate(){var id=Guid.NewGuid();ids.Add(id);return id;}
    internal int Apply(Paper paper,CancellationToken token=default)=>input.Apply(paper,Allocate,token);
    internal string Ids=>string.Join(",",ids);
    internal static string Geometry(Paper target,bool lines=false)
    {
        ulong hash=14695981039346656037UL;
        void Add(uint n)=>hash=unchecked((hash^n)*1099511628211UL);
        Span<byte> id=stackalloc byte[16];
        for(int i=0;i<target.Shapes.Count;i++){
            var s=target.Shapes[i];
            if(!s.IsFill && !lines)continue;
            if(lines){
                Add((uint)s.Style.Tip);Add(BitConverter.SingleToUInt32Bits(s.Style.Width));Add(BitConverter.SingleToUInt32Bits(s.Style.Angle));
                Add((uint)s.Points.Count);
                foreach(var p in s.Points){Add(BitConverter.SingleToUInt32Bits(p.Radius));Add(BitConverter.SingleToUInt32Bits(p.Pressure));}
            }
            Add((uint)i);s.Id.TryWriteBytes(id);
            foreach(byte b in id)Add(b);
            Add(s.Style.Color);Add(s.Style.Alpha);Add((uint)s.Rings.Count);
            for(int j=0;j<s.Rings.Count;j++)Add((uint)s.Rings[j]);
            for(int j=0;j<s.Points.Count;j++){
                var p=s.Points[j];Add(BitConverter.SingleToUInt32Bits(p.X));Add(BitConverter.SingleToUInt32Bits(p.Y));
            }
        }
        return FormattableString.Invariant($"{target.Shapes.Count}:{hash:X16}");
    }
}
