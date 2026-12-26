using NAudio.CoreAudioApi;

sealed class AutoSetup
{
    public const string Cable="CABLE Input (VB-Audio Virtual Cable)";
    public string? PreferredId;
    public volatile string Laptop="Bluetooth audio";
    public volatile string Phone="Android Bluetooth audio";
    public volatile string Status="Looking for your devices…";
    public volatile string? RestoreWarning;
    public volatile Bridge? Active;
    public volatile int Offset;
    public volatile bool AutoSync=true;
    static string Device(string name){
        using var devices=new MMDeviceEnumerator();
        foreach(var d in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){
            using(d)if(d.FriendlyName==name)return d.ID;
        }
        throw new Exception("Waiting for "+name);
    }
    public async Task Run(CancellationToken token){
        while(!token.IsCancellationRequested){
            try{
                SystemAudioRoute.Recover();
                RestoreWarning=null;
                string source=Device(Cable);
                var selected=BluetoothOutputs.Find(PreferredId);
                Laptop=selected.Name;
                if(Bridge.Adb("get-state")!="device")throw new Exception("Connect and authorize one USB phone.");
                token.ThrowIfCancellationRequested();
                await Connect(source,selected.Id,token);
            }catch(OperationCanceledException)when(token.IsCancellationRequested){break;}
            catch(Exception ex)when(token.IsCancellationRequested){RestoreWarning=ex.Message;break;}
            catch(Exception ex){Status=ex.Message+"  ·  Retrying…";}
            finally{Active=null;Phone="Android Bluetooth audio";Laptop="Bluetooth audio";}
            await Task.Delay(2500,token);
        }
    }
    async Task Connect(string source,string output,CancellationToken token){
        var bridge=new Bridge{Automatic=true,Offset=Offset,AutoSync=AutoSync};
        Active=bridge;
        Status="Connecting over USB…";
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(token);
        Task audio=bridge.Run(source,output,lifetime.Token);
        try{
            using var route=new SystemAudioRoute();
            using var devices=new MMDeviceEnumerator();
            using var endpoint=devices.GetDevice(output);
            bool sharing=false;
            int waiting=0;
            while(!audio.IsCompleted){
                token.ThrowIfCancellationRequested();
                if(bridge.Failure!=null)throw bridge.Failure;
                if(endpoint.State!=DeviceState.Active)throw new Exception("Laptop output disconnected.");
                if(!bridge.Connected){
                    if(sharing || ++waiting>20)throw new Exception("Reconnecting the USB receiver.");
                    Status=bridge.Status;
                }else if(string.IsNullOrEmpty(bridge.PhoneOutput)){
                    if(sharing){route.Dispose();sharing=false;}
                    Phone="Android Bluetooth audio";
                    Status=bridge.PhoneOutput==null?"Checking Android output…":"Select Bluetooth for media playback on your phone.";
                    if(bridge.PhoneOutput==null && ++waiting>20)throw new Exception("Update the TwinWire Android receiver.");
                }else{
                    Phone=bridge.PhoneOutput;
                    waiting=0;
                    if(!sharing){
                        route.Apply(source);
                        sharing=true;
                    }
                    Status=SystemAudioRoute.IsSelected(source)
                        ?"Streaming Windows audio  ·  48 kHz stereo"
                        :"Windows playback changed. Select CABLE Input again or stop and restart sharing.";
                }
                await Task.Delay(500,token);
            }
            await audio;
        }finally{
            lifetime.Cancel();
            try{await audio;}catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        }
    }
}
