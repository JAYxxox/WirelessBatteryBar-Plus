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
        Bytes(Prefix) is {Length:>0 and <=64} && Bytes(Command) is {} bytes && bytes.Length==0 && e.Hardware!="0B05:1939" && Offset>=0 && Offset<e.Input;
    public string? BlockedReason(Endpoint e)
    {
        if(!Enabled || Vid<=0 || Pid<=0 || (Vid,Pid,Page,Usage)!=(e.Vid,e.Pid,e.Page,e.Usage)) return null;
        if(e.Hardware=="0B05:1939") return "自定义规则已停用：0B05:1939 (AURA) 已保护排除";
        var cmd=Bytes(Command);
        if(cmd==null) return "自定义规则无效：Command 十六进制格式无效";
        if(cmd.Length>0) return "自定义规则已停用：Command 非空，当前仅支持空 Command 只读监听";
        if(Bytes(Prefix) is not {Length:>0 and <=64}) return "自定义规则无效：Prefix 需为 1–64 字节十六进制";
        if(Offset<0 || Offset>=e.Input) return $"自定义规则无效：Offset {Offset} 超出输入长度 {e.Input}";
        return null;
    }
    public int? Parse(byte[] data)
    {
        var prefix=Bytes(Prefix);
        return Bytes(Command)!=null && prefix is {Length:>0} && Offset>=0 && Offset<data.Length && data.AsSpan().StartsWith(prefix) && data[Offset]<=100 ? data[Offset]:null;
    }
    internal DeviceBatteryInfo? Read(Endpoint e)
    {
        if(!Matches(e)) return null;
        using var session=new HidSession(e,false);
        var reply=session.Exchange(null,r=>Parse(r)!=null);
        return e.Device("自定义 HID",Parse(reply),BluetoothBatteryProvider.Category(Name)) with {Name=Name};
    }
    internal static HidRule[] Load()
    {
        string path=Path.Combine(SettingsStore.DirectoryPath,"protocols.json");
        return File.Exists(path)?JsonSerializer.Deserialize<HidRule[]>(File.ReadAllText(path),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??[]:[];
    }
}
