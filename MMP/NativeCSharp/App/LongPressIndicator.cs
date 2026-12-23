using Godot;
namespace MasiMasiPainter.App;

public partial class Main
{
    private static void MarkLongPressMenu(Button button)
    {
        if(button.HasNode("LongPressIndicator"))return;
        var mark=new Control{Name="LongPressIndicator",MouseFilter=Control.MouseFilterEnum.Ignore,
            AnchorLeft=1,AnchorTop=1,AnchorRight=1,AnchorBottom=1,
            OffsetLeft=-12,OffsetTop=-10,OffsetRight=-3,OffsetBottom=-3};
        button.AddChild(mark);
        mark.Draw+=()=>{
            mark.DrawColoredPolygon(new Vector2[]{new(0,1),new(9,1),new(4.5f,7)},new Color("ffffff"));
            mark.DrawColoredPolygon(new Vector2[]{new(1,2),new(8,2),new(4.5f,6)},new Color("526680"));
        };
    }
}
