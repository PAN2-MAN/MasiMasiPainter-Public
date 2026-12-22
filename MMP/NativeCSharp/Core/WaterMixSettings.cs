namespace MasiMasiPainter.Core;
public readonly record struct WaterMixSettings(int Mode=0,float Amount=35,float Density=70,float Stretch=50,float Bleed=35,bool High=false,bool SampleV2=true)
{
    public int SampleSteps=>Mode==3&&Bleed>0&&High?3:2;
    public static bool InSampleDisk(int x,int y,int steps)=>x*x+y*y<=steps*steps;
    public float SampleRadius(float radius)=>radius*.84f*(1+(Mode==3?Bleed/100:0)*.75f);
    public bool ReuseSample(float dx,float dy,float radius)=>
        System.MathF.Sqrt(dx*dx+dy*dy)<System.Math.Max(1,radius*2*.1f);
    public (System.Numerics.Vector3 Color,float Alpha) Carry(System.Numerics.Vector3 fresh,
        System.Numerics.Vector3 source,float sourceAlpha,System.Numerics.Vector3 carrier,
        float alpha,float distance,float size){
        float amount=Amount/100,picked=1-amount,weight=amount+sourceAlpha*picked;
        var target=weight>0?(fresh*amount+source*picked)/weight:alpha>0?carrier:fresh;
        float refresh=alpha>0?1-System.MathF.Exp(-distance/System.Math.Max(1,size)*(.3f+8*(1-Stretch/100)*(1-Stretch/100))):1;
        var color=System.Numerics.Vector3.Lerp(carrier,target,refresh);
        float opacity=Mode==1?(weight>0?Density/100:0):amount*Density/100+picked*sourceAlpha;
        return (color,alpha+(opacity-alpha)*refresh);
    }
    public bool Active=>Mode>0;
    public bool Valid=>Mode>=0&&Mode<=3&&Amount>=0&&Amount<=100&&Density>=0&&Density<=100&&Stretch>=0&&Stretch<=100&&Bleed>=0&&Bleed<=100;
}
