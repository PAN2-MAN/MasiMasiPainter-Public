using Godot;
using System;
using System.Linq;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private async void TestBrushSettings()
    {
        try {
            if(squareSpacing.Value!=50 || new BrushDetailProfile().RoundSpacing!=10 || rainbowEdge.Value!=20)
                throw new Exception("brush spacing defaults");
            if(bubbleFillRatio.Value!=80 || !BrushDetailProfile.CreateDefault(MasiMasiPainter.Core.Tip.Bubble).FixedColors ||
                BrushDetailProfile.CreateDefault(MasiMasiPainter.Core.Tip.Round).FixedColors)
                throw new Exception("bubble defaults");
            var softDefaults=BrushDetailProfile.CreateDefault(Tip.SoftOutline);
            if(BrushDetailProfile.CreateDefault(Tip.Airbrush).AdjustDensity||
                !BrushDetailProfile.CreateDefault(Tip.GrainAir).AdjustDensity)
                throw new Exception("airbrush density defaults");
            if(softWidth.Value!=50||!softDefaults.FixedColors||softDefaults.FixedMain!=0xffffffffu||
                softDefaults.FixedSub!=0xfffa80ffu||SoftEdgePixels(20,20)!=4||SoftEdgePixels(40,20)!=8)
                throw new Exception("soft outline percent");
            testFolder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"brush-settings",Guid.NewGuid().ToString("N"));
            TestDetailPixels();
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();
            var oldTip=tip;var oldPreset=activePreset;var oldSoftSub=secondary.Color;var oldSoftMain=ink.Color;
            tip=Tip.SoftOutline;activePreset="ぼかしフチペン";
            var softProfile=DetailProfile;bool oldFixed=softProfile.FixedColors,oldSwap=softProfile.SwapColors;
            secondary.Color=Colors.Blue;ink.Color=Colors.Red;softProfile.FixedColors=false;softProfile.SwapColors=false;
            if(DetailSubColor()!=Colors.Blue.ToAbgr32()||DetailMainColor()!=Colors.Red.ToAbgr32())
                throw new Exception("soft outline palette colors");
            softProfile.FixedColors=oldFixed;softProfile.SwapColors=oldSwap;
            tip=oldTip;activePreset=oldPreset;secondary.Color=oldSoftSub;ink.Color=oldSoftMain;
            System.IO.Directory.CreateDirectory(testFolder);
            using(var png=Image.CreateEmpty(2,2,false,Image.Format.Rgba8)){
                png.Fill(Colors.Black);
                string path=System.IO.Path.Combine(testFolder,"sample.png");
                if(png.SavePng(path)!=Error.Ok)throw new Exception("material test png");
                var dialogs=GetChildren().OfType<FileDialog>().ToArray();
                if(dialogs.Length<2)throw new Exception("material dialogs");
                dialogs[0].EmitSignal(FileDialog.SignalName.FileSelected,path);
                dialogs[1].EmitSignal(FileDialog.SignalName.FileSelected,path);
                if(FindMaterial(DetailProfile.TipMaterial,"tip")==null||FindMaterial(DetailProfile.PaperMaterial,"paper")==null)
                    throw new Exception("material import");
                materialLibrary.Clear();LoadMaterialLibrary();
                if(FindMaterial(DetailProfile.TipMaterial,"tip")==null||FindMaterial(DetailProfile.PaperMaterial,"paper")==null)
                    throw new Exception("material reload");
                DetailProfile.TipMaterial=DetailProfile.PaperMaterial="";
            }
            Button ButtonNamed(string name)=>FindChildren("*","Button",true,false).OfType<Button>().First(b=>b.Text==name);
            void Click(string name)=>ButtonNamed(name).EmitSignal(BaseButton.SignalName.Pressed);
            if(paletteGrid.Columns!=10||paletteButtons.Count!=paletteColors.Count||paletteColors.Count<50)
                throw new Exception("palette grid");
            if(paletteButtons[0].GetChildCount()!=0||
                paletteButtons[0].GetThemeStylebox("normal") is not StyleBoxFlat rounded||
                rounded.CornerRadiusTopLeft==0)throw new Exception("rounded palette");
            var edgePaper=new MasiMasiPainter.Core.Paper();
            const int n=MasiMasiPainter.Core.Paper.Tile;
            var pixels=new uint[n*n];pixels[n+1]=0xff00dfff;
            edgePaper.Pixels[(0,0)]=pixels;
            var adjacent=new uint[n*n];adjacent[0]=0xff00dfff;
            edgePaper.Pixels[(1,0)]=adjacent;
            if(PrepareDisplayTile(edgePaper,(0,0),pixels)||displayPixels[0]!=0x0000dfff||
                displayPixels[n+1]!=pixels[n+1]||pixels[0]!=0)throw new Exception("display edge");
            if(displayPixels[n-1]!=0x0000dfff)throw new Exception("tile edge");
            if(!mainSlot.IsVisibleInTree()||!subSlot.IsVisibleInTree()||!quickAlphaPressure.IsVisibleInTree())
                throw new Exception("color controls");
            var oldInk=ink.Color;var oldSub=secondary.Color;
            paletteButtons[4].EmitSignal(BaseButton.SignalName.Pressed);
            SyncColorAndQuickControls();
            if(ink.Color!=paletteColors[4])throw new Exception("palette selection");
            subSlot.EmitSignal(BaseButton.SignalName.Pressed);
            SetWheelColor(Colors.CornflowerBlue);SyncColorAndQuickControls();
            if(secondary.Color!=Colors.CornflowerBlue||!subColorActive)throw new Exception("sub color");
            mainSlot.EmitSignal(BaseButton.SignalName.Pressed);
            SetWheelColor(oldInk);secondary.Color=oldSub;SyncColorAndQuickControls();
            if(ink.Color!=oldInk||secondary.Color!=oldSub)throw new Exception("color restore");
            if(!ButtonNamed("ブラシ設定").IsVisibleInTree())throw new Exception("settings entry");
            Click("ブラシ設定");
            if(!ButtonNamed("ブラシ一覧へ").IsVisibleInTree()||ButtonNamed("ブラシ設定").IsVisibleInTree())throw new Exception("settings page");
            var back=ButtonNamed("ブラシ一覧へ");
            if(!pressure.IsVisibleInTree()||!quickAlphaPressure.IsVisibleInTree())throw new Exception("common controls hidden");
            var row=back.GetParent();
            if(ButtonNamed("並べ替え").GetParent()!=row||ButtonNamed("ブラシ設定").GetParent()!=row||
                ButtonNamed("並べ替え").GetIndex()>=ButtonNamed("ブラシ設定").GetIndex())throw new Exception("footer order");
            spin.Value=5000;alpha.Value=42;
            Click("ブラシ一覧へ");
            if(!ButtonNamed("ブラシ設定").IsVisibleInTree()||back.IsVisibleInTree())throw new Exception("return page");
            Click("マーカー");Click("ブラシ設定");
            if(!markerPressure.Visible||angle.Visible!=true)throw new Exception("marker settings");
            foreach(string name in new[]{"▸ ブラシ固有の設定","▸ 合成と描画品質","▸ 不透明度","▸ 濃度","▸ 太さ","▸ 入力と指の操作","▸ 線の補正"})ButtonNamed(name).ButtonPressed=true;
            foreach(var check in FindChildren("*","CheckBox",true,false).OfType<CheckBox>().Where(c=>c.IsVisibleInTree()&&
                c.Text is "筆圧を参照" or "ペンを倒した角度を参照" or "ペン軸の向きを参照" or "描く速度を参照").ToArray())
                check.ButtonPressed=true;
            for(int i=0;i<4;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var minimum=brushSettingsScroll.FindChildren("*","Label",true,false).OfType<Label>()
                .First(l=>l.IsVisibleInTree()&&l.Text.StartsWith("最小出力"));
            var minSlider=(HSlider)minimum.GetParent().GetChild(minimum.GetIndex()+1);
            minSlider.Value=25;
            if(Response.AlphaPressure.Minimum!=25)throw new Exception("minimum output control");
            var viewport=brushSettingsScroll.GetGlobalRect();
            var panel=left.GetGlobalRect();
            if(viewport.Position.X<panel.Position.X-1||viewport.End.X>panel.End.X+1)
                throw new Exception($"settings viewport {viewport} outside panel {panel}");
            foreach(var control in brushSettingsScroll.FindChildren("*","Control",true,false).OfType<Control>()){
                if(!control.IsVisibleInTree()||control is ScrollBar)continue;
                var rect=control.GetGlobalRect();
                if(rect.Position.X<viewport.Position.X-1||rect.End.X>viewport.End.X+1)
                    throw new Exception($"settings width {control.GetClass()} {control.Name}: {rect} viewport {viewport}");
            }
            Click("ブラシ一覧へ");
            GD.Print("Brush settings navigation PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }

    private static void TestDetailPixels(){
        var p=new MasiMasiPainter.Core.Paper(false,80,80);
        p.Begin(0xff0000ff,255);p.Line(20,20,8,20,20,8,MasiMasiPainter.Core.Tip.Round);p.End();
        p.BrushBlend="multiply";p.Begin(0xffff0000,255);
        p.Line(20,20,8,20,20,8,MasiMasiPainter.Core.Tip.Round);p.End();
        if(p.At(20,20)!=0xff000000)throw new Exception("multiply");
        p.BrushBlend="default";p.BrushAntialias=true;
        p.Begin(0xff00ff00,255);p.EllipseStamp(48.2f,45.3f,12,9,.3f);p.End();
        bool edge=false;
        for(int y=30;y<60;y++)for(int x=32;x<65;x++){
            uint a=p.At(x,y)>>24;if(a>0&&a<255)edge=true;
        }
        if(!edge)throw new Exception("antialias coverage");
        var profile=new BrushDetailProfile{Multiplier=3,MinimumWidth=20,WidthPressureMax=50,StrongOpacity=60};
        if(!profile.Valid()||Math.Abs(profile.Width(.25f,0,0)-.6f)>.001f||
            Math.Abs(profile.Opacity(1,0,0)-.6f)>.001f)throw new Exception("detail profile");
        var json=System.Text.Json.JsonSerializer.Serialize(profile);
        var restored=System.Text.Json.JsonSerializer.Deserialize<BrushDetailProfile>(json);
        if(restored==null||!restored.Valid()||restored.Multiplier!=3)throw new Exception("detail persistence");
        var response=new MasiMasiPainter.Core.BrushResponse();
        response.AlphaPressure.Enabled=true;response.AlphaPressure.Minimum=25;
        if(Math.Abs(response.AlphaFactor(.5f,0)-.625f)>.001f||response.AlphaFactor(0,0)!=0)
            throw new Exception("minimum opacity");
        response.AlphaPressure.Enabled=false;response.AlphaSpeed.Enabled=true;response.AlphaSpeed.Minimum=30;
        response.AlphaSpeed.Set(new[]{new MasiMasiPainter.Core.CurvePoint(0,0),new MasiMasiPainter.Core.CurvePoint(100,100)});
        if(Math.Abs(response.AlphaFactor(1,500)-.65f)>.001f)throw new Exception("minimum speed opacity");
        uint Water(int mode){
            var sheet=new MasiMasiPainter.Core.Paper(false,80,80);
            sheet.Begin(0xff0000ff,255);sheet.Line(25,40,25,25,40,25,MasiMasiPainter.Core.Tip.Round);sheet.End();
            sheet.Begin(0xffff0000,255);
            var settings=new MasiMasiPainter.Core.AirbrushSettings(100,0,false,MasiMasiPainter.Core.Tip.Water,
                Wet:new MasiMasiPainter.Core.WetSettings(0,0,0,0,0,0),
                Mix:new MasiMasiPainter.Core.WaterMixSettings(mode,35,70,50,35,true));
            var stroke=new MasiMasiPainter.Core.AirbrushPath(sheet,12,settings);
            stroke.Add(25,40,6,1);stroke.Add(48,40,6,1);stroke.Finish();sheet.End();
            uint hash=0;for(int y=0;y<80;y++)for(int x=0;x<80;x++)hash=unchecked(hash*31+sheet.At(x,y));
            return hash;
        }
        if(Water(0)==Water(2)||Water(2)==Water(3))throw new Exception("water mixing modes");
        uint BleedAt(int mode,float bleed,int x){
            var sheet=new MasiMasiPainter.Core.Paper(false,80,80);
            sheet.Begin(0xff0000ff,255);
            var settings=new MasiMasiPainter.Core.AirbrushSettings(100,0,false,MasiMasiPainter.Core.Tip.Water,
                Wet:new MasiMasiPainter.Core.WetSettings(0,0,0,0,0,0),
                Mix:new MasiMasiPainter.Core.WaterMixSettings(mode,100,100,50,bleed,false));
            var stroke=new MasiMasiPainter.Core.AirbrushPath(sheet,20,settings);
            stroke.Add(40,40,10,1);stroke.Finish();sheet.End();
            return sheet.At(x,40);
        }
        if(BleedAt(3,100,52)==0||BleedAt(3,0,52)!=0||BleedAt(2,100,52)!=0||
           BleedAt(3,100,60)!=0||BleedAt(3,100,40)==0)
            throw new Exception("water bleed extent");
        var sampling=new MasiMasiPainter.Core.WaterMixSettings(3,Bleed:100);
        if(Math.Abs(sampling.SampleRadius(10)-14.7f)>.001f||
           !sampling.ReuseSample(1,0,10)||sampling.ReuseSample(2,0,10))
            throw new Exception("water sample radius and interval");
        uint SampleScene(int scene){
            var sheet=new MasiMasiPainter.Core.Paper(false,120,80);
            sheet.Begin(0xff0000ff,scene==1?80:255);
            if(scene==0)sheet.Line(20,40,1,100,40,1,MasiMasiPainter.Core.Tip.Round);
            else sheet.Line(20,40,22,100,40,22,MasiMasiPainter.Core.Tip.Round);
            sheet.End();
            sheet.Begin(0xffff0000,255);
            var settings=new MasiMasiPainter.Core.AirbrushSettings(100,0,false,MasiMasiPainter.Core.Tip.Water,
                Wet:new MasiMasiPainter.Core.WetSettings(0,0,0,0,0,0),
                Mix:new MasiMasiPainter.Core.WaterMixSettings(2));
            var stroke=new MasiMasiPainter.Core.AirbrushPath(sheet,20,settings);
            stroke.Add(30,40,10,1);stroke.Add(95,40,10,1);stroke.Finish();sheet.End();
            return sheet.At(55,40);
        }
        uint thin=SampleScene(0),transparent=SampleScene(1),solid=SampleScene(2);
        if(thin==transparent||transparent==solid||thin==solid)throw new Exception("water sample scenes");
        foreach(int steps in new[]{2,3}){
            int count=0;
            for(int y=-steps;y<=steps;y++)for(int x=-steps;x<=steps;x++)
                if(MasiMasiPainter.Core.WaterMixSettings.InSampleDisk(x,y,steps))count++;
            if(count!=(steps==2?13:29))throw new Exception("water sample disk");
        }
        foreach(int mode in new[]{1,2,3}){
            var result=new MasiMasiPainter.Core.WaterMixSettings(mode).Carry(
                new(255,0,0),new(0,0,255),.5f,new(0,255,0),.7f,4,20);
            float expectedAlpha=mode==1?.7f:.65206687f;
            if(System.Numerics.Vector3.Distance(result.Color,new(48.752496f,160.97733f,90.54035f))>.001f||
                Math.Abs(result.Alpha-expectedAlpha)>.00001f)throw new Exception("web carry reference");
        }
        uint MixHash(float amount,float density,float stretch){
            var sheet=new MasiMasiPainter.Core.Paper(false,120,80);
            sheet.Begin(0xff0000ff,255);
            sheet.Line(20,40,14,75,40,14,MasiMasiPainter.Core.Tip.Round);sheet.End();
            sheet.Begin(0xffff0000,220);
            var settings=new MasiMasiPainter.Core.AirbrushSettings(100,0,false,MasiMasiPainter.Core.Tip.Water,
                Wet:new MasiMasiPainter.Core.WetSettings(0,0,0,0,0,0),
                Mix:new MasiMasiPainter.Core.WaterMixSettings(2,amount,density,stretch,0,false));
            var stroke=new MasiMasiPainter.Core.AirbrushPath(sheet,20,settings);
            stroke.Add(30,40,10,1);stroke.Add(100,40,10,1);stroke.Finish();sheet.End();
            uint hash=0;for(int y=0;y<80;y++)for(int x=0;x<120;x++)hash=unchecked(hash*31+sheet.At(x,y));
            return hash;
        }
        uint baseline=MixHash(35,70,50);
        if(baseline==MixHash(90,70,50)||baseline==MixHash(35,20,50)||baseline==MixHash(35,70,95))
            throw new Exception("water mix controls");
        foreach(float spacing in new[]{0f,35f,100f}){
            var vector=new MasiMasiPainter.Core.Paper(true,80,80);
            var pen=new MasiMasiPainter.Core.RoundPenSettings(100,false,2,0,20,true,false,spacing);
            vector.StartVector(new(255,255,MasiMasiPainter.Core.Tip.MediRound,8,0,pen));
            vector.ExtendVector(new(10,20,4,1){SampleClock=0});
            vector.ExtendVector(new(60,20,4,1){SampleClock=20001});vector.FinishVector();
            using var stream=new System.IO.MemoryStream();MasiMasiPainter.Core.Paper.SaveWork(stream,new[]{vector},0);stream.Position=0;
            var copy=MasiMasiPainter.Core.Paper.LoadWork(stream).layers[0];
            if(copy.Shapes[0].Style.Pen!=pen||copy.At(30,20)!=vector.At(30,20))throw new Exception("round spacing save");
        }
    }
}
