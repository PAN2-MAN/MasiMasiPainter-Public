using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;

public partial class Main
{
    private sealed record MaterialFile(string Name,string Encoded);
    private readonly Dictionary<string,(string Name,BrushMaterial Material)> materialLibrary=new();
    private readonly HashSet<string> loggedMaterials=new();
    private readonly Dictionary<string,BrushMaterial> paperPatterns=new();
    private bool materialDensityActive;
    private readonly List<Control> materialPanels=new();
    private string MaterialDirectory=>DataPath("ブラシ素材");
    private static bool MaterialSupported(Tip t)=>t is Tip.Round or Tip.RoundBrush or Tip.Square or Tip.FixedSquare or Tip.MediRound or Tip.Marker or Tip.MarkerPressure;
    private void LoadMaterialLibrary(){
        if(materialLibrary.Count!=0)return;
        foreach(bool coarse in new[]{false,true}){
            float Noise(int x,int y){
                unchecked{uint n=(uint)(x+59)*73856093u^(uint)(y+31)*19349663u;
                    n=(n^(n>>13))*1274126177u;return (n^(n>>16))/4294967295f;}
            }
            byte[] data=new byte[256*256];
            for(int y=0;y<256;y++)for(int x=0;x<256;x++){
                float n=Noise(x,y);if(coarse)n=.25f*n+.75f*Noise(x>>2,y>>2);
                data[y*256+x]=(byte)Math.Min(254,(int)(255*n));
            }
            var m=new BrushMaterial("paper",256,256,data,false);
            materialLibrary[m.Id]=(coarse?"粗目":"細目",m);
        }
        if(!Directory.Exists(MaterialDirectory))return;
        foreach(var file in Directory.GetFiles(MaterialDirectory,"*.json")){
            try{
                var record=JsonSerializer.Deserialize<MaterialFile>(File.ReadAllText(file));
                if(record==null)continue;
                var m=BrushMaterial.Decode(record.Encoded);
                materialLibrary[m.Id]=(record.Name,m);
            }catch(Exception ex)when(ex is IOException or JsonException or FormatException or ArgumentException){
                diagnostics?.Write("brush_material_import",0,"load_failed");
            }
        }
    }
    private BrushMaterial? FindMaterial(string id,string kind){
        if(string.IsNullOrEmpty(id))return null;
        if(kind=="paper"&&id is "washi" or "drawing-paper"){
            if(!paperPatterns.TryGetValue(id,out var pattern))paperPatterns[id]=pattern=PaperPatterns.Create(id=="washi");
            return pattern;
        }
        LoadMaterialLibrary();
        return materialLibrary.TryGetValue(id,out var entry)&&entry.Material.Kind==kind?entry.Material:null;
    }
    private VBoxContainer AddMaterialControls(Node parent){
        void Panel(VBoxContainer box,string kind){
            var select=Put(box,new OptionButton{FitToLongestItem=false,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill});
            var import=Put(box,new Button{Text=kind=="tip"?"先端のPNGを登録":"紙目のPNGを登録"});
            var message=Put(box,new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart});
            var dialog=new FileDialog{FileMode=FileDialog.FileModeEnum.OpenFile,Access=FileDialog.AccessEnum.Filesystem,
                UseNativeDialog=true,Filters=new[]{"*.png ; PNG"}};
            AddChild(dialog);
            var ids=new List<string>();
            void Refresh(){
                LoadMaterialLibrary();select.Clear();ids.Clear();
                select.AddItem(kind=="tip"?"ブラシ既定":"なし");ids.Add("");
                foreach(var (id,entry) in materialLibrary)if(entry.Material.Kind==kind){
                    select.AddItem(entry.Name);ids.Add(id);
                }
                if(kind=="paper"){select.AddItem("和紙");ids.Add("washi");select.AddItem("画用紙");ids.Add("drawing-paper");}
                string current=kind=="tip"?DetailProfile.TipMaterial:DetailProfile.PaperMaterial;
                select.Select(Math.Max(0,ids.IndexOf(current)));
            }
            select.ItemSelected+=i=>{
                if(i<0||i>=ids.Count)return;
                if(kind=="paper"&&ids[(int)i] is "washi" or "drawing-paper")FindMaterial(ids[(int)i],kind);
                if(kind=="tip")DetailProfile.TipMaterial=ids[(int)i];else DetailProfile.PaperMaterial=ids[(int)i];
                SaveDetailProfiles();diagnostics?.Write("brush_detail_change",0,"material_"+kind);
            };
            import.Pressed+=()=>dialog.PopupCenteredRatio(.75f);
            dialog.FileSelected+=path=>{
                try{
                    LoadMaterialLibrary();
                    int count=0;foreach(var e in materialLibrary.Values)if(e.Material.Kind==kind)count++;
                    if(count>=(kind=="paper"?14:12))throw new ArgumentException("登録数の上限です");
                    var info=new FileInfo(path);
                    if(info.Length>12*1024*1024)throw new ArgumentException("12MB以下のPNGを選んでください");
                    byte[] bytes=File.ReadAllBytes(path);
                    if(bytes.Length<24||bytes[0]!=137||bytes[1]!=80||bytes[2]!=78||bytes[3]!=71||
                        bytes[12]!=73||bytes[13]!=72||bytes[14]!=68||bytes[15]!=82)throw new ArgumentException("PNGを選んでください");
                    int w=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)),
                        h=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20));
                    if(w<=0||h<=0||w>4096||h>4096)throw new ArgumentException("長辺4096px以下のPNGを選んでください");
                    using var image=new Image();
                    if(image.LoadPngFromBuffer(bytes)!=Error.Ok)throw new ArgumentException("PNGを開けませんでした");
                    int cap=kind=="tip"?512:1024;
                    float scale=Math.Min(1,cap/(float)Math.Max(w,h));
                    w=Math.Max(1,(int)MathF.Round(w*scale));h=Math.Max(1,(int)MathF.Round(h*scale));
                    image.Resize(w,h,Image.Interpolation.Lanczos);image.Convert(Image.Format.Rgba8);
                    byte[] rgba=image.GetData(),data=new byte[w*h];bool transparent=false,paintable=false;
                    for(int i=3;i<rgba.Length;i+=4)if(rgba[i]<255){transparent=true;break;}
                    for(int i=0;i<data.Length;i++){
                        int j=i*4;float l=.2126f*rgba[j]+.7152f*rgba[j+1]+.0722f*rgba[j+2];
                        data[i]=(byte)Math.Clamp((int)MathF.Round(kind=="tip"&&transparent?rgba[j+3]:
                            kind=="tip"?255-l:255-(255-l)*rgba[j+3]/255),0,255);
                        paintable|=data[i]!=0;
                    }
                    if(kind=="tip"&&!paintable)throw new ArgumentException("描画に使える部分がありません");
                    var m=new BrushMaterial(kind,w,h,data);
                    string name=Path.GetFileNameWithoutExtension(path);if(name.Length>72)name=name[..72];
                    Directory.CreateDirectory(MaterialDirectory);
                    File.WriteAllText(Path.Combine(MaterialDirectory,m.Id+".json"),JsonSerializer.Serialize(new MaterialFile(name,m.Encode())));
                    materialLibrary[m.Id]=(name,m);
                    if(kind=="tip")DetailProfile.TipMaterial=m.Id;else DetailProfile.PaperMaterial=m.Id;
                    SaveDetailProfiles();Refresh();message.Text=$"{name} を登録しました（{w}×{h}px）";
                    diagnostics?.Write("brush_material_import",0,kind+" saved");
                }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException){
                    message.Text=ex.Message;diagnostics?.Write("brush_material_import",0,kind+" failed");
                }
            };
            select.VisibilityChanged+=()=>{if(select.IsVisibleInTree())Refresh();};
        }
        var tipPanel=DetailSection(parent,"ブラシ先端");Panel(tipPanel,"tip");
        var paperPanel=new VBoxContainer();Put(parent,paperPanel);
        Put(paperPanel,new Label{Text="濃度で使う紙目"});Panel(paperPanel,"paper");
        materialPanels.Add((Control)tipPanel.GetParent());materialPanels.Add(paperPanel);
        void Visible(){foreach(var p in materialPanels)p.Visible=MaterialSupported(tip)&&!paper.IsVector;}
        ((Control)parent).VisibilityChanged+=Visible;Visible();
        return paperPanel;
    }
    private (BrushMaterial? Tip,BrushMaterial? Paper) ActiveMaterials(){
        if(!MaterialSupported(tip)||paper.IsVector)return (null,null);
        return (FindMaterial(DetailProfile.TipMaterial,"tip"),
            DetailProfile.AdjustDensity?FindMaterial(DetailProfile.PaperMaterial,"paper"):null);
    }
    private string MaterialLog(BrushMaterial? tipMaterial,BrushMaterial? paperMaterial){
        if(tipMaterial==null&&paperMaterial==null)return "";
        foreach(var m in new[]{tipMaterial,paperMaterial})if(m!=null&&loggedMaterials.Add(m.Id))
            diagnostics?.Write("brush_material_v1",0,m.Encode());
        float density=paperMaterial!=null&&DetailProfile.AdjustDensity?DetailProfile.Density/100:1;
        return FormattableString.Invariant($" mat:{tipMaterial?.Id??"-"}:{paperMaterial?.Id??"-"}:{density:R}:{(paperMaterial==null?2:3)}");
    }
}
