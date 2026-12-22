using System;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private readonly SpinBox comicX=new(){MinValue=1,MaxValue=12,Value=1},comicY=new(){MinValue=1,MaxValue=12,Value=1},
        comicMargin=new(){MaxValue=4500,Value=300},gapX=new(){MaxValue=1000,Value=20},gapY=new(){MaxValue=1000,Value=20},
        comicWidth=new(){MaxValue=100,Value=20};
    private readonly CheckBox comicWhite=new(){Text="新規作成時に枠外を白にする"};
    private readonly OptionButton comicMode=new();
    private void ComicControls(Node panel){
        comicMode.AddItem("ページ分割");
        for(int n=3;n<=6;n++)comicMode.AddItem(n+"コマ漫画");
        Btn(panel,"コマを移動",()=>StartComic(false,true));
        Btn(panel,"枠外の白／透明を切替",()=>FrameAction(false,0,0,0,0));
        Btn(panel,"枠を分割",()=>StartComic(false));
        Btn(panel,"コマを削除",()=>StartComic(true));
        Put(panel,new Label{Text="対象の枠レイヤーを選択\n分割は端から端へドラッグ\n削除はコマの内側をタップ"});
        Put(panel,comicMode);
        comicMode.ItemSelected+=i=>comicX.Editable=comicY.Editable=i==0;
        foreach(var (label,field) in new[]{("列数",comicX),("行数",comicY),("外側の余白（px）",comicMargin),("左右の間隔（px）",gapX),
            ("上下の間隔（px）",gapY),("枠線の太さ（px）",comicWidth)}){
            Put(panel,new Label{Text=label});Put(panel,field);
        }
        Put(panel,comicWhite);Btn(panel,"＋ コマ割りを作成",CreateGrid);
    }
    private bool comicRemove,comicMove;
    private void SyncFrame(){
        if(paper.Frame is not {} f||comicMode.ItemCount==0)return;
        comicMode.Selected=f.Strip?f.Rows-2:0;
        comicX.Editable=comicY.Editable=!f.Strip;
        comicX.Value=f.Columns;comicY.Value=f.Rows;comicMargin.Value=f.Margin;
        gapX.Value=f.GapX;gapY.Value=f.GapY;comicWidth.Value=f.Stroke;comicWhite.ButtonPressed=f.White;
    }
    private void FrameAction(bool move,int x,int y,int dx,int dy){
        ulong start=Time.GetTicksUsec();
        bool white=paper.Frame?.White!=true;
        string detail=$"{move} {x} {y} {dx} {dy} {white}";
        diagnostics?.Write("frame_attempt",0,detail);
        if(paper.Frame==null||!CanPaint()||paper.Region!=null||paper.AlphaLock){
            status.Text="編集できるコマ枠レイヤーを選択してください";Result("rejected","frame_target");return;
        }
        diagnostics?.Write("frame_action_v1",0,detail);
        int count=paper.ChangeFrame(move,x,y,dx,dy,white);
        diagnostics?.Write("frame_done",(Time.GetTicksUsec()-start)/1000d,$"pixels={Math.Max(0,count)} accepted={count>=0}");
        Result(count<0?"rejected":count==0?"unchanged":"changed",count<0?"frame_invalid":move?"frame_move":"frame_outside");
        if(count<0){status.Text=move?"閉じたコマを画面内で移動してください":"枠外の領域と線色を確認してください";return;}
        comicWhite.ButtonPressed=paper.Frame.White;
        status.Text=move?"コマを移動しました":white?"枠外を白にしました":"枠外を透明にしました";
        UpdateThumbnail();QueueRedraw();
    }
    private bool ComicMode=>lassoPaint&&regionTool=="コマ割り";
    private void StartComic(bool remove,bool move=false){
        ClearLasso();StartRegion("コマ割り");comicRemove=remove;comicMove=move;
        status.Text=move?"コマの内側をドラッグ":remove?"削除するコマの内側をタップ":"枠の端から端へドラッグ";
        diagnostics?.Write("comic_tool",0,move?"move":remove?"remove":"split");
    }
    private void EditFrame(int x,int y,int u,int v){
        if(comicMove){FrameAction(true,x,y,u-x,v-y);return;}
        var start=Time.GetTicksUsec();
        int t=Math.Clamp((int)Math.Ceiling(8/CanvasScale),1,2000);
        uint c=paper.Frame?.Color??ink.Color.ToAbgr32();
        bool white=paper.Frame?.White??comicWhite.ButtonPressed;
        string detail=$"{x} {y} {u} {v} {t} {(int)gapX.Value} {(int)gapY.Value} {(int)comicWidth.Value} {white} {c} {comicRemove}";
        diagnostics?.Write("comic_attempt",0,detail);
        if(!CanPaint()||paper.IsVector||paper.IsFolder||paper.Region!=null||paper.AlphaLock||comicWidth.Value<1){
            status.Text="通常層・ロック・選択範囲・線幅を確認してください";Result("rejected","comic_target");return;
        }
        if(comicRemove&&new Vector2(x-u,y-v).Length()>t){Result("cancelled","comic_drag");return;}
        diagnostics?.Write("comic_edit_v1",0,detail);
        int count=paper.EditComic(x,y,u,v,t,(int)gapX.Value,(int)gapY.Value,(int)comicWidth.Value,white,c,comicRemove);
        diagnostics?.Write("comic_edit_done",(Time.GetTicksUsec()-start)/1000d,$"pixels={count}");
        Result(count>0?"changed":"unchanged",count==0?"comic_miss":comicRemove?"comic_remove":"comic_split");
        status.Text=count==0?"閉じたコマと操作位置を確認してください":comicRemove?"コマを削除しました":"コマを分割しました";
        if(count>0){UpdateThumbnail();QueueRedraw();}
    }
    private void CreateGrid(){
        var started=Time.GetTicksUsec();
        bool strip=comicMode.Selected>0;
        var grid=new ComicGrid(strip?1:(int)comicX.Value,strip?comicMode.Selected+2:(int)comicY.Value,(int)comicMargin.Value,(int)gapX.Value,(int)gapY.Value,
            (int)comicWidth.Value,comicWhite.ButtonPressed,ink.Color.ToAbgr32(),strip);
        string settings=FormattableString.Invariant($"{grid.Columns} {grid.Rows} {grid.Margin} {grid.GapX} {grid.GapY} {grid.Stroke} {grid.White} {grid.Color} {grid.Strip}");
        diagnostics?.Write("comic_start",0,settings);
        if(layers.Count>=100){status.Text="レイヤーは100枚までです";Result("rejected","layer_limit");return;}
        var parent=paper.IsFolder?paper.GroupId:paper.FolderId;
        if(layers.Exists(l=>l.GroupId==parent&&(!l.Visible||l.Locked))){
            status.Text="フォルダーの表示・ロックを確認してください";Result("rejected","comic_folder");return;
        }
        var page=grid.Create(paper.Width,paper.Height);
        if(page==null){status.Text="コマ数・余白・線幅を確認してください";Result("rejected","comic_size");return;}
        int index=selected+(paper.IsFolder?0:1);
        page.FolderId=parent;
        diagnostics?.Write("comic_grid_v1",(Time.GetTicksUsec()-started)/1000d,$"{page.GroupId:N} {settings}");
        LayerChange(()=>{layers.Insert(index,page);if(paper==page)selected++;});
        diagnostics?.Write("comic_done",(Time.GetTicksUsec()-started)/1000d,$"tiles={page.Pixels.Count} layer={index}");
        Result("changed","comic_grid");status.Text="コマ割りを追加しました";QueueRedraw();
    }
}
