using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;
using static OrbitDeck.Native;

namespace OrbitDeck;

partial class Overlay : Window
{
    readonly Profile profile;
    readonly bool rehearsal;
    readonly Stack<Entry> path = new();
    readonly Stopwatch hover = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    readonly Action<Entry,bool> finished;
    System.Drawing.Point original, anchor;
    Point position;
    bool ready, closed, moved, keyboard;
    int pendingKey, modifierTap, dwell;
    IntPtr handle, originalWindow;
    public bool Capturing => ready && !closed;
    public bool KeepFocus => !rehearsal && profile.Delivery.KeepFocus;
    bool OwnsFocus => GetForegroundWindow()==(KeepFocus ? originalWindow : handle);
    public string DeckName { get; set; } = "Default";
    public Overlay(Profile p, bool test, Action<Entry,bool> done)
    {
        InitializeComponent();
        profile = Face.StyleSet = p;
        rehearsal = test;
        finished = done;
        Background = new SolidColorBrush(Color.FromArgb((byte)(p.Shade*255/100),5,6,16));
        Pointer.Data = Geometry.Parse(p.Cursor switch {
            "Dot" => "M-6,0 A6,6 0 1 1 6,0 A6,6 0 1 1 -6,0 Z",
            "Arrow" => "M0,0 L2,24 8,18 13,28 18,25 13,16 22,15 Z",
            "Crosshair" => "M-2,-14 H2 V-2 H14 V2 H2 V14 H-2 V2 H-14 V-2 Z",
            _ => ""
        });
        Pointer.RenderTransform = new TranslateTransform();
        Deactivated += (_,_) => { if (Capturing) Finish(null,false); };
        PreviewKeyDown += KeyPressed;
        PreviewKeyUp += (_,e) => {
            e.Handled = true;
            int vk=Binding.Normalize(Virtual(e));
            if (modifierTap!=0 && modifierTap==vk) { modifierTap=0; Navigate(vk,0); }
            if (pendingKey!=0 && pendingKey == vk) { pendingKey = 0; Pick(); }
        };
        timer.Tick += (_,_) => Tick();
    }

    public void Present(IntPtr target)
    {
        originalWindow=target;
        var bounds = Screen.FromHandle(target).Bounds;
        GetCursorPos(out original);
        anchor = new System.Drawing.Point(bounds.Left+bounds.Width/2, bounds.Top+bounds.Height/2);
        ShowActivated = !KeepFocus;
        Opacity = 0;
        Show();
        handle = new WindowInteropHelper(this).Handle;
        SetWindowPos(handle,new IntPtr(-1),bounds.Left,bounds.Top,bounds.Width,bounds.Height,KeepFocus ? 0x50u : 0x40u);
        if (!KeepFocus)
        {
            Activate();
            SetForegroundWindow(handle);
        }
        UpdateLayout();
        if (!OwnsFocus)
        {
            Finish(null,false);
            return;
        }
        double scale = Math.Min(profile.Scale / 100.0, Math.Min(ActualHeight/670, ActualWidth/570));
        Box.Height = 660 * scale;
        Box.Width = 560 * scale;
        UpdateLayout();
        if (!KeepFocus) SetCursorPos(anchor.X,anchor.Y);
        GetCursorPos(out anchor);
        Level();
        ready = true;
        Opacity = 1;
        timer.Start();
    }

    void Level()
    {
        Face.Items = path.Count == 0 ? profile.Items : path.Peek().Children;
        Face.Level = path.Count == 0 ? "Main menu" : path.Peek().Name;
        Heading.Text = (rehearsal ? "TEST   /   " : "") + DeckName + "   /   " + Face.Level;
        Guide.Text = profile.Previous + "  /  " + profile.Next + "   Navigate      " + profile.Choose +
            "   Select      " + profile.Back + "   Back      Esc   Close";
        position = new Point(250,250);
        MovePointer();
        moved = keyboard = false;
        Pointer.Visibility = Visibility.Hidden;
        Select(-1,false);
    }
    void MovePointer()
    {
        var point = Face.TranslatePoint(position,this);
        var t = (TranslateTransform)Pointer.RenderTransform;
        t.X = point.X;
        t.Y = point.Y;
    }

