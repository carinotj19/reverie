using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class MusicCard : UserControl
{
    public Action<string,double>? Request;
    Track? drawn;
    bool syncing;
    public MusicCard()
    {
        InitializeComponent();
        SizeChanged+=(_,_)=>FitDetails();
        Panel.SizeChanged+=(_,_)=>FitCover();
    }
    protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi,newDpi);
        FitCover();
    }
    void FitCover()
    {
        double side=Art.Width;
        if(drawn?.Cover is {} cover && Panel.ActualWidth>0 && Panel.ActualHeight>0)
        {
            var scale=Math.Min(ActualWidth/Panel.ActualWidth,ActualHeight/Panel.ActualHeight)*VisualTreeHelper.GetDpi(this).DpiScaleX;
            if(scale>0)side=Math.Min(side,Math.Min(cover.PixelWidth,cover.PixelHeight)/scale);
        }
        Sleeve.Width=Sleeve.Height=side;
    }
    void FitDetails()
    {
        // Only the text and seek column flexes. Keep the cover and controls square.
        if(ActualHeight<=0)return;
        double height=Math.Max(Art.Height,Details.DesiredSize.Height)+Panel.Padding.Top+Panel.Padding.Bottom;
        Details.Width=Grid.GetRow(Details)==1?Art.Width:Math.Clamp(
            ActualWidth/ActualHeight*height-Art.Width-Details.Margin.Left-Panel.Padding.Left-Panel.Padding.Right,196,232);
        if(drawn!=null)UpdateProgress(drawn);
        FitCover();
    }
    void UpdateProgress(Track track)=>Elapsed.Width=track.Length>0?Details.Width*Math.Clamp(track.Position/track.Length,0,1):0;
    internal void Display(Track track,Look style,Item item,bool refresh=false)
    {
        if(refresh || drawn==null || drawn.Cover!=track.Cover || drawn.Accent!=track.Accent)
        {
            var look=style;
            if(item.AlbumColors && track.Accent!=null){look=style.Snapshot();look.Derive(track.Accent);}
            var shade=(Color)ColorConverter.ConvertFromString(look.Accent);
            var accent=new SolidColorBrush(shade);
            Foreground=Mute.Foreground=Back.Foreground=Forward.Foreground=new SolidColorBrush((Color)ColorConverter.ConvertFromString(look.Ink));
            FontFamily=new FontFamily(look.Font);
            Panel.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(look.Surface)){Opacity=look.Opacity};
            Panel.CornerRadius=new CornerRadius(Math.Min(48,look.Radius));
            VolumeSlider.Foreground=Play.Background=Elapsed.Background=Note.Foreground=accent;
            Play.Foreground=shade.R*299+shade.G*587+shade.B*114>143000?Brushes.Black:Brushes.White;
            Mute.Background=Back.Background=Forward.Background=Brushes.Transparent;
            Art.Background=new SolidColorBrush(shade){Opacity=.15};
            Sleeve.Background=track.Cover==null?null:new ImageBrush(track.Cover){Stretch=Stretch.UniformToFill};
            Note.Visibility=track.Cover==null?Visibility.Visible:Visibility.Hidden;
            bool cover=item.Variant=="Cover",compact=item.Variant=="Compact";
            Art.Height=Art.Width=cover?236:compact?86:112;
            Grid.SetRow(Details,cover?1:0);Grid.SetColumn(Details,cover?0:1);
            Details.Margin=cover?new Thickness(0,9,0,0):new Thickness(16,0,0,0);
            Byline.Visibility=SeekArea.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
            FitDetails();
        }
        if(drawn==null || drawn.Volume!=track.Volume || drawn.Muted!=track.Muted)
        {
            syncing=true;
            VolumeSlider.IsEnabled=Mute.IsEnabled=track.Volume.HasValue;
            VolumeSlider.Value=track.Volume??0;
            syncing=false;
            Mute.Content=track.Muted?"\uE74F":"\uE767";
            var action=track.Muted?"Unmute app":"Mute app";
            AutomationProperties.SetName(Mute,action);
            Mute.Opacity=Mute.IsEnabled?1:.38;
            VolumeSlider.Opacity=!Mute.IsEnabled ? .35 : track.Muted ? .55 : 1;
            VolumeSlider.ToolTip=track.Volume.HasValue?$"App volume {track.Volume:P0} · May include other tabs":"No unique playback app on the default output";
            Mute.ToolTip=Mute.IsEnabled?action:VolumeSlider.ToolTip;
        }
        bool coverChanged=drawn?.Cover!=track.Cover;
        drawn=track;
        if(coverChanged)FitCover();
        Song.Text=track.Title;Artist.Text=track.Artist;
        Back.IsEnabled=track.Previous;Forward.IsEnabled=track.Next;Play.IsEnabled=track.Toggle;
        Play.Content=track.Playing?"\uE769":"\uE768";
        AutomationProperties.SetName(Play,track.Playing?"Pause":"Play");
        foreach(var b in new[]{Back,Play,Forward})b.Opacity=b.IsEnabled?1:.38;
        SeekArea.IsEnabled=track.Seek;
        UpdateProgress(track);
        static string Stamp(double seconds)=>$"{(int)(seconds/60)}:{(int)seconds%60:00}";
        Time.Text=track.Length>0?$"{Stamp(track.Position)} / {Stamp(track.Length)}":"";
    }
    void Command(object sender,RoutedEventArgs e)=>Request?.Invoke((string)((Button)sender).Tag,0);
    void SetVolume(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(!syncing && drawn?.Volume!=null)Request?.Invoke("Volume",e.NewValue);
    }
    void SeekDown(object sender,MouseButtonEventArgs e)=>SeekArea.CaptureMouse();
    void SeekUp(object sender,MouseButtonEventArgs e)
    {
        if(!SeekArea.IsMouseCaptured)return;
        SeekArea.ReleaseMouseCapture();
        Request?.Invoke("Seek",e.GetPosition(SeekArea).X/SeekArea.ActualWidth);
    }
}
