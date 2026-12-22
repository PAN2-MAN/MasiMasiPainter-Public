using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    // The live stroke has not entered history yet. Restore only its changed tiles.
    public void RewindLiveRaster(){
        if(IsVector||before==null)throw new InvalidOperationException("no_live_raster");
        foreach(var (key,data) in before){
            if(ReferenceEquals(data,EmptyTile))Pixels.Remove(key);else Pixels[key]=data;
            Dirty.Add(key);
        }
        Paths.RemoveRange(before.PathCount,Paths.Count-before.PathCount);
        before=null;
    }
}

public sealed class HeldGeometry
{
    public readonly string Kind;
    private readonly InkPoint[] result;
    private readonly float[] progress;
    private static Vector2 Position(InkPoint p)=>new(p.X,p.Y);
    private static InkPoint At(InkPoint p,Vector2 v)=>p with{X=v.X,Y=v.Y};
    public InkPoint[] Offset(float dx,float dy){
        var data=new InkPoint[result.Length];
        for(int i=0;i<data.Length;i++)data[i]=At(result[i],Position(result[i])+new Vector2(dx,dy)*(Kind=="line"?progress[i]:1));
        return data;
    }
    public HeldGeometry(List<InkPoint> points,float strength){
        int n=points.Count;
        if(n<2)throw new ArgumentException();
        result=points.ToArray();progress=new float[n];
        Vector2 first=Position(points[0]),last=Position(points[^1]),lo=first,hi=first;
        float direction=0,error=0;
        for(int i=1;i<n;i++){
            var p=Position(points[i]);var a=Position(points[i-1]);
            lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);
            progress[i]=progress[i-1]+Vector2.Distance(a,p);
            direction+=Cross(a-first,p-first);
            error=Math.Max(error,Math.Abs(Cross(p-first,last-first)));
        }
        float length=progress[^1],span=(hi-lo).Length(),chord=(last-first).Length();
        if(length<=0)throw new ArgumentException();
        for(int i=0;i<n;i++)progress[i]/=length;
        if(chord>span*.6f&&error<chord*span*.08f&&length<chord*1.2f){
            Kind="line";
            for(int i=0;i<n;i++)result[i]=At(points[i],Vector2.Lerp(first,last,progress[i]));
            return;
        }
        var center=(hi+lo)/2;var radius=(hi-lo)/2;
        float edge=0,oval=0;
        if(chord<=span*.2f&&Math.Min(radius.X,radius.Y)>=1.5f){
            foreach(var pt in points){
                var d=Vector2.Abs(Position(pt)-center);
                edge+=Math.Min(radius.X-d.X,radius.Y-d.Y);
                oval+=Math.Abs((d/radius).Length()-1);
            }
            float sum=radius.X+radius.Y,perimeter=4*sum;
            float ellipse=MathF.PI*(3*sum-MathF.Sqrt((sum+2*radius.X)*(sum+2*radius.Y)));
            int index=1;
            InkPoint Sample(float t,Vector2 pos){
                while(index<n-1&&progress[index]<t)index++;
                var a=points[index-1];var b=points[index];
                float r=Math.Clamp((t-progress[index-1])/Math.Max(1e-7f,progress[index]-progress[index-1]),0,1);
                return new(pos.X,pos.Y,a.Radius+(b.Radius-a.Radius)*r,a.Pressure+(b.Pressure-a.Pressure)*r)
                    {MarkerRoll=StampPath.MixRoll(a.MarkerRoll,b.MarkerRoll,r),PaperDensity=a.PaperDensity+(b.PaperDensity-a.PaperDensity)*r,ResponseAlpha=a.ResponseAlpha+(b.ResponseAlpha-a.ResponseAlpha)*r};
            }
            if(edge/n<span*.025f&&length>perimeter*.75f&&length<perimeter*1.3f){
                Kind="rectangle";
                Vector2[] corners={lo,new(hi.X,lo.Y),hi,new(lo.X,hi.Y)};
                int start=0;
                for(int i=1;i<4;i++)if(Vector2.Distance(first,corners[i])<Vector2.Distance(first,corners[start]))start=i;
                var path=new List<InkPoint>();float traveled=0;
                for(int i=0;i<4;i++){
                    var a=corners[(start+i)%4];var b=corners[(start+i+1)%4];
                    float size=Vector2.Distance(a,b);int steps=(int)Math.Ceiling(size/4);
                    for(int j=0;j<steps;j++){
                        float t=(float)j/steps;
                        path.Add(Sample((traveled+t*size)/perimeter,Vector2.Lerp(a,b,t)));
                    }
                    traveled+=size;
                }
                path.Add(Sample(1,corners[start]));result=path.ToArray();return;
            }
            if(oval/n<.1f&&length>ellipse*.75f&&length<ellipse*1.3f){
                Kind=radius.X/radius.Y is >.85f and <1.18f?"circle":"ellipse";
                if(Kind=="circle")radius=new(sum/2);
                int steps=Math.Clamp((int)Math.Ceiling(Math.PI*sum),48,2048);
                result=new InkPoint[steps+1];
                var offset=(first-center)/radius;
                float angle=MathF.Atan2(offset.Y,offset.X);
                for(int i=0;i<=steps;i++){
                    float t=(float)i/steps,a=angle+(direction<0?-1:1)*MathF.Tau*t;
                    result[i]=Sample(t,i==steps?Position(result[0]):center+radius*new Vector2(MathF.Cos(a),MathF.Sin(a)));
                }
                return;
            }
        }
        Kind="smooth";
        for(int pass=0;pass<3;pass++){
            var src=(InkPoint[])result.Clone();
            for(int i=1;i<n-1;i++){
                var p=Position(src[i]);var u=p-Position(src[i-1]);var v=Position(src[i+1])-p;
                if(Vector2.Dot(u,v)<.45f*u.Length()*v.Length())continue;
                var delta=(v-u)*(.5f*strength);
                float max=Math.Max(.2f,Math.Min(u.Length(),v.Length())*.35f);
                if(delta.Length()>max)delta=Vector2.Normalize(delta)*max;
                result[i]=At(src[i],p+delta);
            }
        }
        if(chord<Math.Max(3,length*.025f)){
            result[0]=At(result[0],(first+last)/2);result[^1]=At(result[^1],(first+last)/2);
        }
    }
    private static float Cross(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
}
