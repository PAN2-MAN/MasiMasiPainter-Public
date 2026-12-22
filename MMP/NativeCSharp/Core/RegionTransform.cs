using System;
using System.Numerics;
namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public static Vector2[] RegionGrid(Clip clip,float sx,float sy,float angle,int divisions=2){
        divisions=Math.Clamp(divisions,1,12);
        int stride=divisions+1;
        var center=new Vector2(clip.Left+clip.W*.5f,clip.Top+clip.H*.5f);
        var rotation=Matrix3x2.CreateRotation(angle*MathF.PI/180);
        var grid=new Vector2[stride*stride];
        for(int i=0;i<grid.Length;i++){
            var local=new Vector2(((i%stride)/(float)divisions-.5f)*clip.W*sx,((i/stride)/(float)divisions-.5f)*clip.H*sy);
            grid[i]=center+Vector2.Transform(local,rotation);
        }
        return grid;
    }
    public int TransformRegion(Clip clip,Vector2[] grid){
        var output=PreviewClip(clip,grid);
        return output==null?-1:PlaceRegion(output,0,0,true);
    }
    internal static Clip? FolderClip(System.Collections.Generic.List<Paper> layers,Paper folder){
        if(!folder.IsFolder)return null;
        var children=layers.FindAll(l=>!l.IsFolder&&l.FolderId==folder.GroupId);
        if(children.Count==0)return null;
        var visible=ResolveClips(RenderStack(children));
        if(visible.Count==0)return null;
        var merged=Flatten(visible,true);
        if(merged.Pixels.Count==0)return null;
        merged.SelectRegion("opaque");
        return merged.CopyRegion();
    }
    internal Clip? PreviewClip(Clip clip,Vector2[] grid,bool smooth=true){
        int stride=(int)Math.Sqrt(grid.Length),divisions=stride-1;
        if(divisions<1||divisions>12||stride*stride!=grid.Length||AlphaLock||Region==null||Locked||!Visible||IsFolder||IsVector)return null;
        float x0=Width,y0=Height,x1=0,y1=0;
        foreach(var p in grid){
            if(!float.IsFinite(p.X)||!float.IsFinite(p.Y))return null;
            x0=Math.Min(p.X,x0);y0=Math.Min(p.Y,y0);x1=Math.Max(p.X,x1);y1=Math.Max(p.Y,y1);
        }
        int l=Math.Max(0,(int)MathF.Floor(x0)),t=Math.Max(0,(int)MathF.Floor(y0));
        int w=Math.Min(Width,(int)MathF.Ceiling(x1))-l,h=Math.Min(Height,(int)MathF.Ceiling(y1))-t;
        if(w<=0||h<=0)return null;
        var output=new Clip(l,t,w,h,new uint[w*h],new(w*h),clip.Body==null?null:new System.Collections.BitArray(w*h));
        bool regular=x1>x0&&y1>y0;
        for(int i=0;i<grid.Length&&regular;i++){
            float gx=x0+(x1-x0)*(i%stride)/divisions,gy=y0+(y1-y0)*(i/stride)/divisions;
            regular=Math.Abs(grid[i].X-gx)<.0005f&&Math.Abs(grid[i].Y-gy)<.0005f;
        }
        bool exact=regular&&x0==l&&y0==t&&x1-l==clip.W&&y1-t==clip.H;
        if(exact&&clip.OriginalSelection!=null)return clip;
        if(regular&&smooth&&!exact){
            var xs0=new int[w];var xs1=new int[w];
            var ys0=new int[h];var ys1=new int[h];
            static int Sample(float p,float lo,float hi,int n)=>p<lo||p>=hi?-1:Math.Clamp((int)((p-lo)*n/(hi-lo)),0,n-1);
            for(int x=0;x<w;x++){xs0[x]=Sample(l+x+.25f,x0,x1,clip.W);xs1[x]=Sample(l+x+.75f,x0,x1,clip.W);}
            for(int y=0;y<h;y++){ys0[y]=Sample(t+y+.25f,y0,y1,clip.H);ys1[y]=Sample(t+y+.75f,y0,y1,clip.H);}
            for(int y=0;y<h;y++){
                int a=ys0[y],b=ys1[y];
                for(int x=0;x<w;x++){
                    int u=xs0[x],v=xs1[x],dst=y*w+x;
                    int i0=a<0||u<0?-1:a*clip.W+u,i1=a<0||v<0?-1:a*clip.W+v;
                    int i2=b<0||u<0?-1:b*clip.W+u,i3=b<0||v<0?-1:b*clip.W+v;
                    if(i0==i1&&i0==i2&&i0==i3){
                        if(i0<0||!clip.Selected[i0])continue;
                        output.Selected[dst]=true;output.Ink[dst]=clip.Ink[i0];
                        if(output.Body!=null)output.Body[dst]=clip.Body![i0];
                        continue;
                    }
                    int alpha=0,red=0,green=0,blue=0;
                    for(int sample=0;sample<4;sample++){
                        int src=sample==0?i0:sample==1?i1:sample==2?i2:i3;
                        if(src<0||!clip.Selected[src])continue;
                        output.Selected[dst]=true;
                        uint c=clip.Ink[src];int weight=(int)(c>>24);
                        if(weight==0)continue;
                        if(output.Body!=null&&clip.Body![src])output.Body[dst]=true;
                        alpha+=weight;red+=(int)(c&255)*weight;green+=(int)(c>>8&255)*weight;blue+=(int)(c>>16&255)*weight;
                    }
                    if(alpha>=2){int half=alpha/2;output.Ink[dst]=(uint)(((alpha+2)/4<<24)|((blue+half)/alpha<<16)|((green+half)/alpha<<8)|(red+half)/alpha);}
                }
            }
            return output.Selected.HasAnySet()?output:null;
        }
        if(regular&&(!smooth||exact)){
            var columns=new int[w];
            for(int x=0;x<w;x++){
                float center=x+l+.5f;
                columns[x]=center<x0||center>x1?-1:Math.Clamp((int)((center-x0)*clip.W/(x1-x0)),0,clip.W-1);
            }
            for(int y=0;y<h;y++){
                float center=y+t+.5f;
                if(center<y0||center>y1)continue;
                int row=Math.Clamp((int)((center-y0)*clip.H/(y1-y0)),0,clip.H-1)*clip.W;
                for(int x=0;x<w;x++){
                    if(columns[x]<0)continue;
                    int src=row+columns[x],dst=y*w+x;
                    output.Selected[dst]=clip.Selected[src];output.Ink[dst]=clip.Ink[src];
                    if(output.Body!=null)output.Body[dst]=clip.Body![src];
                }
            }
            return output.Selected.HasAnySet()?output:null;
        }
        static float Cross(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
        // Store four source indices per destination pixel in a narrow band.
        // Adjacent triangles share samples, so internal seams do not accumulate alpha.
        int band=t,stop=t+h;
        var samples=smooth?new int[4*w*Math.Min(16,h)]:Array.Empty<int>();
        bool Triangle(int i,int j,int k){
            var a=grid[i];var b=grid[j];var c=grid[k];
            var ab=b-a;var ac=c-a;
            float det=Cross(ab,ac);
            if(det<=.000001f)return false;
            var low=Vector2.Min(a,Vector2.Min(b,c));var high=Vector2.Max(a,Vector2.Max(b,c));
            int endX=Math.Min(l+w,(int)MathF.Ceiling(high.X)),endY=Math.Min(stop,(int)MathF.Ceiling(high.Y));
            for(int y=Math.Max(band,(int)low.Y);y<endY;y++)
            for(int x=Math.Max(l,(int)low.X);x<endX;x++){
                for(int s=0;s<(smooth?4:1);s++){
                var d=new Vector2(x+(smooth?.25f+.5f*(s&1):.5f),y+(smooth?.25f+.5f*(s>>1):.5f))-a;
                float u=Cross(d,ac)/det,v=Cross(ab,d)/det;
                if(u<-.000001f||v<-.000001f||u+v>1.000001f)continue;
                int px=Math.Clamp((int)((i%stride+(j%stride-i%stride)*u+(k%stride-i%stride)*v)*clip.W/divisions),0,clip.W-1);
                int py=Math.Clamp((int)((i/stride+(j/stride-i/stride)*u+(k/stride-i/stride)*v)*clip.H/divisions),0,clip.H-1);
                int src=py*clip.W+px,dst=(y-t)*w+x-l;
                if(smooth){samples[4*((y-band)*w+x-l)+s]=src;continue;}
                output.Selected[dst]=clip.Selected[src];output.Ink[dst]=clip.Ink[src];
                if(output.Body!=null)output.Body[dst]=clip.Body![src];
                }
            }
            return true;
        }
        for(;band<t+h;band=stop){
        if(smooth){stop=Math.Min(band+16,t+h);Array.Fill(samples,-1);}
        for(int i=0;i<grid.Length-stride;i++){
            if(i%stride==divisions)continue;
            if(!Triangle(i,i+1,i+stride+1)||!Triangle(i,i+stride+1,i+stride))return null;
        }
        if(!smooth)break;
        for(int index=0;index<(stop-band)*w;index++){
            int alpha=0,r=0,g=0,b=0,dst=(band-t)*w+index;
            for(int s=0;s<4;s++){
                int src=samples[4*index+s];
                if(src<0||!clip.Selected[src])continue;
                output.Selected[dst]=true;
                uint color=clip.Ink[src];int weight=(int)(color>>24);
                if(weight==0)continue;
                if(output.Body!=null&&clip.Body![src])output.Body[dst]=true;
                alpha+=weight;r+=(int)(color&255)*weight;
                g+=(int)((color>>8)&255)*weight;b+=(int)((color>>16)&255)*weight;
            }
            if(alpha<2)continue;
            int half=alpha/2;
            output.Ink[dst]=(uint)(((alpha+2)/4<<24)|((b+half)/alpha<<16)|((g+half)/alpha<<8)|(r+half)/alpha);
        }
        }
        if(!output.Selected.HasAnySet())return null;
        return output;
    }
}
