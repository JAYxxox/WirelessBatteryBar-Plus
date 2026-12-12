using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WirelessBatteryBar.Core;

namespace WirelessBatteryBar.App;

internal sealed class SettingsWindow : Window
{
    readonly App app;
    readonly StackPanel rows=new(), manager=new();
    readonly Border page=new();
    readonly Button manage, general;
    readonly ComboBox mode=new();
    readonly CheckBox widget,tray,unknown,alerts,startup,disconnected;
    readonly Border hint=new();
    readonly TextBlock pollHint=Theme.Label("",11,Theme.Muted);
    string? lastManagerKey;
    bool editingName;

    public SettingsWindow(App app)
    {
        this.app=app;
        Title="WirelessBatteryBar · 设置";
        Width=498;
        SizeToContent=SizeToContent.Height;
        MaxHeight=SystemParameters.WorkArea.Height;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=Theme.Brush("#181A20");
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)editingName=false;};
        var s=app.Options;
        var body=new StackPanel{Margin=new Thickness(20)};
        var nav=Theme.Row();
        manage=Theme.Button("设备显示管理",()=>ShowPage(true));
        general=Theme.Button("外观与提醒",()=>ShowPage(false));
        nav.Children.Add(manage);
        nav.Children.Add(general);
        body.Children.Add(nav);
        body.Children.Add(page);
        Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        rows.Children.Add(Theme.Heading("外观与提醒",20));
        Select("任务栏样式",Enum.GetValues<DisplayMode>().Select(Theme.ModeName).ToArray(),(int)s.Mode,i=>s.Mode=(DisplayMode)i,mode);
        rows.Children.Add(hint);
        widget=Check("显示任务栏小组件",v=>{s.Widget=v;if(!v)s.Tray=true;});
        tray=Check("显示系统托盘图标",v=>{s.Tray=v;if(!v)s.Widget=true;});
        Select("非嵌套样式最多显示设备数",Enumerable.Range(1,8).ToArray(),s.Maximum-1,i=>s.Maximum=i+1);
        var offset=Theme.Label($"通知区域间距  {s.Offset} px");
        rows.Children.Add(offset);
        var slider=new Slider{Minimum=-100,Maximum=200,Value=s.Offset,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(4,5,4,10)};
        rows.Children.Add(slider);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        void Flush(){if(timer.IsEnabled){timer.Stop();SettingsStore.Save(s);}}
        timer.Tick+=(_,_)=>Flush();
        Closed+=(_,_)=>Flush();
        slider.ValueChanged+=(_,_)=>
        {
            s.Offset=(int)slider.Value;
            offset.Text=$"通知区域间距  {s.Offset} px";
            app.PreviewOffset();
            timer.Stop();
            timer.Start();
        };
        int[] intervals=AppSettings.PollIntervals, thresholds=[15,20,25];
        string[] intervalLabels=intervals.Select(v=>v==1?"1 秒（实时）":$"{v} 秒").ToArray();
        int clamped=AppSettings.ClampInterval(s.Interval);
        int intervalIndex=Array.IndexOf(intervals,clamped);
        if(intervalIndex<0) intervalIndex=intervals.Select((v,i)=>(diff:Math.Abs(v-clamped),i)).OrderBy(x=>x.diff).First().i;
        Select("轮询间隔",intervalLabels,intervalIndex,i=>s.Interval=intervals[i]);
        pollHint.TextWrapping=TextWrapping.Wrap;
        pollHint.Margin=new Thickness(4,0,4,6);
        rows.Children.Add(pollHint);
        Select("低电量阈值（%）",thresholds,Array.IndexOf(thresholds,s.Threshold),i=>s.Threshold=thresholds[i]);
        alerts=Check("低电量提醒",v=>s.Alerts=v);
        disconnected=Check("显示已配对但未连接的蓝牙设备",v=>s.ShowDisconnectedBluetooth=v);
        unknown=Check("显示协议待适配的接收器",v=>s.Unknown=v);
        startup=Check("开机自启",v=>SettingsStore.Startup=v);

        CheckBox Check(string name,Action<bool> set)
        {
            var check=new CheckBox{Content=name};
            check.Click+=(_,_)=>{set(check.IsChecked==true);app.Apply();};
            rows.Children.Add(check);
            return check;
        }

        void Select<T>(string name,T[] values,int selected,Action<int> set,ComboBox? existing=null)
        {
            var line=new DockPanel{Margin=new Thickness(4,7,4,7)};
            var box=existing??new ComboBox();
            box.ItemsSource=values;
            box.SelectedIndex=selected;
            box.MinWidth=140;
            box.SelectionChanged+=(_,_)=>
            {
                if(box.SelectedIndex<0 || (box==mode && box.SelectedIndex==(int)s.Mode))return;
                set(box.SelectedIndex);
                app.Apply();
            };
            Theme.DockChild(line,box,Dock.Right);
            line.Children.Add(Theme.Label(name));
            rows.Children.Add(line);
        }
    }

    internal void ShowPage(bool devices)
    {
        editingName=false;
        page.Child=devices?manager:rows;
        page.Margin=new Thickness(0,16,0,0);
        manage.Background=devices?Theme.Brush("#246257"):Theme.Surface;
        general.Background=devices?Theme.Surface:Theme.Brush("#246257");
    }

    internal void Render(DeviceBatteryInfo[] all)
    {
        var s=app.Options;
        mode.SelectedIndex=(int)s.Mode;
        widget.IsChecked=s.Widget;
        tray.IsChecked=s.Tray;
        disconnected.IsChecked=s.ShowDisconnectedBluetooth;
        unknown.IsChecked=s.Unknown;
        alerts.IsChecked=s.Alerts;
        startup.IsChecked=SettingsStore.Startup;
        pollHint.Text=AppSettings.ClampInterval(s.Interval)<=5
            ?"已支持设备插拔实时触发；1~5 秒高频轮询会更频繁唤醒无线外设，可能略微增加耗电。"
            :"设备插拔或切线充电会自动实时刷新，无需等待轮询间隔。";
        var visible=s.Visible(all);
        hint.Child=Theme.Hint(s,visible.Length);
        if(editingName)return;
        string managerKey=$"{s.Unknown}:{visible.Length}:{all.Length}|"+
            string.Join("|",all.Select(d=>$"{d.Id}:{d.Name}:{d.BatteryPercent}:{d.State}:{d.Connection}:{visible.Contains(d)}:{s.Aliases.ContainsKey(d.Id)}"));
        if(managerKey==lastManagerKey)return;
        lastManagerKey=managerKey;
        manager.Children.Clear();
        var header=new DockPanel();
        Theme.DockChild(header,Theme.Chip($"显示 {visible.Length} / {all.Length}",Theme.Battery(100),"#214039"),Dock.Right);
        header.Children.Add(Theme.Heading("设备显示管理",20));
        manager.Children.Add(header);
        var description=Theme.Label("选择要在任务栏、托盘和详情中显示的设备。更改自动保存。",12,Theme.Muted);
        description.TextWrapping=TextWrapping.Wrap;
        description.Margin=new Thickness(0,6,0,10);
        manager.Children.Add(description);
        if(all.Length==0)manager.Children.Add(Theme.Card(Theme.Label("尚未发现设备",13,Theme.Muted)));
        foreach(var d in all)
        {
            var line=new DockPanel();
            bool show=visible.Contains(d);
            var toggle=new CheckBox{Content="显示",IsChecked=show};
            toggle.Click+=(_,_)=>
            {
                if(toggle.IsChecked==true)
                {
                    s.HiddenDevices.Remove(d.Id);
                    if(!s.Unknown && d.Protocol=="2.4G 接收器")
                    {
                        // Restoring one receiver must not unhide unrelated receivers.
                        foreach(var other in all.Where(x=>x.Protocol=="2.4G 接收器" && x.Id!=d.Id))
                            s.HiddenDevices.Add(other.Id);
                        s.Unknown=true;
                    }
                }
                else s.HiddenDevices.Add(d.Id);
                app.Apply();
            };
            Theme.DockChild(line,toggle,Dock.Right);
            var level=Theme.Heading(Theme.Percent(d),16,Theme.Battery(d.BatteryPercent));
            level.Margin=new Thickness(8,0,18,0);
            Theme.DockChild(line,level,Dock.Right);
            Theme.DockChild(line,new BatteryRingControl(d,34){Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Center},Dock.Left);
            var info=new StackPanel();
            var nameRow=new DockPanel();
            bool hasAlias=s.Aliases.ContainsKey(d.Id);
            var renameBtn=new Button
            {
                Content="重命名",FontSize=11,Padding=new Thickness(7,2,7,2),
                Margin=new Thickness(6,0,0,0),MinHeight=22,VerticalAlignment=VerticalAlignment.Center
            };
            Theme.DockChild(nameRow,renameBtn,Dock.Right);
            var name=Theme.Heading(d.Name,14);
            name.TextWrapping=TextWrapping.Wrap;
            nameRow.Children.Add(name);

            var editRow=new DockPanel{Visibility=Visibility.Collapsed};
            var editBox=new TextBox{Text=d.Name,FontSize=13,Padding=new Thickness(6,2,6,2),VerticalContentAlignment=VerticalAlignment.Center};
            var editActions=Theme.Row();
            var saveBtn=new Button{Content="保存",FontSize=11,Padding=new Thickness(7,2,7,2),Margin=new Thickness(4,0,0,0),MinHeight=24,Background=Theme.Brush("#246257")};
            var cancelBtn=new Button{Content="取消",FontSize=11,Padding=new Thickness(7,2,7,2),Margin=new Thickness(4,0,0,0),MinHeight=24};
            editActions.Children.Add(saveBtn);
            if(hasAlias)
            {
                var resetBtn=new Button{Content="默认",ToolTip="恢复设备原始名称",FontSize=11,Padding=new Thickness(6,2,6,2),Margin=new Thickness(4,0,0,0),MinHeight=24};
                resetBtn.Click+=(_,_)=>FinishRename(true,clear:true);
                editActions.Children.Add(resetBtn);
            }
            editActions.Children.Add(cancelBtn);
            Theme.DockChild(editRow,editActions,Dock.Right);
            editRow.Children.Add(editBox);

            void FinishRename(bool save,bool clear=false)
            {
                editingName=false;
                editRow.Visibility=Visibility.Collapsed;
                nameRow.Visibility=Visibility.Visible;
                if(save)
                {
                    string alias=clear?"":editBox.Text.Trim();
                    if(alias=="")s.Aliases.Remove(d.Id);
                    else s.Aliases[d.Id]=alias;
                    Dispatcher.BeginInvoke(new Action(app.Apply));
                }
                else Dispatcher.BeginInvoke(new Action(app.Render));
            }
            renameBtn.Click+=(_,_)=>
            {
                editingName=true;
                nameRow.Visibility=Visibility.Collapsed;
                editRow.Visibility=Visibility.Visible;
                editBox.Text=d.Name;
                editBox.Focus();
                editBox.SelectAll();
            };
            saveBtn.Click+=(_,_)=>FinishRename(true);
            cancelBtn.Click+=(_,_)=>FinishRename(false);
            editBox.PreviewKeyDown+=(_,e)=>{if(e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Escape){e.Handled=true;FinishRename(e.Key==System.Windows.Input.Key.Enter);}};

            info.Children.Add(nameRow);
            info.Children.Add(editRow);
            var subtitle=Theme.Label(d.Connection+"   ·   "+(show?d.State:"已隐藏"),12,Theme.Muted);
            subtitle.Margin=new Thickness(0,3,0,0);
            info.Children.Add(subtitle);
            line.Children.Add(info);
            var card=Theme.Card(line);
            if(!show)card.Background=Theme.Brush("#1F222B");
            manager.Children.Add(card);
        }
        manager.Children.Add(Theme.Hint(s,visible.Length));
    }
}
