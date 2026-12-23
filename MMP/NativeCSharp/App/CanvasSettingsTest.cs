using Godot;
using System;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private void TestCanvasSettings()
    {
        try{
            void Check(bool value,string label){if(!value)throw new Exception(label);}
            testFolder=Path.Combine(Directory.GetCurrentDirectory(),".cache","tmp","canvas-settings-test",Guid.NewGuid().ToString("N"));
            foreach(bool vector in new[]{false,true}){
                var source=new Paper(vector,256,256){Name="probe"};
                if(vector){
                    source.StartVector(new(255,255,Tip.Round,12,0));
                    source.ExtendVector(new(80,90,6,.7f));source.ExtendVector(new(140,90,6,.7f));source.FinishVector();
                }else{
                    source.Begin(255,255);source.Line(80,90,6,140,90,6,Tip.Round);source.End();
                }
                var cropped=source.CropCanvas(60,70,100,60);
                Check(cropped.Width==100&&cropped.Height==60&&cropped.Name=="probe","dimensions");
                Check(cropped.At(40,20)==source.At(100,90)&&cropped.At(40,20)!=0,"translation");
                var expanded=source.CropCanvas(-10,-20,280,300);
                Check(expanded.At(110,110)==source.At(100,90)&&source.At(100,90)!=0,"expansion");
                using var stream=new MemoryStream();Paper.SaveWork(stream,new[]{cropped},0);stream.Position=0;
                Check(Paper.LoadWork(stream).layers[0].At(40,20)==cropped.At(40,20),"round trip");
            }
            bool rejected=false;try{new Paper().CropCanvas(0,0,0,1);}catch(ArgumentOutOfRangeException){rejected=true;}
            Check(rejected,"invalid size");
            tip=Tip.Eraser;pressure.ButtonPressed=true;nonBrushMax=40;
            float low=Radius(.2f),full=Radius(.4f);
            nonBrushMax=80;Check(Radius(.4f)<full&&low<full&&Radius(InputPressure.NormalizeStylus(0))<=.5f,"pressure");
            OpenPressureDialog();
            foreach(var child in GetChildren())if(child is ConfirmationDialog d){d.Hide();d.QueueFree();}
            OpenRenameDialog();
            foreach(var child in GetChildren())if(child is ConfirmationDialog d){d.Hide();d.QueueFree();}
            OpenCropDialog();
            GD.Print("canvas settings PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}


