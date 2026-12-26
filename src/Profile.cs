using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace OrbitDeck;

public class Binding
{
    public int Code { get; set; }
    public int Mods { get; set; }
    public List<int> Extra { get; set; } = new();
    public IEnumerable<int> Keys() => new[] {Code}.Concat(Extra);
    public bool Mouse => Code is 4 or 5 or 6;
    public bool Modifier => Code is 16 or 17 or 18;
    public static int Normalize(int vk) => vk switch {
        160 or 161 => 16, 162 or 163 => 17, 164 or 165 => 18, _ => vk
    };
    public Binding() { }
    public Binding(int code, int mods = 0) { Code = code; Mods = mods; }
    public bool Matches(int code, int mods) => Code == code && Mods == mods;
    public override string ToString()
    {
        var name = Code switch {
            0 => "Not set", 16 => "Shift", 17 => "Ctrl", 18 => "Alt",
            4 => "Middle", 5 => "Mouse 4", 6 => "Mouse 5", 13 => "Enter", 27 => "Esc",
            20 => "Caps", 33 => "PgUp", 34 => "PgDn", 8 => "Backspace", 32 => "Space",
            >= 48 and <= 57 => ((char)Code).ToString(),
            _ => KeyInterop.KeyFromVirtualKey(Code).ToString()
        };
        return ((Mods & 2) != 0 ? "Ctrl+" : "") + ((Mods & 4) != 0 ? "Shift+" : "")
            + ((Mods & 1) != 0 ? "Alt+" : "") + name
            + string.Concat(Extra.Select(vk => "+" + new Binding(vk)));
    }
    public bool Valid(bool allowMouse) => Mods >= 0 && Mods <= 7 && (Mouse ? allowMouse : Modifier ? Mods == 0 && Extra?.Count == 0 :
        Code >= 8 && Code < 255 && KeyInterop.KeyFromVirtualKey(Code) != Key.None &&
        Code is not (27 or 91 or 92 or >= 160 and <= 165));
}

public class Entry
{
    public string Name { get; set; } = "New command";
    public string Hint { get; set; } = "";
    public string Icon { get; set; } = "Bolt";
    string iconPng;
    BitmapSource picture;
    bool pictureLoaded;
    public string IconPng
    {
        get => iconPng;
        set { iconPng=value; picture=null; pictureLoaded=false; }
    }
    internal BitmapSource Picture
    {
        get
        {
            if (!pictureLoaded)
            {
                picture=IconImage.Decode(iconPng);
                pictureLoaded=true;
            }
            return picture;
        }
    }
    public string Tint { get; set; } = "";
    public string Background { get; set; } = "";
    public int Opacity { get; set; } = 65;
    public string Display { get; set; } = "Default";
    public string Trigger { get; set; } = "Default";
    public int Dwell { get; set; }
    public bool CanvasFolder { get; set; }
    public CanvasTile Tile { get; set; }
    string action;
    int? interval;
    public string Action { get => action ?? "Tap"; set => action=value; }
    public int Interval { get => interval ?? 100; set => interval=value; }
    public bool Continuous => !Folder && Action is "Hold" or "Repeat";
    public Entry ForRelease()
    {
        if (!Continuous) return this;
        var tap=(Entry)MemberwiseClone();
        tap.Action="Tap";
        return tap;
    }
    public Binding Key { get; set; } = new();
    public List<Entry> Children { get; set; }
    public bool Folder => Children != null;
    public string Caption => Folder ? Children.Count + " items" : Key.ToString();
    public string DisplayMode(Profile p)
    {
        var mode=Display=="Default" ? p.Display : Display;
        return Folder && mode=="Key only" ? "Icon + name" : mode;
    }
    public bool OnHover(Profile p) => !Continuous && (Folder || !p.OnRelease) &&
        (Trigger == "Default" ? Folder ? p.OpenFolder : p.Execute : Trigger) == "Hover";
    public int Delay(Profile p) => Dwell == 0 ? p.Dwell : Dwell;
}

