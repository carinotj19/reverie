using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

partial class Tile : Window
{
    readonly Studio studio;
    internal readonly Item Item;
    internal readonly Preset StyleData;
    public readonly string Monitor;
    readonly Rect work;
    public Rect WorkArea => work;
    public readonly nint Handle;
    public BitmapSource? Image { get; private set; }
    internal string? LoadedPath {get;private set;}
    internal int LoadedSide {get;private set;}
    internal Primitive? Drawing;
    internal double Level;
    internal Look Theme=>StyleData.Resolve(Item);
    bool editing;
    Rect start;
    System.Drawing.Point anchor;
    static SolidColorBrush Paint(string hex, double alpha = 1) => new((Color)ColorConverter.ConvertFromString(hex)) { Opacity = alpha };
    internal Tile(Studio studio, Item item, Preset preset, Forms.Screen screen)
    {
        this.studio = studio;
        Item = item;
        StyleData = preset;
        Monitor = screen.DeviceName;
        work = Desktop.Area(screen);
        InitializeComponent();
        Title = "Canvas · " + item.Kind;
        switch (item.Kind)
        {
            case "Music": Layer.Children.Add(Card=new MusicCard{Request=studio.Transport}); break;
            case "Visualizer": Layer.Children.Add(Shape=new AudioShape()); break;
            case "Clock": Dial.Visibility = Visibility.Visible; break;
            case "Focus": Pomodoro.Visibility = Visibility.Visible; break;
            default:
                if(item.Definition.File)Picture.Visibility=Visibility.Visible;
                else Layer.Children.Add(Drawing=new Primitive(item));
                break;
        }
        SizeChanged += (_, _) => DrawImage();
        Handle = new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(Handle)!.AddHook(Filter);
        var menu = new ContextMenu();
        var edit = new MenuItem { Header = "Edit layout…" };
        edit.Click += (_, _) => studio.Edit(Monitor, Item);
        menu.Items.Add(edit);
        var quit = new MenuItem { Header = "Exit Reverie" };
        quit.Click += (_, _) => studio.Quit();
        menu.Items.Add(quit);
        ContextMenu = menu;
    }

