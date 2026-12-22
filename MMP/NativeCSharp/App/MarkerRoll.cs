using Godot;
using MasiMasiPainter.Core;
using System;
using System.Runtime.InteropServices;
namespace MasiMasiPainter.App;
public partial class Main
{
    [DllImport("__Internal")] private static extern int MMPInstallRoll();
    [DllImport("__Internal")] private static extern float MMPReadRoll(float x,float y);
    private readonly CheckBox rollSync=new(){Text="ペン軸回転に同期",Visible=false};
    private bool rollStroke,rollInstalled;
    private float sampleRoll,correctionRoll;
    private int rollHits,rollMisses;
    private Func<float>? rollFixture;
    private void SyncRollControl(){
        rollSync.Visible=markerPressure.Visible&&OS.GetName()=="iOS";
        if(!rollSync.Visible)return;
        rollSync.SetPressedNoSignal(DetailProfile.MarkerRollSync);
        if(rollSync.ButtonPressed)InstallRoll();
    }
    private void InstallRoll(){
        if(OS.GetName()!="iOS")return;
        try{rollInstalled=MMPInstallRoll()==1;}
        catch(Exception){rollInstalled=false;}
        diagnostics?.Write("marker_roll_install",0,rollInstalled?"ready":"unavailable");
    }
    private void ReadRollInput(InputEvent e){
        if(rollFixture!=null&&e is InputEventMouseMotion){sampleRoll=rollFixture();rollHits++;return;}
        if(e is InputEventMouseButton or InputEventScreenTouch)sampleRoll=0;
        if(e is not InputEventScreenDrag drag||tip!=Tip.Marker||!DetailProfile.MarkerRollSync)return;
        if(rollStroke&&drag.Index!=active)return;
        sampleRoll=0;
        if(!rollInstalled){rollMisses++;return;}
        var uv=drag.Position/GetViewport().GetVisibleRect().Size;
        try{
            float value=MMPReadRoll(uv.X,uv.Y);
            if(value is >=0 and <360){sampleRoll=value;rollHits++;return;}
        }catch(Exception){rollInstalled=false;}
        rollMisses++;
    }
}
