using Godot;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private bool fingerErasing;
    private Tip fingerPriorTip;
    private (double size,double opacity,bool pressure) fingerPriorEraser;
    private (double size,double opacity,bool pressure) fingerPriorControls;

    private bool BeginFingerErase(int id,Vector2 start)
    {
        if(fingerErasing||drawing||!CanPaint()||paper.AlphaLock)return false;
        fingerPriorTip=tip;fingerPriorEraser=eraserSettings;
        fingerPriorControls=(spin.Value,alpha.Value,pressure.ButtonPressed);
        tip=Tip.Eraser;
        pressure.SetPressedNoSignal(false);
        bool wasBucket=bucket;bucket=false;
        try{Pointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=start});}
        finally{bucket=wasBucket;}
        if(!drawing){RestoreFingerEraseTool();return false;}
        fingerErasing=true;active=id;
        diagnostics?.Write("finger_erase_start_v1",0,"touch");
        return true;
    }

    private void RestoreFingerEraseTool()
    {
        tip=fingerPriorTip;
        eraserSettings=fingerPriorEraser;
        spin.Value=fingerPriorControls.size;alpha.Value=fingerPriorControls.opacity;
        pressure.ButtonPressed=fingerPriorControls.pressure;
    }

    private void EndFingerErase(bool cancel,string reason)
    {
        if(!fingerErasing)return;
        using var trace=diagnostics?.Use(strokeOp);
        fingerErasing=false;
        if(cancel){
            if(paper.IsVector){erasingVector=false;eraseGesture.Clear();}
            else{
                paper.RewindLiveRaster();
                paper.BrushBlend="default";paper.BrushAntialias=false;
                stamps=null;roundPen=null;airPath=null;texturePath=null;
            }
            drawing=pending=false;strokeOp=0;
            diagnostics?.Write("finger_erase_cancel_v1",0,reason);
            QueueRedraw();
        }else{
            diagnostics?.Write("finger_erase_end_v1",0,reason);
            Finish(reason);
        }
        active=-1;RestoreFingerEraseTool();
    }
}