public class WheelSettings
{
    public const int MinRadius=80, MaxRadius=640, MinSize=32, MaxSize=400, MaxGap=240;
    public const int MinCenter=30;
    public int Radius { get; set; } = 160;
    public int Size { get; set; } = 124;
    public int Gap { get; set; } = 6;
    public double Inner => Radius - Size/2.0;
    public double Outer => Radius + Size/2.0;
    // A shared menu can have very different item counts at each level.
    public double GapFor(int count) => count<=1 ? 0 : Math.Min(Gap,2*Math.PI*Radius/count-32);
    public void SetRadius(int value)
    {
        Radius=value;
        Size=Math.Min(Size,2*(Radius-MinCenter));
    }
    public void SetSize(int value)
    {
        Size=value;
        Radius=Math.Max(Radius,MinCenter+(Size+1)/2);
    }
}

public class DeliverySettings
{
    public bool KeepFocus { get; set; }
    public bool VirtualKeys { get; set; }
    public int Delay { get; set; } = 140;
    public int Hold { get; set; } = 100;
    public int Lead { get; set; } = 35;
}

public class Profile
{
    WheelSettings wheel;
    DeliverySettings delivery;
    public WheelSettings Wheel { get => wheel ??= new(); set => wheel=value; }
    public DeliverySettings Delivery { get => delivery ??= new(); set => delivery=value; }
    public static bool IsColor(string color) => color?.Length==7 && color[0]=='#' && color.Skip(1).All(Uri.IsHexDigit);
    public const int Capacity = 12;
    public bool OnRelease { get; set; }
    public bool StayOpen { get; set; }
    public bool NeedsLiveInput => !OnRelease && (StayOpen || AllItems(Items).Any(e=>e.Continuous));
    // Hook-only openers do not grant Windows foreground activation rights.
    public bool KeepTarget => Delivery.KeepFocus || NeedsLiveInput || (OnRelease && (Open.Mouse || Open.Modifier));
    public int GridColumns { get; set; } // Zero keeps the original automatic layout.
    int? gridGap;
    public int GridGap { get => gridGap ?? 8; set => gridGap=value; }
    public static IEnumerable<Entry> AllItems(List<Entry> entries)
    {
        foreach (var item in entries)
        {
            yield return item;
            if (item.Folder) foreach (var child in AllItems(item.Children)) yield return child;
        }
    }
    public bool RequiresCanvas => Items.Count>Capacity || AllItems(Items).Any(e=>!e.CanvasFolder && e.Children?.Count>Capacity);
    public static readonly string[] Actions = { "Tap", "Double tap", "Hold", "Repeat" };
    public static readonly string[] Colors = { "#AD98FF", "#55E2C1", "#6BB9FF", "#FFBA72", "#FF82AC", "#D3EA72", "#E52845", "#FFFFFF" };
    public static readonly string[] Styles = { "Icon + key", "Icon only", "Key only", "Icon + name", "Name + key" };
    public static readonly string[] Modes = { "Click", "Hover" };
    public static readonly string[] Shapes = { "Wheel", "Grid", "Stack", "Canvas" };
    public static readonly string[] Cursors = { "Dot", "Crosshair", "Arrow", "Hidden" };
    public string Shape { get; set; } = "Wheel";
    public string Cursor { get; set; } = "Dot";
    public string Accent { get; set; } = Colors[0];
    public string Display { get; set; } = Styles[0];
    public string OpenFolder { get; set; } = "Click";
    public string Execute { get; set; } = "Click";
    public bool Descriptions { get; set; } = true;
    public bool ShowHeading { get; set; }
    public bool ShowHint { get; set; }
    public bool ShowGuide { get; set; }
    public int Dwell { get; set; } = 500;
    public int Scale { get; set; } = 100;
    public int Shade { get; set; } = 0;
    public Binding Open { get; set; } = new Binding(119);
    public Binding Next { get; set; } = new Binding(39);
    public Binding Previous { get; set; } = new Binding(37);
    public Binding Choose { get; set; } = new Binding(13);
    public Binding Back { get; set; } = new Binding(8);
    public List<Entry> Items { get; set; } = new();
    public Binding[] Controls() => new[] { Open, Previous, Next, Choose, Back };
    public static Profile Sample()
    {
        Entry Item(string title, string icon, int key, string hint, int mods = 0) =>
            new Entry { Name = title, Icon = icon, Key = new Binding(key, mods), Hint = hint };
        return new Profile { Items = new List<Entry> {
            Item("Map", "Map", 77, "Show the world map"),
            Item("Inventory", "Bag", 73, "Open your backpack"),
            new Entry { Name = "Squad", Icon = "Group", Tint = Colors[1], Hint = "Pings and team actions",
                Children = new List<Entry> {
                    Item("Rally", "Flag", 71, "Mark a rally point", 2),
                    Item("Assist", "Target", 84, "Assist your teammate"),
                    Item("Voice", "Mic", 86, "Toggle team voice")
                } },
            Item("Abilities", "Bolt", 75, "Browse learned abilities"),
            Item("Heal", "Heart", 49, "Use a healing item"),
            Item("Journal", "Book", 74, "Read the quest log"),
            Item("Loadout", "Shield", 76, "Switch equipment sets", 4),
            Item("Mount", "Horse", 72, "Call your mount")
        }};
    }

