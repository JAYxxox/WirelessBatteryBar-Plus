using System;
using System.Linq;
using System.Threading;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;
internal static class Program
{
    [System.Runtime.InteropServices.DllImport("kernel32")] static extern bool AttachConsole(uint processId);
    [STAThread]
    public static int Main(string[] args)
    {
        int preview=Array.IndexOf(args,"--render-previews");
        if(preview>=0)
        {
            if(preview+1>=args.Length)return 2;
            PreviewRenderer.Save(args[preview+1]);
            return 0;
        }
        if(args.Contains("--probe-once"))
        {
            AttachConsole(uint.MaxValue);
            using var output=new System.IO.StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false));
            var result=new BatteryMonitorService().ScanAsync().GetAwaiter().GetResult();
            var options=new JsonSerializerOptions {WriteIndented=true, Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
            options.Converters.Add(new JsonStringEnumConverter());
            output.WriteLine(JsonSerializer.Serialize(args.Contains("--diagnostics")?(object)result:result.Devices.Where(d=>d.State!=DeviceBatteryInfo.Disconnected).ToArray(),options));
            return 0;
        }
        using var mutex=new Mutex(true,@"Local\WirelessBatteryBar.Desktop",out bool first);
        if(!first) return 0;
        try {return new App().Run();}
        finally {mutex.ReleaseMutex();}
    }
}
