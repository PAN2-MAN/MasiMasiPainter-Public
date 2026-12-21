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
        Put(panel,new Label{Text="キャンバスを押して位置を指定",AutowrapMode=TextServer.AutowrapMode.Arbitrary});
        Put(panel,captionInput);
        Btn(panel,"文字を確定",CommitCaption);
        Btn(panel,"新しい文字",()=>BeginCaption(true));
        Btn(panel,"取消",()=>{ClearLasso();ShowOptions("ブラシ");brushTool.ButtonPressed=true;Result("cancelled","text");});
        void Field(string label,Control control){Put(panel,new Label{Text=label});Put(panel,control);}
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
    private bool CaptionPointer(InputEvent e){
        if(!CaptionMode||e is not InputEventMouseButton {ButtonIndex:MouseButton.Left} b)return false;
        if(b.Pressed&&View.HasPoint(b.Position)){
            textAnchor=(Vector2I)((b.Position-Origin)/CanvasScale);
            ScheduleCaption();diagnostics?.Write("text_position",0,$"{textAnchor.X} {textAnchor.Y}");QueueRedraw();
        }
        return true;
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
        editingText=output;BeginCaption(false);captionDelay.Stop();
        diagnostics?.Write("text_done",(Time.GetTicksUsec()-started)/1000d,$"layer={selected} tiles={output.Pixels.Count} edit={edit}");
        Result("changed","text");status.Text="文字を確定しました";QueueRedraw();
    }
}
