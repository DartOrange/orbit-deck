using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using static OrbitDeck.Native;

namespace OrbitDeck;

sealed class App : Application
{
    readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OrbitDeck","deck.json");
    readonly Forms.NotifyIcon tray = new();
    readonly Forms.ToolStripMenuItem pause = new("Pause shortcut");
    readonly MouseProc callback;
    readonly MouseProc keyboardCallback;
    readonly Forms.ToolStripMenuItem lastAction = new("No command sent yet") { Enabled=false };
    IntPtr keyboardHook;
    bool modifierArmed;
    int outputModifiers;
    int ControlModifiers => Modifiers & ~outputModifiers;
    volatile bool cancelDelivery;
    readonly System.Collections.Generic.Dictionary<int,int> heldControls = new();
    readonly HwndSource sink;
    IntPtr hook;
    bool registered, paused, busy, opening;
    int releaseOpener;
    readonly Forms.ToolStripMenuItem switcher = new("Switch menu");
    DeckLibrary library;
    Profile profile => library.Current.Menu;
    Editor editor;
    Overlay overlay;

    [STAThread]
    public static void Main()
    {
        using var mutex = new Mutex(true, @"Local\OrbitDeck.Instance", out bool first);
        using var request = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OrbitDeck.Settings");
        if (!first) { request.Set(); return; }
        var app = new App();
        var listener = ThreadPool.RegisterWaitForSingleObject(request,
            (_,_) => app.Dispatcher.BeginInvoke(new Action(app.Settings)), null, Timeout.Infinite, false);
        try { app.Run(); }
        finally { listener.Unregister(null); app.Disarm(); app.tray.Dispose(); app.sink.Dispose(); }
    }
    App()
    {
        if (Guid.TryParse(Environment.GetEnvironmentVariable("ORBITDECK_TEST_ID"),out var id))
        {
            file = Path.Combine(Path.GetTempPath(),"OrbitDeck-"+id,"deck.json");
            DispatcherUnhandledException += (_,e) => File.WriteAllText(file+".error", e.Exception.ToString());
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        callback = MouseInput;
        keyboardCallback = KeyboardInput;
        sink = new HwndSource(new HwndSourceParameters("OrbitDeck input") { Width=0, Height=0, WindowStyle=0 });
        sink.AddHook(Messages);
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
        tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("OrbitDeck settings",null,(_,_) => Settings());
        tray.ContextMenuStrip.Items.Add(switcher);
        pause.Click += (_,_) => {
            if (overlay != null || editor != null) return;
            paused = !paused;
            if (paused) Disarm();
            else if (!Arm()) { paused = true; Notify("Shortcut unavailable. Choose a new binding in Settings."); }
            TrayText();
        };
        tray.ContextMenuStrip.Items.Add(pause);
        tray.ContextMenuStrip.Items.Add(lastAction);
        tray.ContextMenuStrip.Items.Add(new Forms.ToolStripSeparator());
        tray.ContextMenuStrip.Items.Add("Exit",null,(_,_) => { if (!busy) Shutdown(); });
        tray.DoubleClick += (_,_) => Settings();
        Startup += (_,_) => {
            bool setup = !File.Exists(file);
            try { library = setup ? new DeckLibrary() : DeckLibrary.Load(file); }
            catch (Exception)
            {
                try { library = DeckLibrary.Load(file+".bak"); }
                catch (Exception) { library = new DeckLibrary(); }
                setup = true;
                MessageBox.Show("Could not load the menu. Review the recovery copy or sample before saving.",
                    "OrbitDeck", MessageBoxButton.OK,MessageBoxImage.Warning);
            }
            TrayText();
            tray.Visible = true;
            if (setup || !Arm()) Settings();
        };
    }

    void Notify(string message) => tray.ShowBalloonTip(3500,"OrbitDeck",message,Forms.ToolTipIcon.Info);
    void TrayText()
    {
        pause.Checked = paused;
        var text = "OrbitDeck  ·  " + (paused ? "Paused" : profile.Open.ToString()) + "  ·  " + library.Current.Name;
        tray.Text = text.Substring(0,Math.Min(text.Length,63));
        switcher.DropDownItems.Clear();
        foreach (var deck in library.Decks)
        {
            var item = new Forms.ToolStripMenuItem(deck.Name.Replace("&","&&")) { Checked = deck==library.Current };
            item.Click += (_,_) => Switch(deck);
            switcher.DropDownItems.Add(item);
        }
    }
    void Switch(NamedMenu deck)
    {
        if (editor != null || overlay != null || busy || deck == library.Current) return;
        var draft = DeckLibrary.Copy(library);
        draft.Active = library.Decks.IndexOf(deck);
        Disarm();
        bool wasPaused = paused;
        try { Save(draft); }
        catch (Exception ex) { Notify(ex.Message); }
        paused = wasPaused;
        if (!Arm()) { paused = true; Notify("Shortcut unavailable. Open settings to rebind."); }
        TrayText();
    }
    bool Hook()
    {
        if (hook == IntPtr.Zero) hook = SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
        return hook != IntPtr.Zero;
    }
    void Unhook()
    {
        if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        hook = IntPtr.Zero;
    }
    bool Arm()
    {
        if (paused) return true;
        if (profile.Open.Mouse) return Hook();
        if (profile.Open.Modifier) return WatchKeyboard();
        if (!registered) registered = RegisterHotKey(sink.Handle,1,profile.Open.Mods | 0x4000,profile.Open.Code);
        return registered;
    }
    void Disarm()
    {
        StopWatchingKeyboard();
        Unhook();
        releaseOpener = 0;
        if (registered) UnregisterHotKey(sink.Handle,1);
        registered = false;
    }
    bool WatchKeyboard()
    {
        if (keyboardHook==IntPtr.Zero) keyboardHook=SetWindowsHookEx(13,keyboardCallback,GetModuleHandle(null),0);
        return keyboardHook!=IntPtr.Zero;
    }
    void StopWatchingKeyboard()
    {
        modifierArmed=false;
        outputModifiers=0;
        heldControls.Clear();
        if (keyboardHook!=IntPtr.Zero) UnhookWindowsHookEx(keyboardHook);
        keyboardHook=IntPtr.Zero;
    }
    // Limited to bare modifier activation, non-activating navigation and pending cancellation.
    IntPtr KeyboardInput(int code,IntPtr message,IntPtr data)
    {
        if (code>=0)
        {
            int vk=Binding.Normalize(Marshal.ReadInt32(data));
            bool down=message.ToInt32() is 0x100 or 0x104;
            if (Marshal.ReadInt32(data,16)==InputTag)
            {
                // A held output chord must not turn the user's F8 into e.g. Shift+F8.
                int bit=vk switch { 16=>4, 17=>2, 18=>1, _=>0 };
                outputModifiers=down ? outputModifiers|bit : outputModifiers & ~bit;
                return CallNextHookEx(keyboardHook,code,message,data);
            }
            if (busy && vk==27 && down) { cancelDelivery=true; return new IntPtr(1); }
            var active=overlay;
            if (active!=null && active.Capturing && active.KeepFocus)
            {
                int mods=ControlModifiers;
                if (down && heldControls.ContainsKey(vk)) return new IntPtr(1);
                if (down && (vk==27 || Array.Exists(profile.Controls(),b=>!b.Mouse && b.Matches(vk,mods))))
                {
                    heldControls[vk]=mods;
                    if (vk==27) Dispatcher.BeginInvoke(new Action(()=>active.TargetKey(27,0)));
                    else if (profile.Choose.Matches(vk,mods))
                        Dispatcher.BeginInvoke(new Action(()=>active.ControlPressed(vk,mods)));
                    return new IntPtr(1);
                }
                if (heldControls.TryGetValue(vk,out var saved))
                {
                    if (!down)
                    {
                        heldControls.Remove(vk);
                        Dispatcher.BeginInvoke(new Action(()=>active.TargetKey(vk,saved)));
                    }
                    return new IntPtr(1);
                }
            }
            else if (!busy && profile.Open.Modifier && editor==null && (Marshal.ReadInt32(data,8)&0x10)==0)
            {
                if (vk!=profile.Open.Code) modifierArmed=false;
                else if (down)
                {
                    if (!Down(vk)) modifierArmed=Modifiers==0;
                }
                else if (modifierArmed)
                {
                    modifierArmed=false;
                    var current=overlay;
                    Dispatcher.BeginInvoke(new Action(()=>{
                        if (current!=null) current.Finish(null,true);
                        else if (overlay==null && !paused) ShowDeck(profile,false);
                    }));
                }
            }
        }
        return CallNextHookEx(keyboardHook,code,message,data);
    }
    void Settings()
    {
        if (editor != null) { editor.WindowState = WindowState.Normal; editor.Activate(); return; }
        if (busy || overlay != null) return;
        Disarm();
        pause.Enabled = switcher.Enabled = false;
        editor = new Editor(DeckLibrary.Copy(library), Save, p => ShowDeck(p,true));
        editor.ShowDialog();
        editor = null;
        pause.Enabled = switcher.Enabled = true;
        if (!Arm()) { paused = true; Notify("Shortcut unavailable. Open settings to rebind."); }
        TrayText();
    }
    void Save(DeckLibrary draft)
    {
        draft.Validate();
        var old = library;
        bool wasPaused = paused;
        library = draft;
        try
        {
            paused = false;
            if (!Arm()) throw new InvalidOperationException("Shortcut unavailable. Choose a different opener.");
            draft.Save(file);
        }
        catch { library = old; paused = wasPaused; throw; }
        finally { Disarm(); }
    }
    IntPtr Messages(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x312 && registered && editor == null)
        {
            handled = true;
            if (overlay != null) overlay.Finish(null,true);
            else ShowDeck(profile,false);
        }
        return IntPtr.Zero;
    }

