using Godot;
using System.Collections.Generic;
using MasiMasiPainter.Core;
using N=System.Numerics.Vector2;
namespace MasiMasiPainter.App;
public partial class Main
{
    private VectorShape[]? meshPreview;
    private Paper? meshLayer;
    private long meshRevision;
    private void DrawMeshPreview(){
        if(meshPreview==null || meshLayer!=paper || meshRevision!=journal.Revision)return;
        var drawn=new HashSet<int>();
        foreach(var (i,_) in selection){
            if(!drawn.Add(i))continue;
            if((uint)i>=meshPreview.Length)continue;
            var points=meshPreview[i].Points;
            for(int j=1;j<points.Count;j++)
                DrawLine(new(points[j-1].X,points[j-1].Y),new(points[j].X,points[j].Y),Colors.DeepSkyBlue,2/CanvasScale);
        }
    }
    private void AddMeshControls(Node parent)
    {
        Put(parent,new Label{Text="メッシュ変形　四隅の移動量（px）"});
        var offsets=new List<SpinBox>();
        foreach(string corner in new[]{"左上","右上","左下","右下"}){
            Put(parent,new Label{Text=corner});
            offsets.Add(Put(parent,new SpinBox{MinValue=-5000,MaxValue=5000,Step=1,TooltipText="X"}));
            offsets.Add(Put(parent,new SpinBox{MinValue=-5000,MaxValue=5000,Step=1,TooltipText="Y"}));
        }
        bool Corners(out N tl,out N tr,out N bl,out N br){
            tl=tr=bl=br=default;
            if(!paper.IsVector || !CanPaint())return false;
            float l=float.MaxValue,t=float.MaxValue,r=float.MinValue,b=float.MinValue;
            foreach(var (i,_) in selection){
                if((uint)i>=paper.Shapes.Count)continue;
                foreach(var p in paper.Shapes[i].Points){
                    l=System.Math.Min(l,p.X);r=System.Math.Max(r,p.X);
                    t=System.Math.Min(t,p.Y);b=System.Math.Max(b,p.Y);
                }
            }
            if(l>r)return false;
            N Corner(float x,float y,int n)=>new(x+(float)offsets[n].Value,y+(float)offsets[n+1].Value);
            tl=Corner(l,t,0);tr=Corner(r,t,2);bl=Corner(l,b,4);br=Corner(r,b,6);return true;
        }
        foreach(var offset in offsets)offset.ValueChanged+=_=>{meshPreview=null;QueueRedraw();};
        Btn(parent,"メッシュプレビュー",()=>{
            if(Corners(out var tl,out var tr,out var bl,out var br)){
                meshPreview=paper.MeshPreview(selection,tl,tr,bl,br);meshLayer=paper;meshRevision=journal.Revision;
                QueueRedraw();
            }
        });
        Btn(parent,"プレビュー取消",()=>{meshPreview=null;QueueRedraw();});
        Btn(parent,"メッシュ変形を適用",()=>{
            if(!Corners(out var tl,out var tr,out var bl,out var br))return;
            var values=new[]{tl.X,tl.Y,tr.X,tr.Y,bl.X,bl.Y,br.X,br.Y};
            string coords=string.Join(",",System.Array.ConvertAll(values,v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
            var targets=new List<(int shape,int point)>(selection);targets.Sort();
            diagnostics?.Write("mesh_apply_v1",0,coords+" "+string.Join(",",targets.ConvertAll(p=>p.shape)));
            paper.MeshWarp(selection,tl,tr,bl,br);
            diagnostics?.Write("vector_action_end_v1",0,VectorFillTrace.Geometry(paper,true));meshPreview=null;
            ClearSelection();UpdateThumbnail();QueueRedraw();
        });
        Btn(parent,"移動量をリセット",()=>{foreach(var n in offsets)n.Value=0;});
    }
}
