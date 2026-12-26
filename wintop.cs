// wintop：置顶窗口（PowerToys AlwaysOnTop 的复现版）。https://github.com/winkey473123/wintop
// 标题栏右键菜单里有"总在最前面"；置顶窗口周围画彩色圆角边框；托盘设置里可调颜色/不透明度/粗细/圆角。
// 单文件、零依赖、跑在 Win11 自带的 .NET Framework 上。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Native
{
    public const int GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x8, WM_HOTKEY = 0x0312;
    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    public static readonly IntPtr HWND_TOPMOST = (IntPtr)(-1), HWND_NOTOPMOST = (IntPtr)(-2), HWND_BROADCAST = (IntPtr)0xFFFF;

    public const int WS_POPUP = unchecked((int)0x80000000), WS_DISABLED = 0x08000000;
    public const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOOLWINDOW = 0x80;
    public const int ULW_ALPHA = 2, GW_HWNDPREV = 3;

    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14, DWMWA_WINDOW_CORNER_PREFERENCE = 33;

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003, EVENT_SYSTEM_MENUPOPUPSTART = 0x0006, EVENT_SYSTEM_MENUPOPUPEND = 0x0007;
    public const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B, EVENT_SYSTEM_MINIMIZESTART = 0x0016, EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    public const uint EVENT_OBJECT_DESTROY = 0x8001, EVENT_OBJECT_LOCATIONCHANGE = 0x800B, EVENT_OBJECT_INVOKED = 0x8013;
    public const int OBJID_WINDOW = 0, OBJID_SYSMENU = -1, CHILDID_SELF = 0;
    public const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int x, y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth, biHeight;
        public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage;
        public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, clrImportant;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MENUITEMINFO
    {
        public uint cbSize, fMask, fType, fState, wID;
        public IntPtr hSubMenu, hbmpChecked, hbmpUnchecked, dwItemData;
        public string dwTypeData;
        public uint cch;
        public IntPtr hbmpItem;
    }

    public delegate void WinEventDelegate(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder text, int size);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr hWnd);
    [DllImport("user32.dll")]
    public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dstDC, ref POINT dst, ref SIZE size, IntPtr srcDC, ref POINT src, int key, ref BLENDFUNCTION blend, int flags);

    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmGetColorizationColor(out uint color, out bool opaque);

    [DllImport("user32.dll")] public static extern IntPtr GetSystemMenu(IntPtr hWnd, bool revert);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool InsertMenuItem(IntPtr menu, uint item, bool byPosition, ref MENUITEMINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SetMenuItemInfo(IntPtr menu, uint item, bool byPosition, ref MENUITEMINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMenuItemInfo(IntPtr menu, uint item, bool byPosition, ref MENUITEMINFO info);
    [DllImport("user32.dll")] public static extern uint GetMenuState(IntPtr menu, uint item, uint flags);
    [DllImport("user32.dll")] public static extern bool RemoveMenu(IntPtr menu, uint item, uint flags);

    [DllImport("user32.dll")]
    public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr hmod, WinEventDelegate proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
}

static class Topmost
{
    static readonly uint ownPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

    public static bool CanPin(IntPtr h)
    {
        uint pid;
        if (h == IntPtr.Zero || Native.GetWindowThreadProcessId(h, out pid) == 0 || pid == ownPid ||
            h == Native.GetDesktopWindow() || h == Native.GetShellWindow()) return false;
        var name = new StringBuilder(128);
        if (Native.GetClassName(h, name, name.Capacity) == 0) return false;
        switch (name.ToString())
        {
            case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd":
            case "#32768": case "NotifyIconOverflowWindow": return false;
            default: return true;
        }
    }

    public static bool Is(IntPtr h) { return (Native.GetWindowLong(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) != 0; }

    public static bool Set(IntPtr h, bool on)
    {
        return Native.SetWindowPos(h, on ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }
}

sealed class Settings
{
    public uint HotkeyMod = Native.MOD_CONTROL | Native.MOD_ALT;
    public uint HotkeyVk = (uint)Keys.Q;
    public bool EnableFrame = true;
    public bool ShowInMenu = true;           // 标题栏右键菜单里显示"总在最前面"
    public bool AccentColor = false;        // 颜色模式：Windows 默认（系统强调色）/ 自定义（默认 #3A5F4B）
    public int FrameColor = unchecked((int)0xFF3A5F4B);
    public int FrameOpacity = 100;
    public int FrameThickness = 4;
    public bool RoundCorners = true;

    public static string ConfigPath { get { return Path.Combine(Application.StartupPath, "settings.ini"); } }

    public static Settings Load(string path)
    {
        if (path == null) path = ConfigPath;
        var s = new Settings();
        try
        {
            if (!File.Exists(path)) { s.Save(path); return s; }
            foreach (string line in File.ReadAllLines(path))
            {
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                int n;
                if (!int.TryParse(v, out n)) continue;
                switch (k)
                {
                    case "hotkey_mod": if (n >= 0 && n <= 7) s.HotkeyMod = (uint)n; break;
                    case "hotkey_vk": if (n > 0 && n < 255) s.HotkeyVk = (uint)n; break;
                    case "frame_color": s.FrameColor = n | unchecked((int)0xFF000000); break;
                    case "frame_opacity": s.FrameOpacity = n; break;
                    case "frame_thickness": s.FrameThickness = n; break;
                    case "enable_frame": if (n == 0 || n == 1) s.EnableFrame = n == 1; break;
                    case "show_in_menu": if (n == 0 || n == 1) s.ShowInMenu = n == 1; break;
                    case "accent_color": if (n == 0 || n == 1) s.AccentColor = n == 1; break;
                    case "round_corners": if (n == 0 || n == 1) s.RoundCorners = n == 1; break;
                }
            }
            if (!ValidHotkey(s.HotkeyMod, s.HotkeyVk))
            {
                s.HotkeyMod = Native.MOD_CONTROL | Native.MOD_ALT;
                s.HotkeyVk = (uint)Keys.Q;
            }
            s.FrameOpacity = Math.Max(0, Math.Min(100, s.FrameOpacity));
            s.FrameThickness = Math.Max(1, Math.Min(20, s.FrameThickness));
        }
        catch { s = new Settings(); }
        return s;
    }

    public static bool ValidHotkey(uint mod, uint vk)
    {
        Keys key = (Keys)vk;
        if (key == Keys.F12 || key == Keys.LWin || key == Keys.RWin ||
            key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu ||
            (key >= Keys.LShiftKey && key <= Keys.RMenu)) return false;
        return mod == 0 ? key >= Keys.F1 && key <= Keys.F24 : mod <= 7 && vk >= 8 && vk < 255;
    }

    public void Save(string path)
    {
        if (path == null) path = ConfigPath;
        try
        {
            File.WriteAllLines(path, new string[] {
                "hotkey_mod=" + HotkeyMod,
                "hotkey_vk=" + HotkeyVk,
                "enable_frame=" + (EnableFrame ? "1" : "0"),
                "show_in_menu=" + (ShowInMenu ? "1" : "0"),
                "accent_color=" + (AccentColor ? "1" : "0"),
                "frame_color=" + FrameColor,
                "frame_opacity=" + FrameOpacity,
                "frame_thickness=" + FrameThickness,
                "round_corners=" + (RoundCorners ? "1" : "0"),
            });
        }
        catch (Exception e) { MessageBox.Show("设置保存失败：" + e.Message, "wintop"); }
    }

    public string HotkeyText()
    {
        var sb = new StringBuilder();
        if ((HotkeyMod & Native.MOD_CONTROL) != 0) sb.Append("Ctrl+");
        if ((HotkeyMod & Native.MOD_ALT) != 0) sb.Append("Alt+");
        if ((HotkeyMod & Native.MOD_SHIFT) != 0) sb.Append("Shift+");
        sb.Append(new KeysConverter().ConvertToString((Keys)HotkeyVk));
        return sb.ToString();
    }

    // "Windows default" = 系统强调色（跟 PowerToys 一样取 DWM 的配色主色）
    public int EffectiveColor()
    {
        if (!AccentColor) return FrameColor;
        uint argb;
        bool opaque;
        if (Native.DwmGetColorizationColor(out argb, out opaque) != 0) return unchecked((int)0xFF0078D7);
        return unchecked((int)(argb | 0xFF000000));
    }
}

// 系统菜单里的"总在最前面"：把菜单项插进目标窗口的 system menu，点击靠 EVENT_OBJECT_INVOKED 捕获。
static class SystemMenu
{
    public const uint ToggleId = 0xEFE0;
    const uint TAG = 0x414F5450, MF_BYCOMMAND = 0, SC_CLOSE = 0xF060;
    const uint MIIM_STATE = 0x1, MIIM_ID = 0x2, MIIM_DATA = 0x20, MIIM_STRING = 0x40;
    const uint MFS_CHECKED = 0x8;
    const string TEXT = "总在最前面";
    static readonly HashSet<IntPtr> installed = new HashSet<IntPtr>();

    static bool Exists(IntPtr menu) { return Native.GetMenuState(menu, ToggleId, MF_BYCOMMAND) != 0xFFFFFFFF; }

    static bool IsOurs(IntPtr menu)
    {
        var mii = new Native.MENUITEMINFO();
        mii.cbSize = (uint)Marshal.SizeOf(typeof(Native.MENUITEMINFO));
        mii.fMask = MIIM_DATA;
        return Native.GetMenuItemInfo(menu, ToggleId, false, ref mii) && mii.dwItemData == (IntPtr)TAG;
    }

    public static bool Present(IntPtr hwnd)
    {
        IntPtr menu = Native.GetSystemMenu(hwnd, false);
        return menu != IntPtr.Zero && Exists(menu) && IsOurs(menu);
    }

    // 只访问本次运行插入或接管过的菜单，避免为其他进程创建系统菜单。
    public static void RemoveEverywhere()
    {
        foreach (IntPtr h in installed) Update(h, false, false);
        installed.Clear();
    }

    public static void Update(IntPtr hwnd, bool show, bool pinned)
    {
        if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return;
        IntPtr menu = Native.GetSystemMenu(hwnd, false);
        if (menu == IntPtr.Zero) return;

        bool exists = Exists(menu);
        if (!show)
        {
            if (exists && IsOurs(menu)) Native.RemoveMenu(menu, ToggleId, MF_BYCOMMAND);
            return;
        }

        var mii = new Native.MENUITEMINFO();
        mii.cbSize = (uint)Marshal.SizeOf(typeof(Native.MENUITEMINFO));
        mii.fMask = MIIM_ID | MIIM_STATE | MIIM_STRING | MIIM_DATA;
        mii.wID = ToggleId;
        mii.fState = pinned ? MFS_CHECKED : 0;
        mii.dwTypeData = TEXT;
        mii.cch = (uint)TEXT.Length;
        mii.dwItemData = (IntPtr)TAG;

        if (!exists)
        {
            if (!Native.InsertMenuItem(menu, SC_CLOSE, false, ref mii)) return;
        }
        else
        {
            if (!IsOurs(menu)) return;
            mii.fMask = MIIM_STATE | MIIM_STRING;
            Native.SetMenuItemInfo(menu, ToggleId, false, ref mii);
        }
        if (installed.Add(hwnd) && installed.Count % 128 == 0)
            installed.RemoveWhere(delegate(IntPtr h) { return !Native.IsWindow(h); });
    }
}

// 所有边框在同一 UI 线程绘制。UpdateLayeredWindow 复制像素后即可复用这块内存。
sealed class FrameBuffer : IDisposable
{
    IntPtr dc, dib, old, bits;
    int width, height, lastUse;

    public void ReleaseIfIdle()
    {
        if (dc != IntPtr.Zero && unchecked(Environment.TickCount - lastUse) >= 1000) Dispose();
    }

    public void Dispose()
    {
        if (old != IntPtr.Zero) Native.SelectObject(dc, old);
        if (dib != IntPtr.Zero) Native.DeleteObject(dib);
        if (dc != IntPtr.Zero) Native.DeleteDC(dc);
        old = dib = dc = bits = IntPtr.Zero;
        width = height = 0;
    }

    bool Reserve(int w, int h)
    {
        lastUse = Environment.TickCount;
        if (width >= w && height >= h) return true;
        Dispose();
        // 按 128 像素扩容，限制异常窗口申请的内存。
        if (w > 32768 || h > 32768) return false;
        int cw = (w + 127) & ~127, ch = (h + 127) & ~127;
        if ((long)cw * ch * 4 > 160L * 1024 * 1024) return false;
        var bmi = new Native.BITMAPINFOHEADER {
            biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER)),
            biWidth = cw, biHeight = -ch, biPlanes = 1, biBitCount = 32
        };
        dc = Native.CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        dib = Native.CreateDIBSection(dc, ref bmi, 0, out bits, IntPtr.Zero, 0);
        if (dib != IntPtr.Zero && bits != IntPtr.Zero) old = Native.SelectObject(dc, dib);
        if (old == IntPtr.Zero) { Dispose(); return false; }
        width = cw;
        height = ch;
        return true;
    }

    public bool Paint(IntPtr hwnd, Native.RECT rect, int thickness, int radius, int argb, int opacity)
    {
        int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
        if (!Reserve(w, h)) return false;
        try
        {
            using (var bmp = new Bitmap(w, h, width * 4, PixelFormat.Format32bppPArgb, bits))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                DrawRing(g, w, h, thickness, radius, argb, opacity);
            }
            var dst = new Native.POINT { x = rect.Left, y = rect.Top };
            var src = new Native.POINT();
            var sz = new Native.SIZE { cx = w, cy = h };
            var blend = new Native.BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
            return Native.UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dst, ref sz, dc, ref src, 0, ref blend, Native.ULW_ALPHA);
        }
        catch (ExternalException) { Dispose(); return false; }
        catch (OutOfMemoryException) { Dispose(); return false; }
    }

    public static void DrawRing(Graphics g, int w, int h, int t, int radius, int argb, int opacity)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = new GraphicsPath(FillMode.Alternate))
        using (var brush = new SolidBrush(Color.FromArgb(opacity * 255 / 100, Color.FromArgb(argb))))
        {
            AddRect(path, 0, 0, w, h, radius > 0 ? radius + t : 0);
            AddRect(path, t, t, w - 2 * t, h - 2 * t, radius);
            g.FillPath(brush, path);
        }
    }

    static void AddRect(GraphicsPath p, float x, float y, float w, float h, float r)
    {
        if (w <= 0 || h <= 0) return;
        p.StartFigure();
        if (r <= 0) { p.AddRectangle(new RectangleF(x, y, w, h)); return; }
        float d = Math.Min(r * 2, Math.Min(w, h));
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
    }
}

