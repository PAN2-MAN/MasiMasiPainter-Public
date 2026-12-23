using System;
using System.Threading;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    private Paper GlowPreview(RasterFilter f,Paper output,out int changed,Action<string>? stage,CancellationToken token)
    {
        changed=0;
        foreach(var (key,tile) in Pixels){output.Pixels[key]=tile;output.Dirty.Add(key);}
        if(f.A==0||f.Strength==0||Pixels.Count==0)return output;
        var bright=new Paper(false,Width,Height);
        foreach(var (key,tile) in Pixels){
            token.ThrowIfCancellationRequested();
            uint[]? mask=null;
            for(int i=0;i<tile.Length;i++){
                uint p=tile[i];if(p>>24==0)continue;
                double l=(p&255)*.2126+((p>>8)&255)*.7152+((p>>16)&255)*.0722;
                double threshold=f.C*2.55;
                double amount=threshold>=254.99?(l>=254.99?1:0):Math.Clamp((l-threshold)/(255-threshold),0,1);
                uint a=(uint)Math.Round((p>>24)*amount);if(a==0)continue;
                mask??=new uint[Tile*Tile];mask[i]=(p&0xffffff)|(a<<24);
            }
            if(mask!=null)bright.Pixels[key]=mask;
        }
        if(bright.Pixels.Count==0)return output;
        var blur=bright.BlurColors(f.B,stage,token,out int left,out int top,out int stride);
        int rows=blur.Length/stride;
        for(int j=0;j<rows;j++){
            token.ThrowIfCancellationRequested();
            for(int i=0;i<stride;i++){
                uint light=blur[j*stride+i];if(light>>24==0)continue;
                int x=left+i,y=top+j;
                if(Region!=null&&!Region[y*Width+x])continue;
                uint src=At(x,y);
                if(AlphaLock&&src>>24==0)continue;
                float amount=(light>>24)/255f*f.A/100f*f.Strength/100f;
                uint next=Composite(src,light|0xff000000,amount,LayerBlend.Screen);
                if(AlphaLock)next=(src&0xff000000)|(next&0xffffff);
                if(next==src)continue;
                var key=(x/Tile,y/Tile);
                if(!output.Pixels.TryGetValue(key,out var dest)||ReferenceEquals(dest,System.Collections.Generic.CollectionExtensions.GetValueOrDefault(Pixels,key))){
                    dest=dest==null?new uint[Tile*Tile]:(uint[])dest.Clone();
                    output.Pixels[key]=dest;output.Dirty.Add(key);
                }
                dest[y%Tile*Tile+x%Tile]=next;changed++;
            }
        }
        return output;
    }
}

