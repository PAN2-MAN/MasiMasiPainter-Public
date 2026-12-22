using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private readonly Dictionary<string,BrushResponse> responses=new();
    private string ResponseKey=>tip==Tip.Eraser?"eraser":activePreset;
    private BrushResponse Response {
        get {if(!responses.TryGetValue(ResponseKey,out var r))responses[ResponseKey]=r=new();return r;}
    }
    private string ResponseFile=>Path.Combine(DataPath("設定"),"brush-response.json");
    private void LoadResponses(){
        try{
            if(!File.Exists(ResponseFile))return;
            string json=File.ReadAllText(ResponseFile);
            using var document=JsonDocument.Parse(json);
            var values=JsonSerializer.Deserialize<Dictionary<string,BrushResponse>>(json);
            if(values==null)return;
            foreach(var (key,value) in values){
                if(key!="eraser"&&!brushKeys.ContainsKey(key))continue;
                if(document.RootElement.TryGetProperty(key,out var entry)&&!entry.TryGetProperty(nameof(BrushResponse.WidthPressureCustom),out _))
                    value.WidthPressureCustom=!value.WidthPressure.Points.SequenceEqual(new BrushResponse().WidthPressure.Points);
                foreach(var c in new[]{value.WidthPressure,value.WidthSpeed,value.AlphaPressure,value.AlphaSpeed}){
                    _=new ResponseCurve(c.Points);
                    if(!float.IsFinite(c.Limit)||c.Limit<100||c.Limit>3000||!float.IsFinite(c.Minimum)||c.Minimum<0||c.Minimum>100)throw new InvalidDataException();
                }
                responses[key]=value;
            }
        }catch(Exception ex) when(ex is IOException or JsonException or ArgumentException or NullReferenceException){
            diagnostics?.Write("response_load",0,"rejected "+ex.GetType().Name);
        }
    }
    private void SaveResponses(){
        try{
            Directory.CreateDirectory(DataPath("設定"));
            File.WriteAllText(ResponseFile+".tmp",JsonSerializer.Serialize(responses));
            File.Move(ResponseFile+".tmp",ResponseFile,true);
            diagnostics?.Write("response_save",0,"saved");
        }catch(IOException){status.Text="カーブ設定を保存できませんでした";diagnostics?.Write("response_save",0,"failed");}
    }
    private void ResponseButton(Node parent,bool widthChannel){
        var b=Btn(parent,widthChannel?"太さのカーブ設定":"不透明度のカーブ設定",()=>OpenResponses(widthChannel));
        b.TooltipText="筆圧と描く速度による調節";
    }
    private void OpenResponses(bool widthChannel){
        string key=ResponseKey;
        var profile=JsonSerializer.Deserialize<BrushResponse>(JsonSerializer.Serialize(Response))!;
        var dialog=new AcceptDialog{Title=widthChannel?"太さのカーブ":"不透明度のカーブ",Exclusive=true};
        AddChild(dialog);
        var box=Put(dialog,new VBoxContainer{CustomMinimumSize=new(330,0)});
        void Channel(string title,ResponseChannel channel,bool speed){
            var enabled=Put(box,new CheckBox{Text=title,ButtonPressed=channel.Enabled});
            var body=Put(box,new VBoxContainer{Visible=channel.Enabled});
            enabled.Toggled+=v=>{channel.Enabled=v;body.Visible=v;};
            if(speed){
                var limit=Put(body,new SpinBox{MinValue=100,MaxValue=3000,Step=50,Value=channel.Limit,TooltipText="グラフ右端の速度（px/秒）"});
                Put(body,new Label{Text="グラフ右端の速度（px/秒）"});
                limit.ValueChanged+=v=>channel.Limit=(float)v;
            }
            var graph=Put(body,new ResponseGraph{CustomMinimumSize=new(320,160),Channel=channel});
            Put(body,new Label{Text=speed?"左  停止　→　右  設定速度 ／ 縦  出力 %":"横  筆圧 0〜100% ／ 縦  出力 %"});
            var row=Put(body,new HBoxContainer());
            Btn(row,"点を削除",()=>graph.DeletePoint());
            Btn(row,"初期化",()=>graph.Reset(speed?ResponseCurve.Neutral().Points:
                widthChannel?new BrushResponse().WidthPressure.Points:ResponseCurve.Linear().Points));
        }
        Channel("筆圧を参照",widthChannel?profile.WidthPressure:profile.AlphaPressure,false);
        Channel("描く速度を参照",widthChannel?profile.WidthSpeed:profile.AlphaSpeed,true);
        dialog.Confirmed+=()=>{responses[key]=profile;SaveResponses();diagnostics?.Write("response_settings",0,widthChannel?"width":"opacity");};
        dialog.VisibilityChanged+=()=>{if(!dialog.Visible&&GodotObject.IsInstanceValid(dialog))dialog.QueueFree();};
        dialog.PopupCentered();
    }
}

