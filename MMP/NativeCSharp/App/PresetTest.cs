using Godot;
using System;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestPresets(){
        var p=new Paper(false,256,256);
        layers.Clear();layers.Add(p);selected=0;RefreshLayers();
        testFolder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"R07",Guid.NewGuid().ToString("N"));
        StartLog();
        void Press(string name){
            foreach(var child in FindChildren("*","Button",true,false))
                if(child is Button b&&b.Text==name){b.EmitSignal(Button.SignalName.Pressed);return;}
            throw new Exception(name);
        }
        Press("四角ブラシ（黒海苔）");spin.Value=37;alpha.Value=67;
        Press("標準ブラシ");Press("四角ブラシ（黒海苔）");
        if(spin.Value!=37||alpha.Value!=67)throw new Exception("recall");
        roundOoze.Value=5;roundLines.Value=2;roundAlpha.ButtonPressed=true;edgeInk.Color=Colors.Red;
        SwitchMedia(Tip.GrainAir);airFlow.Value=47;SwitchMedia(Tip.CopicBrush);airFlow.Value=61;
        brushSlots.MoveChild(brushButtons[(int)Tip.Pencil],0);
        brushDirty=true;SaveBrushPreferences();
        roundOoze.Value=1;roundLines.Value=0;roundAlpha.ButtonPressed=false;edgeInk.Color=Colors.White;
        media.Clear();airFlow.Value=19;brushSlots.MoveChild(brushButtons[(int)Tip.Pencil],3);
        spin.Value=100;alpha.Value=80;brushValues.Clear();LoadBrushPreferences();
        if(spin.Value!=37||alpha.Value!=67)throw new Exception("restore preferences");
        if(roundOoze.Value!=5||roundLines.Value!=2||!roundAlpha.ButtonPressed||edgeInk.Color!=Colors.Red||
            brushButtons[(int)Tip.Pencil].GetIndex()!=0||airFlow.Value!=61)throw new Exception("brush detail restore");
        SwitchMedia(Tip.GrainAir);if(airFlow.Value!=47)throw new Exception("media restore");
        System.IO.File.WriteAllBytes(BrushFile,new byte[]{1,2});
        LoadBrushPreferences();
        if(!brushLoadState.StartsWith("rejected")||spin.Value!=37)throw new Exception("corrupt preferences");
        var rect=new InkPoint[]{new(40,40,1,1),new(160,40,1,1),new(160,160,1,1),new(40,160,1,1)};
        p.RegionPaint(new InkStyle(255,255,Tip.Round,10,0),polygon:rect);
        View=new Rect2(0,0,288,288);offset=Vector2.Zero;zoom=1;
        Press("拡大\n縮小");
        Vector2 Pos(int x,int y)=>Origin+new Vector2(x,y)*CanvasScale;
        void Drag(int x,int y,int u,int v,bool cancel=false){
            GridPointer(new InputEventMouseButton{Position=Pos(x,y),Pressed=true,ButtonIndex=MouseButton.Left});
            GridPointer(new InputEventMouseMotion{Position=Pos(u,v)});
            if(cancel)AbortGesture();
            GridPointer(new InputEventMouseButton{Position=Pos(u,v),Pressed=false,ButtonIndex=MouseButton.Left});
        }
        Drag(10,10,20,20);
        Drag(160,160,130,130,true);
        if(regionScaleX.Value!=100)throw new Exception("cancel scale");
        Drag(160,160,130,130);
        axisOnly.ButtonPressed=true;Drag(100,100,115,105);
        if(regionScaleX.Value!=50||gridPreview![4].X!=115||gridPreview[4].Y!=100)throw new Exception($"scale {regionScaleX.Value} {gridPreview?[4]}");
        ApplyGrid();
        if(p.At(90,75)==0||p.At(45,45)!=0)throw new Exception("apply");
        p.Travel(false);if(p.At(45,45)==0)throw new Exception("undo");
        p.Travel(true);if(p.At(45,45)!=0)throw new Exception("redo");
        EndLog();GD.Print("R07 PASS "+testFolder);
    }
}
