using Godot;
using System;
using System.Linq;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestColorPick()
    {
        try{
            var smoothPaper=new Paper(true);
            smoothPaper.StartVector(new InkStyle(255,255,Tip.Round,12,0));
            smoothPaper.ExtendVector(new(100,100,6,.3f));
            smoothPaper.ExtendVector(new(120,120,5,.5f));
            smoothPaper.ExtendVector(new(140,100,4,.7f));
            smoothPaper.FinishVector();
            var original=smoothPaper.Shapes[0].Points.ToArray();
            smoothPaper.SmoothLines(new[]{(0,-1)},1,false);
            if(smoothPaper.Shapes[0].Points[1].Y!=100 ||
                smoothPaper.Shapes[0].Points[1].Pressure!=original[1].Pressure)
                throw new Exception("smooth");
            smoothPaper.Travel(false);
            if(smoothPaper.Shapes[0].Points[1].Y!=120)throw new Exception("smooth undo");
            var style=new InkStyle(255,255,Tip.Round,10,0);
            VectorShape Line(float x,float y,float u,float v)=>new(style,new InkPoint[]{new(x,y,5,1),new(u,v,5,1)});
            var lines=new[]{Line(0,0,100,0),Line(50,-30,50,30),Line(50,45,100,45),Line(200,0,250,0)};
            if(ConnectedSelection.Expand(lines,new[]{0},0).Count!=2 ||
                ConnectedSelection.Expand(lines,new[]{0},9).Count!=3 ||
                ConnectedSelection.Expand(lines,new[]{3},0).Count!=1)
                throw new Exception("connected selection");
            testFolder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"V02",Guid.NewGuid().ToString("N"));
            layers.Clear();layers.Add(new Paper(true));selected=0;RefreshLayers();StartLog();
            paper.LassoPaint(new InkPoint[]{new(100,100,1,1),new(200,100,1,1),new(200,200,1,1),new(100,200,1,1)},new InkStyle(Colors.Red.ToAbgr32(),255,Tip.Round,12,0));
            paper.LassoPaint(new InkPoint[]{new(220,100,1,1),new(300,100,1,1),new(300,200,1,1),new(220,200,1,1)},new InkStyle(Colors.Blue.ToAbgr32(),255,Tip.Round,12,0));
            PickColor(150,150,false);
            if(ink.Color.ToAbgr32()!=Colors.Red.ToAbgr32())throw new Exception("primary");
            PickColor(150,150,true);
            if(secondary.Color.ToAbgr32()!=Colors.Red.ToAbgr32())throw new Exception("secondary");
            PickColor(300,300,false);
            if(ink.Color.ToAbgr32()!=Colors.Red.ToAbgr32())throw new Exception("transparent");
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();
            Vector2 Pos(int x,int y)=>Origin+new Vector2(x,y)*CanvasScale;
            _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Right,Pressed=true,Position=Pos(150,150)});
            if(ink.Color!=Colors.Red||!rightPicking)throw new Exception("right click");
            _Input(new InputEventMouseMotion{Position=Pos(250,150)});
            _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Right,Pressed=false,Position=Pos(250,150)});
            if(ink.Color!=Colors.Blue||rightPicking||pickFeedbackVisible)throw new Exception("right drag");
            fingerHold.Select(0);bucket=false;
            Contact(new InputEventScreenTouch{Index=7,Pressed=true,Position=Pos(150,150)},100);
            PollFingerPicker(650);
            if(pickerId!=7||ink.Color!=Colors.Red)throw new Exception("hold pick");
            Drag(new InputEventScreenDrag{Index=7,Position=Pos(250,150),Pressure=1});
            Contact(new InputEventScreenTouch{Index=7,Pressed=false,Position=Pos(250,150)},700);
            if(ink.Color!=Colors.Blue||pickerId!=-1||pickFeedbackVisible)throw new Exception("hold drag");
            EndLog();GD.Print("V02 PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
