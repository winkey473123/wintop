using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// 由 build.ps1 -Test 在独立的临时目录编译执行，测试窗口属于另一个进程。
static class Regression
{
    const int Caret = 0x8001, CloseWindow = 0x0010;
    [DllImport("user32.dll")] static extern bool CreateCaret(IntPtr h, IntPtr bmp, int w, int height);
    [DllImport("user32.dll")] static extern bool DestroyCaret();
    [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] static extern bool AreDpiAwarenessContextsEqual(IntPtr a, IntPtr b);

    sealed class Target : Form
    {
        public Target(string title, int x)
        {
            Text = title;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(x, 120, 340, 240);
            ShowInTaskbar = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Caret)
            {
                if (CreateCaret(Handle, IntPtr.Zero, 1, 12) && DestroyCaret()) Text = "caret destroyed";
                return;
            }
            base.WndProc(ref m);
        }
    }

    static void Check(bool pass, string label)
    {
        if (!pass) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    static void Pump(int ms)
    {
        var timer = Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(10); } while (timer.ElapsedMilliseconds < ms);
    }

    static T Field<T>(object obj, string name)
    {
        return (T)obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(obj);
    }

    static void Run(IntPtr h, IntPtr other)
    {
        Check(AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), (IntPtr)(-4)), "PerMonitorV2");
        Check(!Topmost.CanPin(Native.GetDesktopWindow()) && !Topmost.CanPin(Native.GetShellWindow()), "desktop excluded");
        new Settings { ShowInMenu = false, AccentColor = true, HotkeyMod = 7, HotkeyVk = (uint)Keys.F23 }.Save(null);
        var app = new App();
        var pins = Field<PinManager>(app, "pins");
        var menu = Field<ContextMenuStrip>(app, "menu");
        try
        {
            Check(pins.Toggle(h) && Topmost.Is(h) && pins.Contains(h), "pin");
            var p = pins.Snapshot()[0];
            var border = p.Border.Handle;
            Check(Native.IsWindowVisible(border) && Native.GetWindow(border, Native.GW_HWNDPREV) == h, "border below target");
            Native.PostMessage(h, Caret, IntPtr.Zero, IntPtr.Zero);
            Pump(300);
            Check(p.Title() == "caret destroyed" && pins.Contains(h) && Topmost.Is(h), "caret destroy keeps pin");
            Check(pins.Toggle(h) && !Topmost.Is(h) && !Native.IsWindow(border), "one toggle unpins");
            Topmost.Set(other, true);
            pins.Toggle(other);
            pins.Toggle(h);
            menu.Show(new Point(20, 20));
            Pump(60);
            Check(menu.Items.Count == 7 && menu.Items[1].Text != menu.Items[2].Text, "tray lists two targets");
            menu.Items[4].PerformClick();
            menu.Close();
            Check(!Topmost.Is(h) && Topmost.Is(other) && pins.Snapshot().Count == 0, "unpin all restores original states");
            pins.Toggle(h);
            menu.Show(new Point(20, 20));
            Pump(60);
            menu.Items[1].PerformClick();
            menu.Close();
            Check(!Topmost.Is(h) && !pins.Contains(h), "tray releases one window");

            pins.Toggle(h);
            border = pins.Snapshot()[0].Border.Handle;
            for (int i = 0; i < 25; i++)
                Native.SetWindowPos(h, (IntPtr)(-1), 200+i, 200+i, 440+i, 360+i, Native.SWP_NOACTIVATE);
            Pump(250);
            Native.RECT r, br;
            Native.DwmGetWindowAttribute(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(Native.RECT)));
            Native.GetWindowRect(border, out br);
            int t = app.Settings.FrameThickness;
            Check(br.Left == r.Left-t && br.Top == r.Top-t && br.Right == r.Right+t && br.Bottom == r.Bottom+t, "resize tracks final bounds");
            Native.ShowWindow(h, 3);
            Pump(650);
            Check(!Native.IsWindowVisible(border) && Topmost.Is(h), "maximize hides border");
            Native.ShowWindow(h, 9);
            Pump(650);
            Check(Native.IsWindowVisible(border), "restore shows border");
            Native.ShowWindow(h, 6);
            Pump(650);
            Check(!Native.IsWindowVisible(border) && pins.Contains(h), "minimize keeps pin");
            Native.ShowWindow(h, 9);
            Pump(650);
            app.SetFrameEnabled(false);
            Check(!Native.IsWindow(border) && Topmost.Is(h), "disable border");
            app.SetFrameEnabled(true);
            Check(Native.IsWindowVisible(pins.Snapshot()[0].Border.Handle), "re-enable border");

            app.ShowSettings();
            Pump(100);
            var form = Field<SettingsForm>(app, "form");
            var box = Field<TextBox>(form, "colorBox");
            var thickness = Field<NumericUpDown>(form, "thicknessBox");
            int saved = app.Settings.FrameColor;
            box.Focus();
            thickness.Focus();
            Check(app.Settings.AccentColor && saved == app.Settings.FrameColor, "unchanged accent survives focus loss");
            box.Focus();
            box.Text = "#112233";
            box.Modified = true;
            thickness.Focus();
            Check(!app.Settings.AccentColor && app.Settings.FrameColor == unchecked((int)0xff112233), "edited color applies");
            form.Close();
            Native.PostMessage(h, CloseWindow, IntPtr.Zero, IntPtr.Zero);
            Pump(350);
            Check(!Native.IsWindow(h) && !pins.Contains(h), "target destroy clears pin");
            Topmost.Set(other, false);
            app.Settings.ShowInMenu = true;
            pins.Toggle(other);
            Check(SystemMenu.Present(other), "system menu installed");
        }
        finally { app.Stop(); }
        Check(!Topmost.Is(other) && !SystemMenu.Present(other), "exit restores window and menu");
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        if (args.Length > 0 && args[0] == "target")
        {
            using (var first = new Target("test A", 100))
            using (var second = new Target("test B", 480))
            {
                first.Show();
                second.Show();
                Console.WriteLine(first.Handle.ToInt64() + " " + second.Handle.ToInt64());
                Console.Out.Flush();
                var timeout = Stopwatch.StartNew();
                while (!second.IsDisposed && timeout.ElapsedMilliseconds < 20000) Pump(10);
            }
            return 0;
        }
        if (File.Exists(Settings.ConfigPath)) throw new Exception("Test requires an empty directory");
        var info = new ProcessStartInfo(Application.ExecutablePath, "target") {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        };
        using (var child = Process.Start(info))
        {
            IntPtr second = IntPtr.Zero;
            try
            {
                string[] handles = child.StandardOutput.ReadLine().Split(' ');
                second = new IntPtr(long.Parse(handles[1]));
                Run(new IntPtr(long.Parse(handles[0])), second);
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine("FAIL " + e.Message + " " + e.StackTrace); return 1; }
            finally
            {
                if (second != IntPtr.Zero) Native.PostMessage(second, CloseWindow, IntPtr.Zero, IntPtr.Zero);
                child.WaitForExit(3000);
            }
        }
    }
}
