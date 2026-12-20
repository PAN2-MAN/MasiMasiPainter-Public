using System;
using System.Linq;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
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

