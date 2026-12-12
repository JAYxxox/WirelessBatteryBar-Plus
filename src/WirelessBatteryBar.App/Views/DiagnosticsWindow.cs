using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;
internal sealed class DiagnosticsWindow : Window
{
    readonly DataGrid grid=new(){IsReadOnly=true,AutoGenerateColumns=false,CanUserAddRows=false,EnableRowVirtualization=true};
    public DiagnosticsWindow(App app)
    {
        Title="WirelessBatteryBar · 诊断";Width=900;Height=490;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Theme.Brush("#181A20");
        var panel=new DockPanel{Margin=new Thickness(14)};
        var head=Theme.Row();head.Children.Add(Theme.Label("设备诊断",19));head.Children.Add(Theme.Button("刷新",()=>_=app.Refresh()));
        var copy=Theme.Button("复制 JSON 规则模板",()=>{
            if(grid.SelectedItem is not Diagnostic {Endpoint:{} e}) return;
            try { Clipboard.SetText(JsonSerializer.Serialize(new[]{HidRule.Template(e)},new JsonSerializerOptions{WriteIndented=true})); }
            catch(System.Runtime.InteropServices.COMException){MessageBox.Show(this,"剪贴板正被占用，请稍后重试。",Title);}
        });
        copy.IsEnabled=false;grid.SelectionChanged+=(_,_)=>copy.IsEnabled=grid.SelectedItem is Diagnostic{Endpoint:not null};head.Children.Add(copy);
        DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);
        foreach(var (title,field) in new[]{("产品","Product"),("VID:PID","Hardware"),("UP:U","Usage"),("In","Input"),("Out","Output"),("Feature","Feature"),("协议","Provider"),("状态","Status")})
            grid.Columns.Add(new DataGridTextColumn{Header=title,Binding=new Binding(field)});
        panel.Children.Add(grid);Content=panel;Render(app.Monitor.Current);
    }
    public void Render(Snapshot s)
    {
        if(ReferenceEquals(grid.ItemsSource,s.Diagnostics)) return;
        var selected=grid.SelectedItem as Diagnostic;
        grid.ItemsSource=s.Diagnostics;
        if(selected!=null) grid.SelectedItem=s.Diagnostics.FirstOrDefault(d=>selected.Endpoint is {} endpoint
            ? d.Endpoint?.Path==endpoint.Path : d.Endpoint==null && d.Product==selected.Product && d.Provider==selected.Provider);
    }
}
