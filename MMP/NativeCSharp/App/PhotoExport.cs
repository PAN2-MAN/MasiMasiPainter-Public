using System;
using System.Runtime.InteropServices;
using Godot;
namespace MasiMasiPainter.App;

public partial class Main
{
    [DllImport("__Internal")] private static extern void MMPExportPNG(byte[] bytes,int length);
    [DllImport("__Internal")] private static extern int MMPPhotoState();
    private System.Diagnostics.Stopwatch? photoTimer;
    private Core.WorkLog? photoLog;
    private long photoOp;
    private void ExportPhoto()
    {
        if(photoTimer!=null){Result("rejected","photo_busy");return;}
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var bytes=EncodePng();
        MMPExportPNG(bytes,bytes.Length);
        Result("waiting","photo_library");
        photoTimer=timer;photoLog=diagnostics;photoOp=diagnostics?.Current??0;
        status.Text="写真への保存を待っています";
    }
    private void PollPhoto()
    {
        if(photoTimer==null)return;
        int result;
        try{result=MMPPhotoState();}catch(Exception){result=-3;}
        if(result==1)return;
        status.Text=result switch{
            2=>"写真に保存しました",
            -1=>"写真への追加が許可されていません",
            -3=>"写真への保存設定を確認してください",
            _=>"写真への保存に失敗しました"
        };
        using var trace=photoLog?.Use(photoOp);
        if(photoLog==diagnostics)photoLog?.Write("photos",photoTimer.Elapsed.TotalMilliseconds,result.ToString());
        if(photoLog==diagnostics)Result(result==2?"saved":result==-1?"rejected":"failed","photo_status_"+result);
        photoTimer=null;photoLog=null;
    }
}


