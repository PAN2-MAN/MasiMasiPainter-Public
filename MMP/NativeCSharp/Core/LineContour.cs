using System;
using System.Threading;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    private void SeedLines(ushort[] d,int left,int top,int w,int h,int tolerance,int minimum,CancellationToken token){
        uint Pixel(int i)=>At(left+i%w,top+i/w);
        bool Same(int i,int j){
            uint a=Pixel(i),b=Pixel(j);
            if(a==b)return true;
            if((a>>24)==0||(b>>24)==0)return (a>>24)==(b>>24);
            for(int k=0;k<24;k+=8)
                if(Math.Abs((int)((a>>k)&255)-(int)((b>>k)&255))>tolerance)return false;
            return true;
        }
        void Sweep(int dir,bool grow){
            for(int y=0;y<h;y++){
                token.ThrowIfCancellationRequested();
                for(int x=0;x<w;x++){
                    int p=dir==1?y*w+x:d.Length-1-y*w-x;
                    if(d[p]==0)continue;
                    int best=d[p];
                    void Take(int q,int cost){
                        if(d[q]+cost>=best)return;
                        if(grow&&(!Same(p,q)||cost==4&&(!Same(p,p-dir*w)||!Same(p,q+dir*w))))return;
                        best=d[q]+cost;
                    }
                    if(x>0)Take(p-dir,3);
                    if(y>0){
                        Take(p-dir*w,3);
                        if(x>0)Take(p-dir*w-dir,4);
                        if(x+1<w)Take(p-dir*w+dir,4);
                    }
                    d[p]=(ushort)best;
                }
            }
        }
        for(int y=0;y<h;y++){
            token.ThrowIfCancellationRequested();
            for(int x=0;x<w;x++){
                int p=y*w+x;
                if(x>0&&!Same(p,p-1))d[p]=d[p-1]=0;
                if(y>0&&!Same(p,p-w))d[p]=d[p-w]=0;
            }
        }
        Sweep(1,false);Sweep(-1,false);
        for(int i=0;i<d.Length;i++)d[i]=(ushort)(d[i]>=minimum*1.5?0:60000);
        Sweep(1,true);Sweep(-1,true);
        var supported=new bool[d.Length];
        for(int i=0;i<d.Length;i++)supported[i]=d[i]<=minimum*1.5+4;
        Array.Fill(d,(ushort)60000);
        void Boundary(int i,int step,int back,int ahead){
            if(Pixel(i)==Pixel(i+step))return;
            int a=i,b=i+step;
            for(int n=0;n<Math.Min(back,2)&&!supported[a];n++)a-=step;
            for(int n=0;n<Math.Min(ahead,2)&&!supported[b];n++)b+=step;
            if(!supported[a]||!supported[b]||Same(a,b))return;
            for(int q=a+step;q<b;q+=step){
                uint u=Pixel(a),v=Pixel(b),p=Pixel(q);
                static double Ch(uint c,int k)=>k==24?c>>24:((c>>k)&255)*(c>>24)/255d;
                double dot=0,len=0;
                for(int k=0;k<=24;k+=8){
                    double delta=Ch(v,k)-Ch(u,k);
                    dot+=delta*(Ch(p,k)-Ch(u,k));len+=delta*delta;
                }
                double t=len==0?0:Math.Clamp(dot/len,0,1);
                for(int k=0;k<=24;k+=8)
                    if(Math.Abs(Ch(p,k)-Ch(u,k)-(Ch(v,k)-Ch(u,k))*t)>Math.Clamp(tolerance,12,32))return;
            }
            d[a+(b-a)/step/2*step]=0;
        }
        for(int y=0;y<h;y++){
            token.ThrowIfCancellationRequested();
            for(int x=0;x<w;x++){
                int i=y*w+x;
                if(x+1<w)Boundary(i,1,x,w-x-2);
                if(y+1<h)Boundary(i,w,y,h-y-2);
            }
        }
        if(minimum<3)return;
        Array.Clear(supported);
        for(int pass=0;pass<2;pass++)for(int y=0;y<h;y++){
            token.ThrowIfCancellationRequested();
            for(int x=0;x<w;x++){
                int i=y*w+x;
                if(pass==0&&d[i]!=0||pass==1&&!supported[i])continue;
                bool full=true;
                for(int yy=Math.Max(0,y-1);yy<=Math.Min(h-1,y+1);yy++)
                    for(int xx=Math.Max(0,x-1);xx<=Math.Min(w-1,x+1);xx++){
                        if(pass==0)supported[yy*w+xx]=true;
                        else full&=supported[yy*w+xx];
                    }
                if(pass==1&&full)d[i]=0;
            }
        }
    }
}
