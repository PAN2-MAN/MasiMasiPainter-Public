using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    // The undo journal retains each immutable selection. Only perimeter pixels need weights.
    private static readonly ConditionalWeakTable<BitArray,Dictionary<int,byte>> edges=new();
    private static Dictionary<int,byte>? EdgeOf(BitArray? mask)=>
        mask!=null&&edges.TryGetValue(mask,out var map)?map:null;

    private void SelectSmooth(string mode,IReadOnlyList<InkPoint> points){
        var mask=mode=="replace"||Region==null?new BitArray(Width*Height):new BitArray(Region);
        var edge=mode!="replace"&&EdgeOf(Region) is {} prior?new Dictionary<int,byte>(prior):new();
        var hits=new List<float>();
        var row=new byte[Width];
        float top=Height,bottom=0;
        foreach(var p in points){top=Math.Min(top,p.Y);bottom=Math.Max(bottom,p.Y);}
        for(int y=Math.Max(0,(int)MathF.Floor(top));y<Height&&y<bottom;y++){
            int left=Width,right=0;
            for(int s=0;s<4;s++){
                float scan=y+(s+.5f)/4;
                hits.Clear();
                var a=points[^1];
                foreach(var b in points){
                    if((a.Y>scan)!=(b.Y>scan))hits.Add(a.X+(scan-a.Y)*(b.X-a.X)/(b.Y-a.Y));
                    a=b;
                }
                hits.Sort();
                for(int i=1;i<hits.Count;i+=2){
                    int lo=Math.Clamp((int)MathF.Ceiling(hits[i-1]*4-.5f),0,Width*4);
                    int hi=Math.Clamp((int)MathF.Ceiling(hits[i]*4-.5f),0,Width*4);
                    left=Math.Min(left,lo/4);right=Math.Max(right,(hi+3)/4);
                    for(int x=lo/4;x*4<hi;x++)
                        row[x]+=(byte)(Math.Min(hi,x*4+4)-Math.Max(lo,x*4));
                }
            }
            for(int x=left;x<right;x++){
                int n=row[x];if(n==0)continue;
                row[x]=0;int pos=y*Width+x;
                int old=mask[pos]?edge.GetValueOrDefault(pos,(byte)16):0;
                int value=mode=="subtract"?Math.Min(old,16-n):Math.Max(old,n);
                mask[pos]=value>0;
                if(value is >0 and <16)edge[pos]=(byte)value;else edge.Remove(pos);
            }
        }
        if(edge.Count>0)edges.Add(mask,edge);
        Region=mask;
    }
}
