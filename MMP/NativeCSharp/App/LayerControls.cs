using Godot;
using System;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private AcceptDialog renameDialog=null!;
    private LineEdit renameInput=null!;
    private Paper? renameTarget;
    private CheckBox layerVisible=null!,layerLocked=null!;
    private HSlider layerAlpha=null!;
    private Label layerPercent=null!;
    private readonly ItemList layerRows=new(){CustomMinimumSize=new(0,184),FixedIconSize=new(48,48),MaxColumns=1,SameColumnWidth=true};
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Paper,ImageTexture> icons=new();
    private bool syncing;

    private void ChangeLayerProperty(string label,Action apply)
    {
        LayerSetting(label,()=>LayerChange(()=>{
            var before=(paper.Visible,paper.Locked,paper.LayerOpacity);
            apply();
            if(before!=(paper.Visible,paper.Locked,paper.LayerOpacity))
                diagnostics?.Write(paper.IsVector?"vector_props_v1":"raster_props_v1",0,FormattableString.Invariant($"{selected} {paper.GroupId:N} {before.Visible} {before.Locked} {before.LayerOpacity:R} {paper.Visible} {paper.Locked} {paper.LayerOpacity:R}"));
        }));
    }
    private void AddLayerProperties(Node parent)
    {
        renameDialog=new AcceptDialog{Title="レイヤー名を変更",DialogText="",OkButtonText="変更"};
        AddChild(renameDialog);
        renameDialog.AddCancelButton("キャンセル");
        var body=new VBoxContainer();renameDialog.AddChild(body);
        Put(body,new Label{Text="レイヤー名"});
        renameInput=Put(body,new LineEdit{PlaceholderText="レイヤー名",MaxLength=128,CustomMinimumSize=new(260,0)});
        layerRows.ItemActivated+=OpenLayerRename;
        layerRows.GuiInput+=e=>{
            if(e is InputEventScreenTouch {Pressed:true,DoubleTap:true} touch){
                int row=layerRows.GetItemAtPosition(touch.Position,true);
                if(row>=0)OpenLayerRename(row);
            }
        };
        renameInput.TextSubmitted+=_=>{ConfirmLayerRename();renameDialog.Hide();};
        renameDialog.Confirmed+=ConfirmLayerRename;
        renameDialog.Canceled+=()=>{renameTarget=null;diagnostics?.Write("layer_rename",0,"cancelled");};
        layerVisible=Put(parent,new CheckBox{Text="表示",Visible=false});
        layerLocked=Put(parent,new CheckBox{Text="ロック",Visible=false});
        layerVisible.Toggled+=v=>ChangeLayerProperty("visible="+v,()=>paper.Visible=v);
        layerLocked.Toggled+=v=>ChangeLayerProperty("locked="+v,()=>paper.Locked=v);
    }
    private void OpenLayerRename(long row)
    {
        if(renameDialog.Visible || selectingLayers)return;
        int index=layers.Count-1-(int)row;
        if(index<0 || index>=layers.Count)return;
        renameTarget=layers[index];
        renameInput.Text=renameTarget.Name;
        diagnostics?.Write("layer_rename",0,$"opened id={renameTarget.GroupId:N}");
        renameDialog.PopupCentered();renameInput.GrabFocus();renameInput.SelectAll();
    }
    private void ConfirmLayerRename()
    {
        var target=renameTarget;renameTarget=null;
        string name=renameInput.Text.Trim();
        if(target==null || !layers.Contains(target) || name.Length==0){diagnostics?.Write("layer_rename",0,"rejected");return;}
        if(target.Name==name){diagnostics?.Write("layer_rename",0,"unchanged");return;}
        LayerChange(()=>target.Name=name);
        diagnostics?.Write("layer_rename",0,$"changed id={target.GroupId:N}");
    }
    private void AddCompositionControls(Node parent)
    {
        var compositionRow=Put(parent,new HBoxContainer());
        blend=Put(compositionRow,new OptionButton{SizeFlagsHorizontal=Control.SizeFlags.ExpandFill,ClipText=true});
        clippingButton=Put(compositionRow,new Button{Icon=LayerSymbol("<path d='M9 7l-4 4a2.5 2.5 0 0 0 4 4l6-6a4 4 0 0 0-6-6L3 9'/>"),ToggleMode=true,TooltipText="同じ階層の下地にクリッピング"});
        alphaLockButton=Put(compositionRow,new Button{Icon=LayerSymbol("<rect x='4' y='9' width='12' height='9' rx='2'/><path d='M7 9V6a3 3 0 0 1 6 0v3M10 12v3'/>"),ToggleMode=true,TooltipText="描画済みの透明度を保持"});
        foreach(string mode in new[]{"通常","乗算","スクリーン","ソフトライト"})blend.AddItem(mode);
        clippingButton.Pressed+=()=>LayerSetting("clip",()=>Structure("clip",paper.Clipping?0:1,Guid.Empty));
        alphaLockButton.Pressed+=()=>LayerSetting("alpha_lock",()=>Structure("alpha_lock",paper.AlphaLock?0:1,Guid.Empty));
        blend.ItemSelected+=i=>LayerSetting("blend="+i,()=>{if(!paper.IsFolder && (int)paper.BlendMode!=i)Structure("blend",(int)i,Guid.Empty);});
        blend.Select((int)paper.BlendMode);
        var opacityRow=Put(parent,new HBoxContainer());
        layerPercent=Put(opacityRow,new Label{Text="100%",CustomMinimumSize=new(48,0)});
        layerAlpha=Put(opacityRow,new HSlider{MinValue=0,MaxValue=100,Step=1,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill,SizeFlagsVertical=Control.SizeFlags.ShrinkCenter});
        layerAlpha.ValueChanged+=v=>{layerPercent.Text=$"{v:0}%";if(!syncing)ChangeLayerProperty("layer_alpha="+v,()=>paper.LayerOpacity=(float)v/100);};
        var addRow=Put(parent,new HBoxContainer());
        var normal=Put(addRow,new Button{Text="＋追加"});
        SetupNormalLayerMenu(normal,()=>{
            LayerChange(()=>{int from=selected;var next=new Paper(false,paper.Width,paper.Height);layers.Insert(++selected,next);TraceReplayLayer("add",from);});
        });
        normal.TooltipText="通常レイヤーを追加";
        var animation=Put(addRow,new Button{Text="2Dアニメ",Disabled=true,TooltipText="2Dアニメレイヤー追加（未実装）"});
        var vector=Btn(addRow,"⌘追加",()=>LayerChange(()=>{int from=selected;AddVector();TraceReplayLayer("add",from);}));
        vector.TooltipText="ベクターレイヤーを追加";
        foreach(var button in new[]{normal,animation,vector}){button.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;button.ClipText=true;}
        Btn(parent,"＋調整レイヤー",AddStackAdjustment);
        Btn(parent,"合成",MergeCurrent).TooltipText="下の層と結合";
    }
    private static Texture2D LayerSymbol(string paths)
    {
        var image=new Image();
        image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='20' height='20' viewBox='0 0 20 20' fill='none' stroke='#64748b' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round'>{paths}</svg>");
        return ImageTexture.CreateFromImage(image);
    }
    private void AddLayerControls(Node parent)
    {
        var workPanel=Put(options["設定"],new VBoxContainer());
        Put(workPanel,new Label{Text="作品全体の変形"});
        Btn(workPanel,"右に90度",()=>TransformWork(CanvasTransform.Clockwise));
        Btn(workPanel,"左に90度",()=>TransformWork(CanvasTransform.Counterclockwise));
        Btn(workPanel,"作品を左右反転",()=>TransformWork(CanvasTransform.FlipHorizontal));
        Btn(workPanel,"作品を上下反転",()=>TransformWork(CanvasTransform.FlipVertical));
        Btn(parent,"フォルダーを追加",()=>Structure("folder",selected+1,Guid.NewGuid())).Visible=false;
        Btn(parent,"選択層をフォルダーへ",()=>{
            if(paper.IsFolder){Result("rejected","folder_nesting");return;}
            int target=layers.FindIndex(selected+1,l=>l.IsFolder);
            if(target<0){Result("rejected","no_folder_above");return;}
            if(paper.FolderId==layers[target].GroupId){Result("unchanged","same_folder");return;}
            Structure("attach",target,layers[target].GroupId);
        }).Visible=false;
        Btn(parent,"フォルダーから出す",()=>{
            if(paper.FolderId is Guid parentId)Structure("detach",selected,parentId);
            else Result("unchanged","no_parent");
        }).Visible=false;
        Btn(parent,"ラスタライズ",RasterizeCurrent).Visible=false;



    }
    private void Structure(string action,int target,Guid id)
    {
        LayerChange(()=>{
            diagnostics?.Write("structure_v1",0,FormattableString.Invariant($"{action} {selected} {paper.GroupId:N} {target} {id:N}"));
            selected=LayerConversion.Structure(layers,selected,action,target,id,ref removed);
        });
    }
    private OptionButton blend=null!;
    private Button clippingButton=null!,alphaLockButton=null!;
    private void RasterizeCurrent()=>ConvertLayer(false);
    private void MergeCurrent()=>ConvertLayer(true);
    private void ConvertLayer(bool merge)
    {
        if(LayerConversion.Reject(layers,selected,merge) is string reason){
            Result("rejected",reason);
            status.Text=reason switch{
                "folder_locked"=>"フォルダーがロックされています",
                "clip_group"=>"クリッピングを解除するか下地から順に結合してください",
                "blend_requires_background"=>"下地の色に依存するため、最下層から順に結合してください",
                "vector_required"=>"ベクターまたは文字レイヤーを選んでください",
                "locked"=>"レイヤーがロックされています",
                _=>"同じ階層の表示中・ロック解除済みの2層を選んでください"};
            return;
        }
        LayerChange(()=>{
            var id=Guid.NewGuid();
            diagnostics?.Write("convert_layer_v1",0,FormattableString.Invariant($"{selected} {paper.GroupId:N} {merge} {id:N}"));
            selected=LayerConversion.Apply(layers,selected,merge,id);
        });
        Result("changed",merge?"merged":"rasterized");
    }
    private void TransformWork(CanvasTransform operation)
    {
        CancelTap();Finish();ClearSelection();ClearLasso();
        diagnostics?.Write("canvas_transform_v1",0,((int)operation).ToString(System.Globalization.CultureInfo.InvariantCulture));
        LayerChange(()=>{
            var transformed=new System.Collections.Generic.List<Paper>();
            foreach(var layer in layers)transformed.Add(layer.TransformCanvas(operation));
            layers.Clear();layers.AddRange(transformed);
        });
        UpdateThumbnail();QueueRedraw();
    }
    private void RefreshLayerControls()
    {
        if(layerVisible==null)return;
        syncing=true;
        blend.Select((int)paper.BlendMode);blend.Disabled=paper.IsFolder;
        clippingButton.Disabled=paper.IsFolder||paper.IsVector||(!paper.Clipping&&Paper.ClipBase(layers,selected)==null);
        alphaLockButton.Disabled=paper.IsFolder||paper.IsVector;
        clippingButton.SetPressedNoSignal(paper.Clipping);alphaLockButton.SetPressedNoSignal(paper.AlphaLock);
        layerAlpha.Editable=!paper.IsFolder;
        layerVisible.ButtonPressed=paper.Visible;
        layerLocked.ButtonPressed=paper.Locked;layerAlpha.Value=paper.LayerOpacity*100;layerPercent.Text=$"{layerAlpha.Value:0}%";
        syncing=false;UpdateThumbnail();
    }
    private void RebuildLayerRows()
    {
        layerRows.Clear();
        for(int i=layers.Count-1;i>=0;i--){
            var item=layers[i];
            var prefix=(item.FolderId.HasValue?"↳ ":"")+(item.Clipping?"↳ ":"")+(item.IsVector?"⌘ ":"");
            int row=layerRows.AddItem(prefix+selector.GetItemText(i),item.IsFolder?null:icons.GetValue(item,MakeIcon));
            layerRows.SetItemTooltip(row,selector.GetItemText(i));
        }
        layerRows.Select(layers.Count-1-selected);
        layerRows.EnsureCurrentIsVisible();
    }
    private void UpdateThumbnail()
    {
        if(selected<0 || selected>=layers.Count || paper.IsFolder || layerRows.ItemCount!=layers.Count)return;
        icons.Remove(paper);
        layerRows.SetItemIcon(layers.Count-1-selected,icons.GetValue(paper,MakeIcon));
    }
    private static ImageTexture MakeIcon(Paper source)
    {
        const int size=72;
        var data=new byte[size*size*4];
        if(source.ContentBounds() is { } b){
            float scale=(size-8f)/Math.Max(b.width,b.height);
            float width=b.width*scale,height=b.height*scale;
            int ox=(int)((size-width)/2),oy=(int)((size-height)/2);
            if(scale>=1){
                for(int y=0;y<(int)Math.Ceiling(height);y++)for(int x=0;x<(int)Math.Ceiling(width);x++){
                    int sx=Math.Min(b.x+b.width-1,b.x+(int)(x/scale));
                    int sy=Math.Min(b.y+b.height-1,b.y+(int)(y/scale));
                    uint c=source.At(sx,sy);int i=((oy+y)*size+ox+x)*4;
                    for(int k=0;k<4;k++)data[i+k]=(byte)(c>>(8*k));
                }
            }else
            // Preserve thin lines when reducing large drawings by retaining the most opaque pixel per output cell.
            foreach(var (key,tile) in source.Pixels){
                int tx=key.x*Paper.Tile,ty=key.y*Paper.Tile;
                int x0=Math.Max(tx,b.x),x1=Math.Min(tx+Paper.Tile,b.x+b.width);
                int y0=Math.Max(ty,b.y),y1=Math.Min(ty+Paper.Tile,b.y+b.height);
                for(int y=y0;y<y1;y++){
                    int dy=oy+(int)((y-b.y)*scale);
                    for(int x=x0;x<x1;){
                        int cell=(int)((x-b.x)*scale),dx=ox+cell,i=(dy*size+dx)*4;
                        int end=Math.Min(x1,Math.Max(x+1,b.x+(int)Math.Ceiling((cell+1)/scale)));
                        if(data[i+3]!=255)for(int px=x;px<end;px++){
                            uint c=tile[(y-ty)*Paper.Tile+px-tx];uint alpha=c>>24;
                            if(alpha==0 || alpha<data[i+3])continue;
                            for(int k=0;k<4;k++)data[i+k]=(byte)(c>>(8*k));
                            if(alpha==255)break;
                        }
                        x=end;
                    }
                }
            }
        }
        using var image=Image.CreateFromData(size,size,false,Image.Format.Rgba8,data);
        return ImageTexture.CreateFromImage(image);
    }
}

