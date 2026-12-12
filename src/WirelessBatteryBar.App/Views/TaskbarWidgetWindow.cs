using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;
internal sealed class TaskbarWidgetWindow : Window
{
    readonly App app;
    StackPanel row=Theme.Row();
    Window? popupMenu;
    string? lastRenderKey;
    bool rendering,hookAttached;
    public TaskbarWidgetWindow(App app)
    {
        this.app=app;
        Title="WirelessBatteryBar";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;ShowActivated=false;
        AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;SizeToContent=SizeToContent.WidthAndHeight;

        MouseRightButtonUp+=(_,e)=>
        {
            e.Handled=true;
            ShowContextMenu();
        };
        SizeChanged+=(_,_)=>{
            if(!rendering && IsVisible && TaskbarInterop.Bounds(out var bar,out var tray,out var full) && !full)
                TaskbarInterop.Dock(this,bar,tray,app.Options.Offset);
        };
        SourceInitialized+=(_,_)=>EnsureMessageHook();
    }

    internal IntPtr EnsureMessageHook()
    {
        var hwnd=new WindowInteropHelper(this).EnsureHandle();
        if(hwnd!=IntPtr.Zero && !hookAttached)
        {
            TaskbarInterop.ToolWindow(this,true);
            HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
            hookAttached=true;
        }
        return hwnd;
    }

    IntPtr WndProc(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled)
    {
        if((uint)msg==TaskbarInterop.TaskbarCreatedMessage && TaskbarInterop.TaskbarCreatedMessage!=0)
            app.OnTaskbarCreated();
        else if(TaskbarInterop.IsDeviceChange(msg,wParam))
            app.OnDeviceChange();
        return IntPtr.Zero;
    }

    internal void CloseContextMenu()
    {
        if(popupMenu is {} m)
        {
            popupMenu=null;
            m.Close();
        }
    }

    void ShowContextMenu()
    {
        app.Dismiss();
        CloseContextMenu();
        var menu=new Window
        {
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            ShowActivated=true,AllowsTransparency=true,Background=Brushes.Transparent,
            Topmost=true,SizeToContent=SizeToContent.WidthAndHeight
        };
        var panel=new StackPanel{MinWidth=178};
        void Item(string label,Action action,bool danger=false)
        {
            var btn=new Button
            {
                Content=label,HorizontalContentAlignment=HorizontalAlignment.Left,
                Padding=new Thickness(12,7,14,7),Margin=new Thickness(0,1,0,1),
                Background=Brushes.Transparent,BorderThickness=new Thickness(0),
                Foreground=danger?Theme.Brush("#FFB0B6"):Theme.Text,FontSize=13
            };
            btn.Click+=(_,_)=>{CloseContextMenu();action();};
            panel.Children.Add(btn);
        }
        Item("刷新电量",()=>_=app.Refresh(true));
        Item("切换显示样式",app.Cycle);
        Item("诊断",app.Diagnostics);
        Item("设备显示管理 / 设置",app.Manage);
        panel.Children.Add(new Border{Height=1,Background=Theme.Brush("#26FFFFFF"),Margin=new Thickness(6,4,6,4)});
        Item("退出",app.Shutdown,danger:true);
        menu.Content=new Border
        {
            Background=Theme.Brush("#F0181A20"),BorderBrush=Theme.Brush("#30FFFFFF"),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),
            Padding=new Thickness(5),Child=panel
        };
        menu.SourceInitialized+=(_,_)=>TaskbarInterop.ToolWindow(menu,false);
        menu.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;CloseContextMenu();}};
        menu.Deactivated+=(_,_)=>CloseContextMenu();
        popupMenu=menu;
        menu.Show();
        menu.UpdateLayout();
        TaskbarInterop.PlaceFlyout(menu,this);
        TaskbarInterop.BringToFront(menu);
        menu.Activate();
    }

    public void Render(DeviceBatteryInfo[] devices,AppSettings settings)
    {
        string key=$"{(int)settings.Mode}:{settings.Maximum}:{settings.Overflow(devices.Length)}:" +
            string.Join("|",devices.Take(settings.Mode==DisplayMode.NestedRings?AppSettings.RingLimit:settings.Maximum)
                .Select(d=>$"{d.Id}:{d.BatteryPercent}:{d.State}:{d.Category}:{d.Name}"));
        if(key==lastRenderKey) return;
        lastRenderKey=key;
        rendering=true;
        try
        {
            var widget=BuildWidget(devices,settings);
            row=(StackPanel)widget.Child;
            Content=widget;
            UpdateLayout();
        }
        finally { rendering=false; }
        if(IsVisible && TaskbarInterop.Bounds(out var bar,out var tray,out var full) && !full)
            TaskbarInterop.Dock(this,bar,tray,settings.Offset);
    }

    internal static Border BuildWidget(DeviceBatteryInfo[] devices,AppSettings settings)
    {
        var row=Theme.Row();
        if(devices.Length==0)
        {
            var empty=Theme.Label("◌",20,Theme.Muted);
            empty.ToolTip="没有显示的设备，点击打开详情管理";
            row.Children.Add(empty);
        }
        else if(settings.Mode==DisplayMode.NestedRings)
            row.Children.Add(new NestedRingsControl(devices,28));
        else
        {
            bool numbers=settings.Mode==DisplayMode.RingPercent;
            foreach(var d in devices.Take(settings.Maximum))
            {
                row.Children.Add(new BatteryRingControl(d,numbers?18:24,settings.Mode==DisplayMode.Bars)
                    {Margin=new Thickness(3,1,2,1)});
                if(numbers) row.Children.Add(Theme.Label(Theme.Percent(d)));
            }
        }
        int extra=settings.Overflow(devices.Length);
        if(extra>0) row.Children.Add(Theme.Card(Theme.Label("+"+extra,11),2));
        return new Border{Child=row,Background=Theme.Brush("#01181818"),Padding=new Thickness(2)};
    }
    public void Align(AppSettings s)
    {
        if(!TaskbarInterop.Bounds(out var bar,out var tray,out var full) || full || !s.Widget){Hide();return;}
        var orientation=bar.Width>bar.Height?Orientation.Horizontal:Orientation.Vertical;
        if(row.Orientation!=orientation) row.Orientation=orientation;
        if(!IsVisible){Show();UpdateLayout();}
        TaskbarInterop.Dock(this,bar,tray,s.Offset);
    }
}