sealed class BorderWindow
{
    IntPtr hwnd;
    int lastX, lastY, lastW = -1, lastH = -1, lastThickness, lastColor, lastOpacity, lastRadius;
    bool shown;

    public bool Create()
    {
        hwnd = Native.CreateWindowEx(
            Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST,
            "STATIC", null, Native.WS_POPUP | Native.WS_DISABLED,
            0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return hwnd != IntPtr.Zero;
    }


    public IntPtr Handle { get { return hwnd; } }

    public void Destroy()
    {
        if (hwnd != IntPtr.Zero) { Native.DestroyWindow(hwnd); hwnd = IntPtr.Zero; shown = false; }
    }

    public void Hide()
    {
        if (shown) { Native.ShowWindow(hwnd, 0); shown = false; }
    }

    public void Apply(IntPtr target, Settings s, FrameBuffer buffer)
    {
        if (hwnd == IntPtr.Zero) return;
        int cloaked;
        if (Native.IsIconic(target) || Native.IsZoomed(target) || !Native.IsWindowVisible(target) ||
            s.FrameOpacity == 0 || !Topmost.Is(target) ||
            (Native.DwmGetWindowAttribute(target, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0))
        {
            Hide();
            return;
        }
        int t = s.FrameThickness;
        Native.RECT r;
        if (!FrameRect(target, t, out r)) { Hide(); return; }
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        if (w <= 2 * t || h <= 2 * t) { Hide(); return; }

        int color = s.EffectiveColor();
        int radius = s.RoundCorners ? CornerRadius(target) : 0;
        bool repaint = w != lastW || h != lastH || t != lastThickness ||
                       color != lastColor || s.FrameOpacity != lastOpacity || radius != lastRadius;
        if (repaint)
        {
            if (!buffer.Paint(hwnd, r, t, radius, color, s.FrameOpacity)) { Hide(); return; }
            lastW = w; lastH = h; lastThickness = t; lastColor = color;
            lastOpacity = s.FrameOpacity; lastRadius = radius;
        }
        // 重绘已同步位置，只在平移、首次显示或层级变化时额外调用 SetWindowPos。
        if (!shown || (!repaint && (lastX != r.Left || lastY != r.Top)) ||
            Native.GetWindow(hwnd, Native.GW_HWNDPREV) != target)
        {
            if (!Native.SetWindowPos(hwnd, target, r.Left, r.Top, w, h,
                Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW)) { Hide(); return; }
        }
        shown = true;
        lastX = r.Left; lastY = r.Top;
    }

    static bool FrameRect(IntPtr hwnd, int thickness, out Native.RECT rect)
    {
        if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf(typeof(Native.RECT))) != 0
            && !Native.GetWindowRect(hwnd, out rect)) return false;
        rect.Left -= thickness;
        rect.Top -= thickness;
        rect.Right += thickness;
        rect.Bottom += thickness;
        return true;
    }

