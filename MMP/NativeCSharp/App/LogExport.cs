using Godot;
using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;
public partial class Main
{
    private async void TestLogBundle(HBoxContainer row,ConfirmationDialog dialog,CheckBox include)
    {
        try{
            testFolder=Path.Combine(Path.GetTempPath(),"S3V12R",Guid.NewGuid().ToString("N"));
            StartLog();
            diagnostics!.Begin("attempt","test");diagnostics.Highlight();
            var button=row.GetChild<Button>(-1);
            button.EmitSignal(Button.SignalName.Pressed);
            if(!dialog.Visible || include.ButtonPressed || !include.Disabled)throw new Exception("default");
            dialog.EmitSignal(AcceptDialog.SignalName.Confirmed);
            for(int i=0;i<600 && dialog.Visible;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(dialog.Visible)throw new Exception(status.Text);
            var path=Directory.GetFiles(DataPath("書き出し"),"*.zip")[0];
            using var zip=System.IO.Compression.ZipFile.OpenRead(path);
            if(zip.Entries.Count!=2 || zip.GetEntry(workName+".jsonl")==null)throw new Exception("archive");
            EndLog();
            if(!File.ReadAllText(Path.Combine(LogFolder,workName+".jsonl")).Contains("saved rows="))throw new Exception("missing result");
            GD.Print("S3V12R export PASS ",path);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
    private void AddLogExport(HBoxContainer row)
    {
        var dialog=new ConfirmationDialog{Title="検証データを書き出す",OkButtonText="ZIPを作成",CancelButtonText="閉じる",DialogHideOnOk=false};
        AddChild(dialog);
        var box=new VBoxContainer{CustomMinimumSize=new(380,0)};
        dialog.AddChild(box);
        var list=Put(box,new OptionButton{FitToLongestItem=false});
        var include=Put(box,new CheckBox{Text="最後に保存した作品も含める"});
        var bases=Put(box,new CheckBox{Text="再生用に過去の開始作品も含める"});
        var note=Put(box,new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart});
        var names=new List<string>();
        bool busy=false;
        long parent=0;
        void RefreshChoice(){
            include.ButtonPressed=bases.ButtonPressed=false;
            bases.Disabled=list.Selected<0 || !Directory.Exists(ReplayBase.Folder(WorkRoot,names[list.Selected]));
            include.Disabled=list.Selected<0 || !File.Exists(Path.Combine(WorkFolder,names[list.Selected]+".mmp"));
            note.Text="操作ログには入力位置・筆圧などが含まれます。\n未保存の描画は作品ファイルに含まれません。\n保存先　データ／書き出し（自動送信なし）";
        }
        list.ItemSelected+=_=>RefreshChoice();
        Btn(row,"ログ",()=>{
            if(busy){Result("rejected","export_busy");return;}
            parent=diagnostics?.Current??0;
            names.Clear();names.Add(workName);
            try{
                if(Directory.Exists(LogFolder)){
                    foreach(string path in Directory.GetFiles(LogFolder,"*.jsonl")){
                        var stem=Path.GetFileNameWithoutExtension(path);
                        if(stem!=workName)names.Add(stem);
                    }
                }
            }catch(IOException ex){diagnostics?.Error("log_list",ex);Result("failed","log_list");status.Text="ログ一覧を取得できません";return;}
            names.Sort(1,names.Count-1,StringComparer.Ordinal);names.Reverse(1,names.Count-1);
            list.Clear();
            foreach(string name in names)
                list.AddItem(name+(name==workName?"（現在）":diagnostics?.PreviousInterrupted is string prior && prior.Length>33 && prior[33..]==name?"（前回中断）":""));
            list.Select(0);RefreshChoice();
            // Give wrapped text a usable width before measuring the dialog.
            var viewport=GetViewport().GetVisibleRect().Size;
            var scale=GetWindow().ContentScaleFactor;
            var available=viewport/Math.Max(1,scale);
            var size=new Vector2(Math.Min(440,available.X*.9f),Math.Min(260,available.Y*.85f));
            box.CustomMinimumSize=new Vector2(Math.Max(1,size.X-48),0);
            dialog.PopupCentered((Vector2I)size);
            Result("waiting","export_choice");
        });
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--export-test"))
            Callable.From(()=>TestLogBundle(row,dialog,include)).CallDeferred();
        dialog.Canceled+=()=>{
            if(busy)return;
            using var scope=diagnostics?.Use(parent);
            Result("canceled","export_dialog");
        };
        dialog.Confirmed+=async ()=>{
            if(busy || list.Selected<0 || diagnostics==null)return;
            var log=diagnostics;
            string name=names[list.Selected],root=WorkRoot;
            bool withWork=include.ButtonPressed,withBases=bases.ButtonPressed,current=name==workName;
            long op=log.Begin("export_start",$"current={current} saved_work={withWork} bases={withBases} lost={log.Lost}",parent);
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            busy=true;
            dialog.GetOkButton().Disabled=dialog.GetCancelButton().Disabled=list.Disabled=include.Disabled=bases.Disabled=true;
            note.Text="ZIPを作成しています…";
            try{
                long? length=current?await log.SnapshotLength():null;
                var result=await Task.Run(()=>LogBundle.Create(root,name,withWork,length,withBases));
                if(log!=diagnostics)return;
                using var scope=log.Use(op);
                log.Write("export_end",System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds,$"saved rows={result.Rows} skipped={result.Skipped} marks={result.Marks}");
                Result("saved","export_zip");
                status.Text=$"データ／書き出し／{Path.GetFileName(result.Path)}　印 {result.Marks} 件　除外 {result.Skipped} 行";
                dialog.Hide();
            }catch(Exception ex){
                if(log!=diagnostics)return;
                using var scope=log.Use(op);
                log.Error("export",ex);log.Write("export_end",System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds,"failed");
                Result("failed","export_zip");
                note.Text=status.Text="書き出せませんでした。ログ・作品の有無と空き容量を確認してください。";
            }finally{
                busy=false;
                if(IsInstanceValid(dialog)){
                    dialog.GetOkButton().Disabled=dialog.GetCancelButton().Disabled=list.Disabled=false;
                    bases.Disabled=!Directory.Exists(ReplayBase.Folder(root,name));
                    include.Disabled=!File.Exists(Path.Combine(root,"作品",name+".mmp"));
                }
            }
        };
    }
}
