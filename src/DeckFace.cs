using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using static System.Math;

namespace OrbitDeck;

sealed class DeckFace : FrameworkElement
{
    public Profile StyleSet;
    public List<Entry> Items;
    public string Level = "Main menu";
    public int Selected = -1;
    public bool PointerAtCenter;
    public double Progress;
    const double Tau = 2 * PI;
    public bool CanvasFolder;
    public string Layout => CanvasFolder ? "Canvas" : StyleSet.Shape;
    public bool Designing;
    public int Editing = -1;
    public bool Pressed;
    int Count => Max(1,Items?.Count ?? StyleSet.Items.Count);
    int Columns => StyleSet.GridColumns==0 ? (int)Ceiling(Sqrt(Count)) : Min(Count,StyleSet.GridColumns);
    int Rows => (Count+Columns-1)/Columns;
    // Grow long rows/columns before fitting to the screen rather than crushing labels.
    public double BoardWidth => Layout=="Canvas" ? CanvasTile.BoardWidth :
        Layout=="Grid" ? Max(500,28+Columns*(94+StyleSet.GridGap)) : Side;
    public double BoardHeight => Layout=="Canvas" ? CanvasTile.BoardHeight :
        Layout=="Grid" ? Max(500,36+Rows*(86+StyleSet.GridGap)) : Side;
    public double Side => Layout=="Wheel" ? Max(500,2*StyleSet.Wheel.Outer+24) : 500;
    public Point Center => new(BoardWidth/2,BoardHeight/2);
    public void Resize()
    {
        Width=BoardWidth; Height=BoardHeight;
        InvalidateVisual();
    }
    static readonly Dictionary<string, SolidColorBrush> brushes = new();
    public static SolidColorBrush Ink(string hex)
    {
        if (!brushes.TryGetValue(hex, out var brush))
        {
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            if (brushes.Count >= 512) brushes.Clear();
            brushes[hex] = brush;
        }
        return brush;
    }

    Point Polar(double r, double a) => new(Center.X + r * Sin(a), Center.Y - r * Cos(a));
    Rect Cell(int i)
    {
        if (Layout=="Canvas") return Items[i].Tile.Bounds;
        int n = Items.Count;
        if (Layout == "Stack")
        {
            double step = Min(68, 468.0 / n);
            return new Rect(91, 250 + (i - n / 2.0) * step + 2, 318, step - 4);
        }
        int cols=Columns, rows=Rows, gap=StyleSet.GridGap;
        double w=Min(142+gap,(BoardWidth-28)/cols), h=Min(112+gap,(BoardHeight-36)/rows);
        return new Rect(Center.X + (i % cols - cols / 2.0) * w + gap/2.0,
            Center.Y + (i / cols - rows / 2.0) * h + gap/2.0, w-gap, h-gap);
    }

    public int Hit(Point p)
    {
        if (Items.Count == 0) return -1;
        if (Layout=="Canvas")
        {
            for (int i=Items.Count-1;i>=0;i--)
                if (Cell(i).Contains(p) && Items[i].Tile.Outline().FillContains(p)) return i;
            return -1;
        }
        if (Layout == "Wheel")
        {
            var delta = p - Center;
            if (delta.Length < StyleSet.Wheel.Inner || delta.Length > StyleSet.Wheel.Outer) return -1;
            double angle = Atan2(delta.X, -delta.Y);
            int candidate = (int)Floor((angle / Tau + 1) * Items.Count + 0.5) % Items.Count;
            return Slice(candidate*Tau/Items.Count,Tau/Items.Count).FillContains(p) ? candidate : -1;
        }
        for (int i = 0; i < Items.Count; i++) if (Cell(i).Contains(p)) return i;
        return -1;
    }

