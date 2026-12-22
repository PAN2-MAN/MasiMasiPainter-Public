using Godot;
using System;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private Control? home;
    private ItemList? homeWorks;
    private SpinBox homeWidth=null!,homeHeight=null!;
    private Button? resume;
    private Label? homeTitle;
    private ConfirmationDialog? switchDialog;
    private Action? pendingSwitch;
    private bool sessionActive;
    private bool homeVisible=>home?.Visible==true;
    private int homeGeneration;
    private readonly System.Collections.Generic.Dictionary<string,(long stamp,ImageTexture icon)> homeIcons=new();

    private void BuildHome()
    {
        home=Put(this,new ColorRect{Color=new Color("e6ebf2"),MouseFilter=MouseFilterEnum.Stop});
        home.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center=Put(home,new CenterContainer());
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel=Put(center,new PanelContainer{CustomMinimumSize=new(440,0)});
        var box=Put(panel,new VBoxContainer());
        box.AddThemeConstantOverride("separation",10);
        Put(box,new Label{Text="MMP  作品一覧",HorizontalAlignment=HorizontalAlignment.Center});
        var row=Put(box,new GridContainer{Columns=2});
        Put(row,new Label{Text="幅（px）"});
        homeWidth=Put(row,new SpinBox{MinValue=1,MaxValue=Paper.Limit,Step=1,Value=3638,CustomMinimumSize=new(145,40)});
        Put(row,new Label{Text="高さ（px）"});
        homeHeight=Put(row,new SpinBox{MinValue=1,MaxValue=Paper.Limit,Step=1,Value=5102,CustomMinimumSize=new(145,40)});
        homeTitle=Put(box,new Label());
        Btn(box,"新規作成",()=>ConfirmSwitch(()=>NewCanvas((int)homeWidth.Value,(int)homeHeight.Value)),40);
        resume=Btn(box,"描画に戻る",()=>{home!.Hide();},36);
        Put(box,new Label{Text="保存済み作品  ·  タップして開く"});
        homeWorks=Put(box,new ItemList{CustomMinimumSize=new(410,240),SelectMode=ItemList.SelectModeEnum.Single,
            MaxColumns=3,IconMode=ItemList.IconModeEnum.Top,FixedIconSize=new(112,112),FixedColumnWidth=130});
        homeWorks.ItemClicked+=(index,_,button)=>{
            if(button==(long)MouseButton.Left && index>=0 && index<files.Length){
                string path=files[index];ConfirmSwitch(()=>WorkAction(()=>{OpenWork(path);sessionActive=true;home.Hide();}));
            }
        };
        switchDialog=new ConfirmationDialog{Title="作品を切り替える",DialogText="現在の作品を閉じて切り替えます。保存が必要なら描画に戻って保存してください。"};
        AddChild(switchDialog);
        switchDialog.Confirmed+=()=>{var action=pendingSwitch;pendingSwitch=null;action?.Invoke();};
        switchDialog.Canceled+=()=>pendingSwitch=null;
        home.Hide();
    }

    private void ConfirmSwitch(Action action)
    {
        if(!sessionActive){action();return;}
        pendingSwitch=action;switchDialog!.PopupCentered();
    }
    private void ShowHome()
    {
        if(home==null)return;
        if(sessionActive){CancelTap();Finish();}
        WorkAction(ListWorks);
        homeWorks!.Clear();
        foreach(string file in files)homeWorks.AddItem(Path.GetFileNameWithoutExtension(file));
        LoadHomeIcons(++homeGeneration,(string[])files.Clone());
        homeTitle!.Text="新規作品名（自動）  "+WorkNames.New(WorkFolder,LogFolder,DateTimeOffset.Now);
        resume!.Visible=sessionActive;
        home.Show();home.MoveToFront();
    }
    private async void LoadHomeIcons(int generation,string[] paths)
    {
        for(int i=0;i<paths.Length;i++){
            string path=paths[i];
            try{
                long stamp=File.GetLastWriteTimeUtc(path).Ticks;
                if(!homeIcons.TryGetValue(path,out var cached)||cached.stamp!=stamp){
                    var thumbnail=await System.Threading.Tasks.Task.Run(()=>{
                        using var stream=File.OpenRead(path);
                        var work=Paper.LoadWork(stream);
                        return Paper.Flatten(Paper.RenderStack(work.layers));
                    });
                    if(generation!=homeGeneration||!GodotObject.IsInstanceValid(this))return;
                    cached=(stamp,MakeIcon(thumbnail));homeIcons[path]=cached;
                }
                if(generation!=homeGeneration)return;
                homeWorks!.SetItemIcon(i,cached.icon);
            }catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){
                diagnostics?.Error("work_thumbnail",ex);
            }
        }
    }
    private void NewCanvas(int width,int height)
    {
        if(sessionActive){CancelTap();Finish();}
        EndLog();
        journal.Clear();cache.Clear();compositeView=null;removed=null;
        layers.Clear();layers.Add(new Paper(false,width,height));selected=0;
        zoom=1;offset=Vector2.Zero;ResetTouches();RefreshLayers();
        StartLog();sessionActive=true;home?.Hide();
    }
}
