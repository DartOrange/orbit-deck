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
        [FieldOffset(0)] public ushort Vk;
        [FieldOffset(2)] public ushort Scan;
        [FieldOffset(4)] public uint Flags;
        [FieldOffset(8)] public uint Time;
        [FieldOffset(0)] public MouseLayout Padding;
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

    static Input Stroke(int vk, bool up)
    {
        uint scan = MapVirtualKey((uint)vk, 4);
        bool physical = scan != 0 && vk != 19;
        return new Input { Type = 1, Data = new Payload {
            Vk = physical ? (ushort)0 : (ushort)vk, Scan = (ushort)(scan & 255),
            Flags = (physical ? 8u : 0u) | (up ? 2u : 0u) | ((scan >> 8) == 0xE0 ? 1u : 0u)
        }};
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

    public static async Task<bool> SendChord(IntPtr target, Binding key)
    {
        // Wait for the user's modifiers to lift; never release a physically held modifier.
        bool Held() => Modifiers != 0 || key.Keys().Any(Down) || Down(91) || Down(92);
        for (int i = 0; i < 35 && Held(); i++)
            await Task.Delay(20);
        if (Held() || GetForegroundWindow() != target) return false;
        return await Play(key, (keys,up) => (int)SendInput((uint)keys.Length,
            Array.ConvertAll(keys,k => Stroke(k,up)),Marshal.SizeOf<Input>()));
    }

    internal static async Task<bool> Play(Binding key, Func<int[],bool,int> send)
    {
        var keys = PressOrder(key).ToArray();
        int pressed = send(keys,false);
        int released = 0;
        try { if (pressed == keys.Length) await Task.Delay(60).ConfigureAwait(false); }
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
