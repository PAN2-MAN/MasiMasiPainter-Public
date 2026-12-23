using System;
using System.IO;
using System.Collections.Generic;
using Godot;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private readonly Dictionary<string,(double size,double opacity,bool pressure)> brushValues=new();
    private readonly Dictionary<string,int> brushKeys=new();
    private string activePreset="";
    private bool brushDirty;
    private string brushLoadState="defaults";
    private string BrushFile=>Path.Combine(DataPath("設定"),"brushes-v3.bin");
    private void InitBrushPreferences((Tip kind,string label)[] presets,Dictionary<string,Button> buttons){
        foreach(var (kind,label) in presets)
            brushKeys.Add(label,kind==Tip.Rainbow&&label==presets[8].label?256:(int)kind);
        foreach(var pair in brushKeys)brushButtons.Add(pair.Value,buttons[pair.Key]);
        activePreset=presets[0].label;
        if(OS.GetCmdlineUserArgs().Length!=0||DisplayServer.GetName()=="headless")return;
        LoadBrushPreferences();
        var timer=new Timer{OneShot=true,WaitTime=.6};
        WatchBrushDetails(Schedule);
        AddChild(timer);timer.Timeout+=()=>{
            if(draggedBrush!=null||drawing||contacts.Count!=0||Input.IsMouseButtonPressed(MouseButton.Left)){timer.Start();return;}
            SaveBrushPreferences();
        };
        void Schedule(){brushDirty=true;timer.Start();}
        spin.ValueChanged+=_=>Schedule();alpha.ValueChanged+=_=>Schedule();pressure.Toggled+=_=>Schedule();
    }
    private void LoadBrushPreferences(){
        try{
            string file=File.Exists(BrushFile)?BrushFile:Path.Combine(DataPath("設定"),"brushes-v2.bin");
            if(!File.Exists(file))file=Path.Combine(DataPath("設定"),"brushes-v1.bin");
            if(!File.Exists(file))return;
            using var input=new BinaryReader(File.OpenRead(file));
            int magic=input.ReadInt32();
            if(magic!=0x31504d4d&&magic!=0x32504d4d&&magic!=0x33504d4d&&magic!=0x34504d4d&&magic!=0x35504d4d&&magic!=0x36504d4d)throw new InvalidDataException();
            var restored=new Dictionary<string,(double size,double opacity,bool pressure)>();
            int count=input.ReadInt32();
            if(count<0||count>brushKeys.Count)throw new InvalidDataException();
            for(int i=0;i<count;i++){
                int key=input.ReadInt32();double size=input.ReadDouble(),opacity=input.ReadDouble();byte flag=input.ReadByte();
                if(!(size>=1&&size<=5000&&opacity>=0&&opacity<=100)||flag>1)throw new InvalidDataException();
                foreach(var pair in brushKeys)
                    if(pair.Value==key)restored.Add(pair.Key,(size,opacity,flag!=0));
            }
            double softSize=restored.TryGetValue("ぼかしフチペン",out var soft)?soft.size:12;
            Action? apply=magic!=0x31504d4d?ReadDetails(input,magic<0x36504d4d?softSize:null):null;
            Action? sets=magic>=0x33504d4d?ReadSets(input):null;
            int fill=magic>=0x34504d4d?input.ReadInt32():80;
            if(fill<0||fill>100)throw new InvalidDataException();
            if(restored.Count!=count||input.BaseStream.Position!=input.BaseStream.Length)throw new InvalidDataException();
            apply?.Invoke();
            if(magic<0x35504d4d&&apply!=null){
                double referenceSize=12;
                foreach(var pair in restored)if(brushKeys[pair.Key]==(int)Tip.Rainbow){referenceSize=pair.Value.size;break;}
                rainbowEdge.Value=rainbowEdge.Value==0?20:Math.Clamp(rainbowEdge.Value*100/referenceSize,0,500);
            }
            sets?.Invoke();bubbleFillRatio.Value=fill;brushValues.Clear();
            foreach(var pair in restored)brushValues.Add(pair.Key,pair.Value);
            if(restored.TryGetValue(activePreset,out var value)){
                spin.Value=value.size;alpha.Value=value.opacity;pressure.ButtonPressed=value.pressure;
            }
            brushLoadState="loaded count="+count;
        }catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){
            brushLoadState="rejected "+ex.GetType().Name;
        }
        diagnostics?.Write("brush_preferences_load",0,brushLoadState);
    }
    private void SaveBrushPreferences(){
        if(!brushDirty)return;
        var watch=System.Diagnostics.Stopwatch.StartNew();
        diagnostics?.Write("brush_preferences_save",0,"start");
        try{
            brushValues[activePreset]=tip==Tip.Eraser?beforeEraser:(spin.Value,alpha.Value,pressure.ButtonPressed);
            Directory.CreateDirectory(DataPath("設定"));
            var path=BrushFile;
            using(var output=new BinaryWriter(File.Create(path+".tmp"))){
                output.Write(0x36504d4d);output.Write(brushValues.Count);
                foreach(var pair in brushValues){
                    output.Write(brushKeys[pair.Key]);output.Write(pair.Value.size);
                    output.Write(pair.Value.opacity);output.Write(pair.Value.pressure);
                }
                WriteDetails(output);WriteSets(output);output.Write((int)bubbleFillRatio.Value);
            }
            File.Move(path+".tmp",path,true);brushDirty=false;
            diagnostics?.Write("brush_preferences_save",watch.Elapsed.TotalMilliseconds,"saved count="+brushValues.Count);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            diagnostics?.Write("brush_preferences_save",watch.Elapsed.TotalMilliseconds,"failed "+ex.GetType().Name);
            status.Text="ブラシ設定を保存できませんでした";
        }
    }
}
