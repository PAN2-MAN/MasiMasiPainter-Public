using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public static void SaveWork(Stream stream,IReadOnlyList<Paper> layers,int selected,string background="")
    {
        using var zip=new GZipStream(stream,CompressionLevel.Fastest,true);
        using var w=new BinaryWriter(zip);
        bool withBodies=false;foreach(var layer in layers)withBodies|=layer.bodies.Count!=0;
        bool flags=false;foreach(var layer in layers)flags|=layer.Clipping||layer.AlphaLock;
        bool text=false;foreach(var l in layers)text|=l.Caption!=null;
        bool frames=false;foreach(var l in layers)frames|=l.Frame!=null;
        bool timed=false,clockV2=false,mapped=false,vectorMapped=false,spacingV19=false,rollV20=false;
        foreach(var layer in layers)foreach(var shape in layer.Shapes){
            vectorMapped|=shape.Style.ResponseMapped;
            if(shape.Style.Tip is Tip.Marker or Tip.MarkerPressure)
                rollV20|=System.Linq.Enumerable.Any(shape.Points,p=>p.MarkerRoll!=0);
            if(shape.Style.Tip==Tip.MediRound&&shape.Style.Pen.Mapped)mapped=true;
            if(shape.Style.Tip==Tip.MediRound&&shape.Style.Pen.TimeSpacing!=100)spacingV19=true;
            if(shape.Style.Tip==Tip.MediRound&&shape.Style.Pen.ClockV2)clockV2=true;
            else if(shape.Style.Tip==Tip.MediRound&&System.Linq.Enumerable.Any(shape.Points,p=>p.SampleClock!=0))timed=true;
        }
        spacingV19|=rollV20;
        timed|=clockV2||mapped||vectorMapped||spacingV19;
        bool coloredFrames=false;foreach(var l in layers)coloredFrames|=l.Frame is {OutsideColor: not uint.MaxValue};
        bool stack=timed||coloredFrames;foreach(var l in layers)stack|=l.StackFilter!=null;
        bool effects=false;foreach(var layer in layers)effects|=layer.HasEffect;
        effects|=stack;frames|=effects;text|=frames;flags|=text;withBodies|=flags;
        if(background.Length>0||System.Linq.Enumerable.Any(layers,l=>l.BlendMode==LayerBlend.SoftLight)){w.Write("MMP");w.Write(22);var bytes=System.Text.Encoding.UTF8.GetBytes(background);w.Write(bytes.Length);w.Write(bytes);}
        w.Write("MMP");w.Write(coloredFrames?21:rollV20?20:spacingV19?19:vectorMapped?18:mapped?17:clockV2?16:timed?15:stack?14:effects?13:frames?11:text?10:flags?9:withBodies?8:7);w.Write(layers[0].Width);w.Write(layers[0].Height);w.Write(layers.Count);w.Write(selected);
        foreach(var l in layers)
        {
            w.Write(l.IsVector);w.Write(l.Name);w.Write(l.Visible);w.Write(l.Locked);w.Write(l.LayerOpacity);
            w.Write(l.IsFolder);w.Write(l.GroupId.ToByteArray());w.Write(l.FolderId.HasValue);
            if(l.FolderId.HasValue)w.Write(l.FolderId.Value.ToByteArray());
            w.Write((int)l.BlendMode);
            if(flags){w.Write(l.Clipping);w.Write(l.AlphaLock);}
            if(text){w.Write(l.Caption!=null);l.Caption?.Save(w);}
            if(frames){
                w.Write(l.Frame!=null);
                if(l.Frame is {} f){
                    w.Write(f.Columns);w.Write(f.Rows);w.Write(f.Margin);w.Write(f.GapX);w.Write(f.GapY);
                    w.Write(f.Stroke);w.Write(f.White);w.Write(f.Color);w.Write(f.Strip);
                    if(coloredFrames)w.Write(f.OutsideColor);
                }
            }
            if(stack)w.Write(l.StackFilter?.Encode()??"");
            if(l.IsVector)
            {
                w.Write(l.Shapes.Count);
                foreach(var s in l.Shapes)
                {
                    var t=s.Style;
                    w.Write(s.Id.ToByteArray());w.Write(t.Color);w.Write(t.Alpha);w.Write((int)t.Tip);w.Write(t.Width);w.Write(t.Angle);
                    if(t.Tip==Tip.MediRound){
                        w.Write(t.Pen.MinimumPercent);w.Write(t.Pen.PressureAlpha);w.Write(t.Pen.Ooze);
                        w.Write(t.Pen.Lines);w.Write(t.Pen.Spacing);if(clockV2||mapped||vectorMapped||spacingV19)w.Write(t.Pen.ClockV2);if(mapped||vectorMapped||spacingV19)w.Write(t.Pen.Mapped);if(spacingV19)w.Write(t.Pen.TimeSpacing);
                    }
                    if(t.Tip==Tip.FixedSquare){w.Write(t.SquareSpacing);w.Write(t.SquarePressureAlpha);}
                    if(vectorMapped||spacingV19)w.Write(t.ResponseMapped);
                    w.Write(s.Rings.Count);foreach(int n in s.Rings)w.Write(n);
                    w.Write(s.Nodes?.Count??0);
                    w.Write(s.BezierClosed);
                    if(s.Nodes!=null)foreach(var n in s.Nodes){
                        w.Write(n.Position.X);w.Write(n.Position.Y);w.Write(n.In.X);w.Write(n.In.Y);
                        w.Write(n.Out.X);w.Write(n.Out.Y);w.Write(n.Smooth);
                    }
                    w.Write(s.Points.Count);
                    foreach(var p in s.Points){w.Write(p.X);w.Write(p.Y);w.Write(p.Radius);w.Write(p.Pressure);if(timed&&t.Tip==Tip.MediRound)w.Write(p.SampleClock);if(t.ResponseMapped)w.Write(p.ResponseAlpha);if(rollV20&&t.Tip is (Tip.Marker or Tip.MarkerPressure))w.Write(p.MarkerRoll);}
                }
                continue;
            }
            var source=l.Original??l;
            w.Write(source.Pixels.Count);
            foreach(var (k,data) in source.Pixels){w.Write(k.x);w.Write(k.y);w.Write(MemoryMarshal.AsBytes(data.AsSpan()));}
            if(withBodies){
                w.Write(source.bodies.Count);
                foreach(var (key,mask) in source.bodies){
                    w.Write(key.Item1);w.Write(key.Item2);w.Write(CollectionsMarshal.AsBytes(mask));
                }
            }
            w.Write(source.Paths.Count);
            foreach(var path in source.Paths)
            {
                w.Write(path.Count);
                for(int i=0;i<path.Count;i++){w.Write(path[i].X);w.Write(path[i].Y);w.Write(path.Radius(i));}
            }
            if(effects)l.SaveEffect(w);
        }
        w.Write(0x454e44);
    }

    public static (List<Paper> layers,int selected) LoadWork(Stream stream)=>LoadWork(stream,out _);
    internal static (List<Paper> layers,int selected) LoadWork(Stream stream,out int version)=>LoadWork(stream,out version,out _);
    internal static (List<Paper> layers,int selected) LoadWork(Stream stream,out int version,out string background)
    {
        using var zip=new GZipStream(stream,CompressionMode.Decompress,true);
        using var r=new BinaryReader(zip);
        int Count(int max=1000000){int n=r.ReadInt32();return (uint)n<=max?n:throw new InvalidDataException();}
        float Number(float limit=100000){float n=r.ReadSingle();return Math.Abs(n)<=limit?n:throw new InvalidDataException();}
        string magic=r.ReadString();version=r.ReadInt32();
        background="";
        bool wrapped=magic=="MMP"&&version==22;
        if(wrapped){
            int n=Count(17*1024*1024);
            byte[] bytes=r.ReadBytes(n);
            if(bytes.Length!=n)throw new InvalidDataException();
            background=System.Text.Encoding.UTF8.GetString(bytes);
            magic=r.ReadString();version=r.ReadInt32();
        }
        if(magic!="MMP" || version<1 || version>21)throw new InvalidDataException("未対応の作品形式");
        int width=r.ReadInt32(),height=version>=7?r.ReadInt32():width;
        if(width<1 || height<1 || width>Limit || height>Limit || version<7 && width!=Size)throw new InvalidDataException("未対応のキャンバスサイズ");
        int count=Count(1024),selected=Count(count-1);
        var result=new List<Paper>();
        for(int i=0;i<count;i++)
        {
            var l=new Paper(r.ReadBoolean(),width,height){Name=r.ReadString(),Visible=r.ReadBoolean(),Locked=r.ReadBoolean(),LayerOpacity=Number(1)};
            if(version>=4){
                l.IsFolder=r.ReadBoolean();l.GroupId=new Guid(r.ReadBytes(16));
                if(r.ReadBoolean())l.FolderId=new Guid(r.ReadBytes(16));
                l.BlendMode=(LayerBlend)Count(wrapped?3:2);
                if(version>=9){l.Clipping=r.ReadBoolean();l.AlphaLock=r.ReadBoolean();if(l.IsFolder&&(l.Clipping||l.AlphaLock)||l.IsVector&&(l.AlphaLock||l.Clipping))throw new InvalidDataException("レイヤー属性が不正です");}
            }
            if(version>=10&&r.ReadBoolean()){
                if(l.IsFolder||l.IsVector)throw new InvalidDataException("文字レイヤーが不正です");
                l.Caption=TextSpec.Read(r);
            }
            if(version>=11&&r.ReadBoolean()){
                var f=new ComicGrid(Count(12),Count(12),Count(4500),Count(1000),Count(1000),Count(100),r.ReadBoolean(),r.ReadUInt32(),r.ReadBoolean());
                if(version>=21)f=f with{OutsideColor=r.ReadUInt32()|0xff000000};
                if(l.IsFolder||l.IsVector||l.Caption!=null||f.Columns<1||f.Rows<1||f.Strip&&(f.Columns!=1||f.Rows is <3 or >6))throw new InvalidDataException("コマ設定が不正です");
                l.Frame=f;
            }
            if(version>=14){
                string code=r.ReadString();
                if(code.Length>0){if(l.IsVector||l.IsFolder||l.Caption!=null||l.Frame!=null)throw new InvalidDataException("adjustment_layer");l.StackFilter=RasterFilter.Decode(code.Split(' '));}
            }
            result.Add(l);
            
            if(l.IsVector)
            {
                int objects=Count();
                for(int j=0;j<objects;j++)
                {
                    var id=new Guid(r.ReadBytes(16));
                    var t=new InkStyle(r.ReadUInt32(),r.ReadByte(),(Tip)Count(version>=6?(int)Tip.FixedSquare:version>=5?(int)Tip.MediRound:(int)Tip.MarkerPressure),Number(),Number());
                    if(t.Tip==Tip.MediRound){
                        var pen=new RoundPenSettings(Number(100),r.ReadBoolean(),Count(5),Count(5),Number(500),version>=16 && r.ReadBoolean(),version>=17 && r.ReadBoolean(),version>=19?Number(100):100);
                        if(pen.TimeSpacing<0)throw new InvalidDataException();
                        if(pen.MinimumPercent<0 || pen.Spacing<0)throw new InvalidDataException();
                        t=t with {Pen=pen};
                    }
                    if(t.Tip==Tip.FixedSquare){
                        float spacing=Number(300);if(spacing<5)throw new InvalidDataException();
                        t=t with {SquareSpacing=spacing,SquarePressureAlpha=r.ReadBoolean()};
                    }
                    if(version>=18)t=t with {ResponseMapped=r.ReadBoolean()};
                    var rings=new int[Count()];for(int k=0;k<rings.Length;k++)rings[k]=Count();
                    var nodes=new BezierNode[version>=2?Count():0];
                    bool closed=version>=3 && r.ReadBoolean();
                    for(int k=0;k<nodes.Length;k++)nodes[k]=new(new(Number(),Number()),new(Number(),Number()),new(Number(),Number()),r.ReadBoolean());
                    var pts=new InkPoint[Count()];
                    for(int k=0;k<pts.Length;k++)
                    {
                        pts[k]=new(Number(),Number(),Number(),Number()){SampleClock=version>=15&&t.Tip==Tip.MediRound?Count(250001):0,ResponseAlpha=t.ResponseMapped?Number(1):1,MarkerRoll=version>=20&&t.Tip is (Tip.Marker or Tip.MarkerPressure)?Number(360):0};
                        if(pts[k].MarkerRoll is <0 or >=360||pts[k].ResponseAlpha<0)throw new InvalidDataException();
                        if(pts[k].Radius<0 || (! (rings.Length>0) && pts[k].Radius==0))throw new InvalidDataException();
                    }
                    l.shapes.Add(new VectorShape(t,pts,rings,id){Nodes=nodes.Length>0?Array.AsReadOnly(nodes):null,BezierClosed=closed});
                }
                l.Rebuild();continue;
            }
            int last=(Limit-1)/Tile,tiles=Count((last+1)*(last+1));
            for(int j=0;j<tiles;j++)
            {
                var key=(Count(last),Count(last));var data=new uint[Tile*Tile];
                zip.ReadExactly(MemoryMarshal.AsBytes(data.AsSpan()));l.Pixels.Add(key,data);l.Dirty.Add(key);
            }
            if(version>=8){
                int entries=Count(tiles);
                for(int j=0;j<entries;j++){
                    var key=(Count(last),Count(last));
                    var mask=new System.Collections.BitArray(Tile*Tile);
                    zip.ReadExactly(CollectionsMarshal.AsBytes(mask));
                    if(!l.Pixels.ContainsKey(key)||!l.bodies.TryAdd(key,mask))throw new InvalidDataException();
                }
            }
            int paths=Count();
            for(int j=0;j<paths;j++)
            {
                var path=new InkPath();int n=Count();
                for(int k=0;k<n;k++){path.Add(new(Number(),Number()));path.Radii.Add(Number());}
                l.Paths.Add(path);
            }
            if(version>=12)result[i]=l.ReadEffect(r,version);
        }
        if(r.ReadInt32()!=0x454e44 || zip.ReadByte()!=-1)throw new InvalidDataException();
        if(wrapped)version=22;
        return (result,selected);
    }

    public static byte[] FlattenWhite(IEnumerable<Paper> layers)
    {
        var items=layers as List<Paper>??new(layers);
        var shown=RenderStack(items);
        var flat=shown.Count==0&&items.Count>0?new Paper(false,items[0].Width,items[0].Height):Flatten(shown);
        int width=flat.Width,height=flat.Height;
        var data=new byte[width*height*4];Array.Fill(data,(byte)255);
        foreach(var (key,pixels) in flat.Pixels)
        for(int y=0;y<Tile && key.y*Tile+y<height;y++)
        for(int x=0;x<Tile && key.x*Tile+x<width;x++){
            uint c=Composite(0xffffffff,pixels[y*Tile+x],1,LayerBlend.Normal);
            int index=((key.y*Tile+y)*width+key.x*Tile+x)*4;
            for(int k=0;k<4;k++)data[index+k]=(byte)(c>>(8*k));
        }
        return data;
    }
}

