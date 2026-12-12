using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using WirelessBatteryBar.Core;

namespace WirelessBatteryBar.App;

internal sealed class DeviceFlyoutWindow : Window
{
    readonly App app;
    readonly HashSet<string> expanded=new();
    readonly ScrollViewer list=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    readonly bool preview;
    bool Aurora=>app.Options.UiTheme==FrontendStyle.Aurora;

    public DeviceFlyoutWindow(App app,bool preview=false)
    {
        this.app=app;
        this.preview=preview;
        Title="无线设备电量";
        SizeToContent=SizeToContent.Height;
        ShowInTaskbar=false;
        ShowActivated=false;
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;
        Background=Brushes.Transparent;
        Topmost=true;
        PreviewKeyDown+=(_,e)=>
        {
            if(e.Key==Key.Escape && Keyboard.FocusedElement is not TextBox){app.Dismiss();e.Handled=true;}
        };
    }

    public void Render(DeviceBatteryInfo[] devices,bool scanning,int hidden)
    {
        if(list.IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBox)return;
        Width=Aurora?498:440;
        var body=new StackPanel();
        int online=devices.Count(d=>d.State!=DeviceBatteryInfo.Sleeping && d.State!="子设备未返回电量");
        string stats=scanning?"正在扫描…":online==devices.Length?$"{online} 台在线":$"{online}/{devices.Length} 台在线";
        if(Aurora)body.Children.Add(Hero(devices,stats));
        else
        {
            var header=new DockPanel();
            var actions=Theme.Row();
            actions.Children.Add(Theme.Button("刷新",()=>_=app.Refresh()));
            actions.Children.Add(Theme.Button("诊断",app.Diagnostics));
            actions.Children.Add(Theme.Button("设置",app.Settings));
            Theme.DockChild(header,actions,Dock.Right);
            header.Children.Add(Theme.Heading("WirelessBatteryBar",20));
            body.Children.Add(header);
            var summary=new DockPanel{Margin=new Thickness(0,7,0,1)};
            Theme.DockChild(summary,Theme.Button(Theme.ModeName(app.Options.Mode)+"  ›",app.Cycle,"切换任务栏样式"),Dock.Right);
            var latest=devices.Length==0?"":$"   ·   最近读数 {devices.Max(d=>d.Updated):HH:mm:ss}";
            summary.Children.Add(Theme.Label(stats+latest,12,Theme.Muted));
            body.Children.Add(summary);
        }
        body.Children.Add(Theme.Hint(app.Options,devices.Length));
        list.MaxHeight=preview?600:Math.Clamp(SystemParameters.WorkArea.Height-(Aurora?340:250),96,460);
        list.Margin=new Thickness(Aurora?-4:0,5,Aurora?-4:0,0);
        Panel cards=Aurora && devices.Length>1?new UniformGrid{Columns=2}:new StackPanel();
        if(devices.Length==0)
            cards.Children.Add(Theme.Card(Theme.Label(scanning?"正在读取设备电量…":hidden>0?"所有设备均已隐藏，可在设备显示管理中恢复。":"未发现无线设备",13,Theme.Muted)));
        for(int i=0;i<devices.Length;i++)cards.Children.Add(DeviceCard(devices[i],i));
        // Reuse the scrolling viewport when the theme or readings change.
        if(list.Parent is Panel previous)previous.Children.Remove(list);
        list.Content=cards;
        body.Children.Add(list);
        body.Children.Add(Footer(hidden,devices));
        Content=new Border
        {
            Background=Aurora?Theme.Gradient("#FC14263A","#FC111023",65):Theme.Brush("#E8181A20"),
            BorderBrush=Theme.Brush(Aurora?"#536889AD":"#28FFFFFF"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(Aurora?22:13),Padding=new Thickness(Aurora?18:16),Child=body
        };
    }

    UIElement Hero(DeviceBatteryInfo[] devices,string stats)
    {
        var panel=new StackPanel();
        var hero=new DockPanel();
        var dial=new Grid{Width=122,Height=122,Margin=new Thickness(0,0,22,0)};
        dial.Children.Add(new NestedRingsControl(devices,122,true));
        dial.Children.Add(new System.Windows.Shapes.Path
        {
            Data=(Geometry)app.FindResource("Bolt"),Fill=Theme.Brush("#B6FFF2"),
            Stretch=Stretch.Uniform,Width=14,Height=18,IsHitTestVisible=false,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center
        });
        Theme.DockChild(hero,dial,Dock.Left);
        var controls=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var header=new DockPanel();
        Theme.DockChild(header,Theme.Chip(stats,Theme.Accent(0,100),"#214443"),Dock.Right);
        header.Children.Add(Theme.Heading("星环仪表盘",23));
        controls.Children.Add(header);
        var segmented=new UniformGrid{Columns=4};
        (DisplayMode Mode,string Text)[] modes=[(DisplayMode.NestedRings,"多环"),(DisplayMode.Rings,"独立"),(DisplayMode.RingPercent,"数值"),(DisplayMode.Bars,"柱状")];
        foreach(var item in modes)
        {
            var button=Theme.Button(item.Text,()=>{app.Options.Mode=item.Mode;app.Apply();},Theme.ModeName(item.Mode));
            bool active=app.Options.Mode==item.Mode;
            button.Background=active?Theme.Brush("#305379"):Brushes.Transparent;
            button.Foreground=active?Theme.Text:Theme.Brush("#B0BFD9");
            segmented.Children.Add(button);
        }
        controls.Children.Add(new Border{Background=Theme.Brush("#99101627"),CornerRadius=new CornerRadius(9),
            Padding=new Thickness(2),Child=segmented,Margin=new Thickness(0,10,0,6)});
        var actions=new UniformGrid{Columns=4};
        actions.Children.Add(Theme.Button("刷新",()=>_=app.Refresh()));
        actions.Children.Add(Theme.Button("管理",app.Manage,"设备显示管理"));
        actions.Children.Add(Theme.Button("诊断",app.Diagnostics));
        actions.Children.Add(Theme.Button("设置",app.Settings));
        controls.Children.Add(actions);
        hero.Children.Add(controls);
        panel.Children.Add(hero);
        if(devices.Length>0)
        {
            var legend=new DockPanel{Margin=new Thickness(0,13,0,1)};
            var order=Theme.Label("外 → 内",11,Theme.Muted);
            order.Margin=new Thickness(0,0,10,0);
            Theme.DockChild(legend,order,Dock.Left);
            int count=Math.Min(devices.Length,AppSettings.RingLimit);
            if(devices.Length>count)Theme.DockChild(legend,Theme.Label("+"+(devices.Length-count),12),Dock.Right);
            var items=new UniformGrid{Columns=count};
            for(int i=0;i<count;i++)
            {
                var d=devices[i];
                string kind=d.Category switch
                {
                    DeviceCategory.Keyboard=>"键盘",DeviceCategory.Mouse=>"鼠标",DeviceCategory.Headset=>"耳机",
                    DeviceCategory.Earbuds=>"耳塞",DeviceCategory.Gamepad=>"手柄",_=>"设备"
                };
                var label=Theme.Heading($"●  {kind} {Theme.Percent(d)}",11,Theme.Accent(i,d.BatteryPercent));
                label.ToolTip=d.Name;
                label.HorizontalAlignment=HorizontalAlignment.Center;
                items.Children.Add(label);
            }
            legend.Children.Add(items);
            panel.Children.Add(legend);
        }
        return panel;
    }

    UIElement Footer(int hidden,DeviceBatteryInfo[] devices)
    {
        var footer=new DockPanel{Margin=new Thickness(0,10,0,0)};
        var exit=Theme.Button("退出",app.Shutdown,"退出无线设备电量");
        exit.Tag="Exit";
        exit.Foreground=Theme.Brush("#FFB0B6");
        exit.Background=Theme.Brush("#392831");
        Theme.DockChild(footer,exit,Dock.Right);
        var switches=Theme.Row();
        var startup=new CheckBox{Content="开机自启",IsChecked=!preview && SettingsStore.Startup};
        var alerts=new CheckBox{Content="低电量提醒",IsChecked=app.Options.Alerts};
        startup.Click+=(_,_)=>{SettingsStore.Startup=startup.IsChecked==true;startup.IsChecked=SettingsStore.Startup;};
        alerts.Click+=(_,_)=>{app.Options.Alerts=alerts.IsChecked==true;app.Apply();};
        switches.Children.Add(startup);
        switches.Children.Add(alerts);
        Theme.DockChild(footer,switches,Dock.Right);
        var manage=Theme.Button(hidden>0?$"已隐藏 {hidden} 台 · 管理":"设备显示管理",app.Manage);
        manage.Background=Brushes.Transparent;
        manage.Foreground=Theme.Brush("#92D6F8");
        manage.HorizontalAlignment=HorizontalAlignment.Left;
        manage.Padding=new Thickness(2,4,2,4);
        if(Aurora && hidden==0 && devices.Length>0)
            footer.Children.Add(Theme.Label($"最近读数  {devices.Max(d=>d.Updated):HH:mm:ss}",12,Theme.Muted));
        else footer.Children.Add(manage);
        return footer;
    }

    Border DeviceCard(DeviceBatteryInfo d,int index)
    {
        var body=new StackPanel();
        var row=new DockPanel();
        var tint=Aurora?Theme.Accent(index,d.BatteryPercent):null;
        var ring=new BatteryRingControl(d,Aurora?49:38,accent:tint){Margin=new Thickness(0,0,11,0),VerticalAlignment=VerticalAlignment.Center};
        Theme.DockChild(row,ring,Dock.Left);
        var detail=Theme.Button("",()=>
        {
            if(!expanded.Remove(d.Id))expanded.Add(d.Id);
            app.Render();
        },"技术详情");
        detail.Content=new System.Windows.Shapes.Path
        {
            Data=Geometry.Parse(expanded.Contains(d.Id)?"M0,5 L5,0 10,5":"M0,0 L5,5 10,0"),
            Stroke=Theme.Muted,StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,Margin=new Thickness(3)
        };
        detail.Background=Brushes.Transparent;
        detail.Padding=new Thickness(4,0,4,0);
        detail.VerticalAlignment=VerticalAlignment.Center;
        Theme.DockChild(row,detail,Dock.Right);
        var level=Theme.Heading(Theme.Percent(d),Aurora?28:19,tint??Theme.Battery(d.BatteryPercent));
        var middle=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var name=EditableName(d);
        string connection=d.Protocol.StartsWith("HID++")?"2.4G · HID++":d.Connection;
        string state=d.State.Contains("待适配")?"协议待适配":d.State is "充电中" or DeviceBatteryInfo.Sleeping?d.State:
            d.BatteryPercent<=app.Options.Threshold?"低电量":d.State;
        if(Aurora)
        {
            middle.Children.Add(level);
            middle.Children.Add(Theme.Label(state,11,Theme.Muted));
            row.Children.Add(middle);
            body.Children.Add(row);
            name.Margin=new Thickness(0,10,0,6);
            body.Children.Add(name);
            var bottom=new DockPanel();
            Theme.DockChild(bottom,Theme.Chip(connection,Theme.Brush("#C3D1E7"),"#22A6C4FE"),Dock.Left);
            var hide=Theme.Button("隐藏",()=>{app.Options.HiddenDevices.Add(d.Id);app.Apply();},"从显示列表隐藏，可在管理中恢复");
            hide.Background=Brushes.Transparent;
            hide.Foreground=Theme.Muted;
            hide.Padding=new Thickness(4,1,4,1);
            hide.MinHeight=20;
            hide.HorizontalAlignment=HorizontalAlignment.Right;
            bottom.Children.Add(hide);
            body.Children.Add(bottom);
        }
        else
        {
            Theme.DockChild(row,level,Dock.Right);
            middle.Children.Add(name);
            var badges=Theme.Row();
            badges.Margin=new Thickness(0,4,0,0);
            badges.Children.Add(Theme.Chip(connection,Theme.Battery(100),"#23413C"));
            badges.Children.Add(Theme.Label("   "+state,11,Theme.Muted));
            middle.Children.Add(badges);
            row.Children.Add(middle);
            body.Children.Add(row);
        }
        if(expanded.Contains(d.Id))
        {
            var info=Theme.Label($"{d.Hardware}   {d.Protocol}\n{(d.Millivolts is int mv?mv+" mV   ":"")}{d.Updated:MM-dd HH:mm:ss} 更新",12,Theme.Muted);
            info.TextWrapping=TextWrapping.Wrap;
            info.Margin=new Thickness(0,8,0,0);
            body.Children.Add(info);
        }
        if(!Aurora)
        {
            double value=d.BatteryPercent??0;
            var track=new Grid{Height=3,Margin=new Thickness(0,10,0,0),Background=Theme.Line};
            track.ColumnDefinitions.Add(new(){Width=new GridLength(value,GridUnitType.Star)});
            track.ColumnDefinitions.Add(new(){Width=new GridLength(100-value,GridUnitType.Star)});
            track.Children.Add(new Border{Background=Theme.Battery(d.BatteryPercent),CornerRadius=new CornerRadius(2)});
            body.Children.Add(track);
            return Theme.Card(body);
        }
        var card=Theme.Card(body,14);
        card.CornerRadius=new CornerRadius(15);
        card.Margin=new Thickness(4);
        card.BorderBrush=Theme.Brush("#30"+Theme.RingHex(index,d.BatteryPercent)[1..]);
        card.BorderThickness=new Thickness(1);
        card.Background=Theme.Gradient("#22"+Theme.RingHex(index,d.BatteryPercent)[1..],"#BB1B2135");
        return card;
    }

    StackPanel EditableName(DeviceBatteryInfo d)
    {
        var field=new StackPanel();
        var name=Theme.Heading(d.Name,14);
        name.TextWrapping=TextWrapping.Wrap;
        name.ToolTip="双击重命名";
        var edit=new TextBox{Text=d.Name,Visibility=Visibility.Collapsed};
        void Finish(bool save)
        {
            if(edit.Visibility!=Visibility.Visible)return;
            edit.Visibility=Visibility.Collapsed;
            name.Visibility=Visibility.Visible;
            if(save)
            {
                string alias=edit.Text.Trim();
                if(alias=="")app.Options.Aliases.Remove(d.Id);
                else app.Options.Aliases[d.Id]=alias;
                Dispatcher.BeginInvoke(new Action(app.Apply));
            }
            else Dispatcher.BeginInvoke(new Action(app.Render));
        }
        name.MouseLeftButtonDown+=(_,e)=>
        {
            if(e.ClickCount!=2)return;
            app.Pin();
            name.Visibility=Visibility.Collapsed;
            edit.Visibility=Visibility.Visible;
            edit.Focus();
            edit.SelectAll();
        };
        edit.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Enter or Key.Escape){e.Handled=true;Finish(e.Key==Key.Enter);}};
        edit.LostKeyboardFocus+=(_,_)=>Finish(true);
        field.Children.Add(name);
        field.Children.Add(edit);
        return field;
    }
}
