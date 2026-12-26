using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using static OrbitDeck.DeckFace;

namespace OrbitDeck;

partial class Editor : Window
{
    readonly DeckLibrary library;
    Profile draft => library.Current.Menu;
    public string DeckName => library.Current.Name;
    readonly Action<DeckLibrary> save;
    readonly Action<Profile> test;
    readonly Stack<Entry> path = new();
    List<Entry> Items => path.Count == 0 ? draft.Items : path.Peek().Children;
    Entry editing;
    Entry originalEntry;
    int originalIndex;
    int tab;
    Button recorder;
    Action<Binding> captured;
    bool allowMouse;
    Binding chord;
    int tappedModifier;
    string originalText;

    public Editor(DeckLibrary menus, Action<DeckLibrary> commit, Action<Profile> rehearse)
    {
        InitializeComponent();
        library = menus;
        save = commit;
        test = rehearse;
        Height = Math.Min(Height,SystemParameters.WorkArea.Height-12);
        Width = Math.Min(Width,SystemParameters.WorkArea.Width-12);
        Preview.Designing=true;
        Preview.MouseLeftButtonDown += StartTileDrag;
        Preview.MouseMove += PreviewMotion;
        Preview.LostMouseCapture += (_,_)=>dragTile=null;
        Preview.MouseLeave += (_,_) => Highlight(Items.IndexOf(editing));
        Preview.MouseLeftButtonUp += (_,e) => {
            if (OnCanvas)
            {
                Preview.ReleaseMouseCapture();
                return;
            }
            int i = Preview.Hit(e.GetPosition(Preview));
            if (i >= 0) Edit(Items[i]);
        };
        PreviewKeyDown += RecordKey;
        PreviewKeyUp += ReleaseKey;
        PreviewMouseDown += RecordMouse;
        Deactivated += (_,_) => StopRecording();
        Refresh();
    }
    void UpdateStatus(string message = null, bool error = false)
    {
        Status.Text = message ?? (DeckName + "   ·   " + draft.Open + "       /       " +
            (library.Current.Enabled!=true ? "Inactive  ·  Enable in Menus" :
            draft.OnRelease ? "Hold to open  ·  Release to run" : "Toggle  ·  Shortcuts resume when settings close"));
        Status.Foreground = Ink(error ? "#FF9BAC" : "#B6B9D3");
    }
    void Highlight(int i)
    {
        Preview.Selected = i;
        Preview.InvalidateVisual();
        if (OnCanvas && i<0)
            PreviewHint.Text="Drag to move  ·  Resize at the mint corner  ·  Double-click to add";
        else if (i < 0) PreviewHint.Text = "Select an item to edit it   ·   Test overlay to practice";
        else
        {
            var entry = Items[i];
            PreviewHint.Text = entry.Name+"   ·   "+entry.Caption+
                (draft.Descriptions && entry.Hint != "" ? "   —   "+entry.Hint : "");
        }
    }
    static TextBlock Text(string s, double size = 14, string color = "#F0EFFC") =>
        new() { Text=s, FontSize=size, VerticalAlignment=VerticalAlignment.Center, Foreground=Ink(color),
            TextTrimming=TextTrimming.CharacterEllipsis };
    static Button Btn(object content, Action action, bool active = false)
    {
        var button = new Button { Content=content };
        if (active)
        {
            button.Foreground=Ink("#CEBFFF");
            button.Background=Ink("#373052");
            button.BorderBrush=Ink("#7662B1");
        }
        button.Click += (_,_) => action();
        return button;
    }
    static Viewbox Glyph(string name, string color, double size = 21)
    {
        var canvas = new Canvas { Width=24, Height=24 };
        canvas.Children.Add(new Path { Data=Icons.Paths[name], Stroke=Ink(color), StrokeThickness=1.9,
            StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round });
        return new Viewbox { Width=size, Height=size, Child=canvas };
    }
    FrameworkElement ItemIcon(Entry e,double size)
    {
        if (e.Picture!=null) return new Image { Source=e.Picture,Width=size,Height=size,Stretch=Stretch.Uniform };
        return Glyph(e.Icon,e.Tint=="" ? draft.Accent : e.Tint,size);
    }
    void Refresh()
    {
        StopRecording();
        TitleArea.Children.Clear();
        Panel.Children.Clear();
        Actions.Children.Clear();
        Tabs.Children.Clear();
        Scroller.ScrollToTop();
        string[] titles = { "Commands", "Appearance", "Controls", "Menus" };
        for (int i=0;i<titles.Length;i++)
        {
            int index = i;
            var button = Btn(titles[i],()=>{ tab=index; editing=null; Refresh(); },i==tab);
            if (i!=tab) button.Background=button.BorderBrush=Brushes.Transparent;
            Tabs.Children.Add(button);
        }
        syncTile=null;
        if (OnCanvas) CanvasTile.ArrangeMissing(Items);
        Preview.Editing=Items.IndexOf(editing);
        Preview.CanvasFolder=CanvasFolder;
        Preview.StyleSet = draft;
        Preview.Level = path.Count == 0 ? "Main menu" : path.Peek().Name;
        Preview.Items = Items;
        Preview.Resize();
        PreviewTitle.Text = DeckName + "    /    " + Preview.Layout;
        Highlight(Items.IndexOf(editing));
        UpdateStatus();
        if (tab==3) Menus();
        else if (tab==1) Appearance();
        else if (tab==2) Controls();
        else if (editing != null) Details(editing);
        else MenuList();
    }
    void Header(string name, string detail, Action back = null)
    {
        var row = new DockPanel { Margin=new Thickness(0,0,0,14) };
        if (back != null)
        {
            var button = Btn("‹",back);
            button.FontSize=22;
            button.Padding=new Thickness(11,1,11,4);
            button.Margin=new Thickness(0,0,12,0);
            row.Children.Add(button);
        }
        var header = Text(name,21);
        header.FontWeight=FontWeights.SemiBold;
        var block = new StackPanel();
        block.Children.Add(header);
        block.Children.Add(Text(detail,13,"#9EA3C2"));
        row.Children.Add(block);
        TitleArea.Children.Add(row);
    }
    void Edit(Entry entry)
    {
        tab=0;
        editing=entry;
        originalIndex=Items.IndexOf(entry);
        originalEntry=entry==null ? null : DeckLibrary.Copy(entry);
        Refresh();
    }
    void CancelEdit()
    {
        if (recorder!=null) { StopRecording(); return; }
        if (editing==null) return;
        if (Preview.IsMouseCaptured) Preview.ReleaseMouseCapture();
        Items.Remove(editing);
        if (originalEntry!=null) Items.Insert(originalIndex,originalEntry);
        Edit(null);
    }
    void MenuList()
    {
        if (OnCanvas) CanvasTools();
        Header(Preview.Level,Items.Count+" / "+LevelLimit+" items    ·    Select to edit or open a folder",
            path.Count==0 ? null : () => { path.Pop(); Refresh(); });
        foreach (var entry in Items)
        {
            var row = new DockPanel();
            var tile = new Border { Child=ItemIcon(entry,entry.Picture==null ? 21 : 28),
                Width=34, Height=34, Background=Ink(entry.Background=="" ? "#323149" : entry.Background), CornerRadius=new CornerRadius(7),
                Margin=new Thickness(0,0,11,0) };
            row.Children.Add(tile);
            var badge = new Border { Child=Text((entry.Action!="Tap" ? entry.Action+"  ·  " : "")+entry.Caption,13,entry.Folder ? "#80E4D0" : entry.Key.Code==0 ? "#FF9BAC" : "#CBCBE6"),
                Background=Ink("#1A1B2A"), CornerRadius=new CornerRadius(5),
                Padding=new Thickness(9,3,9,4), VerticalAlignment=VerticalAlignment.Center };
            DockPanel.SetDock(badge,Dock.Right);
            row.Children.Add(badge);
            row.Children.Add(Text(entry.Name,15));
            var open = Btn(row,() => {
                if (entry.Folder) { path.Push(entry); Refresh(); }
                else Edit(entry);
            });
            open.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            open.Padding=new Thickness(8,6,11,6);
            open.MouseEnter += (_,_) => Highlight(Items.IndexOf(entry));
            open.MouseLeave += (_,_) => Highlight(-1);
            var container = new DockPanel { Margin=new Thickness(0,0,0,6) };
            if (entry.Folder)
            {
                var edit = Btn("⋯",()=>Edit(entry));
                edit.ToolTip="Edit folder";
                edit.Margin=new Thickness(5,0,0,0);
                DockPanel.SetDock(edit,Dock.Right);
                container.Children.Add(edit);
            }
            container.Children.Add(open);
            Panel.Children.Add(container);
        }
        if (Items.Count == 0) Panel.Children.Add(Text("This folder is empty. Add its first command below.",14,"#BCBBD6"));
        var bar = new System.Windows.Controls.Primitives.UniformGrid { Rows=1 };
        var add = Btn("＋   Command",()=>Add(false),true);
        add.Margin=new Thickness(0,0,5,0);
        var folder = Btn("＋   Folder",()=>Add(true));
        folder.Margin=new Thickness(5,0,0,0);
        add.IsEnabled=Items.Count<LevelLimit;
        folder.IsEnabled=add.IsEnabled && path.Count<9;
        bar.Children.Add(add);
        bar.Children.Add(folder);
        var keyboard=Btn("＋ Keyboard",AddKeyboardFolder);
        keyboard.ToolTip="Add a folder with an editable keyboard canvas";
        keyboard.IsEnabled=folder.IsEnabled;
        keyboard.Margin=new Thickness(8,0,0,0);
        foreach (var button in new[]{add,folder,keyboard}) button.Padding=new Thickness(4,9,4,9);
        bar.Children.Add(keyboard);
        Actions.Children.Add(bar);
    }
    void SelectMenu(int index)
    {
        library.Active = index;
        path.Clear();
        editing = null;
        Refresh();
    }
    void AddMenu(bool duplicate)
    {
        string stem = duplicate ? DeckName.Substring(0,Math.Min(18,DeckName.Length)) + " copy" : "New menu";
        string name = stem;
        int count = 2;
        while (library.Decks.Any(d => string.Equals(d.Name.Trim(),name,StringComparison.OrdinalIgnoreCase)))
            name = stem+" "+count++;
        var menu = duplicate ? draft.Clone() : new Profile();
        library.Add(name,menu);
        SelectMenu(library.Decks.Count-1);
        if (!duplicate) { tab=0; Refresh(); }
        UpdateStatus(library.Current.Enabled!=true ? "Inactive   ·   Choose a free opener in Controls, then enable this menu in Menus." :
            duplicate ? "Copy created. Edit the name, then choose Commands." :
            "Add a command, then rename this menu under Menus.");
    }
    void Menus()
    {
        Header("Menus","Select a menu to edit. Each active menu needs its own shortcut.");
        Input("Selected menu name",DeckName,28,value=>{
            library.Current.Name=value;
            PreviewTitle.Text=value+"    /    "+Preview.Layout;
            UpdateStatus();
        });
        Caption($"{library.EnabledMenus.Count()} active   ·   {library.Decks.Count} menus");
        foreach (var slot in library.Decks)
        {
            var line = new DockPanel { Margin=new Thickness(0,0,0,6) };
            bool enabled=slot.Enabled==true;
            var toggle=Btn(enabled ? "✓  Active" : "Inactive",()=>{
                slot.Enabled=!enabled;
                Rebuild();
                var open=slot.Menu.Open;
                var conflict=library.EnabledMenus.FirstOrDefault(d=>d!=slot && d.Menu.Open.Matches(open.Code,open.Mods));
                if (!enabled && conflict!=null) UpdateStatus($"{open} is also active for {conflict.Name}. Change an opener in Controls.",true);
            });
            toggle.Width=94;
            toggle.Margin=new Thickness(8,0,0,0);
            toggle.ToolTip=(enabled ? "Disable " : "Enable ")+slot.Name;
            if (enabled)
            {
                toggle.Foreground=Ink("#83EBD3");
                toggle.Background=Ink("#1C393C");
                toggle.BorderBrush=Ink("#357069");
            }
            DockPanel.SetDock(toggle,Dock.Right);
            line.Children.Add(toggle);
            var row = new DockPanel();
            var badge = Text((slot.Menu.OnRelease ? "Hold  ·  " : "Toggle  ·  ")+slot.Menu.Open,13,"#BBB9DE");
            DockPanel.SetDock(badge,Dock.Right);
            row.Children.Add(badge);
            bool selected=slot==library.Current;
            var name=Text((selected ? "●   " : "○   ")+slot.Name,15,selected ? "#D4C8FF" : "#EDF0FF");
            row.Children.Add(name);
            if (selected)
            {
                var box = Panel.Children.OfType<TextBox>().First();
                box.TextChanged += (_,_)=>name.Text="●   "+slot.Name;
            }
            var button=Btn(row,()=>SelectMenu(library.Decks.IndexOf(slot)),selected);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            line.Children.Add(button);
            Panel.Children.Add(line);
        }
        var keyboard=Btn("＋   Keyboard canvas",AddKeyboard,true);
        keyboard.Margin=new Thickness(0,8,0,0);
        Panel.Children.Add(keyboard);
        var note=Text("Set each opener and its behavior in Controls. Use Active menus in the tray to enable or disable shortcuts without opening settings.",13,"#AFB3D1");
        note.TextWrapping=TextWrapping.Wrap;
        note.Margin=new Thickness(0,12,0,0);
        Panel.Children.Add(note);
        var bar = new System.Windows.Controls.Primitives.UniformGrid { Rows=1 };
        var remove=Btn("Delete",()=>{
            if (MessageBox.Show(this,"Delete “"+DeckName+"” and all its commands?","Delete menu",
                MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
            library.Decks.RemoveAt(library.Active);
            SelectMenu(Math.Max(0,library.Active-1));
        });
        remove.Foreground=Ink("#FF9CB2");
        remove.IsEnabled=library.Decks.Count>1;
        var copy=Btn("Duplicate",()=>AddMenu(true));
        copy.Margin=new Thickness(6,0,6,0);
        bar.Children.Add(remove);
        bar.Children.Add(copy);
        bar.Children.Add(Btn("＋   New",()=>AddMenu(false),true));
        Actions.Children.Add(bar);
    }
    void Add(bool folder)
    {
        Entry entry = folder ? new Entry { Name="New folder", Icon="Folder", Children=new() } : new();
        if (OnCanvas) entry.Tile=CanvasTile.Place(Items,new CanvasTile());
        Items.Add(entry);
        Edit(entry);
        originalEntry=null;
    }
    void Caption(string name)
    {
        var text = Text(name,13,"#BEC1DA");
        text.Margin=new Thickness(0,9,0,6);
        Panel.Children.Add(text);
    }
    void Input(string label,string current,int length,Action<string> change)
    {
        Caption(label);
        var box = new TextBox { Text=current, MaxLength=length };
        box.TextChanged += (_,_) => { change(box.Text); Highlight(Items.IndexOf(editing)); };
        Panel.Children.Add(box);
    }
    void Choice(string label,IEnumerable<string> options, string current,Action<string> set)
    {
        Caption(label);
        var wrap = new WrapPanel();
        foreach (var option in options)
        {
            var button=Btn(option,()=>{ set(option); Rebuild(); },option==current);
            button.Margin=new Thickness(0,0,5,4);
            button.Padding=new Thickness(10,7,10,7);
            button.FontSize=13;
            wrap.Children.Add(button);
        }
        Panel.Children.Add(wrap);
    }
    void Rebuild()
    {
        double offset = Scroller.VerticalOffset;
        Refresh();
        Scroller.ScrollToVerticalOffset(offset);
    }
    void ChooseImage(Entry entry)
    {
        var dialog=new Microsoft.Win32.OpenFileDialog {
            Title="Choose an icon image",
            Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico",
            CheckFileExists=true
        };
        if (dialog.ShowDialog(this)==true) ImportImage(entry,dialog.FileName);
    }
    void ImportImage(Entry entry,string path)
    {
        string encoded;
        try { encoded=IconImage.Import(path); }
        catch (Exception ex) when (ex is System.IO.InvalidDataException or System.IO.IOException or UnauthorizedAccessException or
            FormatException or NotSupportedException or ArgumentException or InvalidOperationException or
            System.Runtime.InteropServices.COMException)
        {
            UpdateStatus(ex is System.IO.InvalidDataException ? ex.Message :
                "Cannot open image. Try a PNG, JPEG, BMP, GIF or ICO file.",true);
            return;
        }
        entry.IconPng=encoded;
        if (entry.DisplayMode(draft) is "Key only" or "Name + key")
            entry.Display=entry.Folder ? "Icon + name" : "Icon + key";
        Rebuild();
        UpdateStatus("Image added. Save & close to keep it in this menu.");
    }
    void ImageRow(Entry entry)
    {
        var row=new DockPanel { Margin=new Thickness(0,9,0,0) };
        row.Children.Add(new Border { Child=ItemIcon(entry,31),Background=Ink("#30334B"),
            Width=40,Height=40,CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,8,0) });
        if (!string.IsNullOrEmpty(entry.IconPng))
        {
            var reset=Btn("Remove",()=>{ entry.IconPng=null; Rebuild(); });
            reset.Margin=new Thickness(8,0,0,0);
            DockPanel.SetDock(reset,Dock.Right);
            row.Children.Add(reset);
        }
        var choose=Btn(entry.Picture==null ? "Choose image…" : "Replace image…",()=>ChooseImage(entry),true);
        choose.ToolTip="PNG, JPEG, BMP, GIF or ICO  ·  Up to 32 MB";
        row.Children.Add(choose);
        Panel.Children.Add(row);
    }
    void Details(Entry e)
    {
        Header(e.Folder ? "Edit folder" : "Edit command",Preview.Level + "    /    Item " + (Items.IndexOf(e)+1),
            ()=> Edit(null));
        Input("Name",e.Name,32,value=>e.Name=value);
        if (!e.Folder) Record("Send shortcut",e.Key,value=>e.Key=value,false);
        if (OnCanvas) TileInspector(e);
        if (e.Folder)
        {
            if (e.Children.Count<=Profile.Capacity || draft.Shape=="Canvas")
                Choice("Inside folder",new[]{"Menu layout","Canvas"},e.CanvasFolder ? "Canvas" : "Menu layout",
                    value=>e.CanvasFolder=value=="Canvas");
            else Caption("Canvas folder   ·   More than 12 items");
        }
        if (!e.Folder)
        {
            Choice("Key action",draft.OnRelease ? Profile.Actions.Take(2) : Profile.Actions,
                draft.OnRelease && e.Continuous ? "Tap" : e.Action,value=>e.Action=value);
            if (e.Action=="Double tap" || (!draft.OnRelease && e.Action=="Repeat"))
                Range("Time between presses",40,1000,10,e.Interval," ms",v=>e.Interval=v);
            if (draft.OnRelease) Caption(e.Continuous ? e.Action+" acts as Tap in release mode." : "Release the opener to run this command.");
            else if (e.Continuous)
            {
                var help=Text("Hold the left mouse button or Select. Release to stop. Hover is disabled for this command.",13,"#80E4D0");
                help.TextWrapping=TextWrapping.Wrap;
                Panel.Children.Add(help);
            }
        }
        var styles=Profile.Styles.Where(mode=>!e.Folder || mode!="Key only");
        Choice("Display",new[]{"Default"}.Concat(styles),e.Display,value=>e.Display=value);
        ImageRow(e);
        if (e.Folder || (!draft.OnRelease && !e.Continuous))
            Choice(e.Folder ? "Enter folder" : "Run command",new[]{"Default","Click","Hover"},e.Trigger,value=>e.Trigger=value);
        if (e.OnHover(draft))
        {
            Choice("Hover timing",new[]{"Menu default","Custom"},e.Dwell==0 ? "Menu default" : "Custom",
                value=>e.Dwell=value=="Custom" ? draft.Dwell : 0);
            if (e.Dwell!=0) Range("Item hover delay",50,3000,25,e.Dwell," ms",v=>e.Dwell=v);
        }
        Input("Tooltip description",e.Hint,120,value=>e.Hint=value);
        Caption("Built-in icons");
        var icons = new WrapPanel();
        foreach (var name in Icons.Paths.Keys)
        {
            var button = Btn(Glyph(name,e.Tint=="" ? draft.Accent : e.Tint,19),()=>{
                e.IconPng=null;
                e.Icon=name;
                Rebuild();
            },e.Picture==null && name==e.Icon);
            button.Padding=new Thickness(7);
            button.Margin=new Thickness(0,0,4,4);
            button.ToolTip=name;
            icons.Children.Add(button);
        }
        Panel.Children.Add(icons);
        Palette(e.DisplayMode(draft)=="Key only" ? "Key color" : e.Picture!=null ? "Selection color" : "Icon color",
            e.Tint,value=>e.Tint=value,true);
        Palette("Item background",e.Background,value=>{
            e.Background=value;
            if (value!="" && e.Opacity==0) e.Opacity=65;
        },true,true);
        if (e.Background != "")
            Range("Background opacity",0,100,5,e.Opacity,"%",v=>{ e.Opacity=v; Preview.InvalidateVisual(); });
        var bar = new DockPanel();
        void Move(int step)
        {
            int index=Items.IndexOf(e);
            Items.Remove(e);
            Items.Insert(index+step,e);
            Refresh();
        }
        var up = Btn("↑",()=>Move(-1));
        var down = Btn("↓",()=>Move(1));
        up.IsEnabled=Items.IndexOf(e)>0;
        down.IsEnabled=Items.IndexOf(e)<Items.Count-1;
        up.ToolTip="Move earlier";
        down.ToolTip="Move later";
        down.Margin=new Thickness(5,0,8,0);
        var remove=Btn("Delete",()=>{
            if (e.Folder && e.Children.Count>0 && MessageBox.Show(this,"Delete this folder and all its commands?",
                "Delete folder",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
            Items.Remove(e);
            Edit(null);
        });
        remove.Foreground=Ink("#FF9CB2");
        var done = Btn(e.Folder ? "Open folder  ›" : "Done",()=>{
            if (e.Folder) path.Push(e);
            Edit(null);
        },true);
        done.Margin=new Thickness(10,0,0,0);
        foreach (var b in new[]{up,down,remove,done}) bar.Children.Add(b);
        Actions.Children.Add(bar);
    }

    void Range(string label,int min,int max,int step,int current,string suffix,Action<int> set)
    {
        var row = new DockPanel { Margin=new Thickness(0,12,5,3) };
        var value = Text(current+suffix,14,"#C3B6FF");
        DockPanel.SetDock(value,Dock.Right);
        row.Children.Add(value);
        row.Children.Add(Text(label,13,"#BEC1DA"));
        Panel.Children.Add(row);
        var slider = new Slider { Minimum=min, Maximum=max, Value=current, TickFrequency=step,
            IsSnapToTickEnabled=true, IsMoveToPointEnabled=true };
        slider.ValueChanged += (_,_) => { set((int)slider.Value); value.Text=(int)slider.Value+suffix; };
        Panel.Children.Add(slider);
    }
    void WheelControls()
    {
        var ring=draft.Wheel;
        var note=Text("",12,"#B3B7D3");
        note.TextWrapping=TextWrapping.Wrap;
        note.Margin=new Thickness(0,5,0,0);
        var refreshers=new List<Action>();
        bool syncing=false;
        void Sync()
        {
            syncing=true;
            foreach (var refresh in refreshers) refresh();
            syncing=false;
            Preview.Resize();
            note.Text=$"Diameter: {ring.Outer*2:0} px before scaling";
            if (Items.Count>1 && ring.GapFor(Items.Count)<ring.Gap)
                note.Text+=$"   ·   Gap limited to {ring.GapFor(Items.Count):0.#} px on this level";
        }
        void Measure(string label,int min,int max,Func<int> get,Action<int> set)
        {
            var row=new DockPanel { Margin=new Thickness(0,8,0,0) };
            var box=new TextBox { Width=62,Padding=new Thickness(6,3,6,3),TextAlignment=TextAlignment.Right,
                ToolTip=$"{min}–{max} px",MaxLength=4 };
            DockPanel.SetDock(box,Dock.Right);
            row.Children.Add(box);
            row.Children.Add(Text(label+"  ·  "+min+"–"+max+" px",13,"#BEC1DA"));
            var slider=new Slider { Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,
                IsMoveToPointEnabled=true,SmallChange=1,LargeChange=10 };
            void Commit()
            {
                if (int.TryParse(box.Text,out int value)) set(Math.Max(min,Math.Min(max,value)));
                Sync();
            }
            box.LostKeyboardFocus+=(_,_)=>Commit();
            box.PreviewKeyDown+=(_,e)=>{
                if (e.Key!=Key.Enter) return;
                e.Handled=true;
                Commit();
                box.SelectAll();
            };
            slider.ValueChanged+=(_,_)=>{
                if (syncing) return;
                set((int)slider.Value);
                Sync();
            };
            refreshers.Add(()=>{ slider.Value=get(); box.Text=get().ToString(); });
            Panel.Children.Add(row);
            Panel.Children.Add(slider);
        }
        Measure("Wheel radius",WheelSettings.MinRadius,WheelSettings.MaxRadius,()=>ring.Radius,ring.SetRadius);
        Measure("Item size",WheelSettings.MinSize,WheelSettings.MaxSize,()=>ring.Size,ring.SetSize);
        Measure("Gap between items",0,WheelSettings.MaxGap,()=>ring.Gap,v=>ring.Gap=v);
        Panel.Children.Add(note);
        Sync();
    }

    void Appearance()
    {
        Header("Appearance","Choose a layout and adjust the overlay.");
        if (CanvasFolder) Caption("Canvas folder   ·   Layout below applies to the main menu.");
        Choice("Layout",draft.RequiresCanvas ? new[]{"Canvas"} : Profile.Shapes,draft.Shape,v=>draft.Shape=v);
        if (Preview.Layout=="Grid")
        {
            Choice("Columns",new[]{"Auto"}.Concat(Enumerable.Range(1,Profile.Capacity).Select(i=>i.ToString())),
                draft.GridColumns==0 ? "Auto" : draft.GridColumns.ToString(),
                v=>draft.GridColumns=v=="Auto" ? 0 : int.Parse(v));
            Range("Gap between cells",0,32,1,draft.GridGap," px",v=>{ draft.GridGap=v; Preview.Resize(); });
        }
        if (OnCanvas)
        {
            if (draft.RequiresCanvas) Caption("Other layouts support up to 12 items per level.");
            Panel.Children.Add(Btn("Arrange commands  ›",()=>{ tab=0; Refresh(); },true));
        }
        Caption("Overlay labels  ·  Leave all off for menu only");
        var labels=new WrapPanel();
        void Toggle(string name,bool enabled,Action<bool> set)
        {
            var button=Btn((enabled ? "✓  " : "○  ")+name,()=>{ set(!enabled); Rebuild(); },enabled);
            button.Padding=new Thickness(10,7,10,7);
            button.Margin=new Thickness(0,0,5,4);
            labels.Children.Add(button);
        }
        Toggle("Title",draft.ShowHeading,v=>draft.ShowHeading=v);
        Toggle("Item hint",draft.ShowHint,v=>draft.ShowHint=v);
        Toggle("Key guide",draft.ShowGuide,v=>draft.ShowGuide=v);
        Panel.Children.Add(labels);
        if (Preview.Layout=="Wheel") WheelControls();
        Choice("Item display",Profile.Styles,draft.Display,v=>draft.Display=v);
        Palette("Accent",draft.Accent,v=>draft.Accent=v,false);
        Choice("Pointer",Profile.Cursors,draft.Cursor,v=>draft.Cursor=v);
        if (draft.ShowHint) Choice("Tooltip descriptions",new[]{"Show","Hide"},draft.Descriptions ? "Show" : "Hide",v=>draft.Descriptions=v=="Show");
        Range("Overlay size",60,160,5,draft.Scale,"%",v=>draft.Scale=v);
        Range("Background dimming",0,90,5,draft.Shade,"%",v=>draft.Shade=v);
    }
    void Controls()
    {
        Header("Controls","Select a binding, then press a key or mouse button.");
        Record("Menu shortcut",draft.Open,v=>draft.Open=v);
        Choice("Opening behavior",new[]{"Toggle","Hold & release"},draft.OnRelease ? "Hold & release" : "Toggle",
            v=>draft.OnRelease=v=="Hold & release");
        if (draft.OnRelease)
        {
            var help=Text("Hold the shortcut, point to a command and release to run it. Esc or release on empty space cancels. Hold and Repeat actions send one tap.",13,"#80E4D0");
            help.TextWrapping=TextWrapping.Wrap;
            Panel.Children.Add(help);
        }
        else
        {
            Choice("After a command",new[]{"Close menu","Stay open"},draft.StayOpen ? "Stay open" : "Close menu",
                v=>draft.StayOpen=v=="Stay open");
            if (draft.StayOpen) Caption("Close with Esc or the opener. Back only leaves folders.");
        }
        Record("Previous item",draft.Previous,v=>draft.Previous=v);
        Record("Next item",draft.Next,v=>draft.Next=v);
        Record("Select",draft.Choose,v=>draft.Choose=v);
        Record("Go back",draft.Back,v=>draft.Back=v);
        Choice("Enter folders",Profile.Modes,draft.OpenFolder,v=>draft.OpenFolder=v);
        if (!draft.OnRelease) Choice("Run commands",Profile.Modes,draft.Execute,v=>draft.Execute=v);
        Range("Hover delay",150,1500,50,draft.Dwell," ms",v=>draft.Dwell=v);
        var delivery=draft.Delivery;
        if (draft.OnRelease && (draft.Open.Mouse || draft.Open.Modifier))
            Caption("Mouse and modifier holds keep the target focused.");
        else if (draft.NeedsLiveInput)
        {
            var focus=Text("Stay open, Hold and Repeat keep the target focused so it can receive keys while the menu is visible.",13,"#80E4D0");
            focus.TextWrapping=TextWrapping.Wrap;
            focus.Margin=new Thickness(0,12,0,0);
            Panel.Children.Add(focus);
        }
        else Choice("Focus while open",new[]{"Focus overlay","Keep target focused"},delivery.KeepFocus ? "Keep target focused" : "Focus overlay",
            v=>delivery.KeepFocus=v=="Keep target focused");
        Choice("Keyboard delivery",new[]{"Scan codes","Virtual keys"},delivery.VirtualKeys ? "Virtual keys" : "Scan codes",
            v=>delivery.VirtualKeys=v=="Virtual keys");
        Range("Wait before sending",0,600,20,delivery.Delay," ms",v=>delivery.Delay=v);
        Range("Modifier lead time",0,150,5,delivery.Lead," ms",v=>delivery.Lead=v);
        Range("Key hold duration",40,500,10,delivery.Hold," ms",v=>delivery.Hold=v);
        var tip=Text("Esc always closes. Scroll to navigate, left-click to select and right-click to go back.",13,"#B2B5D2");
        tip.TextWrapping=TextWrapping.Wrap;
        tip.Margin=new Thickness(0,12,0,0);
        Panel.Children.Add(tip);
    }

    void Record(string label,Binding current,Action<Binding> set,bool mouse=true)
    {
        var row=new DockPanel { Margin=new Thickness(0,6,0,0) };
        Button b=null;
        b=Btn(current.ToString(),()=>{
            StopRecording();
            recorder=b;
            originalText=(string)b.Content;
            b.Content="Listening…";
            captured=set;
            allowMouse=mouse;
            UpdateStatus(mouse ? "Tap a key, middle or side button. Esc cancels." : "Tap Alt alone or hold a chord, then release. Esc cancels.");
        },true);
        b.MinWidth=134;
        b.MaxWidth=260;
        DockPanel.SetDock(b,Dock.Right);
        row.Children.Add(b);
        row.Children.Add(Text(label));
        Panel.Children.Add(row);
    }
    void StopRecording()
    {
        if (recorder==null) return;
        recorder.Content=originalText;
        recorder=null;
        chord=null;
        tappedModifier=0;
        UpdateStatus();
    }
    void Accept(int vk)
    {
        var b=new Binding(vk,(int)Keyboard.Modifiers & 7);
        if (!b.Valid(allowMouse)) return;
        StopRecording();
        captured(b);
        Rebuild();
    }
    void RecordKey(object sender,KeyEventArgs e)
    {
        if (Native.Virtual(e)==27)
        {
            e.Handled=true;
            if (!e.IsRepeat) CancelEdit();
            return;
        }
        if (recorder==null) return;
        e.Handled=true;
        if (e.IsRepeat) return;
        int vk=Binding.Normalize(Native.Virtual(e));
        if (vk is 16 or 17 or 18)
        {
            if (chord==null) tappedModifier=vk;
            else chord.Mods |= vk==16 ? 4 : vk==17 ? 2 : 1;
            recorder.Content=chord?.ToString() ?? new Binding(vk).ToString();
            return;
        }
        tappedModifier=0;
        if (allowMouse)
        {
            Accept(vk);
            return;
        }
        ExtendChord(vk,(int)Keyboard.Modifiers & 7);
    }
    void ExtendChord(int vk,int mods)
    {
        var next=new Binding(vk,mods);
        if (!next.Valid(false)) return;
        if (chord==null) chord=next;
        else if (!chord.Keys().Contains(vk) && chord.Extra.Count<7)
        {
            chord.Extra.Add(vk);
            chord.Mods |= next.Mods;
        }
        recorder.Content=chord.ToString();
    }
    void ReleaseKey(object sender,KeyEventArgs e)
    {
        if (recorder==null) return;
        e.Handled=true;
        int vk=Binding.Normalize(Native.Virtual(e));
        if (chord==null)
        {
            if (vk==tappedModifier && tappedModifier!=0)
            {
                var tap=new Binding(vk);
                StopRecording();
                captured(tap);
                Rebuild();
            }
            return;
        }
        if (!chord.Keys().Contains(vk)) return;
        if (chord.Keys().Any(Native.Down)) return;
        var result=chord;
        StopRecording();
        captured(result);
        Rebuild();
    }
    void RecordMouse(object sender,MouseButtonEventArgs e)
    {
        if (recorder==null) return;
        int code=e.ChangedButton switch { MouseButton.Middle=>4, MouseButton.XButton1=>5, MouseButton.XButton2=>6, _=>0 };
        if (code==0 || !allowMouse) { StopRecording(); return; }
        e.Handled=true;
        Accept(code);
    }
    void CancelClick(object sender,RoutedEventArgs e) => Close();
    void SaveClick(object sender,RoutedEventArgs e)
    {
        try { save(library); Close(); }
        catch (Exception ex) { UpdateStatus(ex.Message,true); }
    }
    void TestClick(object sender,RoutedEventArgs e)
    {
        try { draft.Validate(); test(draft); }
        catch (Exception ex) { UpdateStatus(ex.Message,true); }
    }
    public void Rehearsed(Entry entry) => UpdateStatus(entry==null ? "Test closed. No keys sent." :
        "Test selected: "+entry.Name+"   ·   "+entry.Caption+"   ·   Nothing sent.");
}
