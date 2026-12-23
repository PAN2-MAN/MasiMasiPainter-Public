using Godot;
using System.Collections.Generic;

namespace MasiMasiPainter.App;

public partial class Main
{
    private readonly Dictionary<string,Texture2D> railIcons=new();
    private void StyleRailButton(Button button,string label){
        string key=label.Replace("\n","");
        string path=key switch {
            "設定"=>"<path d='M9 3h6l1 3 3 1 2 5-2 5-3 1-1 3H9l-1-3-3-1-2-5 2-5 3-1Z'/><circle cx='12' cy='12' r='3'/>",
            "ブラシ"=>"<path d='m4 20 4-1 12-12-3-3L5 16Z M14 7l3 3'/>",
            "消しゴム"=>"<path d='m4 13 9-9a2 2 0 0 1 3 0l5 5a2 2 0 0 1 0 3l-8 8H9l-5-5a2 2 0 0 1 0-2Z M9 9l8 8 M12 20h10'/>",
            "投げ縄"=>"<path stroke-dasharray='2.5 2' d='M19 14c4-5 0-11-7-11S1 7 3 13s13 6 16 1Z'/><path d='M17 16c-3 2-3 5 0 5 2 0 3-2 2-4'/>",
            "投げ縄塗り"=>"<path d='M19 14c4-5 0-11-7-11S1 7 3 13s13 6 16 1Z M17 16c-3 2-3 5 0 5'/>",
            "スポイト"=>"<path d='m14 5 5 5 M16 7l-9 9-4 5 5-3 9-9 M14 5l3-3 5 5-3 3'/>",
            "バケツ"=>"<path d='m4 11 8-8 8 8-8 8Z M4 11h16 M19 16c-2 3-2 4 0 5 2-1 2-2 0-5'/>",
            "移動" or "移動変形"=>"<path d='M12 2v20 M2 12h20 M8 6l4-4 4 4 M8 18l4 4 4-4 M6 8l-4 4 4 4 M18 8l4 4-4 4'/>",
            "拡大縮小"=>"<path d='M4 9V4h5 M15 4h5v5 M20 15v5h-5 M9 20H4v-5 M7 7l4 4 M17 17l-4-4'/>",
            "自動選択"=>"<path d='m4 20 12-12 M14 5l3-3 5 5-3 3Z M5 4v4 M3 6h4'/>",
            "テキスト"=>"<path d='M4 5h16 M12 5v15 M8 20h8 M4 5v3 M20 5v3'/>",
            "グラデ"=>"<path d='M3 4h18v16H3Z M6 5v14 M9 5v14 M12 5v14 M15 5v14 M18 5v14'/>",
            "コマ割り"=>"<path d='M3 3h18v18H3Z M3 11h18 M12 3v8 M9 11v10'/>",
            "補助" or "メッシュ"=>"<path d='M3 3h18v18H3Z M9 3v18 M15 3v18 M3 9h18 M3 15h18'/>",
            _=>"<path d='M4 17c4-12 8 8 16-10 M4 20h16'/>",
        };
        if(!railIcons.TryGetValue(key,out var texture)){
            using var image=new Image();
            string svg="<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24' fill='none' stroke='#4168c7' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'>"+path+"</svg>";
            if(image.LoadSvgFromString(svg)!=Error.Ok)return;
            railIcons[key]=texture=ImageTexture.CreateFromImage(image);
        }
        foreach(string state in new[]{"font_color","font_hover_color","font_pressed_color","font_focus_color","font_hover_pressed_color","font_disabled_color"})
            button.AddThemeColorOverride(state,Colors.Transparent);
        var content=Put(button,new VBoxContainer{MouseFilter=MouseFilterEnum.Ignore});
        content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect,margin:1);
        content.AddThemeConstantOverride("separation",0);content.Alignment=BoxContainer.AlignmentMode.Center;
        Put(content,new TextureRect{Texture=texture,CustomMinimumSize=new(22,22),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,MouseFilter=MouseFilterEnum.Ignore});
        var caption=Put(content,new Label{Text=key,HorizontalAlignment=HorizontalAlignment.Center,ClipText=true,MouseFilter=MouseFilterEnum.Ignore});
        caption.AddThemeFontSizeOverride("font_size",9);
    }
}
