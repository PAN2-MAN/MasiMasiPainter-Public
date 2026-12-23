using Godot;
using System;
using System.Collections.Generic;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private HBoxContainer layerActions=null!;
    private Paper? actionLayer, gestureLayer;
    private Vector2 gestureStart,gestureCurrent;
    private int gestureFinger=-2;
    private bool handleDrag;
    private Paper? iconTarget;
    private int iconFinger=-2,iconKind;
    private Vector2 iconStart;
    private ulong gestureDown;
    private bool longPressed;
    private readonly HashSet<Paper> folderSelection=new();
    private bool selectingLayers;
    private VBoxContainer folderActions=null!;
    private PopupMenu folderMenu=null!,conversionMenu=null!;

    private void SetupLayerGestures()
    {
        layerRows.ClipContents=true;
        var panel=new StyleBoxFlat{BgColor=Colors.White,BorderColor=new Color("d4def0")};
        panel.SetBorderWidthAll(1);
        panel.ContentMarginLeft=48;
        panel.ContentMarginRight=24;
        layerRows.AddThemeStyleboxOverride("panel",panel);
        foreach(string color in new[]{"font_color","font_selected_color","font_hovered_color","font_hovered_selected_color"})
            layerRows.AddThemeColorOverride(color,Colors.Black);
        foreach(string state in new[]{"selected","selected_focus"}){
            var selectedStyle=new StyleBoxFlat{BgColor=new Color("d8e5ff")};
            selectedStyle.SetCornerRadiusAll(4);
            layerRows.AddThemeStyleboxOverride(state,selectedStyle);
        }
        layerRows.AddThemeFontSizeOverride("font_size",12);
        layerActions=Put(layerRows,new HBoxContainer{Visible=false,Alignment=BoxContainer.AlignmentMode.Begin});
        layerActions.AddThemeConstantOverride("separation",0);
        void ActionColor(Button button,string color){
            foreach(string state in new[]{"normal","hover","pressed"}){
                var style=new StyleBoxFlat{BgColor=new Color(color)};
                button.AddThemeStyleboxOverride(state,style);
            }
        }
        ActionColor(Btn(layerActions,"複製",()=>LayerRowAction(false),0),"83d6f3");
        ActionColor(Btn(layerActions,"削除",()=>LayerRowAction(true),0),"f27880");
        folderActions=new VBoxContainer{Visible=false};
        var listParent=layerRows.GetParent();listParent.AddChild(folderActions);
        listParent.MoveChild(folderActions,layerRows.GetIndex());
        Btn(folderActions,"フォルダに収納",ShowFolderChoices);
        Btn(folderActions,"レイヤー変換",()=>{conversionMenu.Position=(Vector2I)folderActions.GetGlobalRect().End;conversionMenu.Popup();});
        BuildFilters();
        Btn(folderActions,"フィルター",()=>{
            if(folderSelection.Count!=1||!folderSelection.Contains(paper)){
                status.Text="対象の通常レイヤーを1枚選んでください";Result("rejected","filter_selection");return;
            }
            EndLayerSelection();OpenFilters();
        });
        SetupEffectMenu();
        Btn(folderActions,"フォルダー追加",()=>{Structure("folder",selected+1,Guid.NewGuid());EndLayerSelection();});
        Btn(folderActions,"選択終了",EndLayerSelection);
        folderMenu=new PopupMenu();AddChild(folderMenu);
        folderMenu.IdPressed+=id=>{if(id>=0 && id<layers.Count && layers[(int)id].IsFolder)StoreSelectedInFolder(layers[(int)id]);};
        conversionMenu=new PopupMenu();AddChild(conversionMenu);
        conversionMenu.AddItem("ラスタライズ",0);conversionMenu.AddItem("下の層と合成",1);
        conversionMenu.IdPressed+=id=>{LayerSetting("layer_conversion",()=>{if(id==0)RasterizeCurrent();else MergeCurrent();});EndLayerSelection();};
        layerRows.GuiInput+=StartLayerGesture;
        layerRows.Draw+=DrawLayerHandles;
        layerRows.GetVScrollBar().ValueChanged+=_=>{layerRows.QueueRedraw();PositionLayerActions();};
        layerRows.Resized+=()=>{layerRows.QueueRedraw();PositionLayerActions();};
    }
    private int LayerRowAt(Vector2 local)
    {
        for(int r=0;r<layerRows.ItemCount;r++){
            var rect=layerRows.GetItemRect(r);
            if(local.Y>=rect.Position.Y && local.Y<rect.End.Y)return r;
        }
        return -1;
    }
    private Vector2 LayerLocal(Vector2 viewport)=>layerRows.GetGlobalTransformWithCanvas().AffineInverse()*viewport;
    private bool HandleLayerIconInput(InputEvent e)
    {
        if(renameDialog!=null && renameDialog.Visible)return false;
        Vector2 pos;int finger;bool down=false,up=false,cancel=false;
        switch(e){
            case InputEventScreenTouch t:
                pos=t.Position;finger=t.Index;down=t.Pressed;up=!t.Pressed;cancel=t.Canceled;break;
            case InputEventScreenDrag d:pos=d.Position;finger=d.Index;break;
            case InputEventMouseButton b when b.Device!=-1 && b.ButtonIndex==MouseButton.Left:
                pos=b.Position;finger=-1;down=b.Pressed;up=!b.Pressed;break;
            case InputEventMouseMotion m when m.Device!=-1:pos=m.Position;finger=-1;break;
            default:return false;
        }
        if(layerRows.GetParent()==null || !layerRows.IsVisibleInTree())return false;
        var local=LayerLocal(pos);
        int kind=local.X>=24 && local.X<48?1:local.X>=layerRows.Size.X-24 && local.X<layerRows.Size.X?2:0;
        if(down && iconFinger==-2 && kind!=0 && new Rect2(Vector2.Zero,layerRows.Size).HasPoint(local) && actionLayer==null){
            int row=LayerRowAt(local);
            if(row<0)return false;
            iconTarget=layers[layers.Count-1-row];iconFinger=finger;iconKind=kind;iconStart=local;return true;
        }
        if(iconFinger!=finger)return false;
        if(up){
            var target=iconTarget;int expected=iconKind;
            iconFinger=-2;iconTarget=null;
            if(!cancel && target!=null && kind==expected && local.DistanceTo(iconStart)<20 && layers.Contains(target)){
                SelectLayerItem(target);
                if(expected==1)ChangeLayerProperty("visible="+(!target.Visible),()=>target.Visible=!target.Visible);
                else ChangeLayerProperty("locked="+(!target.Locked),()=>target.Locked=!target.Locked);
                RefreshLayers();layerRows.QueueRedraw();
            }
        }
        return true;
    }
    private void StartLayerGesture(InputEvent e)
    {
        Vector2 p;int finger;
        if(e is InputEventScreenTouch {Pressed:true} touch){
            if(touch.DoubleTap)return;
            p=touch.Position;finger=touch.Index;
        }else if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} mouse && mouse.Device!=-1){
            if(mouse.DoubleClick)return;
            p=mouse.Position;finger=-1;
        }else return;
        if(gestureFinger!=-2)return;
        int row=LayerRowAt(p);
        if(row<0){CloseLayerActions();return;}
        gestureLayer=layers[layers.Count-1-row];
        gestureStart=gestureCurrent=p;gestureFinger=finger;handleDrag=p.X<24;gestureDown=Time.GetTicksMsec();longPressed=false;
        if(actionLayer!=gestureLayer)CloseLayerActions();
    }
    private bool HandleLayerGestureInput(InputEvent e)
    {
        if(gestureFinger==-2)return false;
        Vector2 position;bool end=false,cancel=false;
        if(e is InputEventScreenDrag drag && drag.Index==gestureFinger)position=drag.Position;
        else if(e is InputEventScreenTouch touch && touch.Index==gestureFinger && !touch.Pressed){
            position=touch.Position;end=true;cancel=touch.Canceled;
        }else if(gestureFinger==-1 && e is InputEventMouseMotion motion && motion.Device!=-1)position=motion.Position;
        else if(gestureFinger==-1 && e is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:false} mouse && mouse.Device!=-1){
            position=mouse.Position;end=true;
        }else return false;
        gestureCurrent=LayerLocal(position);
        var delta=gestureCurrent-gestureStart;
        if(handleDrag)layerRows.QueueRedraw();
        if(!end)return handleDrag || Math.Abs(delta.X)>24;
        var item=gestureLayer;bool handle=handleDrag;
        gestureFinger=-2;gestureLayer=null;handleDrag=false;layerRows.QueueRedraw();
        if(cancel || item==null || !layers.Contains(item))return handle;
        if(longPressed){longPressed=false;return true;}
        if(selectingLayers && !handle && delta.Length()<12){
            ToggleFolderSelection(item);return true;
        }
        if(handle){
            int row=LayerRowAt(gestureCurrent);
            if(row>=0){
                int target=layers.Count-1-row;
                SelectLayerItem(item);
                if(target!=selected)DropLayer(item,target);
            }
            return true;
        }
        if(Math.Abs(delta.X)>32 && Math.Abs(delta.X)>Math.Abs(delta.Y)){
            if(delta.X<0){actionLayer=item;PositionLayerActions();}else CloseLayerActions();
            diagnostics?.Write("layer_swipe",0,$"id={item.GroupId:N} open={delta.X<0}");
            return true;
        }
        return false;
    }
    private void SelectLayerItem(Paper item)
    {
        int index=layers.IndexOf(item);
        if(index>=0 && index!=selected)selector.EmitSignal(OptionButton.SignalName.ItemSelected,index);
    }
    private void MoveLayerTo(int target,Paper item)=>LayerSetting("layer_drag",()=>Structure("move",target,item.GroupId));
    private void CloseLayerActions()
    {
        actionLayer=null;
        if(layerActions!=null)layerActions.Visible=false;
    }
    private void PositionLayerActions()
    {
        if(layerActions==null || actionLayer==null)return;
        int index=layers.IndexOf(actionLayer);
        if(index<0 || layerRows.ItemCount!=layers.Count){CloseLayerActions();return;}
        var rect=layerRows.GetItemRect(layers.Count-1-index);
        layerActions.Position=new(Math.Max(24,layerRows.Size.X-layerActions.GetCombinedMinimumSize().X-5),rect.Position.Y);
        layerActions.Size=new(layerActions.GetCombinedMinimumSize().X,rect.Size.Y);
        layerActions.Visible=rect.End.Y>0 && rect.Position.Y<layerRows.Size.Y;
    }
    private void LayerRowAction(bool delete)
    {
        if(actionLayer is Paper item)SelectLayerItem(item);
        CloseLayerActions();
        if(!delete){Structure("copy",selected+1,Guid.NewGuid());return;}
        if(layers.Count==1){Result("rejected","last_layer");return;}
        removedIndex=selected;Structure("delete",selected,paper.GroupId);
    }
    private void PollLayerLongPress()
    {
        if(gestureFinger==-2 || handleDrag || longPressed || gestureLayer==null ||
            gestureCurrent.DistanceTo(gestureStart)>12 || Time.GetTicksMsec()-gestureDown<550)return;
        longPressed=true;
        SelectLayerItem(gestureLayer);
        selectingLayers=true;folderSelection.Add(gestureLayer);
        diagnostics?.Write("layer_selection",0,$"start id={gestureLayer.GroupId:N} count={folderSelection.Count}");
        CloseLayerActions();ShowFolderActions();layerRows.QueueRedraw();
    }
    private void ShowFolderActions()
    {
        folderActions.Visible=selectingLayers;
        if(selectingLayers)rs.EnsureControlVisible(folderActions);
    }
    private void ToggleFolderSelection(Paper item)
    {
        if(!folderSelection.Remove(item))folderSelection.Add(item);
        diagnostics?.Write("layer_selection",0,$"toggle id={item.GroupId:N} count={folderSelection.Count}");
        SelectLayerItem(item);layerRows.QueueRedraw();
    }
    private void EndLayerSelection()
    {
        if(selectingLayers)diagnostics?.Write("layer_selection",0,$"end count={folderSelection.Count}");
        selectingLayers=false;folderSelection.Clear();if(folderActions!=null)folderActions.Visible=false;layerRows.QueueRedraw();
    }
    private void ShowFolderChoices()
    {
        folderMenu.Clear();
        for(int i=layers.Count-1;i>=0;i--)if(layers[i].IsFolder)folderMenu.AddItem(layers[i].Name,i);
        if(folderMenu.ItemCount==0){status.Text="先にフォルダーを追加してください";return;}
        folderMenu.Position=(Vector2I)folderActions.GetGlobalRect().End;folderMenu.Popup();
    }
    private void StoreSelectedInFolder(Paper folder)
    {
        foreach(var item in layers.FindAll(folderSelection.Contains))
            if(!item.IsFolder && item!=folder)PlaceInFolder(item,folder);
        EndLayerSelection();
    }
    private void PlaceInFolder(Paper item,Paper folder)
    {
        if(item.FolderId==folder.GroupId)return;
        SelectLayerItem(item);
        if(item.FolderId is Guid old)LayerSetting("layer_detach",()=>Structure("detach",selected,old));
        int fi=layers.IndexOf(folder),from=layers.IndexOf(item);
        int dest=from<fi?fi-1:fi;
        if(dest!=from)MoveLayerTo(dest,item);
        fi=layers.IndexOf(folder);
        LayerSetting("layer_attach",()=>Structure("attach",fi,folder.GroupId));
    }
    private void DropLayer(Paper item,int target)
    {
        var destination=layers[target];
        if(!item.IsFolder && destination.IsFolder){PlaceInFolder(item,destination);return;}
        if(!item.IsFolder && destination.FolderId is Guid destinationParent && item.FolderId!=destinationParent){
            var folder=layers.Find(p=>p.IsFolder && p.GroupId==destinationParent);
            if(folder!=null){PlaceInFolder(item,folder);return;}
        }
        if(item.FolderId is Guid parent && destination.FolderId!=parent && destination.GroupId!=parent){
            LayerSetting("layer_detach",()=>Structure("detach",selected,parent));
        }
        MoveLayerTo(target,item);
    }
    private void DrawLayerHandles()
    {
        for(int row=0;row<layerRows.ItemCount;row++){
            var rect=layerRows.GetItemRect(row);
            if(rect.End.Y<0 || rect.Position.Y>layerRows.Size.Y)continue;
            float y=rect.GetCenter().Y;
            for(int col=0;col<2;col++)for(int dot=0;dot<3;dot++)
                layerRows.DrawCircle(new Vector2(8+col*5,y+(dot-1)*5),1.6f,new Color("71809a"));
            int index=layers.Count-1-row;
            if(index<0 || index>=layers.Count)continue;
            var item=layers[index];
            if(selectingLayers && folderSelection.Contains(item))layerRows.DrawRect(rect,new Color("87a8ff55"),true);
            var inkColor=new Color("526682");var muted=new Color("a0aaba");
            float x=35;
            var eye=new Vector2[]{new(x-8,y),new(x-4,y-4),new(x,y-5),new(x+4,y-4),new(x+8,y),new(x+4,y+4),new(x,y+5),new(x-4,y+4),new(x-8,y)};
            layerRows.DrawPolyline(eye,item.Visible?inkColor:muted,1.5f,true);
            if(item.Visible)layerRows.DrawCircle(new Vector2(x,y),2.4f,inkColor);
            else layerRows.DrawLine(new(x-7,y+7),new(x+7,y-7),muted,1.5f,true);
            float lockX=layerRows.Size.X-13;
            if(item.Locked){
                layerRows.DrawRect(new Rect2(lockX-5,y,10,8),inkColor,true);
                var shackle=new Vector2[]{new(lockX-3,y),new(lockX-3,y-5),new(lockX,y-7),new(lockX+3,y-5),new(lockX+3,y)};
                layerRows.DrawPolyline(shackle,inkColor,1.6f,true);
            }else{
                var diamond=new Vector2[]{new(lockX,y-5),new(lockX+5,y),new(lockX,y+5),new(lockX-5,y),new(lockX,y-5)};
                layerRows.DrawPolyline(diamond,muted,1.5f,true);
            }
        }
        if(handleDrag && gestureFinger!=-2){
            int row=LayerRowAt(gestureCurrent);
            if(row>=0){var rect=layerRows.GetItemRect(row);layerRows.DrawLine(new Vector2(24,rect.Position.Y),new Vector2(layerRows.Size.X,rect.Position.Y),new Color("5279d6"),2);}
        }
    }
}
