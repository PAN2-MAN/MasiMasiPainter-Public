using System;
using System.Linq;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;

internal static class LayerHistory
{
    internal static Paper EmptyLayer(Paper source)=>new(source.IsVector,source.Width,source.Height){
        GroupId=source.GroupId,FolderId=source.FolderId,Name=source.Name,Visible=source.Visible,
        Locked=source.Locked,LayerOpacity=source.LayerOpacity,BlendMode=source.BlendMode,
        Clipping=source.Clipping,AlphaLock=source.AlphaLock,Journal=source.Journal
    };
    internal static string State(WorkHistory h,int selected,Paper layer)=>
        FormattableString.Invariant($"{h.Revision} {h.UndoCount} {h.RedoCount} {h.Bytes} {selected} {layer.GroupId:N}");
    internal static string Delta(WorkHistory h,Paper? target,WorkHistory.ChangeInfo info,string direction)
    {
        string type=info.Kind=="raster" && info.Tiles==0?"paths_only":info.Kind;
        return FormattableString.Invariant($"revision={h.Revision} direction={direction} kind={type} layer={target?.GroupId.ToString("N")??"work"} tiles={info.Tiles} paths={info.Paths} old_span={info.Before} new_span={info.After}");
    }
    private record LayerState(Paper Layer,string Name,bool Visible,bool Locked,float Alpha,bool Folder,Guid Group,Guid? Parent,LayerBlend Blend,bool Clip,bool AlphaLock);
    private static LayerState[] Capture(List<Paper> layers)=>layers.Select(l=>new LayerState(l,l.Name,l.Visible,l.Locked,l.LayerOpacity,l.IsFolder,l.GroupId,l.FolderId,l.BlendMode,l.Clipping,l.AlphaLock)).ToArray();
    private static void Restore(List<Paper> layers,LayerState[] state,int index,Action<int> select)
    {
        layers.Clear();select(index);
        foreach(var s in state)
        {
            var l=s.Layer;layers.Add(l);
            l.Name=s.Name;l.Visible=s.Visible;l.Locked=s.Locked;l.LayerOpacity=s.Alpha;l.IsFolder=s.Folder;l.GroupId=s.Group;l.FolderId=s.Parent;l.BlendMode=s.Blend;l.Clipping=s.Clip;l.AlphaLock=s.AlphaLock;
        }
    }
    internal static void Change(List<Paper> layers,WorkHistory journal,Func<int> selected,Action<int> select,Action action)
    {
        
        var old=Capture(layers);int from=selected();
        action();
        var next=Capture(layers);int to=selected();
        if(!old.SequenceEqual(next))
        {
            long cost=(old.Length+next.Length)*64L;
            var changed=new System.Collections.Generic.HashSet<Paper>(old.Select(s=>s.Layer));
            changed.SymmetricExceptWith(next.Select(s=>s.Layer));
            foreach(var l in changed)
            {
                cost+=l.Pixels.Count*(Paper.Tile*Paper.Tile*4L+96)+120000;
                if(l.Unmasked is {} clean)cost+=clean.Pixels.Count*(Paper.Tile*Paper.Tile*4L+96);
                if(l.Original is {} original)cost+=original.Pixels.Count*(Paper.Tile*Paper.Tile*4L+96)+(l.HiddenPixels?.LongLength??0)+((l.Width*l.Height+7)/8);
                foreach(var path in l.Paths)cost+=96+path.Count*12L;
                foreach(var shape in l.Shapes)cost+=160+shape.Points.Count*20L;
            }
            journal.Record(null,cost,forward=>Restore(layers,forward?next:old,forward?to:from,select));
        }

    }
}
