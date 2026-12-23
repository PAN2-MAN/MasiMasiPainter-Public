using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public enum LineEraseMode { ToIntersection, Stroke, Connected }

public sealed partial class Paper
{
    // Split at centerline intersections. Brush width is used only to decide
    // which interval was touched, never to move the intersection boundary.
    public void EraseToCenterIntersection(IReadOnlyList<InkPoint> gesture,Func<Guid>? newId=null)
    {
        if(!IsVector||Locked||!Visible||draft!=null||gesture.Count==0)return;
        var before=shapes.ToArray();var after=new List<VectorShape>();bool changed=false;
        static float Cross(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
        static bool Intersection(Vector2 a,Vector2 b,Vector2 c,Vector2 d,out float t){
            var u=b-a;var v=d-c;float cross=Cross(u,v);t=0;
            if(Math.Abs(cross)<.00001f)return false;
            t=Cross(c-a,v)/cross;float s=Cross(c-a,u)/cross;
            return t>=0&&t<=1&&s>=0&&s<=1;
        }
        bool Touched(InkPoint a,InkPoint b){
            var p=Position(a);var q=Position(b);
            for(int g=0;g<gesture.Count;g++){
                var x=gesture[g];var y=gesture[Math.Min(g+1,gesture.Count-1)];
                var u=Position(x);var v=Position(y);
                float r=Math.Max(a.Radius,b.Radius)+Math.Max(x.Radius,y.Radius);
                if(Intersection(p,q,u,v,out _)||DistanceToSegment(p,u,v)<=r||
                    DistanceToSegment(q,u,v)<=r||DistanceToSegment(u,p,q)<=r||DistanceToSegment(v,p,q)<=r)return true;
            }
            return false;
        }
        for(int i=0;i<before.Length;i++){
            var line=before[i];var pts=line.Points;
            if(line.IsFill||pts.Count<2){after.Add(line);continue;}
            bool hit=false;
            for(int j=1;j<pts.Count&&!hit;j++)hit=Touched(pts[j-1],pts[j]);
            if(!hit){after.Add(line);continue;}
            var cuts=new List<double>{0,pts.Count-1};
            for(int j=1;j<pts.Count;j++)
            for(int k=0;k<before.Length;k++){
                if(k==i||before[k].IsFill)continue;
                var other=before[k].Points;
                for(int h=1;h<other.Count;h++)
                    if(Intersection(Position(pts[j-1]),Position(pts[j]),Position(other[h-1]),Position(other[h]),out float t)){
                        double at=j-1+(double)t;
                        if(at>0&&at<pts.Count-1)cuts.Add(at);
                    }
            }
            cuts.Sort();
            InkPoint At(double at){
                int n=Math.Min((int)at,pts.Count-1);
                return n==pts.Count-1?pts[n]:Interpolate(pts[n],pts[n+1],(float)(at-n));
            }
            bool first=true,cut=false;
            var kept=new List<(double start,double end)>();
            for(int k=1;k<cuts.Count;k++){
                double start=cuts[k-1],end=cuts[k];if(end-start<.000001)continue;
                bool touched=false;
                for(int j=(int)Math.Floor(start);j<end&&!touched;j++){
                    double a=Math.Max(start,j),b=Math.Min(end,j+1);
                    touched=Touched(At(a),At(b));
                }
                if(touched){cut=true;continue;}
                if(kept.Count>0&&Math.Abs(kept[^1].end-start)<.000001)kept[^1]=(kept[^1].start,end);
                else kept.Add((start,end));
            }
            if(!cut){after.Add(line);continue;}
            changed=true;
            foreach(var range in kept){
                after.Add(PreservedLineFragment(line,range.start,range.end,first?line.Id:newId?.Invoke()));
                first=false;
            }
        }
        if(!changed)return;
        var edit=new Edit(0,null,null,before,after.ToArray());ApplyEdit(edit,true);RecordVector(edit);
    }

    public void EraseLine(Vector2 point,float margin,LineEraseMode mode,Func<Guid>? newId=null)
        =>EraseLineGesture(new[]{new InkPoint(point.X,point.Y,margin,1)},mode,newId,true);

    public void EraseLineGesture(IReadOnlyList<InkPoint> gesture,LineEraseMode mode,Func<Guid>? newId=null,bool singleHit=false)
    {
        if(!IsVector || Locked || !Visible || draft!=null)return;
        if(gesture.Count==0)return;
        var point=Position(gesture[0]);float margin=gesture[0].Radius;
        int hit=VectorSelection.Pick(shapes,point,margin);
        var hits=new Dictionary<int,Vector2>();
        if(singleHit&&hit>=0)hits[hit]=point;
        if(!singleHit)
        for(int i=0;i<shapes.Count;i++){
            var shape=shapes[i];if(shape.IsFill)continue;
            for(int g=0;g<gesture.Count&&!hits.ContainsKey(i);g++){
                var a=gesture[g];var b=gesture[Math.Min(g+1,gesture.Count-1)];
                var u=Position(a);var v=Position(b);
                for(int j=0;j<shape.Points.Count;j++){
                    var c=shape.Points[j];var d=shape.Points[Math.Min(j+1,shape.Points.Count-1)];
                    var p=Position(c);var q=Position(d);
                    float r=Math.Max(a.Radius,b.Radius)+Math.Max(c.Radius,d.Radius);
                    static float Cross2(Vector2 x,Vector2 y)=>x.X*y.Y-x.Y*y.X;
                    float cross=Cross2(v-u,q-p);
                    bool intersects=Math.Abs(cross)>0.0001f&&
                        Cross2(p-u,q-p)/cross is >=0 and <=1&&Cross2(p-u,v-u)/cross is >=0 and <=1;
                    if(intersects||DistanceToSegment(u,p,q)<=r||DistanceToSegment(v,p,q)<=r||
                        DistanceToSegment(p,u,v)<=r||DistanceToSegment(q,u,v)<=r){hits[i]=p;break;}
                }
            }
        }
        if(mode!=LineEraseMode.Connected && hits.Count>0){
            foreach(var pair in hits){hit=pair.Key;point=pair.Value;break;}
        }
        if(hit<0 || shapes[hit].IsFill)return;
        var remove=mode==LineEraseMode.Connected?new HashSet<int>{hit}:new HashSet<int>(hits.Keys);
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
            if(!singleHit){
                bool NearGesture(InkPoint sample){
                    var p=Position(sample);
                    for(int g=0;g<gesture.Count;g++){
                        var a=gesture[g];var b=gesture[Math.Min(g+1,gesture.Count-1)];
                        if(DistanceToSegment(p,Position(a),Position(b))<=sample.Radius+Math.Max(a.Radius,b.Radius))return true;
                    }
                    return false;
                }
                var removed=new bool[samples.Count];
                for(int k=0;k<samples.Count;k++)removed[k]=NearGesture(samples[k]);
                for(int k=0;k<samples.Count;k++){
                    if(!removed[k])continue;
                    int startCut=k,endCut=k;
                    while(startCut>0&&!AtOther(samples[startCut-1]))startCut--;
                    while(endCut+1<samples.Count&&!AtOther(samples[endCut+1]))endCut++;
                    for(int j=startCut;j<=endCut;j++)removed[j]=true;
                    k=endCut;
                }
                bool firstFragment=true;
                for(int k=0;k<samples.Count;){
                    if(removed[k]){k++;continue;}
                    int start=k;
                    while(k<samples.Count&&!removed[k])k++;
                    int end=k-1;
                    if(end>start){
                        after.Add(PreservedLineFragment(line,at[start],at[end],firstFragment?line.Id:newId?.Invoke()));
                        firstFragment=false;
                    }
                }
                continue;
            }
            int nearest=0;float best=float.MaxValue;
            for(int k=0;k<samples.Count;k++)
            {
                float d=Vector2.DistanceSquared(hits.TryGetValue(i,out var target)?target:point,Position(samples[k]));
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

    // Keep the original input samples inside each surviving interval. The dense
    // samples above are for intersection detection only, never for painting.
    private static VectorShape PreservedLineFragment(VectorShape line,double start,double end,Guid? id)
    {
        var source=line.Points;
        InkPoint Boundary(double index){
            int left=Math.Clamp((int)Math.Floor(index),0,source.Count-1);
            if(left==source.Count-1 || index==left)return source[left];
            float t=(float)(index-left);
            var a=source[left];var b=source[left+1];
            return Interpolate(a,b,t) with {
                SampleClock=b.SampleClock>0?1+(int)Math.Round((b.SampleClock-1)*t):0,
                PaperDensity=a.PaperDensity+(b.PaperDensity-a.PaperDensity)*t
            };
        }
        if(start>=end)return new(line.Style,new[]{Boundary(start)},null,id);
        var points=new List<InkPoint>{Boundary(start)};
        for(int i=(int)Math.Floor(start)+1;i<end;i++)points.Add(source[i]);
        points.Add(Boundary(end));
        if(start!=Math.Floor(start)){
            int next=(int)Math.Floor(start)+1;
            if(next<source.Count&&points.Count>1&&source[next].SampleClock>0){
                var p=points[1];
                points[1]=p with {SampleClock=1+(int)Math.Round((source[next].SampleClock-1)*(next-start))};
            }
        }
        if(line.Nodes!=null)return Fragment(line,points,start,end,id);
        return new(line.Style,points,null,id);
    }
}

