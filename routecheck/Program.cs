using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

if(args.Contains("--selection")){
    var list=new BluetoothOutputs.Output[]{new("s","Desk speaker"),new("e","Travel earbuds"),new("h","Hands-Free headset")};
    if(BluetoothOutputs.Choose(list,null,"e").Id!="e"
        || BluetoothOutputs.Choose(list,"s","e").Id!="s"
        || BluetoothOutputs.Choose(list,null,"other").Id!="s"
        || BluetoothOutputs.Choose(list.Skip(1),null,"s").Id!="e")return 3;
    try{BluetoothOutputs.Choose(Array.Empty<BluetoothOutputs.Output>(),null,null);return 4;}
    catch(Exception ex)when(ex.Message.StartsWith("Connect a Bluetooth")){}
    Console.WriteLine("PASS: default, explicit override, stereo preference, replacement, no Bluetooth");
    Console.WriteLine("Detected: "+BluetoothOutputs.Find().Name);
    return 0;
}
// Independent default-output client. No access to the bridge or its selected source.
using var endpoints=new MMDeviceEnumerator();
using var source=endpoints.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
Console.WriteLine($"Windows default: {source.FriendlyName}");
if(!source.FriendlyName.StartsWith("CABLE Input"))return 2;
using var headphones=endpoints.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)
    .First(d=>BluetoothOutputs.IsBluetooth(d));
using var cable=new WasapiLoopbackCapture(source);
using var local=new WasapiLoopbackCapture(headphones);
const int frequency=730;
int[] hits=new int[2];
void MonitorTone(WasapiLoopbackCapture capture,int output){
    var fmt=capture.WaveFormat;
    Console.WriteLine(fmt);
    if(fmt.BitsPerSample!=32)throw new NotSupportedException();
    double step=2*Math.PI*frequency/fmt.SampleRate;
    capture.DataAvailable+=(_,e)=>{
        int frames=e.BytesRecorded/fmt.BlockAlign;
        if(frames<fmt.SampleRate/125)return;
        double re=0,im=0,sum=0;
        for(int i=0;i<frames;i++){
            double s=BitConverter.ToSingle(e.Buffer,i*fmt.BlockAlign);
            sum+=s*s;
            re+=Math.Cos(step*i)*s;
            im+=Math.Sin(step*i)*s;
        }
        if(sum>1e-10 && 2*(re*re+im*im)>.6*sum*frames)Interlocked.Increment(ref hits[output]);
    };
    capture.StartRecording();
}
MonitorTone(cable,0);
MonitorTone(local,1);
using var player=new WasapiOut();
var tone=new SignalGenerator(48000,2){Frequency=frequency,Gain=.022};
var envelope=new FadeInOutSampleProvider(tone,true);
player.Init(new SampleToWaveProvider16(envelope));
player.Play();
envelope.BeginFadeIn(35);
Thread.Sleep(470);
envelope.BeginFadeOut(35);
Thread.Sleep(160);
player.Stop();
Thread.Sleep(650);
cable.StopRecording(); local.StopRecording();
Console.WriteLine($"730 Hz blocks: default={hits[0]}, laptop={hits[1]}");
return hits.All(n=>n>2)?0:1;


