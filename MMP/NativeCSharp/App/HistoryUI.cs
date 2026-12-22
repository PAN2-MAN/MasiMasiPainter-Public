using System;
using System.Linq;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void ClearCurrentLayer()
    {
        using var trace=diagnostics?.Use(diagnostics.Begin("command","clear_layer"));
        if(paper.Locked || paper.IsFolder){Result("rejected","layer_locked_or_folder");return;}
        ClearLasso();ClearSelection();
        LayerChange(()=>{
            int index=selected;
            layers[index]=LayerHistory.EmptyLayer(layers[index]);
            TraceReplayLayer("clear",index);
        });
        Result("changed","clear_layer");
        QueueRedraw();
    }
    private readonly WorkHistory journal=new();
    private readonly Label historyInfo=new();
    private void LayerChange(Action action)
    {
        CancelTap();Finish();
        LayerHistory.Change(layers,journal,()=>selected,i=>{selected=i;removed=null;},action);
        RefreshLayers();
    }
    private void ShowHistory()
    {
        historyInfo.Text=$"Undo {journal.UndoCount} / Redo {journal.RedoCount}   履歴 約{journal.Bytes/1048576.0:F2} MiB";
    }
}

