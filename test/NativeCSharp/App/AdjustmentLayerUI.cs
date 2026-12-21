using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void AddStackAdjustment(){
        if(paper.Locked||drawing)return;
        var spec=new RasterFilter(FilterKind.Invert);
        var id=System.Guid.NewGuid();
        using var trace=diagnostics?.Use(diagnostics.Begin("command","add_adjustment"));
        diagnostics?.Write("stack_filter_v1",0,$"add {id:N} "+spec.Encode());
        LayerChange(()=>{
            var next=new Paper(false,paper.Width,paper.Height){GroupId=id,Name="調整レイヤー",FolderId=paper.FolderId,StackFilter=spec};
            layers.Insert(++selected,next);
        });
        compositeView=null;QueueRedraw();Result("changed","add_adjustment");
    }
    private void SetStackFilter(RasterFilter spec){
        using var trace=diagnostics?.Use(diagnostics.Begin("command","stack_adjustment",filterOp));
        diagnostics?.Write("stack_filter_v1",0,$"edit {paper.GroupId:N} "+spec.Encode());
        var next=paper.Duplicate();next.Name=paper.Name;next.GroupId=paper.GroupId;next.StackFilter=spec;
        LayerChange(()=>layers[selected]=next);
        compositeView=null;Result("changed","stack_adjustment");
    }
}
