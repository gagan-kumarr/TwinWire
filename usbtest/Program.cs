using NAudio.CoreAudioApi;
using System.Diagnostics;
using var devices=new MMDeviceEnumerator();
using var source=devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).First(d=>d.FriendlyName=="CABLE Input (VB-Audio Virtual Cable)");
using var output=devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).First(d=>BluetoothOutputs.IsBluetooth(d));
var b=new Bridge{Offset=0,Automatic=true,UseReference=false};
using var stop=new CancellationTokenSource(65000);
var task=b.Run(source.ID,output.ID,stop.Token);
try{
    if(task.IsCompleted)await task;
    Console.WriteLine(b.Status);


    for(int i=0;i<60 && (!b.Connected || string.IsNullOrEmpty(b.PhoneOutput));i++)await Task.Delay(200);
    if((!b.Connected || string.IsNullOrEmpty(b.PhoneOutput)))throw new Exception("Phone has not joined");
    Console.WriteLine(b.Status);
    await Task.Delay(1200);

    var clock=Stopwatch.StartNew();
    Console.WriteLine("Starting 30 seconds");
    for(int j=0;j<30;j++){
        if((!b.Connected || string.IsNullOrEmpty(b.PhoneOutput)) || task.IsCompleted)throw new Exception("Stream interrupted");
        b.Test=true;
        await Task.Delay(Math.Max(1,(j+1)*1000-(int)clock.ElapsedMilliseconds));
    }
    Console.WriteLine($"{clock.Elapsed.TotalSeconds:F2} seconds: {b.Status}");
    if(task.IsCompleted)await task;
}finally{
    stop.Cancel();
    try{await task;}catch(OperationCanceledException){}


}
