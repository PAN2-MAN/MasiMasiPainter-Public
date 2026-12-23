using System;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private void TestWet(){
        try{
            var p=new Paper(false,257,143);
            var config=new WetSettings(4,0xff0000ff,100,0,0,0);
            p.Begin(0x00ff00,255);
            var line=new AirbrushPath(p,20,new(100,0,false,Tip.Outline,Wet:config));
            line.Add(20,70,10,1);line.Add(235,70,10,1);line.Add(128,25,10,1);line.Add(128,120,10,1);
            line.Finish();p.End();
            if(p.At(40,81)!=0xff0000ff||p.At(40,85)!=0||p.At(116,70)!=0xff00ff00||p.At(128,70)!=0xff00ff00)
                throw new Exception("edge coverage");
            p.Travel(false);if(p.At(128,70)!=0)throw new Exception("edge undo");
            p.Travel(true);
            p.Begin(255,255);
            var wet=new AirbrushPath(p,12,new(100,0,false,Tip.Water,Wet:config));
            wet.Add(40,70,6,1);wet.Add(40,105,6,1);wet.Finish();p.End();
            if((p.At(40,105)&0xff00)==0)throw new Exception("pickup");
            p.Travel(false);if(p.At(40,105)!=0)throw new Exception("water undo");
            var rng=new Random(34);
            foreach(int w in new[]{1,3,7,8,9,51,257,3638}){
                var sample=new Paper(false,w,17);sample.SelectRegion("all");
                for(int test=0;test<8;test++){
                    var bits=sample.Region!;
                    for(int i=0;i<bits.Length;i++)bits[i]=test==0||rng.Next(10)==0;
                    var clip=sample.CopyRegion();
                    for(int i=0;i<bits.Length;i++){
                        int x=i%w-(clip?.Left??0),y=i/w-(clip?.Top??0);
                        bool selected=clip!=null&&(uint)x<clip.W&&(uint)y<clip.H&&clip.Selected[y*clip.W+x];
                        if(selected!=bits[i])throw new Exception("mask "+w);
                    }
                }
            }
            var preview=new Paper.Clip(0,0,3,2,new uint[]{0xff0000ff,0,0xff00ff00,0xffff0000,0xffffffff,0x800000ff},new(6,true));
            preview.Selected[4]=false;
            using var image=ClipImage(preview);
            if(image.GetPixel(0,0).ToAbgr32()!=0xff0000ff||image.GetPixel(2,0).ToAbgr32()!=0xff00ff00||
                image.GetPixel(0,1).ToAbgr32()!=0xffff0000||image.GetPixel(1,1).A!=0||image.GetPixel(2,1).ToAbgr32()!=0x800000ff)
                throw new Exception("preview channels or selection hole");
            foreach(int divisions in new[]{1,2,3,12}){
                var grid=Paper.RegionGrid(preview,1,1,0,divisions);
                for(int i=0;i<grid.Length;i++){
                    var uv=GridUV(i,divisions+1);
                    if(Math.Abs(uv.X*3-grid[i].X)>.0001||Math.Abs(uv.Y*2-grid[i].Y)>.0001)throw new Exception("preview UV");
                }
            }
            TestDirectionSquare();TestDirectionSquareInput();TestDecor();TestMaterials();TestPresets();GD.Print("R04 PASS");GetTree().Quit();
        }catch(Exception ex){GD.Print(ex);GetTree().Quit(1);}
    }
}
