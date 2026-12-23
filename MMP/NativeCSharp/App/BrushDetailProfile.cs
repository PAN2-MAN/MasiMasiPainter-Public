using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public sealed class BrushDetailProfile
{
    public bool MarkerRollSync {get;set;}
    public bool AdjustWidth {get;set;}=true;
    public bool AdjustOpacity {get;set;}=true;
    public bool AdjustDensity {get;set;}=true;
    public bool RandomOpacity {get;set;}
    public float RandomOpacityMin {get;set;}=70;
    public int Multiplier {get;set;}=1;
    public float RoundSpacing {get;set;}=10;
    public float PencilTiltSpread {get;set;}=100;
    public string TipMaterial {get;set;}="";
    public string PaperMaterial {get;set;}="";
    public bool SwapColors {get;set;}
    public bool FixedColors {get;set;}
    public static BrushDetailProfile CreateDefault(Tip kind)=>new(){
        AdjustDensity=kind!=Tip.Airbrush,
        FixedColors=kind is Tip.Bubble or Tip.SoftOutline,
        FixedMain=kind==Tip.SoftOutline?0xffffffffu:0xff000000u,
        FixedSub=kind==Tip.SoftOutline?0xfffa80ffu:0xffffffffu
    };
    public uint FixedMain {get;set;}=0xff000000;
    public uint FixedSub {get;set;}=0xffffffff;
    public float MinimumWidth {get;set;}=8;
    public float WidthPressureMax {get;set;}=40;
    public float StrongOpacity {get;set;}=100;
    public float OpacityPressureMax {get;set;}=0;
    public float WeakOpacity {get;set;}=1.5f;
    public string Blend {get;set;}="default";
    public bool Antialias {get;set;}
    public WaterMixSettings Mix {get;set;}=new(0,35,70,50,35,false);
    public ResponseChannel WidthTilt {get;set;}=new(){Points=new[]{new CurvePoint(0,100),new CurvePoint(100,100)}};
    public ResponseChannel WidthAxis {get;set;}=new(){Points=new[]{new CurvePoint(0,100),new CurvePoint(100,100)}};
    public ResponseChannel OpacityTilt {get;set;}=new(){Points=new[]{new CurvePoint(0,100),new CurvePoint(100,100)}};
    public ResponseChannel OpacityAxis {get;set;}=new(){Points=new[]{new CurvePoint(0,100),new CurvePoint(100,100)}};
    public ResponseChannel DensityPressure {get;set;}=new(){Points=new[]{new CurvePoint(0,0),new CurvePoint(100,100)}};
    public ResponseChannel DensityTilt {get;set;}=new(){Points=new[]{new CurvePoint(0,100),new CurvePoint(100,100)}};
    public ResponseChannel DensityAxis {get;set;}=new(){Points=new[]{new CurvePoint(0,100),new CurvePoint(100,100)}};
    public ResponseChannel DensitySpeed {get;set;}=new(){Points=new[]{new CurvePoint(0,100),new CurvePoint(100,100)}};
    public float Density {get;set;}=100;
    public float Width(float pressure,float tilt,float axis)=>
        (MinimumWidth/100+(1-MinimumWidth/100)*Math.Clamp(pressure*100/Math.Max(5,WidthPressureMax),0,1))*
        (WidthTilt.Enabled?WidthTilt.Evaluate(tilt):1)*(WidthAxis.Enabled?WidthAxis.Evaluate(axis):1);
    public float Opacity(float pressure,float tilt,float axis)=>
        (OpacityPressureMax>0&&pressure>0?MathF.Pow(Math.Clamp(pressure*100/OpacityPressureMax,0,1),WeakOpacity):1)*
        (StrongOpacity/100)*(OpacityTilt.Enabled?OpacityTilt.Evaluate(tilt):1)*(OpacityAxis.Enabled?OpacityAxis.Evaluate(axis):1);
    public float DensityFactor(float pressure,float tilt,float axis,float speed)=>
        Density/100*(DensityPressure.Enabled?DensityPressure.Evaluate(pressure):1)*
        (DensityTilt.Enabled?DensityTilt.Evaluate(tilt):1)*(DensityAxis.Enabled?DensityAxis.Evaluate(axis):1)*
        (DensitySpeed.Enabled?DensitySpeed.Evaluate(speed/Math.Max(100,DensitySpeed.Limit)):1);
    public bool Valid(){
        bool Range(float n,float lo,float hi)=>float.IsFinite(n)&&n>=lo&&n<=hi;
        if(!Range(PencilTiltSpread,0,3000))return false;
        if(!Mix.Valid||Multiplier<1||Multiplier>3||!Range(RandomOpacityMin,0,100)||!Range(RoundSpacing,0,100)||!Range(MinimumWidth,0,100)||!Range(WidthPressureMax,5,100)||
            !Range(StrongOpacity,0,100)||!Range(OpacityPressureMax,0,100)||!Range(WeakOpacity,1,3)||
            !Range(Density,0,100)||!Array.Exists(BlendModes.Names,n=>n==Blend))return false;
        try{
            foreach(var c in new[]{WidthTilt,WidthAxis,OpacityTilt,OpacityAxis,DensityPressure,DensityTilt,DensityAxis,DensitySpeed}){
                _=new ResponseCurve(c.Points);
                if(!Range(c.Limit,100,3000))return false;
            }
        }catch(Exception ex)when(ex is ArgumentException or NullReferenceException){return false;}
        return true;
    }
}

public static class BlendModes
{
    public static readonly string[] Names={"default","source-over","multiply","screen","lighter","max-alpha"};
}

public partial class Main
{
    private readonly Dictionary<string,BrushDetailProfile> detailProfiles=new();
    private BrushDetailProfile DetailProfile{
        get{if(!detailProfiles.TryGetValue(ResponseKey,out var p)){
            detailProfiles[ResponseKey]=p=BrushDetailProfile.CreateDefault(tip);
            if(tip==Tip.Pencil)p.WidthTilt.Points=new[]{new CurvePoint(0,0),new CurvePoint(25,38),new CurvePoint(50,71),new CurvePoint(75,92),new CurvePoint(100,100)};
        }return p;}
    }
    private string DetailFile=>Path.Combine(DataPath("設定"),"brush-details-v1.json");
    private void LoadDetailProfiles(){
        try{
            if(!File.Exists(DetailFile))return;
            var data=JsonSerializer.Deserialize<Dictionary<string,BrushDetailProfile>>(File.ReadAllText(DetailFile));
            if(data==null)return;
            foreach(var (key,p) in data)
                if((key=="eraser"||brushKeys.ContainsKey(key))&&p!=null&&p.Valid())detailProfiles[key]=p;
                else throw new InvalidDataException();
        }catch(Exception ex)when(ex is IOException or JsonException or UnauthorizedAccessException){
            detailProfiles.Clear();diagnostics?.Write("brush_detail_load",0,"rejected "+ex.GetType().Name);
        }
    }
    private void SaveDetailProfiles(){
        try{
            Directory.CreateDirectory(DataPath("設定"));
            File.WriteAllText(DetailFile+".tmp",JsonSerializer.Serialize(detailProfiles));
            File.Move(DetailFile+".tmp",DetailFile,true);
            diagnostics?.Write("brush_detail_save",0,"saved");
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
            status.Text="詳細設定を保存できませんでした";diagnostics?.Write("brush_detail_save",0,"failed");
        }
    }
}

