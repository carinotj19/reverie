using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

// Draw into the same tile and Studio brush as the existing widgets.
sealed class Primitive(Item item) : FrameworkElement
{
    Look look=null!;
    Brush ink=null!,accent=null!,surface=null!;
    string text="";
    double value,hour;
    public void StyleFrom(Look style)
    {
        look=style;
        static Brush Paint(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        ink=Paint(style.Ink);accent=Paint(style.Accent);surface=Paint(style.Surface);
        Opacity=style.Opacity;
        InvalidateVisual();
    }
    public void Update(DateTimeOffset now,Track track,Focus timer,double volume)
    {
        now=now.AddHours(item.OffsetHours);
        string label=item.Input switch {
            "Time"=>now.ToString("HH:mm"),"Hour"=>now.ToString("HH"),"Minute"=>now.ToString("mm"),
            "Date"=>now.ToString("ddd, d MMM"),"Weekday"=>now.ToString("dddd"),
            "Month"=>now.ToString("MMMM"),"Year"=>now.ToString("yyyy"),
            "Focus"=>$"{timer.Seconds/60:00}:{timer.Seconds%60:00}",
            "Track"=>track.Title,"Artist"=>track.Artist,_=>item.Caption
        };
        double fraction=item.Input switch {
            "Day elapsed"=>(now.Hour*60+now.Minute)/1440d,"Hour elapsed"=>now.Minute/60d,
            "Playback"=>track.Length>0?track.Position/track.Length:0,
            "Volume"=>volume,"Focus"=>1-timer.Seconds/(60d*timer.Minutes),_=>item.Value
        };
        double clock=item.Kind=="Dial" && item.Variant=="Default"?(now.Hour%12+now.Minute/60d)/12:0;
        if(text==label && value==fraction && hour==clock)return;
        (text,value,hour)=(label,fraction,clock);
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<1||h<1||look==null)return;
        Brush color=item.Tone switch {"Accent"=>accent,"Surface"=>surface,_=>ink};
        if(item.Kind=="Text")
        {
            if(text=="")return;
            var face=new Typeface(new FontFamily(look.Font),item.Variant=="Italic"?FontStyles.Italic:FontStyles.Normal,
                item.Variant=="Bold"?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal);
            var line=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,face,96,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double scale=Math.Min(w/Math.Max(line.Width,1),h/line.Height);
            dc.PushTransform(new ScaleTransform(scale,scale));
            dc.DrawText(line,new Point((w/scale-line.Width)/2,(h/scale-line.Height)/2));
            dc.Pop();
            return;
        }
        Point center=new(w/2,h/2);
        double radius=Math.Min(w,h)*.48;
        Point At(double t,double length)=>center+new Vector(Math.Sin(t*Math.Tau),-Math.Cos(t*Math.Tau))*(length*radius);
        if(item.Kind=="Shape")
        {
            switch(item.Variant)
            {
                case "Oval":dc.DrawEllipse(color,null,center,w/2,h/2);break;
                case "Bloom":
                    for(int i=0;i<12;i++)dc.DrawEllipse(color,null,At(i/12d,.62),radius*.38,radius*.38);
                    dc.DrawEllipse(color,null,center,radius*.62,radius*.62);break;
                case "Star":
                    var star=new StreamGeometry();
                    using(var ctx=star.Open())
                    {
                        ctx.BeginFigure(At(0,1),true,true);
                        for(int i=1;i<8;i++)ctx.LineTo(At(i/8d,i%2==0?1:.32),true,false);
                    }
                    dc.DrawGeometry(color,null,star);break;
                case "Outline":
                    dc.DrawRoundedRectangle(null,new Pen(color,2),new Rect(1,1,Math.Max(0,w-2),Math.Max(0,h-2)),look.Radius,look.Radius);break;
                case "Stripes":
                    for(double x=0;x+item.Thickness<=w;x+=item.Gap+item.Thickness)
                        dc.DrawRectangle(color,null,new Rect(x,0,item.Thickness,h));
                    break;
                default:dc.DrawRoundedRectangle(color,null,new Rect(0,0,w,h),look.Radius,look.Radius);break;
            }
            return;
        }
        Pen Stroke(Brush brush,double size)=>new(brush,radius*size){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        if(item.Variant=="Segments")
        {
            var lit=Stroke(color,.07);var off=Stroke(surface,.07);
            for(int i=0;i<36;i++)dc.DrawLine(i<36*value?lit:off,At(i/36d,.72),At(i/36d,.96));
            return;
        }
        dc.DrawEllipse(surface,null,center,radius,radius);
        if(item.Variant=="Grooves")
        {
            var pen=Stroke(ink,.005);
            for(double r=.46;r<1;r+=.038)dc.DrawEllipse(null,pen,center,radius*r,radius*r);
            dc.DrawEllipse(accent,null,center,radius*.4,radius*.4);
        }
        else if(item.Variant=="Ring")
        {
            if(value>0)
            {
                var arc=new StreamGeometry();
                using(var ctx=arc.Open())
                {
                    ctx.BeginFigure(At(0,.84),false,false);
                    ctx.ArcTo(At(Math.Min(value,.99999),.84),new Size(radius*.84,radius*.84),0,value>.5,SweepDirection.Clockwise,true,false);
                }
                dc.DrawGeometry(null,Stroke(color,.1),arc);
            }
            return;
        }
        else if(item.Variant=="Needle")
        {
            for(int i=0;i<=30;i++)
            {
                var t=(i/30d-.5)*.62;
                dc.DrawLine(Stroke(i>24?accent:ink,.025),At(t,i%5==0?.71:.8),At(t,.88));
            }
            dc.DrawLine(Stroke(accent,.045),center,At((value-.5)*.62,.76));
        }
        else
        {
            for(int i=0;i<12;i++)dc.DrawLine(Stroke(ink,.04),At(i/12d,.78),At(i/12d,.88));
            dc.DrawLine(Stroke(ink,.09),center,At(hour,.47));
            dc.DrawLine(Stroke(accent,.052),center,At(hour*12,.71));
        }
        dc.DrawEllipse(ink,null,center,radius*.062,radius*.062);
    }
}
