using Godot;
using System;
using System.IO;
using System.Runtime.InteropServices;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private FileDialog imageImportPicker=null!;
    private PopupMenu imageSourceMenu=null!;
    private long photoImportOp;
    private WorkLog? photoImportLog;
    private System.Diagnostics.Stopwatch? photoImportTimer;
    [DllImport("__Internal")] private static extern int MMPPickImageSource(int source);
    [DllImport("__Internal")] private static extern int MMPPhotoPickState();
    [DllImport("__Internal")] private static extern int MMPPhotoPickCopy(byte[] buffer,int length);
    private void SetupImageImport()
    {
        imageImportPicker=new FileDialog{Title="読み込む画像を選択",Access=FileDialog.AccessEnum.Filesystem,
            FileMode=FileDialog.FileModeEnum.OpenFile,UseNativeDialog=OS.GetName()=="iOS",
            Filters=new[]{"*.png,*.jpg,*.jpeg,*.webp,*.bmp ; 画像"}};
        AddChild(imageImportPicker);
        imageImportPicker.FileSelected+=path=>ImportImageFile(path,null,"file");
        imageSourceMenu=new PopupMenu();AddChild(imageSourceMenu);
        imageSourceMenu.AddItem("ファイルから選ぶ",0);imageSourceMenu.AddItem("写真から選ぶ",1);
        imageSourceMenu.IdPressed+=id=>{
            if(id==0)PickIosPhoto(false);
            else if(id==1)PickIosPhoto(true);
        };
        if(OS.GetName()=="Windows")GetWindow().FilesDropped+=paths=>{
            if(homeVisible)return;
            var p=GetViewport().GetMousePosition();
            if(!View.HasPoint(p)){diagnostics?.Write("image_import_rejected",0,"drop_outside");return;}
            foreach(string path in paths)ImportImageFile(path,p,"drop");
        };
    }
    private bool CanImportImage()
    {
        if(drawing||waiting||filterJob!=null||layers.Count>=100||suspended||
            layers.Exists(l=>l.IsFolder&&l.GroupId==(paper.IsFolder?paper.GroupId:paper.FolderId)&&l.Locked)){
            status.Text="操作を終えるか、ロックとレイヤー数を確認してください";
            diagnostics?.Write("image_import_rejected",0,"busy_or_limit");Result("rejected","image_target");return false;
        }
        return true;
    }
    private void ChooseImageImport()
    {
        if(!CanImportImage())return;
        if(OS.GetName()=="iOS"){
            if(homeVisible)return;
            var p=GetViewport().GetMousePosition();
            imageSourceMenu.Position=(Vector2I)(GetWindow().Position+p);
            imageSourceMenu.Popup();
        }else imageImportPicker.PopupCenteredRatio(.8f);
    }
    private void ImportImageFile(string path,Vector2? point,string source)
    {
        if(!CanImportImage())return;
        try{
            var file=new FileInfo(path);
            if(!file.Exists||file.Length>512L*1024*1024)throw new InvalidDataException("file_size");
            using var image=new Image();
            if(image.Load(path)!=Error.Ok)throw new InvalidDataException("decode");
            ImportImage(image,point,source);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException){
            diagnostics?.Write("image_import_failed",0,ex.GetType().Name);status.Text="画像を読み込めませんでした";Result("failed","image_decode");
        }
    }
    private void ImportImage(Image image,Vector2? point,string source)
    {
        if(!CanImportImage())return;
        long op=diagnostics?.Begin("command","image_import",diagnostics.Current)??0;
        using var trace=diagnostics?.Use(op);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        try{
            int w=image.GetWidth(),h=image.GetHeight();
            if(w<1||h<1||w>10000||h>10000||(long)w*h>50000000)throw new InvalidDataException("dimensions");
            diagnostics?.Write("image_import_start",0,$"source={source} width={w} height={h}");
            float scale=Math.Min((float)paper.Width/w,(float)paper.Height/h);
            int nw=Math.Clamp((int)Math.Round(w*scale),1,paper.Width),nh=Math.Clamp((int)Math.Round(h*scale),1,paper.Height);
            image.Convert(Image.Format.Rgba8);
            if(nw!=w||nh!=h)image.Resize(nw,nh,Image.Interpolation.Lanczos);
            var center=point.HasValue?(point.Value-Origin)/CanvasScale:new Vector2(paper.Width,paper.Height)*.5f;
            int left=Math.Clamp((int)Math.Round(center.X-nw*.5),0,paper.Width-nw);
            int top=Math.Clamp((int)Math.Round(center.Y-nh*.5),0,paper.Height-nh);
            var imported=new Paper(false,paper.Width,paper.Height){Name="画像",FolderId=paper.IsFolder?paper.GroupId:paper.FolderId};
            byte[] data=image.GetData();int pixels=0;
            for(int y=0;y<nh;y++)for(int x=0;x<nw;x++){
                int n=(y*nw+x)*4;uint color=(uint)(data[n]|data[n+1]<<8|data[n+2]<<16|data[n+3]<<24);
                if(color>>24==0)continue;
                int xx=x+left,yy=y+top;var key=(xx/Paper.Tile,yy/Paper.Tile);
                if(!imported.Pixels.TryGetValue(key,out var tile)){imported.Pixels[key]=tile=new uint[Paper.Tile*Paper.Tile];imported.Dirty.Add(key);}
                tile[yy%Paper.Tile*Paper.Tile+xx%Paper.Tile]=color;pixels++;
            }
            if(pixels==0){Result("unchanged","image_transparent");return;}
            int index=selected+(paper.IsFolder?0:1);
            if(diagnostics!=null){
                using var snapshot=new MemoryStream();Paper.SaveWork(snapshot,new[]{imported},0);
                var capture=ReplayBase.Capture(snapshot,WorkRoot,workName);
                diagnostics.Write("image_import_v1",capture.Ms,$"target={index} layer={imported.GroupId:N} hash={capture.Hash} bytes={capture.Bytes}");
            }
            LayerChange(()=>{layers.Insert(index,imported);selected=index;});
            diagnostics?.Write("image_import_end",timer.Elapsed.TotalMilliseconds,$"pixels={pixels} width={nw} height={nh}");
            status.Text="画像を新しいレイヤーに読み込みました";Result("changed","image_import");
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException){
            diagnostics?.Error("image_import",ex);status.Text="画像を読み込めませんでした";Result("failed","image_import");
        }finally{diagnostics?.Write("command_end",timer.Elapsed.TotalMilliseconds,"image_import");}
    }
    private void PasteExternalImage()
    {
        if(!CanImportImage())return;
        try{
            var (files,dib)=WindowsImageClipboard.Read();
            if(files.Length>0){foreach(string file in files)ImportImageFile(file,null,"clipboard_file");return;}
            if(dib!=null){
                var (w,h,rgba)=WindowsImageClipboard.Decode(dib);
                using var image=Image.CreateFromData(w,h,false,Image.Format.Rgba8,rgba);
                ImportImage(image,null,"clipboard");return;
            }
            if(paper.IsVector&&clipboard.Count>0){PasteVectorClipboard();return;}
            if(rasterClipboard!=null){TransferRegion("paste");return;}
            status.Text="貼り付ける画像がありません";Result("unchanged","clipboard_empty");
        }catch(Exception ex)when(ex is IOException or ArgumentException or OverflowException or System.ComponentModel.Win32Exception){
            diagnostics?.Error("image_clipboard",ex);status.Text="クリップボードの画像を読み込めませんでした";Result("failed","clipboard_image");
        }
    }
    private void PickIosPhoto(bool photos)
    {
        if(!CanImportImage()||photoImportTimer!=null)return;
        int result=MMPPickImageSource(photos?1:0);
        if(result!=1){status.Text="写真選択を開始できませんでした";Result("failed","photo_picker");return;}
        photoImportTimer=System.Diagnostics.Stopwatch.StartNew();photoImportLog=diagnostics;photoImportOp=diagnostics?.Current??0;
        diagnostics?.Write("image_photo_picker",0,"waiting");status.Text="写真の選択を待っています";
    }
    private void PollImageImport()
    {
        if(photoImportTimer==null)return;
        int state=MMPPhotoPickState();if(state==1)return;
        using var trace=photoImportLog?.Use(photoImportOp);
        var timer=photoImportTimer;photoImportTimer=null;
        if(state==2){
            int length=MMPPhotoPickCopy(Array.Empty<byte>(),0);
            if(length>0&&length<=256*1024*1024){
                var bytes=new byte[length];
                if(MMPPhotoPickCopy(bytes,length)==length){
                    using var image=new Image();
                    if(image.LoadPngFromBuffer(bytes)==Error.Ok){ImportImage(image,null,"photos");return;}
                }
            }
            status.Text="写真を読み込めませんでした";Result("failed","photo_decode");
        }else{status.Text=state==-1?"写真選択をキャンセルしました":"写真を読み込めませんでした";Result(state==-1?"cancelled":"failed","photo_picker");}
        photoImportLog?.Write("image_photo_picker",timer.Elapsed.TotalMilliseconds,state.ToString());
    }
}


