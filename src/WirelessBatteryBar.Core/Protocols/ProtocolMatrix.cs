using System.Collections.Frozen;
using System.Text.RegularExpressions;
using static WirelessBatteryBar.Core.Family;

namespace WirelessBatteryBar.Core;

internal enum Family
{
    Hidpp, Moon, Sapjoy, Aula, MHub, Compx, Areson, AresonInput,
    Razer, CloudCore, Alpha, Haste, Scope, Raikiri, Slipstream,
    NovaElite, Nova7, Nova5, Aerox, Rival, CorsairVoid, Rapoo, Rapoo2, RapooKeyboard,
    EightBitDo, GameSirStatus, Flydigi, FlydigiDInput, CloudIII, MediaTek, Telink, Ultimate3C, McInfo, McAudio, Bragi
}

// Windows lengths include the report ID, even when it is zero. No wildcard writes.
internal readonly record struct Port(int Vid, int Pid, int Mi, int Page, int Usage, int Input, int Output, int Feature);
internal sealed record Profile(Family Family, string Name, DeviceCategory Category, byte Transaction = 0, bool Usb = false);

internal static class ProtocolMatrix
{
    static readonly Regex Interface = new(@"(?:^|&)mi_([a-f0-9]{2})(?=&|#|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static int InterfaceOf(string path)
    {
        var fields = path.Split('#',3);
        var match = Interface.Match(fields.Length>1 ? fields[1] : fields[0]);
        return match.Success ? Convert.ToInt32(match.Groups[1].Value,16) : -1;
    }

    internal static readonly FrozenDictionary<Port, Profile> Active = Build();

    static FrozenDictionary<Port, Profile> Build()
    {
        var rows = new Dictionary<Port, Profile>();
        void Add(Family family, string name, DeviceCategory type, int vid, int[] products,
            int mi, int page, int usage, int input, int output, int feature = 0, byte tid = 0, bool usb = false)
        {
            foreach (var pid in products)
            {
                var port = new Port(vid,pid,mi,page,usage,input,output,feature);
                if ((vid,pid) == (0x0b05,0x1939) || mi < -1 || (output == 0 && feature == 0 && family != AresonInput))
                    throw new InvalidDataException(name);
                rows.Add(port, new(family,name,type,tid,usb));
            }
        }
        const DeviceCategory mouse=DeviceCategory.Mouse, keyboard=DeviceCategory.Keyboard,
            headset=DeviceCategory.Headset, pad=DeviceCategory.Gamepad;

        // Local Windows captures + verified Logitech HID++ Unifying/Bolt/Lightspeed matrix. See PROTOCOLS.md.
        int[] logiReceivers = [0xc52b,0xc52f,0xc532,0xc534,0xc539,0xc53a,0xc53d,0xc53f,0xc541,0xc543,0xc545,0xc547,0xc548];
        Add(Hidpp,"HID++",mouse,0x046d,logiReceivers,2,0xff00,1,7,7);
        Add(Hidpp,"HID++",mouse,0x046d,logiReceivers,2,0xff00,2,20,20);
        Add(Hidpp,"HID++",mouse,0x046d,[0xc09a],2,0xff43,0x0302,20,20);
        Add(Hidpp,"HID++",mouse,0x046d,[0xc094],2,0xff43,0x0202,20,20);
        Add(Moon,"MOONDROP",headset,0x35d8,[0x0133],4,12,1,64,64);
        Add(Moon,"MOONDROP",headset,0x35d8,[0x0133],4,0xff02,2,64,64);
        Add(Moon,"MOONDROP",headset,0x35d8,[0x0133],3,0xff02,2,65,65);
        Add(Sapjoy,"GameSir SAPJoy",pad,0x3537,[0x103e],1,0xffa0,1,64,32);
        Add(Aula,"AULA F108",keyboard,0x3554,[0xfa09],1,0xff02,2,20,20);
        Add(MHub,"MCHOSE",keyboard,0x41e4,[0x2001,0x2004],1,0xff02,2,20,20);
        Add(Compx,"VXE / VGN / ME5",mouse,0x3554,[0xf58a,0xf505,0xf5bc],1,0xff02,2,17,17);
        Add(Compx,"VXE / VGN",mouse,0x3554,[0xf58c,0xf506],1,0xff02,2,17,17,usb:true);
        Add(Compx,"VXE",mouse,0x373b,[0x1273],1,0xff02,2,17,17,usb:true);
        Add(Compx,"ATK",mouse,0x373b,[0x1278],1,0xff02,2,17,17);
        Add(Compx,"Pulsar",mouse,0x3710,[0x5406,0x5502],1,0xff02,2,17,17);
        Add(Compx,"Pulsar",mouse,0x3710,[0x3414,0x3510,0x3524],1,0xff02,2,17,17,usb:true);
        Add(Areson,"Redragon M915",mouse,0x25a7,[0xfa07],1,0xff02,2,0,0,17);
        Add(AresonInput,"Redragon M915",mouse,0x25a7,[0xfa07],1,0xff01,0,17,0);

        Add(Ultimate3C,"8BitDo Ultimate 3C+",pad,0x2dc8,[0x2069],1,0xffa0,1,64,64);
        Add(McInfo,"MCHOSE K87 V3",keyboard,0x3837,[0x1015],2,0xff80,1,64,64);
        Add(McInfo,"MCHOSE A7 V3 / K5 Ultra",mouse,0x3837,[0x1018],2,0xff01,1,64,64,64);
        Add(McAudio,"MCHOSE R9",headset,0x3837,[0x6013],3,0xff07,0x0222,64,64);
        Add(CorsairVoid,"Corsair VOID Elite",headset,0x1b1c,[0x0a55],3,0xffc5,1,5,2);
        Add(Bragi,"Corsair Bragi",headset,0x1b1c,[0x2a08,0x2a02,0x0a97],4,0xff42,1,65,65);
        Add(Haste,"HyperX Pulsefire Haste",mouse,0x03f0,[0x028e],2,0xff00,1,65,65);
        Add(Haste,"HyperX Pulsefire Haste",mouse,0x03f0,[0x048e],2,0xff00,1,65,65,usb:true);
        Add(Alpha,"HyperX Cloud Alpha 2",headset,0x03f0,[0x08be],2,0xff13,0xff00,64,64);
        Add(CloudCore,"HyperX Cloud Core",headset,0x0951,[0x173f],3,0xff00,1,0,0,64);
        Add(CloudCore,"HyperX Cloud Core",headset,0x0951,[0x1740],3,0xff00,1,0,0,64,usb:true);
        Add(Scope,"ROG Strix Scope RX TKL",keyboard,0x0b05,[0x1a07],1,0xff00,1,65,65);
        Add(Raikiri,"ROG Raikiri II",pad,0x0b05,[0x1c92],4,0xff03,1,64,64);
        Add(Slipstream,"Corsair Virtuoso",headset,0x1b1c,[0x0a40,0x0a3e,0x0a64],3,0xff42,1,64,64);
        Add(Slipstream,"Corsair Virtuoso",headset,0x1b1c,[0x0a3d,0x0a62],3,0xff42,1,64,64,usb:true);
        Add(Slipstream,"Corsair HS80 RGB",headset,0x1b1c,[0x0a69],3,0xff42,1,64,64,usb:true);
        Add(Slipstream,"Corsair HS80 RGB",headset,0x1b1c,[0x0a6b],3,0xff42,1,64,64);
        Add(NovaElite,"SteelSeries Nova Elite",headset,0x1038,[0x2244],3,0xffc0,1,64,64);
        Add(Nova7,"SteelSeries Nova 7",headset,0x1038,[0x22a1],3,0xffc0,1,65,65);
        Add(Nova5,"SteelSeries Nova 5",headset,0x1038,[0x2232,0x2253],3,0xffc0,1,65,65);
        Add(Aerox,"SteelSeries Aerox / Prime",mouse,0x1038,
            [0x1838,0x1878,0x1852,0x185c,0x1858,0x1840,0x1848,0x1860],3,0xffc0,1,65,65);
        Add(Rival,"SteelSeries Rival 3",mouse,0x1038,[0x1830,0x1872],3,0xffc0,1,65,65);
        // Only the vendor channel: never touch a controller's XInput collection.
        Add(FlydigiDInput,"Flydigi DInput",pad,0x04b4,[0x2412],2,0xffa0,1,32,32);
        Add(Flydigi,"Flydigi Vader 5 Pro",pad,0x37d7,[0x2401],1,0xffa0,1,33,33);
        Add(Razer,"Razer Basilisk V3 Pro",mouse,0x1532,[0x00ab],2,1,6,9,2,91,0x1f);
        Add(Razer,"Razer DeathStalker / BlackWidow",keyboard,0x1532,[0x0296,0x02c9],2,1,2,8,0,91,0x9f);
        return rows.ToFrozenDictionary();
    }

    // Incomplete endpoint evidence: input or GET_FEATURE only, never grants write access.
    static readonly FrozenDictionary<(int Vid, int Pid), Profile> Listeners = PassiveRows();

    static FrozenDictionary<(int,int),Profile> PassiveRows()
    {
        var rows = new Dictionary<(int,int),Profile>();
        void Listen(int vid, int[] pids, Family family, string name, DeviceCategory category, byte tid=0)
        {
            foreach (int pid in pids) rows.Add((vid,pid),new(family,name,category,tid));
        }
        Listen(0x24ae,[0x185a,0x418a],Rapoo,"Rapoo VT9 Pro",DeviceCategory.Mouse);
        Listen(0x24ae,[0x1413,0x4613,0x14a9],Rapoo2,"Rapoo Gen 2",DeviceCategory.Mouse);
        Listen(0x24ae,[0x1924,0x4824],RapooKeyboard,"Rapoo V700DIY-98",DeviceCategory.Keyboard);
        Listen(0x2dc8,[0x6000,0x6100,0x6001,0x6101,0x6003,0x6006,0x6009,0x6012],
            EightBitDo,"8BitDo DInput",DeviceCategory.Gamepad);
        Listen(0x3537,[0x100e,0x1050],Sapjoy,"GameSir SAPJoy",DeviceCategory.Gamepad);
        Listen(0x3537,[0x100b,0x0575,0x10c5,0x10c6],GameSirStatus,"GameSir Connect",DeviceCategory.Gamepad);
        Listen(0x1b1c,[0x0a51,0x0a52,0x0a38,0x0a4f,0x0a2b,0x0a75,0x0a56,
            0x1b1c,0x1b27,0x0a14,0x0a16,0x0a17,0x0a1d,0x0a1a,0x1b2a,0x1b23,0x1b29],
            CorsairVoid,"Corsair VOID / HS",DeviceCategory.Headset);
        Listen(0x03f0,[0x05b7,0x0c9d],CloudIII,"HyperX Cloud III",DeviceCategory.Headset);
        Listen(0x248a,[0xff30,0xff31,0xff10,0xff12,0xff18],Telink,"Darmoshark Telink",DeviceCategory.Mouse);
        Listen(0x1532,[0x0565,0x056e,0x056c,0x056b],MediaTek,"Razer MediaTek",DeviceCategory.Headset);
        Listen(0x1532,[0x0072,0x0073,0x007c,0x007d],Razer,"Razer Mamba / DeathAdder",DeviceCategory.Mouse,0x3f);
        Listen(0x1532,[0x007a,0x007b,0x0083],Razer,"Razer Viper / Basilisk",DeviceCategory.Mouse,0xff);
        Listen(0x1532,[0x0062,0x006f,0x0070,0x0077,0x0080,0x0086,0x0088,0x008f,0x0090,0x0094,
            0x009a,0x009c,0x009e,0x009f,0x00a4,0x00a5,0x00a6,0x00a7,0x00a8,0x00b0,0x00b3,
            0x00b4,0x00b6,0x00b7,0x00b8,0x00b9,0x00bf],Razer,"Razer HID",DeviceCategory.Mouse,0x1f);
        return rows.ToFrozenDictionary();
    }

    internal static int ActualInterfaceOf(string path)
    {
        int mi = InterfaceOf(path);
        if (mi >= 0) return mi;
        return path.Contains("vid_",StringComparison.OrdinalIgnoreCase) &&
               !path.Contains("mi_",StringComparison.OrdinalIgnoreCase)
            ? -1 : -2;
    }

    internal static Profile? Listener(Endpoint e)
    {
        if (!Listeners.TryGetValue((e.Vid,e.Pid),out var p)) return null;
        int mi = ActualInterfaceOf(e.Path);
        bool eligible = p.Family switch
        {
            Rapoo or Rapoo2 or RapooKeyboard => mi is 1 or -1 && e.Page==0xff00 && e.Usage is 2 or 14 &&
                e.Input >= (p.Family==Rapoo ? 7 : 9),
            EightBitDo => e.Page==1 && e.Usage is 4 or 5 && e.Input>=15,
            Sapjoy => e.Page==0xffa0 && e.Usage==1 && e.Input==64 && e.Output==32 && e.Feature==0,
            GameSirStatus => e.Page==0xfff0 && e.Usage==0x40 && e.Input>=37,
            CorsairVoid => mi is 3 or -1 && e.Page==0xffc5 && e.Usage==1 && e.Input>=5,
            CloudIII => e.Page==0xff13 && e.Usage==1 && e.Input==62,
            MediaTek => e.Page==0xff14 && e.Usage==1 && e.Input==64,
            Telink => e.Page==0x8c && e.Usage==1 && e.Feature==21,
            Razer => e.Feature==91 && (e.Page,e.Usage) is (1,6) or (0xff00,1),
            _ => false
        };
        return eligible ? p : null;
    }

    internal static int ListenerCount => Listeners.Count;

    internal static Profile? Lookup(Endpoint e)
    {
        if (e.Hardware == "0B05:1939") return null;
        int mi = ActualInterfaceOf(e.Path);
        if (mi < -1) return null;
        var k = new Port(e.Vid,e.Pid,mi,e.Page,e.Usage,e.Input,e.Output,e.Feature);
        return Active.GetValueOrDefault(k);
    }
}
