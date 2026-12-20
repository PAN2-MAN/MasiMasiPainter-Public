using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public enum LineEraseMode { ToIntersection, Stroke, Connected }

public sealed partial class Paper
{
    public void EraseLine(Vector2 point,float margin,LineEraseMode mode,Func<Guid>? newId=null)
    {
        if(!IsVector || Locked || !Visible || draft!=null)return;
        int hit=VectorSelection.Pick(shapes,point,margin);
        if(hit<0 || shapes[hit].IsFill)return;
        var remove=new HashSet<int>{hit};
        var before=shapes.ToArray();
        bool Touches(VectorShape a,VectorShape b)
        {
            for(int i=1;i<a.Points.Count;i++)
            for(int j=1;j<b.Points.Count;j++)
            {
                var p=Position(a.Points[i-1]);var q=Position(a.Points[i]);
                var u=Position(b.Points[j-1]);var v=Position(b.Points[j]);
                static float Cross(Vector2 x,Vector2 y)=>x.X*y.Y-x.Y*y.X;
                float d=Cross(q-p,v-u);
                if(MathF.Abs(d)>.0001f)
                {
                    float t=Cross(u-p,v-u)/d,s=Cross(u-p,q-p)/d;
                    if(t>=0 && t<=1 && s>=0 && s<=1)return true;
                }
                float r=a.Points[i].Radius+b.Points[j].Radius+margin;
                if(DistanceToSegment(p,u,v)<=r || DistanceToSegment(u,p,q)<=r)return true;
            }
            return false;
        }
        if(mode==LineEraseMode.Connected)
        {
            var queue=new Queue<int>();queue.Enqueue(hit);
            while(queue.TryDequeue(out int i))
                for(int j=0;j<before.Length;j++)
                    if(!before[j].IsFill && !remove.Contains(j) && Touches(before[i],before[j]))
                    {remove.Add(j);queue.Enqueue(j);}
        }
        var after=new List<VectorShape>();
        for(int i=0;i<before.Length;i++)
        {
            if(!remove.Contains(i)){after.Add(before[i]);continue;}
            if(mode!=LineEraseMode.ToIntersection)continue;
            var line=before[i];
            bool AtOther(InkPoint p)
            {
                for(int k=0;k<before.Length;k++)
                    if(k!=i && !before[k].IsFill && VectorSelection.Hit(Position(p),before[k],p.Radius))return true;
                return false;
            }
            // Sample along the stroke to locate crossings and the clicked interval.
            var at=new List<double>{0};var samples=new List<InkPoint>{line.Points[0]};
            for(int j=1;j<line.Points.Count;j++)
            {
                var a=line.Points[j-1];var b=line.Points[j];
                int n=Math.Max(1,(int)MathF.Ceiling(Vector2.Distance(Position(a),Position(b))/.5f));
                for(int k=1;k<=n;k++){samples.Add(Interpolate(a,b,(float)k/n));at.Add(j-1+(double)k/n);}
            }
            int nearest=0;float best=float.MaxValue;
            for(int k=0;k<samples.Count;k++)
            {
                float d=Vector2.DistanceSquared(point,Position(samples[k]));
                if(d<best){best=d;nearest=k;}
            }
            int lo=nearest,hi=nearest;
            while(lo>0 && !AtOther(samples[lo-1]))lo--;
            while(hi+1<samples.Count && !AtOther(samples[hi+1]))hi++;
            if(lo>0)after.Add(Fragment(line,samples.GetRange(0,lo),0,at[lo-1],line.Id));
            if(hi+1<samples.Count)after.Add(Fragment(line,samples.GetRange(hi+1,samples.Count-hi-1),at[hi+1],at[^1],lo>0?newId?.Invoke():line.Id));
        }
        var edit=new Edit(0,null,null,before,after.ToArray());
        ApplyEdit(edit,true);RecordVector(edit);
    }
}

