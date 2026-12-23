using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
namespace MasiMasiPainter.Core;
public sealed partial class RasterReplay
{
    private readonly List<InkPoint> selectionPoints=new();
    private readonly List<System.Numerics.Vector2> previewGrid=new();
    private long regionOp;
    private string? regionDelta;
    private Paper.Clip? rasterClipboard;
    private void ReplayRegion(string kind,string detail,long key){
        Require(identified&&op==0&&fillOp==0&&(kind is "folder_copy_v1" or "raster_paste_v1" or "image_import_v1"||!Canvas.IsFolder&&!Canvas.IsVector),"region_target");
        regionOp=key;
        var a=detail.Split(' ');
        int Number(int i,string prefix=""){
            Require(a[i].StartsWith(prefix,StringComparison.Ordinal),"region_field");
            return int.Parse(a[i].AsSpan(prefix.Length),CultureInfo.InvariantCulture);
        }
        if(kind=="folder_copy_v1"){
            var flat=Paper.FolderClip(layers,Canvas);
            Require(flat!=null&&detail==$"{Canvas.GroupId:N} {flat.Left} {flat.Top} {flat.W} {flat.H}","folder_copy");
            rasterClipboard=flat;return;
        }
        if(kind is "preview_copy_v1" or "preview_copy_v2"){
            var source=Canvas.CopyRegion();
            var transformed=source==null?null:Canvas.PreviewClip(source,previewGrid.ToArray(),kind=="preview_copy_v2");
            Require(transformed!=null&&detail==$"{Canvas.GroupId:N} {previewGrid.Count} {transformed.W} {transformed.H}","preview_copy");
            rasterClipboard=transformed;previewGrid.Clear();return;
        }
        if(kind is "select_points_v1" or "preview_grid_v1"){
            Require(detail.Length<=684&&selectionPoints.Count<1000000,"region_length");
            var data=Convert.FromBase64String(detail);
            Require(data.Length>0&&data.Length%8==0,"region_points");
            for(int i=0;i<data.Length;i+=8){
                float px=BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(i)),py=BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(i+4));
                Require(float.IsFinite(px)&&float.IsFinite(py),"region_coordinate");
                if(kind=="preview_grid_v1"){Require(previewGrid.Count<169,"grid_length");previewGrid.Add(new(px,py));}
                else selectionPoints.Add(new(px,py,1,1));
            }
            return;
        }
        if(kind=="image_import_v1"){
            Require(a.Length==4&&key>0&&archive!=null&&layers.Count<100&&
                Number(0,"target=")==Selected+(Canvas.IsFolder?0:1)&&a[1].StartsWith("layer=")&&
                a[2].StartsWith("hash=")&&a[3].StartsWith("bytes=")&&Parent(Canvas)?.Locked!=true,"image_import_target");
            string hash=a[2][5..];Require(ReplayBase.Valid(hash),"image_import_hash");
            var entry=archive!.GetEntry(ReplayBase.Entry(hash));Require(entry!=null&&entry.Length==long.Parse(a[3][6..],CultureInfo.InvariantCulture),"image_import_size");
            var imported=ReplayBase.Load(archive,hash);
            var item=imported.layers[0];
            Require(imported.layers.Count==1&&!item.IsVector&&!item.IsFolder&&item.GroupId.ToString("N")==a[1][6..]&&
                item.Width==Canvas.Width&&item.Height==Canvas.Height&&!layers.Exists(l=>l.GroupId==item.GroupId),"image_import_layer");
            item.FolderId=Canvas.IsFolder?Canvas.GroupId:Canvas.FolderId;item.Journal=Canvas.Journal;
            LayerHistory.Change(layers,Canvas.Journal,()=>Selected,i=>{Selected=i;removed=null;},()=>{
                Selected=Number(0,"target=");layers.Insert(Selected,item);
            });
            pendingLayerDelta=layerOperation=key;nextLayer=0;Pastes++;return;
        }
        if(kind=="raster_paste_v1"){
            Require(a.Length==5&&key>0&&rasterClipboard!=null&&layers.Count<100&&Number(0,"target=")==Selected+(Canvas.IsFolder?0:1)&&
                a[1].StartsWith("layer=")&&Parent(Canvas)?.Locked!=true,"raster_paste_target");
            var id=Guid.ParseExact(a[1][6..],"N");
            Require(id!=Guid.Empty&&!layers.Exists(p=>p.GroupId==id),"raster_paste_id");
            var pasted=new Paper(false,Canvas.Width,Canvas.Height){FolderId=Canvas.IsFolder?Canvas.GroupId:Canvas.FolderId,GroupId=id};
            int count=pasted.PlaceRegion(rasterClipboard!,Number(3,"dx="),Number(4,"dy="),false);
            Require(count>0&&count==Number(2,"pixels="),"raster_paste_pixels");
            pasted.Journal=Canvas.Journal;
            LayerHistory.Change(layers,Canvas.Journal,()=>Selected,i=>{Selected=i;removed=null;},()=>{Selected=Number(0,"target=");layers.Insert(Selected,pasted);});
            pendingLayerDelta=layerOperation=key;nextLayer=0;Pastes++;return;
        }
        var h=Canvas.Journal;
        void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>regionDelta=LayerHistory.Delta(h,layer,info,direction);
        h.Changed+=Observe;
        try{
            if(kind=="transform_apply_v2"){
                Require(key>0&&Blocked==null&&detail==$"{Canvas.GroupId:N} {previewGrid.Count}","transform_target");
                var clipSource=Canvas.CopyRegion();
                Require(clipSource!=null&&Canvas.TransformRegion(clipSource,previewGrid.ToArray())>=0,"transform_grid");
                previewGrid.Clear();return;
            }
            if(kind=="gradient_apply_v1"){
                Require(key>0&&Blocked==null,"gradient_target");
                Canvas.ReplayGradient(detail);return;
            }
            if(kind=="filter_apply_v1"){
                Require(key>0&&Blocked==null&&Canvas.Caption==null&&Canvas.Frame==null,"filter_target");
                var spec=RasterFilter.Decode(a);
                var filtered=Canvas.FilterPreview(spec,out int pixels);
                Require(pixels>0,"filter_empty");
                Canvas.CommitFilter(filtered);PropertyChanges++;return;
            }
            if(kind=="frame_action_v1"){
                Require(a.Length==6&&Blocked==null&&Canvas.Frame!=null&&Canvas.Region==null&&!Canvas.AlphaLock,"frame_target");
                if(Canvas.ChangeFrame(bool.Parse(a[0]),Number(1),Number(2),Number(3),Number(4),bool.Parse(a[5]))>0)PropertyChanges++;
                return;
            }
            if(kind=="comic_edit_v1"){
                Require(a.Length==11&&Blocked==null&&Canvas.Region==null&&!Canvas.AlphaLock&&Canvas.Caption==null,"comic_edit_target");
                int count=Canvas.EditComic(Number(0),Number(1),Number(2),Number(3),Number(4),Number(5),Number(6),Number(7),bool.Parse(a[8]),uint.Parse(a[9],CultureInfo.InvariantCulture),bool.Parse(a[10]));
                if(count>0)PropertyChanges++;
                return;
            }
            if(kind=="selection_paint_v1"){
                Require(a.Length==3&&Canvas.Region!=null&&Blocked==null,"selection_paint");
                Canvas.RegionPaint(new InkStyle(uint.Parse(a[0],CultureInfo.InvariantCulture),byte.Parse(a[1],CultureInfo.InvariantCulture),Tip.Round,1,0),bool.Parse(a[2]));
                return;
            }
            if(kind is "select_apply_v1" or "select_apply_v2" or "select_apply_v3" or "select_apply_v4"){
                Canvas.LegacySelectionTransfer=kind is "select_apply_v1" or "select_apply_v2";
                Canvas.LegacyBrushEdges=kind!="select_apply_v4";
                Require(a.Length==6&&Number(1)==selectionPoints.Count,"selection_count");
                var old=Canvas.Region;string mode=a[0];
                if(mode is "grow" or "shrink"){
                    int n=Number(5);Require(n is >=1 and <=500,"selection_radius");
                    Canvas.ResizeRegion(mode=="grow"?n:-n);
                }else if(selectionPoints.Count>0&&Number(2)==3){
                    var pt=selectionPoints[0];
                    Require(Canvas.SelectConnected((int)pt.X,(int)pt.Y,mode,Number(3),bool.Parse(a[4])),"auto_selection");
                }else Canvas.SelectRegion(mode,selectionPoints.Count==0?null:selectionPoints,kind!="select_apply_v1"&&Number(2)==0);
                selectionPoints.Clear();Canvas.RememberRegion(old);return;
            }
            var clip=Canvas.CopyRegion();
            Require(clip!=null&&(a[0]=="copy"||Blocked==null&&!Canvas.AlphaLock),"region_blocked");
            if(kind=="region_move_v1"){
                Require(a.Length==3&&a[0] is "move" or "flip_x" or "flip_y","region_action");
                Canvas.PlaceRegion(clip!,Number(1),Number(2),true,a[0]=="flip_x",a[0]=="flip_y");
                return;
            }
            Require(a.Length==6&&a[0] is "copy" or "cut"&&a[1]==$"source={Canvas.GroupId:N}"&&
                Number(2,"x=")==clip!.Left&&Number(3,"y=")==clip.Top&&Number(4,"w=")==clip.W&&Number(5,"h=")==clip.H,"raster_clip");
            if(a[0]=="cut"){
                if(Canvas.RegionPaint(new InkStyle(0,255,Tip.Round,1,0),true,hardCut:true)==0)return;
                Cuts++;
            }
            rasterClipboard=clip;
        }finally{h.Changed-=Observe;}
    }
}

