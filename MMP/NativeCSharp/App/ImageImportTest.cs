using Godot;
using System;
using System.IO;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestImageImport()
    {
        try{
            void Check(bool value,string label){if(!value)throw new Exception(label);}
            byte[] dib=new byte[48];
            void I(int pos,int n)=>System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(pos,4),n);
            I(0,40);I(4,2);I(8,1);dib[12]=1;dib[14]=24;
            dib[40]=255;dib[45]=255;
            var (w,h,rgba)=WindowsImageClipboard.Decode(dib);
            Check(w==2&&h==1&&rgba[2]==255&&rgba[4]==255&&rgba[3]==255,"dib");
            bool rejected=false;try{WindowsImageClipboard.Decode(new byte[4]);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"bad dib");
            testFolder=Path.Combine(Directory.GetCurrentDirectory(),".cache","tmp","image-import-test",Guid.NewGuid().ToString("N"));
            layers.Clear();layers.Add(new Paper(false,260,160));selected=0;journal.Clear();RefreshLayers();
            using(var basis=new MemoryStream()){
                Paper.SaveWork(basis,layers,selected);basis.Position=0;
                ResumeSettingsLog(basis,"image-test",false);
            }
            using var image=Image.CreateEmpty(20,10,false,Image.Format.Rgba8);image.Fill(Colors.Red);
            ImportImage(image,null,"test");
            Check(layers.Count==2&&selected==1&&paper.At(130,80)!=0&&paper.At(0,0)==0,"import fit");
            void Travel(bool forward){using var trace=diagnostics?.Use(diagnostics.Begin("command","history"));History(forward);diagnostics?.Write("command_end",0,"history");}
            var imported=paper;Travel(false);Check(layers.Count==1,"undo");
            Travel(true);Check(layers.Count==2&&paper==imported,"redo");
            EndLog();
            var bundle=LogBundle.Create(WorkRoot,workName,false,includeBases:true);
            using var archive=System.IO.Compression.ZipFile.OpenRead(bundle.Path);
            var replay=new RasterReplay(archive);
            using var reader=new StreamReader(archive.GetEntry(workName+".jsonl")!.Open());
            while(reader.ReadLine() is string record){replay.Read(record);if(replay.Problem!="")throw new Exception(replay.Problem+" "+record);}
            Check(replay.Ready&&replay.Canvas.At(130,80)==paper.At(130,80),"replay "+replay.Problem);
            GD.Print("image import PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
