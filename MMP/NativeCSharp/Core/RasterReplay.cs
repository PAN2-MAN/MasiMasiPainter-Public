using System;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace MasiMasiPainter.Core;

// Reconstruct committed raster and vector strokes, never feed raw screen points a second time.
public sealed partial class RasterReplay
{
    private readonly System.Collections.Generic.List<Paper> layers=new(){new()};
    public System.Collections.Generic.IReadOnlyList<Paper> Layers=>layers;
    public int Selected {get;private set;}
    public Paper Canvas=>layers[Selected];
    private bool identified;
    private readonly System.IO.Compression.ZipArchive? archive;
    private bool needOpen,needLoad,needLoaded;
    private long opening;
    public RasterReplay(System.IO.Compression.ZipArchive? source=null){archive=source;}
    private Paper? removed;
    private long refusal,historyOp;
    private readonly System.Collections.Generic.Queue<(string kind,string detail)> expectedHistory=new();
    public int Undos {get;private set;}
    public int Redos {get;private set;}
    public int EmptyHistory {get;private set;}
    private Paper? Parent(Paper item)=>item.FolderId is Guid id?layers.Find(l=>l.IsFolder && l.GroupId==id):null;
    private bool Visible(Paper item)=>!item.IsFolder && item.Visible && Parent(item)?.Visible!=false;
    private string? Blocked=>Canvas.IsFolder?"folder":Canvas.Locked?"locked":!Canvas.Visible?"hidden":
        Parent(Canvas)?.Locked==true?"folder_locked":!Visible(Canvas)?"folder_hidden":null;
    public int Refusals {get;private set;}
    public int PropertyChanges {get;private set;}
    private long pendingLayerDelta,layerOperation;
    private int nextLayer=-1;
    public string Session {get;private set;}="";
    public string Problem {get;private set;}="";
    public int Strokes {get;private set;}
    public int VectorStrokes {get;private set;}
    private bool vectorCommitted;
    private int expectedShapes;
    public int VectorErases {get;private set;}
    public int UnchangedErases {get;private set;}
    private readonly System.Collections.Generic.List<InkPoint> erasePoints=new();
    private LineEraseMode? lineMode;
    private LineEraseMode? brushLineMode;
    private bool preserveEraseSamples;
    private bool centerIntersection;
    private bool eraseEnded;
    public int VectorFills {get;private set;}
    private VectorFillInput? pendingVector;
    private string vectorOutcome="";
    private string? vectorDelta;
    public int Fills {get;private set;}
    public int UnchangedFills {get;private set;}
    private long fillOp,waitingTap;
    private bool analysisStarted,decided;
    private int fillCount;
    private bool applied,fillResult,fillChanged;
    private long smoothing,cancelledSmooth;
    private string? smoothDelta;
    private bool pasting;
    private string? pasteDelta;
    public int Pastes {get;private set;}
    private bool cutting,cutSuccess;
    private bool vectorAction;
    private WarpSession? warpReplay;
    private string? actionDelta;
    public int VectorActions {get;private set;}
    private string? cutDelta;
    public int Cuts {get;private set;}
    public int SmoothEdits {get;private set;}
    public int Samples {get;private set;}
    public int Contacts {get;private set;}
    private readonly System.Collections.Generic.List<InkPoint> tonePoints=new();
    private long toneId;
    private int toneSize;
    private ScreenTone? tone;
    private InkStyle toneInk;
    private bool toneDelta;
    private bool toneNonZero;
    private InkStyle? lassoFill,lassoBorder;
    private bool lassoErase,lassoDelta;
    private int lassoSize;
    private long lassoId;
    private readonly List<InkPoint> lassoTrace=new();
    public int Tones{get;private set;}
    public bool Ready=>previewGrid.Count==0&&selectionPoints.Count==0&&regionDelta==null&&tone==null&&!vectorAction && !cutting && !pasting && smoothing==0 &&!needOpen && erasePoints.Count==0 && !needLoad && !needLoaded && expectedHistory.Count==0 && refusal==0 && pendingLayerDelta==0 && nextLayer<0 && waitingTap==0 && fillOp==0 && Problem=="" && blank && (closed || snapshot) && op==0 && (Tones>0||VectorErases>0 || Strokes>0 || Fills>0 || Refusals>0 || PropertyChanges>0 || Undos+Redos>0 || Pastes>0 || Cuts>0);
    private bool snapshot,blank,closed,points,changed,started;
    private long next=1,op;
    private float x,y,r;
    private Tip tip;
    private string? rawHeldBrush;
    private int replacementLeft=-1;
    private StampPath? stamps;
    private RoundPenPath? roundPen;
    private AirbrushPath? airPath;
    private TextureBrushPath? texturePath;
    private bool sampledDensity,rollStroke,materialRoll;
    private readonly System.Collections.Generic.Dictionary<string,BrushMaterial> materials=new();
    private readonly byte[] packet=new byte[128*64];
    private void Require(bool ok,string reason)
    {
        if(!ok)throw new InvalidDataException(reason);
    }
    public void Read(string line)
    {
        if(Problem!="")return;
        try{
            using var doc=JsonDocument.Parse(line);
            Consume(doc.RootElement);
        }catch(InvalidDataException ex){Problem=ex.Message;}
        catch(Exception ex) when(ex is JsonException or FormatException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException or OverflowException){Problem="invalid_record";}
    }
    private void Consume(JsonElement row)
    {
        if(row.TryGetProperty("lost",out var loss))Require(loss.GetInt64()==0,"lost");
        string id=row.GetProperty("session").GetString()??"";
        Require(Guid.TryParseExact(id,"N",out _) && (Session=="" || id==Session),"session_boundary");
        Session=id;
        string kind=row.GetProperty("event").GetString()??"";
        long seq=row.GetProperty("seq").GetInt64();
        if(seq==0){
            Require(kind!="unfinished","unfinished");
            Require(kind is "recovery" or "previous_unfinished_check" or "stall_start" or "stall_pending" or "stall_pause" or "stall_end","unknown_record");
            return;
        }
        Require(!closed && seq==next && (seq==1)==(kind=="session"),"sequence");
        Require(row.GetProperty("v").GetInt32()==1,"version");
        long key=row.GetProperty("op").GetInt64(); 
        if(pendingVector.HasValue)Require(key==fillOp && (kind is "data_change" or "vector_fill_end"),"vector_fill_incomplete");
        if(kind=="points64"){
            int count=row.GetProperty("count").GetInt32();
            string payload=row.GetProperty("data").GetString()??"";
            Require(count is >=1 and <=128 && Convert.TryFromBase64String(payload,packet,out int bytes) && bytes==64*count,"packet");
            for(int i=0;i<count;i++){
                var b=packet.AsSpan(i*64,64);
                Require(BinaryPrimitives.ReadInt64LittleEndian(b)==next++,"point_sequence");
                int k=BinaryPrimitives.ReadInt32LittleEndian(b[16..]);
                Require(k is >=1 and <=9,"point_kind");
                if(k!=8)continue;
                Require(op!=0 && key==op && BinaryPrimitives.ReadInt32LittleEndian(b[60..])==Selected,"point_owner");
                if(replacementLeft>=0)Require(replacementLeft-->0,"hold_extra");
                Draw(BinaryPrimitives.ReadSingleLittleEndian(b[32..]),BinaryPrimitives.ReadSingleLittleEndian(b[36..]),BinaryPrimitives.ReadSingleLittleEndian(b[52..]),BinaryPrimitives.ReadSingleLittleEndian(b[40..]),BinaryPrimitives.ReadInt32LittleEndian(b[56..]),BinaryPrimitives.ReadSingleLittleEndian(b[44..]),BinaryPrimitives.ReadSingleLittleEndian(b[48..]));
            }
            return;
        }
        next++;
        string detail=row.GetProperty("detail").GetString()??"";
        if(kind is "frames" or "export_start" or "highlight"){
            foreach(var token in detail.Split(' '))if(token.StartsWith("lost="))Require(token=="lost=0","lost");
        }
        snapshot=kind=="export_start" && detail.StartsWith("current=True ");
        if(needOpen)Require(kind=="open","snapshot_open_missing");
        if(needLoad && nextLayer<0)Require(kind is "state" or "load","snapshot_load_missing");
        if(needLoaded){
            Require(key==opening && kind=="result" && detail==$"loaded reason=work_file revision={Canvas.Journal.Revision}","snapshot_result");
            needLoaded=false;
        }
        if(regionDelta!=null){
            Require(kind=="data_change"&&key==regionOp&&detail==regionDelta,"region_delta");
            regionDelta=null;return;
        }
        if(lassoFill!=null)Require(key==lassoId&&kind is "lasso_fill_points_v1" or "data_change" or "region_paint","lasso_interrupted");
        if(previewGrid.Count>0)Require(key==regionOp&&kind is "preview_grid_v1" or "preview_copy_v1" or "preview_copy_v2" or "transform_apply_v2","preview_incomplete");
        if(selectionPoints.Count>0)Require(key==regionOp&&kind is "select_points_v1" or "select_apply_v1" or "select_apply_v2" or "select_apply_v3" or "select_apply_v4","selection_incomplete");
        if(expectedHistory.Count!=0){
            var expected=expectedHistory.Dequeue();
            Require(key==historyOp && kind==expected.kind && detail==expected.detail,"history_mismatch");
            if(expectedHistory.Count==0){nextLayer=0;layerOperation=historyOp;}
            return;
        }
        if(erasePoints.Count>0 && !eraseEnded && (lineMode!=null || vectorDelta!=null || kind=="result"))
            Require(key==op && (kind is "data_change" or "erase_end_v1"),"erase_incomplete");
        if(eraseEnded){
            string outcome=lineMode!=null?(changed?"changed reason=line_erase":Blocked!=null?"rejected reason="+Blocked:"unchanged reason=line_no_hit"):
                (changed?"changed reason=stroke_data":"unchanged reason=eraser_no_delta");
            Require(kind=="result" && key==op && detail==outcome+" revision="+Canvas.Journal.Revision,"erase_result");
            VectorErases++;if(!changed)UnchangedErases++;
            eraseEnded=false;erasePoints.Clear();
            if(lineMode!=null){lineMode=null;op=0;changed=false;}
            else vectorCommitted=true;
            return;
        }
        if(refusal!=0){
            Require(kind=="result" && key==refusal && detail.StartsWith($"rejected reason={(Canvas.HasEffect?"effect_layer":Blocked)} revision=",StringComparison.Ordinal),"refusal_mismatch");
            Refusals++;refusal=0;
        }else if(kind=="result" && (detail.StartsWith("rejected reason=locked ") || detail.StartsWith("rejected reason=hidden ")))
            throw new InvalidDataException("unverified_refusal");
        if(pendingLayerDelta!=0)Require(kind=="data_change" && key==pendingLayerDelta,"missing_layer_change");
        if(nextLayer>=0 && pendingLayerDelta==0)Require(kind=="layer" && key==layerOperation,"missing_layer_row");
        if(kind=="data_change" && identified && pendingLayerDelta==0)
            Require(detail.Contains($" layer={Canvas.GroupId:N} "),"delta_target");
        if(smoothing!=0)Require(key==smoothing && kind==(smoothDelta==null?"smooth_end_v1":"data_change"),"smooth_incomplete");
        if(pasting)Require(kind==(pasteDelta==null?"paste_end_v1":"data_change"),"paste_incomplete");
        if(cutting)Require(kind==(cutSuccess && cutDelta!=null?"data_change":"cut_end_v1"),"cut_incomplete");
        if(vectorAction)Require(kind==(actionDelta==null?"vector_action_end_v1":"data_change"),"action_incomplete");
        switch(kind){
            case "brush_material_v1":{
                var m=BrushMaterial.Decode(detail);
                materials[m.Id]=m;break;
            }
            case "gradient_apply_v1":case "filter_apply_v1":case "frame_action_v1":case "comic_edit_v1":case "folder_copy_v1":case "preview_grid_v1":case "preview_copy_v1":case "preview_copy_v2":case "transform_apply_v2":case "select_points_v1":case "select_apply_v1":case "select_apply_v2":case "select_apply_v3":case "select_apply_v4":case "selection_paint_v1":case "raster_clip_v1":case "region_move_v1":case "raster_paste_v1":case "image_import_v1":
                ReplayRegion(kind,detail,key);break;
            case "comic_grid_v1":case "comic_grid_v2":{
                var a=detail.Split(' ');
                Require(a.Length==(kind=="comic_grid_v2"?11:10)&&key>0&&identified&&op==0&&fillOp==0&&layers.Count<100,"comic_target");
                int N(int i)=>int.Parse(a[i],CultureInfo.InvariantCulture);
                var comicId=Guid.ParseExact(a[0],"N");
                var grid=new ComicGrid(N(1),N(2),N(3),N(4),N(5),N(6),bool.Parse(a[7]),uint.Parse(a[8],CultureInfo.InvariantCulture),bool.Parse(a[9]));
                if(kind=="comic_grid_v2")grid=grid with{OutsideColor=uint.Parse(a[10],CultureInfo.InvariantCulture)|0xff000000};
                var page=grid.Create(Canvas.Width,Canvas.Height);
                Require(page!=null&&comicId!=Guid.Empty&&!layers.Exists(l=>l.GroupId==comicId),"comic_invalid");
                page!.GroupId=comicId;page.Journal=Canvas.Journal;page.FolderId=Canvas.IsFolder?Canvas.GroupId:Canvas.FolderId;
                LayerHistory.Change(layers,Canvas.Journal,()=>Selected,i=>{Selected=i;removed=null;},()=>{
                    int index=Selected+(Canvas.IsFolder?0:1);layers.Insert(index,page);if(index==Selected)Selected++;
                });
                pendingLayerDelta=layerOperation=key;nextLayer=0;PropertyChanges++;break;
            }
            case "text_start":break;
            case "background_change":throw new InvalidDataException("background_excluded");case "text_commit":
            case "text_move":throw new InvalidDataException("text_excluded");
            case "stack_filter_v1":{
                Require(key>0&&identified&&op==0&&fillOp==0&&Blocked==null,"stack_filter_target");
                var parts=detail.Split(' ',3);
                var spec=RasterFilter.Decode(parts[2].Split(' '));
                var old=Canvas;
                LayerHistory.Change(layers,old.Journal,()=>Selected,i=>{Selected=i;removed=null;},()=>{
                    if(parts[0]=="add"){
                        var next=new Paper(false,old.Width,old.Height){GroupId=Guid.ParseExact(parts[1],"N"),Name="調整レイヤー",FolderId=old.FolderId,StackFilter=spec,Journal=old.Journal};
                        layers.Insert(++Selected,next);
                    }else{
                        Require(parts[0]=="edit"&&parts[1]==old.GroupId.ToString("N")&&old.StackFilter!=null,"stack_filter_target");
                        var next=old.Duplicate();next.Name=old.Name;next.GroupId=old.GroupId;next.StackFilter=spec;next.Journal=old.Journal;
                        layers[Selected]=next;
                    }
                });
                pendingLayerDelta=layerOperation=key;nextLayer=0;PropertyChanges++;break;
            }
            case "effect_v1":{
                Require(key>0&&identified&&op==0&&fillOp==0&&Blocked==null&&!Canvas.IsVector&&Canvas.Frame==null&&Canvas.Caption==null,"effect_target");
                var src=Canvas;
                var next=detail.StartsWith("filter ",StringComparison.Ordinal)?
                    src.AdjustFilter(RasterFilter.Decode(detail[7..].Split(' ')),null,default):src.ModifyEffect(detail);
                Require(next!=src,"effect_unchanged");
                next.Journal=src.Journal;
                LayerHistory.Change(layers,src.Journal,()=>Selected,i=>{Selected=i;removed=null;},()=>layers[Selected]=next);
                pendingLayerDelta=layerOperation=key;nextLayer=0;PropertyChanges++;break;
            }
            case "structure_v1":{
                var a=detail.Split(' ');
                Require(key>0 && identified && op==0 && fillOp==0 && waitingTap==0 && a.Length==5 &&
                    a[1]==Selected.ToString(CultureInfo.InvariantCulture) && a[2]==Canvas.GroupId.ToString("N"),"structure_target");
                LayerHistory.Change(layers,Canvas.Journal,()=>Selected,i=>{Selected=i;removed=null;},()=>
                    Selected=LayerConversion.Structure(layers,Selected,a[0],int.Parse(a[3],CultureInfo.InvariantCulture),Guid.ParseExact(a[4],"N"),ref removed));
                pendingLayerDelta=layerOperation=key;nextLayer=0;PropertyChanges++;break;
            }
            case "convert_layer_v1":{
                var fields=detail.Split(' ');
                Require(key>0 && identified && op==0 && fillOp==0 && waitingTap==0 && fields.Length==4 &&
                    fields[0]==Selected.ToString(CultureInfo.InvariantCulture) && fields[1]==Canvas.GroupId.ToString("N"),"conversion_target");
                bool merge=bool.Parse(fields[2]);
                Guid convertedId=Guid.ParseExact(fields[3],"N");
                Require(convertedId!=Guid.Empty && !layers.Exists(l=>l.GroupId==convertedId) && LayerConversion.Reject(layers,Selected,merge)==null,"conversion_invalid");
                LayerHistory.Change(layers,Canvas.Journal,()=>Selected,i=>{Selected=i;removed=null;},()=>
                    Selected=LayerConversion.Apply(layers,Selected,merge,convertedId));
                pendingLayerDelta=layerOperation=key;nextLayer=0;PropertyChanges++;break;
            }
            case "canvas_transform_v1":{
                Require(key>0 && identified && op==0 && fillOp==0 && waitingTap==0,"canvas_transform_target");
                var operation=(CanvasTransform)int.Parse(detail,CultureInfo.InvariantCulture);
                Require(Enum.IsDefined(operation),"canvas_transform_mode");
                var h=Canvas.Journal;
                LayerHistory.Change(layers,h,()=>Selected,i=>{Selected=i;removed=null;},()=>{
                    var transformed=new System.Collections.Generic.List<Paper>();
                    foreach(var layer in layers){var copy=layer.TransformCanvas(operation);copy.Journal=h;transformed.Add(copy);}
                    layers.Clear();layers.AddRange(transformed);
                });
                pendingLayerDelta=layerOperation=key;nextLayer=0;PropertyChanges++;break;
            }
            case "warp_session_v1":{
                Require(Canvas.IsVector && Blocked==null,"warp_target");
                var targets=new System.Collections.Generic.List<(int,int)>();
                foreach(var pair in detail.Split(',',StringSplitOptions.RemoveEmptyEntries)){
                    var p=pair.Split(':');Require(p.Length==2,"warp_pair");
                    int i=int.Parse(p[0]),j=int.Parse(p[1]);
                    Require(i>=0 && i<Canvas.Shapes.Count && j>=-1 && j<Canvas.Shapes[i].Points.Count,"warp_index");targets.Add((i,j));
                }
                warpReplay=new WarpSession(Canvas,targets);break;
            }
            case "warp_apply_v1":{
                Require(warpReplay!=null && warpReplay.Matches(Canvas),"warp_session");
                var a=detail.Split(' ');Require(a.Length==7,"warp_format");
                float F(int i)=>float.Parse(a[i],CultureInfo.InvariantCulture);
                var mode=(LiquifyMode)int.Parse(a[6]);Require(Enum.IsDefined(mode),"warp_mode");
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>actionDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{warpReplay!.Apply(Canvas,new(F(0),F(1)),new(F(2),F(3)),F(4),F(5),mode);}
                finally{h.Changed-=Observe;}
                vectorAction=true;break;
            }
            case "mesh_apply_v1":{
                Require(Canvas.IsVector && Blocked==null,"mesh_target");
                var a=detail.Split(' ');Require(a.Length==2,"mesh_format");
                var values=a[0].Split(',');Require(values.Length==8,"mesh_coords");
                float F(int i)=>float.Parse(values[i],CultureInfo.InvariantCulture);
                var targets=new System.Collections.Generic.List<(int,int)>();
                foreach(var index in a[1].Split(',',StringSplitOptions.RemoveEmptyEntries)){
                    int i=int.Parse(index);Require(i>=0 && i<Canvas.Shapes.Count,"mesh_index");targets.Add((i,-1));
                }
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>actionDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{Canvas.MeshWarp(targets,new(F(0),F(1)),new(F(2),F(3)),new(F(4),F(5)),new(F(6),F(7)));}
                finally{h.Changed-=Observe;}
                vectorAction=true;break;
            }
            case "bezier_command_v1":{
                Require(blank && Canvas.IsVector && Blocked==null,"bezier_command_target");
                var a=detail.Split(' ');
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>actionDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{
                    if(a[0]=="join" && a.Length==4)Canvas.JoinBeziers(int.Parse(a[1]),int.Parse(a[2]),float.Parse(a[3],CultureInfo.InvariantCulture));
                    else if(a[0]=="fill" && a.Length==5)Canvas.FillBezier(int.Parse(a[1]),uint.Parse(a[2]),byte.Parse(a[3]),Guid.Parse(a[4]));
                    else if(a[0]=="trim" && a.Length==4)Canvas.TrimBezier(int.Parse(a[1]),int.Parse(a[2]),int.Parse(a[3]));
                    else if(a[0]=="order" && a.Length==3)Canvas.OrderShape(int.Parse(a[1]),bool.Parse(a[2]));
                    else if(a[0]=="style" && a.Length==6){
                        var targets=new System.Collections.Generic.List<(int,int)>();
                        foreach(var index in a[5].Split(',',StringSplitOptions.RemoveEmptyEntries))targets.Add((int.Parse(index),-1));
                        var brush=(Tip)int.Parse(a[4]);Require(brush!=Tip.Eraser && Enum.IsDefined(brush),"brush_tip");
                        Canvas.Restyle(targets,uint.Parse(a[1]),float.Parse(a[2],CultureInfo.InvariantCulture),byte.Parse(a[3]),brush);
                    }
                    else throw new InvalidDataException("bezier_command_format");
                }finally{h.Changed-=Observe;}
                vectorAction=true;break;
            }
            case "bezier_fit_apply_v1":{
                Require(Canvas.IsVector && Blocked==null,"fit_target");
                var a=detail.Split(' ');Require(a.Length==2,"fit_format");
                int index=int.Parse(a[0],CultureInfo.InvariantCulture);
                float tolerance=float.Parse(a[1],CultureInfo.InvariantCulture);
                Require(index>=0 && index<Canvas.Shapes.Count && tolerance>=.1f && tolerance<=100,"fit_index");
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>actionDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{Canvas.ConvertBezier(index,tolerance);}
                finally{h.Changed-=Observe;}
                vectorAction=true;break;
            }
            case "bezier_cancel_v1":break;
            case "bezier_apply_v1":{
                Require(blank && op==0 && fillOp==0 && Canvas.IsVector && Blocked==null,"bezier_target");
                var a=detail.Split(' ');Require(a.Length==4,"bezier_format");
                int index=int.Parse(a[0]);
                Require(index==-1 || (index>=0 && index<Canvas.Shapes.Count && !Canvas.Shapes[index].IsFill),"bezier_index");
                var nodes=ClipboardTrace.DecodeNodes(a[3]);Require(nodes.Length>=2,"bezier_nodes");
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>actionDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{Canvas.SetBezier(index,nodes,bool.Parse(a[1]),Guid.Parse(a[2]));}
                finally{h.Changed-=Observe;}
                vectorAction=true;break;
            }
            case "redraw_cancel_v1":break;
            case "redraw_apply_v1":{
                Require(blank && op==0 && fillOp==0 && Canvas.IsVector && Blocked==null,"redraw_target");
                var a=detail.Split(' ');Require(a.Length==2,"redraw_format");
                int index=int.Parse(a[0]);
                Require(index>=0 && index<Canvas.Shapes.Count && !Canvas.Shapes[index].IsFill,"redraw_index");
                var points=ClipboardTrace.DecodePoints(a[1]);Require(points.Length>0,"redraw_points");
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>actionDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{Canvas.RedrawShape(index,points);}
                finally{h.Changed-=Observe;}
                vectorAction=true;break;
            }
            case "vector_action_v1":{
                Require(blank && op==0 && fillOp==0 && Canvas.IsVector && Blocked==null,"action_target");
                var a=detail.Split(' ');Require(a.Length==4,"action_format");
                var targets=new System.Collections.Generic.List<(int,int)>();
                foreach(var pair in a[3].Split(',',StringSplitOptions.RemoveEmptyEntries)){
                    var p=pair.Split(':');Require(p.Length==2,"action_pair");targets.Add((int.Parse(p[0]),int.Parse(p[1])));
                }
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>actionDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{
                    if(a[0]=="recolor")Canvas.RecolorFills(targets,uint.Parse(a[1]),byte.Parse(a[2]));
                    else if(a[0]=="reverse")Canvas.ReverseShapes(targets);
                    else throw new InvalidDataException("unknown_vector_action");
                }finally{h.Changed-=Observe;}
                vectorAction=true;break;
            }
            case "data_change" when vectorAction:
                Require(detail==actionDelta,"action_history");actionDelta=null;break;
            case "vector_action_end_v1":
                Require(vectorAction && detail==VectorFillTrace.Geometry(Canvas,true),"action_geometry");
                vectorAction=false;VectorActions++;break;
            case "cut_apply_v1":{
                Require(blank && op==0 && fillOp==0 && Canvas.IsVector && Blocked==null,"cut_target");
                var a=detail.Split(' ');
                Require(a.Length==2,"cut_format");
                var selection=new System.Collections.Generic.HashSet<(int,int)>();
                foreach(var pair in a[1].Split(',',StringSplitOptions.RemoveEmptyEntries)){
                    var parts=pair.Split(':');Require(parts.Length==2 && selection.Add((int.Parse(parts[0]),int.Parse(parts[1]))),"cut_pair");
                }
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>cutDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{cutSuccess=Canvas.TryCutShapes(selection,out _,ClipboardTrace.Allocator(Guid.Parse(a[0])));}
                finally{h.Changed-=Observe;}
                Require(cutSuccess==(cutDelta!=null),"cut_change");
                cutting=true;break;
            }
            case "data_change" when cutting:
                Require(detail==cutDelta,"cut_history");cutDelta=null;break;
            case "cut_end_v1":
                Require(cutting && detail==(cutSuccess?"true ":"false ")+VectorFillTrace.Geometry(Canvas,true),"cut_geometry");
                cutting=false;Cuts++;break;
            case "paste_apply_v1":{
                Require(blank && op==0 && fillOp==0 && Canvas.IsVector && Blocked==null,"paste_target");
                var a=detail.Split(' ');
                Require(a.Length==2,"paste_format");
                var source=ClipboardTrace.Decode(a[0]);
                var ids=new System.Collections.Generic.Queue<Guid>();
                foreach(var shapeId in a[1].Split(','))ids.Enqueue(Guid.Parse(shapeId));
                Require(source.Count>0 && source.Count==ids.Count,"paste_ids");
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>pasteDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{Canvas.PasteShapes(source,20,20,()=>ids.Dequeue());}
                finally{h.Changed-=Observe;}
                Require(ids.Count==0 && pasteDelta!=null,"paste_change");
                pasting=true;break;
            }
            case "data_change" when pasting:
                Require(detail==pasteDelta,"paste_history");pasteDelta=null;break;
            case "paste_end_v1":
                Require(pasting && detail==VectorFillTrace.Geometry(Canvas,true),"paste_geometry");
                pasting=false;Pastes++;break;
            case "smooth_cancel":cancelledSmooth=key;break;
            case "smooth_apply_v1":{
                var a=detail.Split(' ');
                Require(key>0 && key!=cancelledSmooth && blank && op==0 && fillOp==0 && Canvas.IsVector && Blocked==null &&
                    a.Length==4 && a[0]==Selected.ToString(CultureInfo.InvariantCulture),"smooth_target");
                float strength=float.Parse(a[1],CultureInfo.InvariantCulture);
                Require(strength>=0 && strength<=1,"smooth_strength");
                var targets=new System.Collections.Generic.HashSet<(int,int)>();
                foreach(var pair in a[3].Split(',',StringSplitOptions.RemoveEmptyEntries)){
                    var parts=pair.Split(':');
                    Require(parts.Length==2,"smooth_pair");
                    int i=int.Parse(parts[0]),j=int.Parse(parts[1]);
                    Require(i>=0 && i<Canvas.Shapes.Count && j>=-1 && j<Canvas.Shapes[i].Points.Count && targets.Add((i,j)),"smooth_index");
                }
                var h=Canvas.Journal;
                void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>smoothDelta=LayerHistory.Delta(h,layer,info,direction);
                h.Changed+=Observe;
                try{Canvas.SmoothLines(targets,strength,bool.Parse(a[2]));}
                finally{h.Changed-=Observe;}
                smoothing=key;break;
            }
            case "data_change" when smoothing!=0:
                Require(detail==smoothDelta,"smooth_history");smoothDelta=null;break;
            case "smooth_end_v1":
                Require(smoothing!=0 && detail==VectorFillTrace.Geometry(Canvas,true),"smooth_geometry");
                smoothing=0;SmoothEdits++;break;
            case "contact_set_v1":{
                var a=detail.Split(' ');
                Require(a.Length==4 && Canvas.IsVector && a[0]==Selected.ToString(CultureInfo.InvariantCulture),"contact_target");
                var seeds=new System.Collections.Generic.HashSet<int>();
                foreach(var value in a[2].Split(',')){
                    int i=int.Parse(value);Require(i>=0 && i<Canvas.Shapes.Count && seeds.Add(i),"contact_seed");
                }
                var result=new System.Collections.Generic.List<int>(ConnectedSelection.Expand(Canvas.Shapes,seeds,float.Parse(a[1],CultureInfo.InvariantCulture)));
                result.Sort();Require(string.Join(",",result)==a[3],"contact_result");Contacts++;break;
            }
            case "color_pick_v1":{
                var a=detail.Split(' ');
                Require(a.Length==4 && a[0].StartsWith("x=") && a[1].StartsWith("y="),"sample_format");
                int sx=int.Parse(a[0][2..]),sy=int.Parse(a[1][2..]);
                Require(sx>=0 && sy>=0 && sx<Canvas.Width && sy<Canvas.Height,"sample_position");
                uint color=0;
                color=Paper.SampleStack(layers,sx,sy);
                Require(a[2]==$"color={color:X8}","sample_color");Samples++;break;
            }
            case "history_v1":ReplayHistory(detail,key);break;
            case "undo":case "redo":case "history_after":throw new InvalidDataException("missing_history_start");
            case "replay_base":
                Require(!blank,"duplicate_base");
                if(detail.StartsWith("mmp_v1 ",StringComparison.Ordinal))RestoreBase(detail);
                else if(detail.StartsWith("blank_",StringComparison.Ordinal) && detail.Contains('x')){
                    var dims=detail[6..].Split('x');
                    Require(dims.Length==2 && int.TryParse(dims[0],out _) && int.TryParse(dims[1],out _),"canvas_size");
                    int w=int.Parse(dims[0]),h=int.Parse(dims[1]);
                    Require(w>0 && h>0 && w<=Paper.Limit && h<=Paper.Limit,"canvas_size");
                    layers[0]=new Paper(false,w,h);
                }else Require(detail=="blank_5000",detail is "unsupported_layers" or "legacy_format"?detail:"snapshot_required");
                blank=true;break;
            case "open":
                Require(needOpen && key>0,"unexpected_open");
                opening=layerOperation=key;nextLayer=0;needOpen=false;needLoad=true;break;
            case "load":
                Require(needLoad && key==opening,"unexpected_load");needLoad=false;needLoaded=true;break;
            case "vector_props_v1":case "raster_props_v1":
                Require(Canvas.IsVector==(kind=="vector_props_v1"),"property_type");LayerProperties(detail,key);break;
            case "vector_block_v1":case "raster_block_v1":
                Require(Canvas.IsVector==(kind=="vector_block_v1"),"block_type");
                Require(key>0 && identified && (Blocked!=null||Canvas.HasEffect) && op==0 && fillOp==0 && detail==$"{Selected} {Canvas.GroupId:N}","refusal_target");
                refusal=key;break;
            case "vector_layer_v1":case "raster_layer_v1":LayerAction(detail,key,kind=="vector_layer_v1");break;
            case "data_change" when pendingLayerDelta!=0:
                Require(detail.Contains(" direction=edit kind=layers layer=work "),"layer_change");
                pendingLayerDelta=0;break;
            case "layer" when identified:LayerRow(detail);break;
            case "finger_erase_cancel_v1":
                Require(key==op&&started&&!changed,"finger_erase_cancel");
                if(Canvas.IsVector){Require(erasePoints.Count>0,"finger_erase_vector");erasePoints.Clear();}
                else Canvas.RewindLiveRaster();
                rawHeldBrush=null;op=0;started=points=changed=false;replacementLeft=-1;
                break;
            case "brush_erase_v1":case "line_erase_v1":case "brush_erase_mode_v2":case "brush_erase_center_v3":
                bool line=kind=="line_erase_v1";
                Require(blank && Canvas.IsVector && key>0 && !started && fillOp==0 && erasePoints.Count==0 &&
                    (line?op==0:op==key && Blocked==null),"erase_origin");
                var args=detail.Split(' ');
                var inv=CultureInfo.InvariantCulture;
                bool brushMode=kind is "brush_erase_mode_v2" or "brush_erase_center_v3";
                centerIntersection=kind=="brush_erase_center_v3";
                Require(args.Length==(line||brushMode?6:5) && args[0]==Selected.ToString(inv) && args[1]==Canvas.GroupId.ToString("N"),"erase_target");
                float ex=float.Parse(args[2],inv),ey=float.Parse(args[3],inv),radius=float.Parse(args[4],inv);
                Require(Math.Abs(ex)<=20000 && Math.Abs(ey)<=20000 && radius>0 && radius<=2500,"erase_position");
                erasePoints.Add(new(ex,ey,radius,1));
                brushLineMode=null;
                preserveEraseSamples=brushMode;
                if(brushMode){
                    int mode=int.Parse(args[5],inv);Require(mode is >=0 and <=2,"erase_mode");
                    Require(!centerIntersection||mode==1,"erase_center_mode");
                    brushLineMode=mode==1?LineEraseMode.ToIntersection:mode==2?LineEraseMode.Stroke:null;
                    started=points=true;
                }else if(line){
                    int mode=int.Parse(args[5],inv);Require(mode is >=0 and <=2,"erase_mode");
                    lineMode=(LineEraseMode)mode;op=key;
                }else started=points=true;
                break;
            case "data_change" when erasePoints.Count>0:
                Require(key==op && vectorDelta==null,"erase_delta");vectorDelta=detail;break;
            case "erase_end_v1":
                Require(key==op && erasePoints.Count>0,"erase_end");
                FinishVectorEdit(detail,true);eraseEnded=true;break;
            case "lasso_fill_v1":{
                var f=detail.Split(' ');
                Require(f.Length==8&&key>0&&blank&&Blocked==null&&!Canvas.IsVector&&lassoFill==null&&op==0,"lasso_origin");
                var culture=CultureInfo.InvariantCulture;
                Require(int.Parse(f[0],culture)==Selected,"lasso_target");
                byte opacity=byte.Parse(f[2],culture);float width=float.Parse(f[6],culture);
                lassoSize=int.Parse(f[7],culture);
                Require(lassoSize is >=3 and <=1000000&&float.IsFinite(width)&&width>0&&width<=15000,"lasso_size");
                lassoFill=new(uint.Parse(f[1],culture),opacity,Tip.Round,width,0);
                lassoErase=bool.Parse(f[3]);lassoBorder=bool.Parse(f[4])?new InkStyle(uint.Parse(f[5],culture),opacity,Tip.Round,width,0):null;
                lassoId=key;lassoDelta=false;lassoTrace.Clear();break;
            }
            case "lasso_fill_points_v1":{
                Require(lassoFill!=null&&key==lassoId&&detail.Length<=684,"lasso_packet");
                var packet=Convert.FromBase64String(detail);
                Require(packet.Length==Math.Min(64,lassoSize-lassoTrace.Count)*8&&packet.Length>0,"lasso_length");
                for(int i=0;i<packet.Length;i+=8){
                    float x=BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(i)),y=BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(i+4));
                    Require(Math.Abs(x)<=100000&&Math.Abs(y)<=100000,"lasso_coordinate");
                    lassoTrace.Add(new(x,y,1,1));
                }
                break;
            }
            case "data_change" when lassoFill!=null:
                Require(key==lassoId&&!lassoDelta&&detail.Contains("kind=raster ")&&detail.Contains("direction=edit "),"lasso_delta");
                lassoDelta=true;break;
            case "region_paint" when lassoFill!=null:{
                Require(key==lassoId&&lassoTrace.Count==lassoSize,"lasso_incomplete");
                int painted=Canvas.RegionPaint(lassoFill.Value,lassoErase,lassoTrace,border:lassoBorder,nonZero:true);
                Require(detail.StartsWith($"action=lasso changed={painted} ",StringComparison.Ordinal)&&lassoDelta==(painted>0),"lasso_result");
                lassoFill=lassoBorder=null;lassoTrace.Clear();Strokes++;break;
            }
            case "tone_v1":case "tone_v2":{
                toneNonZero=kind=="tone_v2";
                Require(tone==null&&blank&&Blocked==null&&!Canvas.IsVector&&op==0&&fillOp==0&&key>0,"tone_origin");
                var fields=detail.Split(' ');
                Require(fields.Length==7,"tone_format");
                int ReadInt(int i)=>int.Parse(fields[i],CultureInfo.InvariantCulture);
                int shape=ReadInt(1),count=ReadInt(2),density=ReadInt(3);
                toneSize=ReadInt(6);
                Require(ReadInt(0)==Selected&&shape is >=0 and <6&&count is >=1 and <=1000&&density is >=0 and <=100&&toneSize is >=3 and <=1000000,"tone_range");
                tone=new ScreenTone(Canvas.Width,Canvas.Height,count,density,shape);
                toneInk=new(uint.Parse(fields[4],CultureInfo.InvariantCulture),byte.Parse(fields[5],CultureInfo.InvariantCulture),Tip.Round,1,0);
                toneId=key;toneDelta=false;tonePoints.Clear();break;
            }
            case "tone_points":{
                Require(tone!=null&&key==toneId&&detail.Length<=684,"tone_packet");
                var bytes=Convert.FromBase64String(detail);
                Require(bytes.Length==Math.Min(64,toneSize-tonePoints.Count)*8&&bytes.Length>0,"tone_length");
                for(int i=0;i<bytes.Length;i+=8){
                    float tx=BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i)),ty=BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i+4));
                    Require(Math.Abs(tx)<=100000&&Math.Abs(ty)<=100000,"tone_coordinate");
                    tonePoints.Add(new(tx,ty,1,1));
                }
                break;
            }
            case "data_change" when tone!=null:
                Require(key==toneId&&!toneDelta&&detail.Contains("kind=raster ")&&detail.Contains("direction=edit "),"tone_delta");toneDelta=true;break;
            case "region_paint" when tone!=null:{
                Require(key==toneId&&tonePoints.Count==toneSize,"tone_incomplete");
                int painted=Canvas.RegionPaint(toneInk,polygon:tonePoints,tone:tone,nonZero:toneNonZero);
                Require(detail.StartsWith($"action=tone changed={painted} ",StringComparison.Ordinal)&&toneDelta==(painted>0),"tone_result");
                tone=null;tonePoints.Clear();Tones++;break;
            }
            case "stroke_start":
                Require(blank && Blocked==null && !Canvas.HasEffect && op==0 && fillOp==0 && key>0,"stroke_origin");op=key;break;
            case "vector_commit_v1":
                Require(Canvas.IsVector && key==op && started && points && !vectorCommitted && erasePoints.Count==0,"vector_commit");
                CommitVector(detail);break;
            case "vector_v1":case "raster_v1":
                Require(Canvas.IsVector==(kind=="vector_v1"),"stroke_type");
                if(kind=="raster_v1"){
                    Canvas.BrushBlend="default";Canvas.BrushAntialias=false;replayMix=default;
                    if(detail.LastIndexOf(" detail1:",StringComparison.Ordinal) is int at&&at>=0){
                        var opts=detail[(at+9)..].Split(':');
                        Require((opts.Length==2||opts.Length==8||opts.Length==9&&opts[8] is ("sample2" or "sample3"))&&Array.IndexOf(new[]{"default","source-over","multiply","screen","lighter","max-alpha"},opts[0])>=0&&bool.TryParse(opts[1],out _),"brush_detail");
                        Canvas.BrushBlend=opts[0];Canvas.BrushAntialias=bool.Parse(opts[1]);
                        if(opts.Length>=8){snapshotWater=opts.Length==9&&opts[8]=="sample3";var mixCulture=CultureInfo.InvariantCulture;
                            replayMix=new(int.Parse(opts[2],mixCulture),float.Parse(opts[3],mixCulture),float.Parse(opts[4],mixCulture),float.Parse(opts[5],mixCulture),float.Parse(opts[6],mixCulture),bool.Parse(opts[7]),opts.Length==9);
                            Require(replayMix.Valid,"water_mix");}
                        detail=detail[..at];
                    }
                }
                Require(op!=0 && key==op && !started,"start");rawHeldBrush=kind=="raster_v1"?detail:null;Begin(detail);break;
            case "hold_replace_v1":{
                var tokens=detail.Split(' ');
                Require(key==op&&started&&points&&!changed&&rawHeldBrush!=null&&replacementLeft<0&&tokens.Length==4&&airPath==null,"hold_target");
                var brush=rawHeldBrush!.Split(' ');brush[2]=tokens[1];brush[3]=tokens[2];
                replacementLeft=int.Parse(tokens[3],CultureInfo.InvariantCulture);
                Require(replacementLeft is >0 and <=1000000,"hold_size");
                Canvas.RewindLiveRaster();points=false;Begin(string.Join(' ',brush),true);break;
            }
            case "tap_wait":
                Require(key>0 && waitingTap==0,"tap_overlap");
                waitingTap=key;analysisStarted=decided=false;break;
            case "analysis_start":
                Require(key==waitingTap && key!=0 && detail==(Canvas.IsVector?"vector":"raster") && !analysisStarted,"analysis_origin");
                analysisStarted=true;break;
            case "tap_decision":
                Require(key==waitingTap && key!=0 && !decided && detail==(analysisStarted?"speculative":"direct"),"tap_route");
                decided=true;break;
            case "tap_cancel":case "analysis_cancel":
                if(waitingTap==key)waitingTap=0;
                break;
            case "result" when key==waitingTap && key!=0 && !applied && detail.StartsWith("rejected "):
                waitingTap=0;break;
            case "bucket_start":
                Require(detail==(Canvas.IsVector?"vector":"raster") && blank && op==0 && fillOp==0 && key>0,"bucket_origin");
                fillOp=key;break;
            case "vector_fill_v1":
                Require(blank && Canvas.IsVector && Blocked==null && op==0 && !applied && key>0 &&
                    (fillOp==0 || key==fillOp) && pendingVector==null,"vector_fill_owner");
                PrepareVectorFill(detail,key);
                fillOp=key;break;
            case "data_change" when pendingVector.HasValue:
                Require(key==fillOp && vectorDelta==null,"vector_delta");
                vectorDelta=detail;break;
            case "vector_fill_end":
                Require(pendingVector.HasValue && key==fillOp,"vector_fill_end");
                FinishVectorEdit(detail);applied=true;break;
            case "fill_v1":case "fill_v2":case "fill_v3":case "fill_v4":
                Require(blank && Blocked==null && op==0 && !applied && key>0 && (fillOp==0 || key==fillOp),"fill_owner");
                ReplayFill(detail,key,kind!="fill_v1",kind is "fill_v3" or "fill_v4",kind=="fill_v4");fillOp=key;applied=true;break;
            case "result" when fillOp!=0 && key==fillOp:
                string expected=(fillChanged?"changed":"unchanged")+" reason="+(Canvas.IsVector?vectorOutcome+" area=":Canvas.FillOutcome+" pixels=")+fillCount+" ";
                Require(applied && !fillResult && changed==fillChanged && detail.StartsWith(expected,StringComparison.Ordinal),"fill_result_mismatch");
                fillResult=true;break;
            case "bucket_ready":
                Require(fillResult && fillOp==key && detail.StartsWith($"pixels={fillCount} ",StringComparison.Ordinal),"fill_ready_mismatch");
                if(Canvas.IsVector){
                    Require(detail=="pixels="+fillCount+" mode=vector-face","vector_mode");
                    VectorFills++;
                }
                if(!fillChanged)UnchangedFills++;
                Fills++;fillOp=0;applied=fillResult=changed=fillChanged=false;break;
            case "data_change" when applied:
                Require(key==fillOp && !changed && !fillResult && detail.Contains("direction=edit kind=raster "),"fill_delta");
                changed=true;break;
            case "data_change":
                Require(started && op==key && !changed && !vectorCommitted && detail.Contains(Canvas.IsVector?"kind=vector ":"kind=raster ") && detail.Contains("direction=edit "),"unsupported_change");
                changed=true;break;
            case "finish":
                Require(started && key==op && points&&replacementLeft<=0,"incomplete_stroke");replacementLeft=-1;rawHeldBrush=null;
                if(Canvas.IsVector){
                    Require(vectorCommitted,"missing_vector_commit");
                    VectorStrokes++;vectorCommitted=false;
                }else{
                    long rev=Canvas.Journal.Revision;
                    roundPen?.FinishDot();roundPen=null;airPath?.Finish();airPath=null;texturePath?.Finish();texturePath=null;Canvas.End();Canvas.BrushBlend="default";Canvas.BrushAntialias=false;replayMix=default;
                    Require((rev!=Canvas.Journal.Revision)==changed,"result_mismatch");
                }
                Strokes++;op=0;started=points=changed=false;break;
            case "error":
                throw new InvalidDataException("unsupported_"+kind);
            case "close":closed=true;break;
        }
    }
    private void RestoreBase(string detail)
    {
        var a=detail.Split(' ');
        Require(a.Length==5 && ReplayBase.Valid(a[1]),"snapshot_id");
        long revision=long.Parse(a[2],CultureInfo.InvariantCulture);
        Require(revision>=0 && archive!=null,"snapshot_required");
        var work=ReplayBase.Load(archive!,a[1]);
        Require(archive!.GetEntry(ReplayBase.Entry(a[1]))!.Length==long.Parse(a[3],CultureInfo.InvariantCulture),"snapshot_length");
        Require(work.layers.Count>0 && work.selected>=0 && work.selected<work.layers.Count,"snapshot_layers");
        var ids=new System.Collections.Generic.HashSet<Guid>();
        var history=new WorkHistory(revision);
        foreach(var layer in work.layers){
            Require((!layer.IsFolder || (!layer.IsVector && layer.FolderId==null)) &&
                ids.Add(layer.GroupId),"unsupported_layers");
            layer.Journal=history;
        }
        layers.Clear();layers.AddRange(work.layers);Selected=work.selected;
        identified=needOpen=true;
    }
    private void ReplayHistory(string detail,long key)
    {
        Require(identified && key>0 && op==0 && fillOp==0 && waitingTap==0,"history_origin");
        var h=Canvas.Journal;
        bool forward=detail.StartsWith("redo ",StringComparison.Ordinal);
        string command=forward?"redo":"undo";
        Require(detail==command+" "+LayerHistory.State(h,Selected,Canvas),"history_before");
        historyOp=key;
        void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>
            expectedHistory.Enqueue(("data_change",LayerHistory.Delta(h,layer,info,direction)));
        h.Changed+=Observe;
        Paper? target;
        try{target=h.Travel(forward);}
        finally{h.Changed-=Observe;}
        if(target!=null){
            int index=layers.IndexOf(target);
            Require(index>=0,"history_target");
            Selected=index;
        }
        string result=h.TravelResult;
        string outcome=result switch{"empty"=>"unchanged","hidden" or "locked"=>"rejected",_=>"changed"};
        expectedHistory.Enqueue((command,result));
        expectedHistory.Enqueue(("result",$"{outcome} reason=history_{result} revision={h.Revision}"));
        expectedHistory.Enqueue(("history_after",LayerHistory.State(h,Selected,Canvas)));
        if(forward)Redos++;else Undos++;
        if(result=="empty")EmptyHistory++;
    }
    private void LayerAction(string detail,long key,bool vector)
    {
        var a=detail.Split(' ');
        Require(blank && op==0 && fillOp==0 && waitingTap==0 && a.Length==5,"layer_busy");
        int from=int.Parse(a[1],CultureInfo.InvariantCulture),to=int.Parse(a[2],CultureInfo.InvariantCulture);
        int count=int.Parse(a[3],CultureInfo.InvariantCulture);
        Require(from==Selected && Guid.TryParseExact(a[4],"N",out _) && to>=0 && to<count,"layer_origin");
        var id=Guid.ParseExact(a[4],"N");
        if(a[0]=="base"){
            Require(!vector && !identified && layers.Count==1 && count==1 && to==0 && Strokes==0 && Fills==0,"layer_base");
            Canvas.GroupId=id;identified=true;return;
        }
        Require(key>0 && identified,"layer_operation");
        if(a[0]=="add"){
            Require(to==from+1 && count==layers.Count+1 && !layers.Exists(p=>p.GroupId==id),"layer_add");
            LayerHistory.Change(layers,Canvas.Journal,()=>Selected,i=>{Selected=i;removed=null;},()=>{
                layers.Insert(to,new Paper(vector,Canvas.Width,Canvas.Height){GroupId=id,Journal=Canvas.Journal});
                Selected=to;
            });
            pendingLayerDelta=key;
        }else if(a[0]=="clear"){
            Require(from==to && count==layers.Count && Canvas.GroupId==id && Canvas.IsVector==vector && !Canvas.Locked && !Canvas.IsFolder,"layer_clear");
            LayerHistory.Change(layers,Canvas.Journal,()=>Selected,i=>{Selected=i;removed=null;},
                ()=>layers[to]=LayerHistory.EmptyLayer(layers[to]));
            pendingLayerDelta=key;
        }else Require(a[0]=="select" && count==layers.Count && layers[to].IsVector==vector && layers[to].GroupId==id,"layer_selection");
        Selected=to;layerOperation=key;nextLayer=0;
    }
    private void LayerProperties(string detail,long key)
    {
        var a=detail.Split(' ');
        Require(key>0 && identified && op==0 && fillOp==0 && waitingTap==0 && a.Length==8 &&
            a[0]==Selected.ToString(CultureInfo.InvariantCulture) && a[1]==Canvas.GroupId.ToString("N"),"property_target");
        Require(bool.Parse(a[2])==Canvas.Visible && bool.Parse(a[3])==Canvas.Locked &&
            float.Parse(a[4],CultureInfo.InvariantCulture)==Canvas.LayerOpacity,"property_origin");
        bool visible=bool.Parse(a[5]),locked=bool.Parse(a[6]);
        float opacity=float.Parse(a[7],CultureInfo.InvariantCulture);
        int changes=(visible!=Canvas.Visible?1:0)+(locked!=Canvas.Locked?1:0)+(opacity!=Canvas.LayerOpacity?1:0);
        Require(opacity is >=0 and <=1 && changes==1,"property_value");
        LayerHistory.Change(layers,Canvas.Journal,()=>Selected,i=>{Selected=i;removed=null;},()=>{
            Canvas.Visible=visible;Canvas.Locked=locked;Canvas.LayerOpacity=opacity;
        });
        pendingLayerDelta=layerOperation=key;nextLayer=0;PropertyChanges++;
    }
    private void LayerRow(string detail)
    {
        var fields=detail.Split(' ');
        Require(fields.Length is >=10 and <=12 && fields[0].StartsWith("index="),"layer_fields");
        int i=int.Parse(fields[0][6..],CultureInfo.InvariantCulture);
        Require(i>=0 && i<layers.Count && (nextLayer<0 || i==nextLayer),"layer_order");
        string expected=FormattableString.Invariant($"index={i} layer_id={layers[i].GroupId:N} count={layers.Count} active={i==Selected} vector={layers[i].IsVector} folder={layers[i].IsFolder} visible={layers[i].Visible} locked={layers[i].Locked} opacity={layers[i].LayerOpacity} blend={layers[i].BlendMode}{(layers[i].AlphaLock?" alpha_lock=1":"")}{(layers[i].Clipping?" clip=1":"")}");
        Require(detail==expected,"layer_state");
        if(nextLayer>=0 && ++nextLayer==layers.Count)nextLayer=-1;
    }
    private void PrepareVectorFill(string detail,long key)
    {
        var a=detail.Split(' ');
        var c=CultureInfo.InvariantCulture;
        Require(a.Length==12 && a[0]==Selected.ToString(c) && a[1]==Canvas.GroupId.ToString("N") && a[11]=="True","vector_source");
        int px=int.Parse(a[2],c),py=int.Parse(a[3],c),gap=int.Parse(a[4],c);
        Require(px>=0 && px<Canvas.Width && py>=0 && py<Canvas.Height && gap is 0 or 8 or 16 or 32 or 64 or 128,"vector_position");
        Require(fillOp==0?a[10]=="early":a[10] is "tap" or "mouse","vector_route");
        if(a[10]=="mouse")Require(waitingTap==0,"tap_overlap");
        else Require(key==waitingTap && decided && analysisStarted==(a[10]=="early"),"tap_origin");
        pendingVector=new(px,py,gap,uint.Parse(a[5],c),byte.Parse(a[6],c),bool.Parse(a[7]),bool.Parse(a[8]),bool.Parse(a[9]));
    }
    private void FinishVectorEdit(string detail,bool erase=false)
    {
        int cut=detail.IndexOf(' ');
        Require(cut>0,"vector_summary");
        var names=detail[(cut+1)..];
        var ids=new System.Collections.Generic.Queue<Guid>();
        var seen=new System.Collections.Generic.HashSet<Guid>();
        foreach(var shape in Canvas.Shapes)seen.Add(shape.Id);
        if(names.Length!=0)foreach(var name in names.Split(',')){
            Require(Guid.TryParseExact(name,"D",out var id) && id!=Guid.Empty && seen.Add(id),erase?"erase_id":"vector_fill_id");
            ids.Enqueue(id);
        }
        Guid Next()=>ids.Count!=0?ids.Dequeue():throw new InvalidDataException(erase?"missing_erase_id":"missing_fill_id");
        var h=Canvas.Journal;
        long before=h.Revision;
        string? actual=null;
        void Observe(Paper? layer,WorkHistory.ChangeInfo info,string direction)=>actual=LayerHistory.Delta(h,layer,info,direction);
        h.Changed+=Observe;
        try{
            if(erase){
                var p=erasePoints[0];
                if(lineMode is LineEraseMode mode)Canvas.EraseLine(new(p.X,p.Y),p.Radius,mode,Next);
                else if(centerIntersection)Canvas.EraseToCenterIntersection(erasePoints,Next);
                else if(brushLineMode is LineEraseMode brushMode)Canvas.EraseLineGesture(erasePoints,brushMode,Next);
                else Canvas.EraseVector(erasePoints,Next,preserveEraseSamples);
                Require(ids.Count==0 && VectorFillTrace.Geometry(Canvas,true)==detail[..cut],"erase_geometry");
                Require(actual==vectorDelta,"erase_history");
                changed=actual!=null;vectorDelta=null;return;
            }
            bool early=waitingTap!=0 && analysisStarted;
            var target=early?Canvas.VectorSnapshot():Canvas;
            fillCount=pendingVector!.Value.Apply(target,Next);
            vectorOutcome=target.FillOutcome;
            if(early && fillCount>0)Canvas.CommitVectorPreview(target);
        }finally{h.Changed-=Observe;}
        Require(ids.Count==0 && VectorFillTrace.Geometry(Canvas)==detail[..cut],"vector_fill_geometry");
        Require(actual==vectorDelta,"vector_fill_delta");
        fillChanged=before!=h.Revision;changed=vectorDelta!=null;
        waitingTap=0;pendingVector=null;vectorDelta=null;
    }
    private void ReplayFill(string detail,long key,bool pixelGaps,bool multiGaps,bool curved)
    {
        var a=detail.Split(' ');
        Require(!Canvas.IsVector && a.Length==11 && a[0]==Selected.ToString(CultureInfo.InvariantCulture) && a[1]==layers.Count.ToString(CultureInfo.InvariantCulture) && a[10]=="True","fill_snapshot_required");
        var c=CultureInfo.InvariantCulture;
        int px=int.Parse(a[2],c),py=int.Parse(a[3],c),gap=int.Parse(a[4],c),alpha=int.Parse(a[8],c);
        bool all=bool.Parse(a[5]),geometry=bool.Parse(a[6]);
        uint color=uint.Parse(a[7],c);
        Require(px>=0 && px<Canvas.Width && py>=0 && py<Canvas.Height && gap is 0 or 8 or 16 or 32 or 64 or 128 &&
            alpha is >=0 and <=255 && (fillOp==0?a[9]=="early":a[9] is "tap" or "mouse"),"fill_settings");
        if(a[9]=="mouse")Require(waitingTap==0,"tap_overlap");
        else{
            Require(key==waitingTap && decided && analysisStarted==(a[9]=="early"),"tap_origin");
            waitingTap=0;
        }
        var visible=all?Paper.RenderStack(layers):null;
        long before=Canvas.Journal.Revision;
        if(a[9]=="early"){
            var target=Canvas.Snapshot();
            var refs=visible?.ConvertAll(layer=>layer==Canvas?target:layer.Snapshot());
            var plan=target.Analyze(px,py,refs,gap,geometry,default,pixelGaps,multiGaps,curved);
            fillCount=Canvas.Apply(plan,color,alpha);
        }else fillCount=Canvas.FillConnected(px,py,color,alpha,visible,gap,geometry,pixelGaps,multiGaps,curved);
        fillChanged=before!=Canvas.Journal.Revision;
        Require(fillChanged==(fillCount>0),"fill_revision");
    }
    private WaterMixSettings replayMix;
    private bool snapshotWater;
    private bool mappedAlpha;
    private void Begin(string detail,bool replaced=false)
    {
        bool vectorAlpha=detail.EndsWith(" alpha5",StringComparison.Ordinal);
        mappedAlpha=vectorAlpha||detail.EndsWith(" alpha4",StringComparison.Ordinal);
        if(mappedAlpha)detail=detail[..^7];
        materialRoll=detail.EndsWith(" roll2",StringComparison.Ordinal);
        rollStroke=detail.EndsWith(" roll1",StringComparison.Ordinal);
        if(rollStroke||materialRoll)detail=detail[..^6];
        BrushMaterial? tipMaterial=null,paperMaterial=null;
        sampledDensity=false;float materialDensity=1;bool modernMaterial=false;
        int matAt=detail.LastIndexOf(" mat:",StringComparison.Ordinal);
        if(matAt>=0){
            var ids=detail[(matAt+5)..].Split(':');
            sampledDensity=ids.Length==4&&ids[3]=="3";
            modernMaterial=sampledDensity||ids.Length==4&&ids[3]=="2";
            Require((ids.Length==3||modernMaterial)&&!Canvas.IsVector,"material_format");
            Require(float.TryParse(ids[2],System.Globalization.NumberStyles.Float,CultureInfo.InvariantCulture,out materialDensity)&&
                materialDensity is >=0 and <=1,"material_density");
            BrushMaterial? Resolve(string id,string kind){
                if(id=="-")return null;
                Require(materials.TryGetValue(id,out var m)&&m.Kind==kind,"material_missing");
                return m;
            }
            tipMaterial=Resolve(ids[0],"tip");paperMaterial=Resolve(ids[1],"paper");Require(!sampledDensity||paperMaterial!=null,"density_material");
            detail=detail[..matAt];
        }
        float pencilTiltSpread=0;
        int tiltAt=detail.LastIndexOf(" tilt",StringComparison.Ordinal);
        if(tiltAt>=0){
            Require(float.TryParse(detail[(tiltAt+5)..],System.Globalization.NumberStyles.Float,CultureInfo.InvariantCulture,out pencilTiltSpread)&&
                pencilTiltSpread is >=0 and <=3000,"pencil_tilt");
            detail=detail[..tiltAt];
        }
        var a=detail.Split(' ');
        int baseLength=Canvas.IsVector?9:8;
        Require(a[0]==Selected.ToString(CultureInfo.InvariantCulture),"layer");
        var c=CultureInfo.InvariantCulture;
        tip=(Tip)int.Parse(a[1],c);
        if(materialRoll)Require(!Canvas.IsVector&&modernMaterial&&(tipMaterial!=null||paperMaterial!=null)&&tip is (Tip.Marker or Tip.MarkerPressure),"material_roll_tool");
        if(rollStroke)Require(tip is (Tip.Marker or Tip.MarkerPressure)&&matAt<0,"roll_tool");
        Require(tipMaterial==null&&paperMaterial==null||tip is Tip.Round or Tip.RoundBrush or Tip.Square or Tip.FixedSquare or Tip.MediRound or Tip.Marker or Tip.MarkerPressure,"material_tool");
        Require(!mappedAlpha||vectorAlpha==Canvas.IsVector&&(tip!=Tip.MediRound||!Canvas.IsVector),"alpha_mapping");
        x=float.Parse(a[2],c);y=float.Parse(a[3],c);
        float width=float.Parse(a[4],c),angle=float.Parse(a[5],c);
        int alpha=int.Parse(a[7],c);
        Require(tip is Tip.Round or Tip.Square or Tip.Marker or Tip.Eraser or Tip.RoundBrush or Tip.MarkerPressure or Tip.MediRound or Tip.FixedSquare or Tip.Airbrush or Tip.GrainAir or Tip.CopicBrush or Tip.CopicMarker or Tip.SaiWater or Tip.Water or Tip.Outline or Tip.Pencil or Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Stepped or Tip.DirectionSquare,"tool");
        RoundPenSettings pen=default;
        float squareSpacing=25;bool squareAlpha=false;
        AirbrushSettings air=default;
        if(tip==Tip.MediRound){
            string clock=a.Length==baseLength+6?a[baseLength+5]:"";
            string[] parts=clock.Split(':');
            bool spaced=parts.Length==3&&parts[0]=="clock4";
            Require(a.Length==baseLength+5 || a.Length==baseLength+6 && (clock is "clock2" or "clock3" || spaced),"pen_settings");
            float spacing=spaced?float.Parse(parts[1],c):100;
            Require(spacing is >=0 and <=100,"pen_spacing");
            pen=new(float.Parse(a[baseLength],c),bool.Parse(a[baseLength+1]),int.Parse(a[baseLength+2],c),
                int.Parse(a[baseLength+3],c),float.Parse(a[baseLength+4],c),a.Length==baseLength+6,spaced?bool.Parse(parts[2]):clock=="clock3",spacing);
            Require(pen.MinimumPercent is >=0 and <=100 && pen.Ooze is >=0 and <=5 && pen.Lines is >=0 and <=5 &&
                pen.Spacing is >=0 and <=500,"pen_settings");
        }else if(tip==Tip.FixedSquare){
            Require(a.Length==baseLength+2,"square_settings");
            squareSpacing=float.Parse(a[baseLength],c);squareAlpha=bool.Parse(a[baseLength+1]);
            Require(squareSpacing is >=5 and <=300,"square_settings");
        }else if(tip is Tip.Pencil or Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Stepped){
            bool fill=tip==Tip.Bubble&&a.Length==baseLength+12&&a[^1].StartsWith("fill",StringComparison.Ordinal);
            Require(!Canvas.IsVector&&(a.Length==baseLength+11||fill),"decor_settings");
            int I(int i)=>int.Parse(a[baseLength+i],c);
            bool B(int i)=>bool.Parse(a[baseLength+i]);
            int ratio=fill?int.Parse(a[^1][4..],c):100;Require(ratio is >=0 and <=100,"bubble_fill");
            Require(pencilTiltSpread==0||tip==Tip.Pencil,"pencil_tilt_tool");
            var decor=new DecorSettings(uint.Parse(a[baseLength],c),I(1),I(2),B(3),I(4),B(5),B(6),I(7),B(8),I(9),I(10),ratio,pencilTiltSpread);
            Require(decor.Edge>=0&&decor.Edge<=(tip==Tip.Rainbow?75000:tip==Tip.SoftOutline?30000:500)&&decor.Period is >=50 and <=5000&&decor.Steps is >=2 and <=16&&
                decor.Density is >=0 and <=100&&decor.Weak is >=0 and <=100&&decor.Strong is >=0 and <=100,"decor_range");
            air=new(100,0,false,tip,Decor:decor);
        }else if(tip==Tip.SaiWater){
            Require(!Canvas.IsVector&&a.Length==baseLength+6,"sai_settings");
            float ReadPercent(int i){
                float value=float.Parse(a[baseLength+i],c);
                Require(value is >=0 and <=100,"sai_range");return value;
            }
            air=new(100,0,bool.Parse(a[baseLength+5]),tip,Sai:new(ReadPercent(0),ReadPercent(1),ReadPercent(2),ReadPercent(3),ReadPercent(4)));
        }else if(tip is Tip.Water or Tip.Outline){
            bool join=tip==Tip.Outline&&a.Length==baseLength+8&&a[^1]=="join1";
            Require(!Canvas.IsVector&&(a.Length==baseLength+7||join),"wet_settings");
            float W(int i)=>float.Parse(a[baseLength+i],c);
            var wet=new WetSettings(int.Parse(a[baseLength],c),uint.Parse(a[baseLength+1],c),W(2),W(3),W(4),W(5),join);
            Require(wet.Edge is >=1 and <=500&&wet.Pickup is >=0 and <=100&&wet.Refill is >=0 and <=100&&wet.Fringe is >=0 and <=100&&wet.Pressure is >=0 and <=100,"wet_range");
            air=new(100,0,bool.Parse(a[baseLength+6]),tip,Wet:wet);
        }else if(tip is Tip.GrainAir or Tip.CopicBrush or Tip.CopicMarker){
            Require(!Canvas.IsVector&&a.Length==baseLength+7,"medium_settings");
            float F(int i)=>float.Parse(a[baseLength+i],c);
            air=new(F(0),F(1),bool.Parse(a[baseLength+2]),tip,F(3),F(4),F(5),F(6));
            Require(air.Flow is >=1 and <=100 && air.Softness is >=0 and <=100 && air.GrainSize is >=.3f and <=8 &&
                air.Grain is >=0 and <=100 && air.Bleed is >=0 and <=100 && air.Angle is >=-180 and <=180,"medium_settings");
        }else if(tip==Tip.Airbrush){
            bool adaptive=a.Length==baseLength+4&&(a[^1] is "adaptive1" or "adaptive2" or "adaptive3");
            Require(!Canvas.IsVector && (adaptive||a.Length==baseLength+3),"air_settings");
            air=new(float.Parse(a[baseLength],c),float.Parse(a[baseLength+1],c),bool.Parse(a[baseLength+2]),Adaptive:adaptive,CapturePeak:a[^1] is "adaptive2" or "adaptive3",ExplicitHold:a[^1]=="adaptive3");
            Require(air.Flow is >=1 and <=100 && air.Softness is >=0 and <=100,"air_settings");
        }else Require(a.Length==baseLength,"pen_settings");
        Require((replaced?Math.Abs(x)<=20000&&Math.Abs(y)<=20000:x>=0 && x<Canvas.Width && y>=0 && y<Canvas.Height) && width is >=1 and <=15000 && float.IsFinite(angle) && alpha is >=0 and <=255,"settings");
        if(Canvas.IsVector){
            int symmetry=int.Parse(a[8],c);
            Require(tip!=Tip.Eraser && tip!=Tip.DirectionSquare && symmetry is >=0 and <=4,"vector_settings");
            Canvas.Symmetry=(SymmetryMode)symmetry;
            expectedShapes=alpha==0?0:symmetry==0?1:symmetry>=3?4:2;
            Canvas.StartVector(new(uint.Parse(a[6],c),(byte)alpha,tip,width,angle,pen,squareSpacing,squareAlpha,vectorAlpha));
            started=true;return;
        }
        if(replayMix.Active){Require(tip is Tip.Water or Tip.SaiWater,"water_mix_tip");air=air with{Mix=replayMix,SnapshotWater=snapshotWater};}
        Canvas.Begin(uint.Parse(a[6],c),alpha);
        if(tip!=Tip.Eraser)Canvas.Paths.Add(new(){new(x,y)});
        stamps=tip is Tip.Square or Tip.FixedSquare or Tip.Marker or Tip.MarkerPressure?new StampPath(Canvas,tip,width,angle,1u,squareSpacing,squareAlpha):null;
        roundPen=tip==Tip.MediRound?new RoundPenPath(Canvas,width,pen):null;
        airPath=tip is Tip.Pencil or Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Stepped or Tip.Airbrush or Tip.GrainAir or Tip.CopicBrush or Tip.CopicMarker or Tip.SaiWater or Tip.Water or Tip.Outline?new AirbrushPath(Canvas,width,air):null;
        texturePath=tipMaterial!=null||paperMaterial!=null?new TextureBrushPath(Canvas,tip,width,angle,tipMaterial,paperMaterial,squareSpacing,materialDensity,
            tip==Tip.FixedSquare&&squareAlpha||tip==Tip.MarkerPressure||tip==Tip.MediRound&&pen.PressureAlpha,modernMaterial):null;
        if(texturePath!=null){stamps=null;roundPen=null;airPath=null;}
        started=true;
    }
    private void CommitVector(string detail)
    {
        int first=Canvas.Shapes.Count;
        var parts=detail.Split(' ');
        Require(parts.Length==expectedShapes+1 && changed==(expectedShapes>0),"vector_count");
        var ids=new Guid[expectedShapes];
        for(int i=0;i<ids.Length;i++){
            string value=parts[i+1].Split(':')[0];
            Require(Guid.TryParseExact(value,"N",out ids[i]) && ids[i]!=Guid.Empty && Array.IndexOf(ids,ids[i])==i,"vector_id");
            foreach(var other in Canvas.Shapes)Require(other.Id!=ids[i],"vector_id");
        }
        Canvas.FinishVector(ids);
        Require(VectorTrace.Describe(Canvas,first)==detail,"vector_geometry");
        vectorCommitted=true;
    }
    private void Draw(float px,float py,float radius,float pressure,int clock,float responseAlpha,float packedTilt=0)
    {
        // roll2 reuses the otherwise unused marker clock, leaving density intact.
        float rotation=0;
        if(materialRoll&&!Canvas.IsVector&&erasePoints.Count==0){
            rotation=BitConverter.Int32BitsToSingle(clock);
            Require(rotation is >=0 and <360,"material_roll_angle");
            clock=0;
        }
        Require(clock is >=0 and <=250001 && (clock==0||tip==Tip.MediRound||(tip==Tip.Airbrush&&clock==1&&points&&px==x&&py==y)),"sample_clock");
        Require(started && !changed && Math.Abs(px)<=20000 && Math.Abs(py)<=20000 && radius is >=0.5f and <=7500,"sample");
        if(Canvas.IsVector){
            if(rollStroke)Require(packedTilt is >=0 and <360,"roll_angle");
            Require(!vectorCommitted && float.IsFinite(pressure),"vector_pressure");
            if(erasePoints.Count>0){Require(!eraseEnded && vectorDelta==null,"erase_sample");erasePoints.Add(new(px,py,radius,pressure));return;}
            if(mappedAlpha)Require(float.IsFinite(responseAlpha)&&responseAlpha is >=0 and <=1,"response_alpha");
            if(!points)Canvas.ExtendVector(new(x,y,radius,pressure){ResponseAlpha=mappedAlpha?responseAlpha:1,MarkerRoll=rollStroke?packedTilt:0});
            if(points || x!=px || y!=py)Canvas.ExtendVector(new(px,py,radius,pressure){SampleClock=clock,ResponseAlpha=mappedAlpha?responseAlpha:1,MarkerRoll=rollStroke?packedTilt:0});
            points=true;x=px;y=py;return;
        }
        bool first=!points;
        if(rollStroke)Require(packedTilt is >=0 and <360,"roll_angle");
        if(sampledDensity)Require(packedTilt is >=0 and <=1,"paper_density");
        if(mappedAlpha){Require(float.IsFinite(responseAlpha)&&responseAlpha is >=0 and <=1,"response_alpha");Canvas.ResponseOpacity(responseAlpha);}
        if(!points){
            r=radius;points=true;
            if(tip!=Tip.Eraser)Canvas.Paths[^1].Radii.Add(r);
            stamps?.Start(x,y,r,pressure,rollStroke?packedTilt:0);
            roundPen?.Add(x,y,pressure,0,r);
            airPath?.Add(x,y,r,pressure,false,packedTilt);
            texturePath?.Add(x,y,r,pressure,sampledDensity?packedTilt:null,rotation);
        }
        if(texturePath!=null){if(!first||px!=x||py!=y)texturePath.Add(px,py,radius,pressure,sampledDensity?packedTilt:null,rotation);}
        else if(airPath!=null){if(!first || px!=x || py!=y)airPath.Add(px,py,radius,pressure,clock==1,packedTilt);}
        else if(roundPen!=null)roundPen.Add(px,py,pressure,clock,radius);
        else if(stamps!=null)stamps.Move(x,y,r,px,py,radius,pressure,rollStroke?packedTilt:0);
        else Canvas.Line(x,y,r,px,py,radius,tip);
        if(tip!=Tip.Eraser){Canvas.Paths[^1].Add(new(px,py));Canvas.Paths[^1].Radii.Add(radius);}
        x=px;y=py;r=radius;
        if(mappedAlpha)Canvas.ResponseOpacity(1);
    }
}







