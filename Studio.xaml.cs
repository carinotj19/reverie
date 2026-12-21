using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Microsoft.Win32;

partial class Studio : Window
{
    const string Hint = "Ctrl+click to group  ·  Drag corner to resize  ·  Wheel to zoom  ·  Middle drag to pan";
    readonly string directory;
    readonly Dictionary<string, Preset> saved = new();
    readonly Dictionary<string, Preset> layouts = new();
    readonly DispatcherTimer tick = new();
    readonly List<Tile> tiles = new();
    readonly Forms.NotifyIcon? tray;
    Forms.Screen[] displays = [];
    string monitor = "";
    bool loading = true, exiting, editing;
    internal readonly Focus Timer = new();
    public bool Testing { get; }
    internal Item? Selected { get; private set; }
    Preset Current => layouts[monitor];
    readonly Dictionary<string,string> displayKeys = new();
    string FileFor(string device) => Path.Combine(directory, displayKeys[device] + ".json");
    string ShortcutFile => Path.Combine(directory, "shortcuts.txt");
    Integration? integration;
    bool ready, sleeping;
    string notice = Hint;
    Look AppearanceTarget => group.Count!=1 ? Current : Current.Resolve(Selected!);
    readonly Dictionary<(string,Guid),Focus> personal = new();
    internal Focus SessionFor(string screen,Item item)
    {
        if (item.OwnMinutes is not int minutes) return Timer;
        if (!personal.TryGetValue((screen,item.Id),out var f))
            personal[(screen,item.Id)]=f=new Focus();
        if (!f.Running && f.Minutes!=minutes && (f.Seconds==0 || f.Seconds==60*f.Minutes)) f.Reset(minutes);
        return f;
    }
    string[] TemplatesOnDisk => Directory.GetFiles(Program.Library, "*.json").Order().ToArray();
    static Preset Empty() => new()
    {
        Version = 2,
        Items = new[] { "Artwork", "Clock", "Focus", "Companion" }.Select((kind, index) =>
        new Item { Kind = kind, X = .07 + index * .19, Y = .33, W = .18, H = .32, Visible = false }).ToList()
    };

    public Studio(string directory, bool test)
    {
        this.directory = directory;
        Testing = test;
        tick.Tick += (_, _) => Refresh();
        Displays();
        if (!Testing)
        {
            tray = new Forms.NotifyIcon
            {
                Text = "Reverie · Double-click to edit",
                Icon = System.Drawing.SystemIcons.Application,
                ContextMenuStrip = new Forms.ContextMenuStrip(),
                Visible = true
            };
            tray.DoubleClick += (_, _) => Edit();
            tray.ContextMenuStrip.Items.Add("Edit layout…", null, (_, _) => Edit());
            tray.ContextMenuStrip.Items.Add("Start / pause focus", null, (_, _) => { Timer.Toggle(DateTimeOffset.Now); Refresh(); });
            tray.ContextMenuStrip.Items.Add("Reset focus", null, (_, _) => { Timer.Reset(); Refresh(); });
            tray.ContextMenuStrip.Items.Add("Exit Reverie", null, (_, _) => Quit());
            SystemEvents.DisplaySettingsChanged += DisplayChange;
            SystemEvents.TimeChanged += TimeChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
            integration = new Integration(HandleEvent);
            var keys = integration.Keys;
            try { if (File.Exists(ShortcutFile) && File.ReadAllLines(ShortcutFile) is { Length: 2 } savedKeys) keys=savedKeys; }
            catch (IOException ex) { notice=ex.Message; }
            var conflict=integration.Register(keys);
            if (conflict!="") notice=conflict;
            tray.ContextMenuStrip.Items.Add("Recover windows", null, (_,_)=>RecoverWindows());
        }
    }

