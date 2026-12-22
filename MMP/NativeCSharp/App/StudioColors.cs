using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private bool subColorActive;
    private int pickerMode;
    private Color WheelColor=>subColorActive?secondary.Color:ink.Color;
    private void SetWheelColor(Color c){
        if(subColorActive)secondary.Color=c;else ink.Color=c;
        RefreshColorSlots();
    }
    private Button mainSlot=null!,subSlot=null!,transparentSlot=null!;
    private ColorRect mainChip=null!,subChip=null!;
    private Color lastMain=Colors.Transparent,lastSub=Colors.Transparent;
    private bool lastRole,lastErase;
    private void RefreshColorSlots(){
        if(mainSlot==null)return;
        var a=ink.Color;var b=secondary.Color;bool erase=tip==Tip.Eraser;
        if(a==lastMain&&b==lastSub&&lastRole==subColorActive&&lastErase==erase)return;
        lastMain=a;lastSub=b;lastRole=subColorActive;lastErase=erase;
        mainChip.Color=a;subChip.Color=b;
        mainSlot.SetPressedNoSignal(!subColorActive&&!erase);subSlot.SetPressedNoSignal(subColorActive&&!erase);
        transparentSlot.SetPressedNoSignal(erase);
        mainSlot.ZIndex=subColorActive?0:1;subSlot.ZIndex=subColorActive?1:0;
        refreshWheel?.Invoke();
    }
    private void AddColorSlots(Node parent){
        var row=Put(parent,new HBoxContainer{CustomMinimumSize=new(0,44)});
        row.AddThemeConstantOverride("separation",2);
        var mode=Put(row,new OptionButton{SizeFlagsHorizontal=SizeFlags.ExpandFill,TooltipText="カラーピッカーの方式"});
        mode.ClipText=true;mode.CustomMinimumSize=new(50,30);mode.AddThemeFontSizeOverride("font_size",11);
        foreach(string name in new[]{"連続式","段階式","ハニー"})mode.AddItem(name);
        mode.ItemSelected+=i=>{pickerMode=(int)i;refreshWheel?.Invoke();diagnostics?.Write("setting",0,"picker_mode="+i);};
        var slots=Put(row,new Control{CustomMinimumSize=new(52,42)});
        subSlot=Btn(slots,"",()=>{subColorActive=true;RefreshColorSlots();refreshWheel?.Invoke();},26);
        subSlot.Position=new(21,14);subSlot.Size=new(27,27);subSlot.ToggleMode=true;subSlot.TooltipText="サブカラー";
        subChip=Put(subSlot,new ColorRect{MouseFilter=MouseFilterEnum.Ignore});subChip.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect,margin:3);
        mainSlot=Btn(slots,"",()=>{subColorActive=false;RefreshColorSlots();refreshWheel?.Invoke();},26);
        mainSlot.Position=new(1,1);mainSlot.Size=new(28,28);mainSlot.ToggleMode=true;mainSlot.TooltipText="メインカラー";
        mainChip=Put(mainSlot,new ColorRect{MouseFilter=MouseFilterEnum.Ignore});mainChip.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect,margin:3);
        var swap=Btn(row,"⇄",()=>{var c=ink.Color;ink.Color=secondary.Color;secondary.Color=c;RefreshColorSlots();refreshWheel?.Invoke();},30);
        swap.CustomMinimumSize=new(26,30);swap.TooltipText="メインとサブを入れ替え";
        transparentSlot=Btn(row,"▧",()=>{Finish();tip=Tip.Eraser;rubberTool.ButtonPressed=true;bucket=false;pickingColor=false;RefreshColorSlots();},30);
        transparentSlot.ToggleMode=true;transparentSlot.CustomMinimumSize=new(26,30);transparentSlot.TooltipText="透明色（消しゴム）";
        RefreshColorSlots();
    }

    private readonly CheckBox quickAlphaPressure=new(){TooltipText="筆圧で不透明度を変える"};
    private bool syncingAlpha;
    private void SyncColorAndQuickControls(){
        RefreshColorSlots();
        bool enabled=Response.AlphaPressure.Enabled;
        if(quickAlphaPressure.ButtonPressed!=enabled){syncingAlpha=true;quickAlphaPressure.SetPressedNoSignal(enabled);syncingAlpha=false;}
    }
    private void AddRoundValue(Node parent,SpinBox value,string title,bool percent){
        var b=Btn(parent,"",()=>{
            var dialog=new AcceptDialog{Title=title,Exclusive=true};AddChild(dialog);
            var edit=Put(dialog,new SpinBox{MinValue=value.MinValue,MaxValue=value.MaxValue,Step=value.Step,Value=value.Value,CustomMinimumSize=new(140,36)});
            dialog.Confirmed+=()=>value.Value=edit.Value;
            dialog.VisibilityChanged+=()=>{if(!dialog.Visible&&GodotObject.IsInstanceValid(dialog))dialog.QueueFree();};
            dialog.PopupCentered();
        },36);
        b.CustomMinimumSize=new(36,36);b.TooltipText=title;
        var style=new StyleBoxFlat{BgColor=new Color(percent?"ffffff":"182034"),BorderColor=new Color("aab4c5")};
        style.SetCornerRadiusAll(18);style.SetBorderWidthAll(1);b.AddThemeStyleboxOverride("normal",style);
        b.AddThemeColorOverride("font_color",percent?TextColor:Colors.White);
        void Update(double v){b.Text=((int)v).ToString();b.AddThemeFontSizeOverride("font_size",v>=1000?10:14);}
        value.ValueChanged+=Update;Update(value.Value);
        b.GuiInput+=e=>{if(e is InputEventMouseMotion m && (m.ButtonMask&MouseButtonMask.Left)!=0)
            value.Value=Math.Clamp(value.Value+m.Relative.X*(percent?.5:5),value.MinValue,value.MaxValue);};
        if(percent)quickAlphaPressure.Toggled+=v=>{if(syncingAlpha)return;Response.AlphaPressure.Enabled=v;SaveResponses();diagnostics?.Write("response_settings",0,"quick_alpha="+v);};
    }

    private readonly List<Color?> paletteColors=new();
    private readonly List<Button> paletteButtons=new();
    private GridContainer paletteGrid=null!;
    private Button paletteAdd=null!,paletteRemove=null!;
    private int paletteSelected=-1;
    private string PaletteFile=>Path.Combine(DataPath("設定"),"palette-ui.json");
    private void AddColorPalette(Node parent){
        paletteColors.Clear();
        foreach(string hex in "000000 ffffff 28334a 808080 ff0000 ff8000 ffff00 00aa44 00ffff 0066ff 8000ff ff66aa".Split(' '))paletteColors.Add(new Color(hex));
        while(paletteColors.Count<50)paletteColors.Add(null);
        try{
            if(File.Exists(PaletteFile)){
                var saved=JsonSerializer.Deserialize<string?[]>(File.ReadAllText(PaletteFile));
                if(saved!=null&&saved.Length>=10&&saved.Length<=2000&&saved.Length%10==0){
                    var parsed=new List<Color?>();foreach(var s in saved){if(s!=null&&!Color.HtmlIsValid(s))throw new InvalidDataException();parsed.Add(s==null?null:Color.FromHtml(s));}
                    paletteColors.Clear();paletteColors.AddRange(parsed);
                }
            }
        }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){diagnostics?.Write("palette_load",0,"failed");}
        var scroll=Put(parent,new ScrollContainer{CustomMinimumSize=new(0,126),HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled});
        paletteGrid=Put(scroll,new GridContainer{Columns=10,SizeFlagsHorizontal=SizeFlags.ExpandFill});
        paletteGrid.AddThemeConstantOverride("h_separation",3);paletteGrid.AddThemeConstantOverride("v_separation",3);
        var actions=Put(parent,new HBoxContainer());actions.AddThemeConstantOverride("separation",3);
        paletteAdd=Btn(actions,"＋色を登録",()=>{int i=paletteSelected>=0?paletteSelected:paletteColors.FindIndex(c=>c==null);if(i<0)return;paletteColors[i]=WheelColor;paletteSelected=i;SavePalette();RenderPalette();},30);
        paletteRemove=Btn(actions,"色を削除",()=>{if(paletteSelected<0)return;paletteColors[paletteSelected]=null;SavePalette();RenderPalette();},30);
        var addRow=Btn(actions,"＋1行",()=>{if(paletteColors.Count>=2000)return;for(int i=0;i<10;i++)paletteColors.Add(null);SavePalette();RenderPalette();},30);
        var removeRow=Btn(actions,"−1行",()=>{
            if(paletteColors.Count<=10)return;
            if(paletteColors.GetRange(paletteColors.Count-10,10).Exists(c=>c!=null)){status.Text="色がある行は先に色を削除してください";return;}
            paletteColors.RemoveRange(paletteColors.Count-10,10);if(paletteSelected>=paletteColors.Count)paletteSelected=-1;SavePalette();RenderPalette();
        },30);
        foreach(var button in new[]{paletteAdd,paletteRemove,addRow,removeRow})button.AddThemeFontSizeOverride("font_size",10);
        RenderPalette();
    }
    private void SavePalette(){
        try{Directory.CreateDirectory(Path.GetDirectoryName(PaletteFile)!);var data=paletteColors.ConvertAll(c=>c?.ToHtml(false)).ToArray();
            File.WriteAllText(PaletteFile+".tmp",JsonSerializer.Serialize(data));File.Move(PaletteFile+".tmp",PaletteFile,true);
            diagnostics?.Write("palette_save",0,"saved");
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){status.Text="パレットを保存できませんでした";diagnostics?.Write("palette_save",0,"failed");}
    }
    private void RenderPalette(){
        foreach(Node n in paletteGrid.GetChildren()){paletteGrid.RemoveChild(n);n.QueueFree();}paletteButtons.Clear();
        for(int i=0;i<paletteColors.Count;i++){
            int index=i;var c=paletteColors[i];
            var b=Btn(paletteGrid,"",()=>{paletteSelected=index;if(paletteColors[index] is Color color){SetWheelColor(color);refreshWheel?.Invoke();}RenderPaletteSelection();},22);
            b.CustomMinimumSize=new(0,22);b.SizeFlagsHorizontal=SizeFlags.ExpandFill;b.ToggleMode=true;b.TooltipText=c?.ToHtml(false)??"空欄";
            foreach(string state in new[]{"normal","hover","pressed","hover_pressed","focus"}){
                var style=new StyleBoxFlat{
                    BgColor=c??new Color("f1f3f8"),
                    BorderColor=new Color(state=="pressed"||state=="focus"?"4168c7":state=="hover"?"8299c8":"ccd5e5"),
                    DrawCenter=state!="focus"
                };
                style.SetCornerRadiusAll(7);
                style.SetBorderWidthAll(state=="pressed"||state=="focus"?2:1);
                b.AddThemeStyleboxOverride(state,style);
            }
            paletteButtons.Add(b);
        }
        RenderPaletteSelection();
    }
    private void RenderPaletteSelection(){
        for(int i=0;i<paletteButtons.Count;i++)paletteButtons[i].SetPressedNoSignal(i==paletteSelected);
        paletteRemove.Disabled=paletteSelected<0||paletteColors[paletteSelected]==null;
        paletteAdd.Disabled=paletteSelected<0&&!paletteColors.Contains(null);
    }
}