    // Win11 的窗口圆角半径：ROUND=8、ROUNDSMALL=4、DEFAULT=8，其它（Win10/不要圆角）=0
    int CornerRadius(IntPtr target)
    {
        int pref;
        if (Native.DwmGetWindowAttribute(target, Native.DWMWA_WINDOW_CORNER_PREFERENCE, out pref, 4) != 0) return 0;
        int radius = pref == 3 ? 4 : (pref == 0 || pref == 2 ? 8 : 0);
        return (int)Math.Round(radius * Native.GetDpiForWindow(hwnd) / 96.0);
    }
}

sealed class HotkeyWindow : NativeWindow
{
    const int ID = 1;
    readonly App app;

    public HotkeyWindow(App app) { this.app = app; CreateHandle(new CreateParams()); }

    public bool Register(uint mod, uint vk)
    {
        Native.UnregisterHotKey(Handle, ID);
        return Native.RegisterHotKey(Handle, ID, mod | Native.MOD_NOREPEAT, vk);
    }

    public void Unregister() { Native.UnregisterHotKey(Handle, ID); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY && m.WParam == (IntPtr)ID) app.ToggleForeground();
        else if (Program.WM_EXIT != 0 && m.Msg == (int)Program.WM_EXIT && m.WParam.ToInt64() == System.Diagnostics.Process.GetCurrentProcess().Id) { app.Stop(); return; }
        else if (m.Msg == (int)Program.WM_SHOW_SETTINGS) app.ShowSettings();   // 第二次双击 exe
        base.WndProc(ref m);
    }
}