    TranslateTransform Pan => (TranslateTransform)Board.RenderTransform;
    Button UndoButton => (Button)EditorHost.Template.FindName(nameof(UndoButton),EditorHost);
    Button RedoButton => (Button)EditorHost.Template.FindName(nameof(RedoButton),EditorHost);
    Button PreviewButton => (Button)EditorHost.Template.FindName(nameof(PreviewButton),EditorHost);
    DockPanel Workspace => (DockPanel)EditorHost.Template.FindName(nameof(Workspace),EditorHost);
    Button Fit => (Button)EditorHost.Template.FindName(nameof(Fit),EditorHost);
    Button Snap => (Button)EditorHost.Template.FindName(nameof(Snap),EditorHost);
    ComboBox Screens => (ComboBox)EditorHost.Template.FindName(nameof(Screens),EditorHost);
    TextBlock Dimensions => (TextBlock)EditorHost.Template.FindName(nameof(Dimensions),EditorHost);
    Border Shelf => (Border)EditorHost.Template.FindName(nameof(Shelf),EditorHost);
    UniformGrid Library => (UniformGrid)EditorHost.Template.FindName(nameof(Library),EditorHost);
    TextBlock Tip => (TextBlock)EditorHost.Template.FindName(nameof(Tip),EditorHost);
    Grid Viewport => (Grid)EditorHost.Template.FindName(nameof(Viewport),EditorHost);
    Canvas Board => (Canvas)EditorHost.Template.FindName(nameof(Board),EditorHost);
    Border Inspector => (Border)EditorHost.Template.FindName(nameof(Inspector),EditorHost);
    TextBlock InspectorTitle => (TextBlock)EditorHost.Template.FindName(nameof(InspectorTitle),EditorHost);
    StackPanel LayerPanel => (StackPanel)EditorHost.Template.FindName(nameof(LayerPanel),EditorHost);
    Border LayerRail => (Border)EditorHost.Template.FindName(nameof(LayerRail),EditorHost);
    StackPanel Properties => (StackPanel)EditorHost.Template.FindName(nameof(Properties),EditorHost);
    UniformGrid Grouping => (UniformGrid)EditorHost.Template.FindName(nameof(Grouping),EditorHost);
    StackPanel SingleLayer => (StackPanel)EditorHost.Template.FindName(nameof(SingleLayer),EditorHost);
    UniformGrid LayerActions => (UniformGrid)EditorHost.Template.FindName(nameof(LayerActions),EditorHost);
    Button ToggleVisible => (Button)EditorHost.Template.FindName(nameof(ToggleVisible),EditorHost);
    Button ToggleLock => (Button)EditorHost.Template.FindName(nameof(ToggleLock),EditorHost);
    DockPanel OffsetRow => (DockPanel)EditorHost.Template.FindName(nameof(OffsetRow),EditorHost);
    ComboBox Offset => (ComboBox)EditorHost.Template.FindName(nameof(Offset),EditorHost);
    StackPanel Images => (StackPanel)EditorHost.Template.FindName(nameof(Images),EditorHost);
    ComboBox Mask => (ComboBox)EditorHost.Template.FindName(nameof(Mask),EditorHost);
    Slider PanX => (Slider)EditorHost.Template.FindName(nameof(PanX),EditorHost);
    Slider PanY => (Slider)EditorHost.Template.FindName(nameof(PanY),EditorHost);
    Slider Zoom => (Slider)EditorHost.Template.FindName(nameof(Zoom),EditorHost);
    DockPanel Session => (DockPanel)EditorHost.Template.FindName(nameof(Session),EditorHost);
    CheckBox Own => (CheckBox)EditorHost.Template.FindName(nameof(Own),EditorHost);
    ComboBox Duration => (ComboBox)EditorHost.Template.FindName(nameof(Duration),EditorHost);
    DockPanel InputRow => (DockPanel)EditorHost.Template.FindName(nameof(InputRow),EditorHost);
    ComboBox DataInput => (ComboBox)EditorHost.Template.FindName(nameof(DataInput),EditorHost);
    TextBox Caption => (TextBox)EditorHost.Template.FindName(nameof(Caption),EditorHost);
    DockPanel ValueRow => (DockPanel)EditorHost.Template.FindName(nameof(ValueRow),EditorHost);
    Slider Amount => (Slider)EditorHost.Template.FindName(nameof(Amount),EditorHost);
    DockPanel ToneRow => (DockPanel)EditorHost.Template.FindName(nameof(ToneRow),EditorHost);
    ComboBox Tone => (ComboBox)EditorHost.Template.FindName(nameof(Tone),EditorHost);
    ComboBox Variant => (ComboBox)EditorHost.Template.FindName(nameof(Variant),EditorHost);
    CheckBox Album => (CheckBox)EditorHost.Template.FindName(nameof(Album),EditorHost);
    StackPanel AudioOptions => (StackPanel)EditorHost.Template.FindName(nameof(AudioOptions),EditorHost);
    TextBlock OutputNotice => (TextBlock)EditorHost.Template.FindName(nameof(OutputNotice),EditorHost);
    Slider AudioSensitivity => (Slider)EditorHost.Template.FindName(nameof(AudioSensitivity),EditorHost);
    Slider AudioSmoothing => (Slider)EditorHost.Template.FindName(nameof(AudioSmoothing),EditorHost);
    StackPanel SpacingOptions => (StackPanel)EditorHost.Template.FindName(nameof(SpacingOptions),EditorHost);
    Slider AudioThickness => (Slider)EditorHost.Template.FindName(nameof(AudioThickness),EditorHost);
    Slider AudioGap => (Slider)EditorHost.Template.FindName(nameof(AudioGap),EditorHost);
    StackPanel AudioFinish => (StackPanel)EditorHost.Template.FindName(nameof(AudioFinish),EditorHost);
    Slider AudioHeight => (Slider)EditorHost.Template.FindName(nameof(AudioHeight),EditorHost);
    CheckBox Gradient => (CheckBox)EditorHost.Template.FindName(nameof(Gradient),EditorHost);
    Slider Angle => (Slider)EditorHost.Template.FindName(nameof(Angle),EditorHost);
    ComboBox NamedStyle => (ComboBox)EditorHost.Template.FindName(nameof(NamedStyle),EditorHost);
    TextBox StyleName => (TextBox)EditorHost.Template.FindName(nameof(StyleName),EditorHost);
    CheckBox Individual => (CheckBox)EditorHost.Template.FindName(nameof(Individual),EditorHost);
    TextBlock ThemeHeading => (TextBlock)EditorHost.Template.FindName(nameof(ThemeHeading),EditorHost);
    UniformGrid Palettes => (UniformGrid)EditorHost.Template.FindName(nameof(Palettes),EditorHost);
    Button AccentChip => (Button)EditorHost.Template.FindName(nameof(AccentChip),EditorHost);
    Button SurfaceChip => (Button)EditorHost.Template.FindName(nameof(SurfaceChip),EditorHost);
    Button InkChip => (Button)EditorHost.Template.FindName(nameof(InkChip),EditorHost);
    TextBox Accent => (TextBox)EditorHost.Template.FindName(nameof(Accent),EditorHost);
    TextBox Surface => (TextBox)EditorHost.Template.FindName(nameof(Surface),EditorHost);
    TextBox Ink => (TextBox)EditorHost.Template.FindName(nameof(Ink),EditorHost);
    ComboBox Typeface => (ComboBox)EditorHost.Template.FindName(nameof(Typeface),EditorHost);
    Slider Alpha => (Slider)EditorHost.Template.FindName(nameof(Alpha),EditorHost);
    Slider Corners => (Slider)EditorHost.Template.FindName(nameof(Corners),EditorHost);
    CheckBox Animate => (CheckBox)EditorHost.Template.FindName(nameof(Animate),EditorHost);
    ComboBox Templates => (ComboBox)EditorHost.Template.FindName(nameof(Templates),EditorHost);
    TextBox OpenKey => (TextBox)EditorHost.Template.FindName(nameof(OpenKey),EditorHost);
    TextBox EditKey => (TextBox)EditorHost.Template.FindName(nameof(EditKey),EditorHost);

