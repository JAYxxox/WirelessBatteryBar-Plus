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
    string? lastKey;
    bool lastVisible;
    public TrayIconRenderer(App app)
    {
        menu.Items.Add("打开详情",null,(_,_)=>app.ShowDetails());
        menu.Items.Add("切换任务栏样式",null,(_,_)=>app.Cycle());
        menu.Items.Add("设备显示管理 / 设置",null,(_,_)=>app.Manage());
        menu.Items.Add("诊断",null,(_,_)=>app.Diagnostics());
        menu.Items.Add("退出",null,(_,_)=>app.Shutdown());
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=(_,e)=>{if(e.Button==MouseButtons.Left)app.TogglePin();};
    }
    internal void Recreate()
    {
        lastKey=null;
        if(lastVisible)
        {
            tray.Visible=false;
            tray.Visible=true;
        }
    }
    public void Render(DeviceBatteryInfo[] devices,bool visible)
    {
        var primary=devices.Take(AppSettings.RingLimit).ToArray();
        string key=string.Join("|",primary.Select(d=>$"{d.Id}:{d.BatteryPercent}:{d.State}:{d.Name}"));
        if(key==lastKey && visible==lastVisible) return;
        lastKey=key;
        lastVisible=visible;
        int size=Math.Clamp((int)Math.Ceiling(32*GetDpiForSystem()/96d),32,128);
        using var image=new Bitmap(size,size,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(image))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/32f,size/32f);
            using var bg=new SolidBrush(Color.FromArgb(225,24,27,34));
            g.FillEllipse(bg,0.5f,0.5f,31f,31f);
            for(int i=0;i<Math.Max(1,primary.Length);i++)
            {
                float inset=3f+i*3.4f;var rect=new RectangleF(inset,inset,32-2*inset,32-2*inset);
                using var track=new Pen(Color.FromArgb(180,95,105,120),2.4f);
                g.DrawEllipse(track,rect);
                if(i>=primary.Length || primary[i].BatteryPercent is not int p || p==0) continue;
                using var ink=new Pen(ColorTranslator.FromHtml(Theme.RingHex(i,p)),2.5f){StartCap=LineCap.Round,EndCap=LineCap.Round};
                if(p==100) g.DrawEllipse(ink,rect); else g.DrawArc(ink,rect,-90,p*3.6f);
            }
        }
        IntPtr native=image.GetHicon();
        Icon next;
        try {using var borrowed=Icon.FromHandle(native);next=(Icon)borrowed.Clone();}
        finally {DestroyIcon(native);}
        try { tray.Icon=next; }
        catch { next.Dispose();throw; }
        current?.Dispose();
        current=next;
        var label=primary.Length==0?"WirelessBatteryBar":string.Join("\n",primary.Select((d,i)=>$"{i+1}. {d.Name}  {Theme.Percent(d)}"));
        tray.Text=label[..Math.Min(127,label.Length)];tray.Visible=visible;
    }
    internal void ShowError(string message)=>tray.ShowBalloonTip(4000,"WirelessBatteryBar",message,ToolTipIcon.Warning);
    public void Notify(DeviceBatteryInfo d)=>tray.ShowBalloonTip(5000,"设备电量偏低",d.Name+"  "+Theme.Percent(d),ToolTipIcon.Warning);
    public void Dispose(){tray.Visible=false;tray.Dispose();current?.Dispose();menu.Dispose();}
}
