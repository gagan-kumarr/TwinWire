using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

sealed class DelayLine
{
    readonly byte[][] blocks = Enumerable.Range(0,51).Select(_=>new byte[1920]).ToArray();
    int position;
    public byte[] Push(byte[] pcm,int delay)
    {
        pcm.CopyTo(blocks[position],0);
        var result=blocks[(position+51-delay)%51];
        position=(position+1)%51;
        return result;
    }
}

sealed class Bridge
{
    public const int Port=38761;
    public static readonly WaveFormat Format=new(48000,16,2);
    public volatile int Offset;
    public volatile string Status="Starting…";
    public volatile Exception? Failure;
    public readonly string Code=System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000,1000000).ToString();
    public volatile bool Test;
    public bool Automatic;
    public volatile bool Connected;
    public volatile string? PhoneOutput;
    public volatile int AppliedMs;
    public volatile bool Tracking;
    public volatile bool UseReference;
    public volatile bool AutoSync=true;
    public static int TargetDelay(bool autoSync,int steps,int estimated,int reference)
        =>Math.Clamp(steps*10+(autoSync?estimated-reference:0),-750,750);
    public volatile int InitialMs;
    public string? LaptopId;
    static async Task<string> ReadRoute(NetworkStream stream,CancellationToken token){
        var line=new byte[2048];
        for(int i=0;i<line.Length;i++){
            await stream.ReadExactlyAsync(line.AsMemory(i,1),token);
            if(line[i]==10){
                if(i>0 && line[0]=='@')return Encoding.ASCII.GetString(line,0,i);
                var name=Encoding.UTF8.GetString(Convert.FromBase64String(Encoding.ASCII.GetString(line,0,i)));
                return new string(name.Where(c=>!char.IsControl(c)).Take(128).ToArray()).Trim();
            }
        }
        throw new IOException("Invalid receiver response.");
    }
    public static string Adb(params string[] args)
    {
        string path=new[]{Path.Combine(AppContext.BaseDirectory,"adb.exe"),
            @"C:\platform-tools\adb.exe",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Android","Sdk","platform-tools","adb.exe")}
            .FirstOrDefault(File.Exists)??"adb.exe";
        var info=new ProcessStartInfo(path){CreateNoWindow=true,UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true};
        info.ArgumentList.Add("-d");
        foreach(string arg in args)info.ArgumentList.Add(arg);
        using var p=Process.Start(info)!;
        var output=p.StandardOutput.ReadToEndAsync();
        var error=p.StandardError.ReadToEndAsync();
        if(!p.WaitForExit(9000)){p.Kill();throw new Exception("ADB timed out. Reconnect the USB cable.");}
        if(p.ExitCode!=0)throw new Exception(error.Result.Trim()+"  Connect one USB phone and authorize debugging.");
        return output.Result.Trim();
    }
    public async Task Run(string sourceId,string? localId,CancellationToken token,bool simulation=false,bool virtualTest=false)
    {
        using var devices=new MMDeviceEnumerator();
        using var source=devices.GetDevice(sourceId);
        using var capture=new WasapiLoopbackCapture(source);
        var input=new BufferedWaveProvider(capture.WaveFormat){BufferDuration=TimeSpan.FromMilliseconds(300),DiscardOnBufferOverflow=true};
        capture.DataAvailable+=(_,e)=>input.AddSamples(e.Buffer,0,e.BytesRecorded);
        capture.RecordingStopped+=(_,e)=>Failure=e.Exception??new Exception("Capture stopped. Check the Windows output.");
        ISampleProvider samples=input.ToSampleProvider();
        if(samples.WaveFormat.Channels==1)samples=new MonoToStereoSampleProvider(samples);
        if(samples.WaveFormat.Channels!=2)throw new Exception("Choose a stereo Windows output.");
        if(samples.WaveFormat.SampleRate!=48000)samples=new WdlResamplingSampleProvider(samples,48000);
        // Exercise conversion and transport with a known signal without playing it aloud.
        if(simulation && !virtualTest)samples=new SignalGenerator(48000,2){Frequency=500,Gain=0.25};
        var feed=new SampleToWaveProvider16(samples);
        using var local=localId==null?null:devices.GetDevice(localId);
        using var output=local==null?null:new WasapiOut(local,AudioClientShareMode.Shared,false,40);
        if(output!=null)output.PlaybackStopped+=(_,e)=>{if(e.Exception!=null)Failure=e.Exception;};
        var playback=new BufferedWaveProvider(Format){DiscardOnBufferOverflow=true,BufferDuration=TimeSpan.FromMilliseconds(160)};
        var meter=new PlaybackMeter(playback);
        output?.Init(meter);
        LaptopId=localId;
        using var tone=new WasapiOut(source,AudioClientShareMode.Shared,false,50);
        var clicks=new BufferedWaveProvider(Format);
        tone.Init(clicks);
        using var server=new TcpListener(IPAddress.Loopback,Port);
        server.Start();
        bool mapped=false;
        try{
            if(!simulation){
                var routes=Adb("reverse","--list");
                if(!routes.Split('\n').Any(line=>line.Trim().EndsWith(" tcp:38761 tcp:38761")))
                    Adb("reverse","--no-rebind","tcp:38761","tcp:38761");
                mapped=true;
                if(Automatic){
                    token.ThrowIfCancellationRequested();
                    var result=Adb("shell","am","start-foreground-service","-n","io.twinwire/.Receiver","--es","code",Code,"--ez","bluetooth","true","--ez","sync","true");
                    if(result.Contains("Error"))throw new Exception("Update the Android app and unlock the phone.");
                }
            }
            capture.StartRecording();
            while(!token.IsCancellationRequested){
                Status=Automatic?"Connecting to the Android receiver…":"Ready  ·  Enter the code on Android";
                using var client=await server.AcceptTcpClientAsync(token);
                client.NoDelay=true;
                client.SendBufferSize=7680;
                using var stream=client.GetStream();
                try{
                    var key=new byte[6];
                    using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
                        timeout.CancelAfter(3000);
                        await stream.ReadExactlyAsync(key,timeout.Token);
                    }
                    if(Encoding.ASCII.GetString(key)!=Code){
                        stream.WriteByte(0);await Task.Delay(500,token);continue;
                    }
                    stream.WriteByte(1);
                    Status="Streaming  ·  48 kHz stereo";
                    var phone=new SmoothDelay();
                    var pc=new SmoothDelay();
                    var sync=new SyncEstimator();
                    long sent=0,lastReport=-1;
                    InitialMs=0;
                    meter.Reset();
                    Tracking=false;
                    var block=new byte[1920];
                    input.ClearBuffer();
                    output?.Play();
                    Connected=true;
                    PhoneOutput=null;
                    var feedback=Automatic?ReadRoute(stream,token):null;
                    bool primed=simulation;
                    var clock=Stopwatch.StartNew();
                    long next=0;
                    while(!token.IsCancellationRequested){
                        if(feedback?.IsCompleted==true){
                            var message=await feedback;
                            if(message.StartsWith('@')){
                                var fields=message[1..].Split(',');
                                if(output!=null && fields.Length==2 && long.TryParse(fields[0],out long received)
                                    && int.TryParse(fields[1],out int queued) && queued is >=0 and <=48000
                                    && received>0 && received<=sent && sent-received<60){
                                    sync.Observe(meter.QueueMs(output),queued/48.0+(sent-received)*10);
                                    if(!sync.Correction.HasValue)InitialMs=0;
                                    else if(!Tracking)InitialMs=sync.Correction.Value;
                                    lastReport=sent;
                                    Tracking=sync.Correction.HasValue;
                                }
                            }else{
                                PhoneOutput=message;
                                sync=new SyncEstimator();
                                InitialMs=0;
                                Tracking=false;
                                lastReport=-1;
                            }
                            feedback=ReadRoute(stream,token);
                        }
                        if(Failure!=null)throw Failure;
                        if(Test){
                            Test=false;
                            clicks.ClearBuffer();
                            var sound=new byte[192000];
                            for(int frame=0;frame<48000;frame++){
                                int t=frame%24000;
                                if(t>=2400)continue;
                                short v=(short)(3200*Math.Sin(t*Math.PI/24)*Math.Sin(t*Math.PI/2400));
                                BitConverter.TryWriteBytes(sound.AsSpan(frame*4),v);
                                BitConverter.TryWriteBytes(sound.AsSpan(frame*4+2),v);
                            }
                            clicks.AddSamples(sound,0,sound.Length);
                            tone.Play();
                        }
                        if(!primed && input.BufferedDuration.TotalMilliseconds>=40)primed=true;
                        if(primed){
                            feed.Read(block,0,block.Length);
                            if(!simulation && input.BufferedBytes==0)primed=false;
                        }else Array.Clear(block);
                        if(sent-lastReport>250)Tracking=false;
                        int offset=TargetDelay(AutoSync,Offset,sync.Correction??0,UseReference?InitialMs:0);
                        if(Automatic && string.IsNullOrEmpty(PhoneOutput))Array.Clear(block);
                        if(output!=null)playback.AddSamples(pc.Push(block,Math.Max(0,-offset)),0,block.Length);
                        await stream.WriteAsync(phone.Push(block,Math.Max(0,offset)),token);
                        AppliedMs=phone.Milliseconds-pc.Milliseconds;
                        sent++;
                        next+=10;
                        long wait=next-clock.ElapsedMilliseconds;
                        if(wait>0)await Task.Delay((int)wait,token);
                        else if(wait < -80){next=clock.ElapsedMilliseconds;input.ClearBuffer();}
                    }
                }catch(IOException){}catch(OperationCanceledException)when(!token.IsCancellationRequested){}
                finally{Connected=false;tone.Stop();output?.Stop();playback.ClearBuffer();}
            }
        }finally{
            capture.StopRecording();
            if(mapped && Automatic)try{Adb("shell","am","stopservice","-n","io.twinwire/.Receiver");}catch(Exception){}
            if(mapped)try{Adb("reverse","--remove","tcp:38761");}catch(Exception){}
        }
    }
}


