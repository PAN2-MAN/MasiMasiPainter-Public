using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace MasiMasiPainter.Core;
public sealed partial class WorkLog
{
    private volatile string? previous;
    public string? PreviousInterrupted=>previous;
    private volatile string? markerIssue;
    public string? MarkerIssue=>markerIssue;

    // Only a writer that holds the exclusive handle may replace its own status.
    private FileStream? StartMarker(string marker,string path)
    {
        FileStream? file=null;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            file=new FileStream(marker,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            if(file.Length>0){
                using var reader=new StreamReader(file,Encoding.UTF8,false,256,true);
                var old=file.Length<=1024?reader.ReadLine():null;
                previous=old!=null && old.Length>=33 && Guid.TryParseExact(old[..32],"N",out _) && old[32]=='|' &&
                    old.IndexOfAny(new[]{'/','\\',':'})<0 ? old:"unknown";
            }
            file.Position=0;
            file.Write(Encoding.UTF8.GetBytes(session+"|"+Path.GetFileNameWithoutExtension(path)));
            file.SetLength(file.Position);
            file.Flush(true);
            return file;
        }catch(Exception ex){
            markerIssue=ex.GetType().Name;
            file?.Dispose();return null;
        }
    }

    private volatile bool fatal;
    public void Fatal(Exception ex)
    {
        fatal=true;
        Error("unhandled",ex);
        queue.Writer.TryComplete();
        if(Task.CurrentId!=writer.Id)writer.Wait(200);
    }
    public void Error(string area,Exception ex)
    {
        // Do not persist exception messages, user-entered strings or absolute paths.
        try{
            var cause=ex.GetBaseException();
            var trace=new StackTrace(cause,false);
            var text=new StringBuilder(area).Append(' ').Append(cause.GetType().Name).Append(" hr=").Append(cause.HResult);
            for(int i=0;i<Math.Min(6,trace.FrameCount);i++){
                var frame=trace.GetFrame(i);
                var method=frame?.GetMethod();
                if(method!=null)text.Append(" | ").Append(method.DeclaringType?.Name).Append('.').Append(method.Name).Append('@').Append(frame!.GetILOffset());
            }
            Write("error",0,text.ToString());
        }catch{Write("error",0,area+" "+ex.GetType().Name);}
    }
}

