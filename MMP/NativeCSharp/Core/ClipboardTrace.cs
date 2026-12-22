using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Security.Cryptography;
namespace MasiMasiPainter.Core;

internal static class ClipboardTrace
{
    internal static Func<Guid> Allocator(Guid seed)
    {
        int index=0;
        return ()=>{
            Span<byte> input=stackalloc byte[20];
            seed.TryWriteBytes(input);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(input[16..],index++);
            Span<byte> hash=stackalloc byte[32];
            SHA256.HashData(input,hash);
            return new Guid(hash[..16]);
        };
    }
    private static readonly JsonSerializerOptions Options=new(){IncludeFields=true};
    internal static string EncodeNodes(IEnumerable<BezierNode> nodes)=>
        Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(nodes.ToArray(),Options));
    internal static BezierNode[] DecodeNodes(string data)=>
        JsonSerializer.Deserialize<BezierNode[]>(Convert.FromBase64String(data),Options)??throw new FormatException();
    internal static string EncodePoints(IEnumerable<InkPoint> points)=>
        Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(points.ToArray(),Options));
    internal static InkPoint[] DecodePoints(string data)=>
        JsonSerializer.Deserialize<InkPoint[]>(Convert.FromBase64String(data),Options)??throw new FormatException();
    private sealed record Shape(InkStyle Style,InkPoint[] Points,int[] Rings,BezierNode[]? Nodes,bool Closed);
    internal static string Encode(IEnumerable<VectorShape> shapes)=>
        Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(shapes.Select(s=>
            new Shape(s.Style,s.Points.ToArray(),s.Rings.ToArray(),s.Nodes?.ToArray(),s.BezierClosed)).ToArray(),Options));
    internal static List<VectorShape> Decode(string data)
    {
        var rows=JsonSerializer.Deserialize<Shape[]>(Convert.FromBase64String(data),Options)??throw new FormatException();
        var result=new List<VectorShape>();
        foreach(var row in rows)result.Add(new(row.Style,row.Points,row.Rings){Nodes=row.Nodes,BezierClosed=row.Closed});
        return result;
    }
}
