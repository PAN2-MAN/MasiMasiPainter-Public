using Godot;
using System;
using System.IO;
using System.Linq;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestStudioFlow(){
        try{
            testFolder=Path.Combine(Path.GetTempPath(),BuildId,Guid.NewGuid().ToString("N"));
            SetAnchorsPreset(LayoutPreset.TopLeft);Size=new(1152,648);LayoutStudio();StartLog();
            void Check(bool ok,string step){if(!ok)throw new Exception(step);}
            void Press(string name){
                if(name is "上へ" or "下へ"){
                    int target=selected+(name=="上へ"?1:-1);
                    if(target>=0 && target<layers.Count)MoveLayerTo(target,paper);
                    return;
                }
                foreach(var child in FindChildren("*","Button",true,false))
                    if(child is Button b && b.Text==name){b.EmitSignal(BaseButton.SignalName.Pressed);return;}
                throw new Exception(name);
            }
            Vector2 Pos(int x,int y)=>Origin+new Vector2(x,y)*CanvasScale;
            void Draw(params Vector2[] path){
                void Button(Vector2 p,bool down)=>_Input(new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=down});
                Button(path[0],true);
                foreach(var p in path.Skip(1))_Input(new InputEventMouseMotion{Position=p,Pressure=1});
                Button(path[^1],false);
            }
            Draw(Pos(1800,1800),Pos(2100,1800));Check(paper.At(1900,1800)!=0,"sketch");
            Press("＋ベクター");spin.Value=12;
            Draw(Pos(2200,2200),Pos(2800,2200),Pos(2800,2800),Pos(2200,2800),Pos(2200,2200));
            Draw(Pos(2500,2200),Pos(2550,2000),Pos(2500,1800));
            Press("自動選択");Draw(Pos(2500,1830));Press("接触線へ拡張");
            Check(selection.SetEquals(new[]{(0,-1),(1,-1)}),"contact");
            Press("なぞりスムース");
            var old=paper.Shapes[1].Points[1];
            void Touch(int id,bool down)=>Contact(new InputEventScreenTouch{Index=id,Pressed=down,Position=Pos(2550+id*150,2000)},Time.GetTicksMsec());
            Touch(0,true);Drag(new InputEventScreenDrag{Index=0,Position=Pos(2540,2000)});
            Check(smoothDrag,"drag");Touch(1,true);Check(!smoothDrag && smoothPoints.Count==0,"cancel");
            Touch(0,false);Touch(1,false);ResetTouches();
            Check(paper.Shapes[1].Points[1]==old,"cancel data");
            Press("なぞりスムース");Draw(Pos(2550,2000));
            var changed=paper.Shapes[1].Points[1];Check(changed.X<old.X && old.Pressure==changed.Pressure,"smooth");
            Press("取り消し");Check(paper.Shapes[1].Points[1]==old,"undo");Press("やり直し");
            Check(paper.Shapes[1].Points[1]==changed,"redo");
            Press("最後の線を整形");Check(paper.Shapes[1].Points[1].X<changed.X,"last");
            Press("バケツ");gap.Select(0);ink.Color=Colors.Red;Draw(Pos(2500,2500));RenderingServer.ForceDraw();
            Check(paper.At(2500,2500)==Colors.Red.ToAbgr32(),"fill");
            ink.Color=Colors.Black;Press("スポイト");Draw(Pos(2500,2500));Check(ink.Color==Colors.Red,"sample");
            Draw(Pos(2500,2500));Press("丸ペン");Draw(Pos(3100,2400),Pos(3300,2400));
            Check(paper.At(3200,2400)==Colors.Red.ToAbgr32(),"return to brush");
            selection.Clear();selection.Add((0,-1));
            Press("選択をコピー");int shapeCount=paper.Shapes.Count;
            Press("貼り付け");Check(paper.Shapes.Count==shapeCount+1,"paste");
            selection.Clear();selection.Add((0,1));
            Press("切り取り");Press("取り消し");Press("やり直し");
            int fillIndex=-1;
            for(int i=0;i<paper.Shapes.Count;i++)if(paper.Shapes[i].IsFill){fillIndex=i;break;}
            Check(fillIndex>=0,"fill selection");
            selection.Clear();selection.Add((fillIndex,-1));ink.Color=Colors.Blue;
            Press("選択した塗りを主色で塗り直す");
            Check(paper.Shapes[fillIndex].Style.Color==Colors.Blue.ToAbgr32(),"recolor");
            selection.Clear();selection.Add((0,-1));Press("始終点を反転");
            var originalLine=paper.Shapes[0];
            Press("線を描き直す");
            _Input(new InputEventMouseButton{Position=Pos(2000,2000),ButtonIndex=MouseButton.Left,Pressed=true});
            _Input(new InputEventKey{Keycode=Key.Escape,Pressed=true});
            Check(paper.Shapes[0]==originalLine && !redrawMode,"redraw cancel");
            Press("線を描き直す");
            _Input(new InputEventMouseButton{Position=Pos(2000,2000),ButtonIndex=MouseButton.Left,Pressed=true});
            _Input(new InputEventMouseMotion{Position=Pos(2100,2100)});
            _Input(new InputEventMouseButton{Position=Pos(2200,2000),ButtonIndex=MouseButton.Left,Pressed=false});
            Check(!redrawMode && paper.Shapes[0]!=originalLine,"redraw commit");
            int curveIndex=paper.Shapes.Count;
            StartBezier(false);
            nodes.Add(new(new(2000,2200),new(2000,2200),new(2050,2100),true));
            nodes.Add(new(new(2200,2200),new(2150,2100),new(2200,2200),false));
            CommitBezier();
            Check(paper.Shapes[curveIndex].Nodes?.Count==2,"bezier create");
            selection.Clear();selection.Add((curveIndex,-1));StartBezier(true);
            ToggleBezierClosed();Check(bezClosed,"close curve");
            ToggleBezierClosed();Check(!bezClosed,"open curve");
            nodes.Add(new(new(2300,2200),new(2300,2200),new(2300,2200),false));
            RemoveBezierNode(2);Check(nodes.Count==2,"remove node");
            activeNode=1;ToggleNodeSmooth();CommitBezier();
            Check(paper.Shapes[curveIndex].Nodes![1].Smooth,"bezier edit");
            selection.Clear();selection.Add((curveIndex,-1));StartBezier(true);
            _Input(new InputEventKey{Keycode=Key.Escape,Pressed=true});
            Check(!bezMode && paper.Shapes[curveIndex].Nodes![1].Smooth,"bezier cancel");
            selection.Clear();selection.Add((0,-1));
            Press("選択線をベジェに変換");
            Check(paper.Shapes[0].Nodes!=null,"fit existing");
            Press("ベジェドロー切替");int drawIndex=paper.Shapes.Count;
            Draw(Pos(3000,2000),Pos(3100,2050),Pos(3200,2000));
            Press("ベジェドロー切替");
            Check(paper.Shapes.Count==drawIndex+1 && paper.Shapes[drawIndex].Nodes!=null,"fit draw");
            StartBezier(false);
            nodes.Add(new(new(3300,2200),new(3300,2200),new(3300,2200),false));
            nodes.Add(new(new(3500,2200),new(3500,2200),new(3500,2200),false));
            nodes.Add(new(new(3400,2400),new(3400,2400),new(3400,2400),false));
            ToggleBezierClosed();CommitBezier();
            int closedIndex=paper.Shapes.Count-1;
            selection.Clear();selection.Add((closedIndex,-1));Press("ベジェを副色で塗る");
            Check(paper.Shapes[closedIndex].IsFill && paper.Shapes[closedIndex+1].Nodes!=null,"bezier fill");
            selection.Clear();selection.Add((curveIndex,-1));Press("両端の余りを切除");
            selection.Clear();selection.Add((closedIndex+1,-1));Press("選択ベジェにブラシ設定を適用");
            Press("最前面へ");
            int joinFirst=paper.Shapes.Count;
            StartBezier(false);
            nodes.Add(new(new(3800,2200),new(3800,2200),new(3800,2200),false));
            nodes.Add(new(new(3900,2200),new(3900,2200),new(3900,2200),false));CommitBezier();
            StartBezier(false);
            nodes.Add(new(new(3900,2200),new(3900,2200),new(3900,2200),false));
            nodes.Add(new(new(4000,2200),new(4000,2200),new(4000,2200),false));CommitBezier();
            selection.Clear();selection.Add((joinFirst,-1));selection.Add((joinFirst+1,-1));
            Press("選択したベジェを接続");
            Check(paper.Shapes.Count==joinFirst+1 && paper.Shapes[joinFirst].Nodes!.Count==3,"join");
            StartBezier(false);
            nodes.Add(new(new(2200,3500),new(2200,3500),new(2200,3100),true));
            nodes.Add(new(new(2800,3500),new(2800,3100),new(2800,3500),true));
            CommitBezier();
            Press("丸ペン");spin.Value=12;Draw(Pos(2100,3500),Pos(2900,3500));
            Press("消しゴム");spin.Value=14;Draw(Pos(2500,3170),Pos(2500,3230));
            Press("バケツ");protectEdge.ButtonPressed=true;gap.Select(0);ink.Color=Colors.Red;
            long beforeGap=journal.Revision;
            Draw(Pos(2500,3400));RenderingServer.ForceDraw();
            Check(journal.Revision==beforeGap && paper.At(2500,3400)==0,"V22 open gap");
            gap.Select(3);Draw(Pos(2500,3400));RenderingServer.ForceDraw();
            Check(paper.At(2500,3400)==Colors.Red.ToAbgr32() && paper.At(2500,3100)==0,"V22 closed gap");
            selection.Clear();selection.Add((0,-1));long meshBefore=journal.Revision;
            Press("メッシュプレビュー");Check(meshPreview!=null && journal.Revision==meshBefore,"mesh preview");
            Press("プレビュー取消");Check(meshPreview==null && journal.Revision==meshBefore,"mesh cancel");
            Press("メッシュ変形を適用");Press("取り消し");Press("やり直し");
            Press("丸ペン");spin.Value=12;int warpIndex=paper.Shapes.Count;
            Draw(Pos(3500,3000),Pos(3700,3100));
            selection.Clear();selection.Add((warpIndex,-1));Press("歪みを開始");
            long warpBefore=journal.Revision;
            _Input(new InputEventMouseButton{Position=Pos(3500,3000),ButtonIndex=MouseButton.Left,Pressed=true});
            _Input(new InputEventMouseMotion{Position=Pos(3550,3050)});
            Check(journal.Revision==warpBefore,"warp preview");
            _Input(new InputEventKey{Keycode=Key.Escape,Pressed=true});
            Check(journal.Revision==warpBefore && !warpDrag,"warp cancel");
            selection.Clear();selection.Add((warpIndex,-1));Press("歪みを開始");
            _Input(new InputEventMouseButton{Position=Pos(3500,3000),ButtonIndex=MouseButton.Left,Pressed=true});
            _Input(new InputEventMouseButton{Position=Pos(3550,3050),ButtonIndex=MouseButton.Left,Pressed=false});
            Check(journal.Revision>warpBefore,"warp apply");
            ClearSelection();
            symmetryMode=SymmetryMode.RadialFour;int radialIndex=paper.Shapes.Count;
            Draw(Pos(3100,3200),Pos(3200,3300));
            Check(paper.Shapes.Count==radialIndex+4,"radial copies");
            symmetryMode=SymmetryMode.Off;
            uint originalPixel=layers[0].At(1900,1800);
            Press("右に90度");
            Check(layers[0].At(3199,1900)==originalPixel,"rotate raster");
            Press("左に90度");
            Check(layers[0].At(1900,1800)==originalPixel,"rotate back");
            Press("作品を左右反転");Press("作品を左右反転");
            Check(layers[0].At(1900,1800)==originalPixel,"flip back");
            var digest=VectorFillTrace.Geometry(paper,true);
            Press("ラスタライズ");Check(!paper.IsVector && paper.At(2500,3400)!=0,"rasterize");
            Press("ラスタライズ");
            Press("合成");Check(layers.Count==1 && paper.At(1900,1800)!=0,"merge");
            Press("取り消し");Press("取り消し");
            Check(paper.IsVector && VectorFillTrace.Geometry(paper,true)==digest,"conversion undo");
            void SelectLayer(int index)=>selector.EmitSignal(OptionButton.SignalName.ItemSelected,index);
            Press("複製");var duplicate=paper;
            Check(duplicate.Shapes[0].Id!=layers[1].Shapes[0].Id,"copy identity");
            var copyDigest=VectorFillTrace.Geometry(duplicate,true);
            Press("上へ");Press("下へ");Check(selected==1 && paper==duplicate,"move down");
            Press("上へ");Press("削除");Press("削除復元");Press("削除復元");
            Check(selected==2 && paper==duplicate,"restore position");
            Press("取り消し");Press("やり直し");Check(paper==duplicate,"restore redo");
            Press("削除");Check(VectorFillTrace.Geometry(paper,true)==digest,"original after delete");
            Press("フォルダーを追加");SelectLayer(1);
            Press("選択層をフォルダーへ");Press("フォルダーから出す");Press("選択層をフォルダーへ");
            blend.EmitSignal(OptionButton.SignalName.ItemSelected,1);
            SelectLayer(2);layerLocked.ButtonPressed=true;SelectLayer(1);
            Press("ラスタライズ");Check(paper.IsVector && !CanPaint(),"parent locked");
            SelectLayer(2);layerLocked.ButtonPressed=false;layerVisible.ButtonPressed=false;
            SelectLayer(1);Check(!CanPaint(),"parent hidden");
            SelectLayer(2);layerVisible.ButtonPressed=true;SelectLayer(1);
            SaveWorkFile(false);var log=Path.Combine(LogFolder,workName+".jsonl");
            diagnostics!.Begin("export_start","current=True saved_work=False lost=0");
            var bundle=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult());
            using(var zip=System.IO.Compression.ZipFile.OpenRead(bundle.Path)){
                using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
                var replay=new RasterReplay(zip);
                var wrong=new RasterReplay(zip);
                while(reader.ReadLine() is string row){
                    replay.Read(row);Check(replay.Problem=="",replay.Problem);
                    wrong.Read(row.Replace("color=FF0000FF","color=FF000000"));
                }
                Check(replay.Layers.Count==3 && replay.Canvas.FolderId==replay.Layers[2].GroupId && replay.Canvas.BlendMode==LayerBlend.Multiply && replay.Ready && replay.VectorActions==18 && replay.Pastes==1 && replay.Cuts==1 && replay.Samples==2 && replay.Contacts==1 && replay.SmoothEdits==2 &&
                    VectorFillTrace.Geometry(replay.Canvas,true)==digest && wrong.Problem=="sample_color","studio replay "+wrong.Problem);
            }
            OpenWork(Path.Combine(WorkFolder,workName+".mmp"));
            Check(layers.Count==3 && layers[0].At(1900,1800)!=0 && digest==VectorFillTrace.Geometry(paper,true),"reload");
            blend.EmitSignal(OptionButton.SignalName.ItemSelected,2);
            Press("複製");
            var secondDigest=VectorFillTrace.Geometry(paper,true);
            Check(secondDigest!=copyDigest,"independent copies");
            diagnostics!.Begin("export_start","current=True saved_work=False lost=0");
            var reopened=LogBundle.Create(WorkRoot,workName,false,diagnostics.SnapshotLength().GetAwaiter().GetResult(),includeBases:true);
            using(var zip=System.IO.Compression.ZipFile.OpenRead(reopened.Path)){
                using var reader=new StreamReader(zip.GetEntry(workName+".jsonl")!.Open());
                RasterReplay? replay=null;
                while(reader.ReadLine() is string row){
                    using var doc=System.Text.Json.JsonDocument.Parse(row);
                    if(doc.RootElement.GetProperty("event").GetString()=="session")replay=new RasterReplay(zip);
                    replay?.Read(row);
                }
                Check(replay!=null && replay.Ready && replay.Canvas.BlendMode==LayerBlend.Screen &&
                    replay.Canvas.FolderId==replay.Layers[3].GroupId && VectorFillTrace.Geometry(replay.Canvas,true)==secondDigest,
                    "reopened replay "+replay?.Problem);
            }
            EndLog();var content=File.ReadAllText(log);
            Check(content.Contains("layer_drag") && content.Contains("reason=nothing_deleted"),"layer gesture log");
            Check(content.Contains("rejected reason=vector_required") && content.Contains("changed reason=merged") &&
                content.Contains("changed reason=rasterized"),"conversion log");
            foreach(string key in new[]{"connected_selection_v1","smooth_cancel","smooth_brush_v1","smooth_last_v1","color_pick_v1","unchanged reason=color_sample","saved reason=work_file","loaded reason=work_file"})
                Check(content.Contains(key),key);
            var operations=new System.Collections.Generic.HashSet<long>();
            foreach(var row in File.ReadLines(log)){
                using var doc=System.Text.Json.JsonDocument.Parse(row);
                var item=doc.RootElement;
                var kind=item.GetProperty("event").GetString();
                if(kind=="smooth_start")operations.Add(item.GetProperty("op").GetInt64());
                if(kind is "smooth_cancel" or "smooth_brush_v1")Check(operations.Remove(item.GetProperty("op").GetInt64()),"smooth owner");
            }
            Check(operations.Count==0,"pending smooth");
            string originalName=paper.Name;
            layerRows.EmitSignal(ItemList.SignalName.ItemActivated,(long)(layers.Count-1-selected));
            Check(renameDialog.Visible && renameInput.Text==originalName,"rename open");
            renameInput.Text="線画";renameDialog.EmitSignal(AcceptDialog.SignalName.Confirmed);renameDialog.Hide();
            Check(paper.Name=="線画","rename confirm");
            Press("取り消し");Check(paper.Name==originalName,"rename undo");
            GD.Print("V22 PASS ",log);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}






