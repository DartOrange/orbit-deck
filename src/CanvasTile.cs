using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace OrbitDeck;

public sealed class CanvasTile
{
    public const int BoardWidth=960, BoardHeight=560, Minimum=32, Limit=120;
    public static readonly string[] Shapes = { "Rounded", "Rectangle", "Pill", "Ellipse", "Hexagon" };
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; } = 144;
    public int Height { get; set; } = 104;
    public string Shape { get; set; } = "Rounded";
    public Rect Bounds => new(X,Y,Width,Height);
    public bool Valid => Shapes.Contains(Shape) && Width is >= Minimum and <= BoardWidth &&
        Height is >= Minimum and <= BoardHeight && X>=0 && X<=BoardWidth-Width && Y>=0 && Y<=BoardHeight-Height;

    public void Move(int x,int y)
    {
        X=Math.Max(0,Math.Min(BoardWidth-Width,x));
        Y=Math.Max(0,Math.Min(BoardHeight-Height,y));
    }
    public void Resize(int width,int height)
    {
        Width=Math.Max(Minimum,Math.Min(BoardWidth-X,width));
        Height=Math.Max(Minimum,Math.Min(BoardHeight-Y,height));
    }
    public Geometry Outline()
    {
        if (Shape=="Ellipse") return new EllipseGeometry(Bounds);
        if (Shape=="Hexagon")
        {
            double inset=Math.Min(Width*.23,Height*.32);
            var path=new StreamGeometry();
            using var c=path.Open();
            c.BeginFigure(new Point(X,Y+Height*.5),true,true);
            c.LineTo(new Point(X+inset,Y),true,false);
            c.LineTo(new Point(X+Width-inset,Y),true,false);
            c.LineTo(new Point(X+Width,Y+Height*.5),true,false);
            c.LineTo(new Point(X+Width-inset,Y+Height),true,false);
            c.LineTo(new Point(X+inset,Y+Height),true,false);
            return path;
        }
        double radius=Shape=="Rectangle" ? 0 : Shape=="Pill" ? Math.Min(Width,Height)*.5 : Math.Min(16,Height*.16);
        return new RectangleGeometry(Bounds,radius,radius);
    }

    // Never reflow tiles the user already positioned, even after switching layouts.
    public static void ArrangeMissing(List<Entry> items)
    {
        if (items.All(e=>e.Tile!=null)) return;
        if (items.All(e=>e.Tile==null) && items.Count<=Profile.Capacity)
        {
            int cols=Math.Min(4,items.Count), rows=(items.Count+cols-1)/cols;
            for (int i=0;i<items.Count;i++)
                items[i].Tile=new CanvasTile { X=(BoardWidth-cols*160)/2+8+i%cols*160,
                    Y=(BoardHeight-rows*120)/2+8+i/cols*120 };
            return;
        }
        foreach (var item in items.Where(e=>e.Tile==null)) item.Tile=Place(items,new CanvasTile());
    }

    public static CanvasTile Place(List<Entry> items,CanvasTile tile)
    {
        var occupied=items.Where(e=>e.Tile!=null && e.Tile!=tile).Select(e=>e.Tile.Bounds).ToArray();
        bool Fit(int w,int h)
        {
            for (int y=8;y+h<=BoardHeight;y+=8)
                for (int x=8;x+w<=BoardWidth;x+=8)
                {
                    var area=new Rect(x-4,y-4,w+8,h+8);
                    bool overlaps=false;
                    foreach (var rect in occupied)
                        if (area.IntersectsWith(rect)) { overlaps=true; break; }
                    if (overlaps) continue;
                    tile.Width=w; tile.Height=h; tile.Move(x,y);
                    return true;
                }
            return false;
        }
        if (!Fit(tile.Width,tile.Height) && !Fit(56,56) && !Fit(Minimum,Minimum))
            tile.Move(tile.X+16,tile.Y+16);
        return tile;
    }

    public static Profile Keyboard()
    {
        var p=new Profile { Shape="Canvas", Display="Key only", StayOpen=true,
            Delivery=new DeliverySettings { Delay=0, Hold=40, Lead=0 } };
        int row=0, column=0;
        void Key(int vk,int units=1,int mods=0,string color="#292D49")
        {
            var key=new Binding(vk,mods);
            p.Items.Add(new Entry { Name=key.ToString(), Key=key, Icon="Keyboard", Display="Key only", Trigger="Click", Background=color, Opacity=94,
                Tile=new CanvasTile { X=34+column*60, Y=68+row*72, Width=units*60-8, Height=64 } });
            column+=units;
        }
        void Letters(string text) { foreach (var letter in text) Key(letter); }
        void Next() { column=0; row++; }
        const string special="#49406E", edit="#205454";
        foreach (var letter in "ZXCVY") Key(letter,3,2,edit);
        Next();
        Letters("1234567890"); Key(46,2,0,special); Key(8,3,0,special);
        Next();
        Key(9,2,0,special); Letters("QWERTYUIOP"); Key(36,3,0,special);
        Next();
        Key(20,2,0,special); Letters("ASDFGHJKL"); Key(13,4,0,edit);
        Next();
        Key(16,2,0,special); Letters("ZXCVBNM"); Key(38,3,0,special); Key(35,3,0,special);
        Next();
        Key(17,2,0,special); Key(18,2,0,special); Key(32,5);
        foreach (int vk in new[]{37,40,39}) Key(vk,2,0,special);
        return p;
    }
}
