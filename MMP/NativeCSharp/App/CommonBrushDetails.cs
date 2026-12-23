using Godot;
using System;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private Vector2 brushTilt;
    private float strokeRandomOpacity=1;
    private bool TwoColor=>tip is Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Outline;
    private uint CurrentSubColor()=>tip==Tip.SoftOutline?secondary.Color.ToAbgr32():tip==Tip.Outline?edgeInk.Color.ToAbgr32():
        decorSub.TryGetValue(tip,out var color)?color.Color.ToAbgr32():secondary.Color.ToAbgr32();
    private uint DetailMainColor()=>!TwoColor?ink.Color.ToAbgr32():DetailProfile.SwapColors?
        (DetailProfile.FixedColors?DetailProfile.FixedSub:CurrentSubColor()):
        (DetailProfile.FixedColors?DetailProfile.FixedMain:ink.Color.ToAbgr32());
    private uint DetailSubColor()=>DetailProfile.SwapColors?
        (DetailProfile.FixedColors?DetailProfile.FixedMain:ink.Color.ToAbgr32()):
        (DetailProfile.FixedColors?DetailProfile.FixedSub:CurrentSubColor());
    private float TiltAmount=>MathF.Asin(Math.Clamp(brushTilt.Length(),0,1))*2/MathF.PI;
    private float TiltAxis=>brushTilt.LengthSquared()<.000001f?0:
        (MathF.Atan2(brushTilt.Y,brushTilt.X)/(2*MathF.PI)+1)%1;
    private bool DetailWidthMapped=>!DetailProfile.AdjustWidth||DetailProfile.MinimumWidth!=8||DetailProfile.WidthPressureMax!=40||DetailProfile.WidthTilt.Enabled||DetailProfile.WidthAxis.Enabled;
    private float DetailWidthOrientation=>
        !DetailProfile.AdjustWidth?1:(tip!=Tip.Pencil&&DetailProfile.WidthTilt.Enabled?DetailProfile.WidthTilt.Evaluate(TiltAmount):1)*
        (DetailProfile.WidthAxis.Enabled?DetailProfile.WidthAxis.Evaluate(TiltAxis):1);
    private bool DetailOpacityActive=>(DetailProfile.AdjustOpacity&&(DetailProfile.StrongOpacity!=100||DetailProfile.OpacityPressureMax>0||
        DetailProfile.OpacityTilt.Enabled||DetailProfile.OpacityAxis.Enabled||DetailProfile.RandomOpacity))||DetailProfile.AdjustDensity&&(DetailProfile.Density!=100||
        DetailProfile.DensityPressure.Enabled||DetailProfile.DensityTilt.Enabled||DetailProfile.DensityAxis.Enabled||DetailProfile.DensitySpeed.Enabled);
    private float DetailOpacityFactor(float pressure)=>
        (DetailProfile.AdjustOpacity?DetailProfile.Opacity(pressure,TiltAmount,TiltAxis)*strokeRandomOpacity:1)*
        (DetailProfile.AdjustDensity?(materialDensityActive?
            1:
            DetailProfile.DensityFactor(pressure,TiltAmount,TiltAxis,responseSpeed)):1);
    private string DetailLogSuffix(){
        var m=DetailProfile.Mix;
        string suffix=$" detail1:{(tip is Tip.Eraser or Tip.Water or Tip.SaiWater?"default":DetailProfile.Blend)}:{DetailProfile.Antialias}";
        return tip is Tip.Water or Tip.SaiWater && m.Active
            ?suffix+FormattableString.Invariant($":{m.Mode}:{m.Amount:R}:{m.Density:R}:{m.Stretch:R}:{m.Bleed:R}:{m.High}:sample3")
            :suffix;
    }
    private VBoxContainer DetailSection(Node parent,string name){
        var frame=Put(parent,new VBoxContainer());
        var toggle=Put(frame,new Button{Text="▸ "+name,ToggleMode=true,Alignment=HorizontalAlignment.Left,
            ClipText=true,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});
        var box=Put(frame,new VBoxContainer{Visible=false,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});
        toggle.Toggled+=v=>{box.Visible=v;toggle.Text=(v?"▾ ":"▸ ")+name;};
        return box;
    }
    private void AddCommonDetailControls(Node parent,Node specific){
        void Save(string field){SaveDetailProfiles();diagnostics?.Write("brush_detail_change",0,field);}
        void SpecificVisible()=>((Control)specific).GetParent<Control>().Visible=
            tip is Tip.Round or Tip.Square or Tip.Marker or Tip.Airbrush or Tip.GrainAir or Tip.CopicBrush or Tip.CopicMarker
                or Tip.SaiWater or Tip.Water or Tip.Outline or Tip.Pencil or Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Stepped;
        ((Control)parent).VisibilityChanged+=SpecificVisible;SpecificVisible();
        VBoxContainer Group(string name)=>DetailSection(parent,name);
        void Number(VBoxContainer box,string name,float min,float max,float step,Func<BrushDetailProfile,float> get,Action<BrushDetailProfile,float> set){
            var row=Put(box,new VBoxContainer{SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});
            var label=Put(row,new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart});
            var n=Put(row,new HSlider{MinValue=min,MaxValue=max,Step=step,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});
            void Caption(double value)=>label.Text=$"{name}  {value:0.##}";
            n.ValueChanged+=v=>{Caption(v);set(DetailProfile,(float)v);Save(name);};
            row.VisibilityChanged+=()=>{if(row.IsVisibleInTree()){n.SetValueNoSignal(get(DetailProfile));Caption(n.Value);}};
        }
        void InlineCurve(VBoxContainer box,string name,Func<ResponseChannel> get,Action save,bool speed=false,bool axis=false,bool opacityMinimum=false,
            Action? edited=null,Func<CurvePoint[]>? resetPoints=null,Action<bool>? toggled=null){
            var enable=Put(box,new CheckBox{Text=name,TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis});
            var body=Put(box,new VBoxContainer{Visible=false,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});
            void ChannelSlider(string title,float min,float max,float step,Func<float> read,Action<float> write){
                var label=Put(body,new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart});
                var slider=Put(body,new HSlider{MinValue=min,MaxValue=max,Step=step});
                void Caption()=>label.Text=title+"  "+slider.Value.ToString("0.##")+(speed&&title.Contains("速度")?" px/秒":"%");
                slider.ValueChanged+=v=>{write((float)v);Caption();save();};
                slider.VisibilityChanged+=()=>{if(slider.IsVisibleInTree()){slider.SetValueNoSignal(read());Caption();}};
            }
            if(opacityMinimum)ChannelSlider("最小出力",0,100,1,()=>get().Minimum,v=>get().Minimum=v);
            if(speed){
                ChannelSlider("グラフ右端の速度",100,3000,50,()=>get().Limit,v=>get().Limit=v);
            }
            Put(body,new Label{Text=axis?"ペン軸の向きに掛ける割合（%）":speed?"速度に応じた出力範囲内の割合（%）":"出力範囲内の割合（%）",
                AutowrapMode=TextServer.AutowrapMode.WordSmart});
            var graph=Put(body,new ResponseGraph{CustomMinimumSize=new(0,125),SizeFlagsHorizontal=Control.SizeFlags.ExpandFill,LockEndpoints=opacityMinimum&&!speed});
            Put(body,new Label{Text=axis?"右 0° → 360°":speed?"停止 0 → 設定速度":opacityMinimum?"筆圧 0% → 100%":"入力 0% → 100%",
                AutowrapMode=TextServer.AutowrapMode.WordSmart});
            void Sync(){
                var c=get();enable.SetPressedNoSignal(c.Enabled);body.Visible=c.Enabled;
                graph.Channel=c;graph.QueueRedraw();
            }
            enable.Toggled+=v=>{get().Enabled=v;body.Visible=v;graph.Channel=get();graph.QueueRedraw();toggled?.Invoke(v);save();};
            graph.Changed+=()=>{
                edited?.Invoke();
                if(axis){var points=get().Points;points[^1]=new(100,points[0].Y);get().Points=points;graph.QueueRedraw();}
                save();
            };
            Btn(body,"点を削除",()=>graph.DeletePoint());
            Btn(body,"初期化",()=>{graph.Reset(resetPoints?.Invoke()??(opacityMinimum?ResponseCurve.Linear().Points:ResponseCurve.Neutral().Points));
                if(opacityMinimum){get().Minimum=speed?0:1;if(speed)get().Limit=1000;}
                body.Visible=false;body.Visible=true;save();});
            enable.VisibilityChanged+=()=>{if(enable.IsVisibleInTree())Sync();};
        }
        void Curve(VBoxContainer box,string name,Func<BrushDetailProfile,ResponseChannel> select,bool speed=false,bool axis=false)=>
            InlineCurve(box,name+"を参照",()=>select(DetailProfile),()=>Save("curve"),speed,axis);
        var wet=Put(specific,new VBoxContainer());
        var colors=Put(specific,new VBoxContainer());
        var swap=Put(colors,new CheckBox{Text="メイン・サブを逆にする"});
        var fixedColors=Put(colors,new CheckBox{Text="設定した色を使う"});
        swap.Toggled+=v=>{DetailProfile.SwapColors=v;Save("swap_colors");};
        fixedColors.Toggled+=v=>{DetailProfile.FixedColors=v;Save("fixed_colors");};
        Color Unpack(uint c)=>new((c&255)/255f,(c>>8&255)/255f,(c>>16&255)/255f);
        var mainColor=Put(colors,new ColorPickerButton{EditAlpha=false,CustomMinimumSize=new(80,34)});
        var subColor=Put(colors,new ColorPickerButton{EditAlpha=false,CustomMinimumSize=new(80,34)});
        mainColor.TooltipText="固定メイン";subColor.TooltipText="固定サブ";
        mainColor.ColorChanged+=v=>{DetailProfile.FixedMain=v.ToAbgr32();Save("fixed_main");};
        subColor.ColorChanged+=v=>{DetailProfile.FixedSub=v.ToAbgr32();Save("fixed_sub");};
        colors.VisibilityChanged+=()=>{if(colors.IsVisibleInTree()){
            swap.SetPressedNoSignal(DetailProfile.SwapColors);fixedColors.SetPressedNoSignal(DetailProfile.FixedColors);
            mainColor.Color=Unpack(DetailProfile.FixedMain);subColor.Color=Unpack(DetailProfile.FixedSub);
            mainColor.Visible=subColor.Visible=DetailProfile.FixedColors;
        }};
        fixedColors.Toggled+=v=>mainColor.Visible=subColor.Visible=v;
        void ColorsVisible()=>colors.Visible=TwoColor;
        ((Control)parent).VisibilityChanged+=ColorsVisible;ColorsVisible();
        var mixMode=Put(wet,new OptionButton());
        foreach(string name in new[]{"従来の混色","色重ね（色のみ拾う）","色混ぜ（透明度も拾う）","にじみ"})mixMode.AddItem(name);
        mixMode.ItemSelected+=i=>{DetailProfile.Mix=DetailProfile.Mix with{Mode=(int)i};Save("wet_mode");};
        wet.VisibilityChanged+=()=>{if(wet.IsVisibleInTree())mixMode.Select(DetailProfile.Mix.Mode);};
        Number(wet,"絵の具量 %",0,100,1,p=>p.Mix.Amount,(p,v)=>p.Mix=p.Mix with{Amount=v});
        Number(wet,"絵の具濃度 %",0,100,1,p=>p.Mix.Density,(p,v)=>p.Mix=p.Mix with{Density=v});
        Number(wet,"色延び %",0,100,1,p=>p.Mix.Stretch,(p,v)=>p.Mix=p.Mix with{Stretch=v});
        Number(wet,"にじむ強さ %",0,100,1,p=>p.Mix.Bleed,(p,v)=>p.Mix=p.Mix with{Bleed=v});
        var qualityMix=Put(wet,new OptionButton());qualityMix.AddItem("標準");qualityMix.AddItem("高品質");
        qualityMix.ItemSelected+=i=>{DetailProfile.Mix=DetailProfile.Mix with{High=i==1};Save("wet_quality");};
        wet.VisibilityChanged+=()=>{if(wet.IsVisibleInTree())qualityMix.Select(DetailProfile.Mix.High?1:0);};
        void WetVisible(){wet.Visible=tip is Tip.Water or Tip.SaiWater;}
        ((Control)parent).VisibilityChanged+=WetVisible;
        WetVisible();var paperSettings=AddMaterialControls(parent);var quality=Group("合成と描画品質");
        var blend=Put(quality,new OptionButton());
        string[] labels={"既定（今の描き味）","通常の重ね塗り","乗算","スクリーン","加算（発光）","不透明度を重ねない"};
        foreach(string label in labels)blend.AddItem(label);
        quality.VisibilityChanged+=()=>{if(quality.IsVisibleInTree())blend.Select(Math.Max(0,Array.IndexOf(BlendModes.Names,DetailProfile.Blend)));};
        blend.ItemSelected+=i=>{DetailProfile.Blend=BlendModes.Names[(int)i];Save("blend");};
        var aa=Put(quality,new CheckBox{Text="アンチエイリアス"});
        aa.Toggled+=v=>{DetailProfile.Antialias=v;Save("antialias");};
        quality.VisibilityChanged+=()=>{if(quality.IsVisibleInTree()){aa.SetPressedNoSignal(DetailProfile.Antialias);blend.Disabled=paper.IsVector||tip is Tip.Water or Tip.SaiWater;aa.Disabled=paper.IsVector||tip is Tip.Water or Tip.SaiWater or Tip.Airbrush or Tip.GrainAir or Tip.CopicBrush or Tip.CopicMarker or Tip.Pencil or Tip.Rainbow or Tip.Bubble or Tip.SoftOutline or Tip.Stepped or Tip.Outline;}};
        Put(quality,new Label{Text="合成・輪郭補間はラスター描画用",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        VBoxContainer Output(string name,Func<bool> get,Action<bool> set){
            var group=Group(name);
            var enabled=Put(group,new CheckBox{Text=name+"を調節項目にする"});
            var body=Put(group,new VBoxContainer{SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});
            enabled.Toggled+=v=>{set(v);body.Visible=v;Save("output_"+name);};
            enabled.VisibilityChanged+=()=>{if(enabled.IsVisibleInTree()){enabled.SetPressedNoSignal(get());body.Visible=get();}};
            return body;
        }
        var opacity=Output("不透明度",()=>DetailProfile.AdjustOpacity,v=>DetailProfile.AdjustOpacity=v);
        InlineCurve(opacity,"筆圧を参照",()=>Response.AlphaPressure,SaveResponses,opacityMinimum:true);
        Curve(opacity,"ペンを倒した角度",p=>p.OpacityTilt);
        Curve(opacity,"ペン軸の向き",p=>p.OpacityAxis,axis:true);
        InlineCurve(opacity,"描く速度を参照",()=>Response.AlphaSpeed,SaveResponses,speed:true,opacityMinimum:true);
        var random=Put(opacity,new CheckBox{Text="一筆ごとに濃さを変える"});
        var randomBody=Put(opacity,new VBoxContainer{Visible=false});
        Number(randomBody,"最小出力 %",0,100,1,p=>p.RandomOpacityMin,(p,v)=>p.RandomOpacityMin=v);
        random.Toggled+=v=>{DetailProfile.RandomOpacity=v;randomBody.Visible=v;Save("random_opacity");};
        random.VisibilityChanged+=()=>{if(random.IsVisibleInTree()){random.SetPressedNoSignal(DetailProfile.RandomOpacity);randomBody.Visible=DetailProfile.RandomOpacity;}};
        var density=Output("濃度",()=>DetailProfile.AdjustDensity,v=>DetailProfile.AdjustDensity=v);
        paperSettings.Reparent(density);
        Number(density,"濃度 %",0,100,1,p=>p.Density,(p,v)=>p.Density=v);
        Curve(density,"筆圧",p=>p.DensityPressure);Curve(density,"ペンを倒した角度",p=>p.DensityTilt);
        Curve(density,"ペン軸の向き",p=>p.DensityAxis,axis:true);Curve(density,"描く速度",p=>p.DensitySpeed,speed:true);
        var size=Output("太さ",()=>DetailProfile.AdjustWidth,v=>DetailProfile.AdjustWidth=v);
        CurvePoint[] WidthPoints(){
            float min=DetailProfile.MinimumWidth,max=DetailProfile.WidthPressureMax;
            return max<100?new[]{new CurvePoint(0,min),new CurvePoint(max,100),new CurvePoint(100,100)}:
                new[]{new CurvePoint(0,min),new CurvePoint(100,100)};
        }
        void UpdateWidthPoints(){
            if(Response.WidthPressureCustom)return;
            Response.WidthPressure.Set(WidthPoints());SaveResponses();
        }
        Number(size,"サイズ ×",1,3,1,p=>p.Multiplier,(p,v)=>p.Multiplier=(int)v);
        Number(size,"最小サイズ %",0,100,1,p=>p.MinimumWidth,(p,v)=>{p.MinimumWidth=v;UpdateWidthPoints();});
        Number(size,"最大になる筆圧 %",5,100,1,p=>p.WidthPressureMax,(p,v)=>{p.WidthPressureMax=v;UpdateWidthPoints();});
        InlineCurve(size,"筆圧を参照",()=>{var r=Response;if(!r.WidthPressureCustom)r.WidthPressure.Set(WidthPoints());return r.WidthPressure;},SaveResponses,
            edited:()=>Response.WidthPressureCustom=true,resetPoints:()=>{Response.WidthPressureCustom=false;return WidthPoints();});
        var tiltSpread=Put(size,new VBoxContainer{Visible=false});
        InlineCurve(size,"ペンを倒した角度を参照",()=>DetailProfile.WidthTilt,()=>Save("width_tilt"),
            toggled:v=>tiltSpread.Visible=tip==Tip.Pencil&&v);
        size.MoveChild(tiltSpread,size.GetChildCount()-1);
        Curve(size,"ペン軸の向き",p=>p.WidthAxis,axis:true);
        InlineCurve(size,"描く速度を参照",()=>Response.WidthSpeed,SaveResponses,speed:true);
        Number(tiltSpread,"傾きによる最大の広がり %",0,3000,1,p=>p.PencilTiltSpread,(p,v)=>p.PencilTiltSpread=v);
        void PencilTiltVisible(){tiltSpread.Visible=tip==Tip.Pencil&&DetailProfile.AdjustWidth&&DetailProfile.WidthTilt.Enabled;}
        ((Control)parent).VisibilityChanged+=PencilTiltVisible;PencilTiltVisible();
        var round=Put(roundPenOptions,new VBoxContainer());
        roundPenOptions.MoveChild(round,1);
        Number(round,"点の間隔調整 %",0,100,1,p=>p.RoundSpacing,(p,v)=>p.RoundSpacing=v);
        void RoundVisible()=>round.Visible=tip==Tip.Round;
        ((Control)parent).VisibilityChanged+=RoundVisible;RoundVisible();
        var input=Group("入力と指の操作");
        Put(input,new Label{Text="指の長押し"});var hold=Put(input,new OptionButton());hold.AddItem("スポイト");hold.AddItem("何もしない");hold.Select(fingerHold.Selected);hold.ItemSelected+=i=>fingerHold.Select((int)i);input.VisibilityChanged+=()=>{if(input.IsVisibleInTree())hold.Select(fingerHold.Selected);};
        void Toggle(VBoxContainer box,CheckBox original){var copy=Put(box,new CheckBox{Text=original.Text,ButtonPressed=original.ButtonPressed});copy.Toggled+=v=>original.ButtonPressed=v;original.Toggled+=v=>copy.SetPressedNoSignal(v);}
        Toggle(input,tapFill);Toggle(input,allowFinger);Toggle(input,palm);Toggle(input,early);
        var correction=Group("線の補正");Put(correction,new Label{Text="スムースの強さ %"});var strength=Put(correction,new SpinBox{MinValue=10,MaxValue=80,Value=holdStrength.Value});strength.ValueChanged+=v=>holdStrength.Value=v;Toggle(correction,autoHold);
    }
}