    public void Motion(int x, int y)
    {
        if (!Capturing || (x == anchor.X && y == anchor.Y)) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        double ratio = Box.Height / 660 * dpi.DpiScaleX;
        position.X = Math.Max(0, Math.Min(500,position.X+(x-anchor.X)/ratio));
        position.Y = Math.Max(0, Math.Min(500,position.Y+(y-anchor.Y)/ratio));
        var center = new Point(250,250);
        var vector = position-center;
        double edge=profile.Wheel.Outer-5;
        if (profile.Shape == "Wheel" && vector.Length > edge)
            position = center + vector * (edge/vector.Length);
        moved = true;
    }
    void ProcessMotion()
    {
        if (!moved) return;
        moved = false;
        Pointer.Visibility = Visibility.Visible;
        MovePointer();
        int i = Face.Hit(position);
        if (keyboard && (position-new Point(250,250)).Length < 9) return;
        if (keyboard || Face.Selected != i) Select(i,true);
        keyboard = false;
    }
    void Tick()
    {
        if (!Capturing) return;
        if (!OwnsFocus) { Finish(null,false); return; }
        ProcessMotion();
        if (!hover.IsRunning) return;
        Face.Progress = Math.Min(1,hover.Elapsed.TotalMilliseconds/dwell);
        Face.InvalidateVisual();
        if (Face.Progress >= 1) Pick();
    }
    void Select(int i, bool pointer)
    {
        hover.Reset();
        Face.Selected = i;
        Face.Progress = 0;
        Face.InvalidateVisual();
        if (i < 0)
        {
            Hint.Text = rehearsal ? "Test mode  ·  No keys will be sent" : "Move to an item or scroll to navigate";
            return;
        }
        var entry = Face.Items[i];
        dwell=entry.Delay(profile);
        Hint.Text = entry.Name + "   ·   " + entry.Caption +
            (profile.Descriptions && entry.Hint.Length > 0 ? "   —   " + entry.Hint : "");
        if (pointer && entry.OnHover(profile) && (entry.Folder || entry.Key.Code!=0)) hover.Start();
    }
    public void Step(int direction)
    {
        ProcessMotion();
        int n = Face.Items.Count;
        int i = Face.Selected;
        keyboard = true;
        position = new Point(250,250);
        Pointer.Visibility = Visibility.Hidden;
        Select(i < 0 ? (direction > 0 ? 0 : n-1) : (i+n+direction)%n,false);
    }
    void Back()
    {
        if (path.Count == 0) Finish(null,true);
        else { path.Pop(); Level(); }
    }
    void Pick()
    {
        if (!Capturing) return;
        ProcessMotion();
        if (Face.Selected < 0) { Back(); return; }
        var entry = Face.Items[Face.Selected];
        if (entry.Folder) { path.Push(entry); Level(); }
        else Finish(entry,true);
    }
    void KeyPressed(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        int code = Binding.Normalize(Virtual(e));
        modifierTap = code is 16 or 17 or 18 ? code : 0;
        if (modifierTap!=0) return;
        if (code == 27) Finish(null,true);
        else if (!e.IsRepeat || profile.Next.Code == code || profile.Previous.Code == code)
            Navigate(code,(int)Keyboard.Modifiers & 7);
    }
    void Navigate(int code, int mods)
    {
        if (profile.Next.Matches(code,mods)) Step(1);
        else if (profile.Previous.Matches(code,mods)) Step(-1);
        else if (profile.Back.Matches(code,mods)) Back();
        else if (profile.Choose.Matches(code,mods))
        {
            if (profile.Choose.Mouse) Pick();
            else pendingKey = code;
        }
    }
    public void TargetKey(int vk,int mods)
    {
        if (!Capturing || !OwnsFocus) return;
        if (vk==27 || profile.Open.Matches(vk,mods)) Finish(null,true);
        else if (profile.Choose.Matches(vk,mods)) Pick();
        else Navigate(vk,mods);
    }
    public void MouseReleased(int code,int mods)
    {
        if (!Capturing) return;
        modifierTap=0;
        if (code == 1) Pick();
        else if (code == 2) Back();
        else if (profile.Open.Matches(code,mods)) Finish(null,true);
        else Navigate(code,mods);
    }
    public void Finish(Entry entry,bool restore)
    {
        if (closed) return;
        closed = true;
        timer.Stop();
        bool owned = ready && OwnsFocus;
        if (owned && !KeepFocus)
        {
            SetCursorPos(original.X,original.Y);
            // Request activation while we still own foreground rights, not after Hide.
            if (restore && originalWindow!=IntPtr.Zero) SetForegroundWindow(originalWindow);
        }
        Hide();
        Close();
        finished(entry,restore && owned);
    }
}
