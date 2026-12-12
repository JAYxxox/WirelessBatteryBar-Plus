using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;

internal static class Theme
{
    public static SolidColorBrush Brush(string hex)
    {
        var brush=(SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();return brush;
    }
    public static readonly Brush Text=Brush("#F3F5F7"), Muted=Brush("#AAB2C1"), Surface=Brush("#242932"), Line=Brush("#39404C");
    public static string BatteryHex(int p)=>p switch {<=20=>"#FF847D",<=50=>"#F4C26C",_=>"#75DCC2"};
    public static Brush Battery(int? p)=>p.HasValue?Brush(BatteryHex(p.Value)):Muted;
    public static TextBlock Label(string text,double size=13,Brush? color=null)=>new(){Text=text,FontSize=size,Foreground=color??Text,VerticalAlignment=VerticalAlignment.Center};
    public static Button Button(string text,Action click,string? tip=null)
    {
        var b=new Button{Content=text,ToolTip=tip,Padding=new Thickness(9,4,9,4),Margin=new Thickness(2),MinHeight=28};
        b.Click+=(_,_)=>click();return b;
    }
    public static string Percent(DeviceBatteryInfo d)=>d.BatteryPercent is int p?(d.IsApproximate?"≈":"")+p+"%":"—";
    public static Border Card(UIElement child,int pad=12)=>new(){Child=child,Padding=new Thickness(pad),CornerRadius=new CornerRadius(9),Background=Surface,Margin=new Thickness(0,3,0,3)};
    public static StackPanel Row()=>new(){Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
}
