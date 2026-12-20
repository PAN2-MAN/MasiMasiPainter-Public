using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public string FillOutcome {get;private set;}="unknown";
    private int NoFill(string reason){FillOutcome=reason;return 0;}
    public int VectorBucket(int x,int y,uint color,byte alpha,bool protect=false,int gap=0,bool erase=false,bool split=false,CancellationToken token=default,Func<Guid>? newId=null)
    {
        FillOutcome="area_found";
        if(!IsVector || Locked || !Visible || draft!=null || (!erase && alpha==0) || (uint)x>=Width || (uint)y>=Height)
            return NoFill(!IsVector?"wrong_layer":Locked?"locked":!Visible?"hidden":draft!=null?"draft":!erase && alpha==0?"zero_opacity":"outside");
        var seed=new Vector2(x+.5f,y+.5f);
        var faces=new Faces();
        Vector2[] frame={new(0,0),new(Width,0),new(Width,Height),new(0,Height)};
        for(int i=0;i<4;i++)faces.Add(frame[i],frame[(i+1)%4]);
        int insert=0;
        for(int i=0;i<shapes.Count;i++)
        {
            token.ThrowIfCancellationRequested();
            var s=shapes[i];
            if(s.Style.Alpha==0)continue;
            if(!s.IsFill)
            {
                for(int j=1;j<s.Points.Count;j++)faces.Add(Position(s.Points[j-1]),Position(s.Points[j]));
                continue;
            }
            if(VectorSelection.Hit(seed,s,0))insert=i+1;
            int start=0;
            foreach(int n in s.Rings)
            {
                var a=Position(s.Points[start+n-1]);
                for(int j=0;j<n;j++){var b=Position(s.Points[start++]);faces.Add(a,b);a=b;}
            }
        }
        var joins=JoinGaps(faces,gap);
        token.ThrowIfCancellationRequested();
        var contours=faces.Contours(seed);
        if(contours.Count==0)return NoFill("no_contour");
        var points=new List<InkPoint>();var rings=new List<int>();
        foreach(var ring in contours)
        {
            ExtendJoins(ring,joins);
            rings.Add(ring.Count);
            foreach(var p in ring)
            {
                if(protect && (p.X<=0 || p.Y<=0 || p.X>=Width || p.Y>=Height))return NoFill("edge_protection");
                points.Add(new(p.X,p.Y,0,1));
            }
        }
        int area=0;
        foreach(var (left,end,_) in Faces.Scan(contours))area+=Math.Max(0,end-left);
        if(area==0)return NoFill("empty_area");
        var fill=new VectorShape(new(color,alpha,Tip.Round,1,0),points,rings.ToArray(),newId?.Invoke());
        if(erase && insert==0)return NoFill("no_fill_to_erase");
        if(erase || split){CutAndPaint(fill,erase,insert,newId:newId);return area;}
        var edit=new Edit(insert,null,fill);
        ApplyEdit(edit,true);RecordVector(edit);
        return area;
    }
}

