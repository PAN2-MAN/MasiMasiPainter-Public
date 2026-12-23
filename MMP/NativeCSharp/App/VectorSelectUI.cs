using Godot;
using System.Collections.Generic;
using MasiMasiPainter.Core;
using NVector2=System.Numerics.Vector2;

namespace MasiMasiPainter.App;

public partial class Main
{
    private bool selecting,selectDrag,pointSelection;
    private readonly List<InkPoint> outline=new();
    private readonly HashSet<(int shape,int point)> selection=new();
    private List<VectorShape> clipboard=new();
    private readonly ColorPickerButton secondary=new(){Color=Colors.White,TooltipText="副色"};
    private void PasteVectorClipboard(){
            if(!paper.IsVector){Result("rejected","vector_required");return;}
            if(clipboard.Count==0){Result("unchanged","clipboard_empty");return;}
            if(!CanPaint()){Result("rejected",paper.Locked?"locked":"hidden");return;}
            int before=paper.Shapes.Count;
            var ids=new Queue<System.Guid>();
            if(diagnostics!=null){
                foreach(var _ in clipboard)ids.Enqueue(System.Guid.NewGuid());
                diagnostics.Write("paste_apply_v1",0,ClipboardTrace.Encode(clipboard)+" "+string.Join(",",ids));
                paper.PasteShapes(clipboard,20,20,()=>ids.Dequeue());
                diagnostics.Write("paste_end_v1",0,VectorFillTrace.Geometry(paper,true));
            }else paper.PasteShapes(clipboard,20,20);
            Result(paper.Shapes.Count>before?"changed":"unchanged","vector_paste");
            UpdateThumbnail();QueueRedraw();
            }
    private void AddSelectionControls(Node parent)
    {
        AddMeshControls(options["メッシュ"]);
        Btn(parent,"選択をコピー",()=>{
            if(!paper.IsVector){Result("rejected","vector_required");return;}
            var copied=paper.CopyShapes(selection);
            if(copied.Count==0){Result("unchanged","empty_selection");return;}
            clipboard=copied;Result("clipboard","items_"+clipboard.Count);
        });
        Btn(parent,"貼り付け",PasteVectorClipboard);
        Btn(parent,"切り取り",()=>{
            if(!paper.IsVector){Result("rejected","vector_required");return;}
            if(!CanPaint()){Result("rejected",paper.Locked?"locked":"hidden");return;}
            var seed=System.Guid.NewGuid();
            if(diagnostics!=null){
                var targets=new List<(int shape,int point)>(selection);targets.Sort();
                diagnostics.Write("cut_apply_v1",0,seed+" "+string.Join(",",targets.ConvertAll(t=>t.shape+":"+t.point)));
            }
            bool success=paper.TryCutShapes(selection,out var cut,diagnostics!=null?ClipboardTrace.Allocator(seed):null);
            diagnostics?.Write("cut_end_v1",0,(success?"true ":"false ")+VectorFillTrace.Geometry(paper,true));
            if(!success){Result("rejected",selection.Count==0?"empty_selection":"unsupported_cut");status.Text="切り取り不可。ベジェは線全体を選択してください";return;}
            clipboard=cut;
            Result("changed","vector_cut");
            ClearSelection();UpdateThumbnail();QueueRedraw();
        });
        parent=options["ベジェ"];
        var fit=Put(parent,new SpinBox{MinValue=.1,MaxValue=100,Value=2,Step=.1,TooltipText="近似誤差 px"});
        fit.ValueChanged+=v=>bezTolerance=(float)v;
        Btn(parent,"ベジェドロー切替",()=>{
            if(!paper.IsVector){Result("rejected","vector_required");return;}
            bezDraw=!bezDraw;status.Text=bezDraw?"ベジェドロー ON":"ベジェドロー OFF";
            diagnostics?.Write("bezier_draw_mode_v1",0,"enabled="+bezDraw);
        });
        Btn(parent,"選択線をベジェに変換",()=>{
            var ids=new SortedSet<int>();foreach(var (i,_) in selection)ids.Add(i);
            foreach(int i in ids)ConvertWithTrace(i,(float)fit.Value);
            UpdateThumbnail();QueueRedraw();
        });
        var joinDistance=Put(parent,new SpinBox{MinValue=0,MaxValue=1000,Value=12,Step=1,TooltipText="接続距離 px"});
        Btn(parent,"選択したベジェを接続",()=>{
            var ids=new SortedSet<int>();foreach(var (i,_) in selection)ids.Add(i);
            if(ids.Count!=2){Result("rejected","two_curves_required");status.Text="2本のベジェを選択してください";return;}
            var pair=new List<int>(ids);
            bool joined=false;
            TraceBezierCommand(System.FormattableString.Invariant($"join {pair[0]} {pair[1]} {(float)joinDistance.Value:R}"),
                ()=>joined=paper.JoinBeziers(pair[0],pair[1],(float)joinDistance.Value));
            if(!joined)Result("rejected","incompatible_join");
            status.Text=joined?"接続しました":"距離またはブラシ設定を確認してください";
            ClearSelection();UpdateThumbnail();QueueRedraw();
        });
        Put(parent,secondary);
        Btn(parent,"選択ベジェにブラシ設定を適用",()=>{
            if(tip==Tip.Eraser || !CanPaint()){Result("rejected","brush_unavailable");return;}
            var targets=new List<(int shape,int point)>();
            foreach(var (i,_) in selection)if((uint)i<paper.Shapes.Count && paper.Shapes[i].Nodes!=null)targets.Add((i,-1));
            targets.Sort();
            uint color=ink.Color.ToAbgr32();byte opacity=(byte)System.Math.Round(alpha.Value*2.55);
            TraceBezierCommand(System.FormattableString.Invariant($"style {color} {width:R} {opacity} {(int)tip} ")+
                string.Join(",",targets.ConvertAll(t=>t.shape.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                ()=>paper.Restyle(targets,color,width,opacity,tip));
            UpdateThumbnail();QueueRedraw();
        });
        Btn(parent,"ベジェを主色で塗る",()=>{
            foreach(var (i,_) in new List<(int shape,int point)>(selection)){
                var id=System.Guid.NewGuid();uint color=ink.Color.ToAbgr32();byte opacity=(byte)System.Math.Round(alpha.Value*2.55);
                TraceBezierCommand($"fill {i} {color} {opacity} {id}",()=>paper.FillBezier(i,color,opacity,id));break;
            }
            ClearSelection();UpdateThumbnail();QueueRedraw();
        });
        Btn(parent,"ベジェを副色で塗る",()=>{
            foreach(var (i,_) in new List<(int shape,int point)>(selection)){
                var id=System.Guid.NewGuid();uint color=secondary.Color.ToAbgr32();byte opacity=(byte)System.Math.Round(alpha.Value*2.55);
                TraceBezierCommand($"fill {i} {color} {opacity} {id}",()=>paper.FillBezier(i,color,opacity,id));break;
            }
            ClearSelection();UpdateThumbnail();QueueRedraw();
        });
        Btn(parent,"最前面へ",()=>OrderSelected(true));
        Btn(parent,"最背面へ",()=>OrderSelected(false));
        Put(parent,new Label{Text="ベジェの残す点番号（0始まり）"});
        var from=Put(parent,new SpinBox{MinValue=0,MaxValue=10000,Step=1});
        var to=Put(parent,new SpinBox{MinValue=1,MaxValue=10000,Value=1,Step=1});
        Btn(parent,"両端の余りを切除",()=>{
            foreach(var (i,_) in selection){TraceBezierCommand($"trim {i} {(int)from.Value} {(int)to.Value}",()=>paper.TrimBezier(i,(int)from.Value,(int)to.Value));break;}
            ClearSelection();UpdateThumbnail();QueueRedraw();
        });
        Btn(parent,"ベジェ作成",()=>StartBezier(false));
        Btn(parent,"ベジェ編集",()=>StartBezier(true));
        Btn(parent,"ベジェ開閉",ToggleBezierClosed);
        Btn(parent,"ベジェ点の角・滑らか切替",ToggleNodeSmooth);
        Btn(parent,"ベジェ確定",CommitBezier);
        parent=options["描き直し"];
        Btn(parent,"線を描き直す",BeginRedraw);
        Btn(parent,"選択した塗りを主色で塗り直す",()=>{
            if(!CanPaint() || !paper.IsVector){Result("rejected","unavailable_layer");return;}
            long before=journal.Revision;
            TraceVectorAction("recolor",()=>paper.RecolorFills(selection,ink.Color.ToAbgr32(),(byte)System.Math.Round(alpha.Value*2.55)));
            Result(journal.Revision!=before?"changed":"unchanged","vector_recolor");
            UpdateThumbnail();QueueRedraw();
        });
        bool heldReverse=false;
        void ReverseSelected(){
            TraceVectorAction("reverse",()=>paper.ReverseShapes(selection));UpdateThumbnail();QueueRedraw();
        }
        var reverse=Btn(parent,"始終点を反転",()=>{if(!heldReverse)ReverseSelected();});
        int holdGeneration=0;
        async void HoldReverse(){
            int generation=++holdGeneration;heldReverse=false;
            await ToSignal(GetTree().CreateTimer(.55),SceneTreeTimer.SignalName.Timeout);
            if(generation!=holdGeneration || !GodotObject.IsInstanceValid(reverse) || !reverse.IsInsideTree())return;
            heldReverse=true;ReverseSelected();
        }
        reverse.ButtonDown+=HoldReverse;
        reverse.ButtonUp+=()=>{holdGeneration++;};
        parent=options["選択"];
        Btn(parent,"多角形を閉じる",()=>FinishVectorShapeSelection());
        Btn(parent,"自動選択",()=>SelectionMode(false));
        Btn(parent,"点・線選択",()=>SelectionMode(true));
        var contact=Put(parent,new SpinBox{MinValue=0,MaxValue=1000,Value=0,Step=1,TooltipText="線幅に加える接触距離 px"});
        Btn(parent,"接触線へ拡張",()=>{
            if(!paper.IsVector || paper.Locked || !paper.Visible || selection.Count==0){
                Result("rejected","selection_unavailable");return;
            }
            var seeds=new HashSet<int>();foreach(var (i,_) in selection)seeds.Add(i);
            var expanded=ConnectedSelection.Expand(paper.Shapes,seeds,(float)contact.Value);
            static string Indices(IEnumerable<int> ids){var a=new List<int>(ids);a.Sort();return string.Join(",",a);}
            diagnostics?.Write("contact_set_v1",0,System.FormattableString.Invariant($"{layers.IndexOf(paper)} {contact.Value} {Indices(seeds)} {Indices(expanded)}"));
            int before=selection.Count;
            selection.RemoveWhere(item=>item.point>=0 && expanded.Contains(item.shape));
            bool added=false;
            foreach(int i in expanded)added|=selection.Add((i,-1));
            diagnostics?.Write("connected_selection_v1",0,System.FormattableString.Invariant($"margin={contact.Value} seeds={seeds.Count} before={before} after={selection.Count}"));
            Result(added?"changed":"unchanged","connected_selection");QueueRedraw();
        });
        Btn(parent,"全選択",()=>{
            if(!paper.IsVector){Result("rejected","vector_required");return;}
            SelectionMode(false);
            for(int i=0;i<paper.Shapes.Count;i++)selection.Add((i,-1));
            QueueRedraw();
        });
        Btn(parent,"選択解除",()=>{ClearSelection();QueueRedraw();});
        parent=options["移動"];
        Btn(parent,"選択を移動",()=>{if(selection.Count>0){movingSelection=true;selecting=true;}});
        Put(parent,new Label{Text="移動 X・Y（px）"});
        var dx=Put(parent,new SpinBox{MinValue=-5000,MaxValue=5000,TooltipText="X "});
        var dy=Put(parent,new SpinBox{MinValue=-5000,MaxValue=5000,TooltipText="Y "});
        Put(parent,new Label{Text="倍率（%）・回転（°）"});
        var scale=Put(parent,new SpinBox{MinValue=1,MaxValue=1000,Value=100,TooltipText="倍率 % "});
        var rotation=Put(parent,new SpinBox{MinValue=-360,MaxValue=360,TooltipText="回転 ° "});
        Btn(parent,"変形を適用",()=>ApplySelectionTransform((float)dx.Value,(float)dy.Value,(float)scale.Value/100,(float)rotation.Value,false,false));
        Btn(parent,"左右反転",()=>ApplySelectionTransform(0,0,1,0,true,false));
        Btn(parent,"上下反転",()=>ApplySelectionTransform(0,0,1,0,false,true));
        parent=options["点編集"];
        Btn(parent,"一筆全体へ",()=>{
            var old=new List<(int shape,int point)>(selection);selection.Clear();
            foreach(var item in old)selection.Add((item.shape,-1));
            QueueRedraw();
        });
        Btn(parent,"線に色・太さ・濃度を適用",()=>{
            paper.Restyle(selection,ink.Color.ToAbgr32(),width,(byte)System.Math.Round(alpha.Value*2.55));
            UpdateThumbnail();QueueRedraw();
        });
        Btn(parent,"選択点を削除",DeleteSelectedPoint);
        Btn(parent," 選択点の後に追加",()=>InsertSelectedPoint());
        parent=options["スムース"];
        Put(parent,new Label{Text="スムース・点数削減の強さ（%）"});
        var strength=Put(parent,new HSlider{MinValue=0,MaxValue=100,Value=50,Step=1});
        AddSmoothBrush(parent);
        Btn(parent,"選択線をスムース",()=>SmoothSelection((float)strength.Value/100,false));
        Btn(parent,"選択線の点数を削減",()=>SmoothSelection((float)strength.Value/100,true));
        parent=options["歪み"];
        var radius=Put(parent,new SpinBox{MinValue=1,MaxValue=5000,Value=100,TooltipText="ムーブの影響半径（px）"});
        var liquify=Put(parent,new OptionButton());
        foreach(string name in new[]{"押し出し","左の渦","右の渦","つまむ","膨張","結晶","エッジ","部分復元"})liquify.AddItem(name);
        Btn(parent,"歪みを開始",()=>{
            CancelTap();Finish();
            if(!paper.IsVector || paper.Locked || !paper.Visible){Result("rejected",!paper.IsVector?"vector_required":paper.Locked?"locked":"hidden");return;}
            var kind=(LiquifyMode)liquify.Selected;
            if(!warpMode || warpSession==null || !warpSession.Matches(paper) || selection.Count>0){
                if(kind==LiquifyMode.Restore){Result("rejected","no_restore_source");status.Text="復元元がありません。歪みの操作中に部分復元を選んでください";return;}
                var session=new WarpSession(paper,selection);
                var targets=new List<(int shape,int point)>(selection);targets.Sort();
                diagnostics?.Write("warp_session_v1",0,string.Join(",",targets.ConvertAll(t=>t.shape+":"+t.point)));
                ClearSelection();ClearLasso();
                warpSession=session;
            }
            warpKind=kind;
            moveRadius=(float)radius.Value;moveStrength=(float)strength.Value/100;warpMode=true;
            status.Text="ドラッグで適用。種類の変更は再度「歪みを開始」";
        });
    }
    private LiquifyMode warpKind;
    private WarpSession? warpSession;

    private bool warpMode,warpDrag;
    private float moveRadius,moveStrength;
    private Vector2 warpStart,warpEnd;
    private IReadOnlyList<VectorShape>? warpPreview;
    private ulong lastWarpPreview;
    private void DrawWarpPreview(){
        if(!warpDrag || warpPreview==null)return;
        for(int i=0;i<warpPreview.Count && i<paper.Shapes.Count;i++){
            if(warpPreview[i]==paper.Shapes[i])continue;
            var pts=warpPreview[i].Points;
            for(int j=1;j<pts.Count;j++)DrawLine(new(pts[j-1].X,pts[j-1].Y),new(pts[j].X,pts[j].Y),Colors.DeepSkyBlue,2/CanvasScale);
        }
    }
    private bool WarpPointer(InputEvent e)
    {
        if(!warpMode || !paper.IsVector)return false;
        if(e is InputEventKey {Pressed:true,Keycode:Key.Escape}){
            warpDrag=drawing=false;warpPreview=null;warpMode=false;warpSession=null;
            diagnostics?.Write("warp_cancel_v1",0,"escape");QueueRedraw();return true;
        }
        if(e is InputEventMouseButton b && b.ButtonIndex==MouseButton.Left)
        {
            var p=(b.Position-Origin)/CanvasScale;
            if(b.Pressed && View.HasPoint(b.Position) && !paper.Locked && paper.Visible)
            {warpDrag=drawing=true;warpStart=warpEnd=p;}
            else if(!b.Pressed && warpDrag)FinishWarp(p);
            QueueRedraw();return true;
        }
        if(e is InputEventMouseMotion m && warpDrag){
            warpEnd=(m.Position-Origin)/CanvasScale;
            ulong now=Time.GetTicksMsec();
            if(now-lastWarpPreview>=40 && warpSession!=null){
                warpPreview=warpSession.Preview(paper,new(warpStart.X,warpStart.Y),new(warpEnd.X-warpStart.X,warpEnd.Y-warpStart.Y),moveRadius,moveStrength,warpKind);
                lastWarpPreview=now;
            }
            QueueRedraw();return true;
        }
        return false;
    }
    private void FinishWarp(Vector2 end)
    {
        if(!warpDrag)return;
        warpDrag=drawing=false;warpPreview=null;
        if(warpSession==null || !warpSession.Matches(paper)){
            Result("canceled","stale_selection");ClearSelection();status.Text="編集内容が変わりました。歪みを開始し直してください";QueueRedraw();return;
        }
        var center=new NVector2(warpStart.X,warpStart.Y);var delta=new NVector2(end.X-warpStart.X,end.Y-warpStart.Y);
        diagnostics?.Write("warp_apply_v1",0,System.FormattableString.Invariant($"{center.X:R} {center.Y:R} {delta.X:R} {delta.Y:R} {moveRadius:R} {moveStrength:R} {(int)warpKind}"));
        if(!warpSession.Apply(paper,center,delta,moveRadius,moveStrength,warpKind)){
            diagnostics?.Write("vector_action_end_v1",0,VectorFillTrace.Geometry(paper,true));
            Result("rejected","bezier_protected");status.Text="ベジェを保護するため歪みを中止しました";QueueRedraw();return;
        }
        diagnostics?.Write("vector_action_end_v1",0,VectorFillTrace.Geometry(paper,true));
        UpdateThumbnail();QueueRedraw();
    }
    private void SmoothSelection(float strength,bool simplify)
    {
        if(!paper.IsVector || paper.Locked || !paper.Visible){Result("rejected",!paper.IsVector?"vector_required":paper.Locked?"locked":"hidden");return;}
        CancelTap();Finish();ApplySmooth(selection,strength,simplify);
        ClearSelection();UpdateThumbnail();QueueRedraw();
    }
    private bool movingSelection;
    private Vector2 moveStart,moveDelta;
    private void ClearSelection(){CancelSmooth("tool_change");pickingColor=false;smoothMode=false;bezMode=redrawMode=false;nodes.Clear();handle=-1;redrawPoints.Clear();warpSession=null;warpMode=warpDrag=false;lineErase=null;selecting=selectDrag=movingSelection=false;moveDelta=Vector2.Zero;selection.Clear();outline.Clear();}
    private void ApplySelectionTransform(float dx,float dy,float scale,float angle,bool flipX,bool flipY)
    {
        if(!paper.IsVector || paper.Locked || !paper.Visible || selection.Count==0){Result("rejected",!paper.IsVector?"vector_required":paper.Locked?"locked":!paper.Visible?"hidden":"empty_selection");return;}
        CancelTap();Finish();
        var points=new List<InkPoint>();
        foreach(var (i,j) in selection)
        {
            if(i>=paper.Shapes.Count)continue;
            var pts=paper.Shapes[i].Points;
            if(j<0)points.AddRange(pts);else if(j<pts.Count)points.Add(pts[j]);
        }
        if(points.Count==0)return;
        float x=0,y=0;
        foreach(var p in points){x+=p.X;y+=p.Y;}
        x/=points.Count;y/=points.Count;
        var matrix=System.Numerics.Matrix3x2.CreateTranslation(-x,-y)
            *System.Numerics.Matrix3x2.CreateScale(flipX?-scale:scale,flipY?-scale:scale)
            *System.Numerics.Matrix3x2.CreateRotation(Mathf.DegToRad(angle))
            *System.Numerics.Matrix3x2.CreateTranslation(x+dx,y+dy);
        paper.Transform(selection,matrix,scale);movingSelection=false;moveDelta=Vector2.Zero;
        QueueRedraw();UpdateThumbnail();
    }
    private void DeleteSelectedPoint()=>ChangeSelectedPoint(false);
    private void InsertSelectedPoint()=>ChangeSelectedPoint(true);
    private void ChangeSelectedPoint(bool insert)
    {
        if(!paper.IsVector || paper.Locked || !paper.Visible || selection.Count!=1){Result("rejected",!paper.IsVector?"vector_required":paper.Locked?"locked":!paper.Visible?"hidden":"one_point_required");return;}
        foreach(var (i,j) in selection)
        {
            if(j<0 || i>=paper.Shapes.Count)return;
            var s=paper.Shapes[i];
            if(s.IsFill){Result("rejected","fill_points_unsupported");status.Text="塗りの輪郭の点追加・削除は未対応です";return;}
            var pts=new List<InkPoint>(s.Points);
            if(insert)
            {
                if(pts.Count<2)return;
                int pos=Mathf.Min(j+1,pts.Count-1);
                var a=pts[pos-1];var b=pts[pos];
                pts.Insert(pos,new((a.X+b.X)/2,(a.Y+b.Y)/2,(a.Radius+b.Radius)/2,(a.Pressure+b.Pressure)/2));
            }
            else {if(pts.Count<=1)return;pts.RemoveAt(j);}
            CancelTap();Finish();
            paper.SetShape(i,new(s.Style,pts,null,s.Id));
            selection.Clear();QueueRedraw();UpdateThumbnail();return;
        }
    }
    private void SelectionMode(bool points)
    {
        ClearLasso();CancelTap();Finish();ClearSelection();
        if(!paper.IsVector){Result("rejected","vector_required");status.Text="ベクターレイヤーを選択してください";return;}
        selecting=true;pointSelection=points;
        status.Text=points?"点を囲んで選択できます":"図形をタップして選択できます";
    }
    private bool SelectionPointer(InputEvent e)
    {
        if(!selecting || !paper.IsVector)return false;
        if(e is InputEventMouseButton b && b.ButtonIndex==MouseButton.Left)
        {
            var p=(b.Position-Origin)/CanvasScale;
            if(vectorSelectionShape==3&&!pointSelection&&!movingSelection){
                if(b.Pressed&&View.HasPoint(b.Position)){
                    if(!selectDrag){outline.Clear();selectDrag=true;}
                    outline.Add(new(p.X,p.Y,0,0));
                    if(b.DoubleClick)FinishVectorShapeSelection();
                    QueueRedraw();
                }
                return true;
            }
            if(movingSelection)
            {
                if(b.Pressed && View.HasPoint(b.Position)){selectDrag=true;moveStart=p;moveDelta=Vector2.Zero;}
                else if(!b.Pressed && selectDrag){selectDrag=false;ApplySelectionTransform(p.X-moveStart.X,p.Y-moveStart.Y,1,0,false,false);}
                return true;
            }
            if(b.Pressed)
            {
                if(!View.HasPoint(b.Position))return false;
                selectDrag=true;outline.Clear();outline.Add(new(p.X,p.Y,0,0));
            }
            else if(selectDrag)
            {
                selectDrag=false;selection.Clear();
                if(outline.Count>=3 && (pointSelection||vectorSelectionShape!=3))
                {
                    foreach(var item in VectorSelection.PointsIn(paper.Shapes,outline))
                        selection.Add(pointSelection?item:(item.shape,-1));
                }
                else
                {
                    int i=VectorSelection.Pick(paper.Shapes,new NVector2(p.X,p.Y),6/CanvasScale);
                    if(i>=0)
                    {
                        if(pointSelection)
                        {
                            var pts=paper.Shapes[i].Points;int best=0;float dist=float.MaxValue;
                            for(int j=0;j<pts.Count;j++)
                            {
                                float d=new Vector2(pts[j].X-p.X,pts[j].Y-p.Y).LengthSquared();
                                if(d<dist){dist=d;best=j;}
                            }
                            selection.Add((i,best));
                        }
                        else selection.Add((i,-1));
                    }
                }
                diagnostics?.Write("selection",0,$"count={selection.Count}");outline.Clear();status.Text=$"選択 {selection.Count}"; 
            }
            QueueRedraw();return true;
        }
        if(e is InputEventMouseMotion m && selectDrag)
        {
            var p=(m.Position-Origin)/CanvasScale;
            if(movingSelection){moveDelta=p-moveStart;QueueRedraw();return true;}
            if(vectorSelectionShape==3&&!pointSelection)return true;
            if(!pointSelection && vectorSelectionShape is 1 or 2 && outline.Count>0)
                SetVectorSelectionBox(new(outline[0].X,outline[0].Y),p);
            else outline.Add(new(p.X,p.Y,0,0));
            QueueRedraw();return true;
        }
        return false;
    }
    private void SetVectorSelectionBox(Vector2 a,Vector2 b)
    {
        outline.Clear();
        if(vectorSelectionShape==1){
            foreach(var p in new[]{a,new Vector2(b.X,a.Y),b,new Vector2(a.X,b.Y)})
                outline.Add(new(p.X,p.Y,0,0));
        }else{
            var center=(a+b)/2;var radius=(b-a)/2;
            for(int i=0;i<48;i++){
                float angle=i*Mathf.Tau/48;
                outline.Add(new(center.X+radius.X*Mathf.Cos(angle),center.Y+radius.Y*Mathf.Sin(angle),0,0));
            }
        }
    }
    private void FinishVectorShapeSelection()
    {
        if(!paper.IsVector||!selecting||vectorSelectionShape!=3||outline.Count<3){
            Result("rejected","polygon_incomplete");return;
        }
        selection.Clear();
        foreach(var item in VectorSelection.PointsIn(paper.Shapes,outline))selection.Add((item.shape,-1));
        selectDrag=false;outline.Clear();QueueRedraw();
        diagnostics?.Write("selection",0,$"count={selection.Count}");
    }
    private void DrawSelection()
    {
        if(!selecting || !paper.IsVector || !paper.Visible)return;
        foreach(var (i,j) in selection)
        {
            if(i>=paper.Shapes.Count)continue;
            var pts=paper.Shapes[i].Points;
            if(j>=0 && j<pts.Count)DrawCircle(new Vector2(pts[j].X,pts[j].Y)+moveDelta,4/CanvasScale,Colors.DeepSkyBlue);
            else if(j<0)
            {
                for(int k=1;k<pts.Count;k++)
                    DrawLine(new Vector2(pts[k-1].X,pts[k-1].Y)+moveDelta,new Vector2(pts[k].X,pts[k].Y)+moveDelta,Colors.DeepSkyBlue,2/CanvasScale);
            }
        }
        for(int i=1;i<outline.Count;i++)
            DrawLine(new(outline[i-1].X,outline[i-1].Y),new(outline[i].X,outline[i].Y),Colors.DeepSkyBlue,1/CanvasScale);
    }
}


