    public void Validate()
    {
        void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
        Require(Wheel.Radius is >= WheelSettings.MinRadius and <= WheelSettings.MaxRadius
            && Wheel.Size is >= WheelSettings.MinSize and <= WheelSettings.MaxSize
            && Wheel.Inner>=WheelSettings.MinCenter && Wheel.Gap is >= 0 and <= WheelSettings.MaxGap
            && Delivery.Delay is >= 0 and <= 600 && Delivery.Hold is >= 40 and <= 500
            && Delivery.Lead is >= 0 and <= 150, "Invalid wheel or delivery settings.");
        Require(Shapes.Contains(Shape) && Cursors.Contains(Cursor) && IsColor(Accent)
            && GridColumns is >= 0 and <= Capacity && GridGap is >= 0 and <= 32
            && Styles.Contains(Display) && Modes.Contains(OpenFolder) && Modes.Contains(Execute)
            && Scale >= 60 && Scale <= 160 && Shade >= 0 && Shade <= 90 && Dwell >= 150 && Dwell <= 1500,
            "Invalid appearance or timing.");
        var bindings = Controls();
        Require(bindings.All(b => b != null && b.Valid(true) && b.Code != 27 && b.Extra?.Count == 0)
            && bindings.Select(b => (b.Code, b.Mods)).Distinct().Count() == bindings.Length,
            "Choose distinct controls. Escape is reserved for closing the menu.");
        void Check(List<Entry> entries, int depth, bool canvas)
        {
            int limit=canvas ? CanvasTile.Limit : Capacity;
            Require(entries != null && entries.Count > 0 && entries.Count <= limit && depth <= 10,
                $"Each level needs 1–{limit} items. You can nest up to 10 levels.");
            foreach (var e in entries)
            {
                Require(e != null && !string.IsNullOrWhiteSpace(e.Name) && e.Name.Length <= 32 &&
                    e.Hint != null && e.Hint.Length <= 120, "Enter a name for every item.");
                Require(Icons.Paths.ContainsKey(e.Icon) && (e.Tint == "" || IsColor(e.Tint))
                    && (e.Background == "" || IsColor(e.Background)) && e.Opacity >= 0 && e.Opacity <= 100
                    && (e.Dwell == 0 || e.Dwell is >= 50 and <= 3000)
                    && (e.Display == "Default" || Styles.Contains(e.Display))
                    && (e.Trigger == "Default" || Modes.Contains(e.Trigger)), "Invalid item style.");
                Require(Actions.Contains(e.Action) && e.Interval is >= 40 and <= 1000,
                    "Invalid command behavior or interval.");
                Require(e.Tile == null || e.Tile.Valid, "Invalid canvas position, size or shape.");
                if (e.Folder) Check(e.Children, depth + 1, e.CanvasFolder || Shape=="Canvas");
                else if (e.Key?.Code == 0) Require(e.Key.Extra?.Count==0 && e.Key.Mods==0,"Invalid empty shortcut.");
                else Require(e.Key != null && e.Key.Valid(false) && e.Key.Extra != null &&
                    e.Key.Extra.All(vk => !new Binding(vk).Modifier) &&
                    e.Key.Extra.Count <= 7 && e.Key.Keys().Distinct().Count() == e.Key.Extra.Count + 1 &&
                    e.Key.Keys().All(vk => new Binding(vk).Valid(false) && !Open.Matches(vk,e.Key.Mods)),
                    "Set a keyboard shortcut different from the opener for " + e.Name + ".");
            }
            if (canvas) CanvasTile.ArrangeMissing(entries);
        }
        Check(Items, 1, Shape=="Canvas");
    }

