using System;
using System.Collections.Generic;
using System.Numerics;
namespace MasiMasiPainter.Core;
public sealed partial class Paper
{
    public bool JoinBeziers(int first,int second,float distance)
    {
        if(!IsVector || Locked || !Visible || draft!=null || first==second ||
           (uint)first>=shapes.Count || (uint)second>=shapes.Count || distance<0)return false;
        var a=shapes[first];var b=shapes[second];
        if(a.Nodes==null || b.Nodes==null || a.BezierClosed || b.BezierClosed || a.Style!=b.Style)return false;
        var left=new List<BezierNode>(a.Nodes);var right=new List<BezierNode>(b.Nodes);
        if(left.Count<2 || right.Count<2)return false;
        static void Reverse(List<BezierNode> n){
            n.Reverse();for(int i=0;i<n.Count;i++)n[i]=n[i] with {In=n[i].Out,Out=n[i].In};
        }
        float best=float.MaxValue;bool ra=false,rb=false;
        for(int i=0;i<2;i++)for(int j=0;j<2;j++){
            float d=Vector2.Distance(left[i==0?^1:0].Position,right[j==0?0:^1].Position);
            if(d<best){best=d;ra=i!=0;rb=j!=0;}
        }
        if(best>distance)return false;
        if(ra)Reverse(left);if(rb)Reverse(right);
        if(best<.001f){
            var end=left[^1];left[^1]=end with {Out=right[0].Out};
            right.RemoveAt(0);
        }
        else {
            left[^1]=left[^1] with {Out=left[^1].Position,Smooth=false};
            right[0]=right[0] with {In=right[0].Position,Smooth=false};
        }
        left.AddRange(right);
        var old=shapes.ToArray();var next=new List<VectorShape>(old);
        var joined=new VectorShape(a.Style,SampleBezier(left,a.Style.Width/2,false),null,a.Id){Nodes=left.AsReadOnly()};
        next[first]=joined;next.RemoveAt(second);
        var edit=new Edit(0,null,null,old,next.ToArray());ApplyEdit(edit,true);RecordVector(edit);return true;
    }
}

