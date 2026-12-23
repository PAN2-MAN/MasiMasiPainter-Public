using Godot;

namespace MasiMasiPainter.App;

public partial class Main
{
    private int vectorSelectionShape;

    private void BindSelectionMenu(Button button,System.Action<int> choose,bool vector)
    {
        MarkLongPressMenu(button);
        var menu=new PopupMenu();
        AddChild(menu);
        string[] labels={"投げ縄選択","四角選択","丸選択","多角形選択"};
        for(int i=0;i<labels.Length;i++)menu.AddItem(labels[i],i);
        if(!vector){
            menu.AddSeparator();
            string[] actions={"全選択","選択解除","選択を反転","不透明部分を選択","選択を拡張","選択を縮小"};
            for(int i=0;i<actions.Length;i++)menu.AddItem(actions[i],i+4);
        }
        ulong generation=0;
        int selectedShape=0;
        void Open(){
            for(int i=0;i<labels.Length;i++)menu.SetItemChecked(i,i==selectedShape);
            var p=button.GetScreenPosition();
            menu.Position=new Vector2I((int)(p.X+button.Size.X+4),(int)p.Y);
            menu.Popup();
            diagnostics?.Write("tool_selection_menu",0,(vector?"vector":"raster")+" opened");
        }
        for(int i=0;i<labels.Length;i++)menu.SetItemAsCheckable(i,true);
        if(!vector)button.TooltipText="長押しで選択の形を変更";
        button.ButtonDown+=()=>{
            ulong current=++generation;
            GetTree().CreateTimer(0.55).Timeout+=()=>{if(current==generation&&button.IsVisibleInTree())Open();};
        };
        button.ButtonUp+=()=>generation++;
        button.GuiInput+=e=>{
            if(e is InputEventMouseButton b && b.Pressed && b.ButtonIndex==MouseButton.Right){generation++;Open();button.AcceptEvent();}
            if(e is InputEventKey k && k.Pressed && k.Keycode==Key.Down){generation++;Open();button.AcceptEvent();}
        };
        menu.IdPressed+=id=>{
            if(id>=4){
                string[] actions={"all","clear","invert","opaque","grow","shrink"};
                SetRegion(actions[(int)id-4],null);
                diagnostics?.Write("tool_selection_menu",0,"raster action="+id);
                return;
            }
            selectedShape=(int)id;
            choose(selectedShape);
            button.Text=selectedShape switch{1=>"四角",2=>"丸",3=>"多角形",_=>vector?"選択":"投げ縄"};
            foreach(var child in button.GetChildren())
                if(child is VBoxContainer box)foreach(var part in box.GetChildren())
                    if(part is Label caption)caption.Text=button.Text;
            diagnostics?.Write("tool_selection_menu",0,(vector?"vector":"raster")+" selected="+id);
        };
    }
}

