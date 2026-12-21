using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

partial class Spectrum
{
    internal bool BuffersEmpty => samples.All(x=>x==0) && block.All(x=>x==0) &&
        levels.All(x=>x==0) && fft.All(x=>x.X==0 && x.Y==0);
}

partial class AudioShape
{
    internal float Tallest => size==0?0:values.Take(size).Max();
    internal void AdvanceRelease(int milliseconds)=>lastFrame-=milliseconds;
}

static class Checks
{
    public static void Run(string folder, bool desktop=true)
    {
        static void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
        Directory.CreateDirectory(folder);
        Check(Program.SettingsFolder(false)!=Program.SettingsFolder(true),"preview must not overwrite development scenes");
        Check(Program.SettingsFolder(false).EndsWith(Path.Combine("Reverie","Canvas")),"preserve existing private settings");
        var original = Preset.Read(Path.Combine(Program.Library, "Wallpaper.json"));
        var artwork = original.Items.First(i => i.Kind == "Artwork");
        artwork.Visible = true;
        artwork.Source = Path.Combine(folder, "sample.bmp");
        using (var sample = new System.Drawing.Bitmap(2, 2))
        {
            using var graphics = System.Drawing.Graphics.FromImage(sample);
            graphics.Clear(System.Drawing.Color.Teal);
            sample.Save(artwork.Source, System.Drawing.Imaging.ImageFormat.Bmp);
        }
        var path = Path.Combine(folder, "roundtrip.json");
        original.Save(path);
        var p = Preset.Read(path);
        Check(p.Items.Count == 4 && p.Items[0].Source != original.Items[0].Source, "portable copies");
        var bitmap = Preset.Decode(p.Items[0].Source);
        Check(bitmap.IsFrozen && Preset.Sample(bitmap).Length == 7, "image sampling");
        Check(bitmap.PixelWidth==2 && bitmap.PixelHeight==2,"do not upscale a thumbnail");
        using(var data=new MemoryStream())
        {
            using var large=new System.Drawing.Bitmap(2400,1200);
            large.Save(data,System.Drawing.Imaging.ImageFormat.Png);
            data.Position=0;
            Check(Preset.Decode(data,Player.CoverLimit) is {PixelWidth:2048,PixelHeight:1024,IsFrozen:true},"large cover resolution");
            var photo=Path.Combine(folder,"large.png");
            File.WriteAllBytes(photo,data.ToArray());
            Check(Preset.Decode(photo,4096) is {PixelWidth:2400,PixelHeight:1200},"large artwork resolution");
        }
        Check(Player.Matches("msedge.exe","MSEdge") && !Player.Matches("msedge.exe","edge") &&
            !Player.Matches("spotify.exe","spotifyhelper"),"exact media app match");
        Check(p.Items[0].Bounds(new Rect(-1366, 0, 1366, 738)).Left < 0, "negative monitor");
        foreach (var bad in new[] { "{}", "{\"Version\":3}", File.ReadAllText(path).Replace(Path.GetFileName(p.Items[0].Source), "../escape.png") })
        {
            var test = Path.Combine(folder, "invalid.json");
            File.WriteAllText(test, bad);
            try { Preset.Read(test); throw new Exception("invalid preset accepted"); }
            catch (InvalidDataException) { }
        }
        Check(p.Version==2,"v1 migration");
        var creative=p.Copy();
        creative.Items.Add(new Item{Kind="Text"});
        creative.Items.Add(new Item{Kind="Shape"});
        creative.Items.Add(new Item{Kind="Dial"});
        var sceneFile=Path.Combine(folder,"creative.json");
        creative.Save(sceneFile);
        Check(Preset.Read(sceneFile) is {Version:4,Items.Count:7},"creative scene round trip");
        creative.Styles.Add("Rose",new Look{Accent="#FF7777"});
        var linked=creative.Items.Last();
        linked.StyleKey="Rose";
        var fork=creative.Copy();
        fork.Styles["Rose"].Accent="#557766";
        Check(creative.Resolve(linked).Accent=="#FF7777" && fork.Resolve(fork.Items.Last()).Accent=="#557766","style copy isolation");
        linked.Input="run script";
        try {creative.Save(sceneFile);throw new Exception("unexpected binding");}catch(InvalidDataException){}
        Check(Preset.Read(sceneFile).Items.Last().Input=="","invalid binding damaged scene");
        var media=p.Copy();
        media.Items.Add(new Item{Kind="Music"});
        media.Items.Add(new Item{Kind="Visualizer"});
        var mediaPath=Path.Combine(folder,"media.json");
        media.Save(mediaPath);
        Check(Preset.Read(mediaPath) is {Version:3,Items.Count:6},"version media layers separately");
        var wave=new float[1024];
        var bins=new float[512];
        for(int i=0;i<wave.Length;i++)wave[i]=(float)Math.Sin(2*Math.PI*32*i/wave.Length);
        var spectrum=new Spectrum();
        spectrum.Analyze(wave,bins);
        Check(Array.IndexOf(bins,bins.Max())==32 && bins.Max()>.1,"FFT tone peak");
        spectrum.Dispose();
        Check(spectrum.BuffersEmpty,"audio buffers retained after shutdown");
        Array.Clear(wave);
        spectrum.Analyze(wave,bins);
        Check(bins.All(v=>v==0),"FFT silence");
        foreach(string mode in new[]{"Default","Ring","Wave"})
        {
            var shape=new AudioShape();
            shape.Configure(new Item{Kind="Visualizer",Variant=mode},Brushes.White);
            shape.Measure(new Size(1366,132));shape.Arrange(new Rect(0,0,1366,132));
            float Tone(double amplitude)
            {
                for(int n=0;n<wave.Length;n++)wave[n]=(float)(amplitude*Math.Sin(2*Math.PI*9*n/wave.Length));
                spectrum.Analyze(wave,bins);
                shape.Update(bins,wave,96000);
                return shape.Tallest;
            }
            float quiet=Tone(.0006);
            Check(Tone(0)==0,mode+" silence");
            float normal=Tone(.06);
            Check(quiet>.55 && quiet<.95 && Math.Abs(quiet-normal)<.02,$"{mode} quiet {quiet:P1} vs normal {normal:P1}");
            Check(Tone(.0006)<normal*.85,mode+" lost dynamics");
            for(int n=0;n<40;n++){shape.AdvanceRelease(50);Tone(.0006);}
            Check(shape.Tallest>.5,mode+" stuck after volume drop");
            Check(Tone(0)==0 && Tone(.00011)<.06,mode+" amplified near silence");
        }
        media.Items.Last().Sensitivity=99;
        try {media.Save(mediaPath);throw new Exception("accepted invalid sensitivity");}catch(InvalidDataException){}
        Check(Preset.Read(mediaPath).Items.Last().Sensitivity==1,"media save protected");
        var clock=p.Items.Single(i=>i.Kind=="Clock");
        var copy=clock with {Id=Guid.NewGuid(),Style=p.Snapshot(),OffsetHours=3};
        p.Items.Add(copy);
        var backupTest=Path.Combine(folder,"recovery.json");
        p.Save(backupTest);
        Check(File.Exists(backupTest+".bak"),"initial backup");
        var deep=p.Copy();
        deep.Items.Last().Style!.Accent="#000000";
        Check(copy.Style!.Accent==p.Accent,"isolated copy");
        deep.Save(backupTest);
        var arranged=p.Copy();
        arranged.Items[0].Locked=true;
        deep.Items[0].X=.01;
        deep.Items.Last().X=.42;
        deep.Ink="#678ABC";
        arranged.ArrangeFrom(deep);
        Check(arranged.Items[0].X==p.Items[0].X && arranged.Items.Last().X==.42 && arranged.Ink==p.Ink,"geometry scope");
        arranged.ApplyTheme(deep);
        Check(arranged.Ink==deep.Ink && arranged.Items.Last().Style!.Accent==p.Accent,"theme scope");
        File.WriteAllText(backupTest,"{");
        var restored=Preset.Recover(backupTest);
        Check(restored.Items.Last().Id==copy.Id && restored.Items.Last().Style!.Accent==p.Accent,"recovery");
        restored.Items.Add(copy);
        try { restored.Save(backupTest);throw new Exception("duplicate ID accepted"); } catch(InvalidDataException) {}
        Check(Preset.Read(backupTest).Items.Count==5,"invalid save replaced valid file");
        var future=Path.Combine(folder,"future.json");
        const string futureScene="{\"Version\":5}";
        File.WriteAllText(future,futureScene);
        try { p.Save(future);throw new Exception("newer scene overwritten"); } catch(InvalidDataException) {}
        Check(File.ReadAllText(future)==futureScene,"future scene changed");
        if(desktop)
        using(var first=new Integration(_=>{}))
        using(var second=new Integration(_=>{}))
        {
            string[] keys=["Ctrl+Alt+Shift+F17",""];
            Check(first.Register(keys)=="" && second.Register(keys)!="","shortcut conflict");
            Check(second.Register(["Invalid+Key",""])!="","invalid shortcut accepted");
        }
        var session = new Focus();
        var now = DateTimeOffset.UtcNow;
        session.Toggle(now);
        session.Toggle(now.AddSeconds(10));
        Check(!session.Running && session.Seconds == 1490, "pause");
        session.Toggle(now.AddMinutes(1));
        Check(session.Update(now.AddHours(1)) && !session.Running && session.Seconds == 0, "resume expiry");
        session.Reset();
        Check(session.Seconds == 1500, "reset");
    }
}

