using System;
using System.IO;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestCaption(){
        try{
            void Check(bool ok,string msg){if(!ok)throw new Exception(msg+" "+status.Text);}
            testFolder=Path.Combine(Path.GetTempPath(),"R11",Guid.NewGuid().ToString("N"));
            layers.Clear();layers.Add(new Paper(false,640,480));selected=0;journal.Clear();RefreshLayers();StartLog();
            BeginCaption(true);CommitCaption();Check(layers.Count==1,"empty");
            const string forms="ー「、。ゃ…";
            var formsRun=VerticalRun(forms,48);
            for(int i=0;i<forms.Length;i++)
                Check(formsRun[i].id!=lettering.GetGlyphIndex(48,forms[i],0),"vertical form "+forms[i]);
            const string sample="東京の空\n試験AB";
            captionInput.Text=sample;typeSize.Value=48;PaintCaption(true);
            Check(textPreview!=null&&DisplayLayers().Count==2&&layers.Count==1,"preview");
            CommitCaption();
            Check(layers.Count==2&&paper.Caption?.Content==sample&&paper.ContentBounds()!=null,"render");
            var first=paper;var bounds=paper.ContentBounds()!.Value;
            GD.Print("bounds ",bounds.ToString());
            Check(bounds.Item3>120&&bounds.Item4>55&&bounds.Item4<150,"size");
            verticalType.ButtonPressed=true;heavyType.ButtonPressed=true;typeOutline.Value=2;textAnchor=new(360,30);CommitCaption();
            Check(paper!=first&&layers.Count==2&&paper.ContentBounds()!.Value.Item4>160,"vertical");
            var second=paper;Check(textPreview==null,"preview reset");History(false);Check(paper==first,"undo");History(true);Check(paper==second,"redo");
            using var stream=new MemoryStream();Paper.SaveWork(stream,layers,selected);stream.Position=0;
            var restored=Paper.LoadWork(stream,out var version);
            Check(version==10&&restored.layers[1].Caption==paper.Caption,"saved");
            var rebuilt=RenderCaption(restored.layers[1].Caption!,640,480);
            foreach(var (k,data) in second.Pixels)Check(rebuilt.Pixels[k].AsSpan().SequenceEqual(data),"render differs");
            Check(second.Duplicate().Caption==second.Caption,"duplicate");
            Check(!CanPaint(),"text protected");
            RasterizeCurrent();Check(paper.Caption==null&&CanPaint(),"raster");
            History(false);Check(paper.Caption==second.Caption,"restore type");
            var grid=new ComicGrid(2,2,20,12,10,4,true,0x0000ff);
            var frame=grid.Create(640,480)!;
            Check(frame.At(0,0)==0xffffffff&&frame.At(20,30)==0xff0000ff&&frame.At(100,100)==0&&frame.At(320,240)==0xffffffff,"comic pixels");
            Check((grid with{White=false}).Create(640,480)!.At(0,0)==0,"comic transparent");
            foreach(int rows in new[]{3,4,5,6}){
                var strip=(grid with{Strip=true,Columns=1,Rows=rows}).Create(640,480)!;
                Check(strip.At(320,20)==0xff0000ff&&strip.At(320,40)==0&&strip.At(30,40)==0xffffffff,"strip");
            }
            Check(Paper.SnapComic(0,0,100,17)==(100,0)&&Paper.SnapComic(0,0,18,100)==(18,100),"snap");
            var edit=(grid with{White=false}).Create(640,480)!;
            int Cut(int a,int b,int c,int d,bool remove=false)=>edit.EditComic(a,b,c,d,8,12,10,4,false,0xff0000ff,remove);
            Check(Cut(70,80,110,90)==0&&Cut(1,1,1,1,true)==0,"miss");
            Check(Cut(15,100,320,104)>0&&edit.At(80,95)!=0&&edit.At(80,100)==0&&edit.At(400,95)==0,"split");
            edit.Travel(false);Check(edit.At(80,95)==0,"undo split");edit.Travel(true);
            Check(Cut(100,60,100,60,true)>0&&edit.At(100,20)==0&&edit.At(20,20)==0&&edit.At(100,105)!=0,"remove");
            Check(Cut(350,10,500,245)>0,"diagonal");
            var settings=frame.Duplicate();
            Check(settings.EditComic(15,90,320,90,8,30,25,6,true,grid.Color,false)>0&&settings.Frame?.Stroke==6,"split settings");
            settings.Travel(false);Check(settings.Frame==grid,"undo settings");
            Check(frame.ChangeFrame(false,0,0,0,0,false)>0&&frame.At(0,0)==0,"clear outside");
            frame.Travel(false);Check(frame.Frame==grid&&frame.At(0,0)==uint.MaxValue,"undo outside");
            frame.Travel(true);Check(frame.Frame?.White==false,"redo outside");
            Check(frame.ChangeFrame(true,60,60,-100,0,false)<0,"off page");
            Check(frame.ChangeFrame(true,60,60,-8,-8,false)>0&&frame.At(12,50)!=0&&frame.At(20,50)==0,"move frame");
            frame.Travel(false);Check(frame.At(20,50)!=0&&frame.At(12,50)==0,"undo move");
            using var saved=new MemoryStream();Paper.SaveWork(saved,new[]{frame,second},0);saved.Position=0;
            var read=Paper.LoadWork(saved,out var format);
            Check(format==11&&read.layers[0].Frame==frame.Frame&&read.layers[1].Caption==second.Caption,"frame save");
            Check(read.layers[0].Duplicate().Frame==frame.Frame,"frame copy");
            Check(grid.Create(20,20)==null,"invalid grid");
            comicMargin.Value=500;CreateGrid();Check(layers.Count==2,"comic rejection");
            comicMargin.Value=20;CreateGrid();Check(layers.Count==3&&paper==second,"comic layer");
            History(false);Check(layers.Count==2,"comic undo");History(true);Check(layers.Count==3,"comic redo");
            layers.Clear();layers.AddRange(restored.layers);selected=1;journal.Clear();RefreshLayers();
            BeginCaption(false);Check(captionInput.Text==sample,"reopen");
            captionInput.Text="再編集";CommitCaption();
            Check(layers.Count==2&&paper.Caption?.Content=="再編集","edit saved");
            History(false);Check(paper.Caption?.Content==sample,"undo saved edit");
            Size=new(1152,648);LayoutStudio();ArmCaption();
            var hitBounds=paper.ContentBounds()!.Value;
            Check(CaptionHit(paper,new Vector2I(hitBounds.x-10,hitBounds.y))&&
                !CaptionHit(paper,new Vector2I(hitBounds.x-11,hitBounds.y)),"caption hit padding");
            var world=new Vector2I(hitBounds.x+hitBounds.width/2,hitBounds.y+hitBounds.height/2);
            var screen=Origin+(Vector2)world*CanvasScale;
            var original=paper.Caption!;
            CaptionPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=screen});
            CaptionPointer(new InputEventMouseMotion{Position=screen+new Vector2(20,0)});
            CaptionPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=false,Position=screen+new Vector2(20,0)});
            Check(paper.Caption?.X!=original.X,"caption move");
            Check(CaptionMode,"caption mode after move");
            var movedBounds=paper.ContentBounds()!.Value;
            var movedScreen=Origin+new Vector2(movedBounds.x+movedBounds.width/2,movedBounds.y+movedBounds.height/2)*CanvasScale;
            CaptionPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=movedScreen});
            CaptionPointer(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=false,Position=movedScreen});
            Check(captionDialog.Visible&&editingText==paper,"tap after move");captionDialog.Hide();
            History(false);Check(paper.Caption==original,"move undo");
            OpenCaptionAt(world);Check(deleteCaption.Visible,"edit delete button");
            DeleteCaption();Check(layers.Count==1,"delete caption");
            History(false);Check(layers.Count==2,"delete undo");
            EndLog();
            foreach(var file in Directory.GetFiles(LogFolder,"*.jsonl"))
                Check(!File.ReadAllText(file).Contains("東京"),"text in log");
            GD.Print("R11 PASS ",testFolder);GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
