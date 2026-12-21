using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private void TestTouch()
    {
        SetAnchorsPreset(LayoutPreset.TopLeft);
        Size=new Vector2(1152,648);LayoutStudio();
        var c=View.GetCenter();
        void Touch(int id,bool state,Vector2 pos,ulong at)=>Contact(new InputEventScreenTouch{Index=id,Pressed=state,Position=pos},at);
        if(InputPressure.Normalize(float.NaN)!=1||InputPressure.Normalize(2)!=1||InputPressure.Normalize(.25f)!=.25f||InputPressure.PenEvidence(1,0,false)||!InputPressure.PenEvidence(1,.2f,false))throw new System.Exception("pressure policy");
        void Slide(int id,Vector2 pos,float atPressure=.5f)=>Drag(new InputEventScreenDrag{Index=id,Position=pos,Pressure=atPressure});
        Touch(0,true,c,0);Touch(0,false,c,60);
        Touch(0,true,c,180);Touch(0,false,c,200);
        bool ok=bucket && !waiting && analysis==null && paper.Pixels.Count==0;
        bucket=false;
        Touch(0,true,c,300);Touch(1,true,c+new Vector2(100,0),310);
        Slide(1,c+new Vector2(150,0),.5f);
        Touch(1,false,c,340);Touch(0,false,c,360);
        ok &= zoom>1 && paper.Pixels.Count==0;
        Touch(0,true,c,400);Slide(0,c+new Vector2(40,0));Touch(0,false,c,450);
        ok &= paper.At(2500,2500)!=0 && paper.At(2500,2505)==0;
        History(false);
        paper.Begin(0,255);
        for(int i=-1;i<=1;i+=2)
        {
            paper.Line(2400,2500+i*100,2,2600,2500+i*100,2,Tip.Round);
            paper.Line(2500+i*100,2400,2,2500+i*100,2600,2,Tip.Round);
        }
        paper.End();
        Touch(0,true,c,700);Touch(0,false,c,760);
        ok &= waiting && paper.At(2500,2500)==0;
        ok &= analysis!=null;
        if(analysis==null)ok=false;
        ConfirmTap();FinishConfirmed();
        ok &= paper.At(2500,2500)!=0 && paper.At(2700,2500)==0;
                
        Touch(1,true,c,1000);Slide(1,c+new Vector2(18,0));
        Touch(2,true,c+new Vector2(30,30),1010);
        ok &= ignored.Contains(2) && active==1;
        Slide(1,c+new Vector2(45,0));Touch(1,false,c,1020);Touch(2,false,c,1050);
        ok &= !waiting && active<0 && ignored.Count==0;
        Touch(1,true,c,1100);Touch(1,false,c,1150);
        ok &= !waiting;
        early.ButtonPressed=false;
        Touch(0,true,c,1400);Touch(0,false,c,1450);
        ok &= waiting && analysis==null;
        CancelTap();
        testFolder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"R34",System.Guid.NewGuid().ToString("N"));
        StartLog();
        tip=Tip.Marker;spin.Value=37;alpha.Value=62;
        tip=Tip.Eraser;spin.Value=24;alpha.Value=88;
        tip=Tip.Marker;
        ok &= spin.Value==37 && alpha.Value==62 && markerPressure.Visible && !pressure.Visible;
        foreach(var kind in new[]{Tip.Airbrush,Tip.Eraser}){
            tip=kind;
            if(kind==Tip.Eraser)ok &= spin.Value==24 && alpha.Value==88 && pressure.Visible;
            Touch(0,true,c,2000);
            Slide(0,c+new Vector2(20,0),1);
            Slide(0,c+new Vector2(25,0),.7f);
            Touch(1,true,c+new Vector2(40,30),2020);
            Slide(0,c+new Vector2(50,0),1);
            ok &= active==0 && drawing && penId==0 && ignored.Contains(1);
            Touch(1,false,c,2040);Touch(0,false,c,2050);
        }
        EndLog();
        GD.Print("R34 logs ",testFolder);
        GD.Print("V10 touch: ",ok);
        if(System.Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--save-test"))
        {
            RenderingServer.ForceDraw();
            SaveTimes();
            GD.Print(status.Text);
            ok &= timings.Count==1 && status.Text.Contains("件保存");
        }
        GetTree().Quit(ok?0:1);
    }
}
