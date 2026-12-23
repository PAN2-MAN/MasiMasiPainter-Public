using System;
using Godot;

namespace MasiMasiPainter.App;

public partial class Main
{
    private void NumericStepper(Node parent,SpinBox value,string label)
    {
        var row=Put(parent,new HBoxContainer());
        row.AddThemeConstantOverride("separation",8);
        row.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
        // Keep the original value object for existing bindings and validation.
        value.Visible=false;row.AddChild(value);
        var readout=Put(row,new Button{
            Text=value.Value.ToString(),Flat=true,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill,
            TooltipText=label+"を直接入力"
        });
        var arrows=Put(row,new VBoxContainer());
        arrows.AddThemeConstantOverride("separation",2);
        void Change(int direction){
            if(!value.Editable)return;
            double previous=value.Value;
            value.Value=Math.Clamp(value.Value+direction*value.Step,value.MinValue,value.MaxValue);
            diagnostics?.Write("numeric_adjust",0,FormattableString.Invariant($"{label} {previous} {value.Value}"));
        }
        var up=Btn(arrows,"▲",()=>Change(1),25);
        var down=Btn(arrows,"▼",()=>Change(-1),25);
        up.CustomMinimumSize=new(38,25);down.CustomMinimumSize=new(38,25);
        up.TooltipText=label+"を増やす";down.TooltipText=label+"を減らす";
        void Refresh(){
            readout.Text=value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            readout.Disabled=!value.Editable;
            up.Disabled=!value.Editable||value.Value>=value.MaxValue;
            down.Disabled=!value.Editable||value.Value<=value.MinValue;
        }
        value.ValueChanged+=_=>Refresh();
        row.VisibilityChanged+=Refresh;
        Refresh();
        readout.Pressed+=()=>{
            var dialog=new ConfirmationDialog{Title=label,OkButtonText="決定",CancelButtonText="キャンセル",DialogHideOnOk=false};
            AddChild(dialog);
            var body=DialogBody(dialog);
            var edit=Put(body,new SpinBox{MinValue=value.MinValue,MaxValue=value.MaxValue,Step=value.Step,Value=value.Value});
            dialog.Confirmed+=()=>{
                edit.Apply();
                double previous=value.Value;
                value.Value=edit.Value;dialog.Hide();dialog.QueueFree();
                diagnostics?.Write("numeric_adjust",0,FormattableString.Invariant($"{label} {previous} {value.Value}"));
            };
            dialog.Canceled+=()=>dialog.QueueFree();
            PopupSizedDialog(dialog,300,150);
            edit.GetLineEdit().GrabFocus();edit.GetLineEdit().SelectAll();
        };
    }
}
