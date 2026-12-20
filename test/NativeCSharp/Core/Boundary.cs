using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public sealed class InkPath : List<Vector2>
    {
        public readonly List<float> Radii=new();
        public float Radius(int i)=>i<Radii.Count?Radii[i]:.5f;
    }
    public readonly List<InkPath> Paths=new();
    private readonly record struct Sample(Vector2 Point,float Radius);


    // Sample the original centerline against surviving ink. Keep erased sections
    // only when bounded by ink and within the selected distance.
    private HashSet<int> Boundary(int gap,Faces? faces,IReadOnlyList<Paper>? layers,List<(int key,Vector2 point,float radius)> patches)
    {
        var wall=new HashSet<int>();
        var ends=new List<Sample>();
        var missing=new List<(int key,Vector2 point,float radius)>();
        foreach(var layer in layers??new[]{this})
        foreach(var path in layer.Paths)
        {
            if(path.Count<2)continue;
            missing.Clear();
            bool anchored=false;
            int previous=-1;
            float length=0;
            for(int i=1;i<path.Count;i++)
            {
                var a=path[i-1];var b=path[i];
                int steps=Math.Max(1,(int)Math.Ceiling(Vector2.Distance(a,b)*2));
                for(int j=0;j<=steps;j++)
                {
                    var p=Vector2.Lerp(a,b,(float)j/steps);
                    int x=(int)MathF.Floor(p.X),y=(int)MathF.Floor(p.Y);
                    if((uint)x>=Width || (uint)y>=Height){anchored=false;missing.Clear();length=0;previous=-1;continue;}
                    int k=y*Limit+x;
                    float radius=path.Radius(i-1)+(path.Radius(i)-path.Radius(i-1))*j/steps;
                    if(k==previous)
                    {
                        if(missing.Count>0)missing.Add((k,p,radius));
                        continue;
                    }
                    bool diagonal=previous>=0 && previous/Limit!=y && previous%Limit!=x;
                    previous=k;
                    if(layer.At(x,y)==0)
                    {
                        if(anchored){missing.Add((k,p,radius));length+=diagonal?1.414214f:1;}
                        continue;
                    }
                    
                    if(anchored && length<=gap && missing.Count>0)
                    {
                        foreach(var m in missing)wall.Add(m.key);
                        patches.AddRange(missing);
                    }
                    anchored=true;missing.Clear();length=0;
                }
            }
            foreach(int index in new[]{0,path.Count-1}) {
                var p=path[index];int next=index==0?1:index-1;
                var toward=path[next]-p;float lengthToNext=toward.Length();
                // Distance-sampled brushes may end a fraction of a stamp before
                // the final input point. Locate the nearest actual ink center.
                float reach=Math.Min(lengthToNext,Math.Max(4,path.Radius(index)*2));
                for(float d=0;d<=reach;d+=.5f){
                    var q=lengthToNext>.001f?p+toward*(d/lengthToNext):p;
                    if(q.X>=0 && q.Y>=0 && q.X<Width && q.Y<Height && layer.At((int)q.X,(int)q.Y)!=0){
                        ends.Add(new(q,path.Radius(index)));break;
                    }
                }
            }
        }
        if(gap>0)foreach(var a in ends)
        {
            float best=gap+.001f;
            var b=a;
            foreach(var candidate in ends)
            {
                float d=Vector2.Distance(a.Point,candidate.Point);
                if(d>.01f && d<best){best=d;b=candidate;}
            }
            if(b==a)continue;
            faces?.Add(a.Point,b.Point);
            int steps=(int)Math.Ceiling(best*2);
            for(int j=0;j<=steps;j++)
            {
                float t=(float)j/steps;
                var p=Vector2.Lerp(a.Point,b.Point,t);
                int key=(int)p.Y*Limit+(int)p.X;
                wall.Add(key);
                patches.Add((key,p,a.Radius+(b.Radius-a.Radius)*t));
            }
        }
        if(faces!=null)
        {
            faces.Add(new(0,0),new(Width,0));faces.Add(new(Width,0),new(Width,Height));
            faces.Add(new(Width,Height),new(0,Height));faces.Add(new(0,Height),new(0,0));
            foreach(var layer in layers??new[]{this})
            foreach(var path in layer.Paths)
            for(int i=1;i<path.Count;i++)
            {
                var a=path[i-1];var b=path[i];
                int steps=Math.Max(1,(int)Math.Ceiling(Vector2.Distance(a,b)*2));
                Vector2? start=null;
                for(int j=0;j<=steps;j++)
                {
                    var point=Vector2.Lerp(a,b,(float)j/steps);
                    int x=(int)MathF.Floor(point.X),y=(int)MathF.Floor(point.Y);
                    bool ink=(uint)x<Width && (uint)y<Height && (layer.At(x,y)!=0 || wall.Contains(y*Limit+x));
                    if(ink)start??=point;
                    if(start.HasValue && (!ink || j==steps))
                    {
                        faces.Add(start.Value,ink?point:Vector2.Lerp(a,b,(j-.5f)/steps));
                        start=null;
                    }
                }
            }
        }
        return wall;
    }
}


