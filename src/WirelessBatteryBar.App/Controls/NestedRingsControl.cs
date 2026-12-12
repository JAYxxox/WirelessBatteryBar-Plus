using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using WirelessBatteryBar.Core;

namespace WirelessBatteryBar.App;

internal sealed class NestedRingsControl : FrameworkElement
{
    readonly DeviceBatteryInfo[] rings;
    readonly bool luminous;

    public NestedRingsControl(DeviceBatteryInfo[] devices,double size,bool luminous)
    {
        Width=Height=size;
        this.luminous=luminous;
        rings=devices.Take(AppSettings.RingLimit).ToArray();
        ToolTip="由外向内\n"+string.Join("\n",rings.Select((d,i)=>$"{i+1}   {d.Name}   {Theme.Percent(d)}"));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double mid=ActualWidth/2;
        dc.DrawEllipse(Brushes.Transparent,null,new Point(mid,mid),mid,mid);
        bool hero=ActualWidth>60;
        double step=ActualWidth*(hero ? .092 : .109);
        double width=step*(hero ? .68 : .74);
        for(int i=0;i<rings.Length;i++)
        {
            var p=rings[i].BatteryPercent;
            DrawArc(dc,new Point(mid,mid),mid-width*.75-i*step,width,p,Theme.Accent(i,p),luminous);
        }
    }

    internal static void DrawArc(DrawingContext dc,Point center,double radius,double width,int? percent,Brush ink,bool glow)
    {
        dc.DrawEllipse(null,new Pen(glow?Theme.Brush("#344157"):Theme.Line,width),center,radius,radius);
        if(percent is not >0) return;
        double f=Math.Min(1,percent.Value/100d);
        Geometry shape;
        if(f>=1) shape=new EllipseGeometry(center,radius,radius);
        else
        {
            double angle=(f*2-.5)*Math.PI;
            var arc=new StreamGeometry();
            using(var path=arc.Open())
            {
                path.BeginFigure(new Point(center.X,center.Y-radius),false,false);
                path.ArcTo(new Point(center.X+radius*Math.Cos(angle),center.Y+radius*Math.Sin(angle)),
                    new Size(radius,radius),0,f>.5,SweepDirection.Clockwise,true,false);
            }
            shape=arc;
        }
        void Stroke(double w)=>dc.DrawGeometry(null,new Pen(ink,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},shape);
        if(glow)
        {
            dc.PushOpacity(.12);
            Stroke(width*1.65);
            dc.Pop();
        }
        Stroke(width);
    }
}