sealed class Pinned
{
    public IntPtr Hwnd;
    public uint ProcessId, ThreadId;
    public bool WasTopmost, Dirty;
    public BorderWindow Border;

    public bool IsCurrent()
    {
        uint pid;
        return Native.GetWindowThreadProcessId(Hwnd, out pid) == ThreadId && pid == ProcessId;
    }

    public void RemoveBorder()
    {
        if (Border != null) { Border.Destroy(); Border = null; }
        Dirty = false;
    }

    public string Title()
    {
        var text = new StringBuilder(128);
        if (IsCurrent()) Native.GetWindowText(Hwnd, text, text.Capacity);
        string title = text.ToString().Trim();
        if (title.Length == 0) title = "无标题窗口 (PID " + ProcessId + ")";
        if (title.Length > 48) title = title.Substring(0, 47) + "…";
        return title.Replace("&", "&&");
    }
}

sealed class PinManager : IDisposable
{
    readonly Settings settings;
    readonly Dictionary<IntPtr, Pinned> pins = new Dictionary<IntPtr, Pinned>();
    readonly FrameBuffer buffer = new FrameBuffer();
    readonly Native.WinEventDelegate callback;
    readonly List<IntPtr> hooks = new List<IntPtr>();
    readonly System.Windows.Forms.Timer check = new System.Windows.Forms.Timer { Interval = 500 };
    readonly System.Windows.Forms.Timer redraw = new System.Windows.Forms.Timer { Interval = 16 };

    public PinManager(Settings settings)
    {
        this.settings = settings;
        callback = OnWinEvent;
        check.Tick += delegate {
            foreach (Pinned p in Snapshot()) Refresh(p);
            buffer.ReleaseIfIdle();
        };
        redraw.Tick += delegate {
            redraw.Stop();
            foreach (Pinned p in Snapshot()) if (p.Dirty) Refresh(p);
        };
    }

    public List<Pinned> Snapshot() { return new List<Pinned>(pins.Values); }
    public bool Contains(IntPtr h) { return pins.ContainsKey(h); }

    public bool Toggle(IntPtr h)
    {
        Pinned p;
        if (pins.TryGetValue(h, out p)) return Unpin(p);
        if (!Topmost.CanPin(h)) return true;
        p = new Pinned { Hwnd = h };
        p.ThreadId = Native.GetWindowThreadProcessId(h, out p.ProcessId);
        if (p.ThreadId == 0) return false;
        p.WasTopmost = Topmost.Is(h);
        if (!p.WasTopmost && !Topmost.Set(h, true)) return false;
        pins.Add(h, p);
        if (pins.Count == 1) { UpdateHooks(); check.Start(); }
        Refresh(p);
        if (settings.ShowInMenu && p.IsCurrent()) SystemMenu.Update(h, true, true);
        return true;
    }

    public bool Unpin(Pinned p)
    {
        Pinned current;
        if (!pins.TryGetValue(p.Hwnd, out current) || current != p) return true;
        if (p.IsCurrent())
        {
            if (Topmost.Is(p.Hwnd) != p.WasTopmost && !Topmost.Set(p.Hwnd, p.WasTopmost))
                return false;
            if (settings.ShowInMenu) SystemMenu.Update(p.Hwnd, true, false);
        }
        Drop(p);
        return true;
    }

    public bool UnpinAll()
    {
        bool ok = true;
        foreach (Pinned p in Snapshot()) if (!Unpin(p)) ok = false;
        return ok;
    }

    void Drop(Pinned p)
    {
        pins.Remove(p.Hwnd);
        p.RemoveBorder();
        if (pins.Count == 0)
        {
            redraw.Stop();
            check.Stop();
            UpdateHooks();
            buffer.Dispose();
        }
    }

