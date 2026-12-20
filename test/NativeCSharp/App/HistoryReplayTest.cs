using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestHistoryReplay()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            var checks=new Queue<Action<RasterReplay>>();
            void Press(string text){
                foreach(var node in FindChildren("*","Button",true,false))
                    if(node is Button b && b.Text==text){b.EmitSignal(BaseButton.SignalName.Pressed);return;}
                throw new Exception("button "+text);
            }
            void Step(bool redo,string result,bool fingers=false){
                if(fingers){
                    int n=redo?3:2;ulong now=Time.GetTicksMsec();
                    foreach(bool down in new[]{true,false})
                        for(int i=0;i<n;i++)Contact(new InputEventScreenTouch{Index=i,Position=View.GetCenter()+new Vector2(i*40,0),Pressed=down},now++);
                }else Press(redo?"やり直し":"取り消し");
                if(journal.TravelResult!=result)throw new Exception("travel "+result+" got "+journal.TravelResult);
                int count=layers.Count,activeIndex=selected;
                var snapshots=layers.ConvertAll(l=>{
                    var pixels=new Dictionary<(int,int),uint[]>();
                    foreach(var (key,data) in l.Pixels)pixels[key]=(uint[])data.Clone();
                    return (l.GroupId,l.LayerOpacity,l.Visible,l.Locked,paths:l.Paths.Count,pixels);
                });
                checks.Enqueue(replay=>{
                    if(replay.Layers.Count!=count || replay.Selected!=activeIndex)throw new Exception("selection");
                    for(int i=0;i<count;i++){
                        var a=snapshots[i];var b=replay.Layers[i];
                        if(a.GroupId!=b.GroupId || a.LayerOpacity!=b.LayerOpacity || a.Visible!=b.Visible ||
                            a.Locked!=b.Locked || a.paths!=b.Paths.Count || a.pixels.Count!=b.Pixels.Count)throw new Exception("state");
                        foreach(var (key,data) in a.pixels)
                            if(!data.AsSpan().SequenceEqual(b.Pixels[key]))throw new Exception("history pixels");
                    }
                });
            }
            Vector2 Pos(int x,int y)=>Origin+new Vector2(x,y)*CanvasScale;
            void Mouse(Vector2 p,bool down)=>_Input(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=down});
            void Dot(Vector2 p){Mouse(p,true);Mouse(p,false);}
            Step(false,"empty");
            var start=Pos(2300,2300);
            Mouse(start,true);
            foreach(var p in new[]{Pos(2700,2300),Pos(2700,2700),Pos(2300,2700),start})
                _Input(new InputEventMouseMotion{Position=p,Pressure=1});
            Mouse(start,false);
            Step(false,"layer",true);Step(true,"layer",true);
            Press("＋通常");bucket=true;all.ButtonPressed=true;ink.Color=Colors.Red;
            Dot(Pos(2500,2500));
            if(paper.At(2500,2500)!=Colors.Red.ToAbgr32() || paper.At(0,0)!=0)throw new Exception("fill");
            layerAlpha.Value=45;layerLocked.ButtonPressed=true;
            Step(false,"work");Step(false,"work");
            selector.Select(0);selector.EmitSignal(OptionButton.SignalName.ItemSelected,0);
            Step(false,"layer");
            if(selected!=1 || paper.At(2500,2500)!=0)throw new Exception("target");
            Step(false,"work");Step(true,"work");Step(true,"layer");Step(true,"work");Step(true,"work");
            if(!paper.Locked || paper.LayerOpacity!=.45f)throw new Exception("settings");
            Step(false,"work");Step(false,"work");Step(false,"layer");
            bucket=false;ink.Color=Colors.Blue;Dot(Pos(2600,2600));
            Step(true,"empty");
            if(journal.RedoCount!=0 || paper.At(2500,2500)!=0 || paper.At(2600,2600)!=Colors.Blue.ToAbgr32())throw new Exception("branch");
            RenderingServer.ForceDraw();
            diagnostics!.Begin("export_start","current=True saved_work=False lost=0");
            var archive=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult());
            EndLog();
            using var zip=ZipFile.OpenRead(archive.Path);
            using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
            var replay=new RasterReplay();
            while(reader.ReadLine() is string row){
                replay.Read(row);
                if(replay.Problem!="")throw new Exception(replay.Problem+" "+row[..Math.Min(240,row.Length)]);
                if(row.Contains("\"event\":\"history_after\""))checks.Dequeue()(replay);
            }
            if(!replay.Ready || checks.Count!=0 || replay.EmptyHistory!=2 || replay.Canvas.Journal.Bytes!=journal.Bytes)
                throw new Exception("missing history checks");
            GD.Print("S3V12R history PASS steps=",replay.Undos+replay.Redos," ",archive.Path);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
