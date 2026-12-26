using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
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
    readonly Stopwatch flash = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    readonly Action<Entry,bool> finished;
    System.Drawing.Point original, anchor;
    Point position;
    bool ready, moved, keyboard, centered;
    volatile bool closed;
    CancellationTokenSource press;
    int pressedControl;
    Entry lastTest;
    public Action<Entry,CancellationToken> Live;
    int levelStarted;
    int pendingKey, modifierTap, dwell;
    IntPtr handle, originalWindow;
    public bool Capturing => ready && !closed;
    public Profile Menu => profile;
    public bool KeepFocus { get; }
    bool OwnsFocus => GetForegroundWindow()==(KeepFocus ? originalWindow : handle);
    public string DeckName { get; set; } = "Default";
    public Overlay(Profile p, bool test, Action<Entry,bool> done)
    {
        InitializeComponent();
        profile = Face.StyleSet = p;
        Face.Items = p.Items;
        Face.Resize();
        bool showHint=p.ShowHint || (test && p.OnRelease);
        HeaderPanel.Visibility = p.ShowHeading ? Visibility.Visible : Visibility.Collapsed;
        FooterPanel.Visibility = showHint || p.ShowGuide ? Visibility.Visible : Visibility.Collapsed;
        Hint.Visibility = showHint ? Visibility.Visible : Visibility.Collapsed;
        Guide.Visibility = p.ShowGuide ? Visibility.Visible : Visibility.Collapsed;
        if (showHint && p.ShowGuide) Guide.Margin=new Thickness(0,5,0,0);
        rehearsal = test;
        KeepFocus = !test && p.KeepTarget;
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
            if (rehearsal && profile.OnRelease && vk==profile.Open.Code) { ReleaseOpener(); return; }
            if (EndPress(vk)) { modifierTap=pendingKey=0; return; }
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
        Fit(ActualWidth,ActualHeight);
        UpdateLayout();
        // Only warp the system pointer when we own the foreground. A focused
        // game must not receive a synthetic camera move from opening the menu.
        if (!KeepFocus) SetCursorPos(anchor.X,anchor.Y);
        GetCursorPos(out anchor);
        Level();
        ready = true;
        Opacity = 1;
        timer.Start();
    }

    void Fit(double width,double height)
    {
        // Only scale the menu. Reserve symmetric space for labels so that a
        // changing hint never shifts the wheel or shrinks the text.
        double margin=Hint.Visibility==Visibility.Visible ? (profile.ShowGuide ? 150 : 110) :
            profile.ShowGuide ? 70 : profile.ShowHeading ? 40 : 0;
        double fit=Math.Min((width-10)/Face.BoardWidth,(height-2*Math.Min(margin,height/4)-10)/Face.BoardHeight);
        double scale=Math.Min(profile.Scale/100.0,Math.Max(.001,fit));
        Box.Width=Face.BoardWidth*scale;
        Box.Height=Face.BoardHeight*scale;
    }

    void Level()
    {
        flash.Reset();
        Face.Pressed=false;
        Face.Items = path.Count == 0 ? profile.Items : path.Peek().Children;
        bool canvasFolder=path.Count>0 && path.Peek().CanvasFolder;
        if (Face.CanvasFolder!=canvasFolder || profile.Shape=="Grid")
        {
            Face.CanvasFolder=canvasFolder;
            Face.Resize();
            Fit(Surface.ActualWidth,Surface.ActualHeight);
            UpdateLayout();
        }
        Face.Level = path.Count == 0 ? "Main menu" : path.Peek().Name;
        Heading.Text = (rehearsal ? "TEST   /   " : "") + DeckName + "   /   " + Face.Level;
        Guide.Text = profile.Previous + "  /  " + profile.Next + "   Navigate      " + profile.Choose +
            (profile.OnRelease ? "   Folder      Release "+profile.Open+"   Run" : "   Select") +
            "      " + profile.Back + "   Back      Esc   Close";
        levelStarted=Environment.TickCount;
        moved = keyboard = false;
        pendingKey=modifierTap=0;
        centered=true;
        position = Face.Center;
        MovePointer();
        Pointer.Visibility = profile.Cursor=="Hidden" ? Visibility.Hidden : Visibility.Visible;
        Face.PointerAtCenter=Pointer.Visibility==Visibility.Visible;
        Select(-1,false);
    }
    void MovePointer()
    {
        var point = Face.TransformToAncestor(Surface).Transform(position);
        var t = (TranslateTransform)Pointer.RenderTransform;
        t.X = point.X;
        t.Y = point.Y;
    }

    public void MousePacket(int x,int y,int timestamp)
    {
        // Low-level callbacks may still contain movement queued before the warp
        // or before the current folder opened. Both timestamps wrap at 32 bits.
        if (unchecked(timestamp-levelStarted)<=0) return;
        Motion(x,y);
    }
    public void Motion(int x, int y)
    {
        if (!Capturing || (x == anchor.X && y == anchor.Y)) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        double ratio = Box.Height / Face.BoardHeight * dpi.DpiScaleX;
        position.X = Math.Max(0, Math.Min(Face.BoardWidth,position.X+(x-anchor.X)/ratio));
        position.Y = Math.Max(0, Math.Min(Face.BoardHeight,position.Y+(y-anchor.Y)/ratio));
        var center = Face.Center;
        var vector = position-center;
        double edge=profile.Wheel.Outer-5;
        if (Face.Layout == "Wheel" && vector.Length > edge)
            position = center + vector * (edge/vector.Length);
        moved = true;
    }
    void ProcessMotion()
    {
        if (!moved || press!=null) return;
        moved = false;
        if (centered && (position-Face.Center).Length<10) return;
        centered=false;
        if (Face.PointerAtCenter) { Face.PointerAtCenter=false; Face.InvalidateVisual(); }
        Pointer.Visibility = profile.Cursor=="Hidden" ? Visibility.Hidden : Visibility.Visible;
        MovePointer();
        int i = Face.Hit(position);
        if (keyboard || Face.Selected != i) Select(i,true);
        keyboard = false;
    }
    void Tick()
    {
        if (!Capturing) return;
        if (!OwnsFocus) { Finish(null,false); return; }
        ProcessMotion();
        if (flash.IsRunning && flash.ElapsedMilliseconds>=110)
        {
            flash.Reset();
            Face.Pressed=false;
            Face.InvalidateVisual();
        }
        if (!hover.IsRunning) return;
        Face.Progress = Math.Min(1,hover.Elapsed.TotalMilliseconds/dwell);
        Face.InvalidateVisual();
        if (Face.Progress >= 1) Pick();
    }
    void Select(int i, bool pointer)
    {
        hover.Reset();
        flash.Reset();
        Face.Pressed=false;
        Face.Selected = i;
        Face.Progress = 0;
        Face.InvalidateVisual();
        if (i < 0)
        {
            if (profile.OnRelease)
            {
                Hint.Text=(rehearsal ? "Test  ·  Hold "+profile.Open+" and move to a command" : "Release on a command to run it")+"  ·  Esc to cancel";
                return;
            }
            Hint.Text = rehearsal ? "Test mode  ·  No keys will be sent" : "Move to an item or scroll to navigate";
            return;
        }
        var entry = Face.Items[i];
        dwell=entry.Delay(profile);
        Hint.Text = entry.Name + "   ·   " + entry.Caption +
            (profile.OnRelease && !entry.Folder ? "   ·   Release "+profile.Open+" to run" : entry.Action=="Tap" ? "" : "   ·   "+entry.Action) +
            (profile.Descriptions && entry.Hint.Length > 0 ? "   —   " + entry.Hint : "");
        if (pointer && entry.OnHover(profile) && (entry.Folder || entry.Key.Code!=0)) hover.Start();
    }
    public void Step(int direction)
    {
        if (!Capturing || press!=null) return;
        ProcessMotion();
        int n = Face.Items.Count;
        int i = Face.Selected;
        keyboard = true;
        centered=true;
        Face.PointerAtCenter=false;
        position = Face.Center;
        Pointer.Visibility = Visibility.Hidden;
        Select(i < 0 ? (direction > 0 ? 0 : n-1) : (i+n+direction)%n,false);
    }
    void Back()
    {
        if (press!=null) return;
        if (path.Count == 0) { if (profile.OnRelease || !profile.StayOpen) Finish(null,true); }
        else { path.Pop(); Level(); }
    }
    void RunLive(Entry entry,CancellationToken released)
    {
        hover.Reset();
        if (!entry.Continuous)
        {
            Face.Pressed=true;
            flash.Restart();
        }
        Face.Progress=0;
        Face.InvalidateVisual();
        if (rehearsal)
        {
            lastTest=entry;
            Hint.Text="Test  ·  "+entry.Action+"  ·  "+entry.Caption+"  ·  No keys sent";
        }
        else Live?.Invoke(entry,released);
    }
    public void ControlPressed(int code,int mods)
    {
        if (!Capturing || profile.OnRelease || press!=null || (code!=1 && !profile.Choose.Matches(code,mods))) return;
        ProcessMotion();
        if (Face.Layout=="Canvas" && centered && !keyboard) Select(Face.Hit(position),false);
        if (Face.Selected<0 || !Face.Items[Face.Selected].Continuous) return;
        flash.Reset();
        press=new CancellationTokenSource();
        pressedControl=code;
        Face.Pressed=true;
        RunLive(Face.Items[Face.Selected],press.Token);
    }
    bool EndPress(int code)
    {
        if (press==null || code!=pressedControl) return false;
        press.Cancel();
        press.Dispose();
        press=null;
        Face.Pressed=false;
        Face.InvalidateVisual();
        if (!profile.StayOpen) Finish(null,true);
        return true;
    }
    public void ReleaseOpener()
    {
        if (!Capturing || !profile.OnRelease) return;
        // The last motion packet may still be waiting for the next animation tick.
        ProcessMotion();
        var selected=Face.Selected<0 ? null : Face.Items[Face.Selected];
        Finish(selected!=null && !selected.Folder && selected.Key.Code!=0 ? selected.ForRelease() : null,true);
    }
    void Pick()
    {
        if (!Capturing || press!=null) return;
        ProcessMotion();
        if (Face.Selected < 0) { Back(); return; }
        var entry = Face.Items[Face.Selected];
        if (entry.Folder) { path.Push(entry); Level(); }
        else if (!profile.OnRelease && !entry.Continuous)
        {
            if (profile.StayOpen) RunLive(entry,CancellationToken.None);
            else Finish(entry,true);
        }
    }
    void KeyPressed(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        int code = Binding.Normalize(Virtual(e));
        int mods=(int)Keyboard.Modifiers & 7 & ~(profile.OnRelease ? profile.Open.Mods : 0);
        if (!e.IsRepeat && !profile.Choose.Mouse) ControlPressed(code,code is 16 or 17 or 18 ? 0 : mods);
        modifierTap = code is 16 or 17 or 18 ? code : 0;
        if (modifierTap!=0) return;
        if (code == 27) Finish(null,true);
        else if (!e.IsRepeat || profile.Next.Code == code || profile.Previous.Code == code)
            Navigate(code,mods);
    }
    void Navigate(int code, int mods)
    {
        if (profile.Open.Matches(code,mods)) { if (!profile.OnRelease) Finish(null,true); }
        else if (profile.Next.Matches(code,mods)) Step(1);
        else if (profile.Previous.Matches(code,mods)) Step(-1);
        else if (profile.Back.Matches(code,mods)) Back();
        else if (profile.Choose.Matches(code,mods))
        {
            if (profile.Choose.Mouse) Pick();
            else if (profile.Choose.Modifier) Pick();
            else pendingKey = code;
        }
    }
    public void TargetKey(int vk,int mods)
    {
        if (!Capturing || !OwnsFocus) return;
        if (EndPress(vk)) return;
        if (vk==27 || profile.Open.Matches(vk,mods)) Finish(null,true);
        else if (profile.Choose.Matches(vk,mods)) Pick();
        else Navigate(vk,mods);
    }
    public void MouseReleased(int code,int mods)
    {
        if (!Capturing) return;
        modifierTap=0;
        if (rehearsal && profile.OnRelease && code==profile.Open.Code) { ReleaseOpener(); return; }
        if (EndPress(code)) return;
        if (code == 1) Pick();
        else if (code == 2) Back();
        else if (profile.Open.Matches(code,mods)) Finish(null,true);
        else Navigate(code,mods);
    }
    public void Finish(Entry entry,bool restore)
    {
        if (closed) return;
        closed = true;
        press?.Cancel();
        press?.Dispose();
        press=null;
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
        finished(entry ?? lastTest,restore && owned);
    }
}
