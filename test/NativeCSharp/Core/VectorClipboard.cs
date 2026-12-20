using System.Collections.Generic;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public List<VectorShape> CopyShapes(IEnumerable<(int shape,int point)> selection)
    {
        var groups=new SortedDictionary<int,SortedSet<int>>();
        foreach(var (i,point) in selection){
            if((uint)i>=shapes.Count)continue;
            if(!groups.TryGetValue(i,out var points))groups[i]=points=new();
            points.Add(point);
        }
        var result=new List<VectorShape>();
        foreach(var (i,points) in groups){
            var shape=shapes[i];
            if(points.Contains(-1)||shape.IsFill ||
                (points.Count==shape.Points.Count && points.Min>=0 && points.Max<shape.Points.Count)){
                result.Add(shape);continue;
            }
            // Copy the selected consecutive points as independent strokes.
            var run=new List<InkPoint>();int previous=-2;
            foreach(int j in points){
                if((uint)j>=shape.Points.Count)continue;
                if(j!=previous+1 && run.Count>0){result.Add(new(shape.Style,run));run.Clear();}
                run.Add(shape.Points[j]);previous=j;
            }
            if(run.Count>0)result.Add(new(shape.Style,run));
        }
        return result;
    }
    public void PasteShapes(IEnumerable<VectorShape> source,float dx,float dy,System.Func<System.Guid>? allocate=null)
    {
        if(!IsVector || Locked || !Visible || draft!=null)return;
        var old=shapes.ToArray();var next=new List<VectorShape>(old);
        foreach(var s in source){
            var points=new List<InkPoint>();
            foreach(var p in s.Points)points.Add(p with {X=p.X+dx,Y=p.Y+dy});
            var id=allocate?.Invoke()??System.Guid.NewGuid();
            var copy=new VectorShape(s.Style,points,new List<int>(s.Rings).ToArray(),id);
            if(s.Nodes!=null){
                var delta=new System.Numerics.Vector2(dx,dy);
                var nodes=new List<BezierNode>();
                foreach(var n in s.Nodes)nodes.Add(n with {Position=n.Position+delta,In=n.In+delta,Out=n.Out+delta});
                copy=new VectorShape(s.Style,points,new List<int>(s.Rings).ToArray(),id){Nodes=nodes.AsReadOnly(),BezierClosed=s.BezierClosed};
            }
            next.Add(copy);
        }
        if(next.Count==old.Length)return;
        var edit=new Edit(0,null,null,old,next.ToArray());
        ApplyEdit(edit,true);RecordVector(edit);
    }

    // Validate the whole selection before changing either history or the clipboard.
    public bool TryCutShapes(IEnumerable<(int shape,int point)> selection,out List<VectorShape> cut,System.Func<System.Guid>? allocate=null)
    {
        cut=new();
        if(!IsVector || Locked || !Visible || draft!=null)return false;
        var selected=new HashSet<(int shape,int point)>(selection);
        var groups=new Dictionary<int,HashSet<int>>();
        foreach(var (i,j) in selected){
            if((uint)i>=shapes.Count || j < -1 || j>=shapes[i].Points.Count)return false;
            if(!groups.TryGetValue(i,out var points))groups[i]=points=new();
            points.Add(j);
        }
        if(groups.Count==0)return false;
        var next=new List<VectorShape>();
        for(int i=0;i<shapes.Count;i++){
            var s=shapes[i];
            if(!groups.TryGetValue(i,out var points)){next.Add(s);continue;}
            if(points.Contains(-1) || s.IsFill || points.Count==s.Points.Count){
                selected.Add((i,-1));continue;
            }
            if(s.Nodes!=null)return false;
            bool first=true;
            var run=new List<InkPoint>();
            for(int j=0;j<=s.Points.Count;j++){
                if(j<s.Points.Count && !points.Contains(j)){run.Add(s.Points[j]);continue;}
                if(run.Count==0)continue;
                next.Add(new(s.Style,run,null,first?s.Id:(allocate?.Invoke()??System.Guid.NewGuid())));
                first=false;run.Clear();
            }
        }
        cut=CopyShapes(selected);
        var edit=new Edit(0,null,null,shapes.ToArray(),next.ToArray());
        ApplyEdit(edit,true);RecordVector(edit);
        return true;
    }
}
