using System.Collections.Generic;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public void LassoPaint(IReadOnlyList<InkPoint> outline,InkStyle fill,InkStyle? border=null,bool erase=false,bool split=false)
    {
        if(!IsVector || Locked || !Visible || draft!=null || outline.Count<3 || (!erase && fill.Alpha==0))return;
        var before=shapes.ToArray();
        var after=new List<VectorShape>(before);
        after.Add(new(fill,outline,new[]{outline.Count}));
        if(border is InkStyle pen && pen.Alpha>0)
        {
            var line=new List<InkPoint>(outline);
            for(int i=0;i<line.Count;i++)line[i]=line[i] with {Radius=pen.Width/2};
            line.Add(line[0]);
            after.Add(new(pen,line));
        }
        if(erase || split)
        {
            CutAndPaint(after[before.Length],erase,before.Length,after.Count>before.Length+1?after[^1]:null,true);
            return;
        }
        var edit=new Edit(0,null,null,before,after.ToArray());
        ApplyEdit(edit,true);RecordVector(edit);
    }
}