partial class Studio
{
    public void UseSecondary()
    {
        if(displays.Length<2)throw new InvalidOperationException("Secondary display unavailable");
        displays=[displays[1]];
        monitor=displays[0].DeviceName;
    }
    public void Verify(string folder)
    {
        static void Assert(bool ok, string message) { if (!ok) throw new Exception(message); }
        var log = new System.Text.StringBuilder();
        var shell = Desktop.Shell();
        log.AppendLine($"Explorer {shell}, displays {displays.Length}, render tier {RenderCapability.Tier >> 16}");
        foreach (var file in TemplatesOnDisk)
        {
            var preset = Preset.Read(file);
            log.AppendLine(Path.GetFileName(file) + " OK");
        }
        Edit();
        void ClickEditor(string name)
        {
            var button=EditorHost.Template.FindName(name,EditorHost) as System.Windows.Controls.Button;
            Assert(button!=null,"Missing "+name);
            button!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            UpdateLayout();
        }
        var originalSelection=Selected;
        ClickEditor("PinStudio");Assert(Topmost,"pin");
        ClickEditor("PinStudio");Assert(!Topmost,"unpin");
        ClickEditor("MaxStudio");Assert(WindowState==WindowState.Maximized,"maximize");
        ClickEditor("FullStudio");
        var full=Desktop.Actual(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        var bounds=displays.Length>1?displays[1].Bounds:displays[0].Bounds;
        Assert(full==new Rect(bounds.X,bounds.Y,bounds.Width,bounds.Height),"fullscreen bounds "+full+" vs "+bounds);
        ClickEditor("FullStudio");Assert(WindowState==WindowState.Maximized,"return to maximized");
        ClickEditor("MaxStudio");Assert(WindowState==WindowState.Normal,"restore");
        ClickEditor("FullStudio");ClickEditor("FullStudio");
        Assert(WindowState==WindowState.Normal,"fullscreen should return to the original window");
        ClickEditor("MinStudio");Assert(WindowState==WindowState.Minimized,"minimize");
        Edit();
        Assert(WindowState==WindowState.Normal && !Topmost && Selected==originalSelection && editing,"restore draft");
        log.AppendLine("Pin, maximize, fullscreen, minimize and restore OK");
        var listening=Preset.Read(Path.Combine(Program.Library,"Listening.json"));
        Assert(listening.Items.Count(i=>i.Kind is "Music" or "Visualizer")==2,"listening template");
        Screens.SelectedIndex = 0;
        LoadLayout(Path.Combine(folder, "roundtrip.json"));
        var primary = monitor;
        var cloneButton=new System.Windows.Controls.Button { Tag="Copy" };
        Command(cloneButton,new RoutedEventArgs());
        Assert(Current.Items.Count==5 && Selected!.Kind=="Artwork","duplicate frame");
        var frameCopy=Selected!;
        frameCopy.Mask="Arch";
        frameCopy.Locked=true;
        var frameWindow=tiles.Single(t=>ReferenceEquals(t.Item,frameCopy));
        Assert(ReferenceEquals(frameWindow.Image,tiles.First(t=>t.Item==Current.Items[0]).Image),"duplicated artwork shares its frozen decode");
        var x=frameCopy.X;
        frameWindow.Reposition(Desktop.Actual(frameWindow.Handle),16,16,false);
        Assert(frameCopy.X==x && Current.Items[0].Mask=="Organic","lock or independent masks");
        var framesPath=Path.Combine(folder,"frames.json");
        Current.Save(framesPath);
        var reopened=Preset.Read(framesPath);
        Assert(reopened.Items.Count(i=>i.Kind=="Artwork")==2 && reopened.Items.Last().Id==frameCopy.Id && reopened.Items.Last().Locked,"frame reload");
        History(false);Assert(Current.Items.Count==4,"undo");
        History(true);Assert(Current.Items.Count==5,"redo");
        History(false);
        Select(Current.Items.First(i=>i.Kind=="Artwork"));
        var image = tiles.First(t => t.Monitor == monitor && t.Item.Kind == "Artwork");
        var previous = image.Item.X;
        image.Reposition(Desktop.Actual(image.Handle), 24, 12, false);
        Assert(image.Item.X != previous, "move");
        image.Reposition(Desktop.Actual(image.Handle), 10000, 10000, true);
        Assert(image.Item.W + image.Item.X <= 1.000001, "resize clamp");
        foreach (string mask in Preset.Masks) Mask.SelectedItem = mask;
        PanX.Value = .6; Zoom.Value = 1.4;
        Assert(image.Item.Zoom == 1.4 && image.Item.Mask == "Rounded", "crop mask");
        Sample(this, new RoutedEventArgs());
        Assert(Current.Accent == "#3F9F9F", "palette");
        image.Item.Source=Path.Combine(folder,"large.png");
        image.Item.W=320/Area.Width;image.Item.H=250/Area.Height;
        image.Item.Zoom=1;image.RefreshLook();
        Assert(image.Image?.PixelWidth==1024,"small artwork budget");
        image.Item.Zoom=4;image.RefreshLook();
        Assert(image.Image?.PixelWidth==2048,"cropped artwork resolution");
        image.Item.H=300/Area.Height;image.RefreshLook();
        Assert(image.Image?.PixelWidth==2400,"enlarged artwork lost original pixels");
        log.AppendLine("Artwork decode tiers, resizing and crop resolution OK");
        Cancel(this, new RoutedEventArgs());
        Assert(!editing && Current.Items.First(i => i.Kind == "Artwork").X == saved[primary].Items.First(i => i.Kind == "Artwork").X, "cancel");
        Edit();
        LoadLayout(Path.Combine(Program.Library, "Wallpaper.json"));
        Assert(!tiles.Any(t => t.Monitor == monitor && t.Item.Kind == "Artwork"), "wallpaper preset");
        LoadLayout(Path.Combine(folder, "roundtrip.json"));
        if (displays.Length > 1)
        {
            Screens.SelectedIndex = 1;
            LoadLayout(Path.Combine(Program.Library, "Wallpaper.json"));
            Assert(layouts[primary].Items.First().Mask == "Organic", "independent screens");
            Screens.SelectedIndex = 0;
        }
        Screens.SelectedIndex = 0;
        Assert(Selected?.Kind == "Artwork", "screen selection");
        var originalClock=Current.Items.First(i=>i.Kind=="Clock");
        Select(originalClock);Command(cloneButton,new RoutedEventArgs());
        var secondClock=Selected!;
        secondClock.Style=Current.Snapshot();
        secondClock.Style.Accent="#DBCAFF";secondClock.Style.Surface="#2D2845";
        secondClock.Style.Font="Georgia";
        secondClock.OffsetHours=1;secondClock.Y=.55;
        Select(Current.Items.First(i=>i.Kind=="Focus"));Command(cloneButton,new RoutedEventArgs());
        var other=SessionFor(monitor,Selected!);
        other.Toggle(DateTimeOffset.Now);
        Assert(other.Running && !Timer.Running,"independent sessions");
        other.Reset();History(false);
        Assert(Current.Items.Count==5,"remove independent timer via undo");
        Select(Current.Items.Last());
        UpdateLayout();
        var study=Path.Combine(folder,"study.png");
        var art=Current.Items[0];
        if(File.Exists(study)) { art.Source=study; art.CropX=.35; Redraw(); }
        void Shot(string name)
        {
            foreach(var t in tiles)t.UpdateLayout();
            UpdateLayout();
            Snapshot(this,Path.Combine(folder,name+".png"));
        }
        Select(art);
        Shot("editor");
        var editorHandle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
        Assert(tiles.Where(t=>t.Monitor==monitor).All(t=>Desktop.Above(editorHandle,t.Handle)),"a layer obscures unpinned Studio");
        ClickEditor("ToggleLock");Assert(art.Locked,"lock selection");
        ClickEditor("ToggleLock");Assert(!art.Locked,"unlock selection");
        ClickEditor("ToggleVisible");Assert(!art.Visible,"hide selection");
        ClickEditor("ToggleVisible");Assert(art.Visible,"show selection");
        void LayerAction(int buttonIndex)
        {
            var row=(System.Windows.Controls.DockPanel)LayerPanel.Children[0];
            var b=(System.Windows.Controls.Button)row.Children[buttonIndex];
            b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        LayerAction(0);
        Assert(Current.Items.Last().Locked,"lock action");
        LayerAction(0);LayerAction(1);
        Assert(!Current.Items.Last().Visible && !Current.Items.Last().Locked,"hide action");
        LayerAction(1);
        Assert(Current.Items.Last().Visible,"restore visibility");
        Select(art);
        Assert(Board.Children.Count>=6 && Board.Width>0,"preview plus selection");
        var first=Current.Items.First(i=>i.Kind=="Clock");
        var last=Current.Items.Last();
        Select(first);Select(last,true);
        BeginTransform();
        var oldX=first.X;
        var gap=last.X-first.X;
        int before=undo.Count;
        TransformGroup(-oldX+.001,0,false,true);
        TransformGroup(-oldX+.002,0,false,true);
        Assert(first.X<.00001 && Math.Abs(last.X-first.X-gap)<.00001 && undo.Count==before+1,"snap group and coalesce drag");
        Shot("aligned");
        BeginTransform();
        var oldW=last.W;
        TransformGroup(.04,.04,true,false);
        Assert(last.W>oldW && Math.Abs(last.W-first.W)<.00001,"group resize");
        Shot("resized");
        History(false); History(false);
        Assert(Math.Abs(Current.Items.First(i=>i.Kind=="Clock").X-oldX)<.00001,"restore group");
        Select(Current.Items.Last());
        Select(Current.Items.First(i=>i.Kind=="Clock"),true);
        ClickEditor("CopyLayers");
        Assert(group.Count==2 && Current.Items.Count==7,"duplicate selected group");
        ClickEditor("FrontLayers");
        ClickEditor("RemoveLayers");
        Assert(Current.Items.Count==5,"remove selected group");
        History(false);History(false);History(false);
        Select(Current.Items.Last());
        var fitWidth=Board.Width;
        SetZoom(1.5);Assert(Board.Width>fitWidth,"zoom");
        SetZoom(1);
        Deselect(this,new RoutedEventArgs());
        Assert(ReferenceEquals(AppearanceTarget,Current),"canvas theme scope");
        PreviewMode(this,new RoutedEventArgs());Shot("preview");
        Assert(Inspector.Visibility==Visibility.Collapsed && LayerRail.Visibility==Visibility.Collapsed && Board.Children.Count==4,"clean preview");
        PreviewMode(this,new RoutedEventArgs());
        Assert(LayerRail.Visibility==Visibility.Visible,"layers missing after preview");
        Select(Current.Items.First(i=>i.Kind=="Focus"));
        Shot("timer");
        if(displays.Length>1)
        {
            Screens.SelectedIndex=1;
            Select(Current.Items.First(i=>i.Kind=="Focus"));
            Shot("display2");
            Screens.SelectedIndex=0;
        }
        int priorEdits=undo.Count;
        // Render a deterministic demo without opening a real session or changing playback.
        LoadLayout(Path.Combine(Program.Library,"Wallpaper.json"));
        var library=Library.Children.OfType<System.Windows.Controls.Button>();
        Assert(library.Count()==Component.All.Count && library.All(b=>b.Content is System.Windows.Controls.StackPanel card &&
            card.Children[0] is System.Windows.Controls.Viewbox),"missing visual component sample");
        void Add(string kind)=>library.Single(b=>Equals(b.Tag,kind)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Current.Items.First(i=>i.Kind=="Focus").Y=.49;
        Rebuild();
        Add("Music");
        var music=Selected!;
        music.X=.63;music.Y=.09;
        var musicTile=tiles.Single(t=>t.Card!=null);
        musicTile.Place();
        Add("Visualizer");
        var viz=Selected!;
        Assert(viz.W==1 && viz.Kind=="Visualizer","full width visualizer");
        Assert(OutputNotice.Visibility==Visibility.Visible,"missing visualizer capture notice");
        var bins=new float[512];var wave=new float[1024];
        for(int j=0;j<wave.Length;j++)
            wave[j]=(float)(.65*Math.Sin(j*.07)*Math.Cos(j*.008));
        for(int j=0;j<bins.Length;j++)
            bins[j]=(float)(.055*Math.Pow(.5+.5*Math.Sin(Math.Sqrt(j)*3.4),2)*(.65+.35*Math.Cos(j*8))+.001);
        var still=Path.Combine(folder,"preview.jpg");
        var demo=new Track("Between the Pines","Northbound",File.Exists(still)?Preset.Decode(still,Player.CoverLimit):null,
            "#F1C992",true,true,true,true,true,87,222,.65f);
        foreach(var (variant,mode) in new[]{("Expanded","Bars"),("Compact","Wave"),("Cover","Ring")})
        {
            Select(music);Variant.SelectedItem=variant;
            Select(viz);Variant.SelectedItem=mode;
            if(mode=="Ring")
            {
                viz.X=.37;viz.Y=.25;viz.W=.26;viz.H=.48;
                tiles.Single(t=>t.Shape!=null).Place();
                music.Y=.05;music.H=.53;musicTile.Place();
                DrawBoard();
            }
            Tip.Text="Studio demo · Sample track and simulated audio";
            UpdateLayout();
            foreach(var t in tiles)t.UpdateLayout();
            UpdateSong(demo);
            for(int i=0;i<5;i++)DrawAudio(bins,wave);
            Shot("media-"+mode);
            if(mode=="Bars")
            {
                var card=musicTile.Card!;
                string clicked="";
                card.Request=(action,_)=>clicked+=action;
                foreach(var key in new[]{"Back","Play","Forward"})
                    ((System.Windows.Controls.Button)card.FindName(key)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert(clicked=="PreviousToggleNext","media buttons");
                double requested=0;
                card.Request=(action,value)=>{clicked+=action;requested=value;};
                var slider=(System.Windows.Controls.Slider)card.FindName("VolumeSlider");
                var mute=(System.Windows.Controls.Button)card.FindName("Mute");
                card.Display(demo with {Volume=.25f,Muted=true},Current,music);
                Assert(slider.IsEnabled && slider.Value==.25 && clicked=="PreviousToggleNext","volume sync must never send commands");
                slider.Value=.55;
                Assert(requested==.55 && clicked.EndsWith("NextVolume"),"volume request");
                mute.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert(clicked.EndsWith("VolumeMute"),"mute command");
                card.Display(demo,Current,music);
                var play=(System.Windows.Controls.Button)card.FindName("Play");
                var artBox=(System.Windows.Controls.Border)card.FindName("Art");
                Assert(play.ActualWidth==play.ActualHeight && artBox.ActualWidth==artBox.ActualHeight,"distorted player controls");
                Snapshot(musicTile.Face,Path.Combine(folder,"player.png"));
                var thumb=System.Windows.Media.Imaging.BitmapSource.Create(120,120,96,96,PixelFormats.Bgra32,null,new byte[120*120*4],480);
                card.Display(demo with {Cover=thumb},Current,music);
                musicTile.UpdateLayout();
                var sleeve=(FrameworkElement)card.FindName("Sleeve");
                Assert(sleeve.PointToScreen(new Point(sleeve.ActualWidth,0)).X-sleeve.PointToScreen(new Point()).X<=121,"upscaled small album art");
                card.Display(demo,Current,music);
                musicTile.UpdateLayout();
                log.AppendLine("Volume sync, mute, slider routing and thumbnail pixel limit OK");
                var elapsed=((System.Windows.Controls.Border)card.FindName("Elapsed")).Width;
                var seekWidth=((FrameworkElement)card.FindName("SeekArea")).ActualWidth;
                Assert(Math.Abs(elapsed-seekWidth*87/222)<1,"timeline progress");
                var originalSize=(music.W,music.H);
                music.W=306/Area.Width;music.H=118/Area.Height;
                musicTile.Place();musicTile.UpdateLayout();
                Snapshot(musicTile.Face,Path.Combine(folder,"player-small.png"));
                Assert(play.ActualWidth==play.ActualHeight && artBox.ActualWidth==artBox.ActualHeight,"small player distortion");
                (music.W,music.H)=originalSize;
                musicTile.Place();
                card.Display(new Track(),Current,music);
                Assert(!slider.IsEnabled && !mute.IsEnabled && clicked.EndsWith("VolumeMute"),"no audio target fallback");
                Assert(!((System.Windows.Controls.Button)card.FindName("Play")).IsEnabled,"no-session fallback");
            }
            Assert(viz.Variant==(mode=="Bars"?"Default":mode),"shape inspector");
        }
        var detail=Path.Combine(folder,"variants.json");
        Current.Save(detail);
        Assert(Preset.Read(detail).Items.Last().Variant=="Ring","variant round trip");
        while(undo.Count>priorEdits)History(false);
        Assert(Current.Items.Count==5 && Current.Items.Last().OffsetHours==1,"restore scene after media demo");
        log.AppendLine("Music and visualizer insertion, inspector, variants, persistence and undo OK");
        log.AppendLine("Studio group move, snap, resize, undo, zoom, theme scope, clean preview OK");
        Save(this, new RoutedEventArgs());
        Assert(!editing && !ready, "save should release Studio controls");
        foreach (var screen in displays.Take(2))
        {
            var area = Desktop.Area(screen);
            log.AppendLine($"{screen.DeviceName} work {area}");
            var stored = Preset.Read(FileFor(screen.DeviceName));
            Assert(stored.Items.Select(i=>i.Id).SequenceEqual(saved[screen.DeviceName].Items.Select(i=>i.Id)),"IDs after reopen");
            if(screen.DeviceName==primary)Assert(stored.Items.Last().OffsetHours==1 && stored.Items.Last().Style?.Accent=="#DBCAFF","clock styling");
            Assert(stored.Items.Count(i => i.Visible) == tiles.Count(t => t.Monitor == screen.DeviceName), "visibility");
            foreach (var tile in tiles.Where(t => t.Monitor == screen.DeviceName))
            {
                tile.UpdateLayout();
                var rect = Desktop.Actual(tile.Handle);
                var intended = tile.Item.Bounds(area);
                var above = shell != 0 && Desktop.Above(tile.Handle, shell);
                log.AppendLine($"  {tile.Item.Kind} {rect} above shell {above}");
                Assert(Math.Abs(rect.Left - intended.Left) < 2 && Math.Abs(rect.Top - intended.Top) < 2 &&
                    Math.Abs(rect.Height - intended.Height) < 2 && Math.Abs(rect.Width - intended.Width) < 2, "monitor placement " + rect + " vs " + intended);
                Assert(shell == 0 || above, "under shell");
                Snapshot(tile, Path.Combine(folder, (screen.Primary ? "main-" : "other-") + tile.Item.Kind + ".png"));
            }
        }
        var focus = tiles.First(t => t.Item.Kind == "Focus");
        var run = (System.Windows.Controls.Button)focus.FindName("Run");
        run.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Assert(Timer.Running, "timer start");
        Edit();
        Cancel(this, new RoutedEventArgs());
        Assert(Timer.Running, "timer lost");
        Timer.Reset(); Refresh();
        Edit();
        LoadLayout(Path.Combine(Program.Library,"Wallpaper.json"));
        void Insert(string kind)=>Command(new System.Windows.Controls.Button{Tag=kind},new RoutedEventArgs());
        Insert("Text");var title=Selected!;
        Caption.Text="Morning";StyleName.Text="Spring";StoreStyle(this,new RoutedEventArgs());
        Assert(OffsetRow.Visibility==Visibility.Collapsed,"custom labels have no time offset");
        DataInput.SelectedItem="Time";
        Assert(OffsetRow.Visibility==Visibility.Visible,"bound time offset");
        DataInput.SelectedIndex=0;
        Insert("Shape");var panel=Selected!;
        NamedStyle.SelectedItem="Spring";Accent.Text="#67A897";
        Assert(Current.Resolve(title).Accent=="#67A897" && Current.Accent!="#67A897","shared style editing");
        Select(title,true);SetGroup(false);
        var child=title.Group;
        Insert("Dial");var dial=Selected!;
        Variant.SelectedItem="Ring";DataInput.SelectedItem="Volume";
        Assert(OutputNotice.Visibility==Visibility.Visible,"volume dial must disclose playback capture");
        Variant.SelectedIndex=0;
        Assert(dial.Input=="" && OutputNotice.Visibility==Visibility.Collapsed,"unused volume input retained");
        Select(title,true);SetGroup(false);
        Assert(title.Group.EndsWith("/"+child) && panel.Group==title.Group && Family(dial).Count()==3,"nested groups");
        var outer=LayerPanel.Children.OfType<System.Windows.Controls.Expander>().Single();
        var branch=((System.Windows.Controls.StackPanel)outer.Content).Children.OfType<System.Windows.Controls.Expander>().Single();
        branch.IsExpanded=false;
        Select(dial);
        outer=LayerPanel.Children.OfType<System.Windows.Controls.Expander>().Single();
        branch=((System.Windows.Controls.StackPanel)outer.Content).Children.OfType<System.Windows.Controls.Expander>().Single();
        Assert(!branch.IsExpanded,"nested collapse lost on sibling selection");
        ((System.Windows.Controls.Button)branch.Header).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Assert(group.SetEquals(new[]{title.Id,panel.Id}),"nested selection crossed a group boundary");
        Select(dial,true);
        Shot("Layer tree");
        Command(cloneButton,new RoutedEventArgs());
        Assert(Family(title).Count()==3 && Family(Selected!).Count()==3,"independent group copy");
        SetGroup(true);
        Assert(Selected!.Group=="","ungroup outer");
        var composition=Path.Combine(folder,"groups.json");
        Current.Save(composition);
        Assert(Preset.Read(composition).Items.Single(i=>i.Id==title.Id).Group==title.Group,"group persistence");
        log.AppendLine("Layer styles, nested grouping, duplicate, ungroup and persistence OK");
        foreach(var file in TemplatesOnDisk.Where(path=>Preset.Read(path).Version==4))
        {
            LoadLayout(file);
            var name=Path.GetFileNameWithoutExtension(file);
            if(name=="Signal Desk")Select(Current.Items.First(i=>i.Input=="Volume"));
            foreach(var t in tiles)t.UpdateLayout();
            UpdateLayout();
            UpdateSong(demo);for(int i=0;i<5;i++)DrawAudio(bins,wave);
            foreach(var t in tiles)t.UpdateLayout();
            Assert(tiles.Count(t=>t.Monitor==monitor)==Current.Items.Count(i=>i.Visible),"tile count");
            Snapshot(this,Path.Combine(folder,name+" Studio.png"));
            if(name=="Signal Desk")
            {
                var oldWidth=Width;var oldHeight=Height;
                Width=MinWidth;Height=MinHeight;
                Shot("Small Studio");
                Assert(Viewport.ActualWidth>=400 && Viewport.ActualHeight>=180,"small canvas obstructed");
                Width=oldWidth;Height=oldHeight;
                UpdateLayout();
            }
            var visual=new DrawingVisual();
            var area=Area;
            using(var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(23,26,30)),null,new Rect(0,0,area.Width,area.Height));
                foreach(var tile in tiles.Where(t=>t.Monitor==monitor))
                    dc.DrawRectangle(new VisualBrush(tile.Face){Stretch=Stretch.Fill,AutoLayoutContent=false},null,
                        tile.Item.Bounds(new Rect(0,0,area.Width,area.Height)));
            }
            var frame=new System.Windows.Media.Imaging.RenderTargetBitmap((int)area.Width,(int)area.Height,96,96,PixelFormats.Pbgra32);
            frame.Render(visual);
            Encode(frame,Path.Combine(folder,name+".png"));
            Current.Save(Path.Combine(folder,name+".json"));
            log.AppendLine($"{name} rendered and round-tripped · {Current.Items.Count} layers");
        }
        Cancel(this,new RoutedEventArgs());
        File.WriteAllText(Path.Combine(folder, "report.txt"), log.ToString());
    }

    static void Snapshot(FrameworkElement window, string path)
    {
        var output = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        output.Render(window);
        Encode(output,path);
    }
    static void Encode(System.Windows.Media.Imaging.BitmapSource output,string path)
    {
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(output));
        using var stream = File.Create(path);
        png.Save(stream);
    }
    // Render only our own windows at the positions measured on each work area.
    void CaptureLayers(string folder)
    {
        foreach(var screen in displays)
        {
            var area=Desktop.Area(screen);
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())
            {
                foreach(var tile in tiles.Where(t=>t.Monitor==screen.DeviceName).Reverse())
                {
                    var rect=Desktop.Actual(tile.Handle);
                    rect.Offset(-area.Left,-area.Top);
                    dc.DrawRectangle(new VisualBrush(tile) { Stretch=Stretch.Fill },null,rect);
                }
            }
            var output=new System.Windows.Media.Imaging.RenderTargetBitmap((int)area.Width,(int)area.Height,96,96,PixelFormats.Pbgra32);
            output.Render(visual);
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(output));
            using var file=File.Create(Path.Combine(folder,displayKeys[screen.DeviceName]+".png"));
            encoder.Save(file);
        }
    }
    public async void CheckOutput(string folder)
    {
        Dispatcher.VerifyAccess();
        try
        {
            var scene=Current;
            scene.Items.Clear();
            scene.Items.Add(new Item{Kind="Music",X=.62,Y=.1,W=.33,H=.25});
            scene.Items.Add(new Item{Kind="Visualizer",X=0,Y=.82,W=1,H=.18});
            probe=true;
            Rebuild();
            await System.Threading.Tasks.Task.Delay(3000);
            using var proc=System.Diagnostics.Process.GetCurrentProcess();
            var start=proc.TotalProcessorTime;
            var wall=System.Diagnostics.Stopwatch.StartNew();
            var shape=tiles.Single(t=>t.Shape!=null).Shape!;
            double input=0,height=0,waveHeight=0;
            var waveMeter=new AudioShape();
            waveMeter.Configure(new Item{Kind="Visualizer",Variant="Wave"},Brushes.White);
            waveMeter.Measure(shape.RenderSize);waveMeter.Arrange(new Rect(shape.RenderSize));
            int measured=0;
            if(spectrum!=null)spectrum.Frame+=(bins,wave)=>{
                measured++;
                input+=wave.Max(x=>Math.Abs(x));
                height+=shape.Tallest;
                waveMeter.Update(bins,wave);
                waveHeight+=waveMeter.Tallest;
            };
            if(spectrum?.Active==true)await System.Threading.Tasks.Task.Delay(20000);
            proc.Refresh();
            var result=$"Manager ready {player?.Ready}, session {player?.Connected}, capturing {spectrum?.Active} ({spectrum?.Status}), frames {spectrum?.Frames}, CPU {100*(proc.TotalProcessorTime-start).TotalSeconds/wall.Elapsed.TotalSeconds:F3}%, WS {proc.WorkingSet64/1e6:F1} MB";
            result+=$", app volume available {Song.Volume.HasValue}, cover {Song.Cover?.PixelWidth} x {Song.Cover?.PixelHeight}";
            if(measured>0)result+=$", {measured} measured frames, mean input peak {input/measured:F5}, mean tallest bar {height/measured:P1}, mean wave peak {waveHeight/measured:P1}";
            var first=spectrum ?? throw new Exception("Missing output analyzer");
            if(!first.Active)throw new Exception(first.Status);
            scene.Items[1].Visible=false;
            Rebuild();
            if(spectrum!=null||first.Active||!first.BuffersEmpty||player==null)throw new Exception("Music alone must not capture audio");
            scene.Items.Add(new Item{Kind="Dial",Variant="Ring",Input="Volume",X=.1,Y=.1,W=.15,H=.25});
            Rebuild();
            if(spectrum?.Active!=true)throw new Exception("Output dial did not resume analysis");
            SyncMedia(false,monitor);
            if(player!=null||spectrum!=null)throw new Exception("Covered display kept media active");
            Refresh();
            if(spectrum?.Active!=true)throw new Exception("Output did not resume");
            SyncMedia(true,null);
            if(player!=null||spectrum!=null)throw new Exception("Media still active during sleep");
            File.WriteAllText(Path.Combine(folder,"output.txt"),result+"; hide, buffer clear, dial, cover, resume and suspension OK");
        }
        catch(Exception ex){File.WriteAllText(Path.Combine(folder,"failure.txt"),ex.ToString());}
        finally {Quit();}
    }
    public void MeasureFrames(string folder)
    {
        Edit();
        var times=new System.Collections.Generic.List<double>();
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        var previous=TimeSpan.MinValue;
        void Render(object? sender,EventArgs e)
        {
            var timestamp=((RenderingEventArgs)e).RenderingTime;
            if(timestamp==previous)return;
            previous=timestamp;
            times.Add(elapsed.Elapsed.TotalMilliseconds);
        }
        CompositionTarget.Rendering+=Render;
        var transition=new System.Windows.Media.Animation.DoubleAnimation(.80,1,TimeSpan.FromMilliseconds(400))
            { AutoReverse=true,RepeatBehavior=new System.Windows.Media.Animation.RepeatBehavior(4) };
        var limit=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(3.3) };
        limit.Tick+=(_,_)=>{
            limit.Stop();
            CompositionTarget.Rendering-=Render;
            var intervals=times.Zip(times.Skip(1),(a,b)=>b-a).Order().ToArray();
            var p95=intervals.Length==0?0:intervals[(int)(.95*intervals.Length)];
            File.WriteAllText(Path.Combine(folder,"frames.txt"),$"{times.Count} distinct WPF rendering timestamps over {elapsed.Elapsed.TotalSeconds:F2}s, {times.Count/elapsed.Elapsed.TotalSeconds:F1} Hz, p95 {p95:F1} ms");
            Quit();
        };
        limit.Start();
        if(SystemParameters.ClientAreaAnimation)BeginAnimation(OpacityProperty,transition);
    }
    public async void Soak(string folder,int seconds=1800)
    {
        using var process=System.Diagnostics.Process.GetCurrentProcess();
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        var path=Path.Combine(folder,"samples.csv");
        File.WriteAllText(path,"phase,seconds,cpuSeconds,working,private,peakWorking,covered,tiles\n");
        void Sample(string phase)
        {
            process.Refresh();
            File.AppendAllText(path,FormattableString.Invariant($"{phase},{elapsed.Elapsed.TotalSeconds:F3},{process.TotalProcessorTime.TotalSeconds:F5},{process.WorkingSet64},{process.PrivateMemorySize64},{process.PeakWorkingSet64},{Integration.Fullscreen()},{tiles.Count}\n"));
        }
        await System.Threading.Tasks.Task.Delay(6000);
        Sample("cold");
        Edit();
        await System.Threading.Tasks.Task.Delay(4000);
        Sample("open");
        var panel=new WeakReference(Viewport);
        Cancel(this,new RoutedEventArgs());
        await System.Threading.Tasks.Task.Delay(5000);
        var start=elapsed.Elapsed;
        Sample("idle");
        while(elapsed.Elapsed-start<TimeSpan.FromSeconds(seconds))
        {
            await System.Threading.Tasks.Task.Delay(15000);
            Sample("idle");
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        File.WriteAllText(Path.Combine(folder,"released.txt"),$"Editor controls released: {!panel.IsAlive}");
        Quit();
    }
    public void IdleCheck(string folder,int seconds)
    {
        Directory.CreateDirectory(folder);
        var p = System.Diagnostics.Process.GetCurrentProcess();
        var start = TimeSpan.Zero;
        var wall = new System.Diagnostics.Stopwatch();
        var sample = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        sample.Tick += (_, _) =>
        {
            p.Refresh();
            if (!wall.IsRunning)
            {
                start = p.TotalProcessorTime;
                wall.Start();
                sample.Interval = TimeSpan.FromSeconds(seconds);
                File.WriteAllText(Path.Combine(folder,"ready.txt"), $"Editor initialized: {ready}, editing: {editing}, visible tiles: {tiles.Count}, fullscreen: {Integration.Fullscreen()}");
                return;
            }
            sample.Stop();
            var cpusec = (p.TotalProcessorTime - start).TotalSeconds;
            File.WriteAllText(Path.Combine(folder, "idle.txt"), $"{wall.Elapsed.TotalSeconds:F2} s, {cpusec:F4} CPU seconds, {cpusec / wall.Elapsed.TotalSeconds * 100:F3}% of one core, working set {p.WorkingSet64 / 1048576d:F1} MiB, private {p.PrivateMemorySize64 / 1048576d:F1} MiB");
            CaptureLayers(folder);
            Quit();
        };
        sample.Start();
    }

}
