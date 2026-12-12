using System;
using System.Windows;
using System.Windows.Controls;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;
internal sealed class SettingsWindow : Window
{
    readonly StackPanel rows=new(){Margin=new Thickness(20)};
    public SettingsWindow(App app)
    {
        Title="WirelessBatteryBar · 设置";Width=420;SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Theme.Brush("#181A20");
        var s=app.Options;
        rows.Children.Add(Theme.Label("任务栏与提醒",22));
        Select("显示样式",Enum.GetValues<DisplayMode>(),s.Mode,v=>s.Mode=v);
        Check("显示任务栏小组件",s.Widget,v=>{s.Widget=v;if(!v)s.Tray=true;});
        Check("显示系统托盘图标",s.Tray,v=>{s.Tray=v;if(!v)s.Widget=true;});
        Select("最多显示设备数",new[]{1,2,3,4,5,6,7,8},s.Maximum,v=>s.Maximum=v);
        var offset=Theme.Label($"通知区域间距  {s.Offset} px");rows.Children.Add(offset);
        var slider=new Slider{Minimum=-100,Maximum=200,Value=s.Offset,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(4,5,4,10)};rows.Children.Add(slider);
        var saveOffset=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        void Flush(){if(!saveOffset.IsEnabled)return;saveOffset.Stop();SettingsStore.Save(s);}
        saveOffset.Tick+=(_,_)=>Flush();Closed+=(_,_)=>Flush();
        slider.ValueChanged+=(_,_)=>{s.Offset=(int)slider.Value;offset.Text=$"通知区域间距  {s.Offset} px";app.PreviewOffset();saveOffset.Stop();saveOffset.Start();};
        Select("轮询间隔（秒）",new[]{15,30,60,120},s.Interval,v=>s.Interval=v);
        Select("低电量阈值（%）",new[]{15,20,25},s.Threshold,v=>s.Threshold=v);
        Check("低电量提醒",s.Alerts,v=>s.Alerts=v);Check("显示协议待适配的接收器",s.Unknown,v=>s.Unknown=v);
        Check("开机自启",SettingsStore.Startup,v=>SettingsStore.Startup=v);Content=rows;
        void Check(string name,bool value,Action<bool> set)
        {
            var check=new CheckBox{Content=name,IsChecked=value};rows.Children.Add(check);
            check.Click+=(_,_)=>{set(check.IsChecked==true);app.Apply();
                foreach(var item in rows.Children) if(item is CheckBox other){if(Equals(other.Content,"显示任务栏小组件"))other.IsChecked=s.Widget;if(Equals(other.Content,"显示系统托盘图标"))other.IsChecked=s.Tray;if(Equals(other.Content,"开机自启"))other.IsChecked=SettingsStore.Startup;}};
        }
        void Select<T>(string name,T[] values,T selected,Action<T> set)
        {
            var line=new DockPanel{Margin=new Thickness(4,7,4,7)};
            var box=new ComboBox{ItemsSource=values,SelectedItem=selected,MinWidth=120};
            box.SelectionChanged+=(_,_)=>{if(box.SelectedItem is T v){set(v);app.Apply();}};
            DockPanel.SetDock(box,Dock.Right);line.Children.Add(box);line.Children.Add(Theme.Label(name));rows.Children.Add(line);
        }
    }
}
