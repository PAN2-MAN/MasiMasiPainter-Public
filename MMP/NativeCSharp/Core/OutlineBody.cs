using System.Collections;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    // Immutable once published. Only edited tiles are copied.
    private readonly Dictionary<(int,int),BitArray> bodies=new();
    private record BodyEdit((int,int) Key,BitArray? Old,BitArray? Next);
    private void RestoreBody((int,int) key,BitArray? mask){
        if(mask==null)bodies.Remove(key);else bodies[key]=mask;
    }
    private List<BodyEdit>? UpdateBodies(Change change){
        if(bodies.Count==0&&change.Outline==null&&change.Transferred==null)return null;
        List<BodyEdit>? edits=null;
        foreach(var (key,old) in change){
            var prior=bodies.GetValueOrDefault(key);
            var dab=change.Outline?.GetValueOrDefault(key);
            var transfer=change.Transferred?.GetValueOrDefault(key);
            if(prior==null&&dab==null&&transfer==null)continue;
            var current=Pixels[key];
            BitArray? next=null;
            for(int i=0;i<current.Length;i++){
                bool was=prior?[i]??false;
                bool active=(current[i]>>24)!=0&&(transfer?[i] switch{
                    1=>false,2=>true,_=>dab?[i]==2||was&&old[i]==current[i]});
                if(active==was)continue;
                next??=prior==null?new BitArray(Tile*Tile):new BitArray(prior);
                next[i]=active;
            }
            if(next==null)continue;
            if(!next.HasAnySet())next=null;
            RestoreBody(key,next);
            (edits??=new()).Add(new(key,prior,next));
        }
        return edits;
    }
}
