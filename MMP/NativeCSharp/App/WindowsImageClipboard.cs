using System;
using System.IO;
using System.Runtime.InteropServices;

namespace MasiMasiPainter.App;

// Read-only access to the Windows clipboard. No clipboard contents are logged.
internal static class WindowsImageClipboard
{
    [DllImport("user32.dll",SetLastError=true)] private static extern bool OpenClipboard(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr handle);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] private static extern uint DragQueryFileW(IntPtr drop,uint index,System.Text.StringBuilder? path,uint size);

    internal static (string[] files,byte[]? dib) Read()
    {
        if(!OpenClipboard(IntPtr.Zero))throw new IOException("clipboard_busy");
        try{
            if(IsClipboardFormatAvailable(15)){
                IntPtr h=GetClipboardData(15);
                uint count=DragQueryFileW(h,uint.MaxValue,null,0);
                if(count>0&&count<=100){
                    var files=new string[count];
                    for(uint i=0;i<count;i++){
                        uint len=DragQueryFileW(h,i,null,0);
                        var path=new System.Text.StringBuilder(checked((int)len+1));
                        DragQueryFileW(h,i,path,len+1);files[i]=path.ToString();
                    }
                    return (files,null);
                }
            }
            uint format=IsClipboardFormatAvailable(17)?17u:IsClipboardFormatAvailable(8)?8u:0;
            if(format==0)return (Array.Empty<string>(),null);
            IntPtr data=GetClipboardData(format);
            ulong length=GlobalSize(data).ToUInt64();
            if(length<40||length>256*1024*1024)throw new InvalidDataException("clipboard_size");
            IntPtr ptr=GlobalLock(data);
            if(ptr==IntPtr.Zero)throw new IOException("clipboard_lock");
            try{var bytes=new byte[(int)length];Marshal.Copy(ptr,bytes,0,bytes.Length);return (Array.Empty<string>(),bytes);}
            finally{GlobalUnlock(data);}
        }finally{CloseClipboard();}
    }

    internal static (int width,int height,byte[] rgba) Decode(byte[] dib)
    {
        var span=dib.AsSpan();
        int I(int n)=>System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(n,4));
        int header=I(0);
        if(header<40||header>dib.Length)throw new InvalidDataException("dib_header");
        int w=I(4),signedH=I(8);
        if(w<1||signedH==int.MinValue)throw new InvalidDataException("dib_dimensions");
        int h=Math.Abs(signedH),bits=System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(14,2)),compression=I(16);
        if(h<1||w>10000||h>10000||(long)w*h>50000000||bits is not (24 or 32)||compression is not (0 or 3))
            throw new InvalidDataException("dib_format");
        int offset=header;
        if(compression==3){
            int mask=40;
            if(dib.Length<52||I(mask)!=0x00ff0000||I(mask+4)!=0x0000ff00||I(mask+8)!=0x000000ff)
                throw new InvalidDataException("dib_masks");
            if(header==40)offset+=12;
        }
        int stride=checked(((w*bits+31)/32)*4);
        if((long)offset+(long)stride*h>dib.Length)throw new InvalidDataException("dib_length");
        var rgba=new byte[checked(w*h*4)];
        bool alpha=false;
        if(bits==32)for(int y=0;y<h&&!alpha;y++)for(int x=0;x<w;x++)if(span[offset+y*stride+x*4+3]!=0){alpha=true;break;}
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int src=offset+(signedH>0?h-1-y:y)*stride+x*(bits/8),dst=(y*w+x)*4;
            rgba[dst]=span[src+2];rgba[dst+1]=span[src+1];rgba[dst+2]=span[src];
            rgba[dst+3]=bits==32&&alpha?span[src+3]:(byte)255;
        }
        return (w,h,rgba);
    }
}
