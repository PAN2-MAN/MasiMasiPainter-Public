using Godot;
using System;
using System.IO;
using System.Linq;
using MasiMasiPainter.Core;
using Clock=System.Diagnostics.Stopwatch;
namespace MasiMasiPainter.App;

public partial class Main
{
    private void TestOverhead()
    {
        try{
            EndLog();
            var root=Path.Combine(Path.GetTempPath(),"D08b",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            GD.Print("D08 path ",root);
            using var csv=new StreamWriter(Path.Combine(root,"samples.csv")){AutoFlush=true};
            csv.WriteLine("pair,on,pen_ms,bucket_ms,live_bytes,allocated_bytes,file_bytes,close_ms,compute_ms,other_ms,data_sync_ms,marker_sync_ms,drain_ms,open_ms");
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();
            spin.Value=12;gap.Select(3);all.ButtonPressed=true;vector.ButtonPressed=false;
            Vector2 Pos(int x,int y)=>Origin+new Vector2(x,y)*CanvasScale;
            void Button(int x,int y,bool down){
                using var e=new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=down,Position=Pos(x,y)};
                _Input(e);
            }
            void Move(int x,int y){
                using var e=new InputEventMouseMotion{Position=Pos(x,y),Pressure=1};_Input(e);
            }
            void Frame(){ObserveDraw();RenderingServer.ForceDraw();}
            void Trial(int pair,bool on){
                testFolder=Path.Combine(root,$"{pair}-{on}");
                journal.Clear();cache.Clear();layers.Clear();layers.Add(new Paper());selected=0;RefreshLayers();
                timings.Clear();tip=Tip.Round;bucket=false;ink.Color=Colors.Black;
                var opening=Clock.GetTimestamp();
                if(on){StartLog();diagnostics!.SnapshotLength().GetAwaiter().GetResult();}
                var openMs=Clock.GetElapsedTime(opening).TotalMilliseconds;
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                long bytes=GC.GetTotalAllocatedBytes(true);
                long start=Clock.GetTimestamp();
                for(int j=0;j<24;j++){
                    int y=900+j*32;Button(1200,y,true);
                    for(int i=1;i<=32;i++)Move(1200+i*24,y+(i%4)*3);
                    Button(1968,y,false);
                }
                for(int j=0;j<4;j++){
                    int x=1600+j*550;
                    Button(x+14,2300,true);Move(x+200,2300);Move(x+200,2700);Move(x-200,2700);
                    Move(x-200,2300);Move(x-14,2300);Button(x-14,2300,false);
                }
                double pen=Clock.GetElapsedTime(start).TotalMilliseconds;
                Frame();
                if(paper.At(1200,900)==0 || paper.At(1600,2300)!=0)throw new Exception("pen or opening");
                bucket=true;ink.Color=Colors.Red;
                double fill=0;
                for(int j=0;j<4;j++){
                    int x=1600+j*550;
                    start=Clock.GetTimestamp();Button(x,2500,true);Button(x,2500,false);
                    fill+=Clock.GetElapsedTime(start).TotalMilliseconds;
                    Frame();
                    if(paper.At(x,2500)!=Colors.Red.ToAbgr32() || paper.At(x,2300)==0 || paper.At(x,2200)!=0)
                        throw new Exception("gap fill");
                }
                long allocated=GC.GetTotalAllocatedBytes(true)-bytes;
                if(timings.Count!=4)throw new Exception("frame count");
                double compute=timings.Sum(row=>double.Parse(row.Split(',')[6],System.Globalization.CultureInfo.InvariantCulture));
                var log=diagnostics;
                start=Clock.GetTimestamp();
                if(log!=null)log.SnapshotLength().GetAwaiter().GetResult();
                var drainMs=Clock.GetElapsedTime(start).TotalMilliseconds;
                long live=GC.GetTotalMemory(true);
                // Exercise a no-op after the timed workload.
                alpha.Value=0;Button(1600,2500,true);Button(1600,2500,false);Frame();alpha.Value=100;
                if(paper.FillOutcome!="zero_opacity")throw new Exception("expected no change");
                start=Clock.GetTimestamp();EndLog();
                var close=Clock.GetElapsedTime(start).TotalMilliseconds;
                if(log!=null && (log.Lost!=0 || log.Failure!=null))throw new Exception("lost");
                long length=on?new FileInfo(Path.Combine(LogFolder,workName+".jsonl")).Length:0;
                if(on && length==0 || journal.UndoCount!=32)throw new Exception("history or log");
                csv.WriteLine(FormattableString.Invariant($"{pair},{on},{pen:F4},{fill:F4},{live},{allocated},{length},{close:F4},{compute:F4},{fill-compute:F4},{log?.DataSyncMs??0:F4},{log?.MarkerSyncMs??0:F4},{drainMs:F4},{openMs:F4}"));
            }
            for(int pair=-2;pair<24;pair++){Trial(pair,pair%2==0);Trial(pair,pair%2!=0);}
            foreach(var file in Directory.GetFiles(root,"*.jsonl",SearchOption.AllDirectories)){
                var replay=new RasterReplay();
                int samples=0,results=0,draws=0,phases=0;
                foreach(var line in File.ReadLines(file)){
                    replay.Read(line);
                    using var json=System.Text.Json.JsonDocument.Parse(line);
                    var row=json.RootElement;
                    switch(row.GetProperty("event").GetString()){
                        case "points64":samples+=row.GetProperty("count").GetInt32();break;
                        case "draw_frame":draws++;break;
                        case "bucket_phases":phases++;break;
                        case "result":results++;break;
                    }
                }
                if(!replay.Ready || replay.Strokes!=28 || replay.Fills!=5 || replay.UnchangedFills!=1 ||
                    samples!=1642 || results!=33 || draws!=32 || phases!=5)
                    throw new Exception($"readback {replay.Problem} points={samples} results={results} draws={draws} phases={phases}");
            }
            GD.Print("D08 PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
