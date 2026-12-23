using System;
using System.IO;
using Godot;
namespace MasiMasiPainter.App;

public partial class Main
{
    private readonly OptionButton fingerHold=new();
    private string InputFile=>Path.Combine(DataPath("設定"),"input-v2.bin");
    private string inputLoadState="defaults";
    private bool inputDirty;
    private long inputSource;
    private WeakReference<MasiMasiPainter.Core.WorkLog>? inputSession;
    private int InputFlags=>
        (tapFill.ButtonPressed?1:0)|(early.ButtonPressed?2:0)|(palm.ButtonPressed?4:0)|
        (allowFinger.ButtonPressed?8:0)|(autoHold.ButtonPressed?16:0)|(fingerHold.Selected==0?32:0);
    private string InputState=>$"flags={InputFlags} strength={(int)holdStrength.Value}";
    private void SetupInputPreferences(){
        fingerHold.AddItem("スポイト");fingerHold.AddItem("何もしない");
        Put(options["設定"],new Label{Text="指の長押し"});Put(options["設定"],fingerHold);
        if(OS.GetCmdlineUserArgs().Length!=0||DisplayServer.GetName()=="headless")return;
        LoadInputPreferences();
        WatchInputPreferences();
    }
    private void WatchInputPreferences(){
        var timer=new Timer{OneShot=true,WaitTime=.45};AddChild(timer);
        timer.Timeout+=()=>{
            if(drawing||contacts.Count>0||Input.IsMouseButtonPressed(MouseButton.Left)){timer.Start();return;}
            SaveInputPreferences();
        };
        void Schedule(){
            inputDirty=true;timer.Start();
            inputSource=diagnostics?.Current??0;
            inputSession=diagnostics==null?null:new(diagnostics);
            diagnostics?.Write("input_settings_change",0,InputState);
        }
        foreach(var box in new[]{tapFill,early,palm,allowFinger,autoHold})box.Toggled+=_=>Schedule();
        fingerHold.ItemSelected+=_=>Schedule();
        holdStrength.ValueChanged+=_=>Schedule();
    }
    private void LoadInputPreferences(){
        try{
            string source=InputFile;
            bool legacy=!File.Exists(source);
            if(legacy)source=Path.Combine(DataPath("設定"),"input-v1.bin");
            if(!File.Exists(source)){inputLoadState="defaults";return;}
            using var file=new BinaryReader(File.OpenRead(source));
            if(file.BaseStream.Length!=8||file.ReadInt32()!=0x31494d4d)throw new InvalidDataException();
            int flags=file.ReadByte(),strength=file.ReadByte();
            if(flags>63||strength is <10 or >80||file.ReadUInt16()!=((flags<<8|strength)^65535))throw new InvalidDataException();
            int bit=1;
            foreach(var box in new[]{tapFill,early,palm,allowFinger,autoHold}){
                box.SetPressedNoSignal((flags&bit)!=0);bit*=2;
            }
            // Old versions enabled finger drawing by default.
            if(legacy)allowFinger.SetPressedNoSignal(false);
            fingerHold.Select((flags&32)!=0?0:1);holdStrength.SetValueNoSignal(strength);
            inputLoadState="loaded";
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException){
            inputLoadState="rejected "+ex.GetType().Name;
        }finally{diagnostics?.Write("input_settings_load",0,inputLoadState+" "+InputState);}
    }
    private void SaveInputPreferences(){
        if(!inputDirty)return;
        using var owner=inputSource!=0&&inputSession!=null&&inputSession.TryGetTarget(out var log)&&log==diagnostics?log.Use(inputSource):(IDisposable?)null;
        var start=Time.GetTicksUsec();
        try{
            Directory.CreateDirectory(DataPath("設定"));
            string temp=InputFile+".tmp";
            using(var writer=new BinaryWriter(File.Create(temp))){
                int flags=InputFlags,strength=(int)holdStrength.Value;
                writer.Write(0x31494d4d);writer.Write((byte)flags);writer.Write((byte)strength);
                writer.Write((ushort)((flags<<8|strength)^65535));
            }
            File.Move(temp,InputFile,true);inputDirty=false;
            diagnostics?.Write("input_settings_saved",(Time.GetTicksUsec()-start)/1000d,InputState);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
            diagnostics?.Write("input_settings_failed",(Time.GetTicksUsec()-start)/1000d,ex.GetType().Name);
            status.Text="入力設定を保存できませんでした";
        }
    }
}
