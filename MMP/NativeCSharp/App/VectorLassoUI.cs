using Godot;
using System;
using System.Collections.Generic;
using MasiMasiPainter.Core;

namespace MasiMasiPainter.App;

public partial class Main
{
    private bool lassoPaint,lassoDragging;
    private readonly CheckBox transparentPaint=new(){Text="透明で消去"};
    private readonly CheckBox splitPaint=new(){Text="下の図形を分割"};
    private readonly List<InkPoint> lassoPoints=new();
    private CheckBox lassoBorder=null!,lassoSub=null!;
    private void StartLasso()
    {
            CancelTap();Finish();ClearSelection();regionVertices.Clear();ResetGrid();
            regionTool="paint";
            pickingColor=false;lassoPaint=true;bucket=false;status.Text="囲んで離すと塗ります";
    }
    private void AddLassoControls(Node parent)
    {
        Btn(parent,"投げ縄塗り",StartLasso);
        lassoBorder=Put(parent,new CheckBox{Text="輪郭線を描く",ButtonPressed=false});
        lassoSub=Put(parent,new CheckBox{Text="塗りにサブ色を使用"});
        var sub=Put(parent,new ColorPickerButton{Color=Colors.White,EditAlpha=false,CustomMinimumSize=new Vector2(60,30)});
        lassoSubColor=sub;
    }
    private ColorPickerButton lassoSubColor=null!;
    private void ClearLasso(){DropCaptionPreview();ResetGrid();regionVertices.Clear();if(lassoDragging)drawing=false;lassoPaint=lassoDragging=false;lassoPoints.Clear();QueueRedraw();}
    private bool LassoPointer(InputEvent e)
    {
        if(!lassoPaint)return false;
        if(CaptionMode)return CaptionPointer(e);
        if(GridPointer(e))return true;
        if(e is InputEventMouseButton b && b.ButtonIndex==MouseButton.Left)
        {
            var p=(b.Position-Origin)/CanvasScale;
            if(b.Pressed)
            {
                if(!View.HasPoint(b.Position)||!CanPaint()&&!CanSelectEffect()){Result("rejected",BlockedLayer()??"outside");return true;}
                if(PolygonActive){
                    regionVertices.Add(new(p.X,p.Y,1,1));diagnostics?.Write("region_vertex",0,$"count={regionVertices.Count}");
                    QueueRedraw();return true;
                }
                if(ComicMode)diagnostics?.Write("comic_down",0,$"{(int)p.X} {(int)p.Y}");
                drawing=lassoDragging=true;lassoPoints.Clear();lassoPoints.Add(new(p.X,p.Y,width/2,1));
            }
            else if(lassoDragging)
            {
                lassoPoints.Add(new(p.X,p.Y,width/2,1));
                FinishLasso();
            }
            QueueRedraw();return true;
        }
        if(e is InputEventMouseMotion m && lassoDragging)
        {
            var p=(m.Position-Origin)/CanvasScale;
            lassoPoints.Add(new(p.X,p.Y,width/2,1));QueueRedraw();return true;
        }
        return false;
    }
    private void FinishLasso()
    {
        if(!lassoDragging)return;
        if(MaskDrawing){
            drawing=lassoDragging=false;
            diagnostics?.Write("mask_path",0,$"points={lassoPoints.Count} size={width} opacity={alpha.Value}");
            ChangeEffect(regionTool,Paper.MaskCommand(lassoPoints,regionTool=="mask_restore",width,(byte)Math.Round(alpha.Value*255/100)));
            lassoPoints.Clear();QueueRedraw();return;
        }
        if(ComicMode){
            drawing=lassoDragging=false;
            var first=lassoPoints[0];var last=lassoPoints[^1];lassoPoints.Clear();
            EditFrame((int)first.X,(int)first.Y,(int)last.X,(int)last.Y);QueueRedraw();return;
        }
        byte a=(byte)Math.Round(alpha.Value*255/100);
        var fill=new InkStyle((lassoSub.ButtonPressed?lassoSubColor.Color:ink.Color).ToAbgr32(),a,Tip.Round,width,0);
        InkStyle? border=lassoBorder.ButtonPressed?new(ink.Color.ToAbgr32(),a,Tip.Round,width,0):null;
        drawing=lassoDragging=false;
        try{if(!paper.IsVector)FinishRegion(fill,border);else paper.LassoPaint(lassoPoints,fill,border,transparentPaint.ButtonPressed,splitPaint.ButtonPressed);}
        catch(InvalidOperationException ex){status.Text=ex.Message;}
        lassoPoints.Clear();UpdateThumbnail();QueueRedraw();
    }
    private void DrawLasso()
    {
        if(CaptionMode){DrawCircle(textAnchor,5/CanvasScale,Colors.DodgerBlue);return;}
        if(ComicMode){
            if(lassoPoints.Count>1&&!comicRemove){
                var a=lassoPoints[0];var b=lassoPoints[^1];
                var end=comicMove?(x:(int)b.X,y:(int)b.Y):Paper.SnapComic((int)a.X,(int)a.Y,(int)b.X,(int)b.Y);
                DrawLine(new(a.X,a.Y),new(end.x,end.y),Colors.DeepSkyBlue,2/CanvasScale);
            }
            return;
        }
        if(MaskDrawing){
            var shade=new Color(0.1f,0.45f,1f,0.32f);
            if(lassoPoints.Count>0)DrawCircle(new(lassoPoints[0].X,lassoPoints[0].Y),width/2,shade);
            for(int i=1;i<lassoPoints.Count;i++)DrawLine(new(lassoPoints[i-1].X,lassoPoints[i-1].Y),new(lassoPoints[i].X,lassoPoints[i].Y),shade,width);
            return;
        }
        DrawRegion(); var preview=RegionOutline(); for(int i=1;i<preview.Count;i++)
            DrawLine(new(preview[i-1].X,preview[i-1].Y),new(preview[i].X,preview[i].Y),Colors.DeepSkyBlue,1/CanvasScale);
    }
}
