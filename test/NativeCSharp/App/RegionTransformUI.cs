using System;
using Godot;
using MasiMasiPainter.Core;
using Point=System.Numerics.Vector2;
namespace MasiMasiPainter.App;

public partial class Main
{
    private readonly SpinBox regionScaleX=new(){MinValue=1,MaxValue=1000,Value=100},
        regionScaleY=new(){MinValue=1,MaxValue=1000,Value=100},
        regionAngle=new(){MinValue=-360,MaxValue=360},regionTolerance=new(){MaxValue=100};
    private readonly CheckBox selectEmpty=new(){Text="透明部分も選択",ButtonPressed=true};
    private Point[]? gridPreview;
    private Paper.Clip? gridClip;
    private int gridIndex=-1;
    private readonly SpinBox meshCount=new(){MinValue=1,MaxValue=12,Value=3},warpRange=new(){MinValue=1,MaxValue=6000,Value=300};
    private Point[]? warpBaseline;
    private Point warpAnchor;
    private readonly CheckBox axisOnly=new(){Text="水平・垂直に制限",Visible=false};
    private Point shift,initialShift;
    private float startX,startY,startAngle;
    private Point AxisDelta(Point d)=>!axisOnly.ButtonPressed?d:Math.Abs(d.X)>=Math.Abs(d.Y)?new(d.X,0):new(0,d.Y);
    private ImageTexture? gridTexture;
    private void ResetGrid(){shift=default;gridTexture=null;warpBaseline=null;gridPreview=null;gridClip=null;gridIndex=-1;QueueRedraw();}
    private void AddTransformControls(VBoxContainer section){
        var auto=Put(section,new VBoxContainer{Visible=false});
        Put(auto,new Label{Text="自動選択の許容差（%）"});Put(auto,regionTolerance);Put(auto,selectEmpty);
        var transform=Put(section,new VBoxContainer{Visible=false});
        Put(section,axisOnly);
        foreach(var (title,field) in new[]{("横倍率（%）",regionScaleX),("縦倍率（%）",regionScaleY),("回転（度）",regionAngle)}){
            Put(transform,new Label{Text=title});Put(transform,field);
            field.ValueChanged+=_=>{if(regionShape.Selected==6)PrepareGrid();};
        }
        var mesh=Put(section,new VBoxContainer{Visible=false});
        Put(mesh,new Label{Text="メッシュ分割数"});Put(mesh,meshCount);
        meshCount.ValueChanged+=_=>{if(regionShape.Selected==8)PrepareGrid();};
        var warp=Put(section,new VBoxContainer{Visible=false});
        Put(warp,new Label{Text="歪みの半径（px）"});Put(warp,warpRange);
        var buttons=Put(section,new VBoxContainer{Visible=false});
        Btn(buttons,"変形を確定",ApplyGrid);
        Btn(buttons,"変形を取消",()=>{ResetGrid();Result("cancelled","transform");});
        regionShape.ItemSelected+=i=>{
            ResetGrid();auto.Visible=i==3;transform.Visible=i==6;buttons.Visible=i>=6;
            mesh.Visible=i==8;warp.Visible=i==9;
            axisOnly.Visible=i==4||i==6;
            if((i==4||i>=6)&&AlphaBlocked("transform"))return;
            if((i==4||i>=6)&&paper.Region==null&&CanPaint()&&!paper.IsVector&&paper.Pixels.Count>0)SetRegion("opaque",null);
            if(i>=6)PrepareGrid();
        };
    }
    private bool PrepareGrid(){
        if(AlphaBlocked("transform"))return false;
        if(!CanPaint()||paper.IsVector||paper.IsFolder){Result("rejected",BlockedLayer()??"invalid_layer");return false;}
        gridClip??=paper.CopyRegion();
        if(gridClip==null){status.Text="先に絵を囲んで選択してください";Result("rejected","no_selection");return false;}
        bool scale=regionShape.Selected==6;
        gridPreview=Paper.RegionGrid(gridClip,scale?(float)regionScaleX.Value/100:1,
            scale?(float)regionScaleY.Value/100:1,scale?(float)regionAngle.Value:0,
            regionShape.Selected switch{8=>(int)meshCount.Value,9=>12,_=>2});
        if(scale)for(int i=0;i<gridPreview.Length;i++)gridPreview[i]+=shift;
        status.Text=scale?"四隅で倍率と回転、内側で移動して確定":regionShape.Selected==9?"歪ませる場所をドラッグして確定":"青い点をドラッグして確定";
        QueueRedraw();return true;
    }
    private void ApplyGrid(){
        using var operation=diagnostics is {Current:0} log?log.Use(log.Begin("attempt","region_transform")):default;
        if(AlphaBlocked("transform"))return;
        if(gridPreview==null||gridClip==null){if(!PrepareGrid())return;}
        regionStart=Time.GetTicksUsec();
        diagnostics?.Write("region_start",0,$"transform mode={regionShape.Selected} grid={string.Join(" ",gridPreview!)}");
        if(!CanPaint()){Result("rejected",BlockedLayer()??"blocked");return;}
        var transformed=paper.PreviewClip(gridClip!,gridPreview!);
        if(transformed==null){status.Text="変形が折り返すか、範囲が画面外です";Result("rejected","invalid_grid");return;}
        if(diagnostics!=null){
            for(int i=0;i<gridPreview!.Length;i+=64){
                byte[] bytes=new byte[Math.Min(64,gridPreview.Length-i)*8];
                for(int j=0;j<bytes.Length/8;j++){
                    System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(j*8),gridPreview[i+j].X);
                    System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(j*8+4),gridPreview[i+j].Y);
                }
                diagnostics.Write("preview_grid_v1",0,Convert.ToBase64String(bytes));
            }
            diagnostics.Write("transform_apply_v2",0,$"{paper.GroupId:N} {gridPreview.Length}");
        }
        int delta=paper.PlaceRegion(transformed,0,0,true);
        ResetGrid();ReportRegion("transform",delta);
    }
    private bool GridTool=>!paper.IsVector&&regionTool=="通常選択"&&regionShape.Selected>=6;
    private bool GridPointer(InputEvent e){
        if(!GridTool)return false;
        if(e is InputEventMouseButton b&&b.ButtonIndex==MouseButton.Left){
            gridIndex=-1;warpBaseline=null;
            if(b.Pressed&&View.HasPoint(b.Position)&&(gridPreview!=null||PrepareGrid())){
                var p=(b.Position-Origin)/CanvasScale;
                if(regionShape.Selected==9){
                    warpAnchor=new(p.X,p.Y);warpBaseline=(Point[])gridPreview!.Clone();return true;
                }
                if(regionShape.Selected==6){
                    var g=gridPreview!;
                    warpAnchor=new(p.X,p.Y);initialShift=shift;
                    startX=(float)regionScaleX.Value;startY=(float)regionScaleY.Value;startAngle=(float)regionAngle.Value;
                    float limit=Math.Min(26/CanvasScale,Point.Distance(g[0],g[4])*.48f);
                    for(int i=0;i<9;i+=2){
                        if(i==4)continue;
                        float distance=Point.Distance(g[i],warpAnchor);
                        if(distance<=limit){limit=distance;gridIndex=i;}
                    }
                    var local=Point.Transform(warpAnchor-g[4],System.Numerics.Matrix3x2.CreateRotation(-startAngle*MathF.PI/180));
                    if(gridIndex<0&&(Math.Abs(local.X)>gridClip!.W*startX/200||Math.Abs(local.Y)>gridClip.H*startY/200)){
                        Result("ignored","outside_transform");return true;
                    }
                    warpBaseline=(Point[])g.Clone();
                    diagnostics?.Write("grid_drag",0,$"handle={gridIndex} axis={axisOnly.ButtonPressed}");
                    return true;
                }
                float best=26/CanvasScale;
                for(int i=0;i<gridPreview!.Length;i++){
                    if(regionShape.Selected==7&&(i%2!=0||i==4))continue;
                    var q=gridPreview![i];float dist=p.DistanceTo(new(q.X,q.Y));
                    if(dist<best){best=dist;gridIndex=i;}
                }
                if(gridIndex<0)Result("ignored","outside_handle");
            }
            return true;
        }
        if(e is InputEventMouseMotion drag&&warpBaseline!=null&&gridPreview!=null){
            var p=(drag.Position-Origin)/CanvasScale;
            var delta=new Point(p.X,p.Y)-warpAnchor;
            if(regionShape.Selected==6){
                if(gridIndex<0)shift=initialShift+AxisDelta(delta);
                else{
                    var a=warpAnchor-warpBaseline[4];var end=a+delta;
                    float factor=end.Length()/Math.Max(.001f,a.Length());
                    float turn=MathF.Atan2(a.X*end.Y-a.Y*end.X,Point.Dot(a,end))*180/MathF.PI;
                    regionScaleX.SetValueNoSignal(Math.Clamp(startX*factor,1,1000));
                    regionScaleY.SetValueNoSignal(Math.Clamp(startY*factor,1,1000));
                    regionAngle.SetValueNoSignal((startAngle+turn)%360);
                }
                PrepareGrid();return true;
            }
            float radius=(float)warpRange.Value;
            for(int i=0;i<gridPreview.Length;i++){
                float weight=Math.Max(0,1-Point.DistanceSquared(warpAnchor,warpBaseline[i])/(radius*radius));
                gridPreview[i]=warpBaseline[i]+delta*weight*weight;
            }
            QueueRedraw();return true;
        }
        if(e is InputEventMouseMotion m&&gridIndex>=0&&gridPreview!=null){
            var p=(m.Position-Origin)/CanvasScale;
            gridPreview[gridIndex]=new(p.X,p.Y);
            if(regionShape.Selected==7){
                var g=gridPreview;
                g[1]=(g[0]+g[2])/2;g[3]=(g[0]+g[6])/2;g[5]=(g[2]+g[8])/2;
                g[7]=(g[6]+g[8])/2;g[4]=(g[1]+g[7])/2;
            }
            QueueRedraw();
        }
        return true;
    }
    private static Vector2 GridUV(int index,int stride)=>new((index%stride)/(float)(stride-1),(index/stride)/(float)(stride-1));
    private static ImageTexture ClipTexture(Paper.Clip clip){
        using var image=ClipImage(clip);
        return ImageTexture.CreateFromImage(image);
    }
    private static Image ClipImage(Paper.Clip clip){
        float scale=Math.Min(1,1536f/Math.Max(clip.W,clip.H));
        int w=Math.Max(1,(int)(clip.W*scale)),h=Math.Max(1,(int)(clip.H*scale));
        var bytes=new byte[w*h*4];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int i=(y*clip.H/h)*clip.W+x*clip.W/w;
            if(!clip.Selected[i])continue;
            uint c=clip.Ink[i];int j=(y*w+x)*4;
            bytes[j]=(byte)c;bytes[j+1]=(byte)(c>>8);bytes[j+2]=(byte)(c>>16);bytes[j+3]=(byte)(c>>24);
        }
        return Image.CreateFromData(w,h,false,Image.Format.Rgba8,bytes);
    }
    private void DrawGridPreview(){
        if(!GridTool||gridPreview==null)return;
        Vector2 At(int i)=>new(gridPreview[i].X,gridPreview[i].Y);
        int stride=(int)Math.Sqrt(gridPreview.Length);
        gridTexture??=ClipTexture(gridClip!);
        Vector2 UV(int i)=>GridUV(i,stride);
        var vertices=new Vector2[3];var uv=new Vector2[3];var colors=new[]{new Color(1,1,1,.78f)};
        void Triangle(int a,int b,int c){
            vertices[0]=At(a);vertices[1]=At(b);vertices[2]=At(c);
            if(Math.Abs((vertices[1]-vertices[0]).Cross(vertices[2]-vertices[0]))<.00001f)return;
            uv[0]=UV(a);uv[1]=UV(b);uv[2]=UV(c);
            DrawPolygon(vertices,colors,uv,gridTexture);
        }
        for(int i=0;i<gridPreview.Length-stride;i++){
            if(i%stride==stride-1)continue;
            Triangle(i,i+1,i+stride+1);Triangle(i,i+stride+1,i+stride);
        }
        for(int i=0;i<gridPreview.Length;i++){
            if(i%stride<stride-1)DrawLine(At(i),At(i+1),Colors.DodgerBlue,1/CanvasScale);
            if(i+stride<gridPreview.Length)DrawLine(At(i),At(i+stride),Colors.DodgerBlue,1/CanvasScale);
            if(regionShape.Selected==8||(regionShape.Selected==6||regionShape.Selected==7)&&i%2==0&&i!=4)DrawCircle(At(i),5/CanvasScale,Colors.DeepSkyBlue);
        }
    }
}