    // The low-level callback only accumulates motion and queues work on this UI thread.
    IntPtr MouseInput(int code,IntPtr message,IntPtr data)
    {
        if (code < 0) return CallNextHookEx(hook,code,message,data);
        int msg = message.ToInt32(), detail = Marshal.ReadInt32(data,8) >> 16;
        bool down = msg is 0x201 or 0x204 or 0x207 or 0x20B;
        bool up = msg is 0x202 or 0x205 or 0x208 or 0x20C;
        int button = msg switch {
            0x201 or 0x202 => 1, 0x204 or 0x205 => 2, 0x207 or 0x208 => 4,
            0x20B or 0x20C => detail == 1 ? 5 : 6, _ => 0
        };
        var active = overlay;
        if (up && releaseOpener == button) { releaseOpener = 0; return new IntPtr(1); }
        if (active != null && active.Capturing)
        {
            if (msg == 0x200) active.MousePacket(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4),Marshal.ReadInt32(data,16));
            if (down || up)
            {
                int mods = ControlModifiers;
                if (down) Dispatcher.BeginInvoke(new Action(() => active.ControlPressed(button,mods)));
                else Dispatcher.BeginInvoke(new Action(() => active.MouseReleased(button,mods)));
            }
            if (msg == 0x20A) Dispatcher.BeginInvoke(new Action(() => {
                if (active.Capturing) active.Step(detail > 0 ? -1 : 1);
            }));
            return new IntPtr(1);
        }
        if (down && !busy && editor == null && !paused && profile.Open.Mouse && profile.Open.Matches(button,Modifiers))
        {
            releaseOpener = button;
            if (!opening)
            {
                opening = true;
                Dispatcher.BeginInvoke(new Action(() => { opening = false; ShowDeck(profile,false); }));
            }
            return new IntPtr(1);
        }
        return CallNextHookEx(hook,code,message,data);
    }

    void ShowDeck(Profile p,bool test)
    {
        if (busy || overlay != null || (!test && editor != null)) return;
        var target = GetForegroundWindow();
        if (target == IntPtr.Zero || !Hook()) { Notify("Unable to capture input."); return; }
        if (!test && (p.Delivery.KeepFocus || p.NeedsLiveInput) && !WatchKeyboard())
        {
            if (!p.Open.Mouse) Unhook();
            Notify("Unable to capture menu controls.");
            return;
        }
        Task tail=Task.CompletedTask;
        int queued=0;
        async Task Deliver(Task previous, Overlay source, Entry command, CancellationToken release)
        {
            queued++;
            try
            {
                await previous;
                if (!source.Capturing || release.IsCancellationRequested) return;
                var error=await SendCommand(target,command,p.Delivery,()=>!source.Capturing || release.IsCancellationRequested);
                lastAction.Text=error ?? ("Sent to Windows: "+command.Caption);
                if (error!=null && error!="Cancelled.") Notify(error);
            }
            finally { queued--; }
        }
        overlay = new Overlay(p,test,async (item,restore) => {
            busy = true;
            heldControls.Clear();
            overlay = null;
            if (test || !profile.Open.Mouse) Unhook();
            try
            {
                if (test)
                {
                    if (restore) editor.Activate();
                    editor?.Rehearsed(item);
                    return;
                }
                await tail;
                if (!restore) { Notify(lastAction.Text="Overlay lost focus. Input stopped."); return; }
                if (item == null) return;
                cancelDelivery=false;
                if (!WatchKeyboard())
                {
                    Notify(lastAction.Text="Cannot monitor Escape. Nothing sent.");
                    return;
                }
                var error=await SendCommand(target,item,p.Delivery,()=>cancelDelivery);
                lastAction.Text=error ?? ("Sent to Windows: "+item.Caption);
                if (error!=null && error!="Cancelled.") Notify(error);
            }
            finally
            {
                if (!profile.Open.Modifier) StopWatchingKeyboard();
                busy = false;
            }
        });
        overlay.Live=(entry,release)=>{
            // Serialize taps so successive chords cannot release each other's modifiers.
            if (queued>=8) { lastAction.Text="Input queue full. Wait for the previous commands."; return; }
            tail=Deliver(tail,overlay,entry,release);
        };
        overlay.DeckName = test ? editor.DeckName : library.Current.Name;
        overlay.Present(target);
    }
}
