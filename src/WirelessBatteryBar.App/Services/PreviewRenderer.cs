using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WirelessBatteryBar.Core;

namespace WirelessBatteryBar.App;

internal static class PreviewRenderer
{
    const int Width=580;
    static readonly DateTimeOffset SampleTime=new(2026,12,12,13,02,18,TimeSpan.FromHours(8));
    static readonly DeviceBatteryInfo[] Samples=
    [
        new("kbd","AULA F108 无线键盘",DeviceCategory.Keyboard,"2.4G","AULA / Compx 2.4G",100,"3554:FA09","已充满"){Updated=SampleTime},
        new("mouse","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"2.4G","HID++ 2.0 / 1004",51,"046D:C543","放电中"){Updated=SampleTime},
        new("audio","MOONDROP GM01 Pro",DeviceCategory.Headset,"2.4G","MOONDROP GM01 Pro",30,"35D8:0133"){Updated=SampleTime},
        new("buds","Redmi Buds 6 青春版",DeviceCategory.Earbuds,"蓝牙","Windows PnP",80){Updated=SampleTime}
    ];

    internal static void Save(string directory)
    {
        Directory.CreateDirectory(directory);
        var app=new App(new AppSettings{Mode=DisplayMode.NestedRings});
        var comparison=Theme.Row();
        foreach(var style in Enum.GetValues<FrontendStyle>())
        {
            app.Options.UiTheme=style;
            bool classic=style==FrontendStyle.Classic;
            var flyout=new DeviceFlyoutWindow(app,preview:true);
            flyout.Render(Samples,false,0);
            var canvas=Sheet(classic?"方案 A":"方案 B",classic?"经典极简深色":"星环仪表盘");
            var content=Detach(flyout);
            content.VerticalAlignment=VerticalAlignment.Center;
            canvas.Children.Add(new Grid{Height=650,Children={content}});
            canvas.Children.Add(Taskbar(style,DisplayMode.NestedRings));
            canvas.Children.Add(Taskbar(style,DisplayMode.Rings));
            var sheet=Render(canvas);
            Encode(sheet,Path.Combine(directory,classic?"schemeA_overview.png":"schemeB_overview.png"));
            comparison.Children.Add(sheet);
        }
        Encode(comparison,Path.Combine(directory,"schemes_side_by_side.png"));
        app.Options.HiddenDevices.Add("buds");
        var settings=new SettingsWindow(app);
        settings.ShowPage(true);
        settings.Render(Samples);
        var management=Sheet("设置","设备可见性");
        management.Children.Add(new Border{Background=settings.Background,Child=Detach(settings),CornerRadius=new CornerRadius(14),
            Margin=new Thickness(0,24,0,8),BorderThickness=new Thickness(1),BorderBrush=Theme.Line,HorizontalAlignment=HorizontalAlignment.Center});
        Encode(Render(management),Path.Combine(directory,"device_manager_preview.png"));
    }

    // Use the live visual trees without showing HWNDs or starting monitoring or a tray icon.
    static FrameworkElement Detach(Window window)
    {
        var element=(FrameworkElement)window.Content;
        window.Content=null;
        element.Width=window.Width;
        return element;
    }

    static StackPanel Sheet(string tag,string caption)
    {
        var sheet=new StackPanel{Margin=new Thickness(24,24,24,20)};
        var heading=new DockPanel{Margin=new Thickness(4,0,4,0)};
        Theme.DockChild(heading,Theme.Chip(tag,Theme.Brush("#96F5D9"),"#21443F"),Dock.Left);
        Theme.DockChild(heading,Theme.Label("WirelessBatteryBar",13,Theme.Muted),Dock.Right);
        heading.Children.Add(Theme.Heading("  "+caption,18));
        sheet.Children.Add(heading);
        return sheet;
    }

    static Border Taskbar(FrontendStyle style,DisplayMode mode)
    {
        var panel=new DockPanel();
        var right=Theme.Row();
        right.VerticalAlignment=VerticalAlignment.Center;
        right.Children.Add(TaskbarWidgetWindow.BuildWidget(Samples,new AppSettings{UiTheme=style,Mode=mode}));
        var icons=Theme.Label("\uE70E     \uE839     \uE767",15);
        icons.FontFamily=new FontFamily("Segoe MDL2 Assets");
        icons.Margin=new Thickness(14,0,12,0);
        right.Children.Add(icons);
        var clock=Theme.Label("13:02\n2026/12/12",11);
        clock.TextAlignment=TextAlignment.Center;
        right.Children.Add(clock);
        var notices=Theme.Label("\uE7E7",16);
        notices.FontFamily=icons.FontFamily;
        notices.Margin=new Thickness(13,0,8,0);
        right.Children.Add(notices);
        Theme.DockChild(panel,right,Dock.Right);
        panel.Children.Add(Theme.Label(Theme.ModeName(mode),13,Theme.Brush("#CAD1DC")));
        return new Border{Child=panel,Height=46,Background=Theme.Brush("#202124"),BorderBrush=Theme.Brush("#363B44"),
            BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(16,0,6,0),Margin=new Thickness(0,6,0,0)};
    }

    static Border Render(StackPanel sheet)
    {
        var surface=new Border{Child=sheet,Width=Width,Background=Theme.Gradient("#101B29","#090C15",75)};
        TextOptions.SetTextRenderingMode(surface,TextRenderingMode.Grayscale);
        return surface;
    }

    static void Encode(FrameworkElement surface,string file)
    {
        surface.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        int width=(int)Math.Ceiling(surface.DesiredSize.Width);
        int height=(int)Math.Ceiling(surface.DesiredSize.Height);
        surface.Arrange(new Rect(0,0,width,height));
        surface.UpdateLayout();
        var bitmap=new RenderTargetBitmap(width*2,height*2,192,192,PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=File.Create(file);
        encoder.Save(stream);
    }
}
