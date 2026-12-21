using System;
using System.Numerics;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    // End caps extend one radius along the tangent; sides follow pressure linearly.
    private void DirectionSquare(float x,float y,float r,float ex,float ey,float er){
        Vector2 start=new(x,y),end=new(ex,ey);
        var tangent=end-start;
        tangent=tangent.LengthSquared()<.000001f?Vector2.UnitX:Vector2.Normalize(tangent);
        var normal=new Vector2(-tangent.Y,tangent.X);
        Span<Vector2> v=stackalloc Vector2[]{
            start-(tangent+normal)*r,start-normal*r,end-normal*er,end+(tangent-normal)*er,
            end+(tangent+normal)*er,end+normal*er,start+normal*r,start+(normal-tangent)*r};
        float minY=v[0].Y,maxY=minY;
        foreach(var a in v){minY=Math.Min(minY,a.Y);maxY=Math.Max(maxY,a.Y);}
        int last=Math.Min(Height,(int)MathF.Ceiling(maxY-.5f));
        for(int row=Math.Max(0,(int)MathF.Ceiling(minY-.5f));row<last;row++){
            float cy=row+.5f,lo=float.PositiveInfinity,hi=float.NegativeInfinity;
            for(int i=0;i<8;i++){
                var a=v[i];var b=v[(i+1)%8];
                if((a.Y>cy)==(b.Y>cy))continue;
                float at=a.X+(b.X-a.X)*((cy-a.Y)/(b.Y-a.Y));
                lo=Math.Min(lo,at);hi=Math.Max(hi,at);
            }
            if(hi<=lo)continue;
            int l=Math.Max(0,(int)MathF.Ceiling(lo-.5f)),h=Math.Min(Width,(int)MathF.Ceiling(hi-.5f));
            if(l<h)WriteRow(row,l,h,Tip.DirectionSquare);
        }
    }
}
