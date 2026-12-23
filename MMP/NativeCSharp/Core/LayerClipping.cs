using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public bool Clipping {get;set;}
    public bool AlphaLock {get;set;}
    internal static Paper? ClipBase(List<Paper> layers,int index){
        if(index<0||index>=layers.Count)return null;
        var parent=layers[index].FolderId;
        for(int i=index-1;i>=0;i--){
            var l=layers[i];
            if(l.IsFolder||l.FolderId!=parent)continue;
            if(!l.Clipping)return l;
        }
        return null;
    }
    public static List<Paper> RenderStack(List<Paper> layers){
        var hidden=new HashSet<Guid>();
        foreach(var l in layers)if(l.IsFolder&&!l.Visible)hidden.Add(l.GroupId);
        return layers.FindAll(l=>!l.IsFolder&&l.Visible&&(!l.FolderId.HasValue||!hidden.Contains(l.FolderId.Value)));
    }
    internal static List<Paper> ResolveClips(List<Paper> layers,HashSet<(int,int)>? dirty=null){
        var result=new List<Paper>(layers.Count);
        Paper? basis=null;
        foreach(var l in layers){
            if(l.IsFolder){result.Add(l);basis=null;continue;}
            if(l.StackFilter!=null){result.Add(l);basis=null;continue;}
            if(!l.Clipping){result.Add(l);basis=l.Visible?l:null;continue;}
            if(basis==null||result.Count==0)continue;
            var current=result[^1];
            var copy=current.Snapshot();
            copy.Clipping=false;
            foreach(var (key,src) in l.Pixels){
                if(!current.Pixels.TryGetValue(key,out var mask))continue;
                var dst=(uint[])mask.Clone();
                for(int i=0;i<dst.Length;i++){
                    uint alpha=mask[i]>>24;
                    if(alpha==0||src[i]>>24==0)continue;
                    uint mixed=Composite(mask[i]|0xff000000,src[i],l.LayerOpacity,l.BlendMode);
                    dst[i]=(mixed&0xffffff)|(alpha<<24);
                }
                copy.Pixels[key]=dst;
            }
            result[^1]=copy;
        }
        return result;
    }
    public static uint SampleStack(IEnumerable<Paper> layers,int x,int y){
        var stack=RenderStack(new(layers));
        // Filters and clipping need the full composition used by Flatten.
        if(stack.Exists(l=>l.Clipping||l.StackFilter!=null))return Flatten(stack).At(x,y);
        uint result=0;
        foreach(var layer in stack)
            if(layer.LayerOpacity>0)result=Composite(result,layer.At(x,y),layer.LayerOpacity,layer.BlendMode);
        return result;
    }
}
