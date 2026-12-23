using System;
using System.Collections.Generic;

namespace MasiMasiPainter.Core;

public readonly record struct InkPoint(float X,float Y,float Radius,float Pressure){
    public int SampleClock {get;init;}
    public float ResponseAlpha {get;init;}=1;
    public float MarkerRoll {get;init;}
    public float PaperDensity {get;init;}
}
public readonly record struct RoundPenSettings(float MinimumPercent,bool PressureAlpha,int Ooze,int Lines,float Spacing,bool ClockV2=false,bool Mapped=false,float TimeSpacing=100);
public readonly record struct InkStyle(uint Color,byte Alpha,Tip Tip,float Width,float Angle,RoundPenSettings Pen=default,float SquareSpacing=25,bool SquarePressureAlpha=false,bool ResponseMapped=false);

// Immutable geometry: history can safely share untouched objects and their points.
public sealed class VectorShape
{
    public bool BezierClosed { get; internal init; }
    public IReadOnlyList<BezierNode>? Nodes { get; internal init; }
    public Guid Id { get; }
    public InkStyle Style { get; }
    public IReadOnlyList<InkPoint> Points { get; }
    public IReadOnlyList<int> Rings { get; }
    public bool IsFill => Rings.Count!=0;
    public VectorShape(InkStyle style,IEnumerable<InkPoint> points,int[]? rings=null,Guid? id=null)
    {
        Id=id??Guid.NewGuid();
        Style=style;
        Points=Array.AsReadOnly(new List<InkPoint>(points).ToArray());
        Rings=Array.AsReadOnly(rings==null?Array.Empty<int>():(int[])rings.Clone());
        if(Points.Count==0 || style.Tip==Tip.Eraser)throw new ArgumentException("Invalid vector shape");
        int remaining=Points.Count;
        foreach(int n in Rings)
        {
            if(n<3 || n>remaining)throw new ArgumentException("Invalid contour");
            remaining-=n;
        }
        if(IsFill && remaining!=0)throw new ArgumentException("Incomplete contours");
    }
}

public sealed partial class Paper
{
    public bool IsVector { get; }
    public int Width {get;}
    public int Height {get;}
    public Paper(bool vector=false,int width=Size,int height=Size)
    {
        if(width<1 || height<1 || width>Limit || height>Limit)throw new ArgumentOutOfRangeException();
        Width=width;Height=height;
        IsVector=vector;
        Shapes=shapes.AsReadOnly();
    }
    private readonly List<VectorShape> shapes=new();
    public IReadOnlyList<VectorShape> Shapes { get; }
    private readonly record struct Edit(int Index,VectorShape? Old,VectorShape? Next,
        VectorShape[]? Before=null,VectorShape[]? After=null);

    private List<InkPoint>? draft;
    private InkStyle style;
    private StampPath? sampler;
    private RoundPenPath? roundPen;

