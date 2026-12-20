namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public Paper VectorSnapshot()
    {
        var copy=new Paper(true,Width,Height){Visible=Visible,Locked=Locked};
        copy.shapes.AddRange(shapes);
        return copy;
    }
    public void CommitVectorPreview(Paper preview)
    {
        if(!IsVector || !preview.IsVector || Locked || !Visible || draft!=null)return;
        var edit=new Edit(0,null,null,shapes.ToArray(),preview.shapes.ToArray());
        ApplyEdit(edit,true);RecordVector(edit);
    }
}
