using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Linq;
using System.Windows.Input;

namespace OrbitDeck;

static class Native
{
    internal delegate IntPtr MouseProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] internal static extern IntPtr SetWindowsHookEx(int type, MouseProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll")] internal static extern IntPtr GetModuleHandle(string module);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int vk);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] internal static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint vk, uint type);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);

    // INPUT uses a union whose size is determined by MOUSEINPUT, even for keyboard events.
    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint Type; public Payload Data; }
    [StructLayout(LayoutKind.Explicit)]
    struct Payload
    {
        [FieldOffset(0)] public KeyboardLayout Key;
        [FieldOffset(0)] public MouseLayout Padding;
    }
    // Do not interpret our own arrows, Enter, etc. as live menu controls.
    internal const int InputTag=0x4F524254;
    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardLayout
    {
        public ushort Vk, Scan;
        public uint Flags, Time;
        public IntPtr Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MouseLayout
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public IntPtr Extra;
    }
    public static bool Down(int vk) => GetAsyncKeyState(vk) < 0;
    public static int Modifiers => (Down(18) ? 1 : 0) | (Down(17) ? 2 : 0) | (Down(16) ? 4 : 0);
    public static int Virtual(KeyEventArgs e) => KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key);

    static Input Stroke(int vk, bool up, bool virtualKeys)
    {
        uint scan = MapVirtualKey((uint)vk, 4);
        bool physical = !virtualKeys && scan != 0 && vk != 19;
        return new Input { Type = 1, Data = new Payload { Key=new KeyboardLayout {
            Extra=new IntPtr(InputTag), Vk = physical ? (ushort)0 : (ushort)vk, Scan = (ushort)(scan & 255),
            Flags = (physical ? 8u : 0u) | (up ? 2u : 0u) | ((scan >> 8) == 0xE0 ? 1u : 0u)
        }}};
    }

    internal static System.Collections.Generic.List<int> PressOrder(Binding key)
    {
        var keys = new System.Collections.Generic.List<int>();
        if ((key.Mods & 2) != 0) keys.Add(17);
        if ((key.Mods & 4) != 0) keys.Add(16);
        if ((key.Mods & 1) != 0) keys.Add(18);
        keys.AddRange(key.Keys());
        return keys;
    }

    public static Task<string> SendChord(IntPtr target, Binding key, DeliverySettings settings, Func<bool> cancelled)
        => SendCommand(target,new Entry { Key=key },settings,cancelled);

    public static async Task<string> SendCommand(IntPtr target, Entry entry, DeliverySettings settings, Func<bool> cancelled)
    {
        var key=entry.Key;
        int delay=entry.Continuous ? 0 : settings.Delay;
        if (key.Code==0 || key.Keys().Contains(27)) return "No shortcut assigned. Edit this command first.";
        if (target==IntPtr.Zero) return "Not sent: original window unavailable.";
        // Wait for the user's modifiers to lift; never release a physically held modifier.
        bool Held() => Modifiers != 0 || key.Keys().Any(Down) || Down(91) || Down(92);
        // Foreground handoff between two GUI threads can briefly have no owner.
        for (int i=0; i<25 && GetForegroundWindow()==IntPtr.Zero; i++)
        {
            if (cancelled() || Down(27)) return "Cancelled.";
            await Task.Delay(10);
        }
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            if (cancelled() || Down(27)) return "Cancelled.";
            if (GetForegroundWindow()!=target) return "Not sent: original window lost focus.";
            if (elapsed.ElapsedMilliseconds>=delay && !Held()) break;
            if (elapsed.ElapsedMilliseconds>=delay+900) return "Not sent: release the held keys.";
            await Task.Delay(10);
        }
        bool Stop() => cancelled() || Down(27) || GetForegroundWindow()!=target;
        bool sent = await Perform(entry, (keys,up) => {
            if (!up && Stop()) return 0;
            return (int)SendInput((uint)keys.Length,Array.ConvertAll(keys,k => Stroke(k,up,settings.VirtualKeys)),Marshal.SizeOf<Input>());
        },settings.Hold,settings.Lead,Stop,Held);
        if (!sent && cancelled()) return "Cancelled.";
        return sent ? null : "Input incomplete. Check window focus and application privileges.";
    }

    internal static Task<bool> Play(Binding key, Func<int[],bool,int> send,int hold,int lead)
        => Press(key,send,hold,lead,()=>false);

    static async Task<bool> Wait(int milliseconds,Func<bool> stop)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        while (!stop())
        {
            int remaining=milliseconds-(int)watch.ElapsedMilliseconds;
            if (milliseconds>=0 && remaining<=0) return true;
            await Task.Delay(milliseconds<0 ? 10 : Math.Min(10,remaining)).ConfigureAwait(false);
        }
        return false;
    }

    internal static async Task<bool> Perform(Entry entry,Func<int[],bool,int> send,int hold,int lead,
        Func<bool> stop,Func<bool> held)
    {
        for (int i=0;!stop();i++)
        {
            if (i>0 && (!await Wait(entry.Interval,stop).ConfigureAwait(false) || held())) return false;
            if (!await Press(entry.Key,send,entry.Action=="Hold" ? -1 : hold,lead,stop).ConfigureAwait(false))
                return false;
            if (entry.Action!="Repeat" && (entry.Action!="Double tap" || i==1)) return true;
        }
        return false;
    }

    static async Task<bool> Press(Binding key, Func<int[],bool,int> send,int hold,int lead,Func<bool> stop)
    {
        var keys = PressOrder(key).ToArray();
        int prefix=lead>0 ? keys.Length-key.Extra.Count-1 : 0;
        int pressed=0;
        int released = 0;
        try
        {
            // Let a polling application see the modifiers for a frame before the main keys.
            if (prefix>0)
            {
                pressed=send(keys.Take(prefix).ToArray(),false);
                if (pressed!=prefix) return false;
                if (!await Wait(lead,stop).ConfigureAwait(false)) return false;
            }
            pressed+=send(keys.Skip(prefix).ToArray(),false);
            if (pressed==keys.Length) await Wait(hold,stop).ConfigureAwait(false);
        }
        finally
        {
            if (pressed > 0)
            {
                // A partial SendInput must not release keys that we never pressed.
                released = send(keys.Take(pressed).Reverse().ToArray(),true);
            }
        }
        return released == keys.Length;
    }
}