    void EnsureEditor()
    {
        if(ready)return;
        loading=true;
        InitializeComponent();
        EditorHost.Template=(ControlTemplate)Resources["EditorTemplate"];
        EditorHost.ApplyTemplate();
        Board.RenderTransform=new TranslateTransform();
        if(!snap){snap=true;ToggleSnap(this,new RoutedEventArgs());}
        Tone.ItemsSource=new[]{"Ink","Accent","Surface"};
        Mask.ItemsSource = Preset.Masks;
        Duration.ItemsSource = Enumerable.Range(1, 90);
        Typeface.DropDownOpened+=(_,_)=>{
            if(Typeface.ItemsSource!=null)return;
            loading=true;
            Typeface.Items.Clear();
            Typeface.ItemsSource=Fonts.SystemFontFamilies.Select(f=>f.Source).Append(AppearanceTarget.Font).Distinct().Order().ToArray();
            Typeface.SelectedItem=AppearanceTarget.Font;
            loading=false;
        };
        Templates.ItemsSource = new[] { "Load preset…" }.Concat(TemplatesOnDisk.Select(Path.GetFileNameWithoutExtension));
        InitWorkspace();
        Tip.Text = notice;

        Offset.ItemsSource=Enumerable.Range(-23,47);
        ready=true;
        DisplayControls();
    }

    void ShowFont(string font)
    {
        if(Typeface.ItemsSource==null && !Typeface.Items.Contains(font))Typeface.Items.Add(font);
        Typeface.SelectedItem=font;
    }

    void HandleEvent(int code)
    {
        Dispatcher.InvokeAsync(() => {
            if(exiting)return;
            if(code==1)Edit();
            if(code==2){if(editing)Cancel(this,new RoutedEventArgs());else Edit();}
            if(code==3){Displays();Rebuild();}
            if(code==4)Refresh();
        });
    }
    void RecoverWindows()
    {
        Displays();Rebuild();Edit();
        Desktop.PlaceEditor(new WindowInteropHelper(this).Handle,Desktop.Area(displays[0]));
    }
    void DisplayChange(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() => { if (!exiting) { Displays(); Rebuild(); } });
    void TimeChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(Refresh);
    void PowerChanged(object? sender, PowerModeChangedEventArgs e) => Dispatcher.InvokeAsync(() => {
        if(e.Mode==PowerModes.Suspend)sleeping=true;
        if(e.Mode==PowerModes.Resume)sleeping=false;
        Refresh();
    });
    void Displays()
    {
        loading = true;
        displays = Forms.Screen.AllScreens.OrderByDescending(x => x.Primary).ThenBy(x => x.DeviceName).ToArray();
        foreach (var screen in displays)
        {
            var id = screen.DeviceName;
            var identity=Integration.DisplayKey(id);
            if (displayKeys.TryGetValue(id,out var prior) && prior==identity && saved.ContainsKey(id)) continue;
            if(prior!=null && prior!=identity)
            {
                undo.Clear();redo.Clear();
                foreach(var key in personal.Keys.Where(k=>k.Item1==id).ToArray())personal.Remove(key);
            }
            displayKeys[id]=identity;
            var file = FileFor(id);
            var p = Empty();
            try
            {
                var legacy=Path.Combine(directory,string.Concat(id.Where(char.IsLetterOrDigit))+".json");
                if (File.Exists(file)||File.Exists(file+".bak")) p=Preset.Recover(file);
                else if(File.Exists(legacy)) p=Preset.Read(legacy);
                else if (screen.Primary) p = Preset.Read(Path.Combine(Program.Library, "Wallpaper.json"));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or ArgumentException or FormatException or System.Runtime.InteropServices.COMException or OverflowException)
            {
                notice = "Could not load this preset. Choose a local image or import another layout. " + ex.Message;
                p.Items[1].Visible = p.Items[2].Visible = true;
            }
            saved[id] = p;
            layouts[id] = p.Copy();
        }
        if (!displays.Any(d=>d.DeviceName==monitor)) monitor=displays[0].DeviceName;
        if(ready){ResetView();DisplayControls();}
        else loading=false;
    }
    void DisplayControls()
    {
        loading=true;
        Screens.ItemsSource = displays.Select((s, i) => "Display " + (i + 1) + (s.Primary ? " •" : "")).ToArray();
        Screens.SelectedIndex = Math.Max(0, Array.FindIndex(displays, d => d.DeviceName == monitor));
        monitor = displays[Screens.SelectedIndex].DeviceName;
        loading = false;
        Select(Current.Items.FirstOrDefault(i=>i.Visible)??Current.Items[0]);
    }