    void Hook(uint first, uint last)
    {
        IntPtr hook = Native.SetWinEventHook(first, last, IntPtr.Zero, callback, 0, 0,
            Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
        if (hook != IntPtr.Zero) hooks.Add(hook);
    }

    void UpdateHooks()
    {
        foreach (IntPtr hook in hooks) Native.UnhookWinEvent(hook);
        hooks.Clear();
        if (pins.Count == 0) return;
        Hook(Native.EVENT_OBJECT_DESTROY, Native.EVENT_OBJECT_DESTROY);
        Hook(Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND);
        if (!settings.EnableFrame) return;
        Hook(Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_LOCATIONCHANGE);
        Hook(Native.EVENT_SYSTEM_MOVESIZEEND, Native.EVENT_SYSTEM_MOVESIZEEND);
    }

    void OnWinEvent(IntPtr hook, uint evt, IntPtr h, int obj, int child, uint thread, uint time)
    {
        Pinned p;
        if (!pins.TryGetValue(h, out p)) return;
        if ((evt == Native.EVENT_OBJECT_DESTROY || evt == Native.EVENT_OBJECT_LOCATIONCHANGE) &&
            (obj != Native.OBJID_WINDOW || child != Native.CHILDID_SELF)) return;
        switch (evt)
        {
            case Native.EVENT_OBJECT_DESTROY:
                Drop(p);
                break;
            case Native.EVENT_OBJECT_LOCATIONCHANGE:
                p.Dirty = true;
                if (!redraw.Enabled) redraw.Start();
                break;
            case Native.EVENT_SYSTEM_MINIMIZESTART:
                p.Dirty = false;
                if (p.Border != null) p.Border.Hide();
                break;
            case Native.EVENT_SYSTEM_MINIMIZEEND:
            case Native.EVENT_SYSTEM_MOVESIZEEND:
                Refresh(p);
                break;
        }
    }

    void Refresh(Pinned p)
    {
        p.Dirty = false;
        if (!p.IsCurrent()) { Drop(p); return; }
        IntPtr h = p.Hwnd;
        if (Native.IsWindowVisible(h) && !Native.IsIconic(h) && !Topmost.Is(h)) Topmost.Set(h, true);
        if (!settings.EnableFrame) { p.RemoveBorder(); return; }
        if (p.Border == null)
        {
            var border = new BorderWindow();
            if (!border.Create()) return;
            p.Border = border;
        }
        p.Border.Apply(h, settings, buffer);
    }

    public void RefreshFrames(bool enabledChanged)
    {
        if (enabledChanged)
        {
            redraw.Stop();
            UpdateHooks();
            if (!settings.EnableFrame) buffer.Dispose();
        }
        foreach (Pinned p in Snapshot()) Refresh(p);
    }

    public void Dispose()
    {
        UnpinAll();
        foreach (Pinned p in Snapshot()) Drop(p);
        redraw.Dispose();
        check.Dispose();
        buffer.Dispose();
    }
}

sealed class SettingsForm : Form
{
    readonly App app;
    readonly TextBox hk, colorBox;
    readonly ComboBox colorMode;
    readonly Button pickButton;
    readonly Panel preview = new Panel();
    readonly NumericUpDown opacityBox, thicknessBox;

    public SettingsForm(App app)
    {
        this.app = app;
        Settings s = app.Settings;

        Text = "wintop 设置";
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(380, 398);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;   // 不然会被置顶窗口盖住
        if (app.Icon != null) Icon = app.Icon;

        Controls.Add(Lbl("置顶/取消置顶", 16, 20));
        hk = new TextBox { Left = 148, Top = 16, Width = 196, ReadOnly = true, TabStop = false, Text = s.HotkeyText(), TextAlign = HorizontalAlignment.Center };
        hk.KeyDown += OnHotkeyKey;
        hk.Enter += delegate { app.SuspendHotkey(); hk.Text = "按下组合键…"; hk.ForeColor = SystemColors.GrayText; };
        hk.Leave += delegate { hk.Text = app.Settings.HotkeyText(); hk.ForeColor = SystemColors.WindowText; app.ResumeHotkey(); };
        Controls.Add(hk);

        var frame = new CheckBox { Left = 148, Top = 54, Width = 196, Text = "显示置顶边框", Checked = s.EnableFrame };
        frame.CheckedChanged += delegate { app.SetFrameEnabled(((CheckBox)frame).Checked); };
        Controls.Add(frame);

        Controls.Add(Lbl("颜色模式", 16, 90));
        colorMode = new ComboBox { Left = 148, Top = 86, Width = 196, DropDownStyle = ComboBoxStyle.DropDownList };
        colorMode.Items.Add("Windows 默认（系统强调色）");
        colorMode.Items.Add("自定义颜色");
        colorMode.SelectedIndex = s.AccentColor ? 0 : 1;
        colorMode.SelectedIndexChanged += OnColorMode;
        Controls.Add(colorMode);

        Controls.Add(Lbl("颜色", 16, 124));
        colorBox = new TextBox { Left = 148, Top = 120, Width = 120, TextAlign = HorizontalAlignment.Center };
        colorBox.KeyDown += OnColorKey;
        colorBox.Leave += delegate { ApplyHex(); };
        Controls.Add(colorBox);

        pickButton = new Button { Left = 274, Top = 119, Width = 70, Height = 24, Text = "取色…" };
        pickButton.Click += OnPickColor;
        Controls.Add(pickButton);
        SyncColorControls();

        Controls.Add(Lbl("不透明度", 16, 158));
        opacityBox = new NumericUpDown { Left = 148, Top = 154, Width = 80, Minimum = 0, Maximum = 100, Value = s.FrameOpacity };
        opacityBox.ValueChanged += delegate { app.SetFrameOptions(null, null, (int)opacityBox.Value, null, null); };
        Controls.Add(opacityBox);
        Controls.Add(new Label { Left = 234, Top = 158, AutoSize = true, Text = "%" });

        Controls.Add(Lbl("粗细", 16, 192));
        thicknessBox = new NumericUpDown { Left = 148, Top = 188, Width = 80, Minimum = 1, Maximum = 20, Value = s.FrameThickness };
        thicknessBox.ValueChanged += delegate { app.SetFrameOptions(null, null, null, (int)thicknessBox.Value, null); };
        Controls.Add(thicknessBox);
        Controls.Add(new Label { Left = 234, Top = 192, AutoSize = true, Text = "px" });

        var round = new CheckBox { Left = 148, Top = 222, Width = 196, Text = "启用圆角", Checked = s.RoundCorners };
        round.CheckedChanged += delegate { app.SetFrameOptions(null, null, null, null, ((CheckBox)round).Checked); };
        Controls.Add(round);

        var inMenu = new CheckBox { Left = 148, Top = 252, Width = 196, Text = "标题栏菜单显示“总在最前面”", Checked = s.ShowInMenu };
        inMenu.CheckedChanged += delegate { app.SetShowInMenu(((CheckBox)inMenu).Checked); };
        Controls.Add(inMenu);

        var auto = new CheckBox { Left = 148, Top = 282, Width = 196, Text = "开机自启", Checked = app.IsAutostart };
        bool reverting = false;
        auto.CheckedChanged += delegate {
            if (reverting || app.SetAutostart(auto.Checked)) return;
            reverting = true;
            auto.Checked = app.IsAutostart;
            reverting = false;
        };
        Controls.Add(auto);

        preview.SetBounds(16, 320, 344, 62);
        preview.BackColor = SystemColors.Window;
        preview.Paint += delegate(object sender, PaintEventArgs e) {
            int w = preview.ClientSize.Width, h = preview.ClientSize.Height;
            if (s.EnableFrame)
                FrameBuffer.DrawRing(e.Graphics, w, h, Math.Min(h / 3, s.FrameThickness),
                    s.RoundCorners ? (int)(8 * e.Graphics.DpiX / 96) : 0, s.EffectiveColor(), s.FrameOpacity);
            TextRenderer.DrawText(e.Graphics, s.EnableFrame ? "边框预览" : "边框已关闭", Font,
                preview.ClientRectangle, SystemColors.WindowText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
        Controls.Add(preview);
        ResumeLayout(true);
        Deactivate += delegate { app.ResumeHotkey(); };   // 切走时不管焦点在不在快捷键框，都把热键恢复
    }

    public void RefreshPreview() { preview.Invalidate(); }

    static Label Lbl(string text, int x, int y) { return new Label { Left = x, Top = y, AutoSize = true, Text = text }; }

    // 打开时不抢焦点：直接显示当前快捷键；点进框里才进入"按下组合键…"状态
    protected override void OnShown(EventArgs e) { base.OnShown(e); hk.Text = app.Settings.HotkeyText(); }
    protected override void OnFormClosing(FormClosingEventArgs e) { base.OnFormClosing(e); app.ResumeHotkey(); }

    void OnHotkeyKey(object sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu
            || e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin) return;

        uint mod = 0;
        if ((e.Modifiers & Keys.Control) != 0) mod |= Native.MOD_CONTROL;
        if ((e.Modifiers & Keys.Alt) != 0) mod |= Native.MOD_ALT;
        if ((e.Modifiers & Keys.Shift) != 0) mod |= Native.MOD_SHIFT;
        // 不带修饰键时只接受功能键这类非输入键，避免把普通打字键抢成全局热键
        if (!Settings.ValidHotkey(mod, (uint)e.KeyCode)) return;

        app.SetHotkey(mod, (uint)e.KeyCode);
        hk.Text = app.Settings.HotkeyText();
        hk.ForeColor = SystemColors.WindowText;
    }

    void OnColorMode(object sender, EventArgs e)
    {
        if (app.Settings.AccentColor != (colorMode.SelectedIndex == 0))
            app.SetFrameOptions(colorMode.SelectedIndex == 0, null, null, null, null);
        SyncColorControls();
    }

    void OnColorKey(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ApplyHex(); }
        else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; SyncColorControls(); }
    }

