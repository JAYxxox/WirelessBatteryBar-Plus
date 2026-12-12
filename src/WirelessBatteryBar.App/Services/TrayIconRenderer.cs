using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;
internal sealed class TrayIconRenderer : IDisposable
{
    [DllImport("user32")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32")] static extern uint GetDpiForSystem();
    readonly NotifyIcon tray=new();
    readonly ContextMenuStrip menu=new();
    Icon? current;
    public TrayIconRenderer(App app)
    {
        menu.Items.Add("无线设备电量",null,(_,_)=>app.TogglePin());
        menu.Items.Add("诊断",null,(_,_)=>app.Diagnostics());menu.Items.Add("设置",null,(_,_)=>app.Settings());
        menu.Items.Add("退出",null,(_,_)=>app.Shutdown());
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=(_,e)=>{if(e.Button==MouseButtons.Left)app.TogglePin();};
    }
    public void Render(DeviceBatteryInfo[] devices,bool visible)
    {
        var primary=devices.OrderBy(d=>d.BatteryPercent??101).Take(2).ToArray();
        int size=Math.Clamp((int)Math.Ceiling(32*GetDpiForSystem()/96d),32,128);
        using var image=new Bitmap(size,size);
        using(var g=Graphics.FromImage(image))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/32f,size/32f);
            for(int i=0;i<Math.Max(1,primary.Length);i++)
            {
                float inset=3+i*6;var rect=new RectangleF(inset,inset,32-2*inset,32-2*inset);
                using var track=new Pen(Color.FromArgb(200,115,125,135),3.8f);
                g.DrawEllipse(track,rect);
                if(i>=primary.Length || primary[i].BatteryPercent is not int p || p==0) continue;
                using var ink=new Pen(ColorTranslator.FromHtml(Theme.BatteryHex(p)),4f){StartCap=LineCap.Round,EndCap=LineCap.Round};
                g.DrawArc(ink,rect,-90,p*3.6f);
            }
        }
        IntPtr native=image.GetHicon();
        Icon next;
        try {using var borrowed=Icon.FromHandle(native);next=(Icon)borrowed.Clone();}
        finally {DestroyIcon(native);}
        var previous=current;current=next;tray.Icon=next;previous?.Dispose();
        var label=primary.Length==0?"WirelessBatteryBar":string.Join(" · ",primary.Select(d=>d.Name+" "+Theme.Percent(d)));
        tray.Text=label[..Math.Min(63,label.Length)];tray.Visible=visible;
    }
    internal void ShowError(string message)=>tray.ShowBalloonTip(4000,"WirelessBatteryBar",message,ToolTipIcon.Warning);
    public void Notify(DeviceBatteryInfo d)=>tray.ShowBalloonTip(5000,"设备电量偏低",d.Name+"  "+Theme.Percent(d),ToolTipIcon.Warning);
    public void Dispose(){tray.Visible=false;tray.Dispose();current?.Dispose();menu.Dispose();}
}
