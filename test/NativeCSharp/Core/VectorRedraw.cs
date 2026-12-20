using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public void RecolorFills(IEnumerable<(int shape,int point)> selection,uint color,byte alpha)
    {
        if(!IsVector || Locked || !Visible || draft!=null)return;
        var old=shapes.ToArray();var next=(VectorShape[])old.Clone();bool changed=false;
        foreach(var (i,_) in CopyIndices(selection)){
            var s=old[i];
            if(!s.IsFill || (s.Style.Color==color && s.Style.Alpha==alpha))continue;
            next[i]=new(s.Style with {Color=color,Alpha=alpha},s.Points,new List<int>(s.Rings).ToArray(),s.Id);
            changed=true;
        }
        if(!changed)return;
        var edit=new Edit(0,null,null,old,next);ApplyEdit(edit,true);RecordVector(edit);
    }
    public void ReverseShapes(IEnumerable<(int shape,int point)> selection)
    {
        if(!IsVector || Locked || !Visible || draft!=null)return;
        var old=shapes.ToArray();var next=(VectorShape[])old.Clone();bool changed=false;
        foreach(var (i,_) in CopyIndices(selection)){
            var s=old[i];if(s.IsFill || s.Points.Count<2)continue;
            var pts=new List<InkPoint>(s.Points);pts.Reverse();
            List<BezierNode>? reversed=null;
            if(s.Nodes!=null){
                reversed=new();
                // A closed sample ends at node zero, so retain that anchor.
                for(int j=0;j<s.Nodes.Count;j++){
                    int k=s.BezierClosed?(s.Nodes.Count-j)%s.Nodes.Count:s.Nodes.Count-1-j;
                    var n=s.Nodes[k];
                    reversed.Add(n with {In=n.Out,Out=n.In});
                }
            }
            next[i]=new(s.Style,pts,null,s.Id){Nodes=reversed?.AsReadOnly(),BezierClosed=s.BezierClosed};changed=true;
        }
        if(!changed)return;
        var edit=new Edit(0,null,null,old,next);ApplyEdit(edit,true);RecordVector(edit);
    }
    private IEnumerable<(int shape,int point)> CopyIndices(IEnumerable<(int shape,int point)> selection)
    {
        var seen=new HashSet<int>();
        foreach(var item in selection)if((uint)item.shape<shapes.Count && seen.Add(item.shape))yield return item;
    }
    public void RedrawShape(int index,IEnumerable<InkPoint> points)
    {
        if(!IsVector || Locked || !Visible || draft!=null || (uint)index>=shapes.Count || shapes[index].IsFill)return;
        var pts=new List<InkPoint>(points);if(pts.Count==0)return;
        var old=shapes[index];SetShape(index,new(old.Style,pts,null,old.Id));
    }
}

