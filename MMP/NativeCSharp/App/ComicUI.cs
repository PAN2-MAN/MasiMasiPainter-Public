using System;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private Paper? lastComicDrawingLayer;
    private static bool IsComicDrawingLayer(Paper layer)=>
        !layer.IsFolder&&layer.Frame==null&&layer.Caption==null&&!layer.HasEffect;
    private Paper ComicReturnLayer(){
        if(IsComicDrawingLayer(paper))return paper;
        if(lastComicDrawingLayer is {} previous&&layers.Contains(previous)&&IsComicDrawingLayer(previous))return previous;
        return layers.FindLast(IsComicDrawingLayer)??paper;
    }
    private void ReturnAfterComic(Paper target){
        int index=layers.IndexOf(target);
        if(index>=0&&index!=selected){
            int from=selected;selected=index;TraceReplayLayer("select",from);RefreshLayers();
        }
        if(paper.Frame!=null){
            StartComic(false);
        }else{
            ShowOptions("ブラシ");
            brushTool.SetPressedNoSignal(true);
            brushTool.EmitSignal(Button.SignalName.Pressed);
        }
        diagnostics?.Write("comic_return",0,$"layer={selected} tool={(paper.Frame!=null?"comic":"brush")}");
    }
    private readonly SpinBox comicX=new(){MinValue=1,MaxValue=12,Value=1},comicY=new(){MinValue=1,MaxValue=12,Value=1},
        comicMargin=new(){MaxValue=4500,Value=300},gapX=new(){MaxValue=1000,Value=20},gapY=new(){MaxValue=1000,Value=20},
        comicWidth=new(){MaxValue=100,Value=20};
    private readonly CheckBox comicWhite=new(){Text="コマ外を塗りつぶす",ButtonPressed=true};
    private readonly OptionButton comicMode=new();
    private readonly OptionButton comicAction=new();
    private readonly ColorPickerButton comicColor=new(){Color=Colors.Black,EditAlpha=false,CustomMinimumSize=new(0,32)};
    private ConfirmationDialog comicDialog=null!;
    private VBoxContainer comicPage=null!,comicStrip=null!;
    private SpinBox createX=null!,createY=null!,createMargin=null!,stripMargin=null!,createWidth=null!;
    private OptionButton createCount=null!;
    private CheckBox createOutside=null!;
    private OptionButton createOutsideColor=null!;
    private uint comicOutsideColor=uint.MaxValue;
    private Button createPageTab=null!,createStripTab=null!;
    private Label createStatus=null!;
    private bool creatingStrip;
    private void ComicControls(Node panel){
        comicMode.AddItem("ページ分割");
        for(int n=3;n<=6;n++)comicMode.AddItem(n+"コマ漫画");
        Btn(panel,"＋ コマ割りを作成",OpenComicDialog);
        Put(panel,comicWhite);
        Put(panel,new Label{Text="操作"});
        comicAction.AddItem("線を引いて分割");comicAction.AddItem("コマを移動");
        Put(panel,comicAction);
        comicAction.ItemSelected+=i=>StartComic(false,i==1);
        foreach(var (label,field) in new[]{("枠線の太さ（px）",comicWidth)}){
            Put(panel,new Label{Text=label});NumericStepper(panel,field,label);
        }
        Put(panel,new Label{Text="枠の色"});Put(panel,comicColor);
        foreach(var (label,field) in new[]{("左右の間隔（px）",gapX),("上下の間隔（px）",gapY)}){
            Put(panel,new Label{Text=label});NumericStepper(panel,field,label);
        }
        comicWhite.Toggled+=value=>FrameAction(false,0,0,0,0,value);
        Btn(panel,"選択したコマを削除",()=>StartComic(true));
        Put(panel,new Label{Text="端から端へドラッグして分割。移動は操作を切り替えます。",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        BuildComicDialog();
    }
    private bool comicRemove,comicMove;
    private void BuildComicDialog(){
        comicDialog=new ConfirmationDialog{Title="コマ割りを作成",OkButtonText="決定",CancelButtonText="キャンセル",DialogHideOnOk=false};
        AddChild(comicDialog);
        var body=DialogBody(comicDialog);
        foreach(var button in new[]{comicDialog.GetOkButton(),comicDialog.GetCancelButton()}){
            int fontSize=button.GetThemeFontSize("font_size");
            button.AddThemeFontSizeOverride("font_size",Math.Max(28,fontSize*2));
            button.CustomMinimumSize=new Vector2(200,64);
        }
        if(body.GetParent() is ScrollContainer comicScroll)comicScroll.OffsetBottom=-110;
        var tabs=Put(body,new HBoxContainer());
        createPageTab=Btn(tabs,"1ページ",()=>SetComicCreateMode(false));
        createStripTab=Btn(tabs,"〇コマ",()=>SetComicCreateMode(true));
        createPageTab.ToggleMode=createStripTab.ToggleMode=true;
        comicPage=Put(body,new VBoxContainer());
        comicStrip=Put(body,new VBoxContainer());
        SpinBox Field(Node parent,string label,int min,int max,int value){
            var row=Put(parent,new HBoxContainer());
            Put(row,new Label{Text=label});
            var field=new SpinBox{MinValue=min,MaxValue=max,Value=value};
            NumericStepper(row,field,label);
            return field;
        }
        createX=Field(comicPage,"横のコマ数",1,12,1);
        createY=Field(comicPage,"縦のコマ数",1,12,1);
        createMargin=Field(comicPage,"外側の余白（px）",0,4500,300);
        Put(comicStrip,new Label{Text="縦に並べるコマ数を選びます。",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        createCount=Put(comicStrip,new OptionButton());
        for(int n=3;n<=6;n++)createCount.AddItem(n+"コマ");
        stripMargin=Field(comicStrip,"外側の余白（px）",0,4500,300);
        createOutside=Put(body,new CheckBox{Text="コマ外を塗りつぶす",ButtonPressed=true});
        Put(body,new Label{Text="塗り色"});
        createOutsideColor=Put(body,new OptionButton());
        createOutsideColor.AddItem("白");createOutsideColor.AddItem("背景色");
        createOutside.Toggled+=v=>createOutsideColor.Disabled=!v;
        createWidth=Field(body,"枠線の太さ（px）",0,100,20);
        Put(body,new Label{Text="間隔は左側の設定を使用します。作成後も線を引いて分割できます。",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        createStatus=Put(body,new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart});
        comicDialog.Confirmed+=()=>{
            comicMode.Select(creatingStrip?(int)createCount.Selected+1:0);
            comicX.Value=createX.Value;comicY.Value=createY.Value;
            comicMargin.Value=creatingStrip?stripMargin.Value:createMargin.Value;
            comicWidth.Value=createWidth.Value;comicWhite.SetPressedNoSignal(createOutside.ButtonPressed);
            comicOutsideColor=createOutsideColor.Selected==0?uint.MaxValue:layers[0].At(paper.Width/2,paper.Height/2)|0xff000000;
            Paper returnLayer=ComicReturnLayer();
            int before=layers.Count;CreateGrid();
            if(layers.Count>before){comicDialog.Hide();ReturnAfterComic(returnLayer);}
            else createStatus.Text=status.Text;
        };
        comicDialog.Canceled+=()=>{
            if(!layers.Exists(l=>l.Frame!=null)&&ComicMode){
                ClearLasso();ShowOptions("ブラシ");
                brushTool?.SetPressedNoSignal(true);
                bucket=false;pickingColor=false;
            }
        };
        SetComicCreateMode(false);
    }
    private void SetComicCreateMode(bool strip){
        creatingStrip=strip;comicPage.Visible=!strip;comicStrip.Visible=strip;
        createPageTab.SetPressedNoSignal(!strip);createStripTab.SetPressedNoSignal(strip);
    }
    private void OpenComicDialog(){
        SetComicCreateMode(false);createX.Value=createY.Value=1;
        createMargin.Value=stripMargin.Value=300;createCount.Select(0);
        createOutside.SetPressedNoSignal(true);createWidth.Value=comicWidth.Value;
        createOutsideColor.Select(0);createOutsideColor.Disabled=false;
        gapX.Value=gapY.Value=Math.Max(2,(int)Math.Round(Math.Min(paper.Width,paper.Height)*.02));
        createStatus.Text="";
        diagnostics?.Write("comic_tool",0,"create_dialog");
        PopupSizedDialog(comicDialog,420,550);
    }
    private void OpenComicTool(){
        StartComic(false);
        if(!layers.Exists(l=>l.Frame!=null))OpenComicDialog();
    }
    private void SyncFrame(){
        if(paper.Frame is not {} f||comicMode.ItemCount==0)return;
        comicMode.Selected=f.Strip?f.Rows-2:0;
        comicX.Editable=comicY.Editable=!f.Strip;
        comicX.Value=f.Columns;comicY.Value=f.Rows;comicMargin.Value=f.Margin;
        gapX.Value=f.GapX;gapY.Value=f.GapY;comicWidth.Value=f.Stroke;comicWhite.SetPressedNoSignal(f.White);
        comicColor.Color=Color.Color8((byte)f.Color,(byte)(f.Color>>8),(byte)(f.Color>>16));
        comicOutsideColor=f.OutsideColor;
    }
    private void FrameAction(bool move,int x,int y,int dx,int dy,bool? outside=null){
        ulong start=Time.GetTicksUsec();
        bool white=outside??(paper.Frame?.White!=true);
        string detail=$"{move} {x} {y} {dx} {dy} {white}";
        diagnostics?.Write("frame_attempt",0,detail);
        if(paper.Frame==null||!CanPaint()||paper.Region!=null||paper.AlphaLock){
            comicWhite.SetPressedNoSignal(paper.Frame?.White??true);
            status.Text="編集できるコマ枠レイヤーを選択してください";Result("rejected","frame_target");return;
        }
        diagnostics?.Write("frame_action_v1",0,detail);
        int count=paper.ChangeFrame(move,x,y,dx,dy,white);
        diagnostics?.Write("frame_done",(Time.GetTicksUsec()-start)/1000d,$"pixels={Math.Max(0,count)} accepted={count>=0}");
        Result(count<0?"rejected":count==0?"unchanged":"changed",count<0?"frame_invalid":move?"frame_move":"frame_outside");
        if(count<0){comicWhite.SetPressedNoSignal(paper.Frame?.White??true);status.Text=move?"閉じたコマを画面内で移動してください":"枠外の領域と線色を確認してください";return;}
        comicWhite.SetPressedNoSignal(paper.Frame.White);
        status.Text=move?"コマを移動しました":white?"枠外を白にしました":"枠外を透明にしました";
        UpdateThumbnail();QueueRedraw();
    }
    private bool ComicMode=>lassoPaint&&regionTool=="コマ割り";
    private void StartComic(bool remove,bool move=false){
        if(!remove)comicAction.Select(move?1:0);
        ClearLasso();StartRegion("コマ割り");comicRemove=remove;comicMove=move;
        status.Text=move?"コマの内側をドラッグ":remove?"削除するコマの内側をタップ":"枠の端から端へドラッグ";
        diagnostics?.Write("comic_tool",0,move?"move":remove?"remove":"split");
    }
    private void EditFrame(int x,int y,int u,int v){
        if(comicMove){FrameAction(true,x,y,u-x,v-y);return;}
        var start=Time.GetTicksUsec();
        int t=Math.Clamp((int)Math.Ceiling(8/CanvasScale),1,2000);
        uint c=comicColor.Color.ToAbgr32();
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
            (int)comicWidth.Value,comicWhite.ButtonPressed,comicColor.Color.ToAbgr32(),strip) with{OutsideColor=comicOutsideColor};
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
        diagnostics?.Write(grid.OutsideColor==uint.MaxValue?"comic_grid_v1":"comic_grid_v2",(Time.GetTicksUsec()-started)/1000d,
            grid.OutsideColor==uint.MaxValue?$"{page.GroupId:N} {settings}":$"{page.GroupId:N} {settings} {grid.OutsideColor}");
        LayerChange(()=>{layers.Insert(index,page);if(paper==page)selected++;});
        diagnostics?.Write("comic_done",(Time.GetTicksUsec()-started)/1000d,$"tiles={page.Pixels.Count} layer={index}");
        Result("changed","comic_grid");status.Text="コマ割りを追加しました";QueueRedraw();
    }
}