public partial class ResponseGraph : Control
{
    public event Action? Changed;
    public bool LockEndpoints {get;set;}
    public ResponseChannel Channel {get;set;}=new();
    private int selected=-1;
    private bool dragging;
    private Rect2 Plot=>new(new Vector2(12,10),Size-new Vector2(24,22));
    private Vector2 PositionOf(CurvePoint p)=>Plot.Position+new Vector2(Plot.Size.X*p.X/100,Plot.Size.Y*(1-p.Y/100));
    public override void _Draw(){
        var r=Plot;if(r.Size.X<=0||r.Size.Y<=0)return;
        for(int i=0;i<=4;i++){
            float x=r.Position.X+r.Size.X*i/4,y=r.Position.Y+r.Size.Y*i/4;
            DrawLine(new(x,r.Position.Y),new(x,r.End.Y),new Color("bdcbdc"));
            DrawLine(new(r.Position.X,y),new(r.End.X,y),new Color("bdcbdc"));
        }
        var curve=new ResponseCurve(Channel.Points);
        Vector2 last=PositionOf(new(0,curve.Evaluate(0)*100));
        for(int i=1;i<=100;i++){var p=PositionOf(new(i,curve.Evaluate(i/100f)*100));DrawLine(last,p,new Color("3066ae"),2,true);last=p;}
        for(int i=0;i<Channel.Points.Length;i++)DrawCircle(PositionOf(Channel.Points[i]),i==selected?7:5,new Color(i==selected?"3066ae":"ffffff"));
    }
    public override void _GuiInput(InputEvent e){
        if(e is InputEventMouseButton b && b.ButtonIndex==MouseButton.Left){
            dragging=b.Pressed;if(!dragging)return;
            selected=-1;
            var points=new List<CurvePoint>(Channel.Points);
            for(int i=0;i<points.Count;i++)if(PositionOf(points[i]).DistanceTo(b.Position)<14){selected=i;break;}
            if(selected<0&&points.Count<10){
                var p=FromPosition(b.Position);
                if(p.X>0&&p.X<100&&!points.Exists(v=>Math.Abs(v.X-p.X)<1)){
                    points.Add(p);points.Sort((a,c)=>a.X.CompareTo(c.X));selected=points.IndexOf(p);Channel.Set(points.ToArray());Changed?.Invoke();
                }
            }
            QueueRedraw();AcceptEvent();
        }else if(e is InputEventMouseMotion m&&dragging&&selected>=0){
            var points=Channel.Points;var p=FromPosition(m.Position);
            float x=selected==0?0:selected==points.Length-1?100:Math.Clamp(p.X,points[selected-1].X+0.1f,points[selected+1].X-0.1f);
            if(LockEndpoints&&(selected==0||selected==points.Length-1))return;
            points[selected]=new(x,p.Y);Channel.Set(points);Changed?.Invoke();QueueRedraw();AcceptEvent();
        }
    }
    private CurvePoint FromPosition(Vector2 p)=>new(Math.Clamp((p.X-Plot.Position.X)/Plot.Size.X*100,0,100),Math.Clamp((1-(p.Y-Plot.Position.Y)/Plot.Size.Y)*100,0,100));
    public void DeletePoint(){
        var p=new List<CurvePoint>(Channel.Points);
        if(selected>0&&selected<p.Count-1){p.RemoveAt(selected);Channel.Set(p.ToArray());Changed?.Invoke();selected=-1;QueueRedraw();}
    }
    public void Reset(CurvePoint[] points){Channel.Set(points);selected=-1;QueueRedraw();}
}