    // 直接输入/粘贴 #RRGGBB 就生效；格式不对就还原成当前颜色
    void ApplyHex()
    {
        int argb;
        if (colorBox.Modified && TryParseHex(colorBox.Text, out argb))
        {
            app.SetFrameOptions(false, argb, null, null, null);
        }
        SyncColorControls();
    }

    void OnPickColor(object sender, EventArgs e)
    {
        using (var d = new ColorDialog { Color = Color.FromArgb(app.Settings.FrameColor), FullOpen = true })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            app.SetFrameOptions(false, d.Color.ToArgb(), null, null, null);
            SyncColorControls();
        }
    }

    void SyncColorControls()
    {
        Settings s = app.Settings;
        colorMode.SelectedIndex = s.AccentColor ? 0 : 1;
        Color c = Color.FromArgb(s.EffectiveColor());
        colorBox.Text = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        colorBox.BackColor = c;
        colorBox.ForeColor = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 140 ? Color.Black : Color.White;

        colorBox.Modified = false;
    }

    static bool TryParseHex(string text, out int argb)
    {
        argb = 0;
        if (text == null) return false;
        string s = text.Trim().TrimStart('#').Trim();
        if (s.Length != 6) return false;
        int v;
        if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out v)) return false;
        argb = unchecked((int)(0xFF000000u | (uint)v));
        return true;
    }
}

sealed class App : ApplicationContext
{
    const string RUN_PATH = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RUN_NAME = "wintop";
    const string TRAY_TEXT = "wintop";

    readonly NotifyIcon tray;
    readonly Icon icon;
    readonly HotkeyWindow hotkey;
    readonly PinManager pins;
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    bool stopped;
    readonly Native.WinEventDelegate winEventProc;   // 必须保住引用，否则回调会被 GC
    readonly List<IntPtr> winEventHooks = new List<IntPtr>();
    SettingsForm form;
    IntPtr lastMenuWindow;

    public Settings Settings { get; private set; }

    public Icon Icon { get { return icon; } }

    public App()
    {
        Settings = Settings.Load(null);
        icon = LoadIcon();
        hotkey = new HotkeyWindow(this);
        winEventProc = OnWinEvent;

        pins = new PinManager(Settings);
        menu.Opening += delegate { BuildMenu(); };
        tray = new NotifyIcon
        {
            Icon = icon,
            Text = TRAY_TEXT,
            ContextMenuStrip = menu,
            Visible = true,
        };
        tray.MouseClick += OnTrayClick;

        UpdateMenuHooks();

        if (!hotkey.Register(Settings.HotkeyMod, Settings.HotkeyVk))
            tray.ShowBalloonTip(6000, "wintop", "热键 " + Settings.HotkeyText() + " 注册失败（被别的程序占用），去托盘设置里换一个。", ToolTipIcon.Warning);
    }

