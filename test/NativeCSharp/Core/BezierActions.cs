using System;
using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public void FillBezier(int index,uint color,byte alpha,Guid? id=null)
    {
        if(!IsVector || Locked || !Visible || draft!=null || (uint)index>=shapes.Count)return;
        var s=shapes[index];if(alpha==0 || s.Nodes==null || !s.BezierClosed || s.Nodes.Count<3)return;
        var pts=new List<InkPoint>(SampleBezier(s.Nodes,0,true));
        if(pts.Count>1)pts.RemoveAt(pts.Count-1);
        if(pts.Count<3)return;
        var fill=new VectorShape(new(color,alpha,Tip.Round,1,0),pts,new[]{pts.Count},id);
        var old=shapes.ToArray();var next=new List<VectorShape>(old);next.Insert(index,fill);
        var edit=new Edit(0,null,null,old,next.ToArray());ApplyEdit(edit,true);RecordVector(edit);
    }
    public void OrderShape(int index,bool front)
    {
        if(!IsVector || Locked || !Visible || draft!=null || (uint)index>=shapes.Count)return;
        var old=shapes.ToArray();var next=new List<VectorShape>(old);var s=next[index];
        next.RemoveAt(index);next.Insert(front?next.Count:0,s);
        var edit=new Edit(0,null,null,old,next.ToArray());ApplyEdit(edit,true);RecordVector(edit);
    }
    public void TrimBezier(int index,int start,int end)
    {
        if(!IsVector || Locked || !Visible || draft!=null || (uint)index>=shapes.Count)return;
        var s=shapes[index];if(s.Nodes==null || s.BezierClosed || start<0 || end>=s.Nodes.Count || end<=start)return;
        var nodes=new List<BezierNode>();
        for(int i=start;i<=end;i++)nodes.Add(s.Nodes[i]);
        SetBezier(index,nodes,false);
    }
}
