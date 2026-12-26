using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Windows.Input;

namespace OrbitDeck;

public class Binding
{
    public int Code { get; set; }
    public int Mods { get; set; }
    public List<int> Extra { get; set; } = new();
    public IEnumerable<int> Keys() => new[] {Code}.Concat(Extra);
    public bool Mouse => Code is 4 or 5 or 6;
    public Binding() { }
    public Binding(int code, int mods = 0) { Code = code; Mods = mods; }
    public bool Matches(int code, int mods) => Code == code && Mods == mods;
    public override string ToString()
    {
        var name = Code switch {
            4 => "Middle", 5 => "Mouse 4", 6 => "Mouse 5", 13 => "Enter", 27 => "Esc",
            33 => "PgUp", 34 => "PgDn", 8 => "Backspace", 32 => "Space",
            >= 48 and <= 57 => ((char)Code).ToString(),
            _ => KeyInterop.KeyFromVirtualKey(Code).ToString()
        };
        return ((Mods & 2) != 0 ? "Ctrl+" : "") + ((Mods & 4) != 0 ? "Shift+" : "")
            + ((Mods & 1) != 0 ? "Alt+" : "") + name
            + string.Concat(Extra.Select(vk => "+" + new Binding(vk)));
    }
    public bool Valid(bool allowMouse) => Mods >= 0 && Mods <= 7 && (Mouse ? allowMouse :
        Code >= 8 && Code < 255 && KeyInterop.KeyFromVirtualKey(Code) != Key.None &&
        Code is not (16 or 17 or 18 or 91 or 92 or >= 160 and <= 165));
}

public class Entry
{
    public string Name { get; set; } = "New command";
    public string Hint { get; set; } = "";
    public string Icon { get; set; } = "Bolt";
    public string Tint { get; set; } = "";
    public string Background { get; set; } = "";
    public int Opacity { get; set; } = 65;
    public string Display { get; set; } = "Default";
    public string Trigger { get; set; } = "Default";
    public Binding Key { get; set; } = new Binding(65);
    public List<Entry> Children { get; set; }
    public bool Folder => Children != null;
    public string Caption => Folder ? Children.Count + " items" : Key.ToString();
}

public class Profile
{
    public const int Capacity = 12;
    public static readonly string[] Colors = { "#AD98FF", "#55E2C1", "#6BB9FF", "#FFBA72", "#FF82AC", "#D3EA72", "#E52845", "#FFFFFF" };
    public static readonly string[] Styles = { "Icon + key", "Icon only", "Icon + name", "Name + key" };
    public static readonly string[] Modes = { "Click", "Hover" };
    public static readonly string[] Shapes = { "Wheel", "Grid", "Stack" };
    public static readonly string[] Cursors = { "Dot", "Crosshair", "Arrow", "Hidden" };
    public string Shape { get; set; } = "Wheel";
    public string Cursor { get; set; } = "Dot";
    public string Accent { get; set; } = Colors[0];
    public string Display { get; set; } = Styles[0];
    public string OpenFolder { get; set; } = "Click";
    public string Execute { get; set; } = "Click";
    public bool Descriptions { get; set; } = true;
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
            new Entry { Name="Heal", Icon="Heart", Key=new Binding(49), Hint="Use a healing item",
                Tint="#FFFFFF", Background="#E52845" },
            Item("Journal", "Book", 74, "Read the quest log"),
            Item("Loadout", "Shield", 76, "Switch equipment sets", 4),
            Item("Mount", "Horse", 72, "Call your mount")
        }};
    }

    public void Validate()
    {
        void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
        Require(Shapes.Contains(Shape) && Cursors.Contains(Cursor) && Colors.Contains(Accent)
            && Styles.Contains(Display) && Modes.Contains(OpenFolder) && Modes.Contains(Execute)
            && Scale >= 60 && Scale <= 160 && Shade >= 0 && Shade <= 90 && Dwell >= 150 && Dwell <= 1500,
            "Invalid appearance or timing.");
        var bindings = Controls();
        Require(bindings.All(b => b != null && b.Valid(true) && b.Code != 27 && b.Extra?.Count == 0)
            && bindings.Select(b => (b.Code, b.Mods)).Distinct().Count() == bindings.Length,
            "Choose distinct controls. Escape is reserved for closing the menu.");
        void Check(List<Entry> entries, int depth)
        {
            Require(entries != null && entries.Count > 0 && entries.Count <= Capacity && depth <= 10,
                "Each level needs 1–12 items. You can nest up to 10 levels.");
            foreach (var e in entries)
            {
                Require(e != null && !string.IsNullOrWhiteSpace(e.Name) && e.Name.Length <= 32 &&
                    e.Hint != null && e.Hint.Length <= 120, "Enter a name for every item.");
                Require(Icons.Paths.ContainsKey(e.Icon) && (e.Tint == "" || Colors.Contains(e.Tint))
                    && (e.Background == "" || Colors.Contains(e.Background)) && e.Opacity >= 0 && e.Opacity <= 100
                    && (e.Display == "Default" || Styles.Contains(e.Display))
                    && (e.Trigger == "Default" || Modes.Contains(e.Trigger)), "Invalid item style.");
                if (e.Folder) Check(e.Children, depth + 1);
                else Require(e.Key != null && e.Key.Valid(false) && e.Key.Extra != null &&
                    e.Key.Extra.Count <= 7 && e.Key.Keys().Distinct().Count() == e.Key.Extra.Count + 1 &&
                    e.Key.Keys().All(vk => new Binding(vk).Valid(false) && !Open.Matches(vk,e.Key.Mods)),
                    "Set a keyboard shortcut different from the opener for " + e.Name + ".");
            }
        }
        Check(Items, 1);
    }

    public Profile Clone() => DeckLibrary.Copy(this);
}

public class NamedMenu
{
    public string Name { get; set; } = "Default";
    public Profile Menu { get; set; } = Profile.Sample();
}

public class DeckLibrary
{
    public int Active { get; set; }
    public List<NamedMenu> Decks { get; set; } = new() { new NamedMenu() };
    public NamedMenu Current => Decks[Active];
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
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var deck in Decks)
        {
            if (deck?.Menu == null || string.IsNullOrWhiteSpace(deck.Name) || deck.Name.Length>28 || !names.Add(deck.Name.Trim()))
                throw new InvalidDataException("Give every menu a unique name.");
            try { deck.Menu.Validate(); }
            catch (InvalidDataException ex) { throw new InvalidDataException(deck.Name+": "+ex.Message); }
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