    public void Start()
    {
        Timer.Reset(Current.Minutes);
        if (!File.Exists(FileFor(monitor)) || notice != Hint) Edit();
        else Rebuild();
    }
    internal void Edit(string? device = null, Item? instance = null)
    {
        EnsureEditor();
        if (!editing) {
            undo.Clear();redo.Clear();
            if(integration!=null){OpenKey.Text=integration.Keys[0];EditKey.Text=integration.Keys[1];}
        }
        if (!editing)
        {
            editing = true;
            HistoryState();
            var index = Array.FindIndex(displays, d => d.DeviceName == device);
            if (index >= 0) Screens.SelectedIndex = index;
            Rebuild();
        }
        if(instance!=null)
        {
            var target=Array.FindIndex(displays,d=>d.DeviceName==device);
            if(target>=0)Screens.SelectedIndex=target;
            if(Current.Items.Contains(instance))Select(instance);
        }
        bool first = !IsLoaded;
        if(Testing)
        {
            ShowActivated=false;
            var target=Desktop.Area(displays.Length>1?displays[1]:displays[0]);
            WindowStartupLocation=WindowStartupLocation.Manual;
            Left=target.Left+16;
            Top=target.Top+16;
        }
        Show();
        if(first) Desktop.PlaceEditor(new WindowInteropHelper(this).Handle,Desktop.Area(displays.Length>1?displays[1]:displays[0]));
        if(WindowState==WindowState.Minimized)WindowState=beforeMinimize;
        if(!Testing)Activate();
    }

