using NAudio.CoreAudioApi;
using System.Net.Sockets;
using System.Text;

partial class MainWindow:Form
{
    [STAThread]
    static void Main(string[] args){
        if(args.Contains("--test")){SelfTest(args.Contains("--virtual")).GetAwaiter().GetResult();return;}
        using var instance=new Mutex(true,@"Local\TwinWire.Audio",out bool first);
        if(!first)return;
        ApplicationConfiguration.Initialize();
        Application.Run(new MainWindow());
    }
    static async Task SelfTest(bool virtualTest){
        try{
            if(Bridge.TargetDelay(false,-12,300,-50)!=-120 ||
               Bridge.TargetDelay(false,9,-400,100)!=90 ||
               Bridge.TargetDelay(false,0,150,0)!=0 ||
               Bridge.TargetDelay(true,3,120,50)!=100)
                throw new Exception("Mode selection failed");
            var estimate=new SyncEstimator();
            for(int n=0;n<25;n++)estimate.Observe(60,n%8==0?480:140);
            if(estimate.Correction!=-80)throw new Exception("Phone delay estimation failed");
            for(int n=0;n<60;n++)estimate.Observe(110,50);
            if(Math.Abs(estimate.Correction.GetValueOrDefault()-60)>5)throw new Exception("Drift correction failed");
            var smooth=new SmoothDelay();
            var impulse=new byte[1920];
            for(int n=0;n<16;n++)smooth.Push(impulse,100);
            impulse[0]=90;
            for(int n=0;n<12;n++){
                if(smooth.Push(impulse,100)[0]!=(n==10?90:0))throw new Exception("Delay alignment failed");
                impulse[0]=0;
            }
            var delay=new DelayLine();
            for(int i=1;i<105;i++){
                var data=new byte[1920]; data[0]=(byte)i;
                if(delay.Push(data,10)[0]!=Math.Max(0,i-10))throw new Exception("Delay test failed");
            }
            using var enumerator=new MMDeviceEnumerator();
            using var endpoint=virtualTest?enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)
                .First(d=>d.FriendlyName=="CABLE Input (VB-Audio Virtual Cable)"):
                enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            using var stop=new CancellationTokenSource(9000);
            var bridge=new Bridge();
            var task=bridge.Run(endpoint.ID,null,stop.Token,true,virtualTest);
            if(task.IsCompleted)await task;
            for(int attempt=0;attempt<3;attempt++){
                using var client=new TcpClient();
                await client.ConnectAsync("127.0.0.1",Bridge.Port,stop.Token);
                using var stream=client.GetStream();
                await stream.WriteAsync(Encoding.ASCII.GetBytes(attempt==0?"000000":bridge.Code));
                if(stream.ReadByte()!=(attempt==0?0:1))throw new Exception("Session check failed");
                if(attempt>0){
                    bridge.Test=virtualTest;
                    byte[] pcm=new byte[virtualTest?192000:96000];
                    await stream.ReadExactlyAsync(pcm,stop.Token);
                    int crossings=0;
                    for(int i=4;i<pcm.Length;i+=4){
                        var left=BitConverter.ToInt16(pcm,i);
                        if(left!=BitConverter.ToInt16(pcm,i+2))throw new Exception("Stereo mismatch");
                        if(left>0 && BitConverter.ToInt16(pcm,i-4)<=0)crossings++;
                    }
                    if(virtualTest?crossings<80:Math.Abs(crossings-250)>1)throw new Exception("Unexpected PCM crossings: "+crossings);
                }
            }
            stop.Cancel();
            try{await task;}catch(OperationCanceledException){}
            File.WriteAllText("test.txt","PASS: sync, drift, delay, WASAPI startup, code rejection, "+(virtualTest?"virtual cable clicks":"500 Hz stereo PCM")+" and reconnect.\n"+
                string.Join("\n",enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).Select(d=>d.FriendlyName)));
        }catch(Exception e){File.WriteAllText("test.txt",e.ToString());Environment.ExitCode=1;}
    }
    record Choice(string Title,string? Id){public override string ToString()=>Title;}
    readonly ComboBox source=new(),local=new();
    readonly Button start=new(),test=new();
    readonly Label status=new(),code=new(),delayText=new();
    readonly DelaySlider delay=new();
    readonly System.Windows.Forms.Timer timer=new(){Interval=200};
    CancellationTokenSource? session;
    Bridge? bridge;
    AutoSetup? automatic;
    string? trimFile;
    static readonly string SettingsFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TwinWire");
    static readonly string ModeFile=Path.Combine(SettingsFolder,"sync-mode.txt");
    void ChangeMode(){
        if(automatic==null)return;
        automatic.AutoSync=autoMode.Checked;
        ShowSync();
        try{
            Directory.CreateDirectory(SettingsFolder);
            File.WriteAllText(ModeFile,autoMode.Checked?"auto":"manual");
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    bool loadingTrim,hasReference;
    void SaveReference(){
        if(trimFile==null || bridge==null)return;
        hasReference=bridge.UseReference=autoMode.Checked;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(trimFile)!);
            File.WriteAllText(trimFile,delay.Value.ToString());
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void ShowSync(){
        string? path=null;
        if(bridge?.LaptopId is string laptop && bridge.PhoneOutput is {Length:>0} phone){
            var key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(laptop+"\n"+phone)));
            path=Path.Combine(SettingsFolder,key+(autoMode.Checked?".trim":".manual"));
        }
        if(path!=trimFile){
            trimFile=path;
            hasReference=autoMode.Checked && path!=null && File.Exists(path);
            int value=0;
            try{if(path!=null && File.Exists(path))int.TryParse(File.ReadAllText(path),out value);}
            catch(IOException){}catch(UnauthorizedAccessException){}
            loadingTrim=true;delay.Value=value;UpdateDelay();loadingTrim=false;
        }
        if(bridge!=null){
            bridge.UseReference=hasReference;
            bridge.AutoSync=autoMode.Checked;
        }
        reset.Enabled=path!=null && (autoMode.Checked || delay.Value!=0);
        heading.Text=!autoMode.Checked?"Fixed delay":bridge?.Tracking==true?"Applied delay":"Measuring…";
        int ms=autoMode.Checked?(bridge?.AppliedMs??0):delay.Value*10;
        delayText.Text=(ms==0?"":ms<0?"Laptop +":"Phone +")+Math.Abs(ms)+" ms";
    }
    bool closing;
    const string AutoId="automatic-bluetooth";
    void ReloadOutputs(){
        var selected=(local.SelectedItem as Choice)?.Id;
        var oldSource=(source.SelectedItem as Choice)?.Id;
        local.Items.Clear();source.Items.Clear();
        using var devices=new MMDeviceEnumerator();
        local.Items.Add(new Choice("Automatic Bluetooth output",AutoId));
        local.Items.Add(new Choice("Already playing on capture device",null));
        local.SelectedIndex=0;
        try{
            using var def=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            foreach(var item in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){
                using(item){
                    var c=new Choice(item.FriendlyName,item.ID);
                    source.Items.Add(c);local.Items.Add(c);
                    if(item.ID==(oldSource??def.ID))source.SelectedItem=c;
                    if(item.ID==selected)local.SelectedItem=c;
                }
            }
        }catch(Exception e){status.Text=e.Message;}
        if(source.SelectedIndex<0)source.SelectedItem=source.Items.Cast<Choice>().FirstOrDefault(x=>x.Title==AutoSetup.Cable);
    }
    public MainWindow(){
        BuildInterface();
        bool manual=false;
        try{manual=File.Exists(ModeFile) && File.ReadAllText(ModeFile)=="manual";}
        catch(IOException){}catch(UnauthorizedAccessException){}
        (manual?manualMode:autoMode).Checked=true;
        autoMode.CheckedChanged+=(_,_)=>{if(autoMode.Checked)ChangeMode();};
        manualMode.CheckedChanged+=(_,_)=>{if(manualMode.Checked)ChangeMode();};
        test.Enabled=false;
        ReloadOutputs();
        local.DropDown+=(_,_)=>{
            using var devices=new MMDeviceEnumerator();
            foreach(var d in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
                using(d)if(!local.Items.Cast<Choice>().Any(x=>x.Id==d.ID))local.Items.Add(new Choice(d.FriendlyName,d.ID));
        };
        delay.Minimum=-50;
        local.SelectedIndexChanged+=(_,_)=>{delay.Minimum=local.SelectedIndex==1?0:-50;UpdateDelay();};
        reset.Click+=(_,_)=>SaveReference();
        delay.ValueChanged+=(_,_)=>UpdateDelay();
        start.Click+=async (_,_)=>await Toggle();
        test.Click+=(_,_)=>{if(bridge!=null)bridge.Test=true;};
        timer.Tick+=(_,_)=>{
            if(automatic!=null){
                bridge=automatic.Active;
                ShowSync();
                status.Text=automatic.Status;
                if(localName.Text!=automatic.Laptop || phoneName.Text!=automatic.Phone)RefreshView();
                test.Enabled=bridge?.Connected==true && !string.IsNullOrEmpty(bridge.PhoneOutput);
                return;
            }
            if(bridge==null)return;
            status.Text=bridge.Failure?.Message??bridge.Status;
            test.Enabled=bridge.Status.StartsWith("Streaming");
            if(bridge.Failure!=null)session?.Cancel();
        };
        UpdateDelay();
        Shown+=async (_,_)=>await LaunchProfile();
        FormClosing+=(_,e)=>{if(session!=null){e.Cancel=true;closing=true;session.Cancel();}};
    }
    void UpdateDelay(){
        if(automatic==null)heading.Text="Playback delay";
        delayText.Text=(delay.Value==0?"":delay.Value<0?"Laptop +":"Phone +")+Math.Abs(delay.Value*10)+" ms";
        delay.AccessibleDescription=delayText.Text;
        reset.Enabled=delay.Value!=0;
        leftCaption.Text=delay.Minimum<0?"Delay laptop":"No delay";
        rightCaption.Text="Delay phone";
        if(automatic!=null){
            if(autoMode.Checked && delay.Value<0)leftCaption.Text="Delay +"+(-delay.Value*10)+" ms";
            if(autoMode.Checked && delay.Value>0)rightCaption.Text="Delay +"+(delay.Value*10)+" ms";
            if(!loadingTrim)SaveReference();
        }
        if(bridge!=null)bridge.Offset=delay.Value;
        if(automatic!=null)automatic.Offset=delay.Value;
    }
    async Task LaunchProfile(){
        source.SelectedItem=source.Items.Cast<Choice>().FirstOrDefault(x=>x.Title==AutoSetup.Cable);
        var preferred=(local.SelectedItem as Choice)?.Id;
        session=new CancellationTokenSource();
        automatic=new AutoSetup{AutoSync=autoMode.Checked,Offset=delay.Value,PreferredId=preferred==AutoId?null:preferred};
        source.Enabled=local.Enabled=false;
        start.Enabled=true;start.Text="Stop sharing";
        code.Text="Windows audio  ·  USB";
        status.Text=automatic.Status;
        RefreshView();
        timer.Start();
        try{await Task.Run(()=>automatic.Run(session.Token));}
        catch(OperationCanceledException){}
        finally{
            var warning=automatic.RestoreWarning;
            timer.Stop();session.Dispose();session=null;automatic=null;bridge=null;
            trimFile=null;delay.Value=0;UpdateDelay();
            if(!closing)ReloadOutputs();
            source.Enabled=local.Enabled=true;test.Enabled=false;start.Text="Start sharing";
            status.Text=warning??"Choose a laptop output or leave it on automatic. Select the phone output on Android.";
            code.Text="USB audio";RefreshView();
            if(closing)Close();
        }
    }
    async Task Toggle(){
        if(session!=null){session.Cancel();return;}
        if((source.SelectedIndex<0 || source.Text==AutoSetup.Cable) && local.SelectedIndex!=1){
            if(source.Text==local.Text){status.Text="Choose separate devices to prevent feedback.";return;}
            await LaunchProfile();return;
        }
        if(source.SelectedIndex<0 || local.SelectedIndex<0){status.Text="Choose both outputs.";return;}
        var src=(Choice)source.SelectedItem!;
        var dst=(Choice)local.SelectedItem!;
        if(dst.Id==AutoId){status.Text="Use CABLE Input for automatic Bluetooth or choose a manual output.";return;}
        if(src.Id==dst.Id){status.Text="Choose separate devices to prevent feedback.";return;}
        if(dst.Id!=null && MessageBox.Show("Use a silent virtual capture output to avoid hearing two copies. Continue?","Separate playback",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
        session=new CancellationTokenSource();
        bridge=new Bridge{Offset=delay.Value};
        source.Enabled=local.Enabled=false;start.Text="Stop sharing";
        code.Text="Session code   "+bridge.Code;status.Text=bridge.Status;RefreshView();timer.Start();
        try{await Task.Run(()=>bridge.Run(src.Id!,dst.Id,session.Token));status.Text="Stopped";}
        catch(OperationCanceledException){status.Text=bridge.Failure?.Message??"Stopped";}
        catch(Exception e){status.Text=e.Message;}
        finally{
            timer.Stop();session.Dispose();session=null;bridge=null;
            source.Enabled=local.Enabled=true;test.Enabled=false;start.Text="Start sharing";code.Text="USB audio";RefreshView();
            if(closing)Close();
        }
    }
}



