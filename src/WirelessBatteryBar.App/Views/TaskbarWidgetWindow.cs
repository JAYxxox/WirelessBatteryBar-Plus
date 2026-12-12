using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;
internal sealed class TaskbarWidgetWindow : Window
{
    StackPanel row=Theme.Row();
    public TaskbarWidgetWindow(App app)
    {
        Title="WirelessBatteryBar";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;ShowActivated=false;
        AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;SizeToContent=SizeToContent.WidthAndHeight;

        ContextMenu=new ContextMenu();
        void Item(string label,System.Action action)
        {
            var item=new MenuItem{Header=label};
            item.Click+=(_,_)=>action();
            ContextMenu.Items.Add(item);
        }
        Item("刷新电量",()=>_=app.Refresh());Item("切换显示样式",app.Cycle);
        Item("诊断",app.Diagnostics);Item("设备显示管理 / 设置",app.Manage);Item("退出",app.Shutdown);
        SizeChanged+=(_,_)=>{
            if(IsVisible && TaskbarInterop.Bounds(out var bar,out var tray,out var full) && !full)
                TaskbarInterop.Dock(this,bar,tray,app.Options.Offset);
        };
        SourceInitialized+=(_,_)=>TaskbarInterop.ToolWindow(this,true);
    }
    public void Render(DeviceBatteryInfo[] devices,AppSettings settings)
    {
        var widget=BuildWidget(devices,settings);
        row=(StackPanel)widget.Child;
        Content=widget;
        UpdateLayout();
    }

    internal static Border BuildWidget(DeviceBatteryInfo[] devices,AppSettings settings)
    {
        var row=Theme.Row();
        bool aurora=settings.UiTheme==FrontendStyle.Aurora;
        if(devices.Length==0)
        {
            var empty=Theme.Label("◌",20,Theme.Muted);
            empty.ToolTip="没有显示的设备，点击打开设备显示管理入口";
            row.Children.Add(empty);
        }
        else if(settings.Mode==DisplayMode.NestedRings)
            row.Children.Add(new NestedRingsControl(devices,28,aurora));
        else
        {
            bool numbers=settings.Mode==DisplayMode.RingPercent;
            int i=0;
            foreach(var d in devices.Take(settings.Maximum))
            {
                var accent=aurora?Theme.Accent(i++,d.BatteryPercent):null;
                row.Children.Add(new BatteryRingControl(d,numbers?18:24,settings.Mode==DisplayMode.Bars,accent)
                    {Margin=new Thickness(3,1,2,1)});
                if(numbers) row.Children.Add(Theme.Label(Theme.Percent(d)));
            }
        }
        int extra=settings.Overflow(devices.Length);
        if(extra>0) row.Children.Add(Theme.Card(Theme.Label("+"+extra,11),2));
        return new Border{Child=row,CornerRadius=new CornerRadius(18),
            BorderThickness=new Thickness(aurora?1:0),BorderBrush=Theme.Brush("#536788AF"),
            Background=aurora?Theme.Gradient("#CD213747","#C3242742"):Theme.Brush("#01181818"),
            Padding=aurora?new Thickness(5,2,5,2):new Thickness(2)};
    }
    public void Align(AppSettings s)
    {
        if(!TaskbarInterop.Bounds(out var bar,out var tray,out var full) || full || !s.Widget){Hide();return;}
        var orientation=bar.Width>bar.Height?Orientation.Horizontal:Orientation.Vertical;
        if(row.Orientation!=orientation) row.Orientation=orientation;
        if(!IsVisible) Show();
        UpdateLayout(); TaskbarInterop.Dock(this,bar,tray,s.Offset);
    }
}
