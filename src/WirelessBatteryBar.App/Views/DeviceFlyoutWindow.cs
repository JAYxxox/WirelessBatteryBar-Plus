using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WirelessBatteryBar.Core;

namespace WirelessBatteryBar.App;
internal sealed class DeviceFlyoutWindow : Window
{
    readonly App app;
    readonly StackPanel cards=new();
    readonly TextBlock count=Theme.Label("",12,Theme.Battery(100)),time=Theme.Label("",11,Theme.Muted);
    readonly HashSet<string> expanded=new();
    readonly CheckBox startup=new(){Content="开机自启"}, alerts=new(){Content="低电量提醒"};
    readonly Button mode;
    public DeviceFlyoutWindow(App app)
    {
        this.app=app;Title="无线设备电量";Width=420;SizeToContent=SizeToContent.Height;ShowInTaskbar=false;ShowActivated=false;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;
        var body=new StackPanel();
        var header=new DockPanel();
        var actions=Theme.Row();DockPanel.SetDock(actions,Dock.Right);header.Children.Add(actions);
        actions.Children.Add(Theme.Button("↻",()=>_=app.Refresh(),"刷新"));
        actions.Children.Add(Theme.Button("诊断",app.Diagnostics));actions.Children.Add(Theme.Button("设置",app.Settings));
        var title=Theme.Label("WirelessBatteryBar",19);title.FontWeight=FontWeights.SemiBold;header.Children.Add(title);body.Children.Add(header);
        var summary=new DockPanel{Margin=new Thickness(0,5,0,5)};mode=Theme.Button("",app.Cycle,"切换任务栏样式");DockPanel.SetDock(mode,Dock.Right);summary.Children.Add(mode);summary.Children.Add(count);body.Children.Add(summary);
        body.Children.Add(new ScrollViewer{Content=cards,MaxHeight=Math.Min(420,SystemParameters.WorkArea.Height*.55),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var footer=new DockPanel{Margin=new Thickness(0,7,0,0)};
        var exit=Theme.Button("退出",app.Shutdown,"退出无线设备电量");
        exit.Tag="Exit";
        DockPanel.SetDock(exit,Dock.Right);
        footer.Children.Add(exit);
        var switches=Theme.Row();switches.Children.Add(startup);switches.Children.Add(alerts);DockPanel.SetDock(switches,Dock.Right);footer.Children.Add(switches);footer.Children.Add(time);body.Children.Add(footer);
        startup.Click+=(_,_)=>{SettingsStore.Startup=startup.IsChecked==true;startup.IsChecked=SettingsStore.Startup;};
        alerts.Click+=(_,_)=>{app.Options.Alerts=alerts.IsChecked==true;app.Apply();};
        Content=new Border{Background=Theme.Brush("#E8181A20"),BorderBrush=Theme.Brush("#28FFFFFF"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(15),Child=body};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape && Keyboard.FocusedElement is not TextBox){app.Dismiss();e.Handled=true;}};
    }
    public void Render(DeviceBatteryInfo[] devices,bool scanning)
    {
        if(cards.IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBox) return;
        cards.Children.Clear();
        startup.IsChecked=SettingsStore.Startup; alerts.IsChecked=app.Options.Alerts;
        mode.Content=app.Options.Mode switch {DisplayMode.Rings=>"环形",DisplayMode.RingPercent=>"数值",_=>"柱状"};
        count.Text=scanning?"正在扫描…":$"{devices.Length} 台设备在线";
        time.Text=scanning?"读取中…":$"{DateTime.Now:HH:mm:ss} 刷新";
        if(devices.Length==0) cards.Children.Add(Theme.Card(Theme.Label(scanning?"正在读取设备电量…":"未发现无线设备",14,Theme.Muted)));
        foreach(var d in devices) AddDevice(d);
    }
    void AddDevice(DeviceBatteryInfo d)
    {
        var body=new StackPanel();var row=new DockPanel();
        var ring=new BatteryRingControl(d,38){Margin=new Thickness(0,0,10,0)};DockPanel.SetDock(ring,Dock.Left);row.Children.Add(ring);
        var detail=Theme.Button(expanded.Contains(d.Id)?"⌃":"⌄",()=>{if(!expanded.Remove(d.Id))expanded.Add(d.Id);app.Render();},"技术详情");
        DockPanel.SetDock(detail,Dock.Right);row.Children.Add(detail);
        var level=Theme.Label(Theme.Percent(d),18,Theme.Battery(d.BatteryPercent));level.Margin=new Thickness(4);level.FontWeight=FontWeights.SemiBold;DockPanel.SetDock(level,Dock.Right);row.Children.Add(level);
        var middle=new StackPanel();var name=Theme.Label(d.Name,14);name.TextTrimming=TextTrimming.CharacterEllipsis;name.FontWeight=FontWeights.SemiBold;name.ToolTip="双击重命名";
        var edit=new TextBox{Text=d.Name,Visibility=Visibility.Collapsed};
        void Finish(bool save)
        {
            if(edit.Visibility!=Visibility.Visible)return;
            edit.Visibility=Visibility.Collapsed;name.Visibility=Visibility.Visible;
            if(save){string alias=edit.Text.Trim();if(alias=="")app.Options.Aliases.Remove(d.Id);else app.Options.Aliases[d.Id]=alias;Dispatcher.BeginInvoke(new Action(app.Apply));}
        }
        name.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2){app.Pin();edit.Text=name.Text;name.Visibility=Visibility.Collapsed;edit.Visibility=Visibility.Visible;edit.Focus();edit.SelectAll();}};
        edit.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Enter or Key.Escape){e.Handled=true;Finish(e.Key==Key.Enter);}};
        edit.LostKeyboardFocus+=(_,_)=>Finish(true);
        middle.Children.Add(name);middle.Children.Add(edit);
        var badges=Theme.Row();badges.Margin=new Thickness(0,3,0,1);
        string connection=d.Protocol.StartsWith("HID++")?"2.4G · HID++":d.Connection;
        badges.Children.Add(new Border{Child=Theme.Label(connection,10,Theme.Battery(100)),Background=Theme.Brush("#23413C"),CornerRadius=new CornerRadius(4),Padding=new Thickness(5,1,5,1),Margin=new Thickness(0,0,5,0)});
        string state=d.State.Contains("待适配")?"协议待适配":d.State is "充电中" or DeviceBatteryInfo.Sleeping?d.State:d.BatteryPercent<=app.Options.Threshold?"低电量":d.State;
        badges.Children.Add(Theme.Label(state,11,Theme.Muted));middle.Children.Add(badges);row.Children.Add(middle);body.Children.Add(row);
        if(expanded.Contains(d.Id))
        {
            var info=Theme.Label($"{d.Hardware}   {d.Protocol}\n{(d.Millivolts is int mv?mv+" mV   ":"")}{d.Updated:HH:mm:ss} 更新",12,Theme.Muted);
            info.Margin=new Thickness(0,8,0,0);body.Children.Add(info);
        }
        body.Children.Add(new ProgressBar{Maximum=100,Value=d.BatteryPercent??0,Height=3,Margin=new Thickness(0,8,0,0),Foreground=Theme.Battery(d.BatteryPercent),Background=Theme.Line,BorderThickness=new Thickness(0)});
        cards.Children.Add(Theme.Card(body));
    }
}
