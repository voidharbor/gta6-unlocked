using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Gta6Ps5Launcher
{
    internal static class WinTools
    {
        public static Rectangle PrimaryBounds => Screen.PrimaryScreen.Bounds;

        public static IntPtr MainWindow(Process p)
        {
            try { p.Refresh(); return p.MainWindowHandle; }
            catch (Exception) { return IntPtr.Zero; }
        }

        public static string Title(IntPtr h)
        {
            int n = Native.GetWindowTextLength(h);
            if (n <= 0) return "";
            var sb = new StringBuilder(n + 1);
            Native.GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        public static int ProcessOf(IntPtr h)
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            return (int)pid;
        }

        public static Size ClientSize(IntPtr h)
        {
            Native.GetClientRect(h, out var c);
            return new Size(c.Width, c.Height);
        }

        // Visible top-level windows with exactly this title (optionally from one process), largest client area first.
        public static List<IntPtr> WindowsTitled(string title, int pid = 0)
        {
            var found = new List<IntPtr>();
            Native.EnumWindows((h, l) =>
            {
                if (!Native.IsWindowVisible(h)) return true;
                if (pid != 0 && ProcessOf(h) != pid) return true;
                if (Title(h) == title) found.Add(h);
                return true;
            }, IntPtr.Zero);
            found.Sort((a, b) =>
            {
                var sa = ClientSize(a); var sb = ClientSize(b);
                return (sb.Width * sb.Height).CompareTo(sa.Width * sa.Height);
            });
            return found;
        }

        public static double Scale(IntPtr h)
        {
            uint dpi = 0;
            try { dpi = Native.GetDpiForWindow(h); } catch (Exception) { }
            return dpi == 0 ? 1.0 : dpi / 96.0;
        }

        public static int Px(int value, double scale) => (int)Math.Round(value * scale);

        public static Rectangle WindowRect(IntPtr h)
        {
            Native.GetWindowRect(h, out var r);
            return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }

        public static Rectangle ClientOnScreen(IntPtr h)
        {
            Native.GetClientRect(h, out var c);
            var p = new Native.POINT(0, 0);
            Native.ClientToScreen(h, ref p);
            return new Rectangle(p.X, p.Y, c.Width, c.Height);
        }

        // The crop from the captured frame (DWM extended frame bounds) to the client area.
        // On a standard Windows 11 window at 100% this is 1/31/1/1: a 1 px border plus the title bar.
        public static bool MeasureCrop(IntPtr h, out Crop crop)
        {
            crop = new Crop();
            if (!Native.IsWindow(h)) return false;
            Native.RECT frame;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out frame, 16) != 0)
                Native.GetWindowRect(h, out frame);
            var client = ClientOnScreen(h);
            if (client.Width <= 0 || client.Height <= 0) return false;
            crop.Left = Math.Max(0, client.Left - frame.Left);
            crop.Top = Math.Max(0, client.Top - frame.Top);
            crop.Right = Math.Max(0, frame.Right - client.Right);
            crop.Bottom = Math.Max(0, frame.Bottom - client.Bottom);
            crop.ClientWidth = client.Width;
            crop.ClientHeight = client.Height;
            return true;
        }

        // Moves and sizes a window so its client area lands exactly on the given screen rectangle.
        public static void PlaceClient(IntPtr h, Rectangle target)
        {
            var win = WindowRect(h);
            var client = ClientOnScreen(h);
            int offL = client.Left - win.Left, offT = client.Top - win.Top;
            int extraW = win.Width - client.Width, extraH = win.Height - client.Height;
            Native.SetWindowPos(h, IntPtr.Zero, target.X - offL, target.Y - offT, target.Width + extraW, target.Height + extraH,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }

        public static void PostClick(IntPtr h, int x, int y)
        {
            var l = Native.MakeLParam(x, y);
            Native.PostMessage(h, Native.WM_MOUSEMOVE, IntPtr.Zero, l); Thread.Sleep(150);
            Native.PostMessage(h, Native.WM_LBUTTONDOWN, new IntPtr(1), l); Thread.Sleep(70);
            Native.PostMessage(h, Native.WM_LBUTTONUP, IntPtr.Zero, l);
        }

        public static void PostDoubleClick(IntPtr h, int x, int y)
        {
            var l = Native.MakeLParam(x, y);
            Native.PostMessage(h, Native.WM_MOUSEMOVE, IntPtr.Zero, l); Thread.Sleep(120);
            Native.PostMessage(h, Native.WM_LBUTTONDOWN, new IntPtr(1), l); Thread.Sleep(40);
            Native.PostMessage(h, Native.WM_LBUTTONUP, IntPtr.Zero, l); Thread.Sleep(60);
            Native.PostMessage(h, Native.WM_LBUTTONDBLCLK, new IntPtr(1), l); Thread.Sleep(40);
            Native.PostMessage(h, Native.WM_LBUTTONUP, IntPtr.Zero, l);
        }

        // Brings a window to the front. Windows only allows SetForegroundWindow after recent input, hence the Alt tap.
        public static void Raise(IntPtr h)
        {
            Native.SetWindowPos(h, Native.HWND_TOP, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            Native.keybd_event(0x12, 0, 0, UIntPtr.Zero);
            Native.keybd_event(0x12, 0, 2, UIntPtr.Zero);
            Native.SetForegroundWindow(h);
        }

        public static bool Covers(Rectangle outer, Rectangle inner) =>
            outer.Left <= inner.Left && outer.Top <= inner.Top && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;

        public static uint PrimaryDpi()
        {
            try
            {
                IntPtr mon = Native.MonitorFromPoint(new Native.POINT(0, 0), 1);
                if (Native.GetDpiForMonitor(mon, 0, out uint x, out uint _) == 0) return x;
            }
            catch (Exception) { }
            return 96;
        }
    }
}
