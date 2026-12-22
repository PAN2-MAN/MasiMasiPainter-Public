using System;
using System.Collections.Generic;

namespace MasiMasiPainter.Core;

// Published masks are immutable. Clone shares tiles until a tile is written.
internal sealed class LayerMask
{
    private const int Block=4096;
    private readonly Dictionary<int,byte[]> blocks;
    private readonly HashSet<int> owned=new();
    private byte uniform;
    internal int Length {get;}
    internal long LongLength => (long)blocks.Count*Block;
    internal LayerMask(int length,byte value=0){
        Length=length;uniform=value;blocks=new();
    }
    private LayerMask(LayerMask other){
        Length=other.Length;uniform=other.uniform;blocks=new(other.blocks);
        other.owned.Clear();
    }
    internal LayerMask Clone()=>new(this);
    internal byte this[int index]{
        get {
            if((uint)index>=(uint)Length)throw new IndexOutOfRangeException();
            return blocks.TryGetValue(index/Block,out var b)?b[index%Block]:uniform;
        }
        set {
            if((uint)index>=(uint)Length)throw new IndexOutOfRangeException();
            int k=index/Block;
            if(this[index]==value)return;
            if(!owned.Contains(k)){
                byte[] b;
                if(blocks.TryGetValue(k,out var old))b=(byte[])old.Clone();
                else {b=new byte[Block];if(uniform!=0)Array.Fill(b,uniform);}
                blocks[k]=b;owned.Add(k);
            }
            blocks[k][index%Block]=value;
        }
    }
    internal void Invert(){
        uniform=(byte)(255-uniform);
        foreach(int k in new List<int>(blocks.Keys)){
            var b=(byte[])blocks[k].Clone();
            for(int i=0;i<b.Length;i++)b[i]=(byte)(255-b[i]);
            blocks[k]=b;owned.Add(k);
        }
    }
    internal bool Same(LayerMask other){
        if(Length!=other.Length)return false;
        if(uniform!=other.uniform)return false;
        foreach(int k in blocks.Keys)
            for(int i=k*Block;i<Math.Min(Length,(k+1)*Block);i++)if(this[i]!=other[i])return false;
        foreach(int k in other.blocks.Keys)
            if(!blocks.ContainsKey(k))
                for(int i=k*Block;i<Math.Min(Length,(k+1)*Block);i++)if(this[i]!=other[i])return false;
        return true;
    }
    internal void Write(System.IO.BinaryWriter writer){
        var buffer=new byte[Block];
        for(int start=0;start<Length;start+=Block){
            int n=Math.Min(Block,Length-start);
            if(blocks.TryGetValue(start/Block,out var b))writer.Write(b,0,n);
            else {Array.Fill(buffer,uniform);writer.Write(buffer,0,n);}
        }
    }
}
