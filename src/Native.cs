using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickSnap
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int W { get { return Right - Left; } }
        public int H { get { return Bottom - Top; } }
    }

    public class MonitorInfo { public RECT Bounds; public double Scale; }

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT pt; }
        [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPels, biYPels, biClrUsed, biClrImportant;
        }

        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);
        [DllImport("gdi32.dll")] public static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, uint rop);
        [DllImport("gdi32.dll")] public static extern int SetStretchBltMode(IntPtr d, int mode);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr sec, uint off);
        [DllImport("gdi32.dll")] public static extern bool GdiFlush();
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int type, w, h, stride; public short planes, bpp; public IntPtr bits; }
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int n, out BITMAP b);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr i, out ICONINFO ii);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr i, int w, int h, uint step, IntPtr br, uint fl);
        [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint p);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint p);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] public static extern void CopyMemory(IntPtr d, IntPtr s, UIntPtr n);

        public const uint SRCCOPY = 0x00CC0020;
        const uint CAPTUREBLT = 0x40000000;
        static readonly IntPtr TOPMOST = new IntPtr(-1);

        public static MonitorInfo MonitorAt(POINT p)
        {
            IntPtr m = MonitorFromPoint(p, 2);
            MONITORINFO mi = new MONITORINFO(); mi.cbSize = Marshal.SizeOf(mi);
            GetMonitorInfo(m, ref mi);
            uint dx, dy; double s = 1;
            if (GetDpiForMonitor(m, 0, out dx, out dy) == 0) s = dx / 96.0;
            return new MonitorInfo { Bounds = mi.rcMonitor, Scale = s };
        }
        public static MonitorInfo MonitorAtCursor() { POINT p; GetCursorPos(out p); return MonitorAt(p); }

        public static BitmapSource CaptureScreen(RECT r)
        {
            using (Dib d = new Dib(r.W, r.H))
            {
                IntPtr sdc = GetDC(IntPtr.Zero);
                bool ok = BitBlt(d.DC, 0, 0, r.W, r.H, sdc, r.Left, r.Top, SRCCOPY | CAPTUREBLT);
                ReleaseDC(IntPtr.Zero, sdc);
                if (!ok) throw new InvalidOperationException("無法讀取螢幕畫面");
                GdiFlush();
                BitmapSource b = BitmapSource.Create(r.W, r.H, 96, 96, PixelFormats.Bgr32, null, d.Bits, r.W * 4 * r.H, r.W * 4);
                b.Freeze();
                return b;
            }
        }

        public static void DrawCursor(IntPtr dc, int originX, int originY, double k)
        {
            CURSORINFO ci = new CURSORINFO(); ci.cbSize = Marshal.SizeOf(ci);
            if (!GetCursorInfo(ref ci) || ci.flags != 1) return;
            int hx = 0, hy = 0, size = 0; ICONINFO ii;
            if (GetIconInfo(ci.hCursor, out ii))
            {
                hx = ii.xHotspot; hy = ii.yHotspot;
                BITMAP bm;
                if (k < 1 && GetObject(ii.hbmMask, Marshal.SizeOf(typeof(BITMAP)), out bm) != 0) size = Math.Max(1, (int)(bm.w * k));
                if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
            }
            DrawIconEx(dc, (int)((ci.pt.X - hx - originX) * k), (int)((ci.pt.Y - hy - originY) * k), ci.hCursor, size, size, 0, IntPtr.Zero, 3);
        }

        /// <summary>Visible top-level windows, front to back, in screen pixels.</summary>
        public static List<RECT> VisibleWindows()
        {
            List<RECT> list = new List<RECT>();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                if ((GetWindowLong(h, -20) & 0x20) != 0) return true; // click-through overlays
                RECT r;
                if (DwmGetWindowAttribute(h, 9, out r, 16) == 0 && r.W > 40 && r.H > 30) list.Add(r);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static void Place(Window w, int x, int y, int ww, int hh)
        {
            SetWindowPos(new WindowInteropHelper(w).Handle, TOPMOST, x, y, ww, hh, 0x0010);
        }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        /// <summary>Gives the window the keyboard, also when Windows would only flash its taskbar button.</summary>
        public static void TakeKeyboard(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).Handle, fg = GetForegroundWindow();
            if (h == IntPtr.Zero) return;
            if (fg != h && !SetForegroundWindow(h) | GetForegroundWindow() != h)
            {
                uint me = GetCurrentThreadId(), other = GetWindowThreadProcessId(fg, IntPtr.Zero);
                bool on = other != 0 && other != me && AttachThreadInput(me, other, true);
                BringWindowToTop(h); SetForegroundWindow(h);
                if (on) AttachThreadInput(me, other, false);
            }
            w.Activate(); w.Focus();
        }
        public static void MakeClickThrough(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000);
        }
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int l, r, t, b; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        /// <summary>Lets the desktop shine through blurred (Windows 11 22H2 and later); older versions keep the plain dark window.</summary>
        public static void Frost(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).Handle; int dark = 1, acrylic = 3;
            DwmSetWindowAttribute(h, 20, ref dark, 4); if (DwmSetWindowAttribute(h, 38, ref acrylic, 4) != 0) return;
            MARGINS m = new MARGINS { l = -1, r = -1, t = -1, b = -1 }; if (DwmExtendFrameIntoClientArea(h, ref m) != 0) return;
            HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent; w.Background = new SolidColorBrush(Color.FromArgb(0x8C, 0x1C, 0x1E, 0x22)); // dark enough to read over a white page
        }
        public static void HideFromCapture(Window w) { SetWindowDisplayAffinity(new WindowInteropHelper(w).Handle, 0x11); }
    }

    /// <summary>Top-down 32-bit GDI bitmap with direct pixel access.</summary>
    public sealed class Dib : IDisposable
    {
        public IntPtr DC, Bits; IntPtr bmp, old;
        public Dib(int w, int h)
        {
            Native.BITMAPINFOHEADER bi = new Native.BITMAPINFOHEADER();
            bi.biSize = 40; bi.biWidth = w; bi.biHeight = -h; bi.biPlanes = 1; bi.biBitCount = 32;
            DC = Native.CreateCompatibleDC(IntPtr.Zero);
            bmp = Native.CreateDIBSection(DC, ref bi, 0, out Bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero) { Native.DeleteDC(DC); throw new OutOfMemoryException("無法建立畫面緩衝區"); }
            old = Native.SelectObject(DC, bmp);
        }
        public void Dispose()
        {
            if (DC == IntPtr.Zero) return;
            Native.SelectObject(DC, old); Native.DeleteObject(bmp); Native.DeleteDC(DC); DC = IntPtr.Zero;
        }
    }
}