    // 托盘/标题栏用 app.ico（16~64 是 BMP 条目，System.Drawing.Icon 能直接读）；没有就退回 exe 自带图标
    static Icon LoadIcon()
    {
        try
        {
            string path = Path.Combine(Application.StartupPath, "app.ico");
            if (File.Exists(path)) return new Icon(path, SystemInformation.SmallIconSize);
        }
        catch { }
        try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        catch { return SystemIcons.Application; }
    }

    void BuildMenu()
    {
        while (menu.Items.Count > 0) menu.Items[0].Dispose();
        List<Pinned> windows = pins.Snapshot();
        menu.Items.Add(new ToolStripMenuItem("当前置顶窗口 (" + windows.Count + ")") { Enabled = false });
        foreach (Pinned p in windows)
        {
            Pinned target = p;
            var item = new ToolStripMenuItem(p.Title()) { Checked = true };
            item.ToolTipText = p.WasTopmost ? "解除管理，保留原有置顶" : "取消置顶";
            item.Click += delegate { if (!pins.Unpin(target)) NotifyFailure(); };
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("取消全部置顶", null, delegate { if (!pins.UnpinAll()) NotifyFailure(); }).Enabled = windows.Count > 0;
        menu.Items.Add("设置…", null, OnSettings);
        menu.Items.Add("退出", null, delegate { Stop(); });
    }

    void UpdateMenuHooks()
    {
        foreach (IntPtr hook in winEventHooks) Native.UnhookWinEvent(hook);
        winEventHooks.Clear();
        lastMenuWindow = IntPtr.Zero;
        if (!Settings.ShowInMenu || stopped) return;
        foreach (uint e in new uint[] { Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_MENUPOPUPSTART,
            Native.EVENT_SYSTEM_MENUPOPUPEND, Native.EVENT_OBJECT_INVOKED })
        {
            IntPtr hook = Native.SetWinEventHook(e, e, IntPtr.Zero, winEventProc, 0, 0,
                Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
            if (hook != IntPtr.Zero) winEventHooks.Add(hook);
        }
        IntPtr h = Native.GetForegroundWindow();
        if (Topmost.CanPin(h)) SystemMenu.Update(h, true, pins.Contains(h));
    }

    void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (!Settings.ShowInMenu || stopped) return;
        switch (evt)
        {
            case Native.EVENT_SYSTEM_FOREGROUND:
            case Native.EVENT_SYSTEM_MENUPOPUPSTART:
                if (!Topmost.CanPin(hwnd)) return;
                SystemMenu.Update(hwnd, true, pins.Contains(hwnd));
                if (evt == Native.EVENT_SYSTEM_MENUPOPUPSTART && SystemMenu.Present(hwnd)) lastMenuWindow = hwnd;
                break;
            case Native.EVENT_SYSTEM_MENUPOPUPEND:
                if (hwnd == lastMenuWindow) lastMenuWindow = IntPtr.Zero;
                break;
            case Native.EVENT_OBJECT_INVOKED:
                if (idChild != (int)SystemMenu.ToggleId) return;
                IntPtr target = hwnd;
                if (target == IntPtr.Zero || !SystemMenu.Present(target)) target = lastMenuWindow;
                if (target == IntPtr.Zero && idObject == Native.OBJID_SYSMENU) target = Native.GetForegroundWindow();
                if (target != IntPtr.Zero && SystemMenu.Present(target) && !pins.Toggle(target)) NotifyFailure();
                break;
        }
    }

    void NotifyFailure()
    {
        tray.ShowBalloonTip(6000, "wintop", "无法更改置顶状态，请检查窗口是否已关闭或以管理员权限运行。", ToolTipIcon.Warning);
    }

    public void ToggleForeground()
    {
        if (!stopped && !pins.Toggle(Native.GetForegroundWindow())) NotifyFailure();
    }

    // ---- 设置项 ----
    public void SetFrameEnabled(bool on)
    {
        Settings.EnableFrame = on;
        Settings.Save(null);
        pins.RefreshFrames(true);
        UpdatePreview();
    }

    void UpdatePreview()
    {
        if (form != null && !form.IsDisposed) form.RefreshPreview();
    }

    public void SetFrameOptions(bool? accent, int? color, int? opacity, int? thickness, bool? round)
    {
        if (accent.HasValue) Settings.AccentColor = accent.Value;
        if (color.HasValue) Settings.FrameColor = color.Value;
        if (opacity.HasValue) Settings.FrameOpacity = Math.Max(0, Math.Min(100, opacity.Value));
        if (thickness.HasValue) Settings.FrameThickness = Math.Max(1, Math.Min(20, thickness.Value));
        if (round.HasValue) Settings.RoundCorners = round.Value;
        Settings.Save(null);
        pins.RefreshFrames(false);
        UpdatePreview();
    }

    public void SetHotkey(uint mod, uint vk)
    {
        uint oldMod = Settings.HotkeyMod, oldVk = Settings.HotkeyVk;
        if (!hotkey.Register(mod, vk))
        {
            hotkey.Register(oldMod, oldVk);
            MessageBox.Show("这个快捷键被占用了，换一个。", "wintop");
            return;
        }
        Settings.HotkeyMod = mod;
        Settings.HotkeyVk = vk;
        Settings.Save(null);
    }

    public void SuspendHotkey() { hotkey.Unregister(); }

    public void ResumeHotkey()
    {
        if (!hotkey.Register(Settings.HotkeyMod, Settings.HotkeyVk))
            tray.ShowBalloonTip(6000, "wintop", "热键 " + Settings.HotkeyText() + " 注册失败（被别的程序占用）。", ToolTipIcon.Warning);
    }

    public void SetShowInMenu(bool on)
    {
        Settings.ShowInMenu = on;
        Settings.Save(null);
        UpdateMenuHooks();
        if (on) foreach (Pinned p in pins.Snapshot()) if (p.IsCurrent()) SystemMenu.Update(p.Hwnd, true, true);
        if (!on) SystemMenu.RemoveEverywhere();   // 已经插进别的窗口菜单里的也一并清掉
    }

    public bool IsAutostart
    {
        get
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RUN_PATH))
                    return key != null && string.Equals(key.GetValue(RUN_NAME) as string,
                        "\"" + Application.ExecutablePath + "\"", StringComparison.OrdinalIgnoreCase);
            }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }
    }

    public bool SetAutostart(bool on)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RUN_PATH))
            {
                if (on) key.SetValue(RUN_NAME, "\"" + Application.ExecutablePath + "\"");
                else key.DeleteValue(RUN_NAME, false);
            }
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法更改开机自启设置：" + ex.Message, "wintop");
            return false;
        }
    }

    void OnSettings(object sender, EventArgs e) { ShowSettings(); }

    void OnTrayClick(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowSettings(); }

    public void ShowSettings()
    {
        if (form == null || form.IsDisposed) form = new SettingsForm(this);
        form.Show();
        form.Activate();
    }

    public void Stop()
    {
        if (stopped) return;
        stopped = true;
        UpdateMenuHooks();
        if (form != null) { form.Dispose(); form = null; }
        hotkey.Unregister();
        hotkey.DestroyHandle();
        pins.Dispose();
        if (Settings.ShowInMenu) SystemMenu.RemoveEverywhere();
        tray.Visible = false;
        tray.Dispose();
        menu.Dispose();
        if (icon != null && icon != SystemIcons.Application) icon.Dispose();
        ExitThread();
    }
}

