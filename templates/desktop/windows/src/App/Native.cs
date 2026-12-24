using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>The Win32 calls the overlay needs. Nothing here changes a system setting.</summary>
    static class Native
    {
        public const int WM_HOTKEY = 0x0312;
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000;
        public static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string subApp, string subIdList);

        /// <summary>A dark title bar on Windows 10 1809 and later (attribute 20, or 19 before 20H1). Ignored where Windows does not know it.</summary>
        public static void DarkTitle(IntPtr h, bool dark)
        {
            int v = dark ? 1 : 0;
            try { if (DwmSetWindowAttribute(h, 20, ref v, 4) != 0) DwmSetWindowAttribute(h, 19, ref v, 4); } catch (Exception) { }
        }

        /// <summary>Round corners for a window with a title bar (Windows 11; ignored before).</summary>
        public static void RoundCorners(IntPtr h)
        {
            int v = 2;   // DWMWCP_ROUND
            try { DwmSetWindowAttribute(h, 33, ref v, 4); } catch (Exception) { }
        }

        /// <summary>The dark scrollbars and drop-down of Windows for one field.</summary>
        public static void ControlLook(IntPtr h, bool dark) { try { SetWindowTheme(h, dark ? "DarkMode_Explorer" : "Explorer", null); } catch (Exception) { } }

        [StructLayout(LayoutKind.Sequential)] struct COMBOBOXINFO { public int size; public RECT item, button; public int state; public IntPtr combo, edit, list; }
        [DllImport("user32.dll")] static extern bool GetComboBoxInfo(IntPtr combo, ref COMBOBOXINFO i);
        [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h, IntPtr rect, bool erase);
        /// <summary>Draw the open list of a combo box again.</summary>
        public static void RedrawList(IntPtr combo) { var i = new COMBOBOXINFO(); i.size = Marshal.SizeOf(i); if (GetComboBoxInfo(combo, ref i)) InvalidateRect(i.list, IntPtr.Zero, false); }

        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] static extern int GetWindowLong32(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")] static extern int SetWindowLong32(IntPtr h, int i, int v);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] static extern IntPtr GetWindowLongPtr64(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] static extern IntPtr SetWindowLongPtr64(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        // For --requests-check: keys to this program's own window, not to the desktop.
        [DllImport("user32.dll")] public static extern IntPtr GetFocus();
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool GetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] public static extern bool SetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder sb, ref uint size);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr tok);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr tok, int cls, out int info, int len, out int ret);

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; public POINT(int x, int y) { this.x = x; this.y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        /// <summary>A grey hint in an empty text box.</summary>
        public static void SetHint(TextBox tb, string hint) { if (tb.IsHandleCreated) SendMessage(tb.Handle, 0x1501, new IntPtr(1), hint); }

        /// <summary>Press and release a key with its modifiers, as a person would. Used by the mic button.</summary>
        public static void PressKey(PointKey k)
        {
            var mods = new List<byte>();
            if (k.Ctrl) mods.Add(0x11); if (k.Alt) mods.Add(0x12); if (k.Shift) mods.Add(0x10); if (k.Meta) mods.Add(0x5B);
            foreach (var m in mods) keybd_event(m, 0, 0, UIntPtr.Zero);
            keybd_event((byte)k.VirtualKey, 0, 0, UIntPtr.Zero); keybd_event((byte)k.VirtualKey, 0, 2, UIntPtr.Zero);
            mods.Reverse();
            foreach (var m in mods) keybd_event(m, 0, 2, UIntPtr.Zero);
        }

        public static int GetExStyle(IntPtr h)
        {
            return IntPtr.Size == 8 ? (int)GetWindowLongPtr64(h, GWL_EXSTYLE).ToInt64() : GetWindowLong32(h, GWL_EXSTYLE);
        }
        public static void SetExStyle(IntPtr h, int v)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(h, GWL_EXSTYLE, new IntPtr(v)); else SetWindowLong32(h, GWL_EXSTYLE, v);
        }

        /// <summary>The path of the exe of a process, or null when Windows says no.</summary>
        public static string ExePath(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); uint n = 1024;
                return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        public static bool IsElevated(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return Marshal.GetLastWin32Error() == 5;   // access denied: the process is more privileged than we are
            try
            {
                IntPtr tok;
                if (!OpenProcessToken(h, 0x8, out tok)) return Marshal.GetLastWin32Error() == 5;   // TOKEN_QUERY
                try
                {
                    int e, ret;
                    return GetTokenInformation(tok, 20, out e, 4, out ret) && e != 0;   // TokenElevation
                }
                finally { CloseHandle(tok); }
            }
            finally { CloseHandle(h); }
        }

        /// <summary>The DPI scale of the monitor under a point: 1.0 at 100 percent, 1.5 at 150 percent.</summary>
        public static double ScaleAt(int x, int y)
        {
            try
            {
                IntPtr m = MonitorFromPoint(new POINT(x, y), 2);   // MONITOR_DEFAULTTONEAREST
                uint dx, dy;
                if (GetDpiForMonitor(m, 0, out dx, out dy) == 0 && dx > 0) return dx / 96.0;
            }
            catch (Exception) { }
            return 1.0;
        }

        /// <summary>All monitors, in physical pixels (the process is per-monitor DPI aware), with the primary first.</summary>
        public static List<Display> Displays()
        {
            var l = new List<Display>();
            var screens = new List<Screen>(Screen.AllScreens);
            screens.Sort((a, b) => b.Primary.CompareTo(a.Primary));
            for (int i = 0; i < screens.Count; i++)
            {
                var b = screens[i].Bounds;
                l.Add(new Display(i, new Rect(b.X, b.Y, b.Width, b.Height), ScaleAt(b.X + b.Width / 2, b.Y + b.Height / 2)));
            }
            return l;
        }

        /// <summary>Draw a 32 bit bitmap (premultiplied alpha) as the whole surface of a layered window.</summary>
        public static void Present(IntPtr hwnd, Bitmap bmp, int x, int y)
        {
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(mem, hb);
                var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
                var src = new POINT(0, 0); var dst = new POINT(x, y);
                var bf = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                UpdateLayeredWindow(hwnd, screen, ref dst, ref size, mem, ref src, 0, ref bf, 2);
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(mem, old);
                if (hb != IntPtr.Zero) DeleteObject(hb);
                DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }

    static class Log
    {
        public static string Path;
        public static void Write(string line)
        {
            Console.Out.WriteLine(line);
            try
            {
                if (Path == null) return;
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                var fi = new FileInfo(Path);
                if (fi.Exists && fi.Length > 200000) fi.Delete();
                File.AppendAllText(Path, DateTime.Now.ToString("s") + " " + line + "\n", new UTF8Encoding(false));
            }
            catch (Exception) { }
        }
    }
}
