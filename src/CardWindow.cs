using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClaudeIsland
{
    /// <summary>Fluent motion curves (cubic-bezier). Values from Microsoft's "Timing and easing" guidance.</summary>
    internal static class Ease
    {
        public static double Bezier(double x1, double y1, double x2, double y2, double x)
        {
            if (x <= 0) return 0;
            if (x >= 1) return 1;
            double lo = 0, hi = 1, t = x;
            for (int i = 0; i < 24; i++)
            {
                t = (lo + hi) / 2;
                double bx = 3 * (1 - t) * (1 - t) * t * x1 + 3 * (1 - t) * t * t * x2 + t * t * t;
                if (bx < x) lo = t; else hi = t;
            }
            return 3 * (1 - t) * (1 - t) * t * y1 + 3 * (1 - t) * t * t * y2 + t * t * t;
        }
    }

    internal enum Curve { Enter, Exit, Move, Linear }

    /// <summary>One value animated over time. Enter = Fast-In (0,0,0,1); Exit = Soft-Out (1,0,1,1); Move = Point-to-Point (0.55,0.55,0,1).</summary>
    internal sealed class Anim
    {
        public double From, To, Start, Dur;
        public Curve Curve;

        public Anim(double from, double to, double start, double dur, Curve curve)
        {
            From = from; To = to; Start = start; Dur = dur; Curve = curve;
        }

        public double At(double now)
        {
            double u = Dur <= 0 ? 1 : Math.Min(1, Math.Max(0, (now - Start) / Dur));
            double e;
            switch (Curve)
            {
                case Curve.Enter: e = Ease.Bezier(0, 0, 0, 1, u); break;
                case Curve.Exit: e = Ease.Bezier(1, 0, 1, 1, u); break;
                case Curve.Move: e = Ease.Bezier(0.55, 0.55, 0, 1, u); break;
                default: e = u; break;
            }
            return From + (To - From) * e;
        }

        public bool Done(double now) { return now - Start >= Dur; }
    }

    /// <summary>
    /// One notification card: a click-through-where-transparent, never-focused, topmost layered window
    /// whose pixels (with alpha) come from <see cref="CardRenderer"/>.
    /// </summary>
    internal sealed class CardWindow : Form
    {
        public CardModel Model;
        public CardLayout Lay;
        public int X, Y;
        public int TargetY = int.MinValue;
        public double Alpha;
        public Anim YAnim, AAnim;
        public bool Leaving;
        public double DismissAt;      // clock ms at which the card leaves by itself (0 = never)
        public bool Hovered;
        public Action<CardWindow, int> ButtonClicked;
        public Action<CardWindow> CloseClicked, BodyClicked;

        readonly float k;
        readonly Palette pal;
        Bitmap surface;
        IntPtr memDC = IntPtr.Zero, hBmp = IntPtr.Zero, oldBmp = IntPtr.Zero;
        int hover = CardRenderer.HoverNone;
        bool tracking;

        public CardWindow(CardModel model, Palette palette, float scale)
        {
            Model = model; pal = palette; k = scale;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(1, 1);
            IntPtr unused = Handle; // create the window now (hidden)
            Rerender();
        }

        public int BitmapHeight { get { return Lay.BitmapSize.Height; } }
        public int SurfaceHeight { get { return Lay.Surface.Height; } }
        public int Pad { get { return Lay.Pad; } }
        public bool Interactive { get { return Model.Buttons != null && Model.Buttons.Length > 0; } }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        public void SetModel(CardModel m) { Model = m; hover = CardRenderer.HoverNone; Rerender(); }

        void Release()
        {
            if (memDC != IntPtr.Zero)
            {
                if (oldBmp != IntPtr.Zero) Native.SelectObject(memDC, oldBmp);
                Native.DeleteDC(memDC); memDC = IntPtr.Zero; oldBmp = IntPtr.Zero;
            }
            if (hBmp != IntPtr.Zero) { Native.DeleteObject(hBmp); hBmp = IntPtr.Zero; }
            if (surface != null) { surface.Dispose(); surface = null; }
        }

        void Rerender()
        {
            Release();
            CardLayout lay;
            surface = CardRenderer.Render(Model, pal, k, hover, out lay);
            Lay = lay;
            hBmp = surface.GetHbitmap(Color.FromArgb(0));
            memDC = Native.CreateCompatibleDC(IntPtr.Zero);
            oldBmp = Native.SelectObject(memDC, hBmp);
        }

        /// <summary>Push the current bitmap, position and opacity to the screen.</summary>
        public void Present()
        {
            Native.POINT dst = new Native.POINT(); dst.x = X; dst.y = Y;
            Native.SIZE sz = new Native.SIZE(); sz.cx = Lay.BitmapSize.Width; sz.cy = Lay.BitmapSize.Height;
            Native.POINT src = new Native.POINT();
            Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION();
            bf.BlendOp = 0; bf.BlendFlags = 0; bf.AlphaFormat = 1; // AC_SRC_OVER + AC_SRC_ALPHA
            bf.SourceConstantAlpha = (byte)Math.Max(0, Math.Min(255, Math.Round(Alpha)));
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref sz, memDC, ref src, 0, ref bf, 2);
        }

        public void ShowNoActivate() { Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE); }
        public void HideWindow() { Native.ShowWindow(Handle, Native.SW_HIDE); }

        public Bitmap SnapshotCopy() { return surface == null ? null : (Bitmap)surface.Clone(); }

        // ---------- mouse ----------
        int HitTest(int px, int py)
        {
            if (Lay == null) return CardRenderer.HoverNone;
            if (Lay.Close.Contains(px, py)) return CardRenderer.HoverClose;
            for (int i = 0; i < Lay.Buttons.Length; i++) if (Lay.Buttons[i].Contains(px, py)) return i;
            return CardRenderer.HoverNone;
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_MOUSEACTIVATE:
                    m.Result = (IntPtr)Native.MA_NOACTIVATE; // clicking a card never steals focus from the terminal
                    return;
                case Native.WM_NCHITTEST:
                    {
                        long lp = m.LParam.ToInt64();
                        int sx = (short)(lp & 0xFFFF), sy = (short)((lp >> 16) & 0xFFFF);
                        // Only the card itself takes clicks; the shadow margin lets them through.
                        bool inside = Lay != null && Lay.Surface.Contains(sx - X, sy - Y);
                        m.Result = (IntPtr)(inside ? Native.HTCLIENT : Native.HTTRANSPARENT);
                        return;
                    }
                case Native.WM_MOUSEMOVE:
                    {
                        long lp = m.LParam.ToInt64();
                        int px = (short)(lp & 0xFFFF), py = (short)((lp >> 16) & 0xFFFF);
                        if (!tracking)
                        {
                            Native.TRACKMOUSEEVENT t = new Native.TRACKMOUSEEVENT();
                            t.cbSize = Marshal.SizeOf(typeof(Native.TRACKMOUSEEVENT)); t.dwFlags = 2; t.hwndTrack = Handle; // TME_LEAVE
                            Native.TrackMouseEvent(ref t);
                            tracking = true;
                        }
                        Hovered = true;
                        int h = HitTest(px, py);
                        Cursor = h == CardRenderer.HoverNone ? Cursors.Default : Cursors.Hand;
                        if (h != hover) { hover = h; Rerender(); Present(); }
                        break;
                    }
                case Native.WM_MOUSELEAVE:
                    tracking = false; Hovered = false;
                    if (hover != CardRenderer.HoverNone) { hover = CardRenderer.HoverNone; Rerender(); Present(); }
                    break;
                case Native.WM_LBUTTONUP:
                    {
                        long lp = m.LParam.ToInt64();
                        int px = (short)(lp & 0xFFFF), py = (short)((lp >> 16) & 0xFFFF);
                        int h = HitTest(px, py);
                        if (h == CardRenderer.HoverClose) { if (CloseClicked != null) CloseClicked(this); }
                        else if (h >= 0) { if (ButtonClicked != null) ButtonClicked(this, h); }
                        else if (BodyClicked != null) BodyClicked(this);
                        return;
                    }
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            Release();
            base.Dispose(disposing);
        }
    }
}
