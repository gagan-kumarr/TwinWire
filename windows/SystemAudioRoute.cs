using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.CoreAudioApi;

// Windows 11 PolicyConfig COM ABI. Only render endpoints are passed to this
// interface. Microphone selection, device volumes and per-app overrides stay intact.
sealed class SystemAudioRoute : IDisposable
{
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    class PolicyClient {}

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig {
        void _VtblGap1_10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id,Role role);
    }

    static readonly Role[] Roles={Role.Console, Role.Multimedia, Role.Communications};
    static readonly string FileName=Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TwinWire","playback.json");
    sealed record Snapshot(string Cable, Dictionary<Role,string> Original);
    Snapshot? saved;

    static string Current(MMDeviceEnumerator devices,Role role){
        using var device=devices.GetDefaultAudioEndpoint(DataFlow.Render,role);
        return device.ID;
    }
    static void Change(IEnumerable<KeyValuePair<Role,string>> targets){
        var policy=(IPolicyConfig)new PolicyClient();
        try{
            foreach(var (role,id) in targets)
                Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id,role));
        }finally{Marshal.ReleaseComObject(policy);}
    }

    public void Apply(string cable){
        using var devices=new MMDeviceEnumerator();
        var original=Roles.ToDictionary(r=>r,r=>Current(devices,r));
        var changes=Roles.Where(r=>original[r]!=cable).ToDictionary(r=>r,_=>cable);
        if(changes.Count==0)return;
        // Save all roles before the first change: Windows can link the roles.
        var snapshot=new Snapshot(cable,original);
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        File.WriteAllText(FileName+".tmp",JsonSerializer.Serialize(snapshot));
        File.Move(FileName+".tmp",FileName,true);
        saved=snapshot;
        Change(changes);
        if(!IsSelected(cable))throw new InvalidOperationException("Windows could not switch playback to the virtual cable.");
    }

    public static bool IsSelected(string cable){
        using var devices=new MMDeviceEnumerator();
        return Roles.All(r=>Current(devices,r)==cable);
    }

    static void Restore(Snapshot snapshot){
        using var devices=new MMDeviceEnumerator();
        var active=new HashSet<string>();
        foreach(var device in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
            using(device)active.Add(device.ID);
        var restore=new Dictionary<Role,string>();
        bool missing=false;
        foreach(var role in Roles){
            string original=snapshot.Original[role];
            // Respect any device the user picked after TwinWire started.
            if(original==snapshot.Cable || Current(devices,role)!=snapshot.Cable)continue;
            if(active.Contains(original))restore[role]=original;
            else{
                // A different Bluetooth output may have replaced the previous one.
                try{restore[role]=BluetoothOutputs.Find().Id;}
                catch{missing=true;}
            }
        }
        if(restore.Count>0)Change(restore);
        if(missing)throw new InvalidOperationException("Reconnect the previous playback device or choose another Windows output.");
        File.Delete(FileName);
    }

    public static void Recover(){
        if(!File.Exists(FileName))return;
        var snapshot=JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(FileName));
        if(snapshot==null)throw new InvalidDataException("Missing previous playback settings.");
        Restore(snapshot);
    }

    public void Dispose(){
        if(saved==null)return;
        Restore(saved);
        saved=null;
    }
}
