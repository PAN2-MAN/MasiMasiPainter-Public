using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace MasiMasiPainter.Core;

// Store the compressed bytes that were actually opened. Never use the latest save as a substitute.
public static class ReplayBase
{
    public readonly record struct CopyInfo(string Hash,long Bytes,bool Reused,double Ms);
    public static bool Valid(string hash)=>hash.Length==64 && hash.AsSpan().IndexOfAnyExcept("0123456789ABCDEF")<0;
    private static string Digest(Stream source)=>Convert.ToHexString(SHA256.HashData(source));
    public static string Folder(string root,string name)
    {
        if(string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            name.IndexOfAny(new[]{'/','\\',':'})>=0)throw new ArgumentException(nameof(name));
        return Path.Combine(root,"データ","再生開始",name);
    }
    public static CopyInfo Capture(Stream source,string root,string name)
    {
        long start=Stopwatch.GetTimestamp();
        source.Position=0;
        string hash=Digest(source);
        string folder=Folder(root,name);
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,hash+".mmp");
        bool reused=File.Exists(path);
        if(reused){
            using var previous=File.OpenRead(path);
            if(previous.Length!=source.Length || Digest(previous)!=hash)throw new InvalidDataException("snapshot_corrupt");
        }else{
            string tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            source.Position=0;
            try{
                using(var dest=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    source.CopyTo(dest); // Dispose flushes managed buffers before the atomic rename.
                }
                File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        return new(hash,source.Length,reused,Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }
    public static string Entry(string hash)=>"bases/"+hash+".mmp";
    public static void Include(ZipArchive zip,string root,string name,string hash)
    {
        if(!Valid(hash))throw new InvalidDataException("snapshot_id");
        using var source=File.OpenRead(Path.Combine(Folder(root,name),hash+".mmp"));
        if(Digest(source)!=hash)throw new InvalidDataException("snapshot_corrupt");
        source.Position=0;
        using var output=zip.CreateEntry(Entry(hash),CompressionLevel.NoCompression).Open();
        source.CopyTo(output);
    }
    internal static (System.Collections.Generic.List<Paper> layers,int selected) Load(ZipArchive zip,string hash)
    {
        if(!Valid(hash))throw new InvalidDataException("snapshot_id");
        var entry=zip.GetEntry(Entry(hash))??throw new InvalidDataException("snapshot_required");
        using(var input=entry.Open())if(Digest(input)!=hash)throw new InvalidDataException("snapshot_corrupt");
        using var data=entry.Open();
        return Paper.LoadWork(data);
    }
}
