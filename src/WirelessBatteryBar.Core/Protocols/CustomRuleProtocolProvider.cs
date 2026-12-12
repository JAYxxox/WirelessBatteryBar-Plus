using System.Text.Json;
namespace WirelessBatteryBar.Core;

public record HidRule(bool Enabled,int Vid,int Pid,int Page,int Usage,string Command,string Prefix,int Offset,string Name)
{
    public static HidRule Template(Endpoint e)=>new(false,e.Vid,e.Pid,e.Page,e.Usage,"","",0,e.Product);
    static byte[]? Bytes(string? hex)
    {
        if(hex==null || hex.Length>1024) return null;
        if(string.IsNullOrWhiteSpace(hex)) return [];
        var result=new List<byte>();
        foreach(string part in hex.Split([' ', '\t', '-', ':'],StringSplitOptions.None))
        {
            if(part.Length==0) continue;
            var digits=part.AsSpan();
            if(digits.StartsWith("0x",StringComparison.OrdinalIgnoreCase)) digits=digits[2..];
            if(digits.IsEmpty || digits.Length%2!=0) return null;
            for(int i=0;i<digits.Length;i+=2)
            {
                if(!byte.TryParse(digits.Slice(i,2),System.Globalization.NumberStyles.AllowHexSpecifier,null,out var b)) return null;
                result.Add(b);
            }
        }
        return result.Count>0?result.ToArray():null;
    }
    public bool Matches(Endpoint e)=>Enabled && Vid>0 && Pid>0 && (Vid,Pid,Page,Usage)==(e.Vid,e.Pid,e.Page,e.Usage) &&
        Bytes(Prefix) is {Length:>0 and <=64} && Bytes(Command) is {} bytes && bytes.Length<=e.Output && Offset>=0 && Offset<e.Input;
    public int? Parse(byte[] data)
    {
        var prefix=Bytes(Prefix);
        return Bytes(Command)!=null && prefix is {Length:>0} && Offset>=0 && Offset<data.Length && data.AsSpan().StartsWith(prefix) && data[Offset]<=100 ? data[Offset]:null;
    }
    internal DeviceBatteryInfo? Read(Endpoint e)
    {
        var bytes=Bytes(Command);
        if(bytes==null || !Matches(e) || bytes.Length>e.Output) return null;
        using var session=new HidSession(e,bytes.Length>0);
        var reply=session.Exchange(bytes.Length==0?null:bytes,r=>Parse(r)!=null);
        return e.Device("自定义 HID",Parse(reply),BluetoothBatteryProvider.Category(Name)) with {Name=Name};
    }
    internal static HidRule[] Load()
    {
        string path=Path.Combine(SettingsStore.DirectoryPath,"protocols.json");
        return File.Exists(path)?JsonSerializer.Deserialize<HidRule[]>(File.ReadAllText(path),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??[]:[];
    }
}
