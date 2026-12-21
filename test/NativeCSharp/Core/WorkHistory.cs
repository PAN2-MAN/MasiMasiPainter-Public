using System;
using System.Collections.Generic;

namespace MasiMasiPainter.Core;

public sealed class WorkHistory
{
    public readonly record struct ChangeInfo(string Kind,int Tiles=0,int Paths=0,int Before=0,int After=0);
    private sealed record Entry(Paper? Target,long Bytes,Action<bool> Replay,ChangeInfo Info);
    public event Action<Paper?,ChangeInfo,string>? Changed;
    public long Revision {get;private set;}
    public WorkHistory(){}
    internal WorkHistory(long initialRevision){Revision=initialRevision;}
    public string TravelResult {get;private set;}="empty";
    private readonly LinkedList<Entry> past=new(),future=new();
    public int UndoCount=>past.Count;
    public int RedoCount=>future.Count;
    public long Bytes {get;private set;}
    public const long Budget=Paper.Size*Paper.Size*8L;
    public void Clear(){past.Clear();future.Clear();Bytes=0;}
    public void Record(Paper? target,long estimate,Action<bool> replay,ChangeInfo? info=null)
    {
        foreach(var item in future)Bytes-=item.Bytes;
        future.Clear();
        var entry=new Entry(target,estimate+192,replay,info??new ChangeInfo("layers"));
        past.AddLast(entry);Bytes+=entry.Bytes;
        while(past.Count>1 && (past.Count>200 || Bytes>Budget))
        {
            Bytes-=past.First!.Value.Bytes;past.RemoveFirst();
        }
        Revision++;
        Changed?.Invoke(target,entry.Info,"edit");
    }
    public Paper? Travel(bool forward)
    {
        var source=forward?future:past;
        if(source.Last==null){TravelResult="empty";return null;}
        var entry=source.Last.Value;
        if(entry.Target is {Locked:true}){TravelResult="locked";return null;}
        if(entry.Target is {Visible:false}){TravelResult="hidden";return null;}
        entry.Replay(forward);
        source.RemoveLast();(forward?past:future).AddLast(entry);
        TravelResult=entry.Target==null?"work":"layer";
        Revision++;
        Changed?.Invoke(entry.Target,entry.Info,forward?"redo":"undo");
        return entry.Target;
    }
}