    public Profile Clone() => DeckLibrary.Copy(this);
}

public class NamedMenu
{
    public bool? Enabled { get; set; }
    public string Name { get; set; } = "Default";
    public Profile Menu { get; set; } = Profile.Sample();
}

public class DeckLibrary
{
    List<string> palette;
    public List<string> Palette { get => palette ??= new(); set => palette=value; }
    // Retain the original JSON index for editor selection, independent of enabled openers.
    public int Active { get; set; }
    public List<NamedMenu> Decks { get; set; } = new() { new NamedMenu { Enabled=true } };
    public NamedMenu Current => Decks[Active];
    [System.Runtime.Serialization.IgnoreDataMember]
    public IEnumerable<NamedMenu> EnabledMenus => Decks.Where(d=>d.Enabled==true);
    public NamedMenu BoundTo(int code,int mods) => EnabledMenus.FirstOrDefault(d=>d.Menu.Open.Matches(code,mods));
    public void Add(string name,Profile menu)
    {
        var open=menu.Open;
        Decks.Add(new NamedMenu { Name=name, Menu=menu, Enabled=BoundTo(open.Code,open.Mods)==null });
    }
    public static T Copy<T>(T source)
    {
        var serializer = new DataContractJsonSerializer(typeof(T));
        using var stream = new MemoryStream();
        serializer.WriteObject(stream,source);
        stream.Position = 0;
        return (T)serializer.ReadObject(stream);
    }
    public void Validate()
    {
        if (Decks == null || Active < 0 || Active >= Decks.Count) throw new InvalidDataException("Choose an active menu.");
        if (!Palette.All(Profile.IsColor)) throw new InvalidDataException("Invalid palette.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bindings = new Dictionary<(int,int),string>();
        foreach (var deck in Decks)
        {
            if (deck?.Menu == null || string.IsNullOrWhiteSpace(deck.Name) || deck.Name.Length>28 || !names.Add(deck.Name.Trim()))
                throw new InvalidDataException("Give every menu a unique name.");
            try { deck.Menu.Validate(); }
            catch (InvalidDataException ex) { throw new InvalidDataException(deck.Name+": "+ex.Message); }
            if (deck.Enabled!=true) continue;
            var key=deck.Menu.Open;
            if (bindings.TryGetValue((key.Code,key.Mods),out var other))
                throw new InvalidDataException($"{key} is active for both {other} and {deck.Name}. Change an opener or disable one menu.");
            bindings.Add((key.Code,key.Mods),deck.Name);
        }
    }
    static DataContractJsonSerializer Serializer() => new(typeof(DeckLibrary));
    public static DeckLibrary Load(string path)
    {
        using var stream = File.OpenRead(path);
        var library = (DeckLibrary)Serializer().ReadObject(stream);
        if (library.Decks == null)
        {
            // Single-menu files predate named menus.
            stream.Position = 0;
            var profile = (Profile)new DataContractJsonSerializer(typeof(Profile)).ReadObject(stream);
            library = new DeckLibrary();
            library.Current.Menu = profile;
        }
        // Older builds allowed Escape as an output. Keep the item, never guess a replacement.
        void ReserveEscape(List<Entry> items)
        {
            foreach (var item in items)
                if (item.Folder) ReserveEscape(item.Children);
                else if (item.Key.Keys().Contains(27)) item.Key=new Binding();
        }
        foreach (var menu in library.Decks)
        {
            menu.Enabled ??= menu==library.Current;
            ReserveEscape(menu.Menu.Items);
        }
        library.Validate();
        return library;
    }
    public void Save(string path)
    {
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + ".tmp";
        using (var stream = File.Create(temp)) Serializer().WriteObject(stream, this);
        if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
        else File.Move(temp, path);
    }
}
