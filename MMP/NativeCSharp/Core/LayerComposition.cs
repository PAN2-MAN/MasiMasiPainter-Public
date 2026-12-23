using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public enum LayerBlend { Normal, Multiply, Screen, SoftLight }
public sealed partial class Paper
{
    public bool IsFolder {get;set;}
    public Guid? FolderId {get;set;}
    public Guid GroupId {get;set;}=Guid.NewGuid();
    public LayerBlend BlendMode {get;set;}
    public static Paper Flatten(IEnumerable<Paper> layers,bool keepOutline=false)
    {
        var list=layers as List<Paper>??new(layers);
        Paper? result=list.Count>0?new Paper(false,list[0].Width,list[0].Height):null;
        if(list.Exists(l=>l.Clipping))list=ResolveClips(RenderStack(list));
        foreach(var layer in list){
            result??=new Paper(false,layer.Width,layer.Height);
            if(!layer.Visible || layer.IsFolder || layer.LayerOpacity<=0)continue;
            if(layer.StackFilter!=null){ApplyStackFilter(result,layer);continue;}
            foreach(var (key,src) in layer.Pixels){
                if(!result.Pixels.TryGetValue(key,out var dst))result.Pixels[key]=dst=new uint[Tile*Tile];
                for(int i=0;i<dst.Length;i++)dst[i]=Composite(dst[i],src[i],layer.LayerOpacity,layer.BlendMode);
                if(keepOutline){
                    layer.bodies.TryGetValue(key,out var top);
                    result.bodies.TryGetValue(key,out var bottom);
                    if(top!=null||bottom!=null){
                        var mask=bottom??new System.Collections.BitArray(Tile*Tile);
                        for(int i=0;i<dst.Length;i++)
                            if(src[i]>>24!=0)mask[i]=top?[i]==true&&(dst[i]>>24)!=0;
                        result.RestoreBody(key,mask.HasAnySet()?mask:null);
                    }
                }
                result.Dirty.Add(key);
            }
        }
        return result??new Paper();
    }
    public static uint Composite(uint below,uint above,float opacity,LayerBlend mode)
    {
        float a=(above>>24)/255f*Math.Clamp(opacity,0,1),b=(below>>24)/255f;
        float outA=a+b*(1-a);if(outA<=0)return 0;
        uint c=(uint)Math.Clamp((int)MathF.Round(outA*255),0,255)<<24;
        for(int shift=0;shift<24;shift+=8){
            float x=(below>>shift)&255,y=(above>>shift)&255;
            float u=x/255f,v=y/255f;
            float d=u<=.25f?((16*u-12)*u+4)*u:MathF.Sqrt(u);
            float blend=mode switch{LayerBlend.Multiply=>x*y/255,LayerBlend.Screen=>255-(255-x)*(255-y)/255,
                LayerBlend.SoftLight=>255*(v<=.5f?u-(1-2*v)*u*(1-u):u+(2*v-1)*(d-u)),_=>y};
            float value=(a*(1-b)*y+a*b*blend+(1-a)*b*x)/outA;
            c|=(uint)Math.Clamp((int)MathF.Round(value),0,255)<<shift;
        }
        return c;
    }
}
