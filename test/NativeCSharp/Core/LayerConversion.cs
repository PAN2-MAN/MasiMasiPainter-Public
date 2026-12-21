using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;

internal static class LayerConversion
{
    internal static string? Reject(List<Paper> layers,int index,bool merge)
    {
        var src=layers[index];
        if(src.FolderId is Guid id && layers.Exists(p=>p.IsFolder && p.GroupId==id && p.Locked))return "folder_locked";
        if(!merge)return src.Locked?"locked":!src.IsVector&&src.Caption==null&&!src.HasEffect?"vector_required":null;
        if(index==0)return "no_lower_layer";
        var lower=layers[index-1];
        if(lower.Clipping||layers.Exists(l=>l!=src&&l.Clipping&&Paper.ClipBase(layers,layers.IndexOf(l))==src))return "clip_group";
        var visible=layers.FindAll(p=>!p.IsFolder && p.Visible &&
            !(p.FolderId is Guid parent && layers.Exists(f=>f.IsFolder && f.GroupId==parent && !f.Visible)));
        if(!visible.Contains(lower)||!visible.Contains(src)||lower.Locked||src.Locked||lower.FolderId!=src.FolderId)
            return "incompatible_layers";
        if(visible.IndexOf(lower)>0 && (lower.BlendMode!=LayerBlend.Normal || src.BlendMode!=LayerBlend.Normal))
            return "blend_requires_background";
        return null;
    }
    internal static int Apply(List<Paper> layers,int index,bool merge,Guid id)
    {
        var src=layers[index];
        Paper flat;
        if(merge){
            var lower=layers[index-1];
            flat=Paper.Flatten(new[]{lower,src},keepOutline:true);
            flat.Name=lower.Name;
            layers.RemoveAt(index--);
        }else{
            flat=new Paper(false,src.Width,src.Height){Name=src.Name,Visible=src.Visible,LayerOpacity=src.LayerOpacity,Clipping=src.Clipping,BlendMode=src.BlendMode};
            foreach(var (key,pixels) in src.Pixels)flat.Pixels[key]=(uint[])pixels.Clone();
            flat.Dirty.UnionWith(flat.Pixels.Keys);
        }
        flat.FolderId=src.FolderId;flat.GroupId=id;flat.Journal=src.Journal;
        layers[index]=flat;
        return index;
    }
    internal static int Structure(List<Paper> layers,int index,string action,int target,Guid id,ref Paper? removed)
    {
        var src=layers[index];
        switch(action){
            case "copy" when target==index+1 && id!=Guid.Empty && !layers.Exists(l=>l.GroupId==id):
                var copy=src.Duplicate(id);copy.Journal=src.Journal;
                layers.Insert(target,copy);return target;
            case "move" when target>=0 && target<layers.Count && target!=index && id==src.GroupId:
                if(src.IsFolder){
                    var destination=layers[target];
                    if(destination.FolderId==src.GroupId)return index;
                    var block=layers.FindAll(l=>l.FolderId==src.GroupId);
                    block.Add(src);
                    bool upward=target>index;
                    if(destination.FolderId is Guid parent)
                        destination=layers.Find(l=>l.IsFolder && l.GroupId==parent)??destination;
                    foreach(var member in block)layers.Remove(member);
                    int anchor=layers.IndexOf(destination);
                    if(anchor<0)anchor=layers.Count;
                    int insert=upward?Math.Min(layers.Count,anchor+1):anchor;
                    if(!upward && destination.IsFolder)
                        while(insert>0 && layers[insert-1].FolderId==destination.GroupId)insert--;
                    layers.InsertRange(insert,block);
                    return insert+block.Count-1;
                }
                layers.RemoveAt(index);layers.Insert(target,src);return target;
            case "delete" when layers.Count>1 && target==index && id==src.GroupId:
                removed=src;layers.RemoveAt(index);return Math.Min(index,layers.Count-1);
            case "restore" when removed!=null && removed.GroupId==id && target>=0 && target<=layers.Count && !layers.Exists(l=>l.GroupId==id):
                layers.Insert(target,removed);removed=null;return target;
            case "folder" when target==index+1 && id!=Guid.Empty && !layers.Exists(l=>l.GroupId==id):
                layers.Insert(target,new Paper(false,src.Width,src.Height){IsFolder=true,GroupId=id,Name="フォルダー",Journal=src.Journal});
                return target;
            case "attach" when !src.IsFolder && target>index && target<layers.Count &&
                layers[target].IsFolder && layers[target].GroupId==id && src.FolderId!=id:
                src.FolderId=id;break;
            case "detach" when target==index && src.FolderId==id:
                src.FolderId=null;break;
            case "clip" when !src.IsFolder && !src.IsVector && target is 0 or 1 && id==Guid.Empty && (target==0||Paper.ClipBase(layers,index)!=null):
                src.Clipping=target==1;break;
            case "alpha_lock" when !src.IsFolder && !src.IsVector && target is 0 or 1 && id==Guid.Empty:
                src.AlphaLock=target==1;break;
            case "blend" when !src.IsFolder && target is >=0 and <=2 && (int)src.BlendMode!=target && id==Guid.Empty:
                src.BlendMode=(LayerBlend)target;break;
            default:throw new System.IO.InvalidDataException("structure_invalid");
        }
        return index;
    }}
