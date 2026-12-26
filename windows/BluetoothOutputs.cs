using NAudio.CoreAudioApi;

static class BluetoothOutputs
{
    public record Output(string Id,string Name);
    public static bool IsBluetooth(MMDevice device){
        var properties=device.Properties;
        for(int i=0;i<properties.Count;i++){
            try{
                if(properties[i].Value is not string value)continue;
                if(value.Contains(@"BTHENUM\",StringComparison.OrdinalIgnoreCase)
                    ||value.Contains(@"BTHLEDEVICE\",StringComparison.OrdinalIgnoreCase)
                    ||value.Contains(@"BTHHFENUM\",StringComparison.OrdinalIgnoreCase)
                    ||value.Contains(@"BTHLEENUM\",StringComparison.OrdinalIgnoreCase)
                    ||value.Contains("Bluetooth",StringComparison.OrdinalIgnoreCase))return true;
            }catch(System.Runtime.InteropServices.COMException){}
            catch(NotSupportedException){}
            // NAudio throws for property variants such as vectors of strings.
            catch(Exception ex) when(ex.Message.StartsWith("PropVariant",StringComparison.Ordinal)){}
        }
        return false;
    }
    public static Output Choose(IEnumerable<Output> devices,string? preferred,string? current){
        var list=devices.ToList();
        if(preferred!=null)return list.FirstOrDefault(d=>d.Id==preferred)
            ??throw new Exception("Reconnect the selected laptop device or stop and choose another.");
        return list.FirstOrDefault(d=>d.Id==current)??list
            .OrderBy(d=>d.Name.Contains("Hands-Free",StringComparison.OrdinalIgnoreCase))
            .ThenBy(d=>d.Name).FirstOrDefault()??throw new Exception("Connect a Bluetooth audio output to Windows.");
    }
    public static Output Find(string? preferred=null){
        using var devices=new MMDeviceEnumerator();
        using var current=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        var list=new List<Output>();
        foreach(var d in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){
            using(d){
                if(d.FriendlyName=="CABLE Input (VB-Audio Virtual Cable)")continue;
                if(d.ID==preferred || IsBluetooth(d))list.Add(new(d.ID,d.FriendlyName));
            }
        }
        return Choose(list,preferred,current.ID);
    }
}

