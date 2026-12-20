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
            CancelTap();Finish();ClearSelection();
            if(!paper.IsVector){status.Text="ベクターレイヤーを選択してください";return;}
            lassoPaint=true;bucket=false;status.Text="囲んで離すと塗ります";
    }
    private void AddLassoControls(Node parent)
    {
        Btn(parent,"投げ縄塗り",StartLasso);
        lassoBorder=Put(parent,new CheckBox{Text="輪郭線を描く",ButtonPressed=true});
        lassoSub=Put(parent,new CheckBox{Text="塗りにサブ色を使用"});
        var sub=Put(parent,new ColorPickerButton{Color=Colors.White,EditAlpha=false,CustomMinimumSize=new Vector2(60,30)});
        lassoSubColor=sub;
    }
    private ColorPickerButton lassoSubColor=null!;
    private void ClearLasso(){if(lassoDragging)drawing=false;lassoPaint=lassoDragging=false;lassoPoints.Clear();QueueRedraw();}
    private bool LassoPointer(InputEvent e)
    {
        if(!lassoPaint)return false;
        if(e is InputEventMouseButton b && b.ButtonIndex==MouseButton.Left)
        {
            var p=(b.Position-Origin)/CanvasScale;
            if(b.Pressed)
            {
                if(!View.HasPoint(b.Position)||paper.Locked||!paper.Visible)return true;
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
        byte a=(byte)Math.Round(alpha.Value*255/100);
        var fill=new InkStyle((lassoSub.ButtonPressed?lassoSubColor.Color:ink.Color).ToAbgr32(),a,Tip.Round,width,0);
        InkStyle? border=lassoBorder.ButtonPressed?new(ink.Color.ToAbgr32(),a,Tip.Round,width,0):null;
        drawing=lassoDragging=false;
        try{paper.LassoPaint(lassoPoints,fill,border,transparentPaint.ButtonPressed,splitPaint.ButtonPressed);}
        catch(InvalidOperationException ex){status.Text=ex.Message;}
        lassoPoints.Clear();UpdateThumbnail();QueueRedraw();
    }
    private void DrawLasso()
    {
        for(int i=1;i<lassoPoints.Count;i++)
            DrawLine(new(lassoPoints[i-1].X,lassoPoints[i-1].Y),new(lassoPoints[i].X,lassoPoints[i].Y),Colors.DeepSkyBlue,1/CanvasScale);
    }
}

