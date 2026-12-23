using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace MasiMasiPainter.Core;

public sealed partial class WorkLog
{
    // Snapshot at a queue boundary, including any buffered input points.
    public async Task<long> SnapshotLength()
    {
        var done=new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        if(!queue.Writer.TryWrite(new(0,0,"snapshot",0,"",Snapshot:done)))throw new IOException("Log busy");
        await Task.WhenAny(done.Task,writer).ConfigureAwait(false);
        if(!done.Task.IsCompletedSuccessfully)throw new IOException("Log unavailable");
        return done.Task.Result;
    }
}

public readonly record struct ExportSummary(string Path,int Rows,int Skipped,int Marks);
public static class LogBundle
{
    public static ExportSummary Create(string root,string name,bool includeWork,long? limit=null,bool includeBases=false)
    {
        if(string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            name.IndexOfAny(new[]{'/','\\',':'})>=0 || name is "." or "..")throw new ArgumentException(nameof(name));
        string data=Path.Combine(root,"データ");
        string folder=Path.Combine(data,"書き出し");
        string log=Path.Combine(data,"ログ",name+".jsonl");
        string work=Path.Combine(root,"作品",name+".mmp");
        using var input=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        long remaining=limit??input.Length;
        if(remaining<0 || remaining>input.Length)throw new InvalidDataException();
        Directory.CreateDirectory(folder);
        string tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        var bases=new System.Collections.Generic.HashSet<string>();
        int rows=0,bad=0,marks=0;
        try{
            using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var zip=new ZipArchive(file,ZipArchiveMode.Create,false,Encoding.UTF8)){
                using(var target=zip.CreateEntry(name+".jsonl",CompressionLevel.Fastest).Open()){
                    using var line=new MemoryStream();
                    bool oversized=false;
                    void WriteRow(){
                        try{
                            if(oversized){bad++;return;}
                            var bytes=line.GetBuffer().AsMemory(0,(int)line.Length);
                            using var doc=JsonDocument.Parse(bytes);
                            var row=doc.RootElement;
                            if(row.ValueKind!=JsonValueKind.Object){bad++;return;}
                            if(row.TryGetProperty("event",out var kind) && kind.ValueKind==JsonValueKind.String && kind.ValueEquals("highlight"))marks++;
                            if(includeBases && kind.ValueKind==JsonValueKind.String && kind.ValueEquals("replay_base") &&
                                row.TryGetProperty("detail",out var d) && d.ValueKind==JsonValueKind.String && d.GetString() is string text &&
                                text.StartsWith("mmp_v1 ",StringComparison.Ordinal))bases.Add(text.Split(' ')[1]);
                            if(includeBases && kind.ValueEquals("image_import_v1") &&
                                row.TryGetProperty("detail",out var imageDetail)){
                                foreach(string part in (imageDetail.GetString()??"").Split(' '))
                                    if(part.StartsWith("hash=")&&ReplayBase.Valid(part[5..]))bases.Add(part[5..]);
                            }
                            target.Write(bytes.Span);target.WriteByte(10);rows++;
                        }catch(JsonException){bad++;}
                        finally{line.SetLength(0);oversized=false;}
                    }
                    var buffer=new byte[65536];
                    while(remaining>0){
                        int count=input.Read(buffer,0,(int)Math.Min(buffer.Length,remaining));
                        if(count==0)throw new EndOfStreamException();
                        remaining-=count;
                        for(int start=0;start<count;){
                            int end=Array.IndexOf(buffer,(byte)10,start,count-start);
                            int size=(end<0?count:end)-start;
                            if(line.Length+size>1024*1024)oversized=true;
                            if(!oversized)line.Write(buffer,start,size);
                            if(end<0)break;
                            WriteRow();start=end+1;
                        }
                    }
                    if(line.Length>0 || oversized)WriteRow();
                }
                if(rows==0)throw new InvalidDataException("No readable rows");
                if(includeWork){
                    using var source=File.OpenRead(work);
                    using var dest=zip.CreateEntry(name+".mmp",CompressionLevel.NoCompression).Open();
                    source.CopyTo(dest);
                }
                foreach(string hash in bases)ReplayBase.Include(zip,root,name,hash);
                using var info=new StreamWriter(zip.CreateEntry("summary.txt").Open());
                info.WriteLine($"MMP V22\nrows={rows}\nskipped={bad}\nhighlights={marks}\nsaved_work={includeWork}\nbases={bases.Count}");
            }
            string stem=name+(includeWork?"-作品付き":"-ログ")+(includeBases?"-開始作品付き":"");
            for(int n=1;;n++){
                string path=Path.Combine(folder,stem+(n==1?"":"-"+n.ToString("D2"))+".zip");
                try{File.Move(tmp,path);return new(path,rows,bad,marks);}
                catch(IOException) when(File.Exists(path)){}
            }
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

