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
    static readonly string[] Palette = ["#55E5C1","#75B5FF","#FFC06E","#BA99FF"];
    public static string RingHex(int index,int? percent) => percent switch
    {
        null => "#8491A8", <=20 => "#FF7F89", _ => Palette[index%Palette.Length]
    };
    public static SolidColorBrush Accent(int index,int? percent) => Brush(RingHex(index,percent));
    public static LinearGradientBrush Gradient(string from,string to,double angle=45) =>
        new(Brush(from).Color,Brush(to).Color,angle);
    public static Brush Battery(int? p)=>p.HasValue?Brush(BatteryHex(p.Value)):Muted;
    public static TextBlock Label(string text,double size=13,Brush? color=null)=>new(){Text=text,FontSize=size,Foreground=color??Text,VerticalAlignment=VerticalAlignment.Center};
    public static Button Button(string text,Action click,string? tip=null)
    {
        var b=new Button{Content=text,ToolTip=tip,Padding=new Thickness(9,4,9,4),Margin=new Thickness(2),MinHeight=28};
        b.Click+=(_,_)=>click();return b;
    }
    public static string Percent(DeviceBatteryInfo d)=>d.BatteryPercent is int p?(d.IsApproximate?"≈":"")+p+"%":"—";
    public static Border Card(UIElement child,int pad=12)=>new(){Child=child,Padding=new Thickness(pad),CornerRadius=new CornerRadius(9),Background=Surface,Margin=new Thickness(0,3,0,3)};
    public static TextBlock Heading(string text,double size=16,Brush? color=null)
    {
        var label=Label(text,size,color);
        label.FontWeight=FontWeights.SemiBold;
        return label;
    }

    public static Border Chip(string caption,Brush ink,string fill)
        => new(){Child=Label(caption,11,ink),Padding=new Thickness(7,3,7,3),
            VerticalAlignment=VerticalAlignment.Center,Background=Brush(fill),CornerRadius=new CornerRadius(6)};

    public static string ModeName(DisplayMode mode) => mode switch
    {
        DisplayMode.NestedRings=>"多环嵌套", DisplayMode.Rings=>"独立圆环",
        DisplayMode.RingPercent=>"圆环数值", _=>"柱状"
    };

    public static Border Hint(AppSettings options,int count)
    {
        bool warn=options.EmphasizeHint(count);
        var text=Label("提示：多环嵌套样式建议仅保留 3~4 台设备时显示效果最佳\n（可在设备显示列表中勾选保留或隐藏）。",
            12,Brush(warn?"#FFD397":"#B4CADA"));
        text.TextWrapping=TextWrapping.Wrap;
        text.LineHeight=19;
        return new Border{Child=text,CornerRadius=new CornerRadius(8),Padding=new Thickness(12,7,12,7),
            Background=Brush(warn?"#25FFB344":"#1873B8D9"),Margin=new Thickness(0,9,0,5),
            Visibility=options.Mode==DisplayMode.NestedRings?Visibility.Visible:Visibility.Collapsed};
    }

    public static void DockChild(DockPanel parent,UIElement child,Dock side)
    {
        DockPanel.SetDock(child,side);
        parent.Children.Add(child);
    }

    public static StackPanel Row()=>new(){Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
}
