namespace MasiMasiPainter.App;
public partial class Main
{
    private void OrderSelected(bool front){
        int index=-1;foreach(var (i,_) in selection){index=i;break;}
        if(index>=0)TraceBezierCommand($"order {index} {front}",()=>paper.OrderShape(index,front));
        ClearSelection();UpdateThumbnail();QueueRedraw();
    }
}
