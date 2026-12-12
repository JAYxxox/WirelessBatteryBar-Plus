using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;
namespace WirelessBatteryBar.App;
internal static class TaskbarInterop
{
    [StructLayout(LayoutKind.Sequential)] internal struct Rect {public int L,T,R,B; public int Width=>R-L; public int Height=>B-T;}
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string? title);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string? title);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int size);
    [DllImport("user32")] static extern int GetWindowLongW(IntPtr h,int index);
    [DllImport("user32")] static extern int SetWindowLongW(IntPtr h,int index,int value);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,int flags);
    internal static void ToolWindow(Window w,bool passive)
    {
        var h=new WindowInteropHelper(w).EnsureHandle();
        SetWindowLongW(h,-20,GetWindowLongW(h,-20)|0x80|(passive?0x08000000:0));
    }
    internal static bool Bounds(out Rect bar,out Rect tray,out bool fullscreen)
    {
        var h=FindWindow("Shell_TrayWnd",null);
        bar=tray=default;fullscreen=false;
        if(h==IntPtr.Zero || !GetWindowRect(h,out bar)) return false;
        if(!GetWindowRect(FindWindowEx(h,0,"TrayNotifyWnd",null),out tray)) tray=bar;
        var fg=GetForegroundWindow();
        var cls=new StringBuilder(100); GetClassName(fg,cls,100);
        var monitor=Forms.Screen.FromHandle(h).Bounds;
        fullscreen=fg!=0 && cls.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow") &&
            GetWindowRect(fg,out var r) && r.L<=monitor.Left && r.R>=monitor.Right && r.T<=monitor.Top && r.B>=monitor.Bottom;
        return true;
    }
    internal static void Position(Window w,int x,int y)=>SetWindowPos(new WindowInteropHelper(w).Handle,-1,x,y,0,0,0x11);
    internal static void Dock(Window w,Rect bar,Rect tray,int offset)
    {
        var dpi=VisualTreeHelper.GetDpi(w);
        int width=(int)Math.Ceiling(w.ActualWidth*dpi.DpiScaleX),height=(int)Math.Ceiling(w.ActualHeight*dpi.DpiScaleY);
        bool horizontal=bar.Width>bar.Height;
        int x=horizontal?Math.Max(bar.L,(tray.L==bar.L?bar.R-180:tray.L)-offset-width):bar.L+(bar.Width-width)/2;
        int y=horizontal?bar.T+(bar.Height-height)/2:Math.Max(bar.T,tray.T-offset-height);
        Position(w,x,y);
    }
    internal static void PlaceFlyout(Window w,Window widget)
    {
        if(!Bounds(out var bar,out var tray,out _)) return;
        var screen=Forms.Screen.FromPoint(new System.Drawing.Point(bar.L,bar.T));
        var work=screen.WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(w);
        int width=(int)Math.Ceiling(w.ActualWidth*dpi.DpiScaleX),height=(int)Math.Ceiling(w.ActualHeight*dpi.DpiScaleY);
        int right=tray.L;
        if(widget.IsVisible && GetWindowRect(new WindowInteropHelper(widget).Handle,out var r)) right=r.R;
        int y=bar.T>=work.Bottom-2?bar.T-height-8:bar.B+8;
        if(bar.Height>bar.Width) {right=bar.L<=work.Left?bar.R+width+8:bar.L-8;y=tray.T-height;}
        Position(w,Math.Clamp(right-width,work.Left,Math.Max(work.Left,work.Right-width)),Math.Clamp(y,work.Top,Math.Max(work.Top,work.Bottom-height)));
    }
}
