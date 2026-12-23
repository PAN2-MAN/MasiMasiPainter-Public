using Godot;
using System;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private int nonBrushMax=40;
    private string PressureFile=>Path.Combine(DataPath("設定"),"nonbrush-pressure.bin");
    private void SetupCanvasSettings()
    {
        var panel=Put(options["設定"],new VBoxContainer());
        Put(panel,new Label{Text="作品とキャンバス"});
        Btn(panel,"キャンバスサイズ・クロップ",OpenCropDialog);
        Btn(panel,"作品名を変更",OpenRenameDialog);
        Btn(panel,"ブラシ以外の最大筆圧",OpenPressureDialog);
        if(OS.GetCmdlineUserArgs().Length!=0||DisplayServer.GetName()=="headless")return;
        try{
            if(File.Exists(PressureFile)){
                var bytes=File.ReadAllBytes(PressureFile);
                if(bytes.Length==1&&bytes[0]>=5&&bytes[0]<=100)nonBrushMax=bytes[0];
                else diagnostics?.Write("nonbrush_pressure_load",0,"invalid");
            }
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){diagnostics?.Error("nonbrush_pressure_load",ex);}
    }
    private ConfirmationDialog SettingsDialog(string title,string ok,out VBoxContainer body)
    {
        var d=new ConfirmationDialog{Title=title,OkButtonText=ok,CancelButtonText="キャンセル"};
        diagnostics?.Write("canvas_settings_open",0,title);
        AddChild(d);body=DialogBody(d);d.CloseRequested+=()=>d.QueueFree();
        d.Canceled+=()=>d.QueueFree();return d;
    }
    private SpinBox NumberField(VBoxContainer body,string label,double min,double max,double value)
    {
        Put(body,new Label{Text=label});
        return Put(body,new SpinBox{MinValue=min,MaxValue=max,Step=1,Value=value,AllowGreater=false,AllowLesser=false});
    }
    private void OpenPressureDialog()
    {
        var d=SettingsDialog("ブラシ以外の最大筆圧","閉じる",out var body);
        var label=Put(body,new Label{Text=$"最大筆圧 {nonBrushMax}%"});
        var slider=Put(body,new HSlider{MinValue=5,MaxValue=100,Step=1,Value=nonBrushMax});
        slider.ValueChanged+=v=>{
            nonBrushMax=(int)v;label.Text=$"最大筆圧 {nonBrushMax}%";
            try{
                Directory.CreateDirectory(DataPath("設定"));
                File.WriteAllBytes(PressureFile,new[]{(byte)nonBrushMax});
                diagnostics?.Write("nonbrush_pressure_change",0,$"max={nonBrushMax} saved");
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
                diagnostics?.Error("nonbrush_pressure_save",ex);status.Text="筆圧設定を保存できませんでした";
            }
        };
        d.Confirmed+=()=>d.QueueFree();PopupSizedDialog(d,360,180);
    }
    private void ResumeSettingsLog(Stream snapshot,string name,bool wasSaved)
    {
        StartLog(opened:snapshot,newName:name);savedWork=wasSaved;
        using var trace=diagnostics?.Use(diagnostics.Begin("open","from=settings"));
        RecordLayers();RecordState("load");diagnostics?.Write("load");
        Result("loaded","work_file");diagnostics?.Write("command_end",0,"settings_snapshot");
    }
    private void OpenRenameDialog()
    {
        var d=SettingsDialog("作品名を変更","変更",out var body);
        Put(body,new Label{Text="作品名"});
        var name=Put(body,new LineEdit{Text=workName,MaxLength=80});
        var message=Put(body,new Label());
        d.DialogHideOnOk=false;
        d.Confirmed+=()=>WorkAction(()=>{
            string next=name.Text.Trim();if(next=="")next="無題";
            if(next==workName){d.QueueFree();return;}
            if(next.IndexOfAny(Path.GetInvalidFileNameChars())>=0||next.Contains('/')||next.Contains((char)92)||next.EndsWith('.')||next.EndsWith(' ')){
                message.Text="使用できない文字が含まれています";diagnostics?.Write("work_rename",0,"invalid_name");return;
            }
            string oldPath=Path.Combine(WorkFolder,workName+".mmp"),newPath=Path.Combine(WorkFolder,next+".mmp");
            if(File.Exists(newPath)||File.Exists(Path.Combine(LogFolder,next+".jsonl"))){
                message.Text="同じ名前の作品または記録があります";diagnostics?.Write("work_rename",0,"name_exists");return;
            }
            using var snapshot=new MemoryStream();
            Paper.SaveWork(snapshot,layers,selected,backdrop);snapshot.Position=0;
            bool wasSaved=savedWork;
            if(wasSaved&&File.Exists(oldPath))File.Move(oldPath,newPath);
            else if(wasSaved)wasSaved=false;
            diagnostics?.Write("work_rename",0,"accepted");
            EndLog();ResumeSettingsLog(snapshot,next,wasSaved);
            ListWorks();status.Text="作品名を変更しました";d.QueueFree();
        });
        PopupSizedDialog(d,400,250);name.GrabFocus();
    }
    private void OpenCropDialog()
    {
        var d=SettingsDialog("キャンバスサイズ・クロップ","適用",out var body);
        var x=NumberField(body,"左端（px）",-6000,6000,0);
        var y=NumberField(body,"上端（px）",-6000,6000,0);
        var w=NumberField(body,"幅（px）",1,Paper.Limit,paper.Width);
        var h=NumberField(body,"高さ（px）",1,Paper.Limit,paper.Height);
        Put(body,new Label{Text="絵の大きさを変えずに切り取り、または余白を追加します。適用時に取り消し履歴をリセットします。",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        var message=Put(body,new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart});
        Btn(body,"元の範囲へ",()=>{x.Value=y.Value=0;w.Value=paper.Width;h.Value=paper.Height;});
        d.DialogHideOnOk=false;
        d.Confirmed+=()=>WorkAction(()=>{
            int left=(int)x.Value,top=(int)y.Value,width=(int)w.Value,height=(int)h.Value;
            if(left==0&&top==0&&width==paper.Width&&height==paper.Height){d.QueueFree();return;}
            if(layers.Exists(l=>l.HasEffect||l.Frame!=null)){
                message.Text="コマ割り・効果レイヤーを含む作品のクロップには現在対応していません。";
                diagnostics?.Write("canvas_crop",0,"rejected_special_layer");return;
            }
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var changed=new System.Collections.Generic.List<Paper>();
            foreach(var l in layers)changed.Add(l.CropCanvas(left,top,width,height));
            var prepared=PrepareBackdrop(backdrop,changed[0]);
            Directory.CreateDirectory(DataPath("バックアップ"));
            using(var backup=new FileStream(Path.Combine(DataPath("バックアップ"),Guid.NewGuid().ToString("N")+".mmp"),FileMode.CreateNew,System.IO.FileAccess.Write))
                Paper.SaveWork(backup,layers,selected,backdrop);
            using var snapshot=new MemoryStream();
            Paper.SaveWork(snapshot,changed,selected,backdrop);snapshot.Position=0;
            string currentName=workName;bool wasSaved=savedWork;
            diagnostics?.Write("canvas_crop",timer.Elapsed.TotalMilliseconds,$"applied {left},{top},{width},{height}");
            EndLog();journal.Clear();cache.Clear();removed=null;
            layers.Clear();layers.AddRange(changed);UseBackdrop(backdrop,prepared);
            zoom=1;offset=Vector2.Zero;RefreshLayers();
            ResumeSettingsLog(snapshot,currentName,wasSaved);
            try{
                SaveWorkFile(false);
                status.Text="キャンバスを変更して保存しました。変更前の作品をバックアップしました。";
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
                diagnostics?.Error("canvas_crop_save",ex);status.Text="変更しましたが保存に失敗しました。変更前のバックアップは保持しています。";
            }
            d.QueueFree();
        });
        PopupSizedDialog(d,440,490);
    }
}



