using System;
using System.Collections.Generic;

namespace MasiMasiPainter.Core;

public enum Tip { Round, Square, Marker, Eraser, RoundBrush, MarkerPressure, MediRound, FixedSquare, Airbrush }

public sealed partial class Paper
{
    public const int Size = 5000, Limit = 6000, Tile = 128;
    public readonly Dictionary<(int x,int y), uint[]> Pixels = new();
    public readonly HashSet<(int x,int y)> Dirty = new();
    private readonly int[] left = new int[Limit], right = new int[Limit];

    private sealed class Change : Dictionary<(int,int),uint[]> { public int PathCount; }

    private Change? before;
    // Last painted interval in each row, valid for one constant-color stroke.
    private readonly int[] prevLeft=new int[Limit],prevRight=new int[Limit];
    private uint rgb;
    private int opacity=255;
    private int strokeOpacity=255;
    internal void StampPressure(float pressure)=>opacity=(int)MathF.Round(strokeOpacity*Math.Clamp(pressure,0,1));
    public void Begin(uint color,int alpha)
    {
        End();
        before=new(){PathCount=Paths.Count}; Array.Clear(prevRight);
        rgb=color & 0xffffff;
        opacity=strokeOpacity=Math.Clamp(alpha,0,255);
    }
    public void End()
    {
        if(IsVector)
        {
            if(before!=null && opacity==0)Paths.RemoveRange(before.PathCount,Paths.Count-before.PathCount);
            before=null;opacity=255;return;
        }
        if(before is {Count:>0})
        {
            RecordRaster(before);
        }
        else if(before!=null) Paths.RemoveRange(before.PathCount,Paths.Count-before.PathCount);
        before=null; opacity=255;
    }
    public void Travel(bool forward)
    {
        if(IsVector)FinishVector();else End();
        Journal.Travel(forward);
    }
    private uint Blend(uint original,bool erase)
    {
        int a=(int)(original>>24);
        int kept=(a*(255-opacity)+127)/255;
        if(erase)return kept==0?0:(original&0xffffff)|((uint)kept<<24);
        int total=kept+opacity;
        uint result=(uint)total<<24;
        for(int shift=0;shift<24;shift+=8)
        {
            int channel=(int)((original>>shift)&255)*kept+(int)((rgb>>shift)&255)*opacity;
            result|=(uint)((channel+total/2)/total)<<shift;
        }
        return result;
    }
    public void Line(float x, float y, float radius, float endX, float endY, float endRadius, Tip tip)
    {
        // Direct raster calls outside a stroke must also detach shared tiles.
        bool temporary=!IsVector && before==null;
        if(temporary){before=new();Array.Clear(prevRight);}
        try{DrawSegment(x,y,radius,endX,endY,endRadius,tip);}
        finally{if(temporary)before=null;}
    }
    private void DrawSegment(float x, float y, float radius, float endX, float endY, float endRadius, Tip tip)
    {
        if(opacity==0)return; float dx=endX-x, dy=endY-y;
        float maxR=Math.Max(radius,endRadius);
        int top=Math.Max(0,(int)MathF.Floor(Math.Min(y,endY)-maxR));
        int bottom=Math.Min(Height-1,(int)MathF.Ceiling(Math.Max(y,endY)+maxR));
        if(top>bottom) return;
        Array.Fill(left,Limit,top,bottom-top+1);
        Array.Fill(right,-1,top,bottom-top+1);
        // Each row of the swept convex tip is one interval. Write overlapping stamps once.
        int steps=Math.Max(1,(int)MathF.Ceiling(MathF.Sqrt(dx*dx+dy*dy)/Math.Max(.5f,MathF.Sqrt(Math.Min(radius,endRadius)*.25f))));
        for(int i=0;i<=steps;i++)
        {
            float t=(float)i/steps, cx=x+dx*t, cy=y+dy*t;
            float r=Math.Max(.72f,radius+(endRadius-radius)*t);
            float ry=tip==Tip.Marker ? Math.Max(.72f,r*.28f) : r;
            int last=Math.Min(bottom,(int)MathF.Floor(cy+ry-.5f));
            for(int row=Math.Max(top,(int)MathF.Ceiling(cy-ry-.5f));row<=last;row++)
            {
                float v=(row+.5f-cy)/ry;
                float w=tip==Tip.Square ? r : r*MathF.Sqrt(Math.Max(0,1-v*v));
                left[row]=Math.Min(left[row],(int)MathF.Ceiling(cx-w-.5f));
                right[row]=Math.Max(right[row],(int)MathF.Floor(cx+w-.5f));
            }
        }
        for(int row=top;row<=bottom;row++)
        {
            int stop=Math.Min(Width,right[row]+1);
            int start=Math.Max(0,left[row]);
            if(start>=stop)continue;
            if(before!=null && prevRight[row]>start && prevLeft[row]<stop)
            {
                int oldStart=prevLeft[row],oldStop=prevRight[row];
                prevLeft[row]=Math.Min(oldStart,start);
                prevRight[row]=Math.Max(oldStop,stop);
                if(start<oldStart)WriteRow(row,start,oldStart,tip);
                start=oldStop;
            }
            else if(before!=null){prevLeft[row]=start;prevRight[row]=stop;}
            if(start<stop)WriteRow(row,start,stop,tip);
        }
    }
    private void WriteRow(int row,int start,int stop,Tip tip)
    {
            for(int col=start;col<stop;)
            {
                var key=(col/Tile,row/Tile);
                int width=Math.Min(stop-col,Tile-col%Tile);
                if(!Pixels.TryGetValue(key,out var data))
                {
                    if(tip==Tip.Eraser){col+=width;continue;}
                    before?.TryAdd(key,EmptyTile);
                    Pixels[key]=data=new uint[Tile*Tile];
                }
                int index=row%Tile*Tile+col%Tile;
                if(before!=null && !before.ContainsKey(key)){before[key]=data;Pixels[key]=data=(uint[])data.Clone();}
                bool erase=tip==Tip.Eraser;
                if(opacity==255) data.AsSpan(index,width).Fill(erase?0u:rgb|0xff000000u);
                else
                {
                    var original=before![key];
                    for(int i=index;i<index+width;i++)data[i]=Blend(original[i],erase);
                }
                Dirty.Add(key);
                col+=width;
            }
    }
}



