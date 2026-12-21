using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    internal Paper? Original {get;private set;}
    internal RasterFilter? Adjustment {get;private set;}
    internal LayerMask? HiddenPixels {get;private set;}
    private BitArray? effectArea;
    internal Paper? Unmasked {get;private set;}
    internal bool HasEffect=>Original!=null;

    private Paper EffectBase(){
        var image=Original??this;
        var copy=image.Snapshot();
        foreach(var pair in image.bodies)copy.bodies.Add(pair.Key,pair.Value);
        copy.GroupId=GroupId;copy.Name=Name;copy.FolderId=FolderId;copy.Visible=Visible;
        copy.BlendMode=BlendMode;copy.Clipping=Clipping;copy.LayerOpacity=LayerOpacity;
        copy.AlphaLock=AlphaLock;copy.Locked=false;
        return copy;
    }
    internal Paper Adjust(RasterFilter? spec,BitArray? area,LayerMask? hidden,Action<string>? stage=null,CancellationToken token=default,Paper? cached=null,bool? renderLock=null){
        var source=EffectBase();
        source.AlphaLock=renderLock??AlphaLock;
        source.Region=area;
        var clean=spec==null?source:cached??source.FilterPreview(spec,out _,stage,token);
        var output=hidden==null&&cached==null?clean:clean.Snapshot();
        output.LayerOpacity=LayerOpacity;output.FolderId=FolderId;output.Clipping=Clipping;output.BlendMode=BlendMode;
        source.Region=null;
        if(hidden!=null){
            if(spec!=null)output.Unmasked=clean;
            stage?.Invoke("mask");
            foreach(var (key,tile) in output.Pixels){
                token.ThrowIfCancellationRequested();
                int x0=key.x*Tile,y0=key.y*Tile;
                uint[] data=tile;
                for(int y=y0;y<Math.Min(y0+Tile,Height);y++)for(int x=x0;x<Math.Min(x0+Tile,Width);x++){
                    int i=(y-y0)*Tile+x-x0;
                    if(tile[i]==0||hidden[y*Width+x]==0)continue;
                    if(data==tile)output.Pixels[key]=data=(uint[])tile.Clone();
                    uint a=((tile[i]>>24)*(255u-hidden[y*Width+x])+127)/255;
                    data[i]=a==0?0:(tile[i]&0xffffff)|(a<<24);
                }
            }
        }
        if(spec==null&&hidden==null)output=source;
        else{
            output.Original=source;output.Adjustment=spec;output.HiddenPixels=hidden;
            output.effectArea=spec==null?null:area;
        }
        output.GroupId=GroupId;output.Name=Name;output.Region=Region;
        output.Visible=Visible;output.Locked=Locked;output.AlphaLock=AlphaLock;
        output.Dirty.UnionWith(output.Pixels.Keys);
        return output;
    }
    internal void AttachAdjustment(Paper result,RasterFilter spec){
        result.Original=EffectBase();result.Adjustment=spec;result.effectArea=Region;
        result.Region=Region;result.Name=Name;result.AlphaLock=AlphaLock;
    }
    internal Paper AdjustFilter(RasterFilter spec,Action<string>? stage,CancellationToken token)
        =>Adjust(spec,Adjustment==null?Region:effectArea,HiddenPixels,stage,token);
    internal Paper ModifyEffect(string action){
        if(action.StartsWith("brush ",StringComparison.Ordinal))return BrushMask(action);
        LayerMask? hidden=HiddenPixels;
        switch(action){
            case "hide":case "show":
                if(Region==null)throw new InvalidOperationException("selection_required");
                hidden=hidden==null?new LayerMask(Width*Height):hidden.Clone();
                for(int i=0;i<hidden.Length;i++)if(Region[i])hidden[i]=action=="hide"?(byte)255:(byte)0;
                break;
            case "hide_all":hidden=new LayerMask(Width*Height,255);break;
            case "show_all":hidden=new LayerMask(Width*Height);break;
            case "invert":hidden=(hidden??throw new InvalidOperationException("mask_required")).Clone();
                hidden.Invert();break;
            case "remove_mask":if(hidden==null)throw new InvalidOperationException("mask_required");hidden=null;break;
            case "remove_filter":if(Adjustment==null)throw new InvalidOperationException("filter_required");return Adjust(null,null,hidden);
            default:throw new InvalidDataException("effect_action");
        }
        return WithMask(hidden);
    }
    private Paper WithMask(LayerMask? hidden){
        if(hidden!=null&&HiddenPixels!=null&&hidden.Same(HiddenPixels))return this;
        var cached=Adjustment==null?null:HiddenPixels==null?Snapshot():Unmasked;
        return Adjust(Adjustment,effectArea,hidden,cached:cached,renderLock:Original?.AlphaLock);
    }
    internal int Difference(Paper other){
        int n=0;
        foreach(var (key,tile) in Pixels){
            var b=other.Pixels.TryGetValue(key,out var match)?match:EmptyTile;
            if(b==tile)continue;
            for(int i=0;i<tile.Length;i++)if(tile[i]!=b[i])n++;
        }
        foreach(var (key,tile) in other.Pixels)if(!Pixels.ContainsKey(key))
            foreach(uint p in tile)if(p!=0)n++;
        return n;
    }
    private void SaveEffect(BinaryWriter writer){
        writer.Write(HasEffect);
        if(!HasEffect)return;
        writer.Write(Adjustment?.Encode()??"");writer.Write(Original!.AlphaLock);
        void Bits(BitArray? bits){
            writer.Write(bits!=null);
            if(bits!=null)writer.Write(CollectionsMarshal.AsBytes(bits));
        }
        Bits(effectArea);writer.Write(HiddenPixels!=null);if(HiddenPixels!=null)HiddenPixels.Write(writer);
    }
    private Paper ReadEffect(BinaryReader reader,int version){
        if(!reader.ReadBoolean())return this;
        if(IsVector||IsFolder||Caption!=null||Frame!=null)throw new InvalidDataException("invalid_effect_layer");
        string code=reader.ReadString();bool renderLock=reader.ReadBoolean();
        BitArray? Bits(){
            if(!reader.ReadBoolean())return null;
            var bits=new BitArray(Width*Height);
            reader.BaseStream.ReadExactly(CollectionsMarshal.AsBytes(bits));return bits;
        }
        var area=Bits();LayerMask? hidden=null;
        if(version==12){
            if(Bits() is {} old){
                hidden=new LayerMask(old.Length);
                for(int i=0;i<old.Length;i++)if(old[i])hidden[i]=255;
            }
        }else if(reader.ReadBoolean()){
            hidden=new LayerMask(Width*Height);
            var buffer=new byte[4096];
            for(int start=0;start<hidden.Length;start+=buffer.Length){
                int n=Math.Min(buffer.Length,hidden.Length-start);
                reader.BaseStream.ReadExactly(buffer.AsSpan(0,n));
                for(int i=0;i<n;i++)if(buffer[i]!=0)hidden[start+i]=buffer[i];
            }
        }
        if(code.Length==0&&(area!=null||hidden==null))throw new InvalidDataException("invalid_mask");
        try{return Adjust(code.Length==0?null:RasterFilter.Decode(code.Split(' ')),area,hidden,renderLock:renderLock);}
        catch(Exception e)when(e is FormatException or OverflowException){throw new InvalidDataException("invalid_effect",e);}
    }
    private Paper TransformEffect(CanvasTransform operation){
        var next=EffectBase().TransformCanvas(operation);
        next.Locked=Locked;
        BitArray? Map(BitArray? input){
            if(input==null)return null;
            var bits=new BitArray(input.Length);
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)if(input[y*Width+x])
                bits[operation switch{
                    CanvasTransform.Clockwise=>x*Height+Height-1-y,
                    CanvasTransform.Counterclockwise=>(Width-1-x)*Height+y,
                    CanvasTransform.FlipHorizontal=>y*Width+Width-1-x,
                    _=>(Height-1-y)*Width+x
                }]=true;
            return bits;
        }
        var f=Adjustment;
        if(f?.Kind is FilterKind.Fish or FilterKind.FishCubic)f=operation switch{
            CanvasTransform.Clockwise=>f with{B=100-f.C,C=f.B},
            CanvasTransform.Counterclockwise=>f with{B=f.C,C=100-f.B},
            CanvasTransform.FlipHorizontal=>f with{B=100-f.B},
            _=>f with{C=100-f.C}
        };
        LayerMask? mask=null;
        if(HiddenPixels!=null){
            mask=new LayerMask(HiddenPixels.Length);
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
                mask[operation switch{
                    CanvasTransform.Clockwise=>x*Height+Height-1-y,
                    CanvasTransform.Counterclockwise=>(Width-1-x)*Height+y,
                    CanvasTransform.FlipHorizontal=>y*Width+Width-1-x,
                    _=>(Height-1-y)*Width+x
                }]=HiddenPixels[y*Width+x];
        }
        return next.Adjust(f,Map(effectArea),mask,renderLock:Original?.AlphaLock);
    }
}
