using System;
namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    private float[] aaLeft=Array.Empty<float>(),aaRight=Array.Empty<float>();
    private void ResetCoverage(int top,int bottom){
        if(aaLeft.Length==0){aaLeft=new float[Limit*4];aaRight=new float[Limit*4];}
        Array.Fill(aaLeft,float.PositiveInfinity,top*4,(bottom-top+1)*4);
        Array.Fill(aaRight,float.NegativeInfinity,top*4,(bottom-top+1)*4);
    }
    private void Cover(int sub,float lo,float hi){
        aaLeft[sub]=Math.Min(aaLeft[sub],lo);aaRight[sub]=Math.Max(aaRight[sub],hi);
    }
    private void WriteCoverage(int top,int bottom,Tip tip){
        for(int y=top;y<=bottom;y++){
            float lo=float.PositiveInfinity,hi=float.NegativeInfinity,fullLo=float.NegativeInfinity,fullHi=float.PositiveInfinity;
            for(int j=0;j<4;j++){
                int k=y*4+j;lo=Math.Min(lo,aaLeft[k]);hi=Math.Max(hi,aaRight[k]);
                fullLo=Math.Max(fullLo,aaLeft[k]);fullHi=Math.Min(fullHi,aaRight[k]);
            }
            if(!float.IsFinite(lo)||!float.IsFinite(hi)||hi<lo)continue;
            int start=Math.Max(0,(int)MathF.Ceiling(lo-.875f)),end=Math.Min(Width,(int)MathF.Floor(hi-.125f)+1);
            int interiorStart=float.IsFinite(fullLo)?Math.Clamp((int)MathF.Ceiling(fullLo-.125f),start,Math.Max(start,end)):end;
            int interiorEnd=float.IsFinite(fullHi)?Math.Clamp((int)MathF.Floor(fullHi-.875f)+1,interiorStart,Math.Max(interiorStart,end)):interiorStart;
            void Edge(int x){
                int coverage=0;
                for(int j=0;j<4;j++)for(int i=0;i<4;i++){
                    float sx=x+(i+.5f)/4;int k=y*4+j;
                    if(sx>=aaLeft[k]&&sx<=aaRight[k])coverage++;
                }
                if(coverage==0)return;
                int saved=opacity;opacity=(saved*coverage+8)/16;
                if(opacity>0)WriteRow(y,x,x+1,tip);
                opacity=saved;
            }
            for(int x=start;x<interiorStart;x++)Edge(x);
            if(interiorStart<interiorEnd)WriteRow(y,interiorStart,interiorEnd,tip);
            for(int x=interiorEnd;x<end;x++)Edge(x);
        }
    }
    private void AntialiasedSegment(float x,float y,float r,float ex,float ey,float er,Tip tip){
        float max=Math.Max(r,er);
        int top=Math.Max(0,(int)MathF.Floor(Math.Min(y,ey)-max-1));
        int bottom=Math.Min(Height-1,(int)MathF.Ceiling(Math.Max(y,ey)+max+1));
        if(top>bottom)return;
        ResetCoverage(top,bottom);
        float dx=ex-x,dy=ey-y;
        int steps=Math.Max(1,(int)MathF.Ceiling(MathF.Sqrt(dx*dx+dy*dy)/Math.Max(.5f,MathF.Sqrt(Math.Min(r,er)*.25f))));
        for(int i=0;i<=steps;i++){
            float t=(float)i/steps,cx=x+dx*t,cy=y+dy*t,rx=Math.Max(.72f,r+(er-r)*t);
            float ry=tip==Tip.Marker?Math.Max(.72f,rx*.28f):rx;
            int a=Math.Max(top*4,(int)MathF.Ceiling((cy-ry)*4-.5f));
            int b=Math.Min(bottom*4+3,(int)MathF.Floor((cy+ry)*4-.5f));
            for(int k=a;k<=b;k++){
                float v=((k+.5f)/4-cy)/ry;
                float w=tip==Tip.Square?rx:rx*MathF.Sqrt(Math.Max(0,1-v*v));
                Cover(k,cx-w,cx+w);
            }
        }
        WriteCoverage(top,bottom,tip);
    }
    private void AntialiasedEllipse(float x,float y,float rx,float ry,float angle){
        float c=MathF.Cos(angle),s=MathF.Sin(angle),extent=MathF.Sqrt(rx*rx*s*s+ry*ry*c*c);
        int top=Math.Max(0,(int)MathF.Floor(y-extent-1)),bottom=Math.Min(Height-1,(int)MathF.Ceiling(y+extent+1));
        if(top>bottom)return;
        ResetCoverage(top,bottom);
        float a=c*c/(rx*rx)+s*s/(ry*ry),b=2*c*s*(1/(rx*rx)-1/(ry*ry)),d=s*s/(rx*rx)+c*c/(ry*ry);
        for(int k=top*4;k<=bottom*4+3;k++){
            float v=(k+.5f)/4-y,disc=b*b*v*v-4*a*(d*v*v-1);
            if(disc<0)continue;
            float root=MathF.Sqrt(disc);
            Cover(k,x+(-b*v-root)/(2*a),x+(-b*v+root)/(2*a));
        }
        WriteCoverage(top,bottom,Tip.Round);
    }
}

