using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace OrbitDeck;

partial class Editor
{
    bool CanvasFolder => path.Count>0 && path.Peek().CanvasFolder;
    bool OnCanvas => CanvasFolder || draft.Shape=="Canvas";
    int LevelLimit => OnCanvas ? CanvasTile.Limit : Profile.Capacity;
    CanvasTile dragTile;
    Point dragStart;
    Rect dragBounds;
    bool resizing, snap=true;
    Action syncTile;

    void AddKeyboard()
    {
        string name="Keyboard";
        for (int i=2;library.Decks.Any(d=>string.Equals(d.Name.Trim(),name,StringComparison.OrdinalIgnoreCase));i++)
            name="Keyboard "+i;
        library.Add(name,CanvasTile.Keyboard());
        tab=0;
        SelectMenu(library.Decks.Count-1);
        UpdateStatus(library.Current.Enabled==true ? "Keyboard ready   ·   Stay open is on. Drag any key to customize it." :
            "Keyboard ready   ·   Choose a free opener in Controls, then enable it in Menus.");
    }

    void AddKeyboardFolder()
    {
        var keys=CanvasTile.Keyboard().Items;
        int conflicts=keys.RemoveAll(e=>draft.Open.Matches(e.Key.Code,e.Key.Mods));
        var folder=new Entry { Name="Keyboard", Icon="Keyboard", CanvasFolder=true, Children=keys,
            Tint=Profile.Colors[1], Trigger="Click" };
        if (OnCanvas) folder.Tile=CanvasTile.Place(Items,new CanvasTile());
        Items.Add(folder);
        path.Push(folder);
        Refresh();
        UpdateStatus("Keyboard folder added."+(conflicts>0 ? " Skipped the opener key." : "")+
            (draft.StayOpen ? "" : " For typing, choose Controls → Stay open."));
    }

    bool AtHandle(Point point) => editing?.Tile!=null &&
        new Rect(editing.Tile.Bounds.Right-18,editing.Tile.Bounds.Bottom-18,26,26).Contains(point);

    int Snap(double value)
    {
        int step=snap && (Keyboard.Modifiers & ModifierKeys.Alt)==0 ? 8 : 1;
        return (int)Math.Round(value/step)*step;
    }
    void StartTileDrag(object sender, MouseButtonEventArgs e)
    {
        if (!OnCanvas) return;
        e.Handled=true;
        var point=e.GetPosition(Preview);
        resizing=AtHandle(point);
        int index=resizing ? Items.IndexOf(editing) : Preview.Hit(point);
        if (index<0)
        {
            if (e.ClickCount==2 && Items.Count<LevelLimit)
            {
                Add(false);
                editing.Tile.Move(Snap(point.X-editing.Tile.Width/2),Snap(point.Y-editing.Tile.Height/2));
                syncTile();
            }
            else if (editing!=null) Edit(null);
            return;
        }
        if (editing!=Items[index]) Edit(Items[index]);
        dragStart=point;
        dragTile=editing.Tile;
        dragBounds=dragTile.Bounds;
        if (!Preview.CaptureMouse()) dragTile=null;
    }
    void PreviewMotion(object sender, MouseEventArgs e)
    {
        var point=e.GetPosition(Preview);
        if (dragTile!=null)
        {
            if (e.LeftButton!=MouseButtonState.Pressed || editing?.Tile!=dragTile)
            {
                Preview.ReleaseMouseCapture();
                return;
            }
            var offset=point-dragStart;
            if (offset.Length<3) return;
            if (resizing) dragTile.Resize(Snap(dragBounds.Width+offset.X),Snap(dragBounds.Height+offset.Y));
            else dragTile.Move(Snap(dragBounds.X+offset.X),Snap(dragBounds.Y+offset.Y));
            syncTile?.Invoke();
            return;
        }
        int i=Preview.Hit(point);
        bool canvas=OnCanvas;
        Preview.Cursor=!canvas ? Cursors.Hand : AtHandle(point) ? Cursors.SizeNWSE :
            i<0 ? Cursors.Cross : Cursors.SizeAll;
        Highlight(i);
    }

    void CanvasTools()
    {
        var row=new DockPanel { Margin=new Thickness(0,8,0,6) };
        var toggle=Btn(snap ? "✓  Snap 8 px" : "Free move",()=>{ snap=!snap; Rebuild(); },snap);
        toggle.Padding=new Thickness(9,5,9,5);
        toggle.FontSize=13;
        toggle.ToolTip="Hold Alt while dragging to bypass snapping";
        DockPanel.SetDock(toggle,Dock.Right);
        row.Children.Add(toggle);
        if (editing!=null)
        {
            var copy=Btn("Duplicate",()=>{
                var item=DeckLibrary.Copy(editing);
                CanvasTile.Place(Items,item.Tile);
                Items.Add(item);
                Edit(item);
                originalEntry=null;
            });
            copy.IsEnabled=Items.Count<LevelLimit;
            copy.Padding=toggle.Padding;
            copy.FontSize=13;
            copy.Margin=new Thickness(0,0,6,0);
            DockPanel.SetDock(copy,Dock.Right);
            row.Children.Add(copy);
        }
        row.Children.Add(Text(editing==null ? "Canvas   /   960 × 560" : "Canvas",14,"#80E4D0"));
        Panel.Children.Add(row);
    }

    void TileInspector(Entry entry)
    {
        CanvasTools();
        var tile=entry.Tile;
        var fields=new UniformGrid { Rows=1 };
        syncTile=()=>Preview.InvalidateVisual();
        void Field(string label,Func<int> read,Action<int> write)
        {
            var group=new StackPanel { Margin=new Thickness(0,0,6,0) };
            group.Children.Add(Text(label,12,"#BEC1DA"));
            var box=new TextBox { MaxLength=3, Margin=new Thickness(0,4,0,0) };
            group.Children.Add(box);
            fields.Children.Add(group);
            void Apply()
            {
                if (int.TryParse(box.Text,out int value)) write(value);
                syncTile?.Invoke();
            }
            box.LostKeyboardFocus+=(_,_)=>Apply();
            box.PreviewKeyDown+=(_,args)=>{
                if (args.Key!=Key.Enter) return;
                args.Handled=true;
                Apply();
                box.SelectAll();
            };
            syncTile+=()=>box.Text=read().ToString();
        }
        Field("X",()=>tile.X,v=>tile.Move(v,tile.Y));
        Field("Y",()=>tile.Y,v=>tile.Move(tile.X,v));
        Field("Width",()=>tile.Width,v=>tile.Resize(v,tile.Height));
        Field("Height",()=>tile.Height,v=>tile.Resize(tile.Width,v));
        syncTile();
        Panel.Children.Add(fields);
        Choice("Shape",CanvasTile.Shapes,tile.Shape,v=>tile.Shape=v);
    }
}
