using System;
using System.Threading.Tasks;
using Godot;

namespace MasiMasiPainter.App;

public partial class Main
{
    // Scroll content independently of the confirmation buttons. Wrapped labels must
    // never determine the window height before the window has a usable width.
    private VBoxContainer DialogBody(ConfirmationDialog dialog)
    {
        var dialogTheme=(Theme)Theme.Duplicate();
        var background=new StyleBoxFlat{BgColor=new Color("f6f8fd")};
        background.SetContentMarginAll(8);
        dialogTheme.SetStylebox("panel","AcceptDialog",background);
        dialog.Theme=dialogTheme;
        dialog.WrapControls=false;
        var scroll=new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        dialog.AddChild(scroll);
        scroll.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        scroll.OffsetLeft=12;scroll.OffsetTop=12;scroll.OffsetRight=-12;scroll.OffsetBottom=-58;
        var body=new VBoxContainer{SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};
        scroll.AddChild(body);
        return body;
    }

    private void PopupSizedDialog(ConfirmationDialog dialog,int preferredWidth,int preferredHeight)
    {
        var available=GetViewport().GetVisibleRect().Size;
        int width=Math.Max(1,Math.Min(preferredWidth,(int)(available.X*.92f)));
        int height=Math.Max(1,Math.Min(preferredHeight,(int)(available.Y*.88f)));
        dialog.PopupCentered(new Vector2I(width,height));
        dialog.Size=new Vector2I(width,height);
    }

    private async Task CheckDialogBounds(ConfirmationDialog dialog)
    {
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        var button=dialog.GetOkButton();
        var rect=button.GetGlobalRect();
        if(!dialog.Visible||dialog.Size.Y>GetViewport().GetVisibleRect().Size.Y||
            rect.Position.Y<0||rect.End.Y>dialog.Size.Y+1)
            throw new Exception($"dialog_bounds {dialog.Title} size={dialog.Size} button={rect}");
    }

    private async void TestDialogBounds()
    {
        try{
            GetWindow().Size=new(1152,648);Size=new(1152,648);LayoutStudio();
            OpenComicDialog();
            await CheckDialogBounds(comicDialog);
            var stepper=createX.GetParent();
            var arrows=stepper.GetChild<VBoxContainer>(2);
            arrows.GetChild<Button>(0).EmitSignal(Button.SignalName.Pressed);
            if(createX.Value!=2)throw new Exception("numeric increment");
            arrows.GetChild<Button>(1).EmitSignal(Button.SignalName.Pressed);
            if(createX.Value!=1)throw new Exception("numeric decrement");
            arrows.GetChild<Button>(1).EmitSignal(Button.SignalName.Pressed);
            if(createX.Value!=1)throw new Exception("numeric minimum");
            SetComicCreateMode(true);
            await CheckDialogBounds(comicDialog);
            comicDialog.Hide();ClearLasso();
            GD.Print("dialog bounds PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
