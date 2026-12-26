using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    readonly Forms.ToolStripMenuItem pause = new("Pause shortcuts");
    readonly MouseProc callback;
    readonly MouseProc keyboardCallback;
    readonly Forms.ToolStripMenuItem lastAction = new("No command sent yet") { Enabled=false };
    IntPtr keyboardHook;
    NamedMenu modifierArmed;
    int outputModifiers;
    int ControlModifiers => Modifiers & ~outputModifiers;
    volatile bool cancelDelivery;
    readonly Dictionary<int,int> heldControls = new();
    readonly Dictionary<int,NamedMenu> registered = new();
    readonly HwndSource sink;
    IntPtr hook;
    bool paused, busy, opening;
    int releaseOpener;
    bool registeredPress;
    readonly Forms.ToolStripMenuItem switcher = new("Active menus");
    DeckLibrary library;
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
        var text = "OrbitDeck  ·  " + (paused ? "Paused" : library.EnabledMenus.Count()+" active") +
            "  ·  " + string.Join(", ",library.EnabledMenus.Select(d=>d.Menu.Open.ToString()));
        tray.Text = text.Substring(0,Math.Min(text.Length,63));
        switcher.DropDownItems.Clear();
        foreach (var deck in library.Decks)
        {
            var item = new Forms.ToolStripMenuItem(deck.Name.Replace("&","&&")) {
                Checked = deck.Enabled==true, ShortcutKeyDisplayString = (deck.Menu.OnRelease ? "Hold " : "")+deck.Menu.Open };
            item.Click += (_,_) => Switch(deck);
            switcher.DropDownItems.Add(item);
        }
    }
    void Switch(NamedMenu deck)
    {
        if (editor != null || overlay != null || busy || opening) return;
        var draft = DeckLibrary.Copy(library);
        var slot=draft.Decks[library.Decks.IndexOf(deck)];
        var open=slot.Menu.Open;
        var previous=draft.BoundTo(open.Code,open.Mods);
        if (previous!=null) previous.Enabled=false;
        slot.Enabled=deck.Enabled!=true;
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
        for (int i=0;i<library.Decks.Count;i++)
        {
            var deck=library.Decks[i];
            if (deck.Enabled!=true) continue;
            var key=deck.Menu.Open;
            int id=i+1;
            bool ok=key.Mouse ? Hook() : (!key.Modifier && !deck.Menu.OnRelease) || WatchKeyboard();
            if (ok && !key.Mouse && !key.Modifier && !registered.ContainsKey(id))
            {
                ok=RegisterHotKey(sink.Handle,id,key.Mods | 0x4000,key.Code);
                if (ok) registered.Add(id,deck);
            }
            if (!ok) { Disarm(); return false; }
        }
        return true;
    }
    void UnregisterExcept(Profile keep)
    {
        foreach (var pair in registered.ToArray())
        {
            if (pair.Value.Menu==keep) continue;
            UnregisterHotKey(sink.Handle,pair.Key);
            registered.Remove(pair.Key);
        }
    }
    void Disarm()
    {
        StopWatchingKeyboard();
        Unhook();
        releaseOpener = 0;
        registeredPress=false;
        UnregisterExcept(null);
    }
    bool WatchKeyboard()
    {
        if (keyboardHook==IntPtr.Zero) keyboardHook=SetWindowsHookEx(13,keyboardCallback,GetModuleHandle(null),0);
        return keyboardHook!=IntPtr.Zero;
    }
    void StopWatchingKeyboard()
    {
        modifierArmed=null;
        outputModifiers=0;
        heldControls.Clear();
        if (keyboardHook!=IntPtr.Zero) UnhookWindowsHookEx(keyboardHook);
        keyboardHook=IntPtr.Zero;
    }
    // Keep the matching up event paired with its down, even if modifiers lift
    // first, the OS repeats the key, or Escape already dismissed the overlay.
    bool OpenerEvent(int physical,int code,bool down)
    {
        if (releaseOpener==physical)
        {
            if (!down)
            {
                releaseOpener=0;
                var source=overlay;
                if (source?.Menu.OnRelease==true) Dispatcher.BeginInvoke(new Action(source.ReleaseOpener));
                // Let Windows clear the key state for a registered key-down.
                if (registeredPress) { registeredPress=false; return false; }
            }
            return true;
        }
        if (!down || busy || paused || editor!=null || overlay!=null || opening || releaseOpener!=0) return false;
        var deck=library.BoundTo(code,Modifiers);
        if (deck==null) return false;
        if (!deck.Menu.Open.Mouse)
        {
            // A registered shortcut grants foreground activation rights. Only
            // intercept down here for bare modifiers or non-activating menus.
            if (!deck.Menu.OnRelease || !deck.Menu.KeepTarget) return false;
        }
        modifierArmed=null;
        releaseOpener=physical;
        opening=true;
        Dispatcher.BeginInvoke(new Action(()=>{
            opening=false;
            if (!paused && (releaseOpener==physical || !deck.Menu.OnRelease)) ShowDeck(deck.Menu,false);
        }));
        return true;
    }

    IntPtr KeyboardInput(int code,IntPtr message,IntPtr data)
    {
        if (code>=0)
        {
            int physical=Marshal.ReadInt32(data), vk=Binding.Normalize(physical);
            bool down=message.ToInt32() is 0x100 or 0x104;
            if (Marshal.ReadInt32(data,16)==InputTag)
            {
                // A held output chord must not turn the user's F8 into e.g. Shift+F8.
                int bit=vk switch { 16=>4, 17=>2, 18=>1, _=>0 };
                outputModifiers=down ? outputModifiers|bit : outputModifiers & ~bit;
                return CallNextHookEx(keyboardHook,code,message,data);
            }
            if (busy && vk==27 && down) { cancelDelivery=true; return new IntPtr(1); }
            if (OpenerEvent(physical,vk,down)) return new IntPtr(1);
            var active=overlay;
            if (active!=null && active.Capturing && active.KeepFocus)
            {
                var profile=active.Menu;
                int mods=ControlModifiers & ~(profile.OnRelease ? profile.Open.Mods : 0);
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
            else if (!busy && !paused && editor==null && (Marshal.ReadInt32(data,8)&0x10)==0)
            {
                if (down)
                {
                    if (!Down(vk)) modifierArmed=vk is 16 or 17 or 18 && Modifiers==0 ? library.BoundTo(vk,0) : null;
                }
                else if (modifierArmed!=null && modifierArmed.Menu.Open.Code==vk)
                {
                    var profile=modifierArmed.Menu;
                    modifierArmed=null;
                    var current=overlay;
                    Dispatcher.BeginInvoke(new Action(()=>{
                        if (current?.Menu==profile) current.Finish(null,true);
                        else if (overlay==null && !paused && !profile.OnRelease) ShowDeck(profile,false);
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
        if (msg == 0x312 && registered.TryGetValue(w.ToInt32(),out var deck) && editor == null)
        {
            handled = true;
            if (!busy && !opening && releaseOpener==0)
            {
                if (deck.Menu.OnRelease)
                {
                    var key=deck.Menu.Open;
                    if (overlay==null && !deck.Menu.KeepTarget && Down(key.Code))
                    {
                        releaseOpener=key.Code;
                        registeredPress=true;
                        ShowDeck(deck.Menu,false);
                    }
                }
                else if (overlay?.Menu==deck.Menu) overlay.Finish(null,true);
                else if (overlay==null) ShowDeck(deck.Menu,false);
            }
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
        if (button>=4 && OpenerEvent(button,button,down)) return new IntPtr(1);
        if (active != null && active.Capturing)
        {
            if (msg == 0x200) active.MousePacket(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4),Marshal.ReadInt32(data,16));
            if (down || up)
            {
                int mods = ControlModifiers & ~(active.Menu.OnRelease ? active.Menu.Open.Mods : 0);
                if (down) Dispatcher.BeginInvoke(new Action(() => active.ControlPressed(button,mods)));
                else Dispatcher.BeginInvoke(new Action(() => active.MouseReleased(button,mods)));
            }
            if (msg == 0x20A) Dispatcher.BeginInvoke(new Action(() => {
                if (active.Capturing) active.Step(detail > 0 ? -1 : 1);
            }));
            return new IntPtr(1);
        }
        return CallNextHookEx(hook,code,message,data);
    }

    void ShowDeck(Profile p,bool test)
    {
        if (busy || overlay != null || (!test && editor != null)) return;
        var target = GetForegroundWindow();
        if (target == IntPtr.Zero || !Hook()) { Notify("Unable to capture input."); return; }
        if (!test && p.KeepTarget && !WatchKeyboard())
        {
            if (!library.EnabledMenus.Any(d=>d.Menu.Open.Mouse)) Unhook();
            Notify("Unable to capture menu controls.");
            return;
        }
        // Sibling shortcuts must not intercept navigation or generated key strokes.
        UnregisterExcept(p);
        modifierArmed=null;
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
            if (test || !library.EnabledMenus.Any(d=>d.Menu.Open.Mouse)) Unhook();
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
                if (test || !library.EnabledMenus.Any(d=>!d.Menu.Open.Mouse && (d.Menu.Open.Modifier || d.Menu.OnRelease)))
                    StopWatchingKeyboard();
                busy = false;
                if (!test && !Arm()) { paused=true; TrayText(); Notify("Shortcut unavailable. Open settings to rebind."); }
            }
        });
        overlay.Live=(entry,release)=>{
            // Serialize taps so successive chords cannot release each other's modifiers.
            if (queued>=8) { lastAction.Text="Input queue full. Wait for the previous commands."; return; }
            tail=Deliver(tail,overlay,entry,release);
        };
        overlay.DeckName = test ? editor.DeckName : library.Decks.First(d=>d.Menu==p).Name;
        overlay.Present(target);
    }
}