    internal System.Windows.Media.Imaging.BitmapSource Artwork(string path,int side)
    {
        var existing=tiles.FirstOrDefault(t=>t.LoadedPath==path && t.Image!=null && t.LoadedSide>=side);
        return existing?.Image??Preset.Decode(path,side);
    }
    void Rebuild()
    {
        var unused = tiles.ToList();
        tiles.Clear();
        foreach (var display in displays)
        {
            var p = layouts[display.DeviceName];
            var editHere = editing && monitor == display.DeviceName;
            var list = p.Items.Where(i => i.Visible);
            // Passive windows are inserted immediately above the shell, one by one.
            foreach (var item in editHere ? list : list.Reverse())
            {
                var tile = unused.FirstOrDefault(t => ReferenceEquals(t.Item, item) && t.WorkArea == Desktop.Area(display));
                if (tile == null) tile = new Tile(this, item, p, display);
                else unused.Remove(tile);
                tiles.Add(tile);
                tile.Present(editHere);
            }
        }
        foreach (var t in unused) t.Close();
        DrawBoard();
        Refresh();
    }
    public void Refresh()
    {
        tick.Stop();
        var now = DateTimeOffset.Now;
        bool paused=sleeping || integration?.DisplayOff==true || exiting;
        var covered=editing||Testing||paused ? null : Integration.Fullscreen();
        SyncMedia(paused,covered);
        if(paused)return;
        foreach(var key in personal.Keys.ToArray())
            if(!layouts[key.Item1].Items.Any(i=>i.Id==key.Item2 && i.OwnMinutes!=null) && !editing) personal.Remove(key);
        bool running=false;
        foreach(var f in personal.Values.Append(Timer))
        {
            if(f.Update(now) && !Testing)
            {
                System.Media.SystemSounds.Asterisk.Play();
                tray?.ShowBalloonTip(4000,"Focus complete","Time for a break.",Forms.ToolTipIcon.Info);
            }
            running |= f.Running;
        }

        foreach(var tile in tiles)if(tile.Monitor!=covered)tile.Tick(now);
        if(!running && !tiles.Any(t=>t.Item.Kind=="Clock" || (t.Item.Kind=="Dial" && t.Item.Variant=="Default") ||
            t.Item.Input is "Time" or "Hour" or "Minute" or "Date" or "Weekday" or "Month" or "Year" or "Day elapsed" or "Hour elapsed"))return;
        tick.Interval=TimeSpan.FromMilliseconds(running?1000:(60-now.Second)*1000-now.Millisecond+10);
        tick.Start();
    }
    internal void Select(Item item, bool extend=false)
    {
        loading = true;
        Selected = item;
        if(!extend) group.Clear();
        group.Add(item.Id);
        Individual.IsChecked=item.Style!=null;
        Animate.IsChecked=Current.Motion;
        Offset.SelectedItem=item.OffsetHours;
        Own.IsChecked=item.OwnMinutes!=null;
        Images.Visibility = item.Definition.File ? Visibility.Visible : Visibility.Collapsed;
        bool music=item.Kind=="Music", audio=item.Kind=="Visualizer";
        var def=item.Definition;
        Variant.Visibility=def.Variants.Length>0?Visibility.Visible:Visibility.Collapsed;

        DataInput.ItemsSource=new[]{item.Kind=="Dial"?"Fixed":"Custom text"}.Concat(def.Inputs);
        if(item.Input=="")DataInput.SelectedIndex=0;else DataInput.SelectedItem=item.Input;
        Caption.Text=item.Caption;Amount.Value=item.Value;Angle.Value=item.Angle;
        Tone.SelectedItem=item.Tone;
        ToneRow.Visibility=item.Kind is "Text" or "Shape" or "Dial"?Visibility.Visible:Visibility.Collapsed;
        PrimitiveRows(item);
        NamedStyle.ItemsSource=new[]{"Display theme"}.Concat(Current.Styles.Keys);
        NamedStyle.SelectedIndex=item.StyleKey==""?0:1+Current.Styles.Keys.ToList().IndexOf(item.StyleKey);
        StyleName.Text="";
        Album.Visibility=music?Visibility.Visible:Visibility.Collapsed;
        AudioFinish.Visibility=AudioOptions.Visibility=audio?Visibility.Visible:Visibility.Collapsed;
        Variant.ItemsSource=def.Variants;
        if(item.Variant=="Default")Variant.SelectedIndex=0;else Variant.SelectedItem=item.Variant;
        Album.IsChecked=item.AlbumColors;Gradient.IsChecked=item.Gradient;
        AudioSensitivity.Value=item.Sensitivity;AudioSmoothing.Value=item.Smoothing;
        AudioThickness.Value=item.Thickness;AudioGap.Value=item.Gap;AudioHeight.Value=item.GainHeight;
        Session.Visibility = item.Kind == "Focus" ? Visibility.Visible : Visibility.Collapsed;
        Mask.SelectedItem = item.Mask;
        PanX.Value = item.CropX;
        PanY.Value = item.CropY;
        Zoom.Value = item.Zoom;
        Templates.SelectedIndex = 0;
        Duration.SelectedItem = item.OwnMinutes ?? Current.Minutes;
        ShowFont(AppearanceTarget.Font);
        Alpha.Value = AppearanceTarget.Opacity;
        Corners.Value = AppearanceTarget.Radius;
        UpdateColors();
        loading = false;
        Layers();
        Redraw();
    }
    void Redraw()
    {
        foreach (var t in tiles.Where(t => t.Monitor == monitor)) t.RefreshLook();
        DrawBoard();
    }
    void UpdateColors()
    {
        Accent.Text = AppearanceTarget.Accent;
        Surface.Text = AppearanceTarget.Surface;
        Ink.Text = AppearanceTarget.Ink;
        Swatches();
    }
    void Swatches()
    {
        void Chip(Button button, string hex)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            button.Background = new SolidColorBrush(c);
            button.Foreground = c.R * 299 + c.G * 587 + c.B * 114 > 143000 ? Brushes.Black : Brushes.White;
        }
        Chip(AccentChip, AppearanceTarget.Accent); Chip(SurfaceChip, AppearanceTarget.Surface); Chip(InkChip, AppearanceTarget.Ink);
    }
    void ColorsChanged(object sender, TextChangedEventArgs e)
    {
        if (loading) return;
        if (!ValidColors()) return;
        Remember();
        AppearanceTarget.Accent = Accent.Text; AppearanceTarget.Ink = Ink.Text; AppearanceTarget.Surface = Surface.Text;
        Swatches(); Redraw();
    }
    bool ValidColors() => Preset.Hex(Accent.Text) && Preset.Hex(Surface.Text) && Preset.Hex(Ink.Text);
    void Pick(object sender, RoutedEventArgs e)
    {
        var box = sender == AccentChip ? Accent : sender == InkChip ? Ink : Surface;
        using var dialog = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.ColorTranslator.FromHtml(Preset.Hex(box.Text) ? box.Text : "#FFFFFF") };
        bool pinned=Topmost;
        Topmost = false;
        try { if (dialog.ShowDialog() == Forms.DialogResult.OK) box.Text = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}"; }
        finally { Topmost = pinned; }
    }
    void Appearance(object sender, RoutedEventArgs e)
    {
        if (loading || Selected == null) return;
        Remember();
        if(group.Count==1)
        {
            if(sender==DataInput)Selected.Input=DataInput.SelectedIndex>0?(string)DataInput.SelectedItem:"";
            Selected.Angle=Angle.Value;Selected.Value=Amount.Value;
            Selected.Tone=(string)Tone.SelectedItem;
            Selected.Variant=Variant.SelectedIndex>0?(string)Variant.SelectedItem:"Default";
            if(Selected.Kind=="Dial" && Selected.Variant is "Default" or "Grooves" && Selected.Input!="")
            {
                Selected.Input="";
                loading=true;DataInput.SelectedIndex=0;loading=false;
            }
            PrimitiveRows(Selected);
            Selected.AlbumColors=Album.IsChecked==true;Selected.Gradient=Gradient.IsChecked==true;
            Selected.Sensitivity=AudioSensitivity.Value;Selected.Smoothing=AudioSmoothing.Value;
            Selected.Thickness=AudioThickness.Value;Selected.Gap=AudioGap.Value;Selected.GainHeight=AudioHeight.Value;
            Selected.Mask = (string)Mask.SelectedItem;
            Selected.CropX = PanX.Value; Selected.CropY = PanY.Value; Selected.Zoom = Zoom.Value;
            Selected.OffsetHours=(int)Offset.SelectedItem;
            if(Selected.OwnMinutes!=null) Selected.OwnMinutes=(int)Duration.SelectedItem;
            else Current.Minutes = (int)Duration.SelectedItem;
            if (sender == Duration && Selected.OwnMinutes==null) foreach (var layout in layouts.Values) layout.Minutes = Current.Minutes;
        }
        AppearanceTarget.Opacity = Alpha.Value; AppearanceTarget.Radius = Corners.Value;
        AppearanceTarget.Font = Typeface.SelectedItem as string ?? AppearanceTarget.Font;
        if (sender == Duration) Tip.Text = "The new length applies after saving. A running session keeps its deadline.";
        Redraw();
        if(sender==DataInput || sender==Variant){Layers();Refresh();}
    }
    void ScreenChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loading || Screens.SelectedIndex < 0) return;
        ResetView();
        monitor = displays[Screens.SelectedIndex].DeviceName;
        Select(Current.Items.FirstOrDefault(i=>i.Visible)??Current.Items[0]);
        Tip.Text = Hint;
        Rebuild();
    }
    void ToggleSelection(object sender,RoutedEventArgs e)
    {
        if(group.Count!=1 || Selected==null)return;
        ToggleLayer(Selected,sender==ToggleLock);
    }
    void ToggleLayer(Item item,bool position)
    {
        if (!position && !item.Visible && item.Source=="" && item.Definition.File)
        {
            Select(item);
            Browse(this,new RoutedEventArgs());
            return;
        }
        Remember();
        if(position)item.Locked=!item.Locked;
        else item.Visible=!item.Visible;
        Select(item);
        Rebuild();
    }
    void BringFront(object sender, RoutedEventArgs e)
    {
        Remember();
        var chosen=Current.Items.Where(i=>group.Contains(i.Id)).ToArray();
        Current.Items.RemoveAll(i=>group.Contains(i.Id));
        Current.Items.AddRange(chosen);
        Select(Selected!,true);
        Rebuild();
    }
    sealed record Revision(string Monitor, Preset Layout, Guid Selection);
    readonly List<Revision> undo=new(),redo=new();
    Revision Capture() => new(monitor,Current.Copy(),Selected!.Id);
    internal void Remember()
    {
        if(loading||!editing||Selected==null)return;
        undo.Add(Capture());
        if(undo.Count>80)undo.RemoveAt(0);
        redo.Clear();
        HistoryState();
    }
    void History(bool forward)
    {
        var from=forward?redo:undo;
        if(from.Count==0)return;
        var revision=from[^1];
        int screen=Array.FindIndex(displays,d=>d.DeviceName==revision.Monitor);
        if(screen<0){Tip.Text="Reconnect the display to restore this edit.";return;}
        Screens.SelectedIndex=screen;
        (forward?undo:redo).Add(Capture());
        from.RemoveAt(from.Count-1);
        layouts[monitor]=revision.Layout;
        foreach(var layout in layouts.Values)layout.Minutes=Current.Minutes;
        Select(Current.Items.FirstOrDefault(i=>i.Id==revision.Selection)??Current.Items[0]);
        Rebuild();
    }
    void Command(object sender,RoutedEventArgs e)
    {
        var cmd=((Button)sender).Tag as string;
        if(cmd=="Undo"||cmd=="Redo"){History(cmd=="Redo");return;}
        if(cmd=="Remove")
        {
            if(Current.Items.Count==group.Count){Tip.Text="Keep one layer. You can hide it instead.";return;}
            Remember();
            Current.Items.RemoveAll(i=>group.Contains(i.Id));
            Select(Current.Items.FirstOrDefault(i=>i.Visible)??Current.Items[0]);
        }
        else
        {
            Item[] add=cmd=="Copy"?Current.Items.Where(i=>group.Contains(i.Id)).Select(old=>old with {
                Id=Guid.NewGuid(), Locked=false, Style=old.Style?.Snapshot(),
                X=Math.Min(1-old.W,old.X+.04),Y=Math.Min(1-old.H,old.Y+.05),
                OwnMinutes=old.Kind=="Focus"?old.OwnMinutes??Current.Minutes:null }).ToArray():
                [Component.All[cmd!].Create(Current.Minutes)];
            if(Current.Items.Count+add.Length>64){Tip.Text="This display supports up to 64 layers.";return;}
            Remember();
            if(cmd=="Copy")RegroupCopies(add);
            Current.Items.AddRange(add);
            group.Clear();
            foreach(var i in add)group.Add(i.Id);
            Select(add[^1],true);
            if(!add[^1].Visible)Tip.Text="Choose an image to show this layer.";
        }
        Rebuild();
    }
    void Options(object sender,RoutedEventArgs e)
    {
        var item=Selected!;
        Remember();
        if(sender==Individual)item.Style=Individual.IsChecked==true?Current.Resolve(item).Snapshot():null;
        if(sender==Own)item.OwnMinutes=Own.IsChecked==true?Current.Minutes:null;
        Current.Motion=Animate.IsChecked==true;
        if(sender!=Animate)Select(item);
        Rebuild();
    }
    bool SaveKeys()
    {
        if(integration==null)return true;
        string[] keys=[OpenKey.Text.Trim(),EditKey.Text.Trim()];
        var old=integration.Keys;
        if(keys.SequenceEqual(old) && notice==Hint)return true;
        var error=integration.Register(keys);
        if(error!=""){integration.Register(old);Tip.Text=error;return false;}
        try
        {
            Directory.CreateDirectory(directory);
            var tmp=ShortcutFile+".tmp";
            File.WriteAllLines(tmp,keys);
            if(File.Exists(ShortcutFile))File.Replace(tmp,ShortcutFile,ShortcutFile+".bak");
            else File.Move(tmp,ShortcutFile);
            notice=Hint;
            return true;
        }
        catch{integration.Register(old);throw;}
    }
    void Clear(object sender, RoutedEventArgs e)
    {
        Remember();
        foreach (var item in Current.Items) item.Visible = false;
        Select(Selected!);
        Rebuild();
        Tip.Text = "All layers hidden on this display. Use the eye in Layers to restore one.";
    }
    internal void Attempt(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or ArgumentException or FormatException or System.Runtime.InteropServices.COMException or OverflowException)
        { Tip.Text = ex.Message.Length > 160 ? ex.Message[..160] : ex.Message; }
    }
    void LoadLayout(string path)
    {
        var next = Preset.Read(path);
        Remember();
        foreach (var layout in layouts.Values) layout.Minutes = next.Minutes;
        layouts[monitor] = next;
        Select(next.Items[0]);
        Rebuild();
        Tip.Text = Path.GetFileNameWithoutExtension(path) + " • Preview on " + Screens.SelectedItem + ". Save to keep this layout.";
    }
    void TemplateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!loading && Templates.SelectedIndex > 0)
        {
            int index = Templates.SelectedIndex - 1;
            Attempt(() => LoadLayout(TemplatesOnDisk[index]));
            Templates.SelectedIndex = 0;
        }
    }
    void Import(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Canvas preset|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        Attempt(() =>
        {
            if (((Button)sender).Tag is not string mode) { LoadLayout(dialog.FileName); return; }
            var source=Preset.Read(dialog.FileName);
            Remember();
            if(mode=="theme")Current.ApplyTheme(source);
            else Current.ArrangeFrom(source);
            Select(Selected!);Rebuild();
            Tip.Text=mode=="theme"?"Theme loaded. Layer overrides are unchanged.":"Updated matching unlocked layers. Images and styling are unchanged.";
        });
    }
    void Export(object sender, RoutedEventArgs e)
    {
        if (!ValidColors()) { Tip.Text = "Enter three #RRGGBB colors first."; return; }
        var dialog = new SaveFileDialog { Filter = "Canvas preset|*.json", FileName = "My canvas.json", DefaultExt = ".json" };
        if (dialog.ShowDialog(this) == true) Attempt(() => { Current.Save(dialog.FileName); Tip.Text = "Exported this display. Keep its JSON and image files together."; });
    }
    void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Local artwork|*.png;*.jpg;*.jpeg;*.bmp" };
        if (Selected?.Kind == "Companion") dialog.InitialDirectory = Program.Library;
        if (dialog.ShowDialog(this) != true) return;
        Attempt(() =>
        {
            _ = Preset.Decode(dialog.FileName, 64);
            Remember();
            Selected!.Source = dialog.FileName;
            Selected.Visible = true;
            Select(Selected);
            Rebuild();
            Tip.Text = "Image loaded. Sample artwork to match the theme, or keep your existing palette.";
        });
    }
    void Sample(object sender, RoutedEventArgs e)
    {
        Attempt(() =>
        {
            var item = Selected?.Source != "" ? Selected! : Current.Items.FirstOrDefault(i => i.Source!="");
            if (item==null || item.Source == "") { Tip.Text = "Choose artwork first or use Choose palette to sample a separate image."; return; }
            FromImage(item.Source);
        });
    }
    void FromImage(string path)
    {
        var value=Preset.Sample(Preset.Decode(path,128));
        Remember();
        AppearanceTarget.Derive(value);
        loading = true; UpdateColors(); loading = false; Redraw();
        Tip.Text = "Sampled locally. Select any swatch to override it.";
    }
    void Palette(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Palette source|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog(this) == true) Attempt(() => FromImage(dialog.FileName));
    }
    void Save(object sender, RoutedEventArgs e)
    {
        if (!ValidColors()) { Tip.Text = "Enter colors as #RRGGBB."; return; }
        Attempt(() =>
        {
            if(!SaveKeys())return;
            foreach (var display in displays)
            {
                var id = display.DeviceName;
                layouts[id].Minutes = Current.Minutes;
                var file = FileFor(id);
                layouts[id].Save(file);
                saved[id] = Preset.Read(file);
            }
            if (!Timer.Running && (Timer.Seconds == Timer.Minutes * 60 || Timer.Seconds == 0)) Timer.Reset(Current.Minutes);
            Cancel(sender, e);
        });
    }
    void Cancel(object sender, RoutedEventArgs e)
    {
        if(fullChrome!=null)FullWindow(this,e);
        editing = false; Hide();
        ResetView();
        undo.Clear();redo.Clear();
        foreach (var pair in saved) layouts[pair.Key] = pair.Value.Copy();
        loading=true;
        ready=false;
        group.Clear();
        Selected=null;
        EditorHost.Template=null;
        loading=false;
        Rebuild();
    }
    WindowChrome? fullChrome;
    WindowState beforeFull,beforeMinimize;
    void PinWindow(object sender,RoutedEventArgs e)=>Topmost=!Topmost;
    void MinimizeWindow(object sender,RoutedEventArgs e)
    {
        beforeMinimize=WindowState;
        WindowState=WindowState.Minimized;
    }
    void MaximizeWindow(object sender,RoutedEventArgs e)
    {
        if(fullChrome!=null){FullWindow(this,e);WindowState=WindowState.Normal;return;}
        WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
    }
    void FullWindow(object sender,RoutedEventArgs e)
    {
        var control=(Button)EditorHost.Template.FindName("FullStudio",EditorHost);
        if(fullChrome==null)
        {
            beforeFull=WindowState;
            WindowState=WindowState.Normal;
            fullChrome=WindowChrome.GetWindowChrome(this);
            WindowChrome.SetWindowChrome(this,null);
            ResizeMode=ResizeMode.NoResize;
            WindowState=WindowState.Maximized;
            control.Content="\uE73F";control.ToolTip="Leave full screen (F11)";
        }
        else
        {
            WindowState=WindowState.Normal;
            ResizeMode=ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this,fullChrome);
            fullChrome=null;
            WindowState=beforeFull;
            control.Content="\uE740";control.ToolTip="Full screen (F11)";
        }
    }
    void MovePanel(object sender, MouseButtonEventArgs e)
    {
        if(e.ClickCount==2)MaximizeWindow(this,e);
        else if(WindowState==WindowState.Normal && e.LeftButton==MouseButtonState.Pressed)DragMove();
    }
    void Keys(object sender, KeyEventArgs e)
    {
        if(!ready)return;
        if(Viewport.IsMouseCaptured){if(e.Key==Key.Escape)Viewport.ReleaseMouseCapture();return;}
        if(e.Key==Key.F11 || (e.Key==Key.Escape && fullChrome!=null))
        {
            if(!e.IsRepeat)FullWindow(this,e);
            e.Handled=true;return;
        }
        if(e.Key==Key.G && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && !preview)
        {
            SetGroup(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));e.Handled=true;return;
        }
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && (e.Key==Key.Z||e.Key==Key.Y))
        {
            History(e.Key==Key.Y||Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));e.Handled=true;return;
        }
        if (e.Key == Key.Escape) { if(preview) PreviewMode(sender,e); else Cancel(sender,e); return; }
        if(Viewport.IsKeyboardFocused && !preview) Nudge(e);
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) Save(sender, e);
    }
    void ClosingStudio(object? sender, CancelEventArgs e)
    {
        if (!exiting) { e.Cancel = true; if(editing)Cancel(this, new RoutedEventArgs()); }
    }
    public void Quit()
    {
        exiting = true;
        SyncMedia(true,null);
        tick.Stop();
        if (tray != null)
        {
            SystemEvents.DisplaySettingsChanged -= DisplayChange;
            SystemEvents.TimeChanged -= TimeChanged;
            SystemEvents.PowerModeChanged -= PowerChanged;
            integration?.Dispose();
            tray.Visible = false;
            tray.Dispose();
        }
        Application.Current.Shutdown();
    }
}
