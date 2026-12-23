using Godot;
using System;
using System.IO;
namespace MasiMasiPainter.App;
public partial class Main
{
    private VBoxContainer? referencePanel;
    private Control referenceStage=null!;
    private TextureRect referenceImage=null!;
    private Label referenceHint=null!,referencePercent=null!;
    private FileDialog referencePicker=null!;
    private float referenceZoom=1;
    private Vector2 referenceOffset;
    private bool referenceDrag;
    private void BuildReference(){
        referencePanel=Put(right,new VBoxContainer());
        var tools=Put(referencePanel,new HBoxContainer());
        Btn(tools,"画像を選ぶ",()=>{referencePicker.PopupCenteredRatio(.8f);},36).SizeFlagsHorizontal=SizeFlags.ExpandFill;
        Btn(tools,"−",()=>ReferenceScale(referenceZoom/1.25f),36);
        Btn(tools,"全体",()=>{referenceOffset=Vector2.Zero;ReferenceScale(1);},36);
        Btn(tools,"＋",()=>ReferenceScale(referenceZoom*1.25f),36);
        referenceStage=Put(referencePanel,new Control{ClipContents=true,SizeFlagsVertical=SizeFlags.ExpandFill,MouseFilter=MouseFilterEnum.Stop});
        Put(referenceStage,new ColorRect{Color=new Color("e1e5eb"),MouseFilter=MouseFilterEnum.Ignore}).SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        referenceImage=Put(referenceStage,new TextureRect{ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode=TextureRect.StretchModeEnum.Scale,MouseFilter=MouseFilterEnum.Ignore});
        referenceHint=Put(referenceStage,new Label{Text="端末の画像を選んでください",HorizontalAlignment=HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center,MouseFilter=MouseFilterEnum.Ignore});
        referenceHint.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        referencePercent=Put(referenceStage,new Label{MouseFilter=MouseFilterEnum.Ignore});
        referencePercent.AnchorRight=1;referencePercent.AnchorBottom=1;
        referencePercent.HorizontalAlignment=HorizontalAlignment.Right;referencePercent.VerticalAlignment=VerticalAlignment.Bottom;
        referenceStage.Resized+=UpdateReference;
        referenceStage.GuiInput+=e=>{
            if(e is InputEventMouseButton b){
                if(b.ButtonIndex==MouseButton.Left)referenceDrag=b.Pressed;
                if(b.Pressed&&b.ButtonIndex==MouseButton.WheelUp)ReferenceScale(referenceZoom*1.25f);
                if(b.Pressed&&b.ButtonIndex==MouseButton.WheelDown)ReferenceScale(referenceZoom/1.25f);
            }
            if(e is InputEventMouseMotion m&&referenceDrag){referenceOffset+=m.Relative;UpdateReference();}
            if(e is InputEventScreenDrag t){referenceOffset+=t.Relative;UpdateReference();}
        };
        referencePicker=new FileDialog{Access=FileDialog.AccessEnum.Filesystem,FileMode=FileDialog.FileModeEnum.OpenFile,
            UseNativeDialog=OS.GetName()=="iOS",Filters=new[]{"*.png,*.jpg,*.jpeg,*.webp,*.bmp ; 画像"}};
        AddChild(referencePicker);
        referencePicker.FileSelected+=path=>{
            try{
                if(new FileInfo(path).Length>64*1024*1024)throw new InvalidDataException();
                using var image=new Image();
                if(image.Load(path)!=Error.Ok||image.GetWidth()<1||image.GetHeight()<1||
                   (long)image.GetWidth()*image.GetHeight()>50000000)throw new InvalidDataException();
                referenceImage.Texture=ImageTexture.CreateFromImage(image);
                referenceOffset=Vector2.Zero;ReferenceScale(1);
                diagnostics?.Write("reference_load",0,$"width={image.GetWidth()} height={image.GetHeight()}");
            }catch(Exception){referenceHint.Text="画像を読み込めません";referenceHint.Visible=referenceImage.Texture==null;
                diagnostics?.Write("reference_failed");}
        };
        UpdateReference();
    }
    private void ReferenceScale(float scale){referenceZoom=Math.Clamp(scale,.1f,8);UpdateReference();}
    private void UpdateReference(){
        if(referenceImage==null)return;
        var tex=referenceImage.Texture;
        referenceHint.Visible=tex==null;referencePercent.Visible=tex!=null;
        if(tex==null)return;
        var dimensions=tex.GetSize();
        float fit=Math.Min(referenceStage.Size.X/dimensions.X,referenceStage.Size.Y/dimensions.Y);
        referenceImage.Size=dimensions*fit*referenceZoom;
        referenceImage.Position=(referenceStage.Size-referenceImage.Size)*.5f+referenceOffset;
        referencePercent.Text=$"{referenceZoom*100:0}%";
    }
}
