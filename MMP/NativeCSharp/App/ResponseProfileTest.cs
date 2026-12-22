using Godot;
using System;
using System.IO;
using System.Linq;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestResponseProfiles()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),"R54",Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            void Select(string label){
                var button=FindChildren("*","Button",true,false).OfType<Button>().First(b=>b.Text==label);
                button.EmitSignal(BaseButton.SignalName.Pressed);
            }
            Select("丸ペン");string roundKey=ResponseKey;
            Response.WidthPressure.Enabled=true;
            Response.WidthPressure.Set(new[]{new CurvePoint(0,25),new CurvePoint(100,25)});
            Select("四角ブラシ");string squareKey=ResponseKey;
            if(roundKey==squareKey||Response.WidthPressure.Enabled)throw new Exception("profile isolation");
            Response.WidthPressure.Enabled=true;
            Response.WidthPressure.Set(new[]{new CurvePoint(0,50),new CurvePoint(100,50)});
            Response.AlphaPressure.Enabled=true;
            Response.AlphaPressure.Minimum=0;
            Response.AlphaPressure.Set(new[]{new CurvePoint(0,40),new CurvePoint(100,40)});
            SaveResponses();responses.Clear();LoadResponses();
            Select("丸ペン");
            if(Math.Abs(Response.WidthFactor(1,0)-.25f)>1e-5f)throw new Exception("round profile");
            Select("四角ブラシ");
            if(Math.Abs(Response.WidthFactor(1,0)-.5f)>1e-5f||
               Math.Abs(Response.AlphaFactor(1,0)-.4f)>1e-5f)throw new Exception("square profile");
            spin.Value=40;alpha.Value=100;
            var pos=Origin+new Vector2(2000,2000)*CanvasScale;
            _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=pos,Pressed=true});
            for(int i=1;i<=5;i++)_Input(new InputEventMouseMotion{Position=pos+new Vector2(i*5,0),Pressure=1});
            _Input(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=pos,Pressed=false});
            if(paper.Paths.Count==0||paper.Paths[^1].Radii.Count==0||
               Math.Abs(paper.Paths[^1].Radii[^1]-10)>1e-4f)throw new Exception("square radius");
            if((paper.At(2000,2000)>>24)!=102)throw new Exception("square opacity");
            tip=Tip.Eraser;
            if(Response.WidthPressure.Enabled||Response.AlphaPressure.Enabled)throw new Exception("eraser profile");
            tip=Tip.Square;
            if(Math.Abs(Response.WidthFactor(1,0)-.5f)>1e-5f)throw new Exception("restored square");
            EndLog();GD.Print("R54 response profiles PASS ",testFolder);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
