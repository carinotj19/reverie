using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

partial class Studio
{
    readonly HashSet<Guid> group = new();
    readonly HashSet<string> folded = new();
    bool? layersVisible;
    readonly Dictionary<string,string> stills = new();
    bool snap=true, preview, resizing, panning, moved;
    double zoom=1;
    Point origin;
    Rect bounds;
    (Item item, Rect rect)[] drag=[];
    Brush Highlight => (Brush)Resources["AccentBrush"];
    Rect Area => Desktop.Area(displays[Screens.SelectedIndex]);
    void HistoryState()
    {
        UndoButton.IsEnabled=undo.Count>0;
        RedoButton.IsEnabled=redo.Count>0;
    }
    void InitWorkspace()
    {
        foreach(var def in Component.All.Values)
        {
            var label=new StackPanel();
            var sample=(FrameworkElement)FindResource("Sample"+def.Kind);
            label.Children.Add(new Viewbox{Child=sample,Height=34,Margin=new Thickness(0,0,0,4)});
            label.Children.Add(new TextBlock{Text=def.Kind,FontSize=12,HorizontalAlignment=HorizontalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
            var button=new Button{Tag=def.Kind,Content=label,ToolTip="Add "+def.Kind,Padding=new Thickness(3,7,3,7)};
            System.Windows.Automation.AutomationProperties.SetName(button,"Add "+def.Kind);
            button.Click+=Command;
            Library.Children.Add(button);
        }
        foreach(var (name,accent,surface,ink) in new[]{
            ("Juniper","#D3E9A5","#213A32","#F0FFEB"),("Marigold","#FFD082","#193D36","#FFF3D9"),
            ("Persimmon","#FFBA85","#502726","#FFF1D3"),("Wisteria","#D1C2FF","#2D2949","#FFF6FE")})
        {
            var button=new Button { ToolTip=name, Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(accent)) };
            System.Windows.Automation.AutomationProperties.SetName(button,name);
            button.Click+=(_,_)=>{
                Remember();
                var look=AppearanceTarget;
                (look.Accent,look.Surface,look.Ink)=(accent,surface,ink);
                loading=true;UpdateColors();loading=false;
                Redraw();
            };
            Palettes.Children.Add(button);
        }
    }
    void Layers()
    {
        HistoryState();
        LayerPanel.Children.Clear();
        InspectorTitle.Text=group.Count switch {0=>"Canvas",1=>Selected!.Kind,_=>$"{group.Count} selected"};
        Properties.Visibility=group.Count==0?Visibility.Collapsed:Visibility.Visible;
        LayerActions.IsEnabled=group.Count!=0;
        ToggleLock.Visibility=ToggleVisible.Visibility=group.Count==1?Visibility.Visible:Visibility.Collapsed;
        ToggleLock.Content=Selected?.Locked==true?"\uE72E":"\uE785";
        ToggleLock.ToolTip=Selected?.Locked==true?"Unlock position":"Lock position";
        ToggleVisible.ToolTip=Selected?.Visible==true?"Hide layer":"Show layer";
        ToggleVisible.Opacity=Selected?.Visible==true?1:.45;
        SingleLayer.Visibility=group.Count==1?Visibility.Visible:Visibility.Collapsed;
        Grouping.Visibility=group.Count>1 || (group.Count==1 && Selected!.Group!="")?Visibility.Visible:Visibility.Collapsed;
        ThemeHeading.Text=group.Count!=1?"DISPLAY THEME":Selected!.Style!=null?"LAYER STYLE":
            Selected.StyleKey!=""?"SHARED · "+Selected.StyleKey:"DISPLAY THEME";
        var branches=new Dictionary<string,StackPanel>();
        foreach(var item in Current.Items.AsEnumerable().Reverse())
        {
            var parent=LayerPanel;
            string path="";
            foreach(var part in item.Group.Split('/',StringSplitOptions.RemoveEmptyEntries))
            {
                path=path==""?part:path+"/"+part;
                if(!branches.TryGetValue(path,out var branch))
                {
                    var key=path;
                    var members=Current.Items.Where(i=>i.Group==key || i.Group.StartsWith(key+"/",StringComparison.Ordinal)).ToArray();
                    var name=Guid.TryParseExact(part,"N",out _)?"Group "+(branches.Count+1):part;
                    var header=new Button{Content=new TextBlock{Text=$"{name}  ·  {members.Length}",TextTrimming=TextTrimming.CharacterEllipsis},
                        Background=Brushes.Transparent,Foreground=members.Any(i=>group.Contains(i.Id))?Highlight:Brushes.White,
                        HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(2,4,2,4),ToolTip="Select "+name};
                    System.Windows.Automation.AutomationProperties.SetName(header,"Select "+name);
                    header.Click+=(_,_)=>{
                        bool extend=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                        if(!extend)group.Clear();
                        if(extend && members.All(i=>group.Contains(i.Id)))group.ExceptWith(members.Select(i=>i.Id));
                        else group.UnionWith(members.Select(i=>i.Id));
                        if(group.Count==0)Deselect(this,new RoutedEventArgs());
                        else Select(Current.Items.First(i=>group.Contains(i.Id)),true);
                        Viewport.Focus();
                    };
                    branch=new StackPanel{Margin=new Thickness(8,0,0,0)};
                    branches.Add(key,branch);
                    var node=new Expander{Header=header,Content=branch,IsExpanded=!folded.Contains(key)};
                    System.Windows.Automation.AutomationProperties.SetName(node,"Expand or collapse "+name);
                    node.Collapsed+=(s,e)=>{if(e.OriginalSource==s)folded.Add(key);};
                    node.Expanded+=(s,e)=>{if(e.OriginalSource==s)folded.Remove(key);};
                    parent.Children.Add(node);
                }
                parent=branch;
            }
            var active=group.Contains(item.Id);
            var index=Current.Items.TakeWhile(i=>i!=item).Count(i=>i.Kind==item.Kind)+1;
            string title=item.Kind=="Text"?(item.Input==""?item.Caption:item.Input):$"{item.Kind}  {index:00}";
            if(title.Length==0)title="Empty text";
            var button=new Button {
                ToolTip=title,
                Content=new TextBlock{TextTrimming=TextTrimming.CharacterEllipsis,
                    Text=title,Opacity=item.Visible?1:.58},
                Padding=new Thickness(7,5,7,5), Background=active?Highlight:Brushes.Transparent,
                Foreground=active?Brushes.Black:Brushes.White
            };
            System.Windows.Automation.AutomationProperties.SetName(button,title+(item.Visible?"":" hidden"));
            if(active && group.Count==1 && item.Kind=="Text" && item.Input=="" && item.Caption!="")
                ((TextBlock)button.Content).SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text"){Source=Caption});
            button.Click+=(_,_)=>Choose(item);
            button.HorizontalContentAlignment=HorizontalAlignment.Left;
            var row=new DockPanel();
            void ActionButton(string icon,string label,RoutedEventHandler action)
            {
                var actionButton=new Button { Content=icon,FontFamily=new FontFamily("Segoe MDL2 Assets"),
                    ToolTip=label,Padding=new Thickness(6,4,6,4),Background=Brushes.Transparent,
                    Foreground=(Brush)Resources["Subtle"] };
                System.Windows.Automation.AutomationProperties.SetName(actionButton,$"{label} {item.Kind} {index}");
                actionButton.Click+=action;
                DockPanel.SetDock(actionButton,Dock.Right);
                row.Children.Add(actionButton);
            }
            ActionButton(item.Locked?"\uE72E":"\uE785",item.Locked?"Unlock":"Lock",(_,_)=>ToggleLayer(item,true));
            ActionButton("\uE7B3",item.Visible?"Hide":"Show",(_,_)=>ToggleLayer(item,false));
            if(!item.Visible)row.Children[1].Opacity=.4;
            row.Children.Add(button);
            parent.Children.Add(row);
        }
        folded.IntersectWith(branches.Keys);
        Inspector.BeginAnimation(OpacityProperty, !Testing && editing && Current.Motion && SystemParameters.ClientAreaAnimation
            ? new DoubleAnimation(.88,1,TimeSpan.FromMilliseconds(125)){FillBehavior=FillBehavior.Stop} : null);
    }
    void Choose(Item item,bool onCanvas=false)
    {
        bool extend=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if(onCanvas && item.Group!="" && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            var members=Family(item).Select(i=>i.Id).ToArray();
            if(!extend)group.Clear();
            if(group.Contains(item.Id))group.ExceptWith(members);else group.UnionWith(members);
            if(group.Count==0)Deselect(this,new RoutedEventArgs());
            else Select(group.Contains(item.Id)?item:Current.Items.First(i=>group.Contains(i.Id)),true);
        }
        else if(extend && group.Remove(item.Id))
        {
            if(group.Count==0) Deselect(this,new RoutedEventArgs());
            else Select(Current.Items.First(i=>group.Contains(i.Id)),true);
        }
        else Select(item,extend);
        Viewport.Focus();
    }
    void PrimitiveRows(Item item)
    {
        bool time=item.Kind=="Clock" || item.Kind=="Dial" && item.Variant=="Default" ||
            item.Input is "Time" or "Hour" or "Minute" or "Date" or "Weekday" or "Month" or "Year" or "Day elapsed" or "Hour elapsed";
        OffsetRow.Visibility=time?Visibility.Visible:Visibility.Collapsed;
        OutputNotice.Visibility=item.Kind=="Visualizer" || item.Input=="Volume"?Visibility.Visible:Visibility.Collapsed;
        InputRow.Visibility=item.Kind=="Text" || (item.Kind=="Dial" && item.Variant is "Ring" or "Segments" or "Needle")
            ?Visibility.Visible:Visibility.Collapsed;
        SpacingOptions.Visibility=item.Kind=="Visualizer" || (item.Kind=="Shape" && item.Variant=="Stripes")
            ?Visibility.Visible:Visibility.Collapsed;
        Caption.Visibility=item.Kind=="Text" && item.Input==""?Visibility.Visible:Visibility.Collapsed;
        ValueRow.Visibility=item.Kind=="Dial" && item.Input=="" && item.Variant is "Ring" or "Segments" or "Needle"
            ?Visibility.Visible:Visibility.Collapsed;
    }
    void CaptionChanged(object sender,TextChangedEventArgs e)
    {
        if(loading||Selected==null)return;
        bool blankChanged=(Selected.Caption=="")!=(Caption.Text=="");
        Remember();Selected.Caption=Caption.Text;
        if(blankChanged)Layers();
        Redraw();
    }
    void UseStyle(object sender,SelectionChangedEventArgs e)
    {
        if(loading||Selected==null||NamedStyle.SelectedIndex<0)return;
        Remember();
        Selected.StyleKey=NamedStyle.SelectedIndex==0?"":(string)NamedStyle.SelectedItem;
        Selected.Style=null;Select(Selected);
    }
    void StoreStyle(object sender,RoutedEventArgs e)
    {
        string key=StyleName.Text.Trim();
        if(key==""||key=="Display theme"||Current.Styles.ContainsKey(key)||key.Any(char.IsControl)||Current.Styles.Count>=64)
        { Tip.Text="Choose a new style name. A scene can hold 64 shared styles.";return; }
        Remember();
        Current.Styles.Add(key,AppearanceTarget.Snapshot());
        Selected!.StyleKey=key;Selected.Style=null;Select(Selected);
        Tip.Text="Choose this style on other layers to link them. Style edits affect every linked layer.";
    }
    static string RootOf(Item i)=>i.Group.Split('/')[0];
    IEnumerable<Item> Family(Item item)=>Current.Items.Where(i=>item.Group==""?i.Id==item.Id:RootOf(i)==RootOf(item));
    static void RegroupCopies(Item[] copies)
    {
        var ids=new Dictionary<string,string>();
        foreach(var item in copies.Where(i=>i.Group!=""))
            item.Group=string.Join("/",item.Group.Split('/').Select(k=>{
                if(!ids.TryGetValue(k,out var id))ids[k]=id=Guid.NewGuid().ToString("N");
                return id;
            }));
    }
    void GroupLayers(object sender,RoutedEventArgs e)=>SetGroup(((Button)sender).Tag as string=="Ungroup");
    void SetGroup(bool split)
    {
        var members=Current.Items.Where(i=>group.Contains(i.Id)).SelectMany(Family).DistinctBy(i=>i.Id).ToArray();
        if(members.Length<2 && !split)return;
        if(!split && members.Any(i=>i.Group.Count(c=>c=='/')>=7))
        { Tip.Text="Groups can nest up to eight levels.";return; }
        if(split && members.All(i=>i.Group==""))return;
        Remember();
        string prefix=Guid.NewGuid().ToString("N");
        foreach(var i in members)
        {
            i.Group=split?string.Join("/",i.Group.Split('/').Skip(1)):i.Group==""?prefix:prefix+"/"+i.Group;
            group.Add(i.Id);
        }
        Select(Selected!,true);
        Tip.Text=split?"Outer group removed.":"Grouped · Select a child in Layers to edit it separately.";
    }
    void Deselect(object sender,RoutedEventArgs e)
    {
        group.Clear();
        loading=true;
        UpdateColors(); Alpha.Value=Current.Opacity; Corners.Value=Current.Radius; ShowFont(Current.Font);
        loading=false;
        Layers();DrawBoard();
    }
    void ResetView()
    {
        Viewport.ReleaseMouseCapture();
        drag=[];
        zoom=1;Pan.X=Pan.Y=0;
        if(preview)PreviewMode(this,new RoutedEventArgs());
        Board.Children.Clear();Board.Background=null;
    }
    void ChooseStill(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Filter="Preview image|*.jpg;*.jpeg;*.png;*.bmp"};
        if(dialog.ShowDialog(this)==true)Attempt(()=>{
            SetStill(dialog.FileName);
            stills[monitor]=dialog.FileName;
            Tip.Text="Preview only · Your desktop wallpaper is unchanged.";
        });
    }
    void SetStill(string path)
    {
        int side=Math.Clamp((int)Math.Max(Area.Width,Area.Height)*2,2048,4096);
        Board.Background=new ImageBrush(Preset.Decode(path,side)){Stretch=Stretch.UniformToFill};
    }
    void PreviewMode(object sender,RoutedEventArgs e)
    {
        preview=!preview;
        PreviewButton.Content=preview?"Back to edit":"Preview";
        Shelf.Visibility=Inspector.Visibility=preview?Visibility.Collapsed:Visibility.Visible;
        ShowLayers();
        Grid.SetColumnSpan(Workspace,preview?3:1);
        DrawBoard();
    }
    void ToggleSection(object sender,MouseButtonEventArgs e)
    {
        if(sender is ContentPresenter {TemplatedParent:Expander section} && section.Header is not Button)
            section.IsExpanded=!section.IsExpanded;
    }
    void ShowLayers()=>LayerRail.Visibility=!preview && (layersVisible??Workspace.ActualWidth>=740)
        ?Visibility.Visible:Visibility.Collapsed;
    void WorkspaceChanged(object sender,SizeChangedEventArgs e)
    {
        if(!ready)return;
        ShowLayers();
        foreach(Button button in Library.Children)
        {
            var sample=(StackPanel)button.Content;
            sample.Children[1].Visibility=e.NewSize.Width<710?Visibility.Collapsed:Visibility.Visible;
        }
    }
    void ToggleLayers(object sender,RoutedEventArgs e)
    {
        layersVisible=LayerRail.Visibility!=Visibility.Visible;
        ShowLayers();
    }
    void ShelfToggle(object sender,RoutedEventArgs e)
    {
        Library.Visibility=Library.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
        ((Button)sender).Content=Library.Visibility==Visibility.Visible?"Components   ⌄":"Components   ›";
    }
    void ToggleSnap(object sender,RoutedEventArgs e)
    {
        snap=!snap;
        Snap.Content=snap?"Snap":"Snap off";
        Snap.Style=(Style)FindResource(snap?"Primary":(object)typeof(Button));
    }
    void CanvasZoom(object sender,RoutedEventArgs e)=>SetZoom(((Button)sender).Tag switch{"+"=>zoom*1.2,"-"=>zoom/1.2,_=>1});
    void Wheel(object sender,MouseWheelEventArgs e)=>SetZoom(zoom*Math.Pow(1.2,e.Delta/120d));
    void SetZoom(double value)
    {
        zoom=Math.Clamp(value,.5,4);
        if(zoom<=1)Pan.X=Pan.Y=0;
        DrawBoard();
    }
    void ViewportChanged(object sender,SizeChangedEventArgs e)=>DrawBoard();
    IEnumerable<Item> Movable => Current.Items.Where(i=>group.Contains(i.Id)&&i.Visible&&!i.Locked);
    static Rect Union(IEnumerable<Rect> rects)=>rects.Aggregate(Rect.Empty,Rect.Union);
    internal void DrawBoard(double? gx=null,double? gy=null)
    {
        if(!editing||!ready||loading||Screens.SelectedIndex<0||Viewport.ActualWidth<=0||Viewport.ActualHeight<=0)return;
        var area=Area;
        double scale=zoom*Math.Min(Viewport.ActualWidth/area.Width,Viewport.ActualHeight/area.Height);
        var work=new Rect(0,0,Board.Width=area.Width*scale,Board.Height=area.Height*scale);
        Dimensions.Text=$"{area.Width} × {area.Height}"+(Workspace.ActualWidth<710?"":"   ·   Work area");
        Fit.Content=zoom==1?"Fit":$"{zoom:P0} · Fit";
        if(Board.Background==null)
        {
            Board.Background=(Brush)Resources["Raised"];
            var path=stills.GetValueOrDefault(monitor)??(Testing?Path.Combine(directory,"preview.jpg"):
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Windows\Themes\TranscodedWallpaper"));
            if(File.Exists(path))Attempt(()=>SetStill(path));
        }
        Board.Children.Clear();
        void Box(Rect r,Brush background,object? tag=null,bool outline=false)
        {
            var box=new Border{Width=r.Width,Height=r.Height,Background=background,Tag=tag,
                IsHitTestVisible=tag!=null,BorderBrush=Highlight,BorderThickness=new Thickness(outline?1.5:0),
                Cursor=tag is string?Cursors.SizeNWSE:tag is Item {Locked:false}?Cursors.SizeAll:Cursors.Arrow};
            Canvas.SetLeft(box,r.X);Canvas.SetTop(box,r.Y);Board.Children.Add(box);
        }
        foreach(var item in Current.Items.Where(i=>i.Visible))
        {
            var tile=tiles.FirstOrDefault(t=>ReferenceEquals(t.Item,item));
            if(tile==null)continue;
            Box(item.Bounds(work),new VisualBrush(tile.Face){AutoLayoutContent=false,Stretch=Stretch.Fill},item);
        }
        if(preview)return;
        foreach(var item in Current.Items.Where(i=>i.Visible&&group.Contains(i.Id)))
            Box(item.Bounds(work),Brushes.Transparent,null,true);
        var r=Union(Movable.Select(i=>i.Bounds(work)));
        if(!r.IsEmpty)Box(new Rect(r.Right-10,r.Bottom-10,11,11),Highlight,"resize");
        if(gx.HasValue)Box(new Rect(gx.Value*work.Width,0,1,work.Height),Highlight);
        if(gy.HasValue)Box(new Rect(0,gy.Value*work.Height,work.Width,1),Highlight);
    }
    void BeginTransform()
    {
        drag=Movable.Select(i=>(i,i.Bounds(new Rect(0,0,1,1)))).ToArray();
        bounds=Union(drag.Select(d=>d.rect));
        moved=false;
    }
    void PointerDown(object sender,MouseButtonEventArgs e)
    {
        if(e.ChangedButton is not (MouseButton.Left or MouseButton.Middle))return;
        Viewport.Focus();
        var tag=(e.OriginalSource as Border)?.Tag;
        panning=e.ChangedButton==MouseButton.Middle||preview;
        if(panning)origin=e.GetPosition(Viewport)-new Vector(Pan.X,Pan.Y);
        else
        {
            if(tag==null){Deselect(sender,e);return;}
            resizing=tag is string;
            if(tag is Item item)
            {
                if(!group.Contains(item.Id)||Keyboard.Modifiers!=ModifierKeys.None||group.Count==1)Choose(item,true);
                if(!group.Contains(item.Id)||item.Locked)return;
            }
            BeginTransform();
            if(drag.Length==0)return;
            origin=e.GetPosition(Board);
        }
        Viewport.CaptureMouse();
    }
    void PointerMove(object sender,MouseEventArgs e)
    {
        if(!Viewport.IsMouseCaptured)return;
        if(panning)
        {
            var delta=e.GetPosition(Viewport)-origin;
            Pan.X=Math.Clamp(delta.X,-Board.Width*.9,Viewport.ActualWidth*.9);
            Pan.Y=Math.Clamp(delta.Y,-Board.Height*.9,Viewport.ActualHeight*.9);
            return;
        }
        var d=e.GetPosition(Board)-origin;
        if(moved||d.Length>=2)TransformGroup(d.X/Board.Width,d.Y/Board.Height,resizing,snap);
    }
    void PointerUp(object sender,MouseButtonEventArgs e)=>Viewport.ReleaseMouseCapture();
    void EndDrag(object sender,MouseEventArgs e){drag=[];DrawBoard();}
    double? Align(ref double delta,bool horizontal,bool resize)
    {
        static double[] Points(Rect r,bool x)=>x?[r.Left,r.Left+r.Width/2,r.Right]:[r.Top,r.Top+r.Height/2,r.Bottom];
        var targets=Current.Items.Where(i=>i.Visible&&!group.Contains(i.Id))
            .SelectMany(i=>Points(i.Bounds(new Rect(0,0,1,1)),horizontal)).Concat(new[]{0,.5,1});
        var starts=Points(bounds,horizontal);
        double best=6/(horizontal?Board.Width:Board.Height),adjust=0;
        double? guide=null;
        foreach(double target in targets)
        foreach(double start in starts.Skip(resize?2:0))
        {
            double diff=target-start-delta;
            if(Math.Abs(diff)>=best)continue;
            best=Math.Abs(diff);adjust=diff;guide=target;
        }
        delta+=adjust;
        return guide;
    }
    void TransformGroup(double dx,double dy,bool resize,bool align)
    {
        if(drag.Length==0||drag.Any(d=>!Current.Items.Any(i=>ReferenceEquals(i,d.item))))return;
        if(!moved){Remember();moved=true;}
        double? gx=align?Align(ref dx,true,resize):null,gy=align?Align(ref dy,false,resize):null;
        double sx=1,sy=1;
        if(resize)
        {
            sx=Math.Max(drag.Max(d=>d.item.Minimum/d.rect.Width),Math.Min(1+dx/bounds.Width,(1-bounds.X)/bounds.Width));
            sy=Math.Max(drag.Max(d=>d.item.Minimum/d.rect.Height),Math.Min(1+dy/bounds.Height,(1-bounds.Y)/bounds.Height));
            dx=dy=0;
        }
        else
        {
            dx=Math.Clamp(dx,-bounds.X,Math.Max(-bounds.X,1-bounds.Right));
            dy=Math.Clamp(dy,-bounds.Y,Math.Max(-bounds.Y,1-bounds.Bottom));
        }
        foreach(var (item,r) in drag)
        {
            item.W=Math.Clamp(r.Width*sx,item.Minimum,1);
            item.H=Math.Clamp(r.Height*sy,item.Minimum,1);
            item.X=Math.Clamp(bounds.X+(r.X-bounds.X)*sx+dx,0,1-item.W);
            item.Y=Math.Clamp(bounds.Y+(r.Y-bounds.Y)*sy+dy,0,1-item.H);
            tiles.FirstOrDefault(t=>ReferenceEquals(t.Item,item))?.Place();
        }
        DrawBoard(gx,gy);
    }
    void Nudge(KeyEventArgs e)
    {
        var step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?10:1;
        int x=e.Key switch{Key.Left=>-step,Key.Right=>step,_=>0};
        int y=e.Key switch{Key.Up=>-step,Key.Down=>step,_=>0};
        if(x==0&&y==0)return;
        BeginTransform();TransformGroup(x/Area.Width,y/Area.Height,false,false);drag=[];
        e.Handled=true;
    }
}
