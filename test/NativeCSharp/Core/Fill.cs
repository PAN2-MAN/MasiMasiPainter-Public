using System;
using System.Collections.Generic;

namespace MasiMasiPainter.Core;

public sealed partial class Paper
{
    public uint At(int x,int y) => Pixels.TryGetValue((x/Tile,y/Tile),out var a)
        ? a[y%Tile*Tile+x%Tile] : 0;

    // The canvas edge bounds the fill just like an ink boundary.
    public int FillConnected(int x,int y,uint color,int alpha,IReadOnlyList<Paper>? layers=null,int gap=0,bool vector=false,bool pixelGaps=true,bool multiGaps=true,bool curved=true)
    {
        if(IsVector)return NoFill("wrong_layer");
        if(alpha<=0)return NoFill("zero_opacity");
        return Apply(Analyze(x,y,layers,gap,vector,default,pixelGaps,multiGaps,curved),color,alpha);
    }
    internal sealed record Plan(List<(int start,int stop,int row)> Runs,bool Blank);
    internal Paper Snapshot()
    {
        var copy=new Paper(IsVector,Width,Height){Clipping=Clipping,AlphaLock=AlphaLock,FolderId=FolderId,Visible=Visible,BlendMode=BlendMode,LayerOpacity=LayerOpacity,Locked=Locked};
        foreach(var pair in Pixels)copy.Pixels.Add(pair.Key,pair.Value);
        copy.Paths.AddRange(Paths);
        return copy;
    }
    // One reusable workspace. Concurrent analyses have exclusive ownership,
    // and GC may reclaim all bands when the workspace is idle.
    private static WeakReference<byte[][]>? idleBands;
    internal Plan Analyze(int x,int y,IReadOnlyList<Paper>? layers,int gap,bool vector,System.Threading.CancellationToken token,bool pixelGaps=true,bool multiGaps=true,bool curved=true)
    {
        token.ThrowIfCancellationRequested();
        if((uint)x>=Width || (uint)y>=Height)return new(new(),false);
        if(layers!=null){foreach(var item in layers)if(item.Clipping){layers=ResolveClips(new(layers));break;}}
        // Resolve an empty color layer under a single visible ink layer once per fill.
        Paper? sole=null;
        if(layers!=null && layers.Count>1)
        {
            foreach(var layer in layers)
            {
                if(!layer.Visible || layer.Pixels.Count==0)continue;
                if(sole!=null || layer.LayerOpacity!=1){sole=null;break;}
                sole=layer;
            }
        }
        // The source is stable during analysis. Index its tiles once instead of hashing each neighbor.
        const int stride=(Limit+Tile-1)/Tile;
        bool compositeSingle=sole!=null;
        var source=sole??(layers==null || layers.Count==1 && layers[0]==this ? this : null);
        uint[][]? grid=null;
        if(source!=null){
            grid=new uint[stride*stride][];
            foreach(var (key,data) in source.Pixels)
                if((uint)key.Item1<stride && (uint)key.Item2<stride)grid[key.Item2*stride+key.Item1]=data;
        }
        uint Read(int u,int v)
        {
            if(grid!=null){
                var tile=grid[v/Tile*stride+u/Tile];
                if(tile==null)return 0;
                uint pixel=tile[v%Tile*Tile+u%Tile];
                return compositeSingle && (pixel>>24)==0?0:pixel;
            }
            uint result=0;
            for(int idx=0;idx<layers!.Count;idx++)
            {
                if(!layers[idx].Visible)continue;
                uint c=layers[idx].At(u,v);
                if(layers[idx].BlendMode!=LayerBlend.Normal){
                    result=Composite(result,c,layers[idx].LayerOpacity,layers[idx].BlendMode);continue;
                }
                c=(c&0xffffffu)|((uint)Math.Round((c>>24)*layers[idx].LayerOpacity)<<24);
                int a=(int)(c>>24);
                if(a==0)continue;
                if(a==255 || result==0){result=c;continue;}
                int b=(int)(result>>24)*(255-a);
                int total=a*255+b;
                uint mixed=(uint)((total+127)/255)<<24;
                for(int shift=0;shift<24;shift+=8)
                    mixed|=(uint)((((c>>shift)&255)*a*255+((result>>shift)&255)*b+total/2)/total)<<shift;
                result=mixed;
            }
            return result;
        }
        uint target=Read(x,y);
        if(Pixels.Count>0 && (layers==null || layers.Count==1 && layers[0]==this)
            && (!vector && gap==0 || Paths.Count==0) && Uniform(target))
        {
            var full=new List<(int,int,int)>(Limit);
            for(int row=0;row<Height;row++)full.Add((0,Width-1,row));
            return new(full,false);
        }
        var patches=new List<(int key,System.Numerics.Vector2 point,float radius)>();
        var faces=vector?new Faces():null;
        var walls=gap>0 || vector?Boundary(gap,faces,layers==null?null:
            new List<Paper>(layers).FindAll(l=>l.Visible && l.LayerOpacity>0),patches):null;
        if(pixelGaps && gap>0 && target==0 && source is { IsVector:false, Paths.Count:0 })
            source.PixelGaps(gap,walls!,patches,token,curved);
        else if(pixelGaps && multiGaps && gap>0 && target==0 && source==null && layers!=null){
            // Inspect candidate ends on each raster, checking both sides against visible ink.
            foreach(var layer in layers)
                if(layer.Visible && layer.LayerOpacity>0 && !layer.IsVector && layer.Paths.Count==0)
                    layer.PixelGaps(gap,walls!,patches,token,curved,Read);
        }
        var spans=new List<(int start,int stop,int row)>();
        var seeds=new Stack<(int,int)>();
        bool blank=Pixels.Count==0 && (walls==null || walls.Count==0);
        if(layers!=null)foreach(var layer in layers)blank &= layer.Pixels.Count==0;
        if(blank)
        {
            for(int row=0;row<Height;row++)spans.Add((0,Width-1,row));
            return new(spans,true);
        }
        if(grid!=null && target==0 && faces==null && source!.Pixels.Count<stride*stride/3){
            // Materialize only the horizontal bands reached by the flood.
            const int bandHeight=8;
            var bands=new byte[(Limit+bandHeight-1)/bandHeight][];
            var lease=System.Threading.Interlocked.Exchange(ref idleBands,null);
            if(lease==null || !lease.TryGetTarget(out var pool)){
                pool=new byte[bands.Length][];
                lease=new WeakReference<byte[][]>(pool);
            }
            int used=0;
            Span<byte> MaskRow(int row){
                int band=row/bandHeight;
                var data=bands[band];
                if(data==null){
                    token.ThrowIfCancellationRequested();
                    data=pool[used];
                    if(data==null)pool[used]=data=new byte[Limit*bandHeight];
                    else Array.Clear(data);
                    used++;
                    bands[band]=data;
                    int y0=band*bandHeight;
                    uint bits=compositeSingle?0xff000000u:uint.MaxValue;
                    for(int tx=0;tx<stride;tx++){
                        if(grid[y0/Tile*stride+tx] is not uint[] tile)continue;
                        int x0=tx*Tile,w=Math.Min(Tile,Limit-x0);
                        for(int j=0;j<bandHeight && y0+j<Height;j++){
                            int offset=(y0+j)%Tile*Tile;
                            for(int i=0;i<w;i++)if((tile[offset+i]&bits)!=0)data[j*Limit+x0+i]=1;
                        }
                    }
                }
                return data.AsSpan(row%bandHeight*Limit,Limit);
            }
            if(walls!=null)foreach(int pos in walls)MaskRow(pos/Limit)[pos%Limit]=1;
            seeds.Push((x,y));
            while(seeds.TryPop(out var point)){
                token.ThrowIfCancellationRequested();
                var (u,v)=point;
                var line=MaskRow(v);
                if(line[u]!=0)continue;
                int start=line[..u].LastIndexOfAnyExcept((byte)0)+1;
                int n=line[u..].IndexOfAnyExcept((byte)0);
                int end=n<0?Width:Math.Min(Width,u+n);
                line[start..end].Fill(2);
                spans.Add((start,end-1,v));
                for(int r=v-1;r<=v+1;r+=2){
                    if((uint)r>=Height)continue;
                    var adjacent=MaskRow(r);
                    int i=start;
                    while(i<end){
                        int offset=adjacent[i..end].IndexOf((byte)0);
                        if(offset<0)break;
                        i+=offset;seeds.Push((i,r));
                        int length=adjacent[i..end].IndexOfAnyExcept((byte)0);
                        if(length<0)break;
                        i+=length;
                    }
                }
            }
            var result=patches.Count==0?new Plan(spans,false):
                RestorePatches(pos=>bands[pos/(Limit*bandHeight)]?[pos%(Limit*bandHeight)]==2);
            System.Threading.Interlocked.Exchange(ref idleBands,lease);
            GC.KeepAlive(pool);
            return result;
        }
        var seen=new System.Collections.BitArray(Limit*Limit);
        if(walls!=null)foreach(int k in walls)seen[k]=true;
        if(seen[y*Limit+x])return new(new(),false);
        if(faces!=null)
        {
            foreach(var (lo,end,row) in faces.Region(new(x+.5f,y+.5f)))
            {
                token.ThrowIfCancellationRequested(); int col=lo;
                while(col<end)
                {
                    while(col<end && !Open(col,row))col++;
                    int start=col;
                    while(col<end && Open(col,row)){seen[row*Limit+col]=true;col++;}
                    if(col>start)spans.Add((start,col-1,row));
                }
            }
        }
        else seeds.Push((x,y));
        bool Open(int u,int v)=>!seen[v*Limit+u] && Read(u,v)==target;
        while(seeds.TryPop(out var seed))
        {
            token.ThrowIfCancellationRequested(); var (u,v)=seed;
            if(!Open(u,v))continue;
            int lo=u,hi=u;
            while(lo>0 && Open(lo-1,v))lo--;
            while(hi<Width-1 && Open(hi+1,v))hi++;

            spans.Add((lo,hi,v));
            bool up=false,down=false;
            for(int i=lo;i<=hi;i++)
            {
                seen[v*Limit+i]=true;
                bool next=v>0 && Open(i,v-1);
                if(next && !up)seeds.Push((i,v-1));
                up=next;
                next=v+1<Height && Open(i,v+1);
                if(next && !down)seeds.Push((i,v+1));
                down=next;
            }
        }
        return RestorePatches(pos=>seen[pos]);
        Plan RestorePatches(Func<int,bool> visited){
        if(walls!=null)
        {
            // Never feed restored pixels back into the flood or paint another region.
            var extra=new HashSet<int>();
            bool Inside(int pos)=>visited(pos)&&!walls.Contains(pos);
            foreach(var (k,p,r) in patches)
            {
                token.ThrowIfCancellationRequested(); int u=k%Limit,v=k/Limit;
                if(u==0||v==0||u==Width-1||v==Height-1||Read(u,v)!=target)continue;
                if(!(Inside(k-1)||Inside(k+1)||Inside(k-Limit)||Inside(k+Limit)
                    ||Inside(k-Limit-1)||Inside(k-Limit+1)||Inside(k+Limit-1)||Inside(k+Limit+1)))continue;
                extra.Add(k);
                for(int row=Math.Max(0,(int)MathF.Ceiling(p.Y-r-.5f));row<=Math.Min(Height-1,p.Y+r-.5f);row++)
                {
                    float dy=row+.5f-p.Y;
                    float w=MathF.Sqrt(Math.Max(0,r*r-dy*dy));
                    for(int col=Math.Max(0,(int)MathF.Ceiling(p.X-w-.5f));col<=Math.Min(Width-1,p.X+w-.5f);col++)
                    {
                        int pos=row*Limit+col;
                        if(!Inside(pos) && Read(col,row)==target)extra.Add(pos);
                    }
                }
            }
            foreach(int pos in extra)spans.Add((pos%Limit,pos%Limit,pos/Limit));
        }
        return new(spans,blank);
        }
    }
    private bool Uniform(uint value)
    {
        for(int y=0;y<Height;y+=Tile)
        for(int x=0;x<Width;x+=Tile)
        {
            if(!Pixels.TryGetValue((x/Tile,y/Tile),out var tile)){if(value!=0)return false;continue;}
            int width=Math.Min(Tile,Width-x),height=Math.Min(Tile,Height-y);
            if(width==Tile){if(tile.AsSpan(0,height*Tile).ContainsAnyExcept(value))return false;}
            else for(int row=0;row<height;row++)
                if(tile.AsSpan(row*Tile,width).ContainsAnyExcept(value))return false;
        }
        return true;
    }
    private static uint[] MakeSolid(uint color){
        var tile=new uint[Tile*Tile];Array.Fill(tile,color);return tile;
    }
    internal int Apply(Plan plan,uint color,int alpha)
    {
        if(IsVector)return NoFill("wrong_layer");
        if(alpha<=0 || plan.Runs.Count==0)return NoFill(alpha<=0?"zero_opacity":"empty_plan");
        var (spans,blank)=plan;
        var weights=TransferWeights;
        if(Region!=null){
            var clipped=new List<(int start,int stop,int row)>();
            foreach(var (lo,hi,y) in spans){
                int x=lo;
                while(x<=hi){
                    while(x<=hi&&!Region[y*Width+x])x++;
                    int left=x;
                    while(x<=hi&&Region[y*Width+x])x++;
                    if(x>left)clipped.Add((left,x-1,y));
                }
            }
            if(clipped.Count==0)return NoFill("outside_selection");
            spans=clipped;
        }
        Begin(color,alpha);
        if(weights==null && !AlphaLock && alpha==255 && spans.Count==Height && spans.TrueForAll(s=>s.start==0 && s.stop==Width-1))
        {
            uint fill=rgb|0xff000000;
            int count=0;
            // Raster edits clone each touched tile before writing. Share immutable
            // fill tiles of equal dimensions, keeping edge padding transparent.
            var solids=new Dictionary<(int,int),uint[]>();
            for(int y=0;y<Height;y+=Tile)
            for(int x=0;x<Width;x+=Tile)
            {
                var key=(x/Tile,y/Tile);
                int width=Math.Min(Tile,Width-x),height=Math.Min(Tile,Height-y);
                var old=Pixels.GetValueOrDefault(key,EmptyTile);
                int delta=width*height;
                if(!ReferenceEquals(old,EmptyTile)){
                    if(width==Tile)delta-=old.AsSpan(0,height*Tile).Count(fill);
                    else for(int i=0;i<height;i++)delta-=old.AsSpan(i*Tile,width).Count(fill);
                }
                if(delta==0)continue;
                if(!solids.TryGetValue((width,height),out var solid)){
                    solids[(width,height)]=solid=new uint[Tile*Tile];
                    for(int i=0;i<height;i++)solid.AsSpan(i*Tile,width).Fill(fill);
                }
                before![key]=old;Pixels[key]=solid;Dirty.Add(key);count+=delta;
            }
            End();FillOutcome=count==0?"same_pixels":"pixel_delta";return count;
        }
        // A complete tile can use one shared solid buffer. Flood runs are disjoint.
        const int columns=(Limit+Tile-1)/Tile;
        int[]? rows=null;
        uint[]? shared=null;
        if(weights==null&&!AlphaLock&&opacity==255 && spans.Count>=Tile){
            rows=new int[columns*columns];
            foreach(var (left,right,y) in spans)
                for(int tx=(left+Tile-1)/Tile;tx<(right+1)/Tile;tx++)rows[y/Tile*columns+tx]++;
        }
        int changed=0;
        foreach(var (lo,hi,row) in spans)
        for(int col=lo;col<=hi;)
        {
            var key=(col/Tile,row/Tile);
            int n=Math.Min(hi-col+1,Tile-col%Tile);
            if(rows!=null && rows[key.Item2*columns+key.Item1]==Tile){
                if(!before!.ContainsKey(key)){
                    shared??=MakeSolid(rgb|0xff000000u);
                    var old=Pixels.GetValueOrDefault(key,EmptyTile);
                    changed+=ReferenceEquals(old,EmptyTile)?Tile*Tile:old.Length-old.AsSpan().Count(shared[0]);
                    before[key]=old;Pixels[key]=shared;Dirty.Add(key);
                }
                col+=n;continue;
            }
            if(!Pixels.TryGetValue(key,out var data)){
                if(AlphaLock){col+=n;continue;}
                before![key]=EmptyTile;
                Pixels[key]=data=new uint[Tile*Tile];
                Dirty.Add(key);
            }
            int start=row%Tile*Tile+col%Tile;
            if(weights==null&&blank&&!AlphaLock)
            {
                if(!before!.ContainsKey(key)){before[key]=EmptyTile;Dirty.Add(key);}
                data.AsSpan(start,n).Fill(rgb|((uint)opacity<<24));
                changed+=n;
                col+=n;
                continue;
            }
            if(weights==null&&!AlphaLock&&opacity==255)
            {
                uint solid=rgb|0xff000000u;
                int delta=n-data.AsSpan(start,n).Count(solid);
                if(delta>0){
                    if(!before!.ContainsKey(key)){before[key]=data;Pixels[key]=data=(uint[])data.Clone();}
                    Dirty.Add(key);
                    data.AsSpan(start,n).Fill(solid);changed+=delta;
                }
                col+=n;continue;
            }
            bool saved=before!.ContainsKey(key);
            for(int i=start;i<start+n;i++)
            {
                if(weights!=null){
                    opacity=weights.TryGetValue(row*Width+col+i-start,out var weight)?(strokeOpacity*weight+8)/16:strokeOpacity;
                    if(opacity==0)continue;
                }
                uint value=!AlphaLock&&opacity==255?rgb|0xff000000u:Blend(data[i],false);
                if(value==data[i])continue;
                if(!saved){saved=true;before[key]=data;Pixels[key]=data=(uint[])data.Clone();}
                Dirty.Add(key);
                data[i]=value;
                changed++;
            }
            col+=n;
        }
        End();
        FillOutcome=changed==0?"same_pixels":"pixel_delta";
        return changed;
    }
}
