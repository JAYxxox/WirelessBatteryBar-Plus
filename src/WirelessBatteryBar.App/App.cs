using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using WirelessBatteryBar.Core;

namespace WirelessBatteryBar.App;
internal sealed class App : Application
{
    internal AppSettings Options {get;}
    internal BatteryMonitorService Monitor {get;}=new();
    TaskbarWidgetWindow widget=null!;
    DeviceFlyoutWindow flyout=null!;
    TrayIconRenderer tray=null!;
    DiagnosticsWindow? diagnostics;
    SettingsWindow? settings;
    readonly DispatcherTimer hover=new(),leave=new(),anchor=new(),poll=new();
    readonly HashSet<string> alerted=new();
    DateTimeOffset lastScan;
    bool pinned,busy,exiting;
    internal App(AppSettings? options=null)
    {
        Options=options??SettingsStore.Load();
        Options.Aliases??=new();
        foreach(string file in new[]{"DeviceIcons","Theme"})
            Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri($"/WirelessBatteryBar.App;component/Assets/{file}.xaml",UriKind.Relative)});
        DispatcherUnhandledException+=(_,e)=>
        {
            if(e.Exception is OutOfMemoryException or AccessViolationException) return;
            ReportError(e.Exception);
            e.Handled=true;
        };
    }
    void ReportError(Exception ex)
    {
        System.Diagnostics.Trace.TraceError(ex.ToString());
        if(!exiting && Options.Tray) tray?.ShowError(ex.Message);
    }
    internal void PreviewOffset()=>widget.Align(Options);
    internal void OnTaskbarCreated()
    {
        tray?.Recreate();
        if(!exiting)
        {
            Render();
            widget?.Align(Options);
        }
    }
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);ShutdownMode=ShutdownMode.OnExplicitShutdown;
        widget=new(this);flyout=new(this);tray=new(this);
        flyout.Closing+=(_,args)=>{if(!exiting){args.Cancel=true;Dismiss();}};
        hover.Interval=TimeSpan.FromMilliseconds(220);leave.Interval=TimeSpan.FromMilliseconds(320);
        hover.Tick+=(_,_)=>{hover.Stop();if(widget.IsMouseOver && !pinned)Open(false);};
        leave.Tick+=(_,_)=>{leave.Stop();if(!pinned && !widget.IsMouseOver && !flyout.IsMouseOver)Dismiss();};
        widget.MouseEnter+=(_,_)=>{leave.Stop();hover.Start();};widget.MouseLeave+=(_,_)=>{hover.Stop();leave.Start();};
        widget.MouseLeftButtonDown+=(_,_)=>TogglePin();flyout.MouseEnter+=(_,_)=>leave.Stop();flyout.MouseLeave+=(_,_)=>leave.Start();
        flyout.Deactivated+=(_,_)=>{if(pinned && !widget.IsMouseOver)Dismiss();};
        flyout.SizeChanged+=(_,_)=>{if(flyout.IsVisible)TaskbarInterop.PlaceFlyout(flyout,widget);};
        anchor.Interval=TimeSpan.FromMilliseconds(120);
        anchor.Tick+=(_,_)=>{
            widget.Align(Options);
            if(flyout.IsVisible)
            {
                if(TaskbarInterop.Bounds(out _,out _,out var full) && full) Dismiss();
                else TaskbarInterop.PlaceFlyout(flyout,widget);
            }
        };
        poll.Tick+=(_,_)=>_=Refresh();
        Options.Maximum=Math.Clamp(Options.Maximum,1,8);
        if(!Options.Tray && !Options.Widget) Options.Tray=true;
        poll.Interval=TimeSpan.FromSeconds(Math.Clamp(Options.Interval,15,120));
        Render();widget.Align(Options);anchor.Start();poll.Start();_=Refresh();
    }
    internal void Apply()
    {
        SettingsStore.Save(Options);
        poll.Interval=TimeSpan.FromSeconds(Math.Clamp(Options.Interval,15,120));
        Render();widget.Align(Options);
    }
    internal void Render()=>Render(Monitor.Current.Devices);
    void Render(DeviceBatteryInfo[] readings)
    {
        if(widget is null || flyout is null || tray is null) return;
        var all=readings
            .Select(d=>Options.Aliases.TryGetValue(d.Id,out var alias)?d with {Name=alias}:d).ToArray();
        var devices=Options.Visible(all);
        settings?.Render(all);
        widget.Render(devices,Options);flyout.Render(devices,busy,all.Length-devices.Length);tray.Render(devices,Options.Tray);
        diagnostics?.Render(Monitor.Current);
    }
    internal async Task Refresh()
    {
        if(busy || exiting)return;
        busy=true;
        try
        {
            var preview=Monitor.Current.Devices.ToList();
            var progress=new Progress<DeviceBatteryInfo>(reading=>
            {
                if(exiting || !busy || !flyout.IsVisible)return;
                // Keep each device on its ring while a partial HID++ reading arrives.
                int slot=preview.FindIndex(d=>d.Id==reading.Id || (d.Protocol=="HID++ 接收器" &&
                    reading.Id.StartsWith(d.Id+"/",StringComparison.Ordinal)));
                if(slot>=0)preview[slot]=reading;
                else preview.Add(reading);
                Render(preview.ToArray());
            });
            var snapshot=await Monitor.ScanAsync(progress);
            lastScan=DateTimeOffset.UtcNow;
            if(exiting)return;
            foreach(var d in snapshot.Devices)
            {
                if(d.State==DeviceBatteryInfo.Sleeping)continue;
                if(d.State is "充电中" or "已充满" || d.BatteryPercent>Options.Threshold){alerted.Remove(d.Id);continue;}
                if(Options.Alerts && Options.Tray && d.BatteryPercent.HasValue && alerted.Add(d.Id))tray.Notify(d);
            }
        }
        catch(Exception ex) { ReportError(ex); }
        finally {busy=false;if(!exiting)Render();}
    }
    internal void Pin(){pinned=true;flyout.Activate();}
    void Open(bool pin)
    {
        hover.Stop();leave.Stop();
        flyout.ShowActivated=pin;
        if(!flyout.IsVisible)flyout.Show();
        flyout.UpdateLayout();TaskbarInterop.PlaceFlyout(flyout,widget);
        if(pin)Pin();
        if(DateTimeOffset.UtcNow-lastScan>TimeSpan.FromSeconds(5) ||
            Monitor.Current.Devices.Any(d=>d.BatteryPercent==null || d.State==DeviceBatteryInfo.Sleeping))
            _=Refresh();
    }
    internal void TogglePin(){if(pinned)Dismiss();else Open(true);}
    internal void Dismiss(){pinned=false;hover.Stop();leave.Stop();flyout.Hide();widget?.CloseContextMenu();}
    internal void Cycle(){Options.CycleMode();Apply();}
    internal void Diagnostics()
    {
        Dismiss();if(diagnostics==null){diagnostics=new(this);diagnostics.Closed+=(_,_)=>diagnostics=null;}
        diagnostics.Show();diagnostics.Activate();
    }
    internal void ShowDetails()=>Open(true);
    internal void Manage()=>ShowSettings(true);
    internal void Settings()=>ShowSettings(false);
    void ShowSettings(bool manage)
    {
        Dismiss();if(settings==null){settings=new(this);settings.Closed+=(_,_)=>settings=null;}
        settings.ShowPage(manage);Render();
        settings.Show();settings.Activate();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        exiting=true;poll.Stop();anchor.Stop();hover.Stop();leave.Stop();widget?.CloseContextMenu();tray?.Dispose();base.OnExit(e);
    }
}
