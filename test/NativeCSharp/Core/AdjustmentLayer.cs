using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    internal RasterFilter? StackFilter {get;set;}
    internal static Paper Below(List<Paper> layers,Paper target){
        int index=layers.IndexOf(target);
        if(index<0)throw new ArgumentException("adjustment_target");
        var below=RenderStack(layers.GetRange(0,index));
        return Flatten(below.Count==0?new[]{new Paper(false,target.Width,target.Height)}:below);
    }
    private static void ApplyStackFilter(Paper result,Paper layer){
        if(layer.StackFilter==null||layer.LayerOpacity<=0)return;
        var filtered=result.FilterPreview(layer.StackFilter,out _);
        var keys=new HashSet<(int,int)>(result.Pixels.Keys);keys.UnionWith(filtered.Pixels.Keys);
        foreach(var key in keys){
            result.Pixels.TryGetValue(key,out var old);
            filtered.Pixels.TryGetValue(key,out var next);
            var data=new uint[Tile*Tile];bool any=false;
            for(int i=0;i<data.Length;i++){
                uint a=old?[i]??0,b=next?[i]??0;
                data[i]=MixAdjustment(a,b,layer.LayerOpacity);
                any|=data[i]!=0;
            }
            if(any)result.Pixels[key]=data;else result.Pixels.Remove(key);
            result.Dirty.Add(key);
        }
    }
    private static uint MixAdjustment(uint a,uint b,float amount){
        if(amount>=1)return b;
        double x=(a>>24)*(1-amount),y=(b>>24)*amount,total=x+y;
        if(total<.5)return 0;
        uint c=(uint)Math.Round(total)<<24;
        for(int k=0;k<24;k+=8)c|=(uint)Math.Clamp(Math.Round((((a>>k)&255)*x+((b>>k)&255)*y)/total),0,255)<<k;
        return c;
    }
}
