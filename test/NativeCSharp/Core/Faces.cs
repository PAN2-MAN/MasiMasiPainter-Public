using System;
using System.Collections.Generic;
using System.Numerics;

namespace MasiMasiPainter.Core;

// Split centerlines at intersections and walk the directed edges of each face.
internal sealed class Faces
{
    private sealed class Edge(Vector2 a,Vector2 b)
    {
        public readonly Vector2 A=a,B=b;
        public readonly List<Vector2> Cuts=new(){a,b};
    }
    private readonly List<Edge> edges=new();
    private readonly Dictionary<(int,int),List<int>> grid=new();
    private static float Cross(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
    private static Vector2 Snap(Vector2 a)=>new(MathF.Round(a.X*100)/100,MathF.Round(a.Y*100)/100);

    public void Add(Vector2 a,Vector2 b)
    {
        a=Snap(a); b=Snap(b);
        if(a==b)return;
        var edge=new Edge(a,b);
        var checkedIds=new HashSet<int>();
        var lo=Vector2.Min(a,b);var hi=Vector2.Max(a,b);
        for(int x=(int)lo.X/128;x<=(int)hi.X/128;x++)
        for(int y=(int)lo.Y/128;y<=(int)hi.Y/128;y++)
        {
            if(!grid.TryGetValue((x,y),out var cell))grid[(x,y)]=cell=new();
            foreach(int id in cell)
            {
                if(!checkedIds.Add(id))continue;
                var other=edges[id];
                var r=b-a;var s=other.B-other.A;var d=other.A-a;
                float det=Cross(r,s);
                if(det==0)
                {
                    if(Cross(d,r)!=0)continue;
                    void Cut(Edge e,Vector2 p)
                    {
                        if(Vector2.Dot(p-e.A,p-e.B)<=0)e.Cuts.Add(p);
                    }
                    Cut(edge,other.A);Cut(edge,other.B);Cut(other,a);Cut(other,b);
                    continue;
                }
                float t=Cross(d,s)/det,u=Cross(d,r)/det;
                if(t<0||t>1||u<0||u>1)continue;
                var hit=Snap(a+r*t);
                edge.Cuts.Add(hit);other.Cuts.Add(hit);
            }
            cell.Add(edges.Count);
        }
        edges.Add(edge);
    }
    internal static bool Contains(List<Vector2> ring,Vector2 p)
    {
        bool inside=false;
        var a=ring[^1];
        foreach(var b in ring)
        {
            if((a.Y>p.Y)!=(b.Y>p.Y) && p.X<a.X+(p.Y-a.Y)*(b.X-a.X)/(b.Y-a.Y))inside=!inside;
            a=b;
        }
        return inside;
    }

    private Dictionary<Vector2,List<Vector2>> Graph()
    {
        var graph=new Dictionary<Vector2,List<Vector2>>();
        void Link(Vector2 a,Vector2 b)
        {
            if(!graph.TryGetValue(a,out var list))graph[a]=list=new();
            if(!list.Contains(b))list.Add(b);
        }
        foreach(var e in edges)
        {
            e.Cuts.Sort((p,q)=>Vector2.DistanceSquared(e.A,p).CompareTo(Vector2.DistanceSquared(e.A,q)));
            var a=e.A;
            foreach(var b in e.Cuts)
            {
                if(a==b)continue;
                Link(a,b);Link(b,a);a=b;
            }
        }
        foreach(var (v,list) in graph)
            list.Sort((p,q)=>MathF.Atan2(p.Y-v.Y,p.X-v.X).CompareTo(MathF.Atan2(q.Y-v.Y,q.X-v.X)));
        return graph;
    }

    // Keep only edges separating the retained material from empty space.
    public List<List<Vector2>> Boundaries(Func<Vector2,bool> keep)
    {
        var graph=Graph();
        var edgesLeft=new HashSet<(Vector2,Vector2)>();
        foreach(var (a,neighbors) in graph)
        foreach(var b in neighbors)
        {
            if(a.X>b.X || a.X==b.X && a.Y>b.Y)continue;
            var m=(a+b)*.5f;
            var normal=Vector2.Normalize(new Vector2(a.Y-b.Y,b.X-a.X))*.012f;
            bool left=keep(m+normal),right=keep(m-normal);
            if(left!=right)edgesLeft.Add(left?(a,b):(b,a));
        }
        var result=new List<List<Vector2>>();
        while(edgesLeft.Count>0)
        {
            using var it=edgesLeft.GetEnumerator();it.MoveNext();
            var (a,b)=it.Current;var ring=new List<Vector2>();
            while(true)
            {
                ring.Add(a);edgesLeft.Remove((a,b));
                if(b==ring[0])break;
                var exits=graph[b];int start=exits.IndexOf(a),k=1;
                while(k<=exits.Count && !edgesLeft.Contains((b,exits[(start+exits.Count-k)%exits.Count])))k++;
                if(k>exits.Count)throw new InvalidOperationException("切断輪郭を閉じられません");
                (a,b)=(b,exits[(start+exits.Count-k)%exits.Count]);
            }
            if(ring.Count>=3)result.Add(ring);
        }
        return result;
    }

    public List<List<Vector2>> Contours(Vector2 seed)
    {
        var graph=Graph();
        var visited=new HashSet<(Vector2,Vector2)>();
        var holes=new List<List<Vector2>>();
        List<Vector2>? face=null;
        double best=double.MaxValue;
        foreach(var (start,list) in graph)
        foreach(var next in list)
        {
            if(visited.Contains((start,next)))continue;
            var ring=new List<Vector2>();
            double area=0;
            var a=start;var b=next;
            while(visited.Add((a,b)))
            {
                area+=(double)a.X*b.Y-(double)a.Y*b.X;
                ring.Add(a);
                var exits=graph[b];
                (a,b)=(b,exits[(exits.IndexOf(a)+exits.Count-1)%exits.Count]);
            }
            if(area<-.001 && !Contains(ring,seed))holes.Add(ring);
            if(area>.001 && area<best && Contains(ring,seed)){best=area;face=ring;}
        }
        if(face==null)return new();
        holes.RemoveAll(h=>!Contains(face,h[0])||face.Contains(h[0]));
        var contours=new List<List<Vector2>>{face};
        foreach(var h in holes)if(!holes.Exists(o=>o!=h && Contains(o,h[0])))contours.Add(h);
        return contours;
    }
    public IEnumerable<(int left,int end,int row)> Region(Vector2 seed)=>Scan(Contours(seed));
    public static IEnumerable<(int left,int end,int row)> Scan(List<List<Vector2>> contours)
    {
        var rows=new List<float>[Paper.Limit];
        foreach(var ring in contours)
        {
            var a=ring[^1];
            foreach(var b in ring)
            {
                int from=Math.Max(0,(int)MathF.Ceiling(Math.Min(a.Y,b.Y)-.5f));
                int end=Math.Min(Paper.Limit,(int)MathF.Ceiling(Math.Max(a.Y,b.Y)-.5f));
                for(int y=from;y<end;y++)
                    (rows[y]??=new()).Add(a.X+(y+.5f-a.Y)*(b.X-a.X)/(b.Y-a.Y));
                a=b;
            }
        }
        for(int y=0;y<rows.Length;y++)
        {
            var xs=rows[y];
            if(xs==null)continue;
            xs.Sort();
            for(int i=1;i<xs.Count;i+=2)
                yield return (Math.Max(0,(int)MathF.Ceiling(xs[i-1]-.5f)),Math.Min(Paper.Limit,(int)MathF.Ceiling(xs[i]-.5f)),y);
        }
    }
}
