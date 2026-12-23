using Godot;
using System;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private async void TestHome()
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            BuildHome();ShowHome();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            foreach(var field in new[]{homeWidth,homeHeight}){
                var edit=field.GetLineEdit();
                var required=edit.GetThemeFont("font").GetStringSize("8888",fontSize:edit.GetThemeFontSize("font")).X;
                if(!edit.IsVisibleInTree() || edit.Size.X<required+16 || !edit.Text.Contains(((int)field.Value).ToString()))
                    throw new Exception($"size field {edit.Size} {edit.Text}");
            }
            if(homeWidth.Value!=3638 || homeHeight.Value!=5102)throw new Exception("defaults");
            NewCanvas(3638,5102);
            paper.Begin(0xff0000ff,255);paper.Line(3600,5099,3,3600,5099,3,Tip.Round);paper.End();
            if(paper.At(3600,5099)==0)throw new Exception("bottom stroke");
            SaveWorkFile(false);
            string path=Path.Combine(WorkFolder,workName+".mmp");
            using(var input=File.OpenRead(path)){
                var loaded=Paper.LoadWork(input);
                if(loaded.layers[0].Width!=3638 || loaded.layers[0].Height!=5102 || loaded.layers[loaded.selected].At(3600,5099)==0 || loaded.layers[loaded.selected].BlendMode!=LayerBlend.SoftLight)
                    throw new Exception("round trip");
            }
            var small=new Paper(false,513,713);
            if(small.FillConnected(512,712,0xff0000ff,255)!=513*713 || small.At(512,712)==0)
                throw new Exception("fill bounds");
            ShowHome();if(files.Length!=1 || homeImages.Count!=1)throw new Exception("list");
            for(int i=0;i<180 && homeImages[0].Texture==null;i++)
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(homeImages[0].Texture==null)throw new Exception("missing thumbnail");
            if(homeYear==0||homeMonth==0||yearTabs.GetChildCount()==0||monthTabs.GetChildCount()==0)throw new Exception("date tabs");
            OpenWork(path);
            if(paper.Height!=5102 || paper.At(3600,5099)==0)throw new Exception("open");
            NewCanvas(80,100);
            GetWindow().Size=new(1152,648);Size=new(1152,648);LayoutStudio();
            EditBackdrop();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            foreach(var child in GetChildren())if(child is ConfirmationDialog d&&d.Title=="背景を設定"){
                await CheckDialogBounds(d);d.EmitSignal(ConfirmationDialog.SignalName.Canceled);d.Hide();
            }
            if(BackgroundSpec.Read(backdrop).color!="#dc3b86")throw new Exception("cancel");
            var spec=new BackgroundSpec{color="#dc3b86"};
            ApplyBackdrop(spec.Encode());
            if(bottomPaper!.At(0,0)!=new Color(spec.color).ToAbgr32()||paper.Pixels.Count!=0)throw new Exception("solid");
            History(false);if(BackgroundSpec.Read(backdrop).color!="#dc3b86")throw new Exception("background undo");
            History(true);if(bottomPaper==null)throw new Exception("background redo");
            spec.kind="gradient";ApplyBackdrop(spec.Encode());
            if(bottomPaper!.At(0,0)==bottomPaper.At(0,99))throw new Exception("gradient");
            SaveWorkFile(false);string bgPath=Path.Combine(WorkFolder,workName+".mmp");
            OpenWork(bgPath);if(backdrop!=spec.Encode())throw new Exception("background round trip");
            using var testImage=Image.CreateEmpty(2,2,false,Image.Format.Rgba8);
            testImage.Fill(Colors.Red);
            spec.kind="image";spec.image="data:image/png;base64,"+Convert.ToBase64String(testImage.SavePngToBuffer());
            foreach(var mode in new[]{"cover","contain","tile"}){
                spec.fit=mode;ApplyBackdrop(spec.Encode());
                if(bottomPaper!.At(40,50)!=Colors.Red.ToAbgr32())throw new Exception(mode);
            }
            NewCanvas(80,100,manga:true);
            if(BackgroundSpec.Read(backdrop).color!="#ffffff"||!paper.IsVector||!comicDialog.Visible)throw new Exception("manga preset");
            comicDialog.Hide();
            EndLog();GD.Print("MMP home PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
