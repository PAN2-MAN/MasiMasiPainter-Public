using Godot;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private Control? home;
    private SpinBox homeWidth=null!,homeHeight=null!;
    private LineEdit homeName=null!;
    private OptionButton homePreset=null!;
    private Button? resume;
    private Label homeCount=null!,homeEmpty=null!;
    private FlowContainer homeCards=null!;
    private HFlowContainer yearTabs=null!,monthTabs=null!;
    private BoxContainer homeColumns=null!;
    private ConfirmationDialog? switchDialog;
    private Action? pendingSwitch;
    private bool sessionActive,settingPreset;
    private bool homeVisible=>home?.Visible==true;
    private int homeGeneration,homeYear,homeMonth;
    private string autoHomeName="";
    private readonly Dictionary<string,(long stamp,ImageTexture icon)> homeIcons=new();
    private readonly List<TextureRect> homeImages=new();
    private readonly List<string> homePaths=new();
    private readonly Dictionary<Control,bool> studioVisibility=new();
    private void SetHomeVisibility(){
        if(home==null)return;
        if(home.Visible){
            studioVisibility.Clear();
            foreach(var child in GetChildren()){
                if(child is Control c&&c!=home){studioVisibility[c]=c.Visible;c.Hide();}
            }
        }else{
            foreach(var (c,visible) in studioVisibility)if(GodotObject.IsInstanceValid(c))c.Visible=visible;
            studioVisibility.Clear();
        }
    }
    private static void StyleHome(Control control){
        control.AddThemeFontSizeOverride("font_size",18);
        if(control is Label or Button or LineEdit)
            foreach(string key in new[]{"font_color","font_hover_color","font_pressed_color","font_focus_color"})
                control.AddThemeColorOverride(key,control.HasMeta("art_button")?Colors.White:new Color("25334b"));
        foreach(var child in control.GetChildren())if(child is Control c)StyleHome(c);
    }
    private sealed record SizePreset(string Name,int Width,int Height);
    private static readonly SizePreset[] BuiltinPresets={
        new("カスタム",3638,5102),new("A4",2894,4093),new("A4（原稿）（閉じ）",2122,2976)};
    private readonly List<SizePreset> homePresets=new(BuiltinPresets);
    private Button homeDeletePreset=null!;
    private Label homePresetStatus=null!;
    private string PresetFile=>Path.Combine(DataPath("設定"),"サイズ.json");
    private void LoadHomePresets(){
        homePresets.Clear();homePresets.AddRange(BuiltinPresets);
        try{
            if(!File.Exists(PresetFile))return;
            var saved=System.Text.Json.JsonSerializer.Deserialize<SizePreset[]>(File.ReadAllText(PresetFile));
            if(saved==null)return;
            foreach(var p in saved.Take(50))
                if(!string.IsNullOrWhiteSpace(p.Name)&&p.Name.Length<=60&&p.Width>=1&&p.Height>=1&&p.Width<=Paper.Limit&&p.Height<=Paper.Limit&&!homePresets.Any(q=>q.Name==p.Name))
                    homePresets.Add(p);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){}
    }
    private void SaveHomePresets(){
        Directory.CreateDirectory(Path.GetDirectoryName(PresetFile)!);
        string temp=PresetFile+".tmp";
        File.WriteAllText(temp,System.Text.Json.JsonSerializer.Serialize(homePresets.Skip(BuiltinPresets.Length)));
        File.Move(temp,PresetFile,true);
    }
    private void PopulateHomePresets(int selectedIndex){
        homePreset.Clear();homePreset.AddItem("手動入力");
        foreach(var p in homePresets)homePreset.AddItem(p.Name);
        homePreset.Select(selectedIndex+1);
        homeDeletePreset.Disabled=selectedIndex<BuiltinPresets.Length;
    }
    private void RegisterHomePreset(){
        var dialog=new ConfirmationDialog{Title="サイズを登録",OkButtonText="登録"};
        AddChild(dialog);
        var input=new LineEdit{PlaceholderText="プリセット名",MaxLength=60};
        Put(DialogBody(dialog),input);
        dialog.Confirmed+=()=>{
            string name=input.Text.Trim();
            if(name.Length==0||homePresets.Any(p=>p.Name==name)||homePresets.Count>=BuiltinPresets.Length+50){
                homePresetStatus.Text="名前を確認してください。登録は50件までです。";return;
            }
            var p=new SizePreset(name,(int)homeWidth.Value,(int)homeHeight.Value);
            homePresets.Add(p);
            try{SaveHomePresets();PopulateHomePresets(homePresets.Count-1);homePresetStatus.Text="登録しました";}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){homePresets.RemoveAt(homePresets.Count-1);homePresetStatus.Text="保存できませんでした";}
        };
        dialog.VisibilityChanged+=()=>{if(!dialog.Visible)dialog.QueueFree();};
        PopupSizedDialog(dialog,360,160);input.GrabFocus();
    }
    private void DeleteHomePreset(){
        int index=homePreset.Selected-1;
        if(index<BuiltinPresets.Length||index>=homePresets.Count)return;
        var p=homePresets[index];homePresets.RemoveAt(index);
        try{SaveHomePresets();PopulateHomePresets(-1);homePresetStatus.Text="登録を削除しました";}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){homePresets.Insert(index,p);homePresetStatus.Text="保存できませんでした";}
    }
    private static PanelContainer HomePanel(Node parent){
        var p=Put(parent,new PanelContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        var s=new StyleBoxFlat{BgColor=new Color("f9f9fa"),BorderColor=new Color("cdd8e8"),
            BorderWidthLeft=1,BorderWidthRight=1,BorderWidthTop=1,BorderWidthBottom=1,
            CornerRadiusTopLeft=10,CornerRadiusTopRight=10,CornerRadiusBottomLeft=10,CornerRadiusBottomRight=10,
            ContentMarginLeft=18,ContentMarginRight=18,ContentMarginTop=18,ContentMarginBottom=18};
        p.AddThemeStyleboxOverride("panel",s);return p;
    }
    private static Label HomeHeading(Node parent,string title){
        var l=Put(parent,new Label{Text=title});l.AddThemeFontSizeOverride("font_size",20);return l;
    }
    private void BuildHome()
    {
        home=Put(this,new ColorRect{Color=new Color("e7ebf0"),MouseFilter=MouseFilterEnum.Stop});
        home.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        home.VisibilityChanged+=SetHomeVisibility;
        var scroll=Put(home,new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled});
        scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var margin=Put(scroll,new MarginContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        foreach(string side in new[]{"left","right","top","bottom"})margin.AddThemeConstantOverride("margin_"+side,24);
        var page=Put(margin,new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        page.AddThemeConstantOverride("separation",16);
        var toolbar=Put(page,new HBoxContainer());
        resume=Btn(toolbar,"開いている作品に戻る",()=>home!.Hide(),40);
        Put(toolbar,new Control{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        Btn(toolbar,"一覧を更新",()=>ShowHome(),40);
        Btn(toolbar,"最後に保存した作品を開く",()=>{
            if(files.Length>0){string path=files.OrderByDescending(File.GetLastWriteTimeUtc).First();ConfirmSwitch(()=>WorkAction(()=>{OpenWork(path);sessionActive=true;home!.Hide();}));}
        },40);
        homeColumns=Put(page,new BoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        homeColumns.AddThemeConstantOverride("separation",16);
        var newPanel=HomePanel(homeColumns);newPanel.CustomMinimumSize=new(390,0);newPanel.SizeFlagsHorizontal=SizeFlags.ShrinkBegin;
        var box=Put(newPanel,new VBoxContainer());box.AddThemeConstantOverride("separation",12);
        HomeHeading(box,"新規作成");
        Put(box,new Label{Text="作品名"});
        homeName=Put(box,new LineEdit{MaxLength=80,PlaceholderText="作品名"});
        Put(box,new Label{Text="プリセット"});
        homePreset=Put(box,new OptionButton());
        LoadHomePresets();
        var presetActions=Put(box,new HBoxContainer());
        Btn(presetActions,"現在のサイズを登録",RegisterHomePreset,36);
        homeDeletePreset=Btn(presetActions,"登録を削除",DeleteHomePreset,36);
        homePresetStatus=Put(box,new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart});
        PopulateHomePresets(0);
        homePreset.ItemSelected+=i=>{
            homeDeletePreset.Disabled=i-1<BuiltinPresets.Length;
            if(i<=0||i>homePresets.Count)return;
            int index=(int)i-1;
            settingPreset=true;homeWidth.Value=homePresets[index].Width;homeHeight.Value=homePresets[index].Height;settingPreset=false;
        };
        var sizes=Put(box,new HBoxContainer());
        Put(sizes,new Label{Text="幅"});
        homeWidth=Put(sizes,new SpinBox{MinValue=1,MaxValue=Paper.Limit,Value=3638,CustomMinimumSize=new(105,38),SizeFlagsHorizontal=SizeFlags.ExpandFill});
        Put(sizes,new Label{Text="高さ"});
        homeHeight=Put(sizes,new SpinBox{MinValue=1,MaxValue=Paper.Limit,Value=5102,CustomMinimumSize=new(105,38),SizeFlagsHorizontal=SizeFlags.ExpandFill});
        void SyncPreset(){
            if(settingPreset)return;
            int i=homePresets.FindIndex(p=>p.Width==(int)homeWidth.Value&&p.Height==(int)homeHeight.Value);
            homePreset.Select(i+1);homeDeletePreset.Disabled=i<BuiltinPresets.Length;
        }
        homeWidth.GetLineEdit().AddThemeFontSizeOverride("font_size",18);
        homeHeight.GetLineEdit().AddThemeFontSizeOverride("font_size",18);
        homeWidth.ValueChanged+=_=>SyncPreset();homeHeight.ValueChanged+=_=>SyncPreset();homePreset.Select(1);
        Put(box,new Label{Text="幅・高さは選択後も変更できます。",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        var createRow=Put(box,new HBoxContainer());
        var artButton=Btn(createRow,"絵",()=>CreateFromHome(),44);
        artButton.SetMeta("art_button",true);
        artButton.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        var artStyle=new StyleBoxFlat{BgColor=new Color("dc3b86"),BorderColor=new Color("dc3b86")};
        artStyle.SetCornerRadiusAll(7);artStyle.SetBorderWidthAll(2);
        artButton.AddThemeStyleboxOverride("normal",artStyle);
        artButton.AddThemeStyleboxOverride("hover",artStyle);
        artButton.AddThemeColorOverride("font_color",Colors.White);
        artButton.AddThemeColorOverride("font_hover_color",Colors.White);
        var mangaButton=Btn(createRow,"まんが",()=>CreateFromHome(true),44);
        mangaButton.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        var mangaStyle=new StyleBoxFlat{BgColor=Colors.White,BorderColor=new Color("dc3b86")};
        mangaStyle.SetCornerRadiusAll(7);mangaStyle.SetBorderWidthAll(2);
        mangaButton.AddThemeStyleboxOverride("normal",mangaStyle);
        mangaButton.AddThemeColorOverride("font_color",new Color("a42660"));
        Put(box,new Button{Text="2Dアニメ",TooltipText="専用の新規作成は準備中です",Disabled=true,CustomMinimumSize=new(0,44)});
        var gallery=HomePanel(homeColumns);
        var galleryBox=Put(gallery,new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        galleryBox.AddThemeConstantOverride("separation",12);
        var heading=Put(galleryBox,new HBoxContainer());
        HomeHeading(heading,"ギャラリー");homeCount=Put(heading,new Label());
        yearTabs=Put(galleryBox,new HFlowContainer());
        monthTabs=Put(galleryBox,new HFlowContainer());
        homeCards=Put(galleryBox,new HFlowContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        homeCards.AddThemeConstantOverride("h_separation",12);homeCards.AddThemeConstantOverride("v_separation",12);
        homeEmpty=Put(galleryBox,new Label{Text="まだ保存された作品はありません。"});
        Put(galleryBox,new Label{Text="作品はこの端末の MMP／作品 に保存されます。",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        switchDialog=new ConfirmationDialog{Title="作品を切り替える",DialogText="現在の作品を閉じて切り替えます。必要なら描画に戻って保存してください。"};
        AddChild(switchDialog);
        switchDialog.Confirmed+=()=>{var action=pendingSwitch;pendingSwitch=null;action?.Invoke();};
        switchDialog.Canceled+=()=>pendingSwitch=null;
        GetViewport().SizeChanged+=ResizeHome;
        StyleHome(home);
        ResizeHome();home.Hide();
    }
    private void ResizeHome(){
        if(homeColumns==null)return;
        homeColumns.Vertical=GetViewport().GetVisibleRect().Size.X<760;
        var panel=homeColumns.GetChild<Control>(0);
        panel.SizeFlagsHorizontal=homeColumns.Vertical?SizeFlags.ExpandFill:SizeFlags.ShrinkBegin;
    }
    private void CreateFromHome(bool manga=false){
        string name=homeName.Text.Trim();
        if(name.Length==0)name=WorkNames.New(WorkFolder,LogFolder,DateTimeOffset.Now);
        if(name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || name.Contains('/')||name.Contains('\\')||
           name.EndsWith('.')||name.EndsWith(' ')||name.Any(char.IsControl)){
            homeName.TooltipText="ファイル名に使えない文字があります";homeName.GrabFocus();return;
        }
        if(File.Exists(Path.Combine(WorkFolder,name+".mmp"))||File.Exists(Path.Combine(LogFolder,name+".jsonl"))){
            homeName.TooltipText="同じ名前の作品があります";homeName.GrabFocus();return;
        }
        string chosen=name;
        ConfirmSwitch(()=>NewCanvas((int)homeWidth.Value,(int)homeHeight.Value,chosen,manga));
    }
    private void ConfirmSwitch(Action action)
    {
        if(!sessionActive){action();return;}
        pendingSwitch=action;switchDialog!.PopupCentered();
    }
    private static DateTime GalleryDate(string path){
        string stem=Path.GetFileNameWithoutExtension(path);
        if(stem.Length>=14&&DateTime.TryParseExact(stem[..14],"yyyy-MMdd-HHmm",System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,out var date))return date;
        return File.GetLastWriteTime(path);
    }
    private void ShowHome()
    {
        if(home==null)return;
        if(sessionActive){CancelTap();Finish();}
        diagnostics?.Write("home_open",0);
        WorkAction(ListWorks);
        if(string.IsNullOrEmpty(homeName.Text)||homeName.Text==autoHomeName){
            autoHomeName=WorkNames.New(WorkFolder,LogFolder,DateTimeOffset.Now);homeName.Text=autoHomeName;
        }
        resume!.Visible=sessionActive;
        RenderGallery(true);
        home.Show();home.MoveToFront();
    }
    private void RenderGallery(bool reset){
        homeGeneration++;homeImages.Clear();homePaths.Clear();
        foreach(Node child in homeCards.GetChildren()){homeCards.RemoveChild(child);child.QueueFree();}
        foreach(Node child in yearTabs.GetChildren()){yearTabs.RemoveChild(child);child.QueueFree();}
        foreach(Node child in monthTabs.GetChildren()){monthTabs.RemoveChild(child);child.QueueFree();}
        var dates=files.Select(p=>(path:p,date:GalleryDate(p))).ToArray();
        var years=dates.Select(x=>x.date.Year).Distinct().OrderByDescending(x=>x).ToArray();
        if(reset||!years.Contains(homeYear)){homeYear=years.FirstOrDefault();homeMonth=0;}
        var months=dates.Where(x=>x.date.Year==homeYear).Select(x=>x.date.Month).Distinct().OrderByDescending(x=>x).ToArray();
        if(!months.Contains(homeMonth))homeMonth=months.FirstOrDefault();
        foreach(int year in years){
            var b=Btn(yearTabs,year+"年",()=>{homeYear=year;homeMonth=0;RenderGallery(false);},36);
            StyleHome(b);b.ToggleMode=true;b.ButtonPressed=year==homeYear;
        }
        foreach(int month in months){
            var b=Btn(monthTabs,month+"月",()=>{homeMonth=month;RenderGallery(false);},36);
            StyleHome(b);b.ToggleMode=true;b.ButtonPressed=month==homeMonth;
        }
        homeCount.Text="（"+files.Length+"件）";homeEmpty.Visible=files.Length==0;
        foreach(var item in dates.Where(x=>x.date.Year==homeYear&&x.date.Month==homeMonth)){
            string path=item.path;
            var panel=HomePanel(homeCards);panel.CustomMinimumSize=new(178,245);panel.SizeFlagsHorizontal=SizeFlags.ShrinkBegin;
            var card=Put(panel,new VBoxContainer());
            var image=Put(card,new TextureRect{CustomMinimumSize=new(138,152),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,MouseFilter=MouseFilterEnum.Stop});
            image.GuiInput+=e=>{
                if(e is InputEventMouseButton{ButtonIndex:MouseButton.Left,Pressed:true})
                    ConfirmSwitch(()=>WorkAction(()=>{OpenWork(path);sessionActive=true;home!.Hide();}));
            };
            homeImages.Add(image);homePaths.Add(path);
            var name=Put(card,new Label{Text=Path.GetFileNameWithoutExtension(path),TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis});
            name.AddThemeFontSizeOverride("font_size",13);
            Put(card,new Label{Text=item.date.ToString("yyyy/MM/dd HH:mm"),Modulate=new Color("68768b")});
            Btn(card,"開く",()=>ConfirmSwitch(()=>WorkAction(()=>{OpenWork(path);sessionActive=true;home!.Hide();})),40);
            StyleHome(card);
        }
        LoadHomeIcons(homeGeneration,homePaths.ToArray(),homeImages.ToArray());
    }
    private async void LoadHomeIcons(int generation,string[] paths,TextureRect[] images)
    {
        for(int i=0;i<paths.Length;i++){
            string path=paths[i];
            try{
                long stamp=File.GetLastWriteTimeUtc(path).Ticks;
                if(!homeIcons.TryGetValue(path,out var cached)||cached.stamp!=stamp){
                    var thumbnail=await System.Threading.Tasks.Task.Run(()=>{
                        using var stream=File.OpenRead(path);
                        var work=Paper.LoadWork(stream,out _,out string bg); if(PrepareBackdrop(bg,work.layers[0]) is {} bottom)work.layers.Insert(0,bottom);
                        return Paper.Flatten(Paper.RenderStack(work.layers));
                    });
                    if(generation!=homeGeneration||!GodotObject.IsInstanceValid(this))return;
                    cached=(stamp,MakeIcon(thumbnail));homeIcons[path]=cached;
                }
                if(generation!=homeGeneration)return;
                images[i].Texture=cached.icon;
            }catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){
                diagnostics?.Error("work_thumbnail",ex);
            }
        }
    }
    private void NewCanvas(int width,int height,string? name=null,bool manga=false)
    {
        if(sessionActive){CancelTap();Finish();}
        EndLog();
        journal.Clear();cache.Clear();compositeView=null;removed=null;
        layers.Clear();layers.Add(new Paper(manga,width,height));selected=0;
        var spec=new BackgroundSpec{color=manga?"#ffffff":"#dc3b86"};
        UseBackdrop(spec.Encode(),spec.Render(width,height,width,height));
        if(manga){paper.Name="レイヤー1";}
        else {paper.Name="色";layers.Add(new Paper(false,width,height){Name="線",BlendMode=LayerBlend.SoftLight});selected=1;}
        zoom=1;offset=Vector2.Zero;ResetTouches();RefreshLayers();
        StartLog(newName:name);sessionActive=true;home?.Hide();
        if(manga)OpenComicTool();
    }
}
