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
    public double Progress;
    const double Tau = 2 * PI;
    static readonly Point Center = new(250,250);
    static readonly Dictionary<string, SolidColorBrush> brushes = new();
    public static SolidColorBrush Ink(string hex)
    {
        if (!brushes.TryGetValue(hex, out var brush))
        {
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            brushes[hex] = brush;
        }
        return brush;
    }

    static Point Polar(double r, double a) => new(250 + r * Sin(a), 250 - r * Cos(a));
    Rect Cell(int i)
    {
        int n = Items.Count;
        if (StyleSet.Shape == "Stack")
        {
            double step = Min(68, 468.0 / n);
            return new Rect(91, 250 + (i - n / 2.0) * step + 2, 318, step - 4);
        }
        int cols = (int)Ceiling(Sqrt(n)), rows = (n + cols - 1) / cols;
        double w = Min(150, 472.0 / cols), h = Min(120, 464.0 / rows);
        return new Rect(250 + (i % cols - cols / 2.0) * w + 4,
            250 + (i / cols - rows / 2.0) * h + 4, w - 8, h - 8);
    }

    public int Hit(Point p)
    {
        if (Items.Count == 0) return -1;
        if (StyleSet.Shape == "Wheel")
        {
            var delta = p - Center;
            if (delta.Length < 94 || delta.Length > 235) return -1;
            double angle = Atan2(delta.X, -delta.Y);
            return (int)Floor((angle / Tau + 1) * Items.Count + 0.5) % Items.Count;
        }
        for (int i = 0; i < Items.Count; i++) if (Cell(i).Contains(p)) return i;
        return -1;
    }

    static Geometry Slice(double angle, double span)
    {
        double a = angle - span / 2 + .012, b = angle + span / 2 - .012;
        var path = new StreamGeometry();
        using (var c = path.Open())
        {
            c.BeginFigure(Polar(221,a), true, true);
            c.ArcTo(Polar(221,b), new Size(221,221), 0, span > PI, SweepDirection.Clockwise, true, false);
            c.LineTo(Polar(98,b), true, false);
            c.ArcTo(Polar(98,a), new Size(98,98), 0, span > PI, SweepDirection.Counterclockwise, true, false);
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
        var p = StyleSet;
        bool wheel = p.Shape == "Wheel", stack = p.Shape == "Stack";
        int n = Items.Count;
        var current = Selected >= 0 && Selected < n ? Items[Selected] : null;
        string accent = current != null && current.Tint != "" ? current.Tint : p.Accent;
        if (wheel)
        {
            dc.DrawEllipse(Ink("#EA10121E"), new Pen(Ink("#39405B"), 1), Center, 227,227);
            for (int i=0; i<120; i++)
                dc.DrawLine(new Pen(Ink(i%5 == 0 ? p.Accent : "#626781"), 1.4),
                    Polar(232, i*Tau/120), Polar(i%5 == 0 ? 239 : 235, i*Tau/120));
            dc.DrawEllipse(Ink("#151725"), new Pen(Ink("#393C53"), 1.5), Center, 88,88);
            Label(dc, current == null ? "ORBITDECK" : current.Folder ? "FOLDER" : "COMMAND",
                250,221,12,accent,145);
            Label(dc, current?.Name ?? Level,250,250,21,"#FFFFFF",152);
            Label(dc, current?.Caption ?? (n + " items"),250,279,15,"#B4B5CD",142);
        }
        for (int i=0; i<n; i++)
        {
            var e = Items[i];
            bool active = Selected == i;
            var tint = e.Tint == "" ? p.Accent : e.Tint;
            string mode = e.Display == "Default" ? p.Display : e.Display;
            double angle = i*Tau/n;
            var rect = Cell(i);
            Point pt = wheel ? Polar(161, angle) : new Point(rect.Left + rect.Width/2, rect.Top + rect.Height/2);
            var shape = wheel ? Slice(angle,Tau/n) : new RectangleGeometry(rect,12,12);
            dc.DrawGeometry(Ink("#191C2D"), null, shape);
            if (e.Background != "")
            {
                dc.PushOpacity(e.Opacity/100.0);
                dc.DrawGeometry(Ink(e.Background),null,shape);
                dc.Pop();
            }
            dc.DrawGeometry(active ? Ink("#46"+tint.Substring(1)) : null,
                new Pen(Ink(active ? tint : "#393E57"), active ? 2.6 : 1.3) {LineJoin=PenLineJoin.Round}, shape);
            bool light = e.Background != "" && e.Background != "#E52845" && e.Opacity >= 66;
            string foreground = light ? "#101221" : active ? "#FFFFFF" : "#D7DAED";
            double x = pt.X, y = pt.Y;
            bool only = mode == "Icon only", noIcon = mode == "Name + key";
            double width = stack ? 190 : wheel ? Min(114, 810.0/n) : rect.Width-12;
            if (!noIcon)
            {
                double scale = stack ? 1 : wheel && n > 9 ? 1.03 : only ? 1.65 : 1.36;
                double ix = stack && !only ? x-119 : x;
                double iy = y - (stack || only ? 0 : 13);
                dc.PushTransform(new TranslateTransform(ix-12*scale,iy-12*scale));
                dc.PushTransform(new ScaleTransform(scale,scale));
                dc.DrawGeometry(null, new Pen(Ink(e.Tint != "" ? tint : light || active || e.Background!="" ? foreground : tint), 1.8)
                    {LineJoin=PenLineJoin.Round, StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round},
                    Icons.Paths[e.Icon]);
                dc.Pop(); dc.Pop();
            }
            if (noIcon) Label(dc,e.Name,stack ? x-50 : x,stack ? y : y-13,16,foreground,width);
            if (!only)
            {
                var caption = mode == "Icon + name" ? e.Name : e.Folder ? e.Name + "  ›" : e.Caption;
                double font = Min(16, Max(10, width * 1.7 / Max(1,caption.Length)));
                Label(dc,caption,stack && noIcon ? x+95 : x, stack ? y : y+19,font,
                    foreground,stack && noIcon ? 114 : width);
            }
            if (e.Folder)
            {
                var at = wheel ? Polar(207,angle) : new Point(rect.Right-12,rect.Top+12);
                dc.DrawEllipse(Ink(tint),null,at,3.5,3.5);
            }
            if (active && Progress > 0)
                dc.DrawRoundedRectangle(Ink(tint), null, new Rect(x-24,y+(stack ? rect.Height/2-5 : 33),48*Progress,3),1,1);
        }
        if (n == 0 && !wheel) Label(dc,"Add a command",250,250,22,p.Accent,280);
    }
}
