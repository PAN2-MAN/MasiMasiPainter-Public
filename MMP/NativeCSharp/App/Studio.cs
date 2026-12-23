using Godot;
using System;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private Action? SyncBrushChoices;
    private readonly ScrollContainer toolScroll=new();
    private Button saveTimingButton=null!;

    private readonly System.Collections.Generic.Dictionary<string,VBoxContainer> options=new();
    private readonly System.Collections.Generic.List<Button> vectorTools=new();
    private string shownOptions="ブラシ";
    private System.Action? restoreBrush;
    private void ShowOptions(string name){
        if(shownOptions=="通常選択"&&name!="通常選択"&&!retainRegion.ButtonPressed&&paper.Region!=null){
            SetRegion("clear",null);
            diagnostics?.Write("selection_retention",0,"cleared");
        }
        if(name!="テキスト"&&CaptionMode||name!="コマ割り"&&ComicMode)ClearLasso();
        shownOptions=name;
        if(name!="ベクター消しゴム"&&tip==Tip.Eraser&&commonPanel!=null&& !commonPanel.Visible)restoreBrush?.Invoke();
        if(commonPanel!=null){
            commonPanel.Visible=name!="ベクター消しゴム";
            ScheduleStudioLayout();
        }
        foreach(var pair in options)pair.Value.Visible=pair.Key==name;
        var section=options[name];
        if(name!="ブラシ")section.GetParent().MoveChild(section,0);
        foreach(var shortcut in vectorTools)shortcut.SetPressedNoSignal(shortcut.TooltipText==name);
        ls.ScrollVertical=0;
        diagnostics?.Write("tool_options",0,name);
    }
    private readonly ColorRect rail=new(),left=new(),right=new(),head=new(),foot=new(),top=new();
    private readonly HBoxContainer actions=new();
    private readonly Label scaleLabel=new(){CustomMinimumSize=new(60,0)};
    private readonly ScrollContainer ls=new(),rs=new();
    private VBoxContainer commonPanel=null!;
    private ScrollContainer brushListScroll=null!,brushSettingsScroll=null!;
    private bool layoutPending;
    private void ScheduleStudioLayout(){
        if(layoutPending)return;layoutPending=true;
        Callable.From(()=>{layoutPending=false;if(IsInsideTree())LayoutStudio();}).CallDeferred();
    }
    private static readonly Color TextColor=new("334365");
    private static T Put<T>(Node parent,T child) where T:Control
    {
        parent.AddChild(child);
        return child;
    }
    private static void Blank(Node parent,int height,int width=0)=>Put(parent,new Control{CustomMinimumSize=new(width,height)});
    private Button Btn(Node parent,string title,Action click,int h=34)
    {
        var b=Put(parent,new Button{Text=title,CustomMinimumSize=new(0,h)});
        b.Pressed+=()=>RunCommand(b,title,click);
        return b;
    }
    private static VBoxContainer PanelContent(Control panel,ScrollContainer scroll)
    {
        Put(panel,scroll);
        scroll.HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled;
        var box=Put(scroll,new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        box.AddThemeConstantOverride("separation",6);
        return box;
    }
    private static void Place(Control c,float x,float y,float w,float h)
    {
        c.Position=new(x,y);c.Size=new(Math.Max(1,w),Math.Max(1,h));
    }
    private void TraceReplayLayer(string action,int from)
    {
        if(!paper.IsFolder || action=="select")
            diagnostics?.Write(paper.IsVector?"vector_layer_v1":"raster_layer_v1",0,FormattableString.Invariant($"{action} {from} {selected} {layers.Count} {paper.GroupId:N}"));
    }
    private void LayoutStudio()
    {
        bool small=Size.X<=1000;
        float r=small?40:44,l=small?180:220,w=small?210:280,h=Size.Y-100,x=r+l,end=Size.X-w;
        Place(highlight,Math.Max(0,Size.X-126),6,116,43);
        historyInfo.ClipText=status.ClipText=true;
        historyInfo.TooltipText=historyInfo.Text;
        float infoWidth=Math.Min(300,Size.X*.36f);
        Place(historyInfo,Size.X-infoWidth-116,10,infoWidth,24);
        Place(status,10,10,Size.X-infoWidth-144,24);
        Place(saveTimingButton,Size.X-110,4,102,36);
        works.CustomMinimumSize=new Vector2(Math.Clamp(Size.X-610,70,148),34);
        Place(head,0,0,Size.X,55);Place(foot,0,Size.Y-44,Size.X,44);
        Place(rail,0,56,r-1,h);Place(left,r,56,l-1,h);Place(right,end+1,56,w-1,h);
        Place(toolScroll,1,4,r-3,h-8);
        if(commonPanel!=null){
            float commonHeight=commonPanel.Visible?commonPanel.GetCombinedMinimumSize().Y:0;
            Place(commonPanel,8,6,l-16,commonHeight);
            float top=commonHeight+14;
            Place(ls,8,top,l-16,Math.Max(60,h-top-6));
            float listHeight=Math.Max(40,h-top-54);
            if(brushListScroll!=null)brushListScroll.CustomMinimumSize=new(0,listHeight);
            if(brushSettingsScroll!=null)brushSettingsScroll.CustomMinimumSize=new(0,listHeight);
            if(setRail.GetParent() is ScrollContainer setScroll)setScroll.CustomMinimumSize=new(48,listHeight);
        }else Place(ls,8,6,l-16,h-12);
        float refHeight=Math.Min(270,h*.38f);
        if(referencePanel!=null)Place(referencePanel,8,6,w-16,refHeight);
        Place(rs,8,refHeight+12,w-16,h-refHeight-18);
        Place(top,x,56,end-x,54);
        actions.Position=new(Math.Max(0,end-x-actions.GetCombinedMinimumSize().X-10),8);
        View=new Rect2(x,110,end-x,Size.Y-154);
        QueueRedraw();
    }
    public override void _Ready()
    {
        // Keep controls usable in iPad points on Retina displays.
        if(OS.GetName()=="Windows"&&DisplayServer.GetName()!="headless")
            GetWindow().Mode=Window.ModeEnum.Maximized;
        if(OS.GetName()=="iOS"){
            var window=GetWindow();
            window.ContentScaleMode=Window.ContentScaleModeEnum.Disabled;
            window.ContentScaleFactor=Math.Clamp(window.Size.X/1024f,1f,2f);
        }
        journal.Changed+=OnEdit;
        AppDomain.CurrentDomain.UnhandledException+=OnFatal;
        Input.UseAccumulatedInput=false;
        var font=new FontFile();
        Theme=new Theme{DefaultFontSize=13};
        lettering.LoadDynamicFont("res://ZenMaruGothic-Regular.ttf");
        if(font.LoadDynamicFont("res://ZenMaruGothic-Regular.ttf")==Error.Ok)Theme.DefaultFont=font;
        RenderingServer.SetDefaultClearColor(new Color("e6ebf2"));
        foreach(string type in new[]{"Button","Label","OptionButton","LineEdit","CheckBox","TextEdit"})
        {
            foreach(string state in new[]{"font_color","font_hover_color","font_pressed_color","font_focus_color","font_hover_pressed_color"})
                Theme.SetColor(state,type,TextColor);
            foreach(string state in new[]{"normal","hover","pressed","hover_pressed","focus"})
            {
                if(type=="Label" || type=="CheckBox")continue;
                var style=new StyleBoxFlat{BgColor=new Color(state.Contains("pressed")?"dae5ff":state=="hover"?"eaf0ff":"f6f8fd"),
                    BorderColor=new Color(state=="normal"?"d4def0":"8daaff"),DrawCenter=state!="focus"};
                style.SetCornerRadiusAll(7);style.SetBorderWidthAll(1);
                style.ContentMarginLeft=5;style.ContentMarginRight=5;
                Theme.SetStylebox(state,type,style);
            }
        }
        foreach(string state in new[]{"slider","grabber_area","grabber_area_highlight"})
        {
            var track=new StyleBoxFlat{BgColor=new Color(state=="slider"?"cdd6e6":"7395ed"),ContentMarginTop=3,ContentMarginBottom=3};
            track.SetCornerRadiusAll(3);
            Theme.SetStylebox(state,"HSlider",track);
        }
        Theme.SetColor("caret_color","LineEdit",TextColor);Theme.SetColor("caret_color","TextEdit",TextColor);
        foreach(var c in new[]{head,rail,left,right,top,foot}){c.Color=Colors.White;AddChild(c);}
        foot.Color=new Color("eef2f7");
        Put(head,new Label{Text="MMP    V22",Position=new(15,17)});
        Put(foot,status).Position=new(14,12);
        Put(foot,historyInfo);
        saveTimingButton=Btn(foot,"計測を保存",SaveTimes,36);
        rail.Color=new Color("f8faff");
        var tools=PanelContent(rail,toolScroll);
        tools.AddThemeConstantOverride("separation",2);
        var box=PanelContent(left,ls);
        ls.HorizontalScrollMode=ScrollContainer.ScrollMode.Auto;
        ls.ClipContents=true;
        foreach(var title in new[]{"ブラシ","ベクター消しゴム","バケツ","設定","補助","編集","ベジェ","描き直し","選択","移動","点編集","スムース","歪み","メッシュ","投げ縄塗り","通常選択","グラデ","線消去","テキスト","コマ割り"}){
            var section=Put(box,new VBoxContainer{Visible=title=="ブラシ"});
            options.Add(title,section);
            if(title!="ブラシ")Put(section,new Label{Text=title});
        }
        var group=new ButtonGroup();
        Tip brush=Tip.Round;
        restoreBrush=()=>tip=brush;
        Button Tool(string name,Action click)
        {
            var b=Btn(tools,name,()=>{ShowOptions(name=="バケツ"?"バケツ":"ブラシ");click();},44); b.ToggleMode=true;b.ButtonGroup=group;
            b.AddThemeFontSizeOverride("font_size",9);b.AddThemeConstantOverride("h_separation",0);b.ClipText=true;StyleRailButton(b,name);return b;
        }
        var pen=Tool("ブラシ",()=>{ClearLasso();ClearSelection();bucket=false;pickingColor=false;tip=brush;});
        pen.ButtonPressed=true;
        var eraser=Tool("消しゴム",()=>{ClearLasso();ClearSelection();bucket=false;pickingColor=false;tip=Tip.Eraser;});
        void ChooseRegion(int mode){
            StartRegion("通常選択");
            regionShape.Selected=mode;regionShape.EmitSignal(OptionButton.SignalName.ItemSelected,mode);
        }
        Button Section(string title,string label,bool vectorOnly=true){
            var shortcut=Btn(tools,label,()=>{
                ShowOptions(title);
                if(title=="投げ縄塗り")StartLasso();
                if(title=="コマ割り")OpenComicTool();
            },44);
            shortcut.AddThemeFontSizeOverride("font_size",9);
            shortcut.AutowrapMode=TextServer.AutowrapMode.Arbitrary;shortcut.ClipText=true;shortcut.TooltipText=title;
            StyleRailButton(shortcut,label);
            shortcut.ToggleMode=vectorOnly;
            if(vectorOnly)vectorTools.Add(shortcut);
            return shortcut;
        }
        Section("投げ縄塗り","投げ縄\n塗り",false);
        bucketTool=Tool("バケツ",()=>{ClearLasso();ClearSelection();pickingColor=false;bucket=true;}); brushTool=pen; rubberTool=eraser;
        var autoSelect=Tool("自動\n選択",()=>ChooseRegion(3));
        int rasterSelectionShape=0;
        var rasterSelect=Tool("投げ縄",()=>ChooseRegion(rasterSelectionShape));
        BindSelectionMenu(rasterSelect,mode=>{rasterSelectionShape=mode switch{0=>0,1=>1,2=>2,_=>5};ChooseRegion(rasterSelectionShape);},false);
        var moveTool=Tool("移動",()=>ChooseRegion(4));
        var scaleTool=Tool("拡大\n縮小",()=>ChooseRegion(6));
        Section("コマ割り","コマ割り",false);
        Tool("テキスト",ArmCaption);
        Tool("スポイト",()=>{ClearLasso();ClearSelection();bucket=false;pickingColor=true;});
        var gradientTool=Tool("グラデ",()=>StartRegion("グラデ"));Section("編集","編集");Section("ベジェ","ベジェ");Section("描き直し","描き\n直し");
        var vectorSelect=Section("選択","選択");
        BindSelectionMenu(vectorSelect,mode=>{ShowOptions("選択");SelectionMode(false);vectorSelectionShape=mode;},true);
        vectorSelect.Pressed+=()=>{if(paper.IsVector)SelectionMode(false);};
        Section("移動","移動\n変形");Section("点編集","点編集");
        Section("スムース","スムース");Section("歪み","歪み");Section("メッシュ","メッシュ");
        Section("補助","補助",false);Section("設定","設定",false);
        var common=commonPanel=Put(left,new VBoxContainer());
        common.AddThemeConstantOverride("separation",4);box=common;
        AddColorSlots(box);
        AddWheel(box);
        AddColorPalette(box);
        var sizeRow=Put(box,new HBoxContainer());
        sizeRow.AddThemeConstantOverride("separation",7);
        pressure.Text="";pressure.TooltipText="筆圧で太さを変える";Put(sizeRow,pressure);
        spin.CustomMinimumSize=Vector2.Zero;spin.Visible=false;
        Put(sizeRow,spin);AddRoundValue(sizeRow,spin,"太さ",false);Put(sizeRow,slider);
        Link(spin,slider);spin.ValueChanged+=v=>width=(float)v;
        var opacity=Put(box,new HBoxContainer());
        opacity.AddThemeConstantOverride("separation",7);
        Put(opacity,quickAlphaPressure);
        alpha.Visible=false;Put(opacity,alpha);AddRoundValue(opacity,alpha,"不透明度",true);
        Link(alpha,Put(opacity,new HSlider{Value=100,SizeFlagsHorizontal=SizeFlags.ExpandFill}));
        box=options["ブラシ"];
        var listPage=Put(box,new VBoxContainer());
        var settingsViewport=brushSettingsScroll=Put(box,new ScrollContainer{Visible=false,CustomMinimumSize=new(0,164),HorizontalScrollMode=ScrollContainer.ScrollMode.Auto,
            SizeFlagsHorizontal=SizeFlags.ExpandFill,ClipContents=true});
        var settingsPage=Put(settingsViewport,new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        Button reorder=null!,openSettings=null!,backSettings=null!;
        void BrushPage(bool settings){
            listPage.Visible=!settings;settingsViewport.Visible=settings;
            settingsViewport.ScrollVertical=0;
            reorder.Visible=!settings;openSettings.Visible=!settings;backSettings.Visible=settings;
            // Preserve the scroll position of the surrounding tool panel.
            diagnostics?.Write("brush_settings_view",0,settings?"settings":"list");
        }
        var setRow=Put(listPage,new HBoxContainer());BuildSets(setRow);
        var list=brushListScroll=Put(setRow,new ScrollContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,CustomMinimumSize=new(0,164),HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled});
        var slots=Put(list,new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        slots.AddThemeConstantOverride("separation",6);
        var brushes=new ButtonGroup();
        var presets=new (Tip kind,string label)[]{
            (Tip.Round,"丸ペン"),(Tip.Square,"四角ブラシ"),(Tip.Marker,"マーカー"),
            (Tip.RoundBrush,"標準ブラシ"),(Tip.DirectionSquare,"修正ペン"),(Tip.Stepped,"書き文字ペン"),
            (Tip.Outline,"フチ付きブラシ"),(Tip.Rainbow,"虹ペン（メインのみ）"),(Tip.Rainbow,"虹ペン（両色変化）"),
            (Tip.Bubble,"吹き出しペン"),(Tip.SoftOutline,"ぼかしフチペン"),
            (Tip.Airbrush,"エアブラシ"),(Tip.GrainAir,"エアブラシ（粒子）"),
            (Tip.CopicBrush,"コピック（筆）"),(Tip.CopicMarker,"コピック（マーカー）"),
            (Tip.SaiWater,"水彩（SAI方式）"),(Tip.Water,"水彩（混色）"),(Tip.Pencil,"濃度鉛筆")
        };
        var choices=new System.Collections.Generic.Dictionary<string,Button>();
        var values=brushValues;
        brushSlots=slots;
        static bool Shared(Tip kind)=>kind is Tip.Round or Tip.Square or Tip.RoundBrush;
        void SelectBrush(Tip kind,string label,bool activate){
            if(paper.IsVector&&!Shared(kind)){Result("rejected","raster_only");return;}
            if(activate){CancelTap();Finish();ClearLasso();ClearSelection();pickingColor=bucket=false;}
            bool keepEraser=!activate&&tip==Tip.Eraser;
            if(tip==Tip.Eraser)tip=brush;
            if(activePreset!=label){
                values[activePreset]=(spin.Value,alpha.Value,pressure.ButtonPressed);
                if(values.TryGetValue(label,out var saved)){
                    spin.Value=saved.size;alpha.Value=saved.opacity;pressure.ButtonPressed=saved.pressure;
                }else{
                    spin.Value=12;alpha.Value=100;
                    pressure.ButtonPressed=kind is Tip.Round or Tip.RoundBrush or Tip.Stepped or Tip.CopicBrush or Tip.SoftOutline;
                }
                activePreset=label;
            }
            brush=kind;
            if(activate||tip!=Tip.Eraser)tip=kind;
            if(activate)pen.ButtonPressed=true;
            if(kind is Tip.Airbrush or Tip.GrainAir or Tip.CopicBrush or Tip.CopicMarker)SwitchMedia(kind);
            if(kind==Tip.Rainbow)rainbowBoth.SetPressedNoSignal(label==presets[8].label);
            angle.Visible=markerPressure.Visible=kind==Tip.Marker;pressure.Visible=kind!=Tip.Marker;
            if(keepEraser)tip=Tip.Eraser;
            foreach(var pair in choices)pair.Value.SetPressedNoSignal(pair.Key==label);
            diagnostics?.Write("brush_choice",0,FormattableString.Invariant($"kind={(int)kind} size={spin.Value} alpha={alpha.Value} pressure={pressure.ButtonPressed} both={rainbowBoth.ButtonPressed}"));
        }
        foreach(var (kind,label) in presets){
            var button=Btn(slots,label,()=>SelectBrush(kind,label,true),42);
            button.Alignment=HorizontalAlignment.Left;
            button.ClipText=true;button.TooltipText=label;button.AddThemeFontSizeOverride("font_size",11);button.ToggleMode=true;button.ButtonGroup=brushes;button.ButtonPressed=kind==Tip.Round;
            choices[label]=button;
        }
        string[] basicOrder={"標準ブラシ","書き文字ペン","四角ブラシ","修正ペン","丸ペン","マーカー"};
        for(int i=0;i<basicOrder.Length;i++)slots.MoveChild(choices[basicOrder[i]],i);
        var settingsRow=Put(box,new HBoxContainer());
        reorder=Btn(settingsRow,"並べ替え",()=>ArrangeBrushes(reorder),30);
        openSettings=Btn(settingsRow,"ブラシ設定",()=>BrushPage(true),30);
        backSettings=Btn(settingsRow,"ブラシ一覧へ",()=>BrushPage(false),30);
        backSettings.Visible=false;
        foreach(var button in new[]{reorder,openSettings,backSettings}){
            button.SizeFlagsHorizontal=SizeFlags.ExpandFill;button.AddThemeFontSizeOverride("font_size",11);
        }
        var specific=DetailSection(settingsPage,"ブラシ固有の設定");
        rainbowBoth.Toggled+=both=>{
            if(brush==Tip.Rainbow)SelectBrush(brush,presets[both?8:7].label,true);
        };
        SyncBrushChoices=()=>{
            bool v=paper.IsVector;
            SyncVectorEraserControls();
            autoSelect.Visible=moveTool.Visible=scaleTool.Visible=rasterSelect.Visible=gradientTool.Visible=tonePanel.Visible=regionErase.Visible=!v;
            if(v && (shownOptions=="通常選択"||shownOptions=="グラデ")){ClearLasso();ShowOptions("ブラシ");}
            foreach(var shortcut in vectorTools)shortcut.Visible=v;
            if(!v && vectorTools.Exists(button=>button.TooltipText==shownOptions))ShowOptions("ブラシ");
            FilterSets();
            if(v&&!Shared(brush))SelectBrush(Tip.Round,presets[0].label,false);
        };
        angle.Visible=false;angle.TooltipText="マーカー角度";
        var markerLabel=Put(specific,new Label{Text="角度（°）"});
        Put(specific,angle);Put(specific,markerPressure);
        Put(specific,rollSync);
        markerPressure.VisibilityChanged+=SyncRollControl;
        rollSync.Toggled+=v=>{
            DetailProfile.MarkerRollSync=v;SaveDetailProfiles();
            diagnostics?.Write("brush_detail_change",0,"marker_roll "+v);
            if(v)InstallRoll();
        };SyncRollControl();
        angle.VisibilityChanged+=()=>markerLabel.Visible=angle.Visible;
        markerLabel.Visible=angle.Visible;
        AddRoundPenOptions(specific);
        AddSquareAirOptions(specific);AddWetControls(specific);AddDecorControls(specific);AddCommonDetailControls(settingsPage,specific);
        // Keep the settings inside the left panel even at the narrow layout width.
        void FitSettings(Control control){
            if(control is Label label){label.AutowrapMode=TextServer.AutowrapMode.WordSmart;label.SizeFlagsHorizontal=SizeFlags.ExpandFill;}
            if(control is Button button){button.AutowrapMode=TextServer.AutowrapMode.WordSmart;button.ClipText=true;button.SizeFlagsHorizontal=SizeFlags.ExpandFill;}
            foreach(Node child in control.GetChildren())if(child is Control c)FitSettings(c);
        }
        FitSettings(settingsPage);
        InitBrushPreferences(presets,choices);
        LoadResponses();LoadDetailProfiles();
        Put(top,actions);
        Btn(actions,"取り消し",()=>History(false));Btn(actions,"やり直し",()=>History(true));
        Btn(actions,"消しゴム切替",()=>{ClearLasso();ClearSelection();bucket=false;tip=tip==Tip.Eraser?brush:Tip.Eraser;(tip==Tip.Eraser?eraser:pen).ButtonPressed=true;});
        Btn(actions,"全消去",ClearCurrentLayer);
        Blank(actions,1,18);
        Btn(actions,"−",()=>{zoom=Math.Max(.25f,zoom*.8f);QueueRedraw();});
        Btn(actions,"＋",()=>{zoom=Math.Min(64,zoom*1.25f);QueueRedraw();});
        Put(actions,scaleLabel);Blank(actions,1,30);
        Btn(actions,"全体表示",()=>{zoom=1;offset=Vector2.Zero;QueueRedraw();});


        var layersBox=PanelContent(right,rs);
        BuildReference();
        rs.HorizontalScrollMode=ScrollContainer.ScrollMode.ShowNever;
        AddGuides(options["補助"]);
        Put(options["バケツ"],protectEdge);
        Put(options["バケツ"],transparentPaint);Put(options["バケツ"],splitPaint);
        foreach(int value in gaps)gap.AddItem(value==0?"隙間 OFF":$"隙間 {value}px");
        gap.Select(4);Put(options["バケツ"],gap);
        Put(layersBox,new Label{Text="レイヤー"});
        AddCompositionControls(layersBox);
        Put(layersBox,layerRows);
        SetupLayerGestures();BuildBackdrop(layersBox);
        layerRows.ItemSelected+=i=>selector.EmitSignal(OptionButton.SignalName.ItemSelected,layers.Count-1-(int)i);
        Put(layersBox,selector);selector.Visible=false;selector.ItemSelected+=i=>LayerSetting("active_layer="+i,()=>{ClearLasso();ClearSelection();CancelTap();Finish();int from=selected;selected=(int)i;TraceReplayLayer("select",from);RefreshLayers();});
        AddLayerProperties(layersBox);
        AddLayerControls(layersBox);SetupImageImport();
        AddSelectionControls(options["編集"]);
        AddLassoControls(options["投げ縄塗り"]);AddRegionControls();CaptionControls(options["テキスト"]);ComicControls(options["コマ割り"]);
        AddVectorEraserControls(options["ベクター消しゴム"]);
        Btn(layersBox,"削除復元",()=>{if(removed!=null)Structure("restore",Math.Min(removedIndex,layers.Count),removed.GroupId);else Result("unchanged","nothing_deleted");}).Visible=false;
        
        Put(options["バケツ"],all);Put(options["バケツ"],vector);
        SetupCanvasSettings();
        var inputSettings=Put(options["設定"],new VBoxContainer());
        Put(inputSettings,new Label{Text="入力と指の操作"});
        Put(inputSettings,tapFill); Put(inputSettings,early); Put(inputSettings,palm); Put(inputSettings,allowFinger);
        Put(inputSettings,autoHold);Put(inputSettings,new Label{Text="スムースの強さ（%）"});Put(inputSettings,holdStrength);
        SetupInputPreferences();
        autoHold.Toggled+=on=>diagnostics?.Write("hold_enabled",0,on.ToString());
        holdStrength.ValueChanged+=v=>diagnostics?.Write("hold_strength",0,v.ToString());

        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--touch-test"))Callable.From(TestTouch).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--dialog-test"))Callable.From(TestDialogBounds).CallDeferred();
        AddWorks();RefreshLayers();WatchSettings(this);
        if(OS.GetCmdlineUserArgs().Length==0){BuildHome();ShowHome();}
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--caption-test"))Callable.From(TestCaption).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--library-test"))Callable.From(TestLibrary).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--canvas-settings-test"))Callable.From(TestCanvasSettings).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--image-import-test"))Callable.From(TestImageImport).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--normal-menu-test"))Callable.From(TestNormalLayerMenu).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--home-test"))Callable.From(TestHome).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--tooltouch-test"))Callable.From(TestToolTouch).CallDeferred();
        Put(head,highlight);
        highlight.Pressed+=MarkPrevious;
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--highlight-test"))Callable.From(TestHighlight).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--wet-test"))Callable.From(TestWet).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--large-region"))Callable.From(TestLargeRegion).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--region-test"))Callable.From(TestRegion).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--pick-test"))Callable.From(TestColorPick).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--metrics-test"))Callable.From(TestMetrics).CallDeferred();
        commonPanel.MinimumSizeChanged+=ScheduleStudioLayout;Resized+=LayoutStudio;LayoutStudio();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--results-test"))Callable.From(TestResults).CallDeferred();
        GD.Print("MMP V22 ready");
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--s4-test"))Callable.From(TestLayers).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--studioflow-test"))Callable.From(TestStudioFlow).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--s3-test"))Callable.From(TestProduction).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--vector-test"))Callable.From(TestVector).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--overhead-test"))Callable.From(TestOverhead).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--vectorcut-test"))Callable.From(TestVectorCutReplay).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--vectorerase-test"))Callable.From(TestVectorEraseReplay).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--finger-erase-test"))Callable.From(TestFingerEraseReplay).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--lasso-test"))Callable.From(TestLassoPaint).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--vectorfill-test"))Callable.From(TestVectorFillReplay).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--vectorreplay-test"))Callable.From(TestVectorReplay).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--response-test"))Callable.From(TestResponseProfiles).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--brush-settings-test"))Callable.From(TestBrushSettings).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--base-test"))Callable.From(TestBaseReplay).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--history-test"))Callable.From(TestHistoryReplay).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--properties-test"))Callable.From(()=>TestMultiFill(true)).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--multifill-test"))Callable.From(()=>TestMultiFill(false)).CallDeferred();
        foreach(string test in OS.GetCmdlineUserArgs())
            if(test is "--fillgap-test" or "--fillfull-test")Callable.From(()=>TestFillReplay(test=="--fillfull-test")).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--filter-test"))Callable.From(TestFilters).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--replay-test"))Callable.From(TestReplay).CallDeferred();
        if(Array.Exists(OS.GetCmdlineUserArgs(),a=>a=="--stroke-test"))Callable.From(TestStroke).CallDeferred();
    }
}







