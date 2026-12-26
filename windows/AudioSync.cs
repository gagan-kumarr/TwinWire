using NAudio.Wave;
using System.Runtime.InteropServices;

// Count frames requested by WASAPI, including any silence during underruns.
sealed class PlaybackMeter(BufferedWaveProvider buffer):IWaveProvider
{
    long pulled;
    public WaveFormat WaveFormat=>buffer.WaveFormat;
    public int Read(byte[] data,int offset,int count){
        int n=buffer.Read(data,offset,count);
        Interlocked.Add(ref pulled,n);
        return n;
    }
    public void Reset()=>Interlocked.Exchange(ref pulled,0);
    public double QueueMs(WasapiOut output){
        double software=buffer.BufferedDuration.TotalMilliseconds;
        try{
            double submitted=Interlocked.Read(ref pulled)*1000.0/WaveFormat.AverageBytesPerSecond;
            double presented=output.GetPosition()*1000.0/output.OutputWaveFormat.AverageBytesPerSecond;
            double pending=submitted-presented;
            if(pending>=0 && pending<500)return software+pending;
        }catch(COMException){}
        return software+40;
    }
}

sealed class SyncEstimator
{
    readonly Queue<double> history=new();
    public int? Correction{get;private set;}
    public void Observe(double laptop,double phone){
        if(!double.IsFinite(laptop+phone)||laptop<0||phone<0||laptop>1000||phone>1000)return;
        history.Enqueue(laptop-phone);
        if(history.Count>11)history.Dequeue();
        if(history.Count<7)return;
        var values=history.Order().ToArray();
        double median=values[values.Length/2];
        if(values[^3]-values[2]>45)return;
        int goal=Math.Clamp((int)Math.Round(median),-500,500);
        if(Correction==null)Correction=goal;
        else if(Math.Abs(goal-Correction.Value)>=6)
            Correction+=Math.Clamp(goal-Correction.Value,-8,8);
    }
}

// Stereo delay in frames. Slew the read head instead of dropping whole blocks.
sealed class SmoothDelay
{
    const int Capacity=48000;
    readonly short[] ring=new short[Capacity*2];
    readonly byte[] result=new byte[1920];
    int write,quiet;
    double lag;
    public int Milliseconds=>(int)Math.Round(lag/48);
    public byte[] Push(byte[] block,int ms){
        var src=MemoryMarshal.Cast<byte,short>(block);
        var dst=MemoryMarshal.Cast<byte,short>(result);
        double target=Math.Clamp(ms,0,750)*48;
        double speed=Math.Abs(target-lag)>2400?0.03:0.008;
        double step=Math.Clamp((target-lag)/480,-speed,speed);
        for(int i=0;i<480;i++){
            short l=src[i*2],r=src[i*2+1];
            ring[write*2]=l;ring[write*2+1]=r;
            quiet=l==0&&r==0?Math.Min(quiet+1,Capacity):0;
            lag=quiet>Math.Max(target,lag)+48?target:
                step>0?Math.Min(target,lag+step):Math.Max(target,lag+step);
            int whole=(int)lag;
            double frac=lag-whole;
            int a=(write+Capacity-whole)%Capacity,b=(a+Capacity-1)%Capacity;
            for(int c=0;c<2;c++){
                int sample=ring[a*2+c];
                dst[i*2+c]=(short)(sample+(ring[b*2+c]-sample)*frac);
            }
            write=(write+1)%Capacity;
        }
        return result;
    }
}

