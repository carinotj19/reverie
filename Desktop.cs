using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

static class Desktop
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] static extern nint GetWindow(nint hwnd, int cmd);
    [DllImport("user32.dll")] static extern nint GetTopWindow(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowEx(nint parent, nint after, string cls, string? title);
    [DllImport("user32.dll")] static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint hwnd, out Bounds rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint hwnd, StringBuilder name, int count);
    [StructLayout(LayoutKind.Sequential)] struct Bounds { public int Left, Top, Right, Bottom; }

    public static Rect Area(Forms.Screen screen)
    {
        var a = screen.WorkingArea;
        return new(a.X, a.Y, a.Width, a.Height);
    }
    public static Rect Actual(nint hwnd)
    {
        GetWindowRect(hwnd, out var r);
        return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }
    // Stay immediately above the icon host, leaving ordinary apps above the canvas.
    // Never send commands to Explorer or take ownership of a wallpaper window.
    public static bool IsShell(nint h)
    {
        var name = new StringBuilder(64);
        GetClassName(h,name,64);
        return name.ToString() is "Progman" or "WorkerW";
    }
    public static nint Shell()
    {
        for (var h = GetTopWindow(0); h != 0; h = GetWindow(h, 2))
        {
            if (!IsWindowVisible(h)) continue;
            if (IsShell(h) && FindWindowEx(h, 0, "SHELLDLL_DefView", null) != 0) return h;
        }
        return 0;
    }
    public static bool Above(nint front, nint back)
    {
        for (var h = GetTopWindow(0); h != 0; h = GetWindow(h, 2))
        {
            if (h == front) return true;
            if (h == back) return false;
        }
        return false;
    }
    public static void PlaceEditor(nint handle, Rect area) =>
        SetWindowPos(handle, 0, (int)area.Left + 16, (int)area.Top + 16, 0, 0, 0x15);

    public static void Place(nint handle, Rect rect, bool editing, bool passive, bool restack, nint editor)
    {
        const int tool = 0x80, noActivate = 0x08000000, pass = 0x20;
        var style = GetWindowLongW(handle, -20);
        var next = (style | tool | noActivate) & ~pass;
        if (passive) next |= pass;
        if (next != style) SetWindowLongW(handle, -20, next);
        nint after = editor;
        if (restack && !editing)
        {
            var shell = Shell();
            after = shell == 0 ? 1 : GetWindow(shell, 3);
            if (after == handle) restack = false;
        }
        SetWindowPos(handle, after, (int)Math.Round(rect.Left), (int)Math.Round(rect.Top),
            (int)Math.Round(rect.Width), (int)Math.Round(rect.Height), 0x10u | (restack ? 0u : 4u));
    }
}
