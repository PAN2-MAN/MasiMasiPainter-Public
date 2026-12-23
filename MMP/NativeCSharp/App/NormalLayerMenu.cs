using Godot;
using System;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private PopupMenu normalLayerMenu=null!;
    private void SetupNormalLayerMenu(Button button,Action add)
    {
        MarkLongPressMenu(button);
        normalLayerMenu=new PopupMenu();AddChild(normalLayerMenu);
        string[] items={"画像読み込み","仕上げ","フィルター","レイヤーマスク","3D人形レイヤー"};
        for(int i=0;i<items.Length;i++)normalLayerMenu.AddItem(items[i],i);

        normalLayerMenu.SetItemDisabled(4,true);
        bool held=false;
        ulong generation=0;
        void Open(){
            bool editable=CanFilter()&&filterJob==null;
            normalLayerMenu.SetItemDisabled(1,!editable);
            normalLayerMenu.SetItemDisabled(2,!editable);
            normalLayerMenu.SetItemDisabled(3,!editable||paper.HiddenPixels!=null);
            var p=button.GetScreenPosition();
            normalLayerMenu.Position=new Vector2I((int)p.X,(int)(p.Y+button.Size.Y));
            normalLayerMenu.Popup();
            diagnostics?.Write("normal_layer_menu",0,$"opened editable={editable}");
        }
        button.TooltipText="短く押すと通常レイヤーを追加、長押しで項目を表示";
        button.ButtonDown+=()=>{
            held=false;ulong current=++generation;
            GetTree().CreateTimer(.55).Timeout+=()=>{
                if(current!=generation||!button.IsVisibleInTree())return;
                held=true;Open();
            };
        };
        button.ButtonUp+=()=>generation++;
        button.GuiInput+=e=>{
            if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Right}){
                generation++;held=true;Open();button.AcceptEvent();
            }else if(e is InputEventKey {Pressed:true,Keycode:Key.Down}){
                generation++;held=true;Open();button.AcceptEvent();
            }
        };
        button.Pressed+=()=>{
            if(held){held=false;return;}
            RunCommand(button,"normal_layer_add",add);
        };
        normalLayerMenu.IdPressed+=id=>{
            if(id is 4 || id<0 || id>=items.Length || normalLayerMenu.IsItemDisabled((int)id))return;
            using var trace=diagnostics?.Use(diagnostics.Begin("command","normal_layer_menu_"+id));
            diagnostics?.Write("normal_layer_menu",0,"selected="+id);
            if(id==0){ChooseImageImport();}
            else if(id==1||id==2){
                OpenFilters();
                if(id==1&&filters.Visible){
                    filterKind.Select((int)FilterKind.NightSet);ResetFilterFields();
                }
            }else if(id==3){
                if(paper.HiddenPixels!=null){Result("unchanged","mask_exists");}
                else ChangeEffect("show_all");
            }
            diagnostics?.Write("command_end",0,"normal_layer_menu");
        };
    }
}