    Geometry Slice(double angle, double span)
    {
        var wheel = StyleSet.Wheel;
        double inner=wheel.Inner, outer=wheel.Outer;
        if (span==Tau) return new CombinedGeometry(GeometryCombineMode.Exclude,
            new EllipseGeometry(Center,outer,outer),new EllipseGeometry(Center,inner,inner));
        double half=(span-wheel.GapFor(Items.Count)/wheel.Radius)/2;
        double a = angle-half, b = angle+half;
        var path = new StreamGeometry();
        using (var c = path.Open())
        {
            c.BeginFigure(Polar(outer,a), true, true);
            c.ArcTo(Polar(outer,b), new Size(outer,outer), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(Polar(inner,b), true, false);
            c.ArcTo(Polar(inner,a), new Size(inner,inner), 0, false, SweepDirection.Counterclockwise, true, false);
        }
        return path;
    }

    void Label(DrawingContext dc, string s, double x, double y, double size, string color, double width)
    {
        var label = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI Semibold"), size, Ink(color), VisualTreeHelper.GetDpi(this).PixelsPerDip)
            { MaxTextWidth = width, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
              TextAlignment = TextAlignment.Center };
        dc.DrawText(label, new Point(x - width / 2, y - label.Height / 2));
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Items == null) return;
        bool canvas=Layout=="Canvas";
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,BoardWidth,BoardHeight));
        if (canvas && Designing)
        {
            var line=new Pen(Ink("#3F777FA3"),1);
            for (int x=0;x<=BoardWidth;x+=40) dc.DrawLine(line,new Point(x,0),new Point(x,BoardHeight));
            for (int y=0;y<=BoardHeight;y+=40) dc.DrawLine(line,new Point(0,y),new Point(BoardWidth,y));
            dc.DrawRectangle(null,new Pen(Ink("#69668A"),2),new Rect(0,0,BoardWidth,BoardHeight));
        }
        var p = StyleSet;
        var ring=p.Wheel;
        bool wheel = Layout == "Wheel", stack = Layout == "Stack";
        int n = Items.Count;
        var current = Selected >= 0 && Selected < n ? Items[Selected] : null;
        string accent = current != null && current.Tint != "" ? current.Tint : p.Accent;
        if (wheel)
        {
            for (int i=0; i<120; i++)
                dc.DrawLine(new Pen(Ink(i%5 == 0 ? p.Accent : "#626781"), 1.4),
                    Polar(ring.Outer+3, i*Tau/120), Polar(ring.Outer+(i%5 == 0 ? 7 : 5), i*Tau/120));
            var hubScale=Min(Max(1,ring.Radius/300.0),(ring.Inner-7)/88);
            dc.PushTransform(new ScaleTransform(hubScale,hubScale,Center.X,Center.Y));
            dc.DrawEllipse(Ink("#151725"), new Pen(Ink("#393C53"), 1.5), Center, 88,88);
            if (PointerAtCenter)
                Label(dc,Level,Center.X,Center.Y-32,18,"#FFFFFF",145);
            else
            {
                Label(dc, current == null ? "ORBITDECK" : current.Folder ? "FOLDER" : "COMMAND",
                    Center.X,Center.Y-29,12,accent,145);
                Label(dc, current?.Name ?? Level,Center.X,Center.Y,21,"#FFFFFF",152);
            }
            Label(dc, current?.Caption ?? (n + " items"),Center.X,Center.Y+29,15,"#B4B5CD",142);
            dc.Pop();
        }
        for (int i=0; i<n; i++)
        {
            var e = Items[i];
            bool active = Selected == i;
            var tint = e.Tint == "" ? p.Accent : e.Tint;
            string mode = e.DisplayMode(p);
            double angle = i*Tau/n;
            var rect = Cell(i);
            Point pt = wheel ? Polar(ring.Radius, angle) : new Point(rect.Left + rect.Width/2, rect.Top + rect.Height/2);
            var shape = wheel ? Slice(angle,Tau/n) : canvas ? e.Tile.Outline() : new RectangleGeometry(rect,12,12);
            bool filled=e.Background!="" && e.Opacity>0;
            if (filled)
            {
                dc.PushOpacity(e.Opacity/100.0);
                dc.DrawGeometry(Ink(e.Background),null,shape);
                dc.Pop();
            }
            if (active && (canvas || Pressed))
            {
                dc.PushOpacity(Pressed ? .45 : .14);
                dc.DrawGeometry(Ink(tint),null,shape);
                dc.Pop();
            }
            dc.DrawGeometry(null,new Pen(Ink(active ? tint : "#91666F93"), active ? 3.5 : 1.3)
                {LineJoin=PenLineJoin.Round}, shape);
            var bg=filled ? Ink(e.Background).Color : Colors.Transparent;
            bool light = filled && e.Opacity >= 60 && .2126*bg.R+.7152*bg.G+.0722*bg.B>155;
            string foreground = light ? "#101221" : active ? "#FFFFFF" : "#D7DAED";
            double x = pt.X, y = pt.Y;
            bool only = mode == "Icon only", noIcon = mode == "Name + key", keyOnly = mode == "Key only";
            double room=Tau*ring.Radius/n-ring.GapFor(n);
            double itemScale=wheel ? Min(Max(.42,ring.Size/112.0),Min(3,room/74)) : 1;
            double width = stack ? 190 : wheel ? Min(114,Min(room*.84,ring.Size*.9)/itemScale) : rect.Width-12;
            if (canvas)
            {
                double usable=rect.Width*(e.Tile.Shape is "Ellipse" or "Hexagon" ? .68 : .88);
                itemScale=Min(1.6,Min(rect.Height/(keyOnly ? 44 : only ? 58 : 86),usable/(keyOnly ? 34 : 54)));
                width=usable/itemScale;
                dc.PushClip(shape);
            }
            dc.PushTransform(new ScaleTransform(itemScale,itemScale,x,y));
            if (keyOnly)
            {
                var key=new FormattedText(e.Caption,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Semibold"),stack ? 20 : 26,Ink(e.Tint!="" ? tint : foreground),
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                double fit=Min(1,(stack ? rect.Width-24 : width)/key.Width);
                dc.PushTransform(new ScaleTransform(fit,fit,x,y));
                dc.DrawText(key,new Point(x-key.Width/2,y-key.Height/2));
                dc.Pop();
            }
            else if (!noIcon)
            {
                double scale = stack ? 1 : wheel && n > 9 ? 1.03 : only ? 1.65 : 1.36;
                double ix = stack && !only ? x-119 : x;
                double iy = y - (stack || only ? 0 : 13);
                dc.PushTransform(new TranslateTransform(ix-12*scale,iy-12*scale));
                dc.PushTransform(new ScaleTransform(scale,scale));
                if (e.Picture!=null) dc.DrawImage(e.Picture,new Rect(0,0,24,24));
                else
                {
                    dc.DrawGeometry(null,new Pen(Ink("#98101322"),3.6) {LineJoin=PenLineJoin.Round},Icons.Paths[e.Icon]);
                    dc.DrawGeometry(null, new Pen(Ink(e.Tint != "" ? tint : light || active || filled ? foreground : tint), 1.8)
                        {LineJoin=PenLineJoin.Round, StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round},
                        Icons.Paths[e.Icon]);
                }
                dc.Pop(); dc.Pop();
            }
            if (noIcon) Label(dc,e.Name,stack ? x-50 : x,stack ? y : y-13,16,foreground,width);
            if (!only && !keyOnly)
            {
                var caption = mode == "Icon + name" ? e.Name : e.Folder ? e.Name + "  ›" : e.Caption;
                double font = Min(16, Max(10, width * 1.7 / Max(1,caption.Length)));
                Label(dc,caption,stack && noIcon ? x+95 : x, stack ? y : y+19,font,
                    foreground,stack && noIcon ? 114 : width);
            }
            if (!canvas && active && Progress > 0)
                dc.DrawRoundedRectangle(Ink(tint), null, new Rect(x-24,y+(stack ? rect.Height/2-5 : 33),48*Progress,3),1,1);
            dc.Pop();
            if (canvas)
            {
                if (active && Progress>0)
                    dc.DrawRectangle(Ink(tint),null,new Rect(rect.Left,rect.Bottom-6,rect.Width*Progress,6));
                dc.Pop();
            }
            if (e.Folder)
            {
                var at = wheel ? Polar(ring.Outer-Min(9,ring.Size*.12),angle) : canvas ? new Point(x,rect.Top+6) : new Point(rect.Right-12,rect.Top+12);
                dc.DrawEllipse(Ink(tint),null,at,3.5,3.5);
            }
        }
        if (canvas && Designing && Editing>=0 && Editing<n)
        {
            var r=Cell(Editing);
            dc.DrawRectangle(null,new Pen(Ink("#62E5C7"),2) { DashStyle=DashStyles.Dash },r);
            dc.DrawRoundedRectangle(Ink("#62E5C7"),new Pen(Ink("#151723"),2),
                new Rect(r.Right-14,r.Bottom-14,20,20),4,4);
        }
        if (n == 0 && !wheel) Label(dc,canvas ? "Double-click to add a command" : "Add a command",
            Center.X,Center.Y,24,p.Accent,460);
    }
}
