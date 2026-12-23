using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private void TestTouch()
    {
        if(allowFinger.ButtonPressed)throw new System.Exception("finger drawing must default off");
        allowFinger.SetPressedNoSignal(true);
        SetAnchorsPreset(LayoutPreset.TopLeft);
        Size=new Vector2(1152,648);LayoutStudio();
        var c=View.GetCenter();
        void Touch(int id,bool state,Vector2 pos,ulong at)=>Contact(new InputEventScreenTouch{Index=id,Pressed=state,Position=pos},at);
        if(InputPressure.Normalize(float.NaN)!=1||InputPressure.Normalize(2)!=1||InputPressure.Normalize(.25f)!=.25f||InputPressure.PenEvidence(1,0,false)||!InputPressure.PenEvidence(1,.2f,false))throw new System.Exception("pressure policy");
        void Slide(int id,Vector2 pos,float atPressure=.5f)=>Drag(new InputEventScreenDrag{Index=id,Position=pos,Pressure=atPressure});
        Touch(0,true,c,0);Touch(0,false,c,60);
        Touch(0,true,c,180);Touch(0,false,c,200);
        bool ok=bucket && !waiting && analysis==null && paper.Pixels.Count==0;
        bool all=true;
        void Checkpoint(string name){if(!ok)GD.Print("touch failed: ",name);all &= ok;ok=true;}
        Checkpoint("double tap");
        bucket=false;
        Touch(0,true,c,300);Touch(1,true,c+new Vector2(100,0),310);
        Slide(1,c+new Vector2(150,0),.5f);
        Touch(1,false,c,340);Touch(0,false,c,360);
        ok &= zoom>1 && paper.Pixels.Count==0;
        Checkpoint("zoom");
        var canvasProbe=(c-Origin)/CanvasScale;
        Touch(0,true,c,400);Slide(0,c+new Vector2(40,0));
        Touch(0,false,c,450);
        int probeX=(int)canvasProbe.X,probeY=(int)canvasProbe.Y;
        bool painted=false;
        for(int y=probeY-10;y<=probeY+10;y++)
            for(int x=probeX;x<=probeX+300;x++)painted |= paper.At(x,y)!=0;
        ok &= painted && paper.At(probeX,probeY+30)==0;
        Checkpoint("stroke");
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
        Checkpoint("fill");
                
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
        Checkpoint("pen guard");
        allowFinger.SetPressedNoSignal(false);
        tip=Tip.Round;
        var fp=(c-Origin)/CanvasScale;
        int fx=(int)fp.X,fy=(int)fp.Y;
        paper.Begin(0xff000000,255);paper.Line(fp.X,fp.Y,20,fp.X,fp.Y,20,Tip.Round);paper.End();
        uint original=paper.At(fx,fy);
        Touch(0,true,c,2500);Slide(0,c+new Vector2(16,0),1);
        ok &= fingerErasing && paper.At(fx,fy)!=original;
        Touch(1,true,c+new Vector2(80,30),2510);
        ok &= !fingerErasing && paper.At(fx,fy)==original;
        Touch(1,false,c,2520);Touch(0,false,c,2530);
        Touch(0,true,c,2600);Slide(0,c+new Vector2(16,0),1);Touch(0,false,c,2650);
        ok &= !fingerErasing && paper.At(fx,fy)!=original && tip==Tip.Round;
        Checkpoint("finger erase and cancellation");
        foreach(var kind in new[]{Tip.Round,Tip.Square,Tip.Marker,Tip.Airbrush,Tip.Eraser}){
            guardUntil=0; // Each case starts with a fresh contact sequence.
            tip=kind;
            Touch(0,true,c,3000);
            Slide(0,c+new Vector2(16,0),1);
            ok &= active==0 && drawing && fingerErasing;
            Slide(0,c+new Vector2(20,0),.15f);
            ok &= drawing && active==0 && penId==0 && !fingerErasing;
            Slide(0,c+new Vector2(30,0),.39f);
            Touch(0,true,c+new Vector2(31,0),3005);
            ok &= drawing && active==0;
            Touch(1,true,c+new Vector2(60,30),3010);
            Slide(0,c+new Vector2(40,0),.4f);
            DispatchInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=false,Position=c});
            Slide(0,c+new Vector2(50,0),.41f);
            Touch(1,false,c,3030);
            Slide(0,c+new Vector2(60,0),.65f);
            ok &= drawing && active==0 && penSamples==5 && mouseDuringPen==1 &&
                last.DistanceTo((c+new Vector2(60,0)-Origin)/CanvasScale)<.01f;
            Touch(0,false,c,3050);
            ok &= !drawing && active<0;
            Checkpoint("late pen "+kind);
        }
        tip=Tip.Round;
        Touch(0,true,c,4000);
        Slide(0,c+new Vector2(20,0),.02f);
        ok &= penId==0 && drawing;
        for(int i=1;i<=4;i++){
            Slide(0,c+new Vector2(20+i*8,0),0);
            ok &= penId==0 && drawing && previousForce<=.00001f;
        }
        Slide(0,c+new Vector2(60,0),.4f);
        ok &= System.Math.Abs(previousForce-.4f)<.00001f;
        Touch(0,false,c,4100);
        ok &= !drawing && penId<0;
        EndLog();
        ok &= all;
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
