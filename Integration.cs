using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

sealed class Integration : IDisposable
{
    [DllImport("user32.dll", SetLastError=true)] static extern bool RegisterHotKey(nint h, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32.dll")] static extern nint RegisterPowerSettingNotification(nint h, ref Guid setting, int flags);
    [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(nint h);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsIconic(nint h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string name, int index, ref DisplayDevice device, int flags);
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Key;
    }
    public static string DisplayKey(string name)
    {
        var d = new DisplayDevice { Size=Marshal.SizeOf<DisplayDevice>() };
        if (EnumDisplayDevices(name, 0, ref d, 1) && !string.IsNullOrEmpty(d.Id))
            return "screen-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(d.Id)))[..24];
        return name.Replace(@"\\.\", "");
    }
    delegate void ForegroundEvent(nint hook,uint code,nint hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint first,uint last,nint module,ForegroundEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    readonly ForegroundEvent changed;
    readonly nint hook;
    public static string? Fullscreen()
    {
        var h = GetForegroundWindow();
        if (h==0 || IsIconic(h) || Desktop.IsShell(h)) return null;
        var screen = Forms.Screen.FromHandle(h);
        var b = screen.Bounds;
        var r = Desktop.Actual(h);
        return r.Left<=b.Left && r.Top<=b.Top && r.Right>=b.Right && r.Bottom>=b.Bottom ? screen.DeviceName : null;
    }
    readonly HwndSource host = new(new HwndSourceParameters("Reverie events") { WindowStyle=0, Width=0, Height=0 });
    readonly int shell = Desktop.RegisterWindowMessage("TaskbarCreated");
    readonly nint power;
    readonly Action<int> notify;
    public bool DisplayOff { get; private set; }
    public string[] Keys { get; private set; } = ["Ctrl+Alt+Space", "Ctrl+Alt+E"];
    public Integration(Action<int> notify)
    {
        this.notify=notify;
        changed=(_,_,_,_,_,_,_)=>notify(4);
        hook=SetWinEventHook(3,3,0,changed,0,0,2); // Foreground changes, out of process, skip our own windows.
        host.AddHook(Message);
        var setting=new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        power=RegisterPowerSettingNotification(host.Handle,ref setting,0);
    }
    nint Message(nint hwnd,int msg,nint w,nint l,ref bool handled)
    {
        if (msg==0x312) notify((int)w);
        if (shell!=0 && msg==shell) notify(3);
        if (msg==0x218 && w==0x8013 && l!=0 && Marshal.ReadInt32(l,16)==4)
        {
            DisplayOff=Marshal.ReadInt32(l,20)==0;
            notify(4);
        }
        return 0;
    }
    public string Register(string[] keys)
    {
        Keys=keys;
        var errors=new List<string>();
        for(int i=1;i<=2;i++) UnregisterHotKey(host.Handle,i);
        for(int i=0;i<2;i++)
        {
            if(string.IsNullOrWhiteSpace(keys[i])) continue;
            if(!TryGesture(keys[i],out var mods,out var key))
                errors.Add("Invalid shortcut: "+keys[i]);
            else if(!RegisterHotKey(host.Handle,i+1,mods|0x4000,key))
                errors.Add(keys[i]+" is unavailable (Windows "+Marshal.GetLastWin32Error()+").");
        }
        return string.Join(" ",errors);
    }
    static bool TryGesture(string text,out uint mods,out uint key)
    {
        mods=key=0;
        try
        {
            if(new KeyGestureConverter().ConvertFromInvariantString(text.Trim()) is not KeyGesture g || g.Modifiers==0) return false;
            mods=(uint)g.Modifiers;
            key=(uint)KeyInterop.VirtualKeyFromKey(g.Key);
            return key!=0;
        }
        catch(Exception e) when(e is ArgumentException or NotSupportedException or FormatException or OverflowException) { return false; }
    }
    public void Dispose()
    {
        for(int i=1;i<=2;i++) UnregisterHotKey(host.Handle,i);
        if(power!=0)UnregisterPowerSettingNotification(power);
        if(hook!=0)UnhookWinEvent(hook);
        host.Dispose();
    }
}