static class Program
{
    public static readonly uint WM_EXIT = Native.RegisterWindowMessage("wintop-request-exit");
    public static readonly uint WM_SHOW_SETTINGS = Native.RegisterWindowMessage("wintop-show-settings");

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--self-test") return SelfTest();

        bool created;
        using (var mutex = new Mutex(true, @"Local\wintop-9A4E2C61", out created))
        {
            if (!created)   // 已经在跑：让那个实例把设置窗口弹出来
            {
                Native.PostMessage(Native.HWND_BROADCAST, WM_SHOW_SETTINGS, IntPtr.Zero, IntPtr.Zero);
                return 0;
            }
            Application.EnableVisualStyles();
            var app = new App();
            if (args.Length == 1 && args[0] == "--settings") app.ShowSettings();   // 快捷方式直接开设置
            try { Application.Run(app); }
            finally { app.Stop(); }
        }
        return 0;
    }

    // 自检：置顶能开关、设置能存能读、边框窗口能画在正确的位置、系统菜单项能插进去。
    // 2~4 置顶失败，5 设置读写失败，6~7 边框创建或位置错误，8 菜单插入失败，9 边框不可见，10 配置容错失败。
    static int SelfTest()
    {
        using (var f = new Form
        {
            Text = "wintop self-test",
            StartPosition = FormStartPosition.Manual,
            Location = new Point(300, 200),
            Size = new Size(400, 300),
        })
        {
            f.Show();
            if (!Native.IsWindowVisible(f.Handle)) Native.ShowWindow(f.Handle, 5);

            bool before = Topmost.Is(f.Handle);
            Topmost.Set(f.Handle, true);
            bool on = Topmost.Is(f.Handle);
            Topmost.Set(f.Handle, false);
            bool off = Topmost.Is(f.Handle);
            if (before) return 2;
            if (!on) return 3;
            if (off) return 4;

            var s = new Settings();
            var border = new BorderWindow();
            if (!border.Create()) return 6;
            Topmost.Set(f.Handle, true);
            using (var buffer = new FrameBuffer()) border.Apply(f.Handle, s, buffer);
            if (!Native.IsWindowVisible(border.Handle)) return 9;

            Native.RECT frame;
            if (Native.DwmGetWindowAttribute(f.Handle, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out frame, Marshal.SizeOf(typeof(Native.RECT))) != 0)
                Native.GetWindowRect(f.Handle, out frame);
            Native.RECT br;
            Native.GetWindowRect(border.Handle, out br);
            int t = s.FrameThickness;
            bool placed = Math.Abs(br.Left - (frame.Left - t)) <= 2 && Math.Abs(br.Top - (frame.Top - t)) <= 2
                          && Math.Abs(br.Right - (frame.Right + t)) <= 2 && Math.Abs(br.Bottom - (frame.Bottom + t)) <= 2;
            border.Destroy();

            SystemMenu.Update(f.Handle, true, true);
            bool menuOk = SystemMenu.Present(f.Handle);
            Native.RemoveMenu(Native.GetSystemMenu(f.Handle, false), SystemMenu.ToggleId, 0);

            f.Hide();
            if (!placed) return 7;
            if (!menuOk) return 8;
        }

        string tmp = Path.GetTempFileName();
        try
        {
            var a = new Settings { HotkeyMod = Native.MOD_ALT, HotkeyVk = (uint)Keys.F9, FrameOpacity = 55, FrameThickness = 6, FrameColor = unchecked((int)0xFF112233), RoundCorners = false };
            a.Save(tmp);
            Settings b = Settings.Load(tmp);
            if (b.HotkeyMod != a.HotkeyMod || b.HotkeyVk != a.HotkeyVk || b.FrameOpacity != a.FrameOpacity
                || b.FrameThickness != a.FrameThickness || b.FrameColor != a.FrameColor || b.RoundCorners != a.RoundCorners) return 5;
            a.HotkeyMod = 0;
            a.Save(tmp);
            File.AppendAllText(tmp, "frame_opacity=bad" + Environment.NewLine);
            b = Settings.Load(tmp);
            if (b.HotkeyMod != 0 || b.HotkeyVk != (uint)Keys.F9 || b.FrameThickness != 6 ||
                b.FrameOpacity != 55 || Settings.ValidHotkey(0, (uint)Keys.Oemcomma)) return 10;
        }
        finally { try { File.Delete(tmp); } catch { } }
        return 0;
    }
}
