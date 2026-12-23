using Godot;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private string backdrop="";
    private Paper? bottomPaper;
    private Button backgroundButton=null!;
    private CheckBox backgroundEye=null!;
    private List<Paper> WithBackdrop(List<Paper> stack){
        if(bottomPaper is not {Visible:true})return stack;
        var result=new List<Paper>(stack.Count+1){bottomPaper};result.AddRange(stack);return result;
    }
    private sealed class BackgroundSpec {
        public string kind="solid",color="#ffffff",shape="linear",fit="cover",image="";
        public bool visible=true;
        public int angle=90;
        public List<string> colors=new(){"#ffffff","#dc3b86"};
        public string Encode(){
            var o=new JsonObject{["kind"]=kind,["color"]=color,["visible"]=visible};
            if(kind=="gradient"){
                var stops=new JsonArray();foreach(var c in colors)stops.Add(c);
                o["colors"]=stops;o["angle"]=angle;o["shape"]=shape;
            }
            if(kind=="image"){o["fit"]=fit;o["image"]=image;}
            return o.ToJsonString();
        }
        public static BackgroundSpec Read(string data){
            var s=new BackgroundSpec();if(data=="")return s;
            var o=JsonNode.Parse(data)!.AsObject();
            s.kind=(string)o["kind"]!;s.color=(string)o["color"]!;
            s.visible=(bool?)o["visible"]??true;
            if(s.kind=="gradient"){
                s.colors=o["colors"]!.AsArray().Select(n=>(string)n!).ToList();
                s.angle=(int)o["angle"]!;s.shape=(string)o["shape"]!;
            }else if(s.kind=="image"){s.fit=(string)o["fit"]!;s.image=(string)o["image"]!;}
            if(s.kind is not ("image" or "solid" or "gradient")||s.colors.Count is <2 or >12||
               s.colors.Append(s.color).Any(c=>c.Length!=7||c[0]!='#'||!c[1..].All(Uri.IsHexDigit))||
               s.angle<0||s.angle>360||s.shape is not ("linear" or "radial")||s.fit is not ("cover" or "contain" or "tile"))
                throw new InvalidDataException();
            return s;
        }
        public Paper Render(int w,int h,int fullWidth,int fullHeight){
            var result=new Paper(false,w,h){Locked=true,Name="背景",Visible=visible};
            uint baseColor=new Color(color).ToAbgr32();
            var stops=colors.Select(c=>new Color(c)).ToArray();
            double dx=Math.Cos(angle*Math.PI/180),dy=Math.Sin(angle*Math.PI/180);
            double span=Math.Abs(w*dx)+Math.Abs(h*dy),diag=Math.Sqrt(w*w+h*h);
            using var img=new Image();
            int iw=1,ih=1;
            if(kind=="image"){
                if(image.Length>16777344||!image.StartsWith("data:image/"))throw new InvalidDataException();
                var bytes=Convert.FromBase64String(image[(image.IndexOf(',')+1)..]);
                var err=image.Split(';',2)[0] switch{
                    "data:image/png"=>img.LoadPngFromBuffer(bytes),"data:image/jpeg"=>img.LoadJpgFromBuffer(bytes),
                    "data:image/webp"=>img.LoadWebpFromBuffer(bytes),_=>Error.InvalidData};
                iw=img.GetWidth();ih=img.GetHeight();
                if(err!=Error.Ok||iw<1||ih<1||iw>10000||ih>10000||(long)iw*ih>50000000)throw new InvalidDataException();
                img.Convert(Image.Format.Rgba8);
            }
            var raw=kind=="image"?img.GetData():Array.Empty<byte>();
            double scale=fit=="cover"?Math.Max((double)w/iw,(double)h/ih):Math.Min((double)w/iw,(double)h/ih);
            // Background tiles are immutable. Share complete single-colour tiles.
            uint[]? solid=null;
            if(kind=="solid"){solid=new uint[Paper.Tile*Paper.Tile];Array.Fill(solid,baseColor);}
            for(int ty=0;ty<h;ty+=Paper.Tile)for(int tx=0;tx<w;tx+=Paper.Tile){
                var key=(tx/Paper.Tile,ty/Paper.Tile);
                if(solid!=null&&tx+Paper.Tile<=w&&ty+Paper.Tile<=h){
                    result.Pixels[key]=solid;result.Dirty.Add(key);continue;
                }
                var tile=result.Pixels[key]=new uint[Paper.Tile*Paper.Tile];result.Dirty.Add(key);
                for(int y=ty;y<Math.Min(h,ty+Paper.Tile);y++)for(int x=tx;x<Math.Min(w,tx+Paper.Tile);x++){
                    uint c=baseColor;
                    double u=x+.5-w*.5,v=y+.5-h*.5;
                    if(kind=="gradient"){
                        double t=Math.Clamp(shape=="radial"?2*Math.Sqrt(u*u+v*v)/diag:.5+(u*dx+v*dy)/span,0,1)*(stops.Length-1);
                        int i=Math.Min((int)t,stops.Length-2);
                        c=stops[i].Lerp(stops[i+1],(float)(t-i)).ToAbgr32();
                    }else if(kind=="image"){
                        int ix=fit=="tile"?x*fullWidth/w%iw:(int)Math.Floor(u/scale+iw*.5);
                        int iy=fit=="tile"?y*fullHeight/h%ih:(int)Math.Floor(v/scale+ih*.5);
                        if(ix>=0&&ix<iw&&iy>=0&&iy<ih){
                            int j=(iy*iw+ix)*4;
                            c=Paper.Composite(baseColor,BitConverter.ToUInt32(raw,j),1,LayerBlend.Normal);
                        }
                    }
                    tile[(y-ty)*Paper.Tile+x-tx]=c;
                }
            }
            return result;
        }
    }
    private static Paper? PrepareBackdrop(string data,Paper canvas){
        if(data=="")return null;
        try{return BackgroundSpec.Read(data).Render(canvas.Width,canvas.Height,canvas.Width,canvas.Height);}
        catch(Exception e){throw new InvalidDataException("背景を読み込めません",e);}
    }
    private void UseBackdrop(string data,Paper? prepared){
        if(bottomPaper!=null)cache.Remove(bottomPaper);
        backdrop=data;bottomPaper=prepared;compositeView=null;
        backgroundEye.SetPressedNoSignal(prepared?.Visible??true);
        backgroundButton.Icon=prepared==null?null:MakeIcon(prepared);
        QueueRedraw();
    }
    private void ApplyBackdrop(string data){
        if(data==backdrop){Result("unchanged","background_same");return;}
        var start=Time.GetTicksUsec();
        string old=backdrop;
        var prepared=PrepareBackdrop(data,paper);
        UseBackdrop(data,prepared);
        journal.Record(null,2L*(old.Length+data.Length),redo=>{
            string next=redo?data:old;UseBackdrop(next,PrepareBackdrop(next,paper));
        });
        diagnostics?.Write("background_change",(Time.GetTicksUsec()-start)/1000d,BackgroundSpec.Read(data).kind);
        Result("changed","background");
    }
    private void BuildBackdrop(Node parent){
        var row=Put(parent,new HBoxContainer());
        backgroundEye=Put(row,new CheckBox{ButtonPressed=true,TooltipText="背景を表示"});
        backgroundEye.Toggled+=v=>{var s=BackgroundSpec.Read(backdrop);s.visible=v;ApplyBackdrop(s.Encode());};
        backgroundButton=Btn(row,"背景",EditBackdrop,46);
        backgroundButton.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        backgroundButton.ExpandIcon=true;backgroundButton.AddThemeConstantOverride("icon_max_width",36);
        backgroundButton.TooltipText="背景を設定";
    }
    private void EditBackdrop(){
        diagnostics?.Write("background_open");
        var s=BackgroundSpec.Read(backdrop);
        var dialog=new ConfirmationDialog{Title="背景を設定",OkButtonText="適用",CancelButtonText="キャンセル",DialogHideOnOk=false};
        AddChild(dialog);
        var body=DialogBody(dialog);
        var columns=Put(body,new BoxContainer{Vertical=GetViewport().GetVisibleRect().Size.X<720});
        columns.AddThemeConstantOverride("separation",20);
        var leftBox=Put(columns,new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        var rightBox=Put(columns,new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill});
        foreach(var box in new[]{leftBox,rightBox})box.AddThemeConstantOverride("separation",9);
        OptionButton Choice(Node parent,string title,params string[] values){
            var line=Put(parent,new HBoxContainer());Put(line,new Label{Text=title});
            var o=Put(line,new OptionButton{SizeFlagsHorizontal=SizeFlags.ExpandFill,CustomMinimumSize=new(0,36),FitToLongestItem=false});
            foreach(var v in values)o.AddItem(v);
            return o;
        }
        var kind=Choice(leftBox,"種類","単色","グラデーション","画像");
        var gradient=Put(leftBox,new VBoxContainer());
        var stops=Put(gradient,new HFlowContainer());
        int index=0;
        var tools=Put(gradient,new HBoxContainer());
        var wheel=Put(leftBox,new ColorPicker{EditAlpha=false,PickerShape=ColorPicker.PickerShapeType.HsvWheel,
            SamplerVisible=false,ColorModesVisible=false,SlidersVisible=false,HexVisible=false,PresetsVisible=false});
        var line=Put(leftBox,new HBoxContainer());Put(line,new Label{Text="色コード"});
        var hex=Put(line,new LineEdit{MaxLength=7,SizeFlagsHorizontal=SizeFlags.ExpandFill,CustomMinimumSize=new(0,36)});
        var directions=Put(leftBox,new VBoxContainer());
        var shape=Choice(directions,"形","直線","円形");
        int[] angles={90,270,0,180,45,135};
        var direction=Choice(directions,"方向","上から下","下から上","左から右","右から左","左上から右下","右上から左下");
        var images=Put(leftBox,new VBoxContainer());
        var fit=Choice(images,"配置","全体を覆う","全体を収める","敷き詰める");
        var preview=Put(rightBox,new TextureRect{CustomMinimumSize=new(220,240),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered});
        Put(rightBox,new Label{Text="「適用」を押すまで作品は変わりません。",AutowrapMode=TextServer.AutowrapMode.WordSmart});
        var presets=Choice(rightBox,"プリセット");
        var note=Put(body,new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart});
        bool updating=false;
        void Preview(){
            dialog.GetOkButton().Disabled=true;
            if(s.kind=="image"&&s.image==""){preview.Texture=null;note.Text="画像を選択してください";return;}
            float k=240f/Math.Max(paper.Width,paper.Height);
            int w=Math.Max(1,(int)(paper.Width*k)),h=Math.Max(1,(int)(paper.Height*k));
            try{
                var sample=s.Render(w,h,paper.Width,paper.Height);sample.Visible=true;
                using var img=Image.CreateFromData(w,h,false,Image.Format.Rgba8,Paper.FlattenWhite(new[]{sample}));
                preview.Texture=ImageTexture.CreateFromImage(img);note.Text="";dialog.GetOkButton().Disabled=false;
            }catch(Exception){preview.Texture=null;note.Text="画像を読み込めません";Result("rejected","background_image");}
        }
        Button add=null!,remove=null!,delete=null!; add=Btn(tools,"色を追加",()=>{s.colors.Add(s.colors[index]);index=s.colors.Count-1;Sync();});
        remove=Btn(tools,"選んだ色を削除",()=>{s.colors.RemoveAt(index);index=0;Sync();});
        void Sync(){
            updating=true;
            kind.Select(s.kind=="solid"?0:s.kind=="gradient"?1:2);
            gradient.Visible=directions.Visible=s.kind=="gradient";images.Visible=s.kind=="image";
            shape.Select(s.shape=="linear"?0:1);direction.Select(Array.IndexOf(angles,s.angle));
            direction.GetParent<Control>().Visible=s.shape=="linear";
            fit.Select(s.fit=="cover"?0:s.fit=="contain"?1:2);
            foreach(Node child in stops.GetChildren()){stops.RemoveChild(child);child.QueueFree();}
            for(int i=0;i<s.colors.Count;i++){
                int j=i;
                var b=Btn(stops,j==index?"●":"",()=>{index=j;Sync();},32);
                b.CustomMinimumSize=new(34,32);
                var style=new StyleBoxFlat{BgColor=new Color(s.colors[i]),BorderColor=TextColor};style.SetBorderWidthAll(i==index?3:1);
                b.AddThemeStyleboxOverride("normal",style);
            }
            add.Disabled=s.colors.Count>=12;remove.Disabled=s.colors.Count<=2;
            hex.Text=s.kind=="gradient"?s.colors[index]:s.color;wheel.Color=new Color(hex.Text);
            updating=false;Preview();
        }
        void SetColor(string c){
            if(s.kind=="gradient"){
                s.colors[index]=c;
                ((StyleBoxFlat)stops.GetChild<Button>(index).GetThemeStylebox("normal")).BgColor=new Color(c);
            }else s.color=c;
            Preview();
        }
        wheel.ColorChanged+=c=>{if(!updating){hex.Text="#"+c.ToHtml(false);SetColor(hex.Text);}};
        hex.TextChanged+=c=>{
            if(c.Length==6)c="#"+c;
            if(c.Length!=7||c[0]!='#'||!c[1..].All(Uri.IsHexDigit)){note.Text="色コードは # と16進数6桁です";dialog.GetOkButton().Disabled=true;return;}
            updating=true;wheel.Color=new Color(c);updating=false;SetColor(c);
        };
        kind.ItemSelected+=i=>{s.kind=i==0?"solid":i==1?"gradient":"image";Sync();};
        direction.ItemSelected+=i=>{s.angle=angles[i];Preview();};
        shape.ItemSelected+=i=>{s.shape=i==0?"linear":"radial";Sync();};
        fit.ItemSelected+=i=>{s.fit=i==0?"cover":i==1?"contain":"tile";Preview();};
        void Choose(bool picture,Action<string> use){
            var picker=new FileDialog{Access=FileDialog.AccessEnum.Filesystem,FileMode=FileDialog.FileModeEnum.OpenFile,
                UseNativeDialog=OS.GetName()=="iOS",Filters=picture?new[]{"*.png,*.jpg,*.jpeg,*.webp ; 画像"}:new[]{"*.json ; 背景プリセット"}};
            dialog.AddChild(picker);
            picker.FileSelected+=path=>{
                try{
                    if(new FileInfo(path).Length>(picture?12:64)*1024*1024)throw new InvalidDataException();
                    use(path);
                }catch(Exception){note.Text="ファイルの形式またはサイズを確認してください";Result("failed","background_file");}
                picker.QueueFree();
            };
            picker.Canceled+=()=>picker.QueueFree();picker.PopupCenteredRatio(.8f);
        }
        Btn(images,"画像を選択",()=>Choose(true,path=>{
            var mime=Path.GetExtension(path).ToLowerInvariant() switch{".png"=>"png",".webp"=>"webp",_=>"jpeg"};
            s.image="data:image/"+mime+";base64,"+Convert.ToBase64String(File.ReadAllBytes(path));Preview();
        }));
        var rows=new List<(string name,string data)>();
        foreach(var (name,color) in new[]{("白","#ffffff"),("ピンク","#dc3b86")})rows.Add((name,new BackgroundSpec{color=color}.Encode()));
        rows.Add(("空",new BackgroundSpec{kind="gradient",colors=new(){"#398bde","#b9e3ff","#ffffff"}}.Encode()));
        rows.Add(("夕焼け",new BackgroundSpec{kind="gradient",colors=new(){"#6b72bc","#eb99ad","#ffd39b"}}.Encode()));
        string file=Path.Combine(DataPath("設定"),"背景.json");
        Btn(rightBox,"呼び出す",()=>{s=BackgroundSpec.Read(rows[presets.Selected].data);index=0;Sync();});
        var nameField=Put(rightBox,new LineEdit{PlaceholderText="背景の名前",MaxLength=60,CustomMinimumSize=new(0,34)});
        var actions=Put(rightBox,new HFlowContainer());
        void WriteRows(string path){
            var entries=new JsonArray();
            foreach(var r in rows.Skip(4))entries.Add(new JsonObject{["name"]=r.name,["fill"]=JsonNode.Parse(r.data)});
            var data=new JsonObject{["format"]="rakugaki-background-presets",["schema"]=1,["presets"]=entries}.ToJsonString();
            if(System.Text.Encoding.UTF8.GetByteCount(data)>60*1024*1024)throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path+".tmp",data);File.Move(path+".tmp",path,true);
        }
        void ReadRows(string path){
            var doc=JsonNode.Parse(File.ReadAllText(path))!;
            if((string?)doc["format"]!="rakugaki-background-presets"||(int?)doc["schema"]!=1)throw new InvalidDataException();
            var incoming=doc["presets"]!.AsArray();
            if(rows.Count+incoming.Count>104)throw new InvalidDataException();
            var batch=new List<(string,string)>();
            foreach(var entry in incoming){
                string name=((string)entry!["name"]!).Trim();
                if(name.Length is 0 or >60)throw new InvalidDataException();
                var spec=BackgroundSpec.Read(entry["fill"]!.ToJsonString());
                batch.Add((name,spec.Encode()));
            }
            rows.AddRange(batch);
        }
        Btn(actions,"プリセット登録",()=>{
            if(rows.Count>=104||dialog.GetOkButton().Disabled||nameField.Text.Trim()==""){note.Text="登録名・背景・登録数を確認してください";return;}
            rows.Add((nameField.Text.Trim(),s.Encode()));Save(rows.Count-1);
        });
        delete=Btn(actions,"登録を削除",()=>{if(presets.Selected>=4){rows.RemoveAt(presets.Selected);Save(0);}});
        void ListRows(int i){
            presets.Clear();foreach(var row in rows)presets.AddItem(row.name);presets.Select(i);delete.Disabled=i<4;
        }
        void Save(int i){
            try{WriteRows(file);ListRows(i);note.Text="端末に保存しました";diagnostics?.Write("background_presets",0,$"count={rows.Count-4}");}
            catch(Exception){note.Text="プリセットを保存できません";Result("failed","background_save");rows.RemoveRange(4,rows.Count-4);try{if(File.Exists(file))ReadRows(file);}catch(Exception){}ListRows(0);}
        }
        presets.ItemSelected+=i=>delete.Disabled=i<4;
        Btn(actions,"プリセットを書き出す",()=>{
            try{WriteRows(Path.Combine(DataPath("書き出し"),"背景-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".json"));note.Text="データ／書き出し に保存しました";Result("saved","background_export");}
            catch(Exception){note.Text="書き出せません";Result("failed","background_export");}
        });
        Btn(actions,"プリセットを読み込む",()=>Choose(false,path=>{ReadRows(path);Save(rows.Count-1);}));
        dialog.Confirmed+=()=>{
            if(dialog.GetOkButton().Disabled)return;
            try{ApplyBackdrop(s.Encode());dialog.Hide();}
            catch(Exception ex){diagnostics?.Error("background_apply",ex);Result("failed","background_apply");note.Text="背景を適用できません";}
        };
        dialog.Canceled+=()=>Result("canceled","background");
        dialog.VisibilityChanged+=()=>{if(!dialog.Visible)dialog.QueueFree();};
        Sync();
        try{if(File.Exists(file))ReadRows(file);}catch(Exception){note.Text="背景プリセットを読み込めません";actions.Hide();}
        ListRows(0);PopupSizedDialog(dialog,680,760);
    }
}
