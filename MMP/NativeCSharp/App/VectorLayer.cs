using Godot;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private void AddVector()
    {
        ClearSelection();
        var next=new Paper(true,paper.Width,paper.Height);
        layers.Insert(++selected,next);
        brushTool.ButtonPressed=true;
        brushTool.EmitSignal(Button.SignalName.Pressed);
    }

    private void TestVector()
    {
        SetAnchorsPreset(LayoutPreset.TopLeft);Size=new Vector2(1152,648);LayoutStudio();
        var raster=paper;
        AddVector();RefreshLayers();
        var v=paper;
        var p=Origin+Vector2.One*2500*CanvasScale;
        Pointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=p,Pressed=true});
        Pointer(new InputEventMouseMotion{Position=p+new Vector2(25,0),Pressure=.6f});
        Pointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=p,Pressed=false});
        bool ok=v.Shapes.Count==1 && v.Shapes[0].Points[^1].Pressure==.6f && v.At(2500,2500)!=0;
        GD.Print("Vector input: ",ok," objects=",v.Shapes.Count);
        selector.EmitSignal(OptionButton.SignalName.ItemSelected,0L);
        ok &= paper==raster && paper.Pixels.Count==0;
        selector.EmitSignal(OptionButton.SignalName.ItemSelected,1L);
        History(false);
        ok &= paper==v && v.Shapes.Count==0 && v.At(2500,2500)==0;
        History(true);
        ok &= v.Shapes.Count==1 && v.At(2500,2500)!=0 && raster.Pixels.Count==0;
        SelectionMode(false);
        Contact(new InputEventScreenTouch{Index=1,Pressed=true,Position=p},100);
        Contact(new InputEventScreenTouch{Index=1,Pressed=false,Position=p},150);
        ok &= selection.Contains((0,-1)) && !waiting;
        v.Restyle(selection,255,30,128);
        ok &= v.Shapes[0].Style.Width==30 && v.Shapes[0].Style.Alpha==128;
        v.Locked=true;History(false);ok &= v.Shapes[0].Style.Width==30;
        v.Locked=false;History(false);ok &= v.Shapes[0].Style.Width==12;
        selection.Add((0,-1));lassoPaint=true;
        layers.Insert(++selected,v.Duplicate());RefreshLayers();
        ok &= selection.Count==0 && !lassoPaint;
        var target=paper;
        bucket=true;tapFill.ButtonPressed=true;ink.Color=Colors.Red;
        queued=Origin+new Vector2(2600,2700)*CanvasScale;
        PrepareTap();
        ok &= vectorAnalysis!=null;
        confirmed=true;FinishConfirmed();
        GD.Print("preview result ",target.Shapes[0].IsFill," pixel ",target.At(2600,2700)," prior ",ok);
        ok &= target.Shapes[0].IsFill && target.At(2600,2700)==0xff0000ff;
        History(false);
        PrepareTap();CancelTap();
        ok &= vectorAnalysis==null && !confirmed;
        bucket=false;
        GD.Print("V10 vector touch: ",ok);
        paper.StartVector(new(0,255,Tip.Round,4,0));
        foreach(var pt in new Vector2[]{new(2400,2400),new(3000,2400),new(3000,2800),new(2400,2800),new(2400,2400)})
            paper.ExtendVector(new(pt.X,pt.Y,2,1));
        paper.FinishVector();
        bucketTool.EmitSignal(Button.SignalName.Pressed);
        ink.Color=Colors.Red;
        Pointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=Origin+new Vector2(2600,2700)*CanvasScale});
        ok &= paper.Shapes[0].IsFill && paper.At(2600,2700)==0xff0000ff && paper.At(2300,2700)==0;
        History(false);ok &= paper.At(2600,2700)==0;
        var originalLayer=paper;
        LayerChange(()=>{var next=new Paper(false,paper.Width,paper.Height);layers.Insert(++selected,next);});
        var addedLayer=paper;
        addedLayer.Begin(0,255);
        addedLayer.Line(10,10,2,10,10,2,Tip.Round);
        addedLayer.End();
        LayerChange(()=>addedLayer.Locked=true);
        History(false);ok &= !addedLayer.Locked;
        History(false);ok &= addedLayer.At(10,10)==0;
        History(false);ok &= paper==originalLayer && !layers.Contains(addedLayer);
        History(true);History(true);History(true);
        ok &= paper==addedLayer && addedLayer.Locked && addedLayer.At(10,10)!=0;
        GD.Print("H03 vector and layers: ",ok);
        GetTree().Quit(ok?0:1);
    }
}

