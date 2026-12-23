using Godot;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private readonly ConfirmationDialog filters=new(){Title="通常レイヤーのフィルター",OkButtonText="適用",CancelButtonText="取消",DialogHideOnOk=false};
    private readonly CheckBox preserveFilter=new(){Text="元画像を保持して再調整"};
    private readonly OptionButton filterKind=new(){FitToLongestItem=false};
    private readonly Label filterInfo=new(){AutowrapMode=TextServer.AutowrapMode.Arbitrary,CustomMinimumSize=new(230,42)};
    private readonly VBoxContainer filterFields=new();
    private readonly List<SpinBox> filterValues=new();
    private readonly List<ColorPickerButton> filterColors=new();
    private readonly List<SpinBox> filterStops=new();
    private readonly SpinBox filterAmount=new(){MinValue=0,MaxValue=100,Value=100};
    private Button previewButton=null!;
    private Paper? filterTarget,filterImage;
    private bool stackEditing;
    private long filterRevision,filterOp;
    private ulong filterStarted;
    private int filterCount;
    private string filterCode="";
    private bool applyWhenReady;
    private Task<(Paper image,int count)>? filterJob;
    private CancellationTokenSource? filterStop;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> filterStages=new();
    private void BuildFilters(){
        AddChild(filters);
        var panel=Put(filters,new VBoxContainer{CustomMinimumSize=new(246,0)});
        foreach(string s in new[]{"明るさ・コントラスト","色相・彩度・明度","階調の反転","グレースケール","セピア","階調化","ぼかし","シャープ","グラデーションマップ","通常モザイク","黒塗り","横ずれノイズ（VHS風）","輪郭線（外周）","輪郭線（色の境界）","魚眼（最近傍）","魚眼（バイキュービック）","輪郭線（線画）","カラーノイズ","暗部の強調","露出調整","色かぶり","光のにじみ","画質低下","夜間写真・仕上げセット"})filterKind.AddItem(s);
        Put(panel,filterKind);
        var scroll=Put(panel,new ScrollContainer{CustomMinimumSize=new(0,184),HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled});
        filterFields.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;Put(scroll,filterFields);
        Put(panel,new Label{Text="効果の強さ（%）"});Put(panel,filterAmount);
        Put(panel,preserveFilter);
        previewButton=Btn(panel,"プレビュー",()=>RequestFilter(false));
        Put(panel,filterInfo);
        filterKind.ItemSelected+=i=>{ResetFilterFields();diagnostics?.Write("filter_choice",0,i.ToString());};
        filterAmount.ValueChanged+=_=>FilterFieldChanged();
        filters.Confirmed+=()=>RequestFilter(true);
        filters.Canceled+=CancelFilter;
        ResetFilterFields();
    }
    private void ResetFilterFields(RasterFilter? original=null){
        InvalidateFilter();
        foreach(Node child in filterFields.GetChildren()){filterFields.RemoveChild(child);child.QueueFree();}
        filterValues.Clear();filterColors.Clear();filterStops.Clear();
        void Field(string name,int min,int max,int value){
            Put(filterFields,new Label{Text=name});
            var field=Put(filterFields,new SpinBox{MinValue=min,MaxValue=max,Value=value});
            field.ValueChanged+=_=>FilterFieldChanged();filterValues.Add(field);
        }
        switch((FilterKind)filterKind.Selected){
            case FilterKind.Brightness:Field("明るさ",-100,100,0);Field("コントラスト",-100,100,0);break;
            case FilterKind.Hsv:Field("色相（度）",-180,180,0);Field("彩度",-100,100,0);Field("明度",-100,100,0);break;
            case FilterKind.Posterize:Field("階調数",2,32,6);break;
            case FilterKind.Blur:Field("半径（長辺の千分率）",0,100,5);break;
            case FilterKind.Sharpen:Field("シャープ量（%）",0,200,50);break;
            case FilterKind.Mosaic:Field("ブロック（長辺の千分率）",1,250,10);break;
            case FilterKind.ColorNoise:Field("ノイズ量（%）",0,100,35);Field("粒の大きさ（px）",1,8,1);Field("暗部のノイズ強調（%）",0,100,50);break;
            case FilterKind.Shadows:Field("暗部を黒くする強さ（%）",0,100,65);Field("暗部の範囲（%）",1,100,55);break;
            case FilterKind.Exposure:Field("露出（-100～100）",-100,100,-25);break;
            case FilterKind.Tint:Field("黄緑の色かぶり（%）",0,100,35);break;
            case FilterKind.Glow:Field("にじみの強さ（%）",0,100,35);Field("半径（長辺の千分率）",1,100,5);Field("明部のしきい値（%）",0,100,70);break;
            case FilterKind.Degrade:Field("画質低下の強さ（%）",0,100,35);Field("ブロック幅（px）",1,32,3);break;
            case FilterKind.NightSet:
                Field("カラーノイズ",0,100,35);Field("暗部の強調",0,100,65);Field("露出を下げる",0,100,25);
                Field("色かぶり",0,100,35);Field("光のにじみ",0,100,35);Field("画質低下",0,100,35);
                BuildNightPresets();break;
            case FilterKind.Vhs:Field("横ずれ幅（%）",0,50,8);break;
            case FilterKind.Outline:case FilterKind.ColorEdge:case FilterKind.LineContour:
                Field("線幅（px）",1,500,5);
                if((FilterKind)filterKind.Selected!=FilterKind.Outline)Field("色差の許容値",0,255,32);
                if((FilterKind)filterKind.Selected==FilterKind.LineContour)Field("輪郭を付ける最小幅（px）",1,500,20);
                var color=Put(filterFields,new ColorPickerButton{Color=original==null?ink.Color:FromRgba(original.Colors![0]),EditAlpha=false,CustomMinimumSize=new(0,30)});
                filterColors.Add(color);color.ColorChanged+=_=>FilterFieldChanged();break;
            case FilterKind.Fish:case FilterKind.FishCubic:
                Field("強さ（%）",0,100,65);Field("中心・横（%）",0,100,50);
                Field("中心・縦（%）",0,100,50);Field("半径（短辺比%）",5,200,75);break;
            case FilterKind.Gradient:
                Put(filterFields,new Label{Text="色と位置（%）　暗 → 明"});
                var bar=Put(filterFields,new HBoxContainer());
                var rows=Put(filterFields,new VBoxContainer());
                void Stop(int pos,Color color){
                    if(filterColors.Count>=12)return;
                    var row=Put(rows,new HBoxContainer());
                    var picker=Put(row,new ColorPickerButton{Color=color,EditAlpha=false,CustomMinimumSize=new(70,30)});
                    var field=Put(row,new SpinBox{MinValue=0,MaxValue=100,Value=pos});
                    filterColors.Add(picker);filterStops.Add(field);
                    picker.ColorChanged+=_=>FilterFieldChanged();field.ValueChanged+=_=>FilterFieldChanged();
                    InvalidateFilter();
                }
                Btn(bar,"＋色",()=>Stop(50,ink.Color));
                Btn(bar,"最後の色を削除",()=>{
                    int i=filterColors.Count-1;if(i<2)return;
                    var row=filterColors[i].GetParent();rows.RemoveChild(row);row.QueueFree();
                    filterStops.RemoveAt(i);filterColors.RemoveAt(i);InvalidateFilter();
                });
                if(original==null){Stop(0,new Color("172649"));Stop(100,new Color("ffe6b3"));}
                else for(int i=0;i<original.Colors!.Length;i++)Stop(original.Positions![i],FromRgba(original.Colors[i]));
                break;
        }
    }
    private static Color FromRgba(uint c)=>new((c&255)/255f,((c>>8)&255)/255f,((c>>16)&255)/255f,1f);
    private RasterFilter ReadFilter(){
        int V(int i)=>i<filterValues.Count?(int)filterValues[i].Value:0;
        var colors=filterColors.ConvertAll(c=>c.Color.ToAbgr32()).ToArray();
        var kind=(FilterKind)filterKind.Selected;
        if(kind==FilterKind.NightSet)return new(kind,Strength:(int)filterAmount.Value,Positions:filterValues.ConvertAll(v=>(int)v.Value).ToArray());
        if(kind==FilterKind.LineContour)return new(kind,V(0),0,0,(int)filterAmount.Value,new[]{colors[0],0u},new[]{V(1),V(2)});
        if(kind is FilterKind.Outline or FilterKind.ColorEdge)return new(kind,V(0),0,0,(int)filterAmount.Value,colors,new[]{V(1)});
        if(kind is FilterKind.Fish or FilterKind.FishCubic)return new(kind,V(0),V(1),V(2),(int)filterAmount.Value,new uint[]{0},new[]{V(3)});
        var stops=filterStops.ConvertAll(s=>(int)s.Value).ToArray();
        Array.Sort(stops,colors);
        return new((FilterKind)filterKind.Selected,V(0),V(1),V(2),(int)filterAmount.Value,colors,stops);
    }
    private void FilterFieldChanged(){
        InvalidateFilter();
        if(filters.Visible)diagnostics?.Write("filter_settings",0,ReadFilter().Encode());
    }
    private void InvalidateFilter(){
        filterStop?.Cancel();
        if(filterImage!=null){cache.Remove(filterImage);filterImage=null;compositeView=null;QueueRedraw();}
        filterCode="";
        filterInfo.Text=paper.Region==null?"通常層全体に適用します":"選択範囲内だけに適用します";
    }
    private bool CanFilter()=>CanEditLayer()&&!paper.IsVector&&!paper.IsFolder&&paper.Frame==null&&!drawing;
    private void OpenFilters(){
        if(filterJob!=null||!CanFilter()){Result("rejected","filter_target");status.Text="編集できる通常レイヤーを選択してください";return;}
        filterOp=diagnostics?.Current??0;
        stackEditing=paper.StackFilter!=null;
        CancelTap();ClearLasso();InvalidateFilter();filterTarget=paper;filterRevision=journal.Revision;
        preserveFilter.Disabled=paper.HasEffect||stackEditing;preserveFilter.ButtonPressed=paper.HasEffect;
        if((paper.StackFilter??paper.Adjustment) is {} saved){
            filterKind.Select((int)saved.Kind);ResetFilterFields(saved);
            int[] values={saved.A,saved.Kind is FilterKind.ColorEdge or FilterKind.LineContour?saved.Positions![0]:saved.B,saved.Kind==FilterKind.LineContour?saved.Positions![1]:saved.C,saved.Positions?[0]??0};
            if(saved.Kind==FilterKind.NightSet)values=saved.Positions!;
            for(int i=0;i<filterValues.Count;i++)filterValues[i].SetValueNoSignal(values[i]);
            filterAmount.SetValueNoSignal(saved.Strength);
            filterInfo.Text="保存済みの調整を編集します";
        }
        filters.Popup(new Rect2I(12,45,284,Math.Min(505,(int)Size.Y-50)));
        diagnostics?.Write("filter_open",0,$"layer={selected} selection={paper.Region!=null}");
    }
    private void CancelFilter(){
        using var trace=diagnostics?.Use(diagnostics.Begin("command","cancel_filter",filterOp));
        stackEditing=false;InvalidateFilter();filterTarget=null;filters.Hide();
        diagnostics?.Write("filter_cancel");Result("cancelled","filter");
    }
    private void RequestFilter(bool apply){
        if(filterJob!=null)return;
        filterOp=diagnostics?.Begin("command",apply?"apply_filter":"preview_filter",diagnostics.Current!=0?diagnostics.Current:filterOp)??0;
        using var trace=diagnostics?.Use(filterOp);
        if(filterTarget!=paper||filterRevision!=journal.Revision||!CanFilter()){
            Result("rejected","filter_target");InvalidateFilter();filters.Hide();diagnostics?.Write("command_end",0,"filter_rejected");return;
        }
        var spec=ReadFilter();
        string code=spec.Encode();
        diagnostics?.Write("filter_request",0,$"apply={apply} layer={selected} selection={paper.Region!=null} {code}");
        if(filterImage!=null&&code==filterCode){
            if(apply)ApplyFilter();else Result("unchanged","filter_cached");diagnostics?.Write("command_end",0,"filter_cached");
            return;
        }
        InvalidateFilter();filterCode=code;applyWhenReady=apply;
        filterStarted=Time.GetTicksUsec();
        var snapshot=stackEditing?Paper.Below(layers,paper):paper.FilterSnapshot();
        bool existing=!stackEditing&&paper.HasEffect;
        filterStop=new();var token=filterStop.Token;
        filterInfo.Text="計算中…";previewButton.Disabled=filters.GetOkButton().Disabled=true;
        filterJob=Task.Run(()=>{
            if(existing){var image=snapshot.AdjustFilter(spec,stage=>filterStages.Enqueue(stage),token);return (image,snapshot.Difference(image));}
            var output=snapshot.FilterPreview(spec,out int count,stage=>filterStages.Enqueue(stage),token);
            return (output,count);
        },token);
    }
    private void PollFilter(){
        if(filterJob==null)return;
        using var trace=diagnostics?.Use(filterOp);
        while(filterStages.TryDequeue(out string? stage))diagnostics?.Write("filter_stage",(Time.GetTicksUsec()-filterStarted)/1000d,stage);
        if(!filterJob.IsCompleted)return;
        while(filterStages.TryDequeue(out string? remaining))diagnostics?.Write("filter_stage",(Time.GetTicksUsec()-filterStarted)/1000d,remaining);
        var job=filterJob;filterJob=null;
        bool stale=filterStop!.IsCancellationRequested||paper!=filterTarget||journal.Revision!=filterRevision;
        filterStop.Dispose();filterStop=null;
        previewButton.Disabled=filters.GetOkButton().Disabled=false;
        if(job.IsFaulted){
            diagnostics?.Error("filter",job.Exception!.GetBaseException());Result("failed","filter");
            filterInfo.Text="計算できませんでした";diagnostics?.Write("command_end",0,"filter_failed");return;
        }
        if(stale||job.IsCanceled){diagnostics?.Write("filter_stopped");Result("cancelled","filter_stale");if(filters.Visible)filterInfo.Text="再度プレビューしてください";diagnostics?.Write("command_end",0,"filter_cancelled");return;}
        (filterImage,filterCount)=job.Result;
        diagnostics?.Write("filter_ready",(Time.GetTicksUsec()-filterStarted)/1000d,$"pixels={filterCount}");
        filterInfo.Text=filterCount==0?"変更される画素はありません":$"{filterCount:N0} px　適用で確定";
        if(applyWhenReady)ApplyFilter();
        else{compositeView=null;QueueRedraw();Result("preview","filter");}
        diagnostics?.Write("command_end",(Time.GetTicksUsec()-filterStarted)/1000d,"filter_complete");
    }
    private void ApplyFilter(){
        ulong start=Time.GetTicksUsec();
        if(stackEditing){
            SetStackFilter(RasterFilter.Decode(filterCode.Split(' ')));
        }else if(filterCount>0&&preserveFilter.ButtonPressed){
            if(!filterImage!.HasEffect)paper.AttachAdjustment(filterImage,RasterFilter.Decode(filterCode.Split(' ')));
            ReplaceEffect(filterImage,"filter "+filterCode);
        }else if(filterCount>0){
            diagnostics?.Write("filter_apply_v1",0,filterCode);
            paper.CommitFilter(filterImage!);UpdateThumbnail();
        }
        stackEditing=false;InvalidateFilter();filterTarget=null;filters.Hide();QueueRedraw();
        diagnostics?.Write("filter_end",(Time.GetTicksUsec()-start)/1000d,$"pixels={filterCount}");
        Result(filterCount>0?"changed":"unchanged","filter");
        status.Text=filterCount>0?$"フィルターを適用　{filterCount:N0} px":"変更される画素はありません";
    }
}


