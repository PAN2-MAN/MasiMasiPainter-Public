using Godot;
using System;
using System.Collections.Generic;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private readonly SpinBox regionAmount=new(){MinValue=1,MaxValue=500,Value=1,TooltipText="拡張・縮小する幅（px）"};
    private ulong regionStart;
    private Paper.Clip? rasterClipboard;
    private bool AlphaBlocked(string action){
        if(!paper.AlphaLock)return false;
        status.Text="移動・変形・消去にはαロックを解除してください";
        diagnostics?.Write("region_rejected",0,action+" alpha_lock");
        Result("rejected","alpha_lock");return true;
    }
    private void TransferRegion(string action,int dx=0,int dy=0){
        regionStart=Time.GetTicksUsec();
        diagnostics?.Write("region_start",0,$"{action} dx={dx} dy={dy}");
        if(action=="paste"){
            if(rasterClipboard==null){status.Text="コピーがありません";Result("rejected","empty_paste");return;}
            if(layers.Count>=100){status.Text="レイヤーは100枚までです";Result("rejected","layer_limit");return;}
            var parent=paper.IsFolder?paper.GroupId:paper.FolderId;
            if(layers.Exists(l=>l.IsFolder&&l.GroupId==parent&&l.Locked)){
                status.Text="フォルダーがロックされています";Result("rejected","folder_locked");return;
            }
            int index=selected+(paper.IsFolder?0:1);
            var pasted=new Paper(false,paper.Width,paper.Height){Name="貼り付け",FolderId=parent};
            int changed=pasted.PlaceRegion(rasterClipboard,dx,dy,false);
            if(changed==0){status.Text="貼り付ける画素がありません";Result("unchanged","empty_pixels");return;}
            diagnostics?.Write("raster_paste_v1",0,$"target={index} layer={pasted.GroupId:N} pixels={changed} dx={dx} dy={dy}");
            LayerChange(()=>{layers.Insert(index,pasted);selected=index;});
            ReportRegion("paste",changed);return;
        }
        if(action=="copy"&&paper.IsFolder){
            var merged=Paper.FolderClip(layers,paper);
            if(merged==null){status.Text="フォルダー内に表示中の描画がありません";Result("rejected","empty_folder");return;}
            rasterClipboard=merged;
            diagnostics?.Write("folder_copy_v1",(Time.GetTicksUsec()-regionStart)/1000.0,$"{paper.GroupId:N} {merged.Left} {merged.Top} {merged.W} {merged.H}");
            status.Text="フォルダーの表示内容をコピーしました";Result("changed","folder_copy");return;
        }
        if(action!="copy"&&AlphaBlocked(action))return;
        if(paper.IsFolder||paper.IsVector||(!CanPaint()&&action!="copy")){
            Result("rejected",BlockedLayer()??"wrong_layer");return;
        }
        if(action=="copy"&&GridTool&&gridPreview!=null&&gridClip!=null){
            var preview=paper.PreviewClip(gridClip,gridPreview);
            if(preview==null){status.Text="変形範囲を確認してください";Result("rejected","invalid_grid");return;}
            rasterClipboard=preview;
            if(diagnostics!=null){
                for(int i=0;i<gridPreview.Length;i+=64){
                    byte[] data=new byte[Math.Min(64,gridPreview.Length-i)*8];
                    for(int j=0;j<data.Length/8;j++){
                        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(j*8),gridPreview[i+j].X);
                        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(j*8+4),gridPreview[i+j].Y);
                    }
                    diagnostics.Write("preview_grid_v1",0,Convert.ToBase64String(data));
                }
                diagnostics.Write("preview_copy_v2",(Time.GetTicksUsec()-regionStart)/1000.0,$"{paper.GroupId:N} {gridPreview.Length} {preview.W} {preview.H}");
            }
            status.Text="変形中の表示をコピーしました";Result("changed","preview_copy");return;
        }
        var clip=paper.CopyRegion();
        if(clip==null){status.Text="範囲を選択してください";Result("rejected","empty_"+action);return;}
        if(action is "copy" or "cut"){
            diagnostics?.Write("raster_clip_v1",0,$"{action} source={paper.GroupId:N} x={clip.Left} y={clip.Top} w={clip.W} h={clip.H}");
            if(action=="cut"){
                int erased=paper.RegionPaint(new InkStyle(0,255,Tip.Round,1,0),true,hardCut:true);
                if(erased>0)rasterClipboard=clip;
                ReportRegion("cut",erased);return;
            }
            rasterClipboard=clip;status.Text="選択範囲をコピーしました";Result("changed","copy");return;
        }
        diagnostics?.Write("region_move_v1",0,$"{action} {dx} {dy}");
        ReportRegion(action,paper.PlaceRegion(clip,dx,dy,true,action=="flip_x",action=="flip_y"));
    }
    private readonly List<InkPoint> regionVertices=new();
    private bool PolygonActive=>!paper.IsVector&&regionTool=="通常選択"&&lassoPaint&&regionShape.Selected==5;
    private void ClosePolygon(){
        if(!PolygonActive||regionVertices.Count<3){status.Text="頂点を3つ以上指定してください";Result("rejected","short_polygon");return;}
        SetRegion(new[]{"replace","add","subtract"}[regionMode.Selected],regionVertices);
        regionVertices.Clear();QueueRedraw();
    }
    private string regionTool="paint";
    private readonly CheckBox gradientMiddle=new(){Text="中間色を使う"};
    private readonly ColorPickerButton middleColor=new(){Color=Colors.White,EditAlpha=false};
    private readonly SpinBox middlePosition=new(){MinValue=1,MaxValue=99,Value=50};
    private readonly CheckBox retainRegion=new(){Text="他のツールへ切り替えても選択範囲を保持",ButtonPressed=true};
    private readonly OptionButton regionShape=new(),regionMode=new();
    private readonly CheckBox regionErase=new(){Text="透明で消去"},radialFill=new(){Text="円形"},reverseFill=new(){Text="色の向きを反転"},useSecond=new(){Text="メイン色 → サブ色"};
    private readonly ColorPickerButton secondInk=new(){Color=Colors.White,EditAlpha=false};
    private System.Collections.BitArray? maskOwner;
    private ImageTexture? maskView;
    private void StartRegion(string name){
        StartLasso();secondInk.Color=secondary.Color;regionTool=name;ShowOptions(name);
        status.Text=name=="グラデ"?"始点から終点へドラッグ":"囲んで範囲を選択";
    }
    private readonly VBoxContainer tonePanel=new(),toneSettings=new();
    private readonly CheckBox enableTone=new(){Text="スクリーントーン"};
    private readonly SpinBox toneCount=new(){MinValue=1,MaxValue=1000,Value=40},toneDensity=new(){MinValue=0,MaxValue=100,Value=20};
    private readonly OptionButton toneShape=new();
    private void AddRegionControls(){
        Put(options["投げ縄塗り"],tonePanel);Put(tonePanel,enableTone);Put(tonePanel,toneSettings);
        toneSettings.Visible=false;
        void SyncTone(){
            toneSettings.Visible=enableTone.ButtonPressed&&!regionErase.ButtonPressed;
            enableTone.Disabled=regionErase.ButtonPressed;
            lassoBorder.Disabled=!paper.IsVector&&(toneSettings.Visible||regionErase.ButtonPressed);
        }
        enableTone.Toggled+=_=>SyncTone();
        regionErase.Toggled+=_=>SyncTone();
        tonePanel.VisibilityChanged+=SyncTone;
        foreach(var name in new[]{"丸","四角","ひし形","星","ハート","十字"})toneShape.AddItem(name);
        Put(toneSettings,toneShape);
        Put(toneSettings,new Label{Text="短辺の網点数"});Put(toneSettings,toneCount);
        Put(toneSettings,new Label{Text="濃度（%）"});Put(toneSettings,toneDensity);
        Put(options["投げ縄塗り"],regionErase);
        var section=options["通常選択"];
        Put(section,retainRegion);
        foreach(string label in new[]{"投げ縄","四角","丸","自動選択（同色）","移動（ドラッグ）","多角形","拡大縮小・回転","自由変形","メッシュ変形","歪み"})regionShape.AddItem(label);
        foreach(string label in new[]{"置換","追加","削除"})regionMode.AddItem(label);
        Put(section,regionShape);Put(section,regionMode);
        var close=Btn(section,"多角形を閉じる",ClosePolygon);
        var back=Btn(section,"頂点を戻す",()=>{
            if(regionVertices.Count==0){Result("rejected","no_vertex");return;}
            regionVertices.RemoveAt(regionVertices.Count-1);Result("changed","remove_vertex");QueueRedraw();
        });
        close.Visible=back.Visible=false;
        regionShape.ItemSelected+=i=>{
            regionVertices.Clear();close.Visible=back.Visible=i==5;QueueRedraw();
            status.Text=i switch{3=>"同じ色が続く場所をタップ",4=>"選択した絵をドラッグ",5=>"頂点をタップし、多角形を閉じるを押します",_=>"囲んで範囲を選択"};
            diagnostics?.Write("region_shape",0,i.ToString());
        };
        AddTransformControls(section);
        foreach(var pair in new[]{("全選択","all"),("不透明部分を選択","opaque"),("選択を反転","invert"),("選択解除","clear")})
            Btn(section,pair.Item1,()=>SetRegion(pair.Item2,null));
        Put(section,regionAmount);
        Btn(section,"選択範囲を拡張",()=>SetRegion("grow",null));
        Btn(section,"選択範囲を縮小",()=>SetRegion("shrink",null));
        Btn(section,"選択範囲を塗る",()=>PaintSelection(false));
        Btn(section,"選択範囲を消去",()=>PaintSelection(true));
        foreach(var pair in new[]{("コピー","copy"),("カット","cut"),("貼り付け","paste"),("左右反転","flip_x"),("上下反転","flip_y")})
            Btn(section,pair.Item1,()=>TransferRegion(pair.Item2));
        var gradient=options["グラデ"];
        secondInk.ColorChanged+=c=>secondary.Color=c;Put(gradient,radialFill);Put(gradient,useSecond);Put(gradient,secondInk);Put(gradient,reverseFill);Put(gradient,gradientMiddle);Put(gradient,middleColor);Put(gradient,middlePosition);
        Btn(gradient,"選択解除",()=>SetRegion("clear",null));
    }
    private void SetRegion(string mode,List<InkPoint>? points){
        if(paper.IsVector||paper.IsFolder||(points is {Count:<3}&&regionShape.Selected!=3)){Result("rejected","invalid_region");return;}
        CancelTap();ResetGrid();var started=Time.GetTicksUsec();var previous=paper.Region;
        if(mode is "grow" or "shrink"){
            if(paper.Region==null){Result("rejected","no_selection");status.Text="先に範囲を選択してください";return;}
            paper.ResizeRegion((int)regionAmount.Value*(mode=="grow"?1:-1));
        }else if(points!=null&&regionShape.Selected==3){
            if(!paper.SelectConnected((int)points[0].X,(int)points[0].Y,mode,(int)regionTolerance.Value,selectEmpty.ButtonPressed)){
                status.Text="近くに選択できる描画がありません";Result("rejected","no_nearby_ink");return;
            }
        }else paper.SelectRegion(mode,points,regionShape.Selected==0);maskOwner=null;maskView=null;
        if(diagnostics!=null){
            int count=points?.Count??0;
            for(int i=0;i<count;i+=64){
                byte[] data=new byte[Math.Min(64,count-i)*8];
                for(int k=0;k<data.Length/8;k++){
                    var pt=points![i+k];
                    System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(k*8),pt.X);
                    System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(k*8+4),pt.Y);
                }
                diagnostics.Write("select_points_v1",0,Convert.ToBase64String(data));
            }
            diagnostics.Write("select_apply_v4",0,$"{mode} {count} {regionShape.Selected} {(int)regionTolerance.Value} {selectEmpty.ButtonPressed} {(int)regionAmount.Value}");
        }
        bool changed=paper.RememberRegion(previous);
        status.Text=paper.Region==null?"選択解除":"範囲を選択中";
        diagnostics?.Write("region_select",0,$"mode={mode} points={points?.Count??0} shape={regionShape.Selected} tolerance={regionTolerance.Value} transparent={selectEmpty.ButtonPressed} us={Time.GetTicksUsec()-started}");Result(changed?"changed":"unchanged",mode);
        QueueRedraw();
    }
    private void PaintSelection(bool erase){
        if(!CanPaint()||paper.Region==null){status.Text="選択範囲とレイヤーを確認してください";diagnostics?.Write("region_rejected",0,BlockedLayer()??"no_selection");Result("rejected",BlockedLayer()??"no_selection");return;}
        regionStart=Time.GetTicksUsec();diagnostics?.Write("region_start",0,erase?"erase":"fill");
        var style=new InkStyle(ink.Color.ToAbgr32(),(byte)Math.Round(alpha.Value*2.55),Tip.Round,width,0);
        if(erase&&AlphaBlocked("erase"))return;
        diagnostics?.Write("selection_paint_v1",0,$"{style.Color} {style.Alpha} {erase}");
        ReportRegion(erase?"erase":"fill",paper.RegionPaint(style,erase));
    }
    private void ReportRegion(string action,int count){
        status.Text=$"{count} px";
        diagnostics?.Write("region_paint",0,$"action={action} changed={count} us={Time.GetTicksUsec()-regionStart} revision={journal.Revision}");
        Result(count>0?"changed":"unchanged",action);UpdateThumbnail();QueueRedraw();
    }
    private List<InkPoint> RegionOutline(){
        if(lassoPoints.Count<2||paper.IsVector)return lassoPoints;
        var a=lassoPoints[0];var b=lassoPoints[^1];
        if(regionTool=="グラデ"||regionTool=="通常選択"&&regionShape.Selected==4)return new(){a,b};
        if(regionTool!="通常選択"||regionShape.Selected==0)return lassoPoints;
        if(regionShape.Selected==1)return new(){a,a with{X=b.X},b,b with{X=a.X},a};
        var points=new List<InkPoint>();
        for(int i=0;i<=128;i++){
            float t=MathF.Tau*i/128;
            points.Add(a with {X=(a.X+b.X+(b.X-a.X)*MathF.Cos(t))/2,Y=(a.Y+b.Y+(b.Y-a.Y)*MathF.Sin(t))/2});
        }
        return points;
    }
    private void FinishRegion(InkStyle fill,InkStyle? border){
        regionStart=Time.GetTicksUsec();diagnostics?.Write("region_start",0,regionTool);
        var points=RegionOutline();
        if(regionTool=="通常選択"&&regionShape.Selected==4){
            var delta=AxisDelta(new(points[^1].X-points[0].X,points[^1].Y-points[0].Y));
            TransferRegion("move",(int)Math.Round(delta.X),(int)Math.Round(delta.Y));return;
        }
        if(regionTool=="通常選択"){SetRegion(new[]{"replace","add","subtract"}[regionMode.Selected],points);return;}
        if(regionTool=="グラデ"){
            var style=fill with{Color=ink.Color.ToAbgr32()};
            uint? second=useSecond.ButtonPressed?secondInk.Color.ToAbgr32():null;
            uint? middle=gradientMiddle.ButtonPressed&&useSecond.ButtonPressed?middleColor.Color.ToAbgr32():null;
            float position=(float)middlePosition.Value/100;
            diagnostics?.Write("gradient_apply_v1",0,Paper.GradientCode(style,points[0],points[^1],second,radialFill.ButtonPressed,reverseFill.ButtonPressed,middle,position));
            ReportRegion("gradient",paper.RegionPaint(style,from:points[0],to:points[^1],second:second,radial:radialFill.ButtonPressed,
                reverse:reverseFill.ButtonPressed,middle:middle,middleAt:position));return;
        }
        if(regionErase.ButtonPressed&&AlphaBlocked("lasso_erase"))return;
        if(enableTone.ButtonPressed&&!regionErase.ButtonPressed){
            if(points.Count<3){Result("rejected","short_tone");return;}
            if(diagnostics!=null){
                diagnostics.Write("tone_v2",0,FormattableString.Invariant($"{selected} {toneShape.Selected} {(int)toneCount.Value} {(int)toneDensity.Value} {fill.Color} {fill.Alpha} {points.Count}"));
                for(int i=0;i<points.Count;i+=64){
                    var block=new byte[Math.Min(64,points.Count-i)*8];
                    for(int j=0;j<block.Length/8;j++){
                        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(block.AsSpan(j*8),points[i+j].X);
                        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(block.AsSpan(j*8+4),points[i+j].Y);
                    }
                    diagnostics.Write("tone_points",0,Convert.ToBase64String(block));
                }
            }
            var tone=new ScreenTone(paper.Width,paper.Height,(int)toneCount.Value,(int)toneDensity.Value,toneShape.Selected);
            ReportRegion("tone",paper.RegionPaint(fill,polygon:points,tone:tone,nonZero:true));
        }else {
            if(diagnostics!=null&&points.Count>=3){
                diagnostics.Write("lasso_fill_v1",0,FormattableString.Invariant($"{selected} {fill.Color} {fill.Alpha} {regionErase.ButtonPressed} {border.HasValue} {border?.Color??0} {width:R} {points.Count}"));
                for(int i=0;i<points.Count;i+=64){
                    var block=new byte[Math.Min(64,points.Count-i)*8];
                    for(int j=0;j<block.Length/8;j++){
                        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(block.AsSpan(j*8),points[i+j].X);
                        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(block.AsSpan(j*8+4),points[i+j].Y);
                    }
                    diagnostics.Write("lasso_fill_points_v1",0,Convert.ToBase64String(block));
                }
            }
            ReportRegion("lasso",paper.RegionPaint(fill,regionErase.ButtonPressed,points,border:border,nonZero:true));
        }
    }
    private void TestRegion(){
        try{
            testFolder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"R01",Guid.NewGuid().ToString("N"));
            layers.Clear();layers.Add(new Paper(false,256,256));selected=0;RefreshLayers();StartLog();
            var rect=new List<InkPoint>{new(20,20,1,1),new(220,20,1,1),new(220,220,1,1),new(20,220,1,1)};
            SetRegion("replace",rect);PaintSelection(false);
            if(paper.At(100,100)==0||paper.At(10,10)!=0)throw new Exception("fill");
            paper.Travel(false);if(paper.At(100,100)!=0)throw new Exception("undo");
            paper.Travel(true);if(paper.At(100,100)==0)throw new Exception("redo");
            PaintSelection(true);if(paper.At(100,100)!=0)throw new Exception("erase");
            paper.FillConnected(100,100,255,255);
            if(paper.At(100,100)==0||paper.At(10,10)!=0)throw new Exception("bucket");
            paper.Begin(255,255);paper.Line(5,80,5,90,80,5,Tip.Round);paper.End();
            if(paper.At(10,80)!=0)throw new Exception("brush");
            SetRegion("subtract",rect);PaintSelection(true);
            if(paper.At(100,100)==0)throw new Exception("subtract");
            SetRegion("add",rect);PaintSelection(true);
            SetRegion("clear",null);PaintSelection(false);
            var style=new InkStyle(255,255,Tip.Round,12,0);
            paper.RegionPaint(style,polygon:rect);
            if(paper.At(50,50)==0||paper.At(10,10)!=0)throw new Exception("lasso");
            regionShape.Selected=3;SetRegion("replace",rect);
            if(!paper.Region![100*256+100]||paper.Region[0])throw new Exception("connected");
            SetRegion("grow",null);if(!paper.Region[100*256+19])throw new Exception("grow");
            SetRegion("shrink",null);if(paper.Region[100*256+19])throw new Exception("shrink");
            paper.Begin(255,255);paper.AirStamp(10,10,5,1,.5f,new());paper.End();
            if(paper.At(10,10)!=0)throw new Exception("airbrush");
            paper.SelectRegion("opaque");paper.SelectRegion("invert");
            paper.RegionPaint(style,from:rect[0],to:rect[1],second:0xff00);
            if(paper.At(5,5)==paper.At(245,5)||paper.At(100,100)!=0xff0000ffu)throw new Exception("gradient");
            var gradientA=new Paper(false,256,128);var gradientB=new Paper(false,256,128);
            var gs=new InkStyle(0xff0000ff,255,Tip.Round,1,0);
            var ga=new InkPoint(0,0,1,1);var gb=new InkPoint(100,0,1,1);
            gradientA.RegionPaint(gs,from:ga,to:gb,second:0xffff0000,middle:0xff00ff00);
            gradientB.ReplayGradient(Paper.GradientCode(gs,ga,gb,0xffff0000,false,false,0xff00ff00,.5f));
            if(gradientA.Difference(gradientB)!=0||((gradientA.At(49,0)>>8)&255)<250)throw new Exception("gradient replay");
            retainRegion.ButtonPressed=false;
            ShowOptions("通常選択");
            regionShape.Selected=1;SetRegion("replace",rect);
            ShowOptions("ブラシ");
            if(paper.Region!=null)throw new Exception("retention off");
            retainRegion.ButtonPressed=true;ShowOptions("通常選択");SetRegion("replace",rect);
            ShowOptions("ブラシ");
            if(paper.Region==null)throw new Exception("retention on");
            regionShape.Selected=1;SetRegion("replace",rect);TransferRegion("copy");
            TransferRegion("move",10,0);
            if(paper.At(25,50)!=0||paper.At(30,50)==0)throw new Exception("move");
            paper.Travel(false);if(paper.At(25,50)==0)throw new Exception("move undo");
            var dest=new Paper(false,256,256);
            dest.PlaceRegion(rasterClipboard!,-30,0,false,true);
            if(dest.At(0,50)==0||dest.At(200,50)!=0)throw new Exception("clipped paste");
            StartRegion("通常選択");regionShape.Selected=5;regionVertices.AddRange(rect);ClosePolygon();
            if(regionVertices.Count!=0||!paper.Region![100*256+100]||paper.Region[0])throw new Exception("polygon");
            TestRegionTransform();paper.Locked=true;if(paper.RegionPaint(style)!=0)throw new Exception("locked");
            EndLog();GD.Print("R01 PASS "+testFolder);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
    private void DrawRegion(){
        DrawGridPreview();if(PolygonActive)for(int i=0;i<regionVertices.Count;i++){
            var p=regionVertices[i];var pos=new Vector2(p.X,p.Y);
            DrawCircle(pos,3/CanvasScale,Colors.DeepSkyBlue);
            if(i>0)DrawLine(new(regionVertices[i-1].X,regionVertices[i-1].Y),pos,Colors.DeepSkyBlue,1/CanvasScale);
        }
        if(paper.Region is not {} mask)return;
        if(maskOwner!=mask){
            int w=paper.Width,h=paper.Height;
            var bytes=new byte[w*h*2];
            for(int i=0;i<mask.Length;i++)if(mask[i])bytes[i*2]=bytes[i*2+1]=255;
            maskView=ImageTexture.CreateFromImage(Image.CreateFromData(w,h,false,Image.Format.La8,bytes));
            maskOwner=mask;
        }
        DrawTexture(maskView!,Vector2.Zero,new Color(.2f,.5f,1,.13f));
    }
}
