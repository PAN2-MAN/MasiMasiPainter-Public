using Godot;
using System;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private readonly OptionButton works=new(){FitToLongestItem=false,CustomMinimumSize=new(218,34)};
    private string[] files=Array.Empty<string>();
    private string? testFolder;
    private string WorkRoot=>testFolder??(OS.HasFeature("editor")
        ?Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"),"../Results/CSharp/MMP"))
        :OS.GetName()=="iOS"?System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments)
        :ProjectSettings.GlobalizePath("user://MMP"));
    private string WorkFolder=>Path.Combine(WorkRoot,"作品");
    private string DataPath(string category)=>Path.Combine(WorkRoot,"データ",category);
    private string LogFolder=>DataPath("ログ");
    private string workName="";
    private WorkLog? diagnostics;
    private bool savedWork,reportedFailure,reportedRecovery;
    private void StartLog(string? name=null,Stream? opened=null,int version=4,string? newName=null)
    {
        SaveInputPreferences();EndLog();
        loggedMaterials.Clear();
        touchOps.Clear();mouseOps.Clear();tapOp=0;
        savedWork=name!=null;
        workName=name??newName??WorkNames.New(WorkFolder,LogFolder,DateTimeOffset.Now);
        reportedFailure=reportedRecovery=false;
        diagnostics=new WorkLog(Path.Combine(LogFolder,workName+".jsonl"),OS.GetName(),BuildId,Path.Combine(DataPath("診断"),"active.txt"));
        diagnostics.Beat();
        diagnostics.Write("brush_preferences_load",0,brushLoadState);
        diagnostics.Write("input_settings_load",0,inputLoadState+" "+InputState);
        StartMetrics();
        if(!savedWork)diagnostics.Write("create",0,$"{paper.Width}x{paper.Height}");
        bool blank=!savedWork && layers.Count==1 && selected==0 && !paper.IsVector && !paper.IsFolder &&
            paper.Pixels.Count==0 && paper.Paths.Count==0 && journal.UndoCount==0 && !drawing;
        if(opened!=null){ if(backdrop!=""){diagnostics.Write("replay_base",0,"background_excluded");return;}
            if(layers.Exists(l=>l.Caption!=null)){diagnostics.Write("replay_base",0,"text_excluded");return;}
            if(version<4){diagnostics.Write("replay_base",0,"legacy_format");return;}
            try{
                var copy=ReplayBase.Capture(opened,WorkRoot,workName);
                diagnostics.Write("replay_base",copy.Ms,FormattableString.Invariant($"mmp_v1 {copy.Hash} {journal.Revision} {copy.Bytes} {copy.Reused}"));
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException){
                diagnostics.Write("replay_base",0,"snapshot_required");
                diagnostics.Error("snapshot",ex);
            }
            return;
        }
        diagnostics.Write("replay_base",0,blank?$"blank_{paper.Width}x{paper.Height}":"snapshot_required");
        if(blank)TraceReplayLayer("base",0);
    }
    private void EndLog()
    {
        CancelSmooth("session_end");
        EndDrawTracking();
        FlushMetrics(System.Diagnostics.Stopwatch.GetTimestamp());
        diagnostics?.Write("close");diagnostics?.Dispose();diagnostics=null;
    }
    private void ListWorks()
    {
        if(OS.GetName()=="iOS"){
            Directory.CreateDirectory(WorkFolder);
            Directory.CreateDirectory(DataPath("ログ"));
        }
        works.Clear();
        files=Directory.Exists(WorkFolder)?Directory.GetFiles(WorkFolder,"*.mmp"):Array.Empty<string>();
        if(testFolder==null && OS.HasFeature("editor")){
            var legacy=Path.GetFullPath(Path.Combine(WorkRoot,"../Works"));
            if(Directory.Exists(legacy)){
                var combined=new System.Collections.Generic.List<string>(files);
                combined.AddRange(Directory.GetFiles(legacy,"*.mmp"));files=combined.ToArray();
            }
        }
        Array.Sort(files,StringComparer.Ordinal);Array.Reverse(files);
        foreach(var f in files)works.AddItem(Path.GetFileNameWithoutExtension(f));
        works.Disabled=files.Length==0;
    }
    private void WorkAction(Action action)
    {
        try {CancelTap();Finish();action();}
        catch(Exception ex){diagnostics?.Error("work",ex);Result("failed","work_exception");status.Text="作品の操作に失敗しました　"+ex.Message;GD.Print(ex.Message);}
    }
    private void AddWorks()
    {
        var row=Put(head,new HBoxContainer{Position=new(120,10)});
        Btn(row,"作品一覧",()=>ShowHome());
        Btn(row,"作品保存",()=>WorkAction(()=>SaveWorkFile(false)));
        Put(row,works);
        var dialog=new ConfirmationDialog{Title="作品を開く",DialogText="保存していない変更は失われます。選択した作品を開きますか？"};AddChild(dialog);
        var openButton=Btn(row,"開く",()=>{if(works.Selected>=0){dialog.PopupCentered();Result("waiting","open_confirmation");}else Result("rejected","no_work_selected");});
        dialog.Confirmed+=()=>RunCommand(openButton,"open_confirm",()=>WorkAction(()=>OpenWork(files[works.Selected])));
        dialog.Canceled+=()=>diagnostics?.Begin("command","open_cancel");
        Btn(row,"PNG出力",()=>WorkAction(()=>SaveWorkFile(true)));
        AddLogExport(row);
        if(OS.GetCmdlineUserArgs().Length>0)StartLog();
        WorkAction(ListWorks);
        foreach(var arg in OS.GetCmdlineUserArgs())
            if(arg=="--save-test" || arg=="--load-test")Callable.From(()=>TestWork(arg=="--save-test")).CallDeferred();
    }
    private byte[] EncodePng()
    {
        using var image=Image.CreateFromData(paper.Width,paper.Height,false,Image.Format.Rgba8,Paper.FlattenWhite(WithBackdrop(layers)));
        var bytes=image.SavePngToBuffer();
        if(bytes.Length==0)throw new IOException("PNG変換失敗");
        return bytes;
    }
    private void SaveWorkFile(bool png)
    {
        if(png && OS.GetName()=="iOS"){ExportPhoto();return;}
        var timer=System.Diagnostics.Stopwatch.StartNew();
        string folder=png?DataPath("画像出力"):WorkFolder;
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,workName+(png?".png":".mmp"));
        if(png)for(int i=2;File.Exists(path);i++)path=Path.Combine(folder,workName+"-"+i+".png");
        string tempDir=DataPath("一時保存");Directory.CreateDirectory(tempDir);
        string temp=Path.Combine(tempDir,Guid.NewGuid().ToString("N")+".tmp");
        using(var output=new FileStream(temp,FileMode.CreateNew, System.IO.FileAccess.Write))
        {
            if(png)output.Write(EncodePng());
            else Paper.SaveWork(output,layers,selected,backdrop);
        }
        if(!png && savedWork && File.Exists(path)){
            Directory.CreateDirectory(DataPath("バックアップ"));
            File.Replace(temp,path,Path.Combine(DataPath("バックアップ"),workName+".bak"));
        }else File.Move(temp,path);
        diagnostics?.Write(png?"png":"save",timer.Elapsed.TotalMilliseconds);
        Result("saved",png?"png_file":"work_file");
        if(!png){savedWork=true;ListWorks();works.Select(Array.IndexOf(files,path));}
        status.Text="保存済み　"+path;
    }
    private void TestWork(bool write)
    {
        testFolder=Path.Combine(Path.GetTempPath(),"MMP-S3V12R-check");
        try
        {
            if(write)
            {
                StartLog();AddVector();RefreshLayers();
                paper.StartVector(new(255,255,Tip.Round,10,0));
                paper.ExtendVector(new(50,50,5,.7f));paper.FinishVector();
                SaveWorkFile(false);SaveWorkFile(false);SaveWorkFile(true);
                EndLog();
                if(!File.Exists(Path.Combine(LogFolder,workName+".jsonl")) || !File.Exists(Path.Combine(DataPath("バックアップ"),workName+".bak")))throw new IOException("D01 log or backup");
                string source=Path.Combine(WorkFolder,workName+".mmp");
                string previous=testFolder!;
                testFolder=Path.Combine(previous,"transfer",Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(WorkFolder);
                File.Copy(source,Path.Combine(WorkFolder,workName+".mmp"));
                ListWorks();OpenWork(files[0]);EndLog();
                if(!paper.IsVector || !File.Exists(Path.Combine(LogFolder,workName+".jsonl")))throw new IOException("D01 migration");
                testFolder=previous;GD.Print("D01 migration true");
            }
            ListWorks();OpenWork(files[0]);
            var png=Directory.GetFiles(DataPath("画像出力"),"*.png");Array.Sort(png);
            using var image=Image.LoadFromFile(png[^1]);
            bool ok=paper.IsVector && paper.Shapes[0].Points[0].Pressure==.7f && image.GetWidth()==5000 && image.GetPixel(50,50)==Colors.Red;
            GD.Print("S2 files ",ok);GetTree().Quit(ok?0:1);
        }
        catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
    private void OpenWork(string path)
    {
        var timer=System.Diagnostics.Stopwatch.StartNew();
        using var input=File.OpenRead(path);
        var work=Paper.LoadWork(input,out int version,out string bg);
        var prepared=PrepareBackdrop(bg,work.layers[0]);
        string prior=diagnostics?.OperationKey??"";
        diagnostics?.Write("load_switch");
        EndLog();
        ClearLasso();ClearSelection();ResetTouches();journal.Clear();cache.Clear();removed=null;
        layers.Clear();layers.AddRange(work.layers);selected=work.selected;
        UseBackdrop(bg,prepared);zoom=1;offset=Vector2.Zero;RefreshLayers();
        StartLog(Path.GetDirectoryName(path)==WorkFolder?Path.GetFileNameWithoutExtension(path):null,input,version);
        using var trace=diagnostics?.Use(diagnostics.Begin("open","from="+prior));
        RecordLayers();RecordState("load");
        diagnostics?.Write("load",timer.Elapsed.TotalMilliseconds);
        Result("loaded","work_file");
        status.Text="読み込み済み　"+Path.GetFileName(path);
    }
}
