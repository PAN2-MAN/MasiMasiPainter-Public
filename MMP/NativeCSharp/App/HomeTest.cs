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
                if(loaded.layers[0].Width!=3638 || loaded.layers[0].Height!=5102 || loaded.layers[0].At(3600,5099)==0)
                    throw new Exception("round trip");
            }
            var small=new Paper(false,513,713);
            if(small.FillConnected(512,712,0xff0000ff,255)!=513*713 || small.At(512,712)==0)
                throw new Exception("fill bounds");
            ShowHome();if(files.Length!=1 || homeWorks!.ItemCount!=1)throw new Exception("list");
            for(int i=0;i<180 && homeWorks.GetItemIcon(0)==null;i++)
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(homeWorks.GetItemIcon(0)==null)throw new Exception("missing thumbnail");
            OpenWork(path);
            if(paper.Height!=5102 || paper.At(3600,5099)==0)throw new Exception("open");
            EndLog();GD.Print("MMP home PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
