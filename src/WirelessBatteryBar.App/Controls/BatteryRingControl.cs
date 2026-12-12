using System;
using System.Windows;
using System.Windows.Media;
using WirelessBatteryBar.Core;
namespace WirelessBatteryBar.App;

internal sealed class BatteryRingControl : FrameworkElement
{
    readonly DeviceBatteryInfo device;
    readonly bool bars;
    public BatteryRingControl(DeviceBatteryInfo device,double size,bool bars=false)
    {this.device=device;this.bars=bars;Width=Height=size;ToolTip=device.Name+"  "+Theme.Percent(device);}
    protected override void OnRender(DrawingContext dc)
    {
        double s=ActualWidth/24;
        dc.PushTransform(new ScaleTransform(s,s));
        var color=Theme.Battery(device.BatteryPercent);
        var track=new Pen(Theme.Line,2.4);
        double fraction=(device.BatteryPercent??0)/100d;
        if(bars)
        {
            dc.DrawRoundedRectangle(Theme.Line,null,new Rect(17,2,5,20),2,2);
            dc.DrawRoundedRectangle(color,null,new Rect(17,22-20*fraction,5,20*fraction),2,2);
        }
        else
        {
            dc.DrawEllipse(null,track,new Point(12,12),10,10);
            var pen=new Pen(color,2.4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            if(fraction>=1) dc.DrawEllipse(null,pen,new Point(12,12),10,10);
            else if(fraction>0)
            {
                var geometry=new StreamGeometry();
                double angle=(fraction*2-0.5)*Math.PI;
                using(var ctx=geometry.Open()){ctx.BeginFigure(new Point(12,2),false,false);ctx.ArcTo(new Point(12+10*Math.Cos(angle),12+10*Math.Sin(angle)),new Size(10,10),0,fraction>.5,SweepDirection.Clockwise,true,false);}
                dc.DrawGeometry(null,pen,geometry);
            }
        }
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
