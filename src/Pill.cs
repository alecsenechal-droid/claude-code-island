using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ClaudeIsland
{
    internal sealed class PillLayout
    {
        public int Pad;
        public Rectangle Surface;
        public Rectangle[] Rows = new Rectangle[0];
        public Rectangle Close;          // the "Hide" button of the open list
        public Size BitmapSize;
    }

    /// <summary>
    /// The always-on pastille: one glyph and name per Claude Code session, so you can tell at a glance which one
    /// needs you. Hovering it opens the full list (state and time for every session).
    /// State is never shown by color alone: each state has its own glyph.
    /// </summary>
    internal static class PillRenderer
    {
        public const float CollapsedH = 32;
        const int MaxCollapsed = 4, MaxRows = 8;

        public static string StateText(SessionState s)
        {
            switch (s)
            {
                case SessionState.NeedsYou: return Strings.T("st_needs");
                case SessionState.Working: return Strings.T("st_working");
                case SessionState.Done: return Strings.T("st_done");
                case SessionState.Waiting: return Strings.T("st_waiting");
                case SessionState.Error: return Strings.T("st_error");
                default: return Strings.T("st_idle");
            }
        }

        public static Color StateColor(Palette p, SessionState s)
        {
            switch (s)
            {
                case SessionState.NeedsYou: return p.Attention;
                case SessionState.Done: return p.Success;
                case SessionState.Error: return p.Critical;
                case SessionState.Working: return p.Text;
                default: return p.Neutral;
            }
        }

        public static string Ago(DateTime sinceUtc)
        {
            double s = (DateTime.UtcNow - sinceUtc).TotalSeconds;
            if (s < 60) return Strings.T("t_now");
            if (s < 3600) return (int)(s / 60) + " " + Strings.T("t_min");
            return (int)(s / 3600) + " " + Strings.T("t_h");
        }

        static string Trunc(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "Claude Code";
            return s.Length <= n ? s : s.Substring(0, n - 1) + "\u2026";
        }

        static SizeF Measure(Graphics g, string s, Font f)
        {
            return g.MeasureString(s, f, PointF.Empty, StringFormat.GenericTypographic);
        }

        public static Bitmap Render(List<PillItem> items, Palette p, float k, bool expanded, int hoverRow, out PillLayout lay)
        {
            return Render(items, p, k, expanded, hoverRow, false, out lay);
        }

        public static Bitmap Render(List<PillItem> items, Palette p, float k, bool expanded, int hoverRow, bool hoverClose, out PillLayout lay)
        {
            lay = new PillLayout();
            int pad = (int)Math.Round(16 * k);
            using (Font name13 = Fonts.Strong(13 * k))
            using (Font cap12 = Fonts.Body(12 * k))
            using (Font cap12s = Fonts.Strong(12 * k))
            using (Bitmap scratch = new Bitmap(1, 1))
            using (Graphics mg = Graphics.FromImage(scratch))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.LineAlignment = StringAlignment.Center;

                float glyph = 14 * k, gapG = 6 * k, gapItems = 14 * k, padX = 14 * k;
                int shown = Math.Min(items.Count, MaxCollapsed);
                float[] nameW = new float[shown], sufW = new float[shown];
                string[] names = new string[shown], sufs = new string[shown];
                float collapsedW = 2 * padX;
                for (int i = 0; i < shown; i++)
                {
                    names[i] = Trunc(items[i].Project, 16);
                    nameW[i] = Measure(mg, names[i], name13).Width + 2;
                    bool loud = items[i].State == SessionState.NeedsYou || items[i].State == SessionState.Error;
                    sufs[i] = loud ? PillRenderer.StateText(items[i].State) : null;
                    sufW[i] = loud ? Measure(mg, sufs[i], cap12s).Width + 2 : 0;
                    collapsedW += glyph + gapG + nameW[i] + (loud ? gapG + sufW[i] : 0);
                    if (i > 0) collapsedW += gapItems;
                }
                string more = items.Count > shown ? "+" + (items.Count - shown) : null;
                float moreW = 0;
                if (more != null) { moreW = Measure(mg, more, cap12s).Width + 2; collapsedW += gapItems + moreW; }

                float W, H, rad;
                int rows = Math.Min(items.Count, MaxRows);
                float rowH = 36 * k;
                string footer = items.Count > rows ? "+" + (items.Count - rows) + " " + Strings.T("pill_more") : null;
                if (expanded)
                {
                    W = Math.Max(340 * k, collapsedW);
                    H = 8 * k + rows * rowH + 34 * k;
                    rad = 8 * k;
                }
                else
                {
                    W = collapsedW; H = CollapsedH * k; rad = H / 2;
                }

                int bw = (int)Math.Ceiling(W) + 2 * pad, bh = (int)Math.Ceiling(H) + 2 * pad;
                RectangleF S = new RectangleF(pad, pad, W, H);
                lay.Pad = pad; lay.Surface = Rectangle.Round(S); lay.BitmapSize = new Size(bw, bh);

                Bitmap bmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    if (!p.HighContrast)
                    {
                        int layers = (int)Math.Round(10 * k);
                        for (int i = layers; i >= 1; i--)
                        {
                            RectangleF sr = RectangleF.Inflate(S, i, i);
                            sr.Offset(0, 3 * k);
                            using (GraphicsPath sp = Gfx.Round(sr, rad + i))
                            using (SolidBrush sb = new SolidBrush(Color.FromArgb(p.Light ? 2 : 4, 0, 0, 0)))
                                g.FillPath(sb, sp);
                        }
                    }
                    using (GraphicsPath sp = Gfx.Round(S, rad))
                    using (SolidBrush sb = new SolidBrush(p.Surface))
                        g.FillPath(sb, sp);
                    float sw = p.HighContrast ? 2 * k : 1f;
                    using (GraphicsPath sp = Gfx.Round(RectangleF.Inflate(S, -sw / 2, -sw / 2), rad - sw / 2))
                    using (Pen pen = new Pen(p.Stroke, sw))
                        g.DrawPath(pen, sp);

                    if (!expanded)
                    {
                        float x = S.X + padX;
                        for (int i = 0; i < shown; i++)
                        {
                            Color c = StateColor(p, items[i].State);
                            DrawGlyph(g, items[i].State, new RectangleF(x, S.Y + (S.Height - glyph) / 2, glyph, glyph), c, k);
                            x += glyph + gapG;
                            using (SolidBrush tb = new SolidBrush(p.Text))
                                g.DrawString(names[i], name13, tb, new RectangleF(x, S.Y, nameW[i], S.Height), sf);
                            x += nameW[i];
                            if (sufs[i] != null)
                            {
                                x += gapG;
                                using (SolidBrush cb = new SolidBrush(c))
                                    g.DrawString(sufs[i], cap12s, cb, new RectangleF(x, S.Y, sufW[i], S.Height), sf);
                                x += sufW[i];
                            }
                            x += gapItems;
                        }
                        if (more != null)
                            using (SolidBrush mb = new SolidBrush(p.Muted))
                                g.DrawString(more, cap12s, mb, new RectangleF(x, S.Y, moreW, S.Height), sf);
                    }
                    else
                    {
                        lay.Rows = new Rectangle[rows];
                        for (int i = 0; i < rows; i++)
                        {
                            PillItem it = items[i];
                            RectangleF r = new RectangleF(S.X + 4 * k, S.Y + 8 * k + i * rowH, W - 8 * k, rowH);
                            lay.Rows[i] = Rectangle.Round(r);
                            if (hoverRow == i)
                                using (GraphicsPath hp = Gfx.Round(r, 4 * k))
                                using (SolidBrush hb = new SolidBrush(p.BtnHover))
                                    g.FillPath(hb, hp);
                            Color c = StateColor(p, it.State);
                            DrawGlyph(g, it.State, new RectangleF(r.X + 10 * k, r.Y + (rowH - glyph) / 2, glyph, glyph), c, k);

                            string right = StateText(it.State);
                            if (it.State != SessionState.NeedsYou && it.State != SessionState.Working) right += " \u00b7 " + Ago(it.Since);
                            float rightW = Measure(mg, right, cap12).Width + 2;
                            float nx = r.X + 10 * k + glyph + 8 * k;
                            string nm = Trunc(it.Project, 24);
                            float nmW = Measure(mg, nm, name13).Width + 2;
                            float avail = r.Right - 10 * k - rightW - 10 * k - nx;
                            using (SolidBrush tb = new SolidBrush(p.Text))
                                g.DrawString(nm, name13, tb, new RectangleF(nx, r.Y, Math.Min(nmW, Math.Max(20 * k, avail)), rowH), sf);
                            if (!string.IsNullOrEmpty(it.Branch) && nmW + 8 * k < avail - 20 * k)
                                using (SolidBrush mb = new SolidBrush(p.Muted))
                                    g.DrawString(Trunc(it.Branch, 20), cap12, mb, new RectangleF(nx + nmW + 8 * k, r.Y, avail - nmW - 8 * k, rowH), sf);
                            using (SolidBrush cb = new SolidBrush(it.State == SessionState.Working || it.State == SessionState.Idle ? p.Muted : c))
                            using (StringFormat rf = new StringFormat(sf))
                            {
                                rf.Alignment = StringAlignment.Far;
                                g.DrawString(right, cap12, cb, new RectangleF(r.Right - 10 * k - rightW, r.Y, rightW, rowH), rf);
                            }
                        }
                        // Footer: "+N more" on the left, a "Hide" button on the right (turns the pastille off).
                        string hideText = Strings.T("pill_hide");
                        float hideW = Measure(mg, hideText, cap12).Width + 2;
                        float btnW = 36 * k + hideW;
                        float fy = S.Y + 8 * k + rows * rowH + 2 * k;
                        RectangleF cr = new RectangleF(S.Right - 8 * k - btnW, fy, btnW, 26 * k);
                        lay.Close = Rectangle.Round(cr);
                        if (hoverClose)
                            using (GraphicsPath hp = Gfx.Round(cr, 4 * k))
                            using (SolidBrush hb = new SolidBrush(p.BtnHover))
                                g.FillPath(hb, hp);
                        Color hc = hoverClose ? p.Text : p.Muted;
                        float ix = cr.X + 10 * k + 5 * k, iy = cr.Y + cr.Height / 2, ih = 3.2f * k;
                        using (Pen xp = new Pen(hc, 1.5f * k))
                        {
                            xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                            g.DrawLine(xp, ix - ih, iy - ih, ix + ih, iy + ih);
                            g.DrawLine(xp, ix - ih, iy + ih, ix + ih, iy - ih);
                        }
                        using (SolidBrush hbr = new SolidBrush(hc))
                            g.DrawString(hideText, cap12, hbr, new RectangleF(cr.X + 26 * k, cr.Y, hideW, cr.Height), sf);
                        if (footer != null)
                            using (SolidBrush mb = new SolidBrush(p.Muted))
                                g.DrawString(footer, cap12, mb, new RectangleF(S.X + 14 * k, fy, Math.Max(20 * k, cr.X - S.X - 14 * k), cr.Height), sf);
                    }
                }
                return bmp;
            }
        }

        /// <summary>Distinct shape per state, so color is never the only signal.</summary>
        static void DrawGlyph(Graphics g, SessionState s, RectangleF r, Color c, float k)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, u = r.Width / 14f;
            using (Pen pen = new Pen(c, 1.7f * u))
            using (SolidBrush br = new SolidBrush(c))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                switch (s)
                {
                    case SessionState.Working:      // open ring
                        g.DrawEllipse(pen, cx - 4.8f * u, cy - 4.8f * u, 9.6f * u, 9.6f * u);
                        break;
                    case SessionState.NeedsYou:     // solid dot with a halo
                        g.FillEllipse(br, cx - 3.2f * u, cy - 3.2f * u, 6.4f * u, 6.4f * u);
                        using (Pen halo = new Pen(Color.FromArgb(120, c), 1.4f * u))
                            g.DrawEllipse(halo, cx - 6f * u, cy - 6f * u, 12f * u, 12f * u);
                        break;
                    case SessionState.Done:         // check
                        g.DrawLines(pen, new PointF[] { new PointF(cx - 4.5f * u, cy + 0.2f * u), new PointF(cx - 1.5f * u, cy + 3.2f * u), new PointF(cx + 4.5f * u, cy - 3.4f * u) });
                        break;
                    case SessionState.Error:        // cross
                        g.DrawLine(pen, cx - 3.6f * u, cy - 3.6f * u, cx + 3.6f * u, cy + 3.6f * u);
                        g.DrawLine(pen, cx - 3.6f * u, cy + 3.6f * u, cx + 3.6f * u, cy - 3.6f * u);
                        break;
                    case SessionState.Waiting:      // pause bars
                        g.DrawLine(pen, cx - 2.6f * u, cy - 3.8f * u, cx - 2.6f * u, cy + 3.8f * u);
                        g.DrawLine(pen, cx + 2.6f * u, cy - 3.8f * u, cx + 2.6f * u, cy + 3.8f * u);
                        break;
                    default:                        // idle: small dot
                        g.FillEllipse(br, cx - 2.2f * u, cy - 2.2f * u, 4.4f * u, 4.4f * u);
                        break;
                }
            }
        }
    }

    /// <summary>The pastille window. Collapsed it is a slim pill; hovering opens the list; clicking a row jumps to that session.</summary>
    internal sealed class PillWindow : LayeredForm
    {
        public bool Expanded;
        public int TargetY;
        public Action<PillItem> RowClicked;
        public Action Changed;       // size changed (hover): the host re-places and re-presents
        public Action HideClicked;   // the "Hide" button was clicked
        public PillLayout Lay;
        public List<PillItem> Items = new List<PillItem>();

        readonly Palette pal;
        readonly float k;
        int hoverRow = -1;
        bool hoverClose;

        public PillWindow(Palette palette, float scale)
        {
            pal = palette; k = scale;
            Rerender();
        }

        public void SetItems(List<PillItem> items) { Items = items; Rerender(); }

        void Rerender()
        {
            PillLayout lay;
            Bitmap b = PillRenderer.Render(Items, pal, k, Expanded, hoverRow, hoverClose, out lay);
            Lay = lay;
            SetBitmap(b);
        }

        public int Pad { get { return Lay.Pad; } }
        public int SurfaceWidth { get { return Lay.Surface.Width; } }
        public int CollapsedSurfaceHeight { get { return (int)Math.Round(PillRenderer.CollapsedH * k); } }

        protected override bool HitSurface(int px, int py) { return Lay != null && Lay.Surface.Contains(px, py); }

        int RowAt(int px, int py)
        {
            if (Lay == null) return -1;
            for (int i = 0; i < Lay.Rows.Length; i++) if (Lay.Rows[i].Contains(px, py)) return i;
            return -1;
        }

        protected override void OnPointerMove(int px, int py)
        {
            if (!Expanded && Items.Count > 0)
            {
                Expanded = true; hoverRow = -1; hoverClose = false;
                Rerender(); RaiseTopmost();
                if (Changed != null) Changed();
                return;
            }
            int row = RowAt(px, py);
            bool hc = Expanded && Lay != null && Lay.Close.Contains(px, py);
            Cursor = row >= 0 || hc ? Cursors.Hand : Cursors.Default;
            if (row != hoverRow || hc != hoverClose) { hoverRow = row; hoverClose = hc; Rerender(); Present(); }
        }

        protected override void OnPointerLeave()
        {
            if (!Expanded) return;
            Expanded = false; hoverRow = -1; hoverClose = false;
            Rerender();
            if (Changed != null) Changed();
        }

        protected override void OnPointerUp(int px, int py)
        {
            if (Expanded && Lay != null && Lay.Close.Contains(px, py))
            {
                if (HideClicked != null) HideClicked();
                return;
            }
            int row = RowAt(px, py);
            if (row >= 0 && row < Items.Count && RowClicked != null) RowClicked(Items[row]);
        }
    }
}
