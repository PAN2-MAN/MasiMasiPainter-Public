using Godot;
using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
namespace MasiMasiPainter.App;
public partial class Main
{
    private string NightPresetFile=>Path.Combine(DataPath("設定"),"night-finishes.json");
    private Dictionary<string,int[]> ReadNightPresets(){
        if(!File.Exists(NightPresetFile))return new(StringComparer.Ordinal);
        var data=JsonSerializer.Deserialize<Dictionary<string,int[]>>(File.ReadAllText(NightPresetFile))??new();
        foreach(var pair in data)if(pair.Key.Length>60||pair.Value==null||pair.Value.Length!=6||
            Array.Exists(pair.Value,n=>n<0||n>100))throw new InvalidDataException("preset");
        return data;
    }
    private void BuildNightPresets(){
        var choice=Put(filterFields,new OptionButton{FitToLongestItem=false});
        var name=Put(filterFields,new LineEdit{PlaceholderText="仕上げセットの登録名",MaxLength=60});
        var row=Put(filterFields,new HBoxContainer());
        var saved=new Dictionary<string,int[]>(StringComparer.Ordinal);
        void Refresh(){
            choice.Clear();choice.AddItem("標準の夜間写真");
            foreach(string key in saved.Keys)choice.AddItem(key);
        }
        try{saved=ReadNightPresets();}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException){
            diagnostics?.Error("night_preset_load",ex);
        }
        Refresh();
        Btn(row,"読込",()=>{
            int index=choice.Selected;if(index<0)return;
            int[] values=index==0?new[]{35,65,25,35,35,35}:saved[choice.GetItemText(index)];
            for(int i=0;i<6;i++)filterValues[i].SetValueNoSignal(values[i]);
            name.Text=index==0?"":choice.GetItemText(index);
            FilterFieldChanged();diagnostics?.Write("night_preset_load",0,"loaded");
        });
        Btn(row,"登録",()=>{
            string key=name.Text.Trim();
            if(key.Length==0){filterInfo.Text="登録名を入力してください";diagnostics?.Write("night_preset_save",0,"empty_name");return;}
            try{
                var next=ReadNightPresets();
                next[key]=filterValues.ConvertAll(v=>(int)v.Value).ToArray();
                Directory.CreateDirectory(DataPath("設定"));
                string temp=NightPresetFile+"."+Guid.NewGuid().ToString("N")+".tmp";
                File.WriteAllText(temp,JsonSerializer.Serialize(next));
                File.Move(temp,NightPresetFile,true);saved=next;Refresh();
                choice.Select(Array.IndexOf(new List<string>(saved.Keys).ToArray(),key)+1);
                filterInfo.Text="仕上げセットを登録しました";diagnostics?.Write("night_preset_save",0,"saved");
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException){
                diagnostics?.Error("night_preset_save",ex);filterInfo.Text="登録できませんでした";
            }
        });
    }
}
