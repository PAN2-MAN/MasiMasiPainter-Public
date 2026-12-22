using System;
using System.Security.Cryptography;
using System.Text;
namespace MasiMasiPainter.Core;

public sealed class BrushMaterial
{
    public string Kind {get;}
    public int Width {get;}
    public int Height {get;}
    public bool Graded {get;}
    public byte[] Data {get;}
    public string Id {get;}
    public BrushMaterial(string kind,int width,int height,byte[] data,bool graded=true){
        if(kind is not ("tip" or "paper")||width<1||height<1||
            Math.Max(width,height)>(kind=="tip"?512:1024)||data.Length!=width*height)
            throw new ArgumentException("material dimensions");
        Kind=kind;Width=width;Height=height;Data=(byte[])data.Clone();Graded=graded;
        byte[] header=Encoding.ASCII.GetBytes($"{kind}:{width}:{height}:{graded}:");
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(header);hash.AppendData(Data);
        Id=Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
    public string Encode()=>$"{Id} {Kind} {Width} {Height} {Graded} {Convert.ToBase64String(Data)}";
    public static BrushMaterial Decode(string value){
        var a=value.Split(' ',6);
        if(a.Length!=6||a[5].Length>1400000||!bool.TryParse(a[4],out bool graded)||!int.TryParse(a[2],out int w)||!int.TryParse(a[3],out int h)||
            w<1||h<1||w>1024||h>1024)throw new FormatException("material");
        if(a[1] is not ("tip" or "paper")||Math.Max(w,h)>(a[1]=="tip"?512:1024))throw new FormatException("material kind");
        byte[] data=Convert.FromBase64String(a[5]);
        if(data.Length!=w*h)throw new FormatException("material size");
        var m=new BrushMaterial(a[1],w,h,data,graded);
        if(m.Id!=a[0])throw new FormatException("material hash");
        return m;
    }
    public float TipAt(float u,float v){
        if(Math.Abs(u)>1||Math.Abs(v)>1)return 0;
        float x=Math.Clamp((u+1)*Width*.5f-.5f,0,Width-1),y=Math.Clamp((v+1)*Height*.5f-.5f,0,Height-1);
        int l=(int)x,t=(int)y,r=Math.Min(l+1,Width-1),b=Math.Min(t+1,Height-1);
        float a=Data[t*Width+l]+(Data[t*Width+r]-Data[t*Width+l])*(x-l);
        float c=Data[b*Width+l]+(Data[b*Width+r]-Data[b*Width+l])*(x-l);
        return (a+(c-a)*(y-t))/255;
    }
    public float PaperAt(int x,int y)=>Data[(y%Height)*Width+x%Width]/255f;
}
