using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;
internal sealed class TaskbarWidgetWindow : Window
{
    readonly StackPanel row=Theme.Row();
    public TaskbarWidgetWindow(App app)
    {
        Title="WirelessBatteryBar";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;ShowActivated=false;
        AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;SizeToContent=SizeToContent.WidthAndHeight;
        Content=new Border{Background=Theme.Brush("#01181818"),Padding=new Thickness(2),Child=row};
        ContextMenu=new ContextMenu();
        void Item(string label,System.Action action)
        {
            var item=new MenuItem{Header=label};
            item.Click+=(_,_)=>action();
            ContextMenu.Items.Add(item);
        }
        Item("刷新电量",()=>_=app.Refresh());Item("切换显示样式",app.Cycle);
        Item("诊断",app.Diagnostics);Item("设置",app.Settings);Item("退出",app.Shutdown);
        SizeChanged+=(_,_)=>{
            if(IsVisible && TaskbarInterop.Bounds(out var bar,out var tray,out var full) && !full)
                TaskbarInterop.Dock(this,bar,tray,app.Options.Offset);
        };
        SourceInitialized+=(_,_)=>TaskbarInterop.ToolWindow(this,true);
    }
    public void Render(DeviceBatteryInfo[] devices,AppSettings settings)
    {
        row.Children.Clear();
        foreach(var d in devices.Take(settings.Maximum))
        {
            var ring=new BatteryRingControl(d,settings.Mode==DisplayMode.RingPercent?18:24,settings.Mode==DisplayMode.Bars){Margin=new Thickness(3,1,2,1)};
            row.Children.Add(ring);
            if(settings.Mode==DisplayMode.RingPercent) row.Children.Add(Theme.Label(Theme.Percent(d)));
        }
        if(devices.Length>settings.Maximum) row.Children.Add(Theme.Card(Theme.Label("+"+(devices.Length-settings.Maximum)),2));
        if(devices.Length==0) row.Children.Add(Theme.Label("◌",18,Theme.Muted));
        UpdateLayout();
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
