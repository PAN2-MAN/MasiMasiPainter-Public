using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private sealed record BrushSet(string Name,HashSet<int> Keys,bool BuiltIn=false);
    private readonly List<BrushSet> brushSets=new();
    private int activeSet;
    private readonly VBoxContainer setRail=new(){SizeFlagsHorizontal=SizeFlags.ExpandFill};
    private readonly PopupMenu setMenu=new();
    private readonly ConfirmationDialog setRename=new(){Title="セット名"};
    private readonly LineEdit setText=new(){MaxLength=24,CustomMinimumSize=new(220,36)};
    private int menuSet;
    private Button? heldSet;
    private bool menuOpened;
    private ulong heldAt;
    private Vector2 heldPosition;
    private void BuildSets(Node row){
        var scroll=Put(row,new ScrollContainer{CustomMinimumSize=new(58,164),HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled});
        Put(scroll,setRail);
        AddChild(setMenu);AddChild(setRename);setRename.AddChild(setText);
        setRename.Confirmed+=()=>ChangeSet("rename",menuSet,setText.Text.Trim());
        setMenu.IdPressed+=id=>{
            if(id==0){setText.Text=brushSets[menuSet].Name;setRename.PopupCentered();setText.GrabFocus();setText.SelectAll();}
            else ChangeSet(id switch{1=>"duplicate",2=>"delete",3=>"up",4=>"down",_=>"remove"},menuSet);
        };
        void Family(string name,params int[] ids)=>brushSets.Add(new(name,new(ids),true));
        Family("基本",0,1,2,4,20,19);Family("フチ・虹",12,16,256);Family("飾りペン",17,18);
        Family("エア",8,9);Family("インク",10,11);Family("水彩",13,14);Family("鉛筆",15);
        RenderSets();
    }
    private void RenderSets(){
        heldSet=null;
        foreach(Node n in setRail.GetChildren()){setRail.RemoveChild(n);n.QueueFree();}
        for(int i=0;i<brushSets.Count;i++){
            int index=i;
            var b=Put(setRail,new Button{Text=brushSets[i].Name,TooltipText=brushSets[i].Name+"（長押しで編集）",
                ClipText=true,ToggleMode=true,CustomMinimumSize=new(0,37)});
            MarkLongPressMenu(b);
            b.AddThemeFontSizeOverride("font_size",10);
            b.SetPressedNoSignal(i==activeSet);
            b.ButtonDown+=()=>{heldSet=b;heldAt=Time.GetTicksMsec();heldPosition=b.GlobalPosition;menuOpened=false;};
            b.ButtonUp+=()=>heldSet=null;
            b.Pressed+=()=>{
                if(!menuOpened)ChangeSet("select",index);
                else b.SetPressedNoSignal(index==activeSet);
            };
        }
        var add=Btn(setRail,"＋",()=>ChangeSet("add",0));
        add.Disabled=brushSets.Count>=45;
    }
    private void PollBrushSet(){
        if(heldSet==null||menuOpened)return;
        if(!heldSet.IsVisibleInTree()||heldSet.GlobalPosition.DistanceTo(heldPosition)>8){heldSet=null;return;}
        if(Time.GetTicksMsec()-heldAt<500)return;
        menuOpened=true;menuSet=heldSet.GetIndex();
        setMenu.Clear();
        string[] names={"名前変更","複製","削除","上へ","下へ","使用中のブラシを外す"};
        for(int i=0;i<names.Length;i++)setMenu.AddItem(names[i],i);
        setMenu.SetItemDisabled(1,brushSets.Count>=45);
        setMenu.SetItemDisabled(2,brushSets[menuSet].BuiltIn);
        setMenu.SetItemDisabled(3,menuSet==0);setMenu.SetItemDisabled(4,menuSet==brushSets.Count-1);
        setMenu.SetItemDisabled(5,!brushSets[menuSet].Keys.Contains(brushKeys[activePreset]));
        setMenu.Position=(Vector2I)heldSet.GetGlobalRect().End;setMenu.Popup();
        diagnostics?.Write("brush_set_menu",0,"index="+menuSet);
    }
    private void FilterSets(){
        for(int i=0;i<brushSets.Count;i++)((Button)setRail.GetChild(i)).SetPressedNoSignal(i==activeSet);
        foreach(var (id,b) in brushButtons)
            b.Visible=paper.IsVector?id is 0 or 1 or 4:brushSets[activeSet].Keys.Contains(id);
        setRail.GetParent<ScrollContainer>().Visible=!paper.IsVector;
    }
    private void ChangeSet(string action,int index,string name="",int key=-1){
        using var op=diagnostics?.Use(diagnostics.Begin("brush_set",$"{action} index={index} key={key}",diagnostics.Current));
        if(index<0||index>=brushSets.Count){Result("rejected","set_missing");return;}
        var item=brushSets[index];
        if(action is "add" or "duplicate"&&brushSets.Count>=45){Result("rejected","set_limit");return;}
        switch(action){
            case "select":activeSet=index;break;
            case "add":case "duplicate":
                int n=1;
                string prefix=item.Name[..Math.Min(20,item.Name.Length)];
                if(char.IsHighSurrogate(prefix[^1]))prefix=prefix[..^1];
                string next;
                do{next=action=="add"?"セット"+n:prefix+"-"+n.ToString("D2");n++;}while(brushSets.Exists(s=>s.Name==next));
                activeSet=action=="add"?brushSets.Count:index+1;
                brushSets.Insert(activeSet,new(next,action=="add"?new():new(item.Keys)));break;
            case "rename":
                if(name.Length is <1 or >24||brushSets.Exists(s=>s.Name==name)){
                    status.Text="空欄・同じ名前は使えません";Result("rejected","set_name");return;}
                brushSets[index]=item with{Name=name};break;
            case "delete":
                if(item.BuiltIn){Result("rejected","builtin_set");return;}
                foreach(int id in item.Keys)if(!brushSets.Exists(s=>s!=item&&s.Keys.Contains(id))){
                    status.Text="先に他のセットにも登録してください";Result("rejected","last_brush_link");return;}
                brushSets.RemoveAt(index);
                if(activeSet>index)activeSet--;activeSet=Math.Min(activeSet,brushSets.Count-1);break;
            case "reorder":
                if(key<0||key>=brushSets.Count||key==index){Result("unchanged","set_order");return;}
                var current=brushSets[activeSet];brushSets.RemoveAt(index);brushSets.Insert(key,item);activeSet=brushSets.IndexOf(current);break;
            case "up":case "down":
                int to=index+(action=="up"?-1:1);
                if(to<0||to>=brushSets.Count){Result("unchanged","set_edge");return;}
                (brushSets[to],brushSets[index])=(item,brushSets[to]);
                if(activeSet==index)activeSet=to;else if(activeSet==to)activeSet=index;break;
            case "register":
                if(!brushButtons.ContainsKey(key)||!item.Keys.Add(key)){Result("unchanged","already_registered");return;}
                status.Text="セットに登録しました";break;
            case "remove":
                int brushId=brushKeys[activePreset];
                if(!brushSets.Exists(s=>s!=item&&s.Keys.Contains(brushId))){
                    status.Text="先に他のセットにも登録してください";Result("rejected","last_brush_link");return;}
                if(!item.Keys.Remove(brushId)){Result("unchanged","not_registered");return;}break;
            default:return;
        }
        if(action is not ("select" or "register" or "remove")){
            RenderSets();
            if(action is "add" or "duplicate")Callable.From(()=>{
                if(setRail.IsInsideTree())setRail.GetParent<ScrollContainer>().EnsureControlVisible(setRail.GetChild<Control>(activeSet));
            }).CallDeferred();
        }
        FilterSets();
        if(action!="register")brushSlots.GetParent<ScrollContainer>().ScrollVertical=0;
        if(brushSets[activeSet].Keys.Count==0)status.Text="他のセットで「並べ替え」を押し、ブラシを左のセットへドラッグしてください";
        scheduleBrushSave?.Invoke();
        diagnostics?.Write("brush_set_result",0,$"active={activeSet} count={brushSets.Count} members={item.Keys.Count}");
        Result("changed","brush_set");
    }
    private void WriteSets(BinaryWriter w){
        w.Write(activeSet);w.Write(brushSets.Count);
        foreach(var s in brushSets){
            w.Write(s.Name);w.Write(s.BuiltIn);w.Write(s.Keys.Count);foreach(int id in s.Keys)w.Write(id);
        }
    }
    private Action ReadSets(BinaryReader r){
        int active=r.ReadInt32(),count=r.ReadInt32();
        if(count is <1 or >45||active<0||active>=count)throw new InvalidDataException();
        var sets=new List<BrushSet>();var allKeys=new HashSet<int>();
        for(int i=0;i<count;i++){
            string name=r.ReadString();bool builtIn=r.ReadBoolean();int n=r.ReadInt32();
            if(name.Length is <1 or >24||sets.Exists(s=>s.Name==name)||n<0||n>brushButtons.Count)throw new InvalidDataException();
            var keys=new HashSet<int>();
            for(int j=0;j<n;j++){
                int id=r.ReadInt32();
                if(!brushButtons.ContainsKey(id)||!keys.Add(id))throw new InvalidDataException();
                allKeys.Add(id);
            }
            sets.Add(new(name,keys,builtIn));
        }
        if(sets.FindAll(s=>s.BuiltIn).Count!=7||allKeys.Count!=brushButtons.Count)throw new InvalidDataException();
        return ()=>{brushSets.Clear();brushSets.AddRange(sets);activeSet=active;RenderSets();FilterSets();};
    }
}

