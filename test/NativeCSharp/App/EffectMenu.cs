using Godot;
using System;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private bool MaskDrawing=>lassoPaint&&regionTool is "mask_hide" or "mask_restore";
    private bool CanSelectEffect()=>MaskDrawing?CanFilter():paper.HasEffect&&CanEditLayer()&&regionTool=="通常選択"&&regionShape.Selected is 0 or 1 or 2 or 3 or 5;
    private void SetupEffectMenu(){
        var menu=new PopupMenu();AddChild(menu);
        string[] actions={"hide","show","hide_all","show_all","invert","remove_mask","remove_filter","mask_hide","mask_restore"};
        foreach(string name in new[]{"選択範囲を隠す","選択範囲を表示","全面を隠す","全面を表示","マスクを反転","マスクを外す","フィルターを外す","マスクブラシ（隠す）","マスク消しゴム（戻す）"})menu.AddItem(name);
        Btn(folderActions,"マスク・調整",()=>{
            if(folderSelection.Count!=1||!folderSelection.Contains(paper)){
                Result("rejected","effect_selection");status.Text="通常レイヤーを1枚選択してください";return;
            }
            menu.Position=(Vector2I)folderActions.GetGlobalRect().Position;menu.Popup();
        });
        menu.IdPressed+=id=>{
            EndLayerSelection();
            using var trace=diagnostics?.Use(diagnostics.Begin("command","effect_"+actions[id]));
            if(id>=7){
                if(!CanFilter()){Result("rejected","effect_target");return;}
                StartLasso();regionTool=actions[id];
                status.Text=(id==7?"マスクブラシ":"マスク消しゴム")+"　太さと不透明度を使い、離すと反映";
                Result("changed",regionTool);return;
            }
            ChangeEffect(actions[id]);
        };
    }
    private void ReplaceEffect(Paper next,string detail){
        diagnostics?.Write("effect_v1",0,detail);
        LayerChange(()=>layers[selected]=next);
        maskOwner=null;maskView=null;UpdateThumbnail();QueueRedraw();
    }
    private void ChangeEffect(string action,string? command=null){
        ulong start=Time.GetTicksUsec();
        diagnostics?.Write("effect_start",0,$"{action} layer={selected}");
        if(!CanFilter()||filterJob!=null){
            status.Text="編集可能な通常レイヤーを選んでください";Result("rejected","effect_target");return;
        }
        try{
            var next=paper.ModifyEffect(command??action);
            if(next==paper){Result("unchanged","same_mask");status.Text="マスクの変更はありません";return;}
            int pixels=paper.Difference(next);
            ReplaceEffect(next,command??action);
            diagnostics?.Write("effect_end",(Time.GetTicksUsec()-start)/1000d,$"pixels={pixels}");
            Result("changed",action);
            status.Text=$"マスク・調整を更新　{pixels:N0} px";
        }catch(InvalidOperationException e){
            status.Text=e.Message=="selection_required"?"先に範囲を選択してください":"対象のマスクまたは調整がありません";
            Result("rejected",e.Message is "selection_required" or "filter_required" or "mask_required"?e.Message:"effect_invalid");
        }
    }
}
