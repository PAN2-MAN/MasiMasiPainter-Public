using Godot;
using System;
using System.Collections.Generic;
using System.Text;
using MasiMasiPainter.Core;
namespace MasiMasiPainter.App;
public partial class Main
{
    private readonly FontFile lettering=new();
    private Paper RenderCaption(TextSpec spec,int w,int h){
        try{return PaintGlyphs(spec,w,h);}finally{lettering.ClearSizeCache(0);}
    }
    private Paper PaintGlyphs(TextSpec spec,int w,int h){
        var result=new Paper(false,w,h){Name="テキスト",Caption=spec};
        int size=spec.Size,step=(int)Math.Round(size*spec.Leading/100d);
        var glyphs=new List<(int id,int x,int y)>();
        var rules=new List<(int x,int y,int length)>();
        int line=0;
        foreach(string row in spec.Content.Replace("\r","").Split('\n')){
            var run=new List<(int id,int advance)>();
            int length=0;
            foreach(var ch in row.EnumerateRunes()){
                int id=(int)lettering.GetGlyphIndex(size,ch.Value,0);
                if(id==0&&!Rune.IsWhiteSpace(ch))throw new InvalidOperationException("unsupported_character");
                int advance=size;
                if(!spec.Vertical){
                    if(id==0)advance=size/2;
                    else{
                        lettering.RenderGlyph(0,new(size,0),id);
                        advance=(int)Math.Round(lettering.GetGlyphAdvance(0,size,id).X);
                    }
                }
                run.Add((id,advance));length+=advance+spec.Spacing;
            }
            if(run.Count!=0)length-=spec.Spacing;
            int pos=-length*spec.Align/2;
            rules.Add(spec.Vertical?(-line*step,pos,length):(pos,line*step,length));
            foreach(var (id,advance) in run){
                int x=spec.Vertical?-line*step:pos,y=spec.Vertical?pos:line*step;
                if(id!=0)glyphs.Add((id,x,y));
                pos+=advance+spec.Spacing;
            }
            line++;
        }
        void Dot(int x,int y,uint color,byte a){
            if(spec.Mirror)x=-x-1;
            (int u,int v)=spec.Angle switch{1=>(-y-1,x),2=>(-x-1,-y-1),3=>(y,-x-1),_=>(x,y)};
            result.TextPixel(spec.X+u,spec.Y+v,color,a);
        }
        int baseline=(int)Math.Round(lettering.GetAscent(size));
        void Paint(int border,uint color){
            var scale=new Vector2I(size,border);
            var pages=new Dictionary<int,(byte[] pixels,int stride)>();
            foreach(var (id,_,_) in glyphs)lettering.RenderGlyph(0,scale,id);
            foreach(var (id,x,y) in glyphs){
                int page=lettering.GetGlyphTextureIdx(0,scale,id);
                var uv=lettering.GetGlyphUVRect(0,scale,id);
                if(page<0||uv.Size.X<=0||uv.Size.Y<=0)continue;
                if(!pages.TryGetValue(page,out var pixels)){
                    using var atlas=lettering.GetTextureImage(0,scale,page);
                    if(atlas==null)throw new InvalidOperationException("font_texture");
                    using var image=(Image)atlas.Duplicate();
                    image.Convert(Image.Format.Rgba8);
                    pages[page]=pixels=(image.GetData(),image.GetWidth());
                }
                var offset=lettering.GetGlyphOffset(0,scale,id);
                int left=x+(int)Math.Round(offset.X),top=y+baseline+(int)Math.Round(offset.Y);
                for(int j=0;j<(int)uv.Size.Y;j++){
                    int i=((int)uv.Position.Y+j)*pixels.stride+(int)uv.Position.X;
                    int skew=spec.Italic?(baseline-j-(int)offset.Y)/5:0;
                    for(int k=0;k<(int)uv.Size.X;k++){
                        byte a=pixels.pixels[(i+k)*4+3];if(a==0)continue;
                        Dot(left+k+skew,top+j,color,a);
                    }
                }
            }
        }
        int bold=spec.Bold?Math.Max(1,size/32):0;
        if(spec.Outline>0)Paint(spec.Outline+bold,spec.Edge);
        if(bold>0)Paint(bold,spec.Color);
        Paint(0,spec.Color);
        foreach(var (x,y,length) in rules){
            void Rule(int at){
                for(int i=0;i<length;i++)for(int j=0;j<Math.Max(1,size/18);j++)
                    if(spec.Vertical)Dot(x+at+j,y+i,spec.Color,255);else Dot(x+i,y+at+j,spec.Color,255);
            }
            if(spec.Underline)Rule(size);
            if(spec.Strike)Rule(size/2);
        }
        return result;
    }
}