public sealed partial class Paper
{
    public WorkHistory Journal {get;set;}=new();
    private static readonly uint[] EmptyTile=new uint[Tile*Tile];
    // XOR is its own inverse. Store nonzero runs or raw differences for noisy tiles.
    private readonly record struct Delta((int,int) Key,uint[] Data,bool WasEmpty);
    private static uint[] Pack(uint[] old,uint[] now)
    {
        if(!old.AsSpan().ContainsAnyExcept(old[0]) && !now.AsSpan().ContainsAnyExcept(now[0]))
            return old[0]==now[0]?Array.Empty<uint>():new[]{old[0]^now[0]};
        int runs=0;
        uint prev=0;
        for(int i=0;i<now.Length;i++)
        {
            uint d=old[i]^now[i];
            if(d!=0 && d!=prev)runs++;
            prev=d;
        }
        if(runs==0)return Array.Empty<uint>();
        if(runs*2>=now.Length)
        {
            var raw=new uint[now.Length];
            for(int i=0;i<raw.Length;i++)raw[i]=old[i]^now[i];
            return raw;
        }
        var packed=new uint[runs*2];int pos=0;
        for(int i=0;i<now.Length;)
        {
            int start=i;uint d=old[i]^now[i];i++;
            if(d==0)continue;
            while(i<now.Length && (old[i]^now[i])==d)i++;
            packed[pos++]=(uint)((start<<16)|(i-start));packed[pos++]=d;
        }
        return packed;
    }
    private void RecordRaster(Change change)
    {
        var tiles=new List<Delta>(change.Count);
        var paths=Paths.GetRange(change.PathCount,Paths.Count-change.PathCount);
        long bytes=64+change.Count*16L;
        foreach(var path in paths)bytes+=96+12L*path.Count;
        foreach(var (key,old) in change)
        {
            var data=Pack(old,Pixels[key]);
            if(data.Length==0)continue;
            tiles.Add(new(key,data,ReferenceEquals(old,EmptyTile)));bytes+=32+data.Length*4L;
        }
        var outlines=change.KeepBodies?null:UpdateBodies(change);
        if(outlines!=null)bytes+=outlines.Count*(Tile*Tile/4+128L);
        var frame=change.Frame;
        if(tiles.Count==0 && paths.Count==0&&outlines==null&&frame==null)return;
        var masks=change.Selection;
        if(masks is {} pair)bytes+=MaskBytes(pair.old,pair.next);
        Journal.Record(this,bytes,forward=>{
            if(outlines!=null)foreach(var edit in outlines)RestoreBody(edit.Key,forward?edit.Next:edit.Old);
            if(frame is {} f)Frame=forward?f.next:f.old;
            if(masks is {} m)Region=forward?m.next:m.old;
            if(forward)Paths.AddRange(paths);
            else Paths.RemoveRange(Paths.Count-paths.Count,paths.Count);
            Dictionary<uint,uint[]>? uniform=null;
            foreach(var (key,data,wasEmpty) in tiles)
            {
                if(!forward && wasEmpty){
                    Pixels.Remove(key);Dirty.Add(key);continue;
                }
                var current=Pixels.GetValueOrDefault(key,EmptyTile);
                if(data.Length==1){
                    uint color=current[0]^data[0];
                    uniform??=new();
                    if(!uniform.TryGetValue(color,out var solid)){
                        uniform[color]=solid=new uint[Tile*Tile];Array.Fill(solid,color);
                    }
                    Pixels[key]=solid;Dirty.Add(key);continue;
                }
                var dest=wasEmpty?new uint[Tile*Tile]:(uint[])current.Clone();
                if(data.Length==dest.Length)
                    for(int i=0;i<dest.Length;i++)dest[i]^=data[i];
                else for(int j=0;j<data.Length;j+=2)
                {
                    int start=(int)(data[j]>>16),end=start+(int)(data[j]&65535);
                    for(int i=start;i<end;i++)dest[i]^=data[j+1];
                }
                Pixels[key]=dest;Dirty.Add(key);
            }
        },new WorkHistory.ChangeInfo("raster",tiles.Count,paths.Count));
    }
    private static long Cost(VectorShape? s)=>s==null?0:160+16L*s.Points.Count+4L*s.Rings.Count;
    private void RecordVector(Edit edit)
    {
        if(edit.Before==null)
        {
            Journal.Record(this,Cost(edit.Old)+Cost(edit.Next),forward=>ApplyEdit(edit,forward),new WorkHistory.ChangeInfo("vector",Before:edit.Old==null?0:1,After:edit.Next==null?0:1));
            return;
        }
        RecordRange(edit.Before,edit.After!);
    }
    private void RecordRange(VectorShape[] a,VectorShape[] b)
    {
        int start=0,end=0,n=Math.Min(a.Length,b.Length);
        while(start<n && a[start]==b[start])start++;
        while(end<n-start && a[^(end+1)]==b[^(end+1)])end++;
        if(start==a.Length && start==b.Length)return;
        var old=a[start..(a.Length-end)];var next=b[start..(b.Length-end)];
        long bytes=64+8L*(old.Length+next.Length);
        var unique=new HashSet<VectorShape>(old);
        unique.SymmetricExceptWith(next);
        foreach(var s in unique)bytes+=Cost(s);
        Journal.Record(this,bytes,forward=>{
            shapes.RemoveRange(start,forward?old.Length:next.Length);
            shapes.InsertRange(start,forward?next:old);Rebuild();
        },new WorkHistory.ChangeInfo("vector",Before:old.Length,After:next.Length));
    }
}
