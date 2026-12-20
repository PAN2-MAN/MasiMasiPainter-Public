using System;
using System.IO;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestProduction()
    {
        try
        {
            void Check(bool ok,string step){if(!ok)throw new InvalidOperationException(step);}
            var timer=System.Diagnostics.Stopwatch.StartNew();
            void Log(string stage){
                GD.Print($"S3 {stage} {timer.ElapsedMilliseconds}ms history={journal.UndoCount}/{journal.Bytes}B managed={GC.GetTotalMemory(false)/1048576}MiB working={System.Environment.WorkingSet/1048576}MiB");
                timer.Restart();
            }
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();
            var center=View.GetCenter();
            void ButtonAt(MouseButton b,bool down)=>Pointer(new InputEventMouseButton{ButtonIndex=b,Position=center,Pressed=down});
            var z=zoom;var o=offset;
            ButtonAt(MouseButton.WheelUp,true);
            Check(zoom>z,"zoom");
            ButtonAt(MouseButton.Middle,true);
            Pointer(new InputEventMouseMotion{Position=center+new Vector2(20,10),Relative=new(20,10)});
            ButtonAt(MouseButton.Middle,false);
            Check(offset.DistanceTo(o+new Vector2(20,10))<.1f,"pan");
            float savedZoom=zoom;var savedOffset=offset;
            zoom=8;offset=Vector2.Zero;
            var bounds=VisibleTiles();int visibleCount=0;
            for(int y=0;y<40;y++)for(int x=0;x<40;x++){
                var tile=new Rect2(Origin+new Vector2(x,y)*128*CanvasScale,Vector2.One*128*CanvasScale);
                if(bounds.HasPoint(new Vector2I(x,y)))visibleCount++;
                else Check(!tile.Intersects(new Rect2(Vector2.Zero,Size)),"clipped tile");
            }
            Check(visibleCount>0 && visibleCount<1600,"visible range");
            GD.Print("8x tiles ",visibleCount);
            zoom=savedZoom;offset=savedOffset;
            Log("view");
            var sketch=paper;
            for(int i=0;i<220;i++){
                sketch.Begin(0x888888,255);
                sketch.Line(500,500+i*15,6,4450,600+i*15,6,Tip.Round);
                sketch.End();
            }
            Check(journal.UndoCount==200,"cap");Log("220-lines");
            LayerChange(()=>sketch.Visible=false);
            LayerChange(AddVector);
            var v=paper;
            v.StartVector(new(0,255,Tip.Round,12,0));
            foreach(var p in new[]{(1500,1500),(2500,1498),(3500,1500),(3500,3500),(1500,3500),(1500,1500)})
                v.ExtendVector(new(p.Item1,p.Item2,6,1));
            v.FinishVector();
            var before=v.Shapes[0];
            v.SmoothLines(new[]{(0,-1)},1,true);
            var after=v.Shapes[0];Check(after.Points.Count<before.Points.Count,"edit");
            History(false);Check(v.Shapes[0]==before,"edit undo");History(true);Check(v.Shapes[0]==after,"edit redo");Log("ink-edit");
            LayerChange(()=>layers.Insert(selected,new Paper()));
            var color=paper;
            var probe=new Paper();
            int plain=probe.FillConnected(2500,2500,255,255,new[]{sketch,probe,v},0,false);
            Log("gap-off-"+plain);
            int area=color.FillConnected(2500,2500,255,255,layers,32,false);
            Check(area==plain && area>1000000 && area<6000000 && color.At(50,50)==0,"fill "+area);
            Log("color-"+area);
            History(false);Check(color.At(2500,2500)==0,"undo");
            History(true);Check(color.At(2500,2500)==0xff0000ff,"redo");Log("travel");
            testFolder=Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"),"../Results/CSharp/S3",Guid.NewGuid().ToString("N")));
            SaveWorkFile(false);ListWorks();Log("save");
            OpenWork(files[0]);
            Check(layers.Count==3 && !layers[0].Visible && layers[0].At(500,500)!=0 && layers[2].Shapes.Count==1 && paper.At(2500,2500)==0xff0000ff && journal.UndoCount==0,"load");
            Log("open");
            paper.Begin(0,255);paper.Line(80,80,6,100,100,6,Tip.Round);paper.End();
            History(false);Check(paper.At(80,80)==0,"resume");
            History(true);Check(paper.At(80,80)!=0,"resume redo");
            Log("PASS");GetTree().Quit();
        }
        catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}