    public void StartVector(InkStyle brush)
    {
        if(!IsVector || draft!=null || brush.Tip==Tip.Eraser)throw new InvalidOperationException();
        draft=new();
        StartPaint(brush);
    }
    private void StartPaint(InkStyle brush)
    {
        style=brush;
        Begin(brush.Color,brush.Alpha);
        sampler=brush.Tip is Tip.Square or Tip.FixedSquare or Tip.Marker or Tip.MarkerPressure ? new StampPath(this,brush.Tip,brush.Width,brush.Angle,1,brush.SquareSpacing,brush.SquarePressureAlpha):null;
        roundPen=brush.Tip==Tip.MediRound?new RoundPenPath(this,brush.Width,brush.Pen):null;
        Paths.Add(new());
    }
    public void ExtendVector(InkPoint point)
    {
        var line=draft??throw new InvalidOperationException();
        PaintPoint(point);
        line.Add(point);
    }
    private void PaintPoint(InkPoint p)
    {
        var path=Paths[^1];
        if(style.ResponseMapped && roundPen==null){
            if(path.Count==0){
                ResponseOpacity(p.ResponseAlpha);
                if(sampler!=null)sampler.Start(p.X,p.Y,p.Radius,p.Pressure,p.MarkerRoll);
                else Line(p.X,p.Y,p.Radius,p.X,p.Y,p.Radius,style.Tip);
            }else{
                var a=path[^1];float r=path.Radii[^1];
                float distance=System.Numerics.Vector2.Distance(a,new(p.X,p.Y));
                float change=Math.Abs(p.ResponseAlpha-vectorResponseAlpha);
                // Constant opacity needs no subdivision. For a gradient, keep
                // both spatial and opacity changes bounded without stamping
                // hundreds of overlapping large brush regions.
                int steps=change<.0001f?1:Math.Clamp(Math.Max(
                    (int)MathF.Ceiling(distance/Math.Max(4,Math.Min(r,p.Radius)*.25f)),
                    (int)MathF.Ceiling(change*32)),1,128);
                for(int i=1;i<=steps;i++){
                    float t=(float)i/steps;
                    float x=a.X+(p.X-a.X)*t,y=a.Y+(p.Y-a.Y)*t,rad=r+(p.Radius-r)*t;
                    float oldAlpha=vectorResponseAlpha;
                    ResponseOpacity(oldAlpha+(p.ResponseAlpha-oldAlpha)*t);
                    if(sampler!=null)sampler.Move(vectorSampleX,vectorSampleY,vectorSampleRadius,x,y,rad,
                        vectorSamplePressure+(p.Pressure-vectorSamplePressure)*t,
                        StampPath.MixRoll(vectorRoll,p.MarkerRoll,t));
                    else Line(vectorSampleX,vectorSampleY,vectorSampleRadius,x,y,rad,style.Tip);
                    vectorSampleX=x;vectorSampleY=y;vectorSampleRadius=rad;
                }
            }
            vectorSampleX=p.X;vectorSampleY=p.Y;vectorSampleRadius=p.Radius;
            vectorRoll=p.MarkerRoll;vectorSamplePressure=p.Pressure;vectorResponseAlpha=p.ResponseAlpha;
            ResponseOpacity(1);
            path.Add(new(p.X,p.Y));path.Radii.Add(p.Radius);return;
        }
        if(roundPen!=null)roundPen.Add(p.X,p.Y,p.Pressure,p.SampleClock,p.Radius);
        else if(path.Count==0)
        {
            if(sampler!=null)sampler.Start(p.X,p.Y,p.Radius,p.Pressure,p.MarkerRoll);
            else Line(p.X,p.Y,p.Radius,p.X,p.Y,p.Radius,style.Tip);
        }
        else
        {
            var a=path[^1];float r=path.Radii[^1];
            if(sampler!=null)sampler.Move(a.X,a.Y,r,p.X,p.Y,p.Radius,p.Pressure,p.MarkerRoll);
            else Line(a.X,a.Y,r,p.X,p.Y,p.Radius,style.Tip);
        }
        path.Add(new(p.X,p.Y));path.Radii.Add(p.Radius);
    }
    private float vectorRoll,vectorSampleX,vectorSampleY,vectorSampleRadius,vectorSamplePressure,vectorResponseAlpha;
    internal bool HasDraft=>draft!=null;
    public void FinishVector()=>FinishVector(null);
    internal void FinishVector(Guid[]? replayIds)
    {
        if(draft==null)return;
        roundPen?.FinishDot();End();
        if(draft.Count>0 && style.Alpha>0)
        {
            var shape=new VectorShape(style,draft,id:replayIds?[0]);
            if(Symmetry!=SymmetryMode.Off)AppendSymmetry(shape,replayIds);
            else {RecordVector(new(shapes.Count,null,shape));shapes.Add(shape);}
        }
        draft=null;sampler=null;roundPen=null;
    }
    // Append, replace or remove a single object in paint order.
    public void SetShape(int index,VectorShape? next)
    {
        if(!IsVector || draft!=null)throw new InvalidOperationException();
        var old=index==shapes.Count?null:shapes[index];
        if(old==next)return;
        if(next!=null && shapes.Exists(s=>s!=old && s.Id==next.Id))throw new ArgumentException("Duplicate ID");
        var edit=new Edit(index,old,next);
        ApplyEdit(edit,true);RecordVector(edit);
    }
    private void ApplyEdit(Edit e,bool forward)
    {
        if(e.Before!=null)
        {
            shapes.Clear();shapes.AddRange((forward?e.After:e.Before)!);Rebuild();return;
        }
        var next=forward?e.Next:e.Old;
        if((forward?e.Old:e.Next)!=null)shapes.RemoveAt(e.Index);
        if(next!=null)shapes.Insert(e.Index,next);
        Rebuild();
    }
    partial void BeforeVectorRebuild();
    public void Rebuild()
    {
        if(!IsVector || draft!=null)throw new InvalidOperationException();
        BeforeVectorRebuild();
        Dirty.UnionWith(Pixels.Keys);Pixels.Clear();Paths.Clear();
        foreach(var s in shapes)
        {
            if(s.IsFill)
            {
                Begin(s.Style.Color,s.Style.Alpha);
                PaintRings(s);
            }
            else
            {
                StartPaint(s.Style);
                foreach(var p in s.Points)PaintPoint(p);
            }
            roundPen?.FinishDot();End();sampler=null;roundPen=null;
        }
    }
    // Even-odd coverage at pixel centers, independent of hole winding.
    private void PaintRings(VectorShape s,Action<int,int,int>? spans=null,bool nonZero=false)
    {
        // Rebuild owns fresh pixels. Opaque spans need no per-stroke blending snapshot.
        const int stride=(Limit+Tile-1)/Tile;
        var tiles=opacity==255 && IsVector ? new uint[stride*stride][] : null;
        void SpanRow(int y,int start,int end){
            if(start>=end)return; if(spans!=null){spans(y,start,end);return;}
            if(tiles==null){WriteRow(y,start,end,Tip.Round);return;}
            while(start<end){
                int xTile=start/Tile,yTile=y/Tile;
                ref var tile=ref tiles[yTile*stride+xTile];
                if(tile==null){
                    var key=(xTile,yTile);
                    if(!Pixels.TryGetValue(key,out tile))Pixels[key]=tile=new uint[Tile*Tile];
                    Dirty.Add(key);
                }
                int n=Math.Min(end-start,Tile-start%Tile);
                tile.AsSpan(y%Tile*Tile+start%Tile,n).Fill(rgb|0xff000000u);
                start+=n;
            }
        }
        var xs=new List<float>();
        var crossings=new List<(float x,int winding)>();
        float top=Height,bottom=0;
        foreach(var p in s.Points){top=Math.Min(top,p.Y);bottom=Math.Max(bottom,p.Y);}
        for(int y=Math.Max(0,(int)MathF.Floor(top));y<Height && y<bottom;y++)
        {
            xs.Clear();crossings.Clear();int start=0;float scan=y+.5f;
            foreach(int n in s.Rings)
            {
                var a=s.Points[start+n-1];
                for(int i=0;i<n;i++)
                {
                    var b=s.Points[start++];
                    if((a.Y>scan)!=(b.Y>scan)){
                        float x=a.X+(scan-a.Y)*(b.X-a.X)/(b.Y-a.Y);
                        if(nonZero)crossings.Add((x,b.Y>a.Y?1:-1));else xs.Add(x);
                    }
                    a=b;
                }
            }
            if(nonZero){
                crossings.Sort((a,b)=>a.x.CompareTo(b.x));
                int winding=0;float first=0;
                foreach(var hit in crossings){
                    int prior=winding;winding+=hit.winding;
                    if(prior==0&&winding!=0)first=hit.x;
                    else if(prior!=0&&winding==0)
                        SpanRow(y,Math.Max(0,(int)MathF.Ceiling(first-.5f)),Math.Min(Width,(int)MathF.Ceiling(hit.x-.5f)));
                }
                continue;
            }
            xs.Sort();
            for(int i=1;i<xs.Count;i+=2)
                SpanRow(y,Math.Max(0,(int)MathF.Ceiling(xs[i-1]-.5f)),Math.Min(Width,(int)MathF.Ceiling(xs[i]-.5f)));
        }
    }
}