    nint Filter(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x21) { handled = true; return 3; } // MA_NOACTIVATE
        return 0;
    }

    public void Present(bool edit)
    {
        editing = edit;
        Move.Visibility = Grip.Visibility = edit && !Item.Locked ? Visibility.Visible : Visibility.Collapsed;
        RefreshLook();
        Tick(DateTimeOffset.Now);
        bool first = !IsVisible;
        if (first) Show();
        Place(true);
        if (first && StyleData.Motion && SystemParameters.ClientAreaAnimation && !studio.Testing)
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(.3, 1, TimeSpan.FromMilliseconds(140)) { FillBehavior = FillBehavior.Stop });
    }
    public void Place(bool stack = false)
    {
        // Rebuilding an edited layer must not cover the unpinned editor.
        var editor=stack && editing && studio.IsVisible && !studio.Topmost?new WindowInteropHelper(studio).Handle:0;
        Desktop.Place(Handle, Item.Bounds(work), editing, !editing && Item.Definition.Passive, stack, editor);
    }
    public void RefreshLook()
    {
        Look p=Theme;
        Layer.LayoutTransform=Item.Angle==0?Transform.Identity:new RotateTransform(Item.Angle);
        if(Drawing!=null)
        {
            Drawing.StyleFrom(p);
            Drawing.Update(DateTimeOffset.Now,studio.Song,studio.Timer,Level);
            RefreshSelection(p);
            return;
        }
        MediaLook(p);
        var accent = Paint(p.Accent);
        Foreground = Paint(p.Ink);
        var bg = Paint(p.Surface, p.Opacity);
        var color = accent.Color;
        Dial.Background = Disc.Fill = bg;
        Dial.CornerRadius = new CornerRadius(p.Radius, p.Radius * .36, p.Radius, p.Radius);
        Hours.FontFamily = Minutes.FontFamily = Dots.FontFamily = Counter.FontFamily = new FontFamily(p.Font);
        Dots.Foreground = Star.Foreground = Label.Foreground = Progress.Stroke = Run.Background = accent;
        Run.Foreground = (color.R * 299 + color.G * 587 + color.B * 114 > 143000) ? Brushes.Black : Brushes.White;
        Reset.Background = Paint(p.Ink, .16);
        Reset.Foreground = Foreground;
        RefreshSelection(p);
        if (LoadedPath != Item.Source)
        {
            int side=ImageSide(null);
            Image = Item.Source == "" ? null : studio.Artwork(Item.Source,side);
            LoadedSide=side;
            LoadedPath = Item.Source;
            if(Image==null)Picture.Fill=null;
        }
        DrawImage();
        if(Item.Kind=="Clock")Tick(DateTimeOffset.Now);
    }
    void RefreshSelection(Look look)
    {
        Grip.Background=Paint(look.Accent);
        Move.BorderBrush=ReferenceEquals(studio.Selected,Item)?Grip.Background:Brushes.White;
    }
    int ImageSide(BitmapSource? source)
    {
        var bounds=Item.Bounds(work);
        double side=Math.Max(bounds.Width,bounds.Height);
        if(source!=null && (Item.Mask!="Original" || Item.Zoom!=1))
            side=Math.Max(bounds.Width/source.PixelWidth,bounds.Height/source.PixelHeight)*Math.Max(source.PixelWidth,source.PixelHeight);
        // Decode in tiers so dragging through intermediate sizes doesn't reload every pixel.
        return (side*Item.Zoom) switch {<=1024=>1024,<=2048=>2048,_=>4096};
    }
    void DrawImage()
    {
        if (Image == null || ActualWidth < 2 || ActualHeight < 2) return;
        int side=ImageSide(Image);
        if(side>LoadedSide && Math.Max(Image.PixelWidth,Image.PixelHeight)>=LoadedSide)
            studio.Attempt(()=>{
                Image=studio.Artwork(Item.Source,side);
                LoadedSide=side;
            });
        double w = ActualWidth, h = ActualHeight;
        Rect box = new(0, 0, w, h);
        var brush = new ImageBrush(Image);
        if (Item.Mask == "Original" && Item.Zoom == 1)
        {
            brush.Stretch = Stretch.Uniform;
            brush.AlignmentY = AlignmentY.Center;
        }
        else
        {
            double ratio = (w / h) / (Image.PixelWidth / (double)Image.PixelHeight);
            double cw = Math.Min(1, ratio) / Item.Zoom, ch = Math.Min(1, 1 / ratio) / Item.Zoom;
            brush.Viewbox = new Rect((1 - cw) * Item.CropX, (1 - ch) * Item.CropY, cw, ch);
            brush.ViewboxUnits = BrushMappingMode.RelativeToBoundingBox;
            brush.Stretch = Stretch.Fill;
        }
        Picture.Fill = brush;
        Picture.Data = Item.Mask switch
        {
            "Oval" => new EllipseGeometry(box),
            "Rounded" => new RectangleGeometry(box, Theme.Radius, Theme.Radius),
            "Arch" => Geometry.Parse("M0,100 L0,50 A50,50 0 0 1 100,50 L100,100 Z"),
            "Organic" => Geometry.Parse("M0,50 A50,50 0 0 1 100,50 L100,80 Q100,102 80,98 C53,92 50,92 24,98 Q0,105 0,81 Z"),
            _ => new RectangleGeometry(box)
        };
    }

    int lastSeconds=-1, lastMinutes;
    bool lastRunning;
    public void Tick(DateTimeOffset now)
    {
        Drawing?.Update(now,studio.Song,studio.Timer,Level);
        if (Item.Kind == "Clock")
        {
            now = now.AddHours(Item.OffsetHours);
            Star.Text = Item.OffsetHours==0 ? "✦" : Item.OffsetHours.ToString("+0;-0");
            Hours.Text = now.ToString("HH");
            Minutes.Text = now.ToString("mm");
            Day.Text = now.ToString("dddd, MMMM d", CultureInfo.CurrentCulture);
        }
        if (Item.Kind != "Focus") return;
        var f = studio.SessionFor(Monitor, Item);
        if(lastSeconds==f.Seconds && lastMinutes==f.Minutes && lastRunning==f.Running)return;
        lastSeconds=f.Seconds;lastMinutes=f.Minutes;lastRunning=f.Running;
        Counter.Text = ($"{f.Seconds / 60:00}:{f.Seconds % 60:00}");
        Label.Text = f.Seconds == 0 ? "D O N E" : "F O C U S";
        Run.Content = f.Running ? "\uE769" : "\uE768";
        Run.ToolTip = f.Running ? "Pause" : "Start focus";
        AutomationProperties.SetName(Run, (string)Run.ToolTip);
        double angle = 2 * Math.PI * (1 - f.Seconds / (f.Minutes * 60.0));
        if (f.Seconds == 0) angle = Math.PI * 2 - .0001;
        var arc = new StreamGeometry();
        using (var c = arc.Open())
        {
            c.BeginFigure(new Point(116, 9), false, false);
            c.ArcTo(new Point(116 + 107 * Math.Sin(angle), 116 - 107 * Math.Cos(angle)), new Size(107, 107),
                0, angle > Math.PI, SweepDirection.Clockwise, true, false);
        }
        Progress.Data = arc;
    }
    void StartPause(object sender, RoutedEventArgs e)
    {
        var f=studio.SessionFor(Monitor,Item);
        if(f.Seconds==0) f.Reset(Item.OwnMinutes??StyleData.Minutes);
        f.Toggle(DateTimeOffset.Now); studio.Refresh();
    }
    void Restart(object sender, RoutedEventArgs e) { studio.SessionFor(Monitor,Item).Reset(Item.OwnMinutes??StyleData.Minutes); studio.Refresh(); }
    void Begin(object sender, MouseButtonEventArgs e)
    {
        studio.Select(Item);
        studio.Remember();
        start = Item.Bounds(work);
        anchor = Forms.Cursor.Position;
        ((UIElement)sender).CaptureMouse();
        e.Handled = true;
    }
    void Drag(object sender, MouseEventArgs e)
    {
        if (!((UIElement)sender).IsMouseCaptured) return;
        var cur = Forms.Cursor.Position;
        Reposition(start, cur.X - anchor.X, cur.Y - anchor.Y, sender == Grip);
    }
    public void Reposition(Rect original, double dx, double dy, bool resize)
    {
        if(Item.Locked)return;
        if (resize)
        {
            Item.W = Math.Clamp((original.Width + dx) / work.Width, Item.Minimum, Math.Max(Item.Minimum, 1 - Item.X));
            Item.H = Math.Clamp((original.Height + dy) / work.Height, Item.Minimum, Math.Max(Item.Minimum, 1 - Item.Y));
        }
        else
        {
            Item.X = Math.Clamp((original.Left + dx - work.X) / work.Width, 0, 1 - Item.W);
            Item.Y = Math.Clamp((original.Top + dy - work.Y) / work.Height, 0, 1 - Item.H);
        }
        Place();
        studio.DrawBoard();
    }
    void Finish(object sender, MouseButtonEventArgs e) => ((UIElement)sender).ReleaseMouseCapture();
}
