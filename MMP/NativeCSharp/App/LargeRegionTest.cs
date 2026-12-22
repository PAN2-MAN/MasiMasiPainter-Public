using System;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestLargeRegion(){
        try{
            var p=new Paper(false,5000,5000);
            void Measure(string name,Action action){
                long start=GC.GetAllocatedBytesForCurrentThread();
                var timer=System.Diagnostics.Stopwatch.StartNew();
                action();timer.Stop();
                GD.Print($"{name} {timer.Elapsed.TotalMilliseconds:F1} ms allocated {(GC.GetAllocatedBytesForCurrentThread()-start)/1048576.0:F2} MiB managed {GC.GetTotalMemory(false)/1048576.0:F2} MiB");
            }
            var rect=new InkPoint[]{new(1000,1000,1,1),new(4000,1000,1,1),new(4000,4000,1,1),new(1000,4000,1,1)};
            Measure("paint",()=>p.RegionPaint(new InkStyle(255,255,Tip.Round,10,0),polygon:rect));
            Measure("auto",()=>p.SelectConnected(2000,2000,"replace",10));
            Paper.Clip clip=null!;
            Measure("copy",()=>clip=p.CopyRegion()!);
            if(clip.W!=3000||clip.H!=3000)throw new Exception("size");
            Measure("preview",()=>{using var texture=ClipTexture(clip);if(texture.GetWidth()!=1536)throw new Exception("texture");});
            Measure("scale",()=>{if(p.TransformRegion(clip,Paper.RegionGrid(clip,.5f,.5f,0,3))!=6750000)throw new Exception("scale");});
            Measure("undo",()=>p.Travel(false));
            if(p.At(1001,1001)==0||!p.Region![1001*5000+1001])throw new Exception("undo");
            foreach(var kind in new[]{Tip.GrainAir,Tip.CopicBrush,Tip.CopicMarker}){
                SwitchMedia(kind);
                Measure(kind.ToString(),()=>{
                    p.Begin(0xff00,255);
                    var path=new AirbrushPath(p,150,CurrentMedium(kind));
                    path.Add(1300,2000,75,1);path.Add(3700,2000,75,1);
                    p.End();
                });
                if(p.At(2500,2000)==0xff0000ff&&kind!=Tip.GrainAir)throw new Exception("medium");
                p.Travel(false);
            }
            Measure("SaiWater",()=>{
                p.Begin(0xff00,255);
                var path=new AirbrushPath(p,150,CurrentMedium(Tip.SaiWater));
                path.Add(1300,2000,75,.7f);path.Add(3700,2000,75,.7f);path.Finish();
                p.End();
            });
            if(p.At(2500,2000)==0xff0000ff)throw new Exception("large sai");
            p.Travel(false);
            foreach(var kind in new[]{Tip.Pencil,Tip.Stepped,Tip.Bubble,Tip.SoftOutline,Tip.Rainbow}){
                Measure(kind.ToString(),()=>{
                    p.Begin(0xff00,255);
                    var path=new AirbrushPath(p,150,CurrentMedium(kind));
                    path.Add(1300,2000,75,.3f);
                    for(int i=1;i<=60;i++)path.Add(1300+40*i,2000+80*MathF.Sin(i*.1f),75,.3f+i*.01f);
                    path.Finish();p.End();
                });
                p.Travel(false);
                if(p.At(2500,2000)!=0xff0000ff)throw new Exception("decor undo");
            }
            var probe=new Paper(false,5000,5000);
            var tri=new InkPoint[]{new(500,500,1,1),new(4500,500,1,1),new(500,4500,1,1)};
            Measure("lasso4",()=>probe.SelectRegion("replace",tri,true));
            Measure("bucket4",()=>probe.FillConnected(1000,1000,255,255));
            if((probe.At(2499,2500)>>24) is 0 or 255||probe.At(2501,2500)!=0)throw new Exception("large edge");
            probe.Travel(false);
            foreach(var k in new[]{Tip.Airbrush,Tip.CopicMarker,Tip.Outline,Tip.Water,Tip.SaiWater,Tip.Pencil}){
                Measure("edge "+k,()=>{
                    probe.Begin(255,255);
                    var brush=new AirbrushPath(probe,100,CurrentMedium(k));
                    brush.Add(2460,2500,50,1);brush.Add(2540,2500,50,1);brush.Finish();probe.End();
                });
                bool inside=false,partial=false;
                for(int y=2450;y<2550;y++)for(int x=2410;x<2590;x++){
                    uint a=probe.At(x,y)>>24;
                    if(x+y>=5000&&a!=0)throw new Exception("spill "+k);
                    if(x+y==4999&&a is >0 and <255)partial=true;
                    if(x+y<4999&&a>0)inside=true;
                }
                if(!inside||!partial)throw new Exception($"edge {k} inside={inside} partial={partial}");
                GD.Print(k," edge alpha ",probe.At(2499,2500)>>24);
                probe.Travel(false);
            }
            GD.Print("R31 PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
