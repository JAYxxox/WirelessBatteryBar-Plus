using System;
using System.Windows;
using System.Windows.Media;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;

internal sealed class BatteryRingControl : FrameworkElement
{
    readonly DeviceBatteryInfo device;
    readonly bool bars;
    readonly Brush? accent;
    public BatteryRingControl(DeviceBatteryInfo device,double size,bool bars=false,Brush? accent=null)
    {this.accent=accent;this.device=device;this.bars=bars;Width=Height=size;ToolTip=device.Name+"  "+Theme.Percent(device);}
    protected override void OnRender(DrawingContext dc)
    {
        double s=ActualWidth/24;
        dc.PushTransform(new ScaleTransform(s,s));
        var color=accent??Theme.Battery(device.BatteryPercent);
        double fraction=(device.BatteryPercent??0)/100d;
        if(bars)
        {
            dc.DrawRoundedRectangle(Theme.Line,null,new Rect(17,2,5,20),2,2);
            dc.DrawRoundedRectangle(color,null,new Rect(17,22-20*fraction,5,20*fraction),2,2);
        }
        else NestedRingsControl.DrawArc(dc,new Point(12,12),10,accent==null?2.4:2,device.BatteryPercent,color,accent!=null);
        dc.PushTransform(new TranslateTransform(bars?0:5,5));
        dc.PushTransform(new ScaleTransform(.58,.58));
        if(TryFindResource(device.Category.ToString()) is Geometry glyph)
            dc.DrawGeometry(null,new Pen(Theme.Text,2.3){LineJoin=PenLineJoin.Round},glyph);
        dc.Pop();dc.Pop();
        if(device.State=="充电中")
        {
            dc.DrawEllipse(Theme.Surface,null,new Point(19,18),5,5);
            dc.PushTransform(new TranslateTransform(15,13));dc.PushTransform(new ScaleTransform(.4,.4));
            if(TryFindResource("Bolt") is Geometry bolt) dc.DrawGeometry(color,null,bolt);
            dc.Pop();dc.Pop();
        }
        dc.Pop();
    }
}
