using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace ClaudeIsland
{
    /// <summary>Win32 declarations used by the island (layered windows, hotkeys, window lookup).</summary>
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] internal struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        internal struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct TRACKMOUSEEVENT { public int cbSize; public int dwFlags; public IntPtr hwndTrack; public int dwHoverTime; }

        internal const int WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
        internal const int WM_NCHITTEST = 0x84, WM_MOUSEACTIVATE = 0x21, WM_MOUSEMOVE = 0x200, WM_LBUTTONUP = 0x202,
                           WM_MOUSELEAVE = 0x2A3, WM_HOTKEY = 0x312;
        internal const int HTCLIENT = 1, HTTRANSPARENT = -1, MA_NOACTIVATE = 3;
        internal const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4, SW_RESTORE = 9;
        internal const int MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] internal static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT t);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        internal delegate bool EnumProc(IntPtr h, IntPtr lp);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc cb, IntPtr lp);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();

        [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr hdc);

        [StructLayout(LayoutKind.Sequential)] internal struct LASTINPUTINFO { public int cbSize; public int dwTime; }
        [DllImport("user32.dll")] internal static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        internal static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        internal const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;

        /// <summary>Seconds since the last keyboard or mouse input (0 if unknown).</summary>
        internal static int IdleSeconds()
        {
            LASTINPUTINFO i = new LASTINPUTINFO();
            i.cbSize = Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref i)) return 0;
            uint ms = unchecked((uint)Environment.TickCount - (uint)i.dwTime);
            return (int)(ms / 1000);
        }

        internal static string WindowTitle(IntPtr h)
        {
            int n = GetWindowTextLength(h);
            if (n <= 0) return "";
            StringBuilder sb = new StringBuilder(n + 1);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>Visible top-level windows whose title contains the text (case-insensitive).</summary>
        internal static List<IntPtr> FindWindows(string contains, IntPtr exclude)
        {
            List<IntPtr> found = new List<IntPtr>();
            if (string.IsNullOrEmpty(contains)) return found;
            EnumWindows(delegate (IntPtr h, IntPtr lp)
            {
                if (h != exclude && IsWindowVisible(h))
                {
                    string t = WindowTitle(h);
                    if (t.Length > 0 && t.IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0) found.Add(h);
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }
    }
}
