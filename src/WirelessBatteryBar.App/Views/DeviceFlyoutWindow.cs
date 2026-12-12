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
    bool editing;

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
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)editing=false;};
    }

    public void Render(DeviceBatteryInfo[] devices,bool scanning,int hidden)
    {
        if(editing || (list.IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBox))return;
        Width=440;
        var body=new StackPanel();
        int online=devices.Count(d=>d.State!=DeviceBatteryInfo.Sleeping && d.State!="子设备未返回电量");
        string stats=scanning?"正在扫描…":online==devices.Length?$"{online} 台在线":$"{online}/{devices.Length} 台在线";
        var header=new DockPanel();
        var actions=Theme.Row();
        actions.Children.Add(Theme.Button("刷新",()=>_=app.Refresh(true)));
        actions.Children.Add(Theme.Button("诊断",app.Diagnostics));
        actions.Children.Add(Theme.Button("设置",app.Settings));
        Theme.DockChild(header,actions,Dock.Right);
        var summary=new StackPanel();
        summary.Children.Add(Theme.Heading("WirelessBatteryBar",20));
        var latest=devices.Length==0?"":$"   ·   最近读数 {devices.Max(d=>d.Updated):HH:mm:ss}";
        summary.Children.Add(Theme.Label(stats+latest,12,Theme.Muted));
        header.Children.Add(summary);
        body.Children.Add(header);
        body.Children.Add(ModeSelector());
        body.Children.Add(Theme.Hint(app.Options,devices.Length));
        list.MaxHeight=preview?600:Math.Clamp(SystemParameters.WorkArea.Height-280,96,460);
        list.Margin=new Thickness(0,5,0,0);
        var cards=new StackPanel();
        if(devices.Length==0)
            cards.Children.Add(Theme.Card(Theme.Label(scanning?"正在读取设备电量…":hidden>0?"所有设备均已隐藏，可在设备显示管理中恢复。":"未发现无线设备",13,Theme.Muted)));
        foreach(var device in devices)cards.Children.Add(DeviceCard(device));
        // Keep the scroll position across scans and mode changes.
        if(list.Parent is Panel previous)previous.Children.Remove(list);
        list.Content=cards;
        body.Children.Add(list);
        body.Children.Add(Footer(hidden));
        Content=new Border
        {
            Background=Theme.Brush("#E8181A20"),
            BorderBrush=Theme.Brush("#28FFFFFF"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(13),Padding=new Thickness(16),Child=body
        };
    }

    UIElement ModeSelector()
    {
        var segments=new UniformGrid{Columns=4};
        (DisplayMode Mode,string Label)[] choices=
        [
            (DisplayMode.NestedRings,"多环"), (DisplayMode.Rings,"独立"),
            (DisplayMode.RingPercent,"数值"), (DisplayMode.Bars,"柱状")
        ];
        foreach(var choice in choices)
        {
            var segment=new RadioButton
            {
                Content=choice.Label, ToolTip=Theme.ModeName(choice.Mode),
                Style=(Style)app.FindResource("ModeSegment"),
                IsChecked=app.Options.Mode==choice.Mode
            };
            segment.Checked+=(_,_)=>
            {
                if(app.Options.Mode==choice.Mode)return;
                app.Options.Mode=choice.Mode;
                app.Apply();
            };
            segments.Children.Add(segment);
        }
        return new Border{Background=Theme.Brush("#101216"),CornerRadius=new CornerRadius(18),
            Padding=new Thickness(3),Margin=new Thickness(0,12,0,1),Child=segments};
    }

    UIElement Footer(int hidden)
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
        footer.Children.Add(manage);
        return footer;
    }

    Border DeviceCard(DeviceBatteryInfo d)
    {
        var body=new StackPanel();
        var row=new DockPanel();
        var ring=new BatteryRingControl(d,38){Margin=new Thickness(0,0,11,0),VerticalAlignment=VerticalAlignment.Center};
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
        var level=Theme.Heading(Theme.Percent(d),19,Theme.Battery(d.BatteryPercent));
        var middle=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var name=EditableName(d);
        string connection=d.Protocol.StartsWith("HID++")?$"{d.Connection} · HID++":d.Connection;
        string state=d.State.Contains("待适配")?"协议待适配":d.State is "充电中" or DeviceBatteryInfo.Sleeping?d.State:
            d.BatteryPercent<=app.Options.Threshold?"低电量":d.State;
        Theme.DockChild(row,level,Dock.Right);
        middle.Children.Add(name);
        var badges=Theme.Row();
        badges.Margin=new Thickness(0,4,0,0);
        badges.Children.Add(Theme.Chip(connection,Theme.Battery(100),"#23413C"));
        badges.Children.Add(Theme.Label("   "+state,11,Theme.Muted));
        middle.Children.Add(badges);
        row.Children.Add(middle);
        body.Children.Add(row);
        if(expanded.Contains(d.Id))
        {
            var info=Theme.Label($"{d.Hardware}   {d.Protocol}\n{(d.Millivolts is int mv?mv+" mV   ":"")}{d.Updated:MM-dd HH:mm:ss} 更新",12,Theme.Muted);
            info.TextWrapping=TextWrapping.Wrap;
            info.Margin=new Thickness(0,8,0,0);
            body.Children.Add(info);
        }
        double value=d.BatteryPercent??0;
        var track=new Grid{Height=3,Margin=new Thickness(0,10,0,0),Background=Theme.Line};
        track.ColumnDefinitions.Add(new(){Width=new GridLength(value,GridUnitType.Star)});
        track.ColumnDefinitions.Add(new(){Width=new GridLength(100-value,GridUnitType.Star)});
        track.Children.Add(new Border{Background=Theme.Battery(d.BatteryPercent),CornerRadius=new CornerRadius(2)});
        body.Children.Add(track);
        return Theme.Card(body);
    }

    StackPanel EditableName(DeviceBatteryInfo d)
    {
        var field=new StackPanel();
        var viewRow=new DockPanel();
        bool hasAlias=app.Options.Aliases.ContainsKey(d.Id);
        var renameBtn=new Button
        {
            Content="✎",ToolTip="重命名设备",FontSize=12,
            Foreground=Theme.Muted,Background=Brushes.Transparent,
            BorderThickness=new Thickness(0),Padding=new Thickness(5,1,5,1),
            Margin=new Thickness(4,0,0,0),MinHeight=20,VerticalAlignment=VerticalAlignment.Center
        };
        Theme.DockChild(viewRow,renameBtn,Dock.Right);
        var name=Theme.Heading(d.Name,14);
        name.TextWrapping=TextWrapping.Wrap;
        name.ToolTip="双击或点右侧按钮重命名";
        viewRow.Children.Add(name);

        var editRow=new DockPanel{Visibility=Visibility.Collapsed};
        var edit=new TextBox{Text=d.Name,FontSize=13,Padding=new Thickness(6,2,6,2),VerticalContentAlignment=VerticalAlignment.Center};
        var editActions=Theme.Row();
        var saveBtn=new Button{Content="保存",FontSize=11,Padding=new Thickness(7,2,7,2),Margin=new Thickness(4,0,0,0),MinHeight=24,Background=Theme.Brush("#246257")};
        var cancelBtn=new Button{Content="取消",FontSize=11,Padding=new Thickness(7,2,7,2),Margin=new Thickness(4,0,0,0),MinHeight=24};
        editActions.Children.Add(saveBtn);
        if(hasAlias)
        {
            var resetBtn=new Button{Content="默认",ToolTip="恢复设备原始名称",FontSize=11,Padding=new Thickness(6,2,6,2),Margin=new Thickness(4,0,0,0),MinHeight=24};
            resetBtn.Click+=(_,_)=>Finish(true,clear:true);
            editActions.Children.Add(resetBtn);
        }
        editActions.Children.Add(cancelBtn);
        Theme.DockChild(editRow,editActions,Dock.Right);
        editRow.Children.Add(edit);

        void StartEdit()
        {
            if(preview)return;
            editing=true;
            app.Pin();
            viewRow.Visibility=Visibility.Collapsed;
            editRow.Visibility=Visibility.Visible;
            edit.Text=d.Name;
            edit.Focus();
            edit.SelectAll();
        }
        void Finish(bool save,bool clear=false)
        {
            if(editRow.Visibility!=Visibility.Visible)return;
            editing=false;
            editRow.Visibility=Visibility.Collapsed;
            viewRow.Visibility=Visibility.Visible;
            if(save)
            {
                string alias=clear?"":edit.Text.Trim();
                if(alias=="")app.Options.Aliases.Remove(d.Id);
                else app.Options.Aliases[d.Id]=alias;
                Dispatcher.BeginInvoke(new Action(app.Apply));
            }
            else Dispatcher.BeginInvoke(new Action(app.Render));
        }
        renameBtn.Click+=(_,_)=>StartEdit();
        name.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)StartEdit();};
        saveBtn.Click+=(_,_)=>Finish(true);
        cancelBtn.Click+=(_,_)=>Finish(false);
        edit.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Enter or Key.Escape){e.Handled=true;Finish(e.Key==Key.Enter);}};
        field.Children.Add(viewRow);
        field.Children.Add(editRow);
        return field;
    }
}
