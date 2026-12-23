using System;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private readonly TextEdit captionInput=new(){CustomMinimumSize=new(0,100),WrapMode=TextEdit.LineWrappingMode.Boundary};
    private readonly CheckBox verticalType=new(){Text="縦書き"},heavyType=new(){Text="太字"},slantType=new(){Text="斜体"},
        underType=new(){Text="下線"},strikeType=new(){Text="取り消し線"};
    private readonly SpinBox typeSize=new(){MinValue=1,MaxValue=1000,Value=120},leading=new(){MinValue=50,MaxValue=400,Value=130},
        letterGap=new(){MinValue=-900,MaxValue=3000},typeOutline=new(){MaxValue=100};
    private readonly OptionButton typeAlign=new();
    private readonly ColorPickerButton typeEdge=new(){Color=Colors.White,EditAlpha=false,CustomMinimumSize=new(0,32)};
    private Vector2I textAnchor;
    private Paper? editingText;
    private ConfirmationDialog captionDialog=null!;
    private Button deleteCaption=null!;
    private Paper? pressedCaption;
    private Vector2 captionDown;
    private Vector2I captionDownWorld;
    private bool captionMoving;
    private bool CaptionMode=>lassoPaint&&regionTool=="テキスト";
    private Paper? textPreview;
    private readonly Timer captionDelay=new(){OneShot=true,WaitTime=.22};
    private void DropCaptionPreview(){
        if(captionDelay.IsInsideTree())captionDelay.Stop();
        if(textPreview==null)return;
        cache.Remove(textPreview);textPreview=null;compositeView=null;QueueRedraw();
    }
    private void ScheduleCaption(){
        if(!CaptionMode)return;
        if(string.IsNullOrWhiteSpace(captionInput.Text)){DropCaptionPreview();return;}
        captionDelay.Start();
    }
    private System.Collections.Generic.List<Paper> DisplayLayers(){
        if(filterImage!=null&&filterTarget==paper&&filterRevision==journal.Revision){
            var stack=new System.Collections.Generic.List<Paper>(layers);
            if(stackEditing){var preview=paper.Duplicate();preview.StackFilter=RasterFilter.Decode(filterCode.Split(' '));stack[selected]=preview;}
            else stack[selected]=filterImage;
            return Paper.RenderStack(stack);
        }
        if(!CaptionMode||textPreview==null)return Paper.RenderStack(layers);
        var output=new System.Collections.Generic.List<Paper>(layers);
        if(editingText==paper)output[selected]=textPreview;
        else output.Insert(selected+1,textPreview);
        return Paper.RenderStack(output);
    }
    private void CaptionControls(Node panel){
        AddChild(captionDelay);
        captionDelay.Timeout+=()=>{if(CaptionMode)PaintCaption(true);};
        captionInput.TextChanged+=ScheduleCaption;
        foreach(var field in new[]{typeSize,leading,letterGap,typeOutline})field.ValueChanged+=_=>ScheduleCaption();
        foreach(var box in new[]{verticalType,heavyType,slantType,underType,strikeType})box.Toggled+=_=>ScheduleCaption();
        typeAlign.ItemSelected+=_=>ScheduleCaption();typeEdge.ColorChanged+=_=>ScheduleCaption();ink.ColorChanged+=_=>ScheduleCaption();
        Put(panel,new Label{Text="キャンバスを押して文字を入力・編集",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        captionDialog=new ConfirmationDialog{Title="文字を入力",OkButtonText="決定",CancelButtonText="キャンセル",DialogHideOnOk=false};
        AddChild(captionDialog);
        var body=DialogBody(captionDialog);
        Put(body,captionInput);
        deleteCaption=Btn(body,"削除",DeleteCaption);
        captionDialog.Confirmed+=()=>{
            CommitCaption();
            if(paper.Caption?.Content==captionInput.Text){
                captionDialog.Hide();DropCaptionPreview();
            }
        };
        captionDialog.Canceled+=()=>{DropCaptionPreview();editingText=null;diagnostics?.Write("text_dialog_cancel",0);};
        void Field(string label,Control control){
            Put(panel,new Label{Text=label});
            if(control is SpinBox number)NumericStepper(panel,number,label);
            else Put(panel,control);
        }
        Field("文字サイズ（px）",typeSize);
        Put(panel,verticalType);
        foreach(string item in new[]{"左・上揃え","中央揃え","右・下揃え"})typeAlign.AddItem(item);
        Put(panel,typeAlign);Put(panel,heavyType);Put(panel,slantType);Put(panel,underType);Put(panel,strikeType);
        Field("行間（%）",leading);Field("字間（px）",letterGap);Field("フチ幅（px）",typeOutline);Field("フチ色",typeEdge);
    }
    private static Color FromInk(uint c)=>new((c&255)/255f,((c>>8)&255)/255f,((c>>16)&255)/255f);
    private void BeginCaption(bool fresh){
        StartRegion("テキスト");editingText=null;
        textAnchor=new(paper.Width/8,paper.Height/8);
        if(!fresh&&paper.Caption is {} t){
            editingText=paper;textAnchor=new(t.X,t.Y);captionInput.Text=t.Content;
            typeSize.Value=t.Size;leading.Value=t.Leading;letterGap.Value=t.Spacing;typeOutline.Value=t.Outline;
            verticalType.ButtonPressed=t.Vertical;heavyType.ButtonPressed=t.Bold;slantType.ButtonPressed=t.Italic;
            underType.ButtonPressed=t.Underline;strikeType.ButtonPressed=t.Strike;typeAlign.Selected=t.Align;
            ink.Color=FromInk(t.Color);typeEdge.Color=FromInk(t.Edge);refreshWheel?.Invoke();
        }else captionInput.Text="";
        status.Text="文字を入力し、配置位置を指定してください";
        diagnostics?.Write("text_begin",0,$"edit={editingText!=null} layer={selected}");QueueRedraw();
    }
    private void ArmCaption(){
        StartRegion("テキスト");editingText=null;
        status.Text="キャンバスを押して文字を入力・編集";
    }
    private static bool CaptionHit(Paper layer,Vector2I point){
        const int padding=10;
        return layer.ContentBounds() is {} b&&new Rect2I(b.x-padding,b.y-padding,b.width+padding*2,b.height+padding*2).HasPoint(point);
    }
    private void OpenCaptionAt(Vector2I point){
        Paper? hit=null;
        for(int i=layers.Count-1;i>=0;i--){
            var layer=layers[i];
            if(layer.Caption==null||!layer.Visible||layer.Locked||
                layers.Exists(f=>f.IsFolder&&f.GroupId==layer.FolderId&&(!f.Visible||f.Locked)))continue;
            if(CaptionHit(layer,point)){hit=layer;break;}
        }
        if(hit!=null){
            int from=selected;selected=layers.IndexOf(hit);
            if(from!=selected){TraceReplayLayer("select",from);RefreshLayers();}
        }
        BeginCaption(hit==null);
        deleteCaption.Visible=hit!=null;
        if(hit==null)textAnchor=point;
        diagnostics?.Write("text_dialog_open",0,$"edit={hit!=null} x={point.X} y={point.Y}");
        PopupSizedDialog(captionDialog,420,260);
        // Reserve space below the editor for the software keyboard on iPad.
        var position=captionDialog.Position;
        position.Y=Math.Max(8,position.Y-(int)(GetViewport().GetVisibleRect().Size.Y*.22f));
        captionDialog.Position=position;
        captionInput.GrabFocus();
    }
    private bool CaptionPointer(InputEvent e){
        if(!CaptionMode)return false;
        if(e is InputEventMouseMotion motion&&pressedCaption!=null){
            if(captionDown.DistanceTo(motion.Position)>=6)captionMoving=true;
            return true;
        }
        if(e is not InputEventMouseButton {ButtonIndex:MouseButton.Left} b)return false;
        if(b.Pressed&&View.HasPoint(b.Position)){
            captionDown=b.Position;captionDownWorld=(Vector2I)((b.Position-Origin)/CanvasScale);
            pressedCaption=null;captionMoving=false;
            for(int i=layers.Count-1;i>=0;i--){
                var l=layers[i];
                if(l.Caption==null||!l.Visible||l.Locked||layers.Exists(f=>f.IsFolder&&f.GroupId==l.FolderId&&(!f.Visible||f.Locked)))continue;
                if(CaptionHit(l,captionDownWorld)){pressedCaption=l;break;}
            }
            if(pressedCaption==null)OpenCaptionAt(captionDownWorld);
        }else if(!b.Pressed&&pressedCaption is {} target){
            pressedCaption=null;
            if(captionMoving||captionDown.DistanceTo(b.Position)>=6){
                var delta=(Vector2I)((b.Position-captionDown)/CanvasScale);
                int index=layers.IndexOf(target);
                if(index>=0&&target.Caption is {} spec&&delta!=Vector2I.Zero){
                    Paper moved;
                    try{moved=RenderCaption(spec with{X=spec.X+delta.X,Y=spec.Y+delta.Y},target.Width,target.Height);}
                    catch(Exception ex){diagnostics?.Write("text_error",0,ex.GetType().Name);Result("failed","text_move_render");return true;}
                    if(moved.Pixels.Count==0){Result("rejected","text_move_outside");return true;}
                    moved.GroupId=target.GroupId;moved.FolderId=target.FolderId;moved.Name=target.Name;
                    moved.LayerOpacity=target.LayerOpacity;moved.BlendMode=target.BlendMode;moved.Clipping=target.Clipping;
                    diagnostics?.Write("text_move",0,$"layer={index} dx={delta.X} dy={delta.Y}");
                    LayerChange(()=>{layers[index]=moved;});Result("changed","text_move");QueueRedraw();
                }
            }else OpenCaptionAt(captionDownWorld);
            captionMoving=false;
        }
        return true;
    }
    private void DeleteCaption(){
        if(editingText==null||editingText!=paper||paper.Locked||layers.Count<=1){
            Result("rejected","text_delete_target");return;
        }
        int index=selected;var id=paper.GroupId;
        LayerChange(()=>{
            diagnostics?.Write("structure_v1",0,$"delete {index} {id:N} {index} {id:N}");
            selected=LayerConversion.Structure(layers,selected,"delete",index,id,ref removed);
        });
        captionDialog.Hide();editingText=null;DropCaptionPreview();
        Result("changed","text_delete");QueueRedraw();
    }
    private void CommitCaption()=>PaintCaption(false);
    private void PaintCaption(bool preview){
        var previous=textPreview;DropCaptionPreview();
        void Reject(string why,string message){status.Text=message;Result("rejected",why);}
        var started=Time.GetTicksUsec();
        string content=captionInput.Text;
        diagnostics?.Write(preview?"text_preview_start":"text_start",0,$"length={content.Length} size={(int)typeSize.Value} vertical={verticalType.ButtonPressed} edit={editingText!=null}");
        if(!CaptionMode||editingText!=null&&editingText!=paper){Reject("text_target","テキストツールで対象を選び直してください");return;}
        if(string.IsNullOrWhiteSpace(content)||content.Length>10000){Reject("text_length","文字を1〜10000文字で入力してください");return;}
        if(editingText==null&&layers.Count>=100){Reject("layer_limit","レイヤーは100枚までです");return;}
        if(paper.IsFolder||!paper.Visible||editingText!=null&&paper.Locked||layers.Exists(l=>l.IsFolder&&l.GroupId==paper.FolderId&&(l.Locked||!l.Visible))){
            Reject("text_locked","表示中の編集できるレイヤーを選んでください");return;
        }
        var t=new TextSpec(content,textAnchor.X,textAnchor.Y,(int)typeSize.Value,verticalType.ButtonPressed,
            (int)leading.Value,(int)letterGap.Value,typeAlign.Selected,heavyType.ButtonPressed,slantType.ButtonPressed,
            underType.ButtonPressed,strikeType.ButtonPressed,(int)typeOutline.Value,ink.Color.ToAbgr32(),typeEdge.Color.ToAbgr32(),
            editingText?.Caption?.Angle??0,editingText?.Caption?.Mirror??false);
        if(editingText?.Caption==t){Result("unchanged","text_same");return;}
        if((long)content.Length*(t.Size+2*t.Outline)*(t.Size+2*t.Outline)>32000000){
            Reject("text_budget","文字サイズを下げるか複数のレイヤーに分けてください");return;
        }
        Paper output;
        if(t.Vertical)diagnostics?.Write("text_layout",0,"vertical_opentype_v1");
        try{output=previous?.Caption==t?previous:RenderCaption(t,paper.Width,paper.Height);}
        catch(Exception ex){
            diagnostics?.Write("text_error",0,ex.GetType().Name);Result("failed","text_render");
            status.Text="表示できない文字が含まれるか、フォントを読み込めません";return;
        }
        if(output.Pixels.Count==0){Reject("text_outside","キャンバス内に文字を配置してください");return;}
        output.FolderId=paper.FolderId;
        bool edit=editingText!=null;
        if(edit){
            output.GroupId=paper.GroupId;output.Name=paper.Name;output.LayerOpacity=paper.LayerOpacity;
            output.BlendMode=paper.BlendMode;output.Clipping=paper.Clipping;
        }
        if(preview){
            textPreview=output;compositeView=null;QueueRedraw();
            diagnostics?.Write("text_preview",(Time.GetTicksUsec()-started)/1000d,$"tiles={output.Pixels.Count}");
            status.Text="プレビュー中　「文字を確定」で反映";return;
        }
        diagnostics?.Write("text_commit",0,$"edit={edit}");
        LayerChange(()=>{if(edit)layers[selected]=output;else layers.Insert(++selected,output);});
        StartRegion("テキスト");editingText=output;captionDelay.Stop();
        diagnostics?.Write("text_done",(Time.GetTicksUsec()-started)/1000d,$"layer={selected} tiles={output.Pixels.Count} edit={edit}");
        Result("changed","text");status.Text="文字を確定しました";QueueRedraw();
    }
}
