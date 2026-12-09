using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;

namespace ClaudeIsland
{
    /// <summary>Hit-test rectangles of a rendered card, in bitmap coordinates.</summary>
    internal sealed class CardLayout
    {
        public int Pad;
        public Rectangle Surface;
        public Rectangle Close;
        public Rectangle[] Buttons = new Rectangle[0];
        public Size BitmapSize;
    }

    /// <summary>
    /// Draws a card into a 32-bit bitmap with per-pixel alpha (anti-aliased corners and soft shadow).
    /// Layout follows the Windows 11 Fluent type ramp and geometry: 8 px corners on the surface,
    /// 4 px on controls, 14 px body, 12 px caption, 12 px padding.
    /// </summary>
    internal static class CardRenderer
    {
        public const float WidthEpx = 380;
        public const int HoverNone = -1, HoverClose = 100;

        public static Bitmap Render(CardModel m, Palette p, float k, int hover, out CardLayout lay)
        {
            lay = new CardLayout();
            int pad = (int)Math.Round(20 * k);
            float W = WidthEpx * k, ip = 12 * k, av = 40 * k, gap = 12 * k, closeS = 20 * k;
            float textX = ip + av + gap;
            float textW = W - textX - ip - closeS;
            float rad = 8 * k, ctl = 4 * k;

            using (Font strong14 = Fonts.Strong(14 * k))
            using (Font body14 = Fonts.Body(14 * k))
            using (Font cap12 = Fonts.Body(12 * k))
            using (Font capStrong12 = Fonts.Strong(12 * k))
            using (Font mono12 = Fonts.Mono(12 * k))
            using (StringFormat sfLine = new StringFormat(StringFormat.GenericTypographic))
            using (StringFormat sfWrap = new StringFormat(StringFormat.GenericTypographic))
            using (Bitmap scratch = new Bitmap(1, 1))
            using (Graphics mg = Graphics.FromImage(scratch))
            {
                sfLine.FormatFlags |= StringFormatFlags.NoWrap;
                sfLine.Trimming = StringTrimming.EllipsisCharacter;
                sfLine.LineAlignment = StringAlignment.Center;
                sfWrap.Trimming = StringTrimming.EllipsisCharacter;
                sfWrap.FormatFlags |= StringFormatFlags.LineLimit;
                mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // ---------- measure ----------
                bool hasSession = !string.IsNullOrEmpty(m.SessionLine);
                float headerH = hasSession ? 58 * k : 40 * k;
                float cursor = ip + headerH;

                string detail = Clean(m.Detail, 700);
                bool hasDetail = detail.Length > 0;
                float panelX = ip, panelW = W - 2 * ip, panelInner = panelW - 20 * k;
                float lineH = 16 * k;
                float panelTop = 0, panelH = 0, bodyH = 0;
                if (hasDetail)
                {
                    cursor += 8 * k;
                    panelTop = cursor;
                    SizeF ms = mg.MeasureString(detail, mono12, new SizeF(panelInner, 100000), sfWrap);
                    int lines = Math.Max(1, Math.Min(4, (int)Math.Ceiling(ms.Height / lineH - 0.01)));
                    bodyH = lines * lineH;
                    panelH = 8 * k + (string.IsNullOrEmpty(m.DetailLabel) ? 0 : 18 * k) + bodyH + 8 * k;
                    cursor += panelH;
                }

                bool hasButtons = m.Buttons != null && m.Buttons.Length > 0;
                float btnH = 32 * k, btnTop = 0;
                float[] btnW = new float[hasButtons ? m.Buttons.Length : 0];
                if (hasButtons)
                {
                    cursor += 10 * k;
                    btnTop = cursor;
                    for (int i = 0; i < btnW.Length; i++)
                        btnW[i] = Math.Max(76 * k, mg.MeasureString(m.Buttons[i], strong14, PointF.Empty, StringFormat.GenericTypographic).Width + 32 * k);
                    cursor += btnH;
                }
                float H = cursor + ip;

                int bw = (int)Math.Ceiling(W) + 2 * pad, bh = (int)Math.Ceiling(H) + 2 * pad;
                RectangleF S = new RectangleF(pad, pad, W, H);
                lay.Pad = pad;
                lay.Surface = Rectangle.Round(S);
                lay.BitmapSize = new Size(bw, bh);

                Bitmap bmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    // ---------- elevation: soft shadow ----------
                    if (!p.HighContrast)
                    {
                        int layers = (int)Math.Round(14 * k);
                        for (int i = layers; i >= 1; i--)
                        {
                            RectangleF sr = RectangleF.Inflate(S, i, i);
                            sr.Offset(0, 4 * k);
                            using (GraphicsPath sp = Gfx.Round(sr, rad + i))
                            using (SolidBrush sb = new SolidBrush(Color.FromArgb(p.Light ? 2 : 4, 0, 0, 0)))
                                g.FillPath(sb, sp);
                        }
                    }

                    // ---------- surface ----------
                    using (GraphicsPath sp = Gfx.Round(S, rad))
                    using (SolidBrush sb = new SolidBrush(p.Surface))
                        g.FillPath(sb, sp);
                    float sw = p.HighContrast ? 2 * k : 1f;
                    using (GraphicsPath sp = Gfx.Round(RectangleF.Inflate(S, -sw / 2, -sw / 2), rad - sw / 2))
                    using (Pen pen = new Pen(p.Stroke, sw))
                        g.DrawPath(pen, sp);

                    Color kindColor = p.KindColor(m.Kind);

                    // ---------- avatar (project initial, session color) + status badge ----------
                    RectangleF avR = new RectangleF(S.X + ip, S.Y + ip, av, av);
                    Color avColor = p.HighContrast ? p.Accent : Gfx.FromHue(Gfx.Hash(m.SessionId ?? m.Project ?? "?"), p.Light);
                    Bitmap logo = AppIcon.Get();
                    if (logo != null)
                    {
                        // Claude's own icon (read from the user's installed app), ringed in the session's color
                        // so two sessions are still told apart at a glance.
                        GraphicsState st = g.Save();
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(logo, avR);
                        g.Restore(st);
                        float ringW = 2f * k;
                        using (GraphicsPath rp = Gfx.Round(RectangleF.Inflate(avR, ringW / 2 + 1 * k, ringW / 2 + 1 * k), rad))
                        using (Pen rpen = new Pen(avColor, ringW))
                            g.DrawPath(rpen, rp);
                    }
                    else
                    {
                        using (GraphicsPath ap = Gfx.Round(avR, rad))
                        using (SolidBrush ab = new SolidBrush(avColor))
                            g.FillPath(ab, ap);
                        string initial = Initial(m.Project);
                        using (SolidBrush ib = new SolidBrush(Palette.InkOn(avColor)))
                        using (StringFormat cf = new StringFormat(StringFormat.GenericTypographic))
                        {
                            cf.Alignment = StringAlignment.Center; cf.LineAlignment = StringAlignment.Center;
                            using (Font f = Fonts.Strong(18 * k))
                                g.DrawString(initial, f, ib, avR, cf);
                        }
                    }
                    float bd = 20 * k;
                    RectangleF badge = new RectangleF(avR.Right - bd * 0.62f, avR.Bottom - bd * 0.62f, bd, bd);
                    using (SolidBrush rb = new SolidBrush(p.Surface))
                        g.FillEllipse(rb, RectangleF.Inflate(badge, 2 * k, 2 * k));
                    using (SolidBrush kb = new SolidBrush(kindColor))
                        g.FillEllipse(kb, badge);
                    Gfx.DrawKindGlyph(g, m.Kind, badge, Palette.InkOn(kindColor), k);

                    // ---------- text rows ----------
                    float tx = S.X + textX;
                    float row1 = S.Y + ip, row2 = row1 + 20 * k, row3 = row2 + 20 * k;
                    string proj = string.IsNullOrEmpty(m.Project) ? "Claude Code" : m.Project;
                    SizeF pw = mg.MeasureString(proj, strong14, PointF.Empty, StringFormat.GenericTypographic);
                    float projW = Math.Min(pw.Width + 2, textW * 0.7f);
                    using (SolidBrush tb = new SolidBrush(p.Text))
                        g.DrawString(proj, strong14, tb, new RectangleF(tx, row1, projW, 20 * k), sfLine);
                    if (!string.IsNullOrEmpty(m.Branch))
                    {
                        using (SolidBrush mb = new SolidBrush(p.Muted))
                            g.DrawString(m.Branch, cap12, mb, new RectangleF(tx + projW + 8 * k, row1, textW - projW - 8 * k, 20 * k), sfLine);
                    }
                    using (SolidBrush hb = new SolidBrush(kindColor))
                    using (Font hf = KindInfo.NeedsYou(m.Kind) ? (Font)strong14.Clone() : (Font)body14.Clone())
                        g.DrawString(m.Headline ?? "", hf, hb, new RectangleF(tx, row2, textW + closeS, 20 * k), sfLine);
                    if (hasSession)
                    {
                        using (SolidBrush mb = new SolidBrush(p.Muted))
                            g.DrawString(Clean(m.SessionLine, 120), cap12, mb, new RectangleF(tx, row3, textW + closeS, 16 * k), sfLine);
                    }

                    // ---------- close ----------
                    RectangleF cr = new RectangleF(S.Right - ip + 2 * k - closeS, S.Y + 8 * k, closeS, closeS);
                    lay.Close = Rectangle.Round(cr);
                    if (hover == HoverClose)
                        using (GraphicsPath hp = Gfx.Round(cr, ctl))
                        using (SolidBrush hb = new SolidBrush(p.BtnHover))
                            g.FillPath(hb, hp);
                    using (Pen xp = new Pen(p.Muted, 1.3f * k))
                    {
                        float cx = cr.X + cr.Width / 2, cy = cr.Y + cr.Height / 2, d = 4 * k;
                        xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                        g.DrawLine(xp, cx - d, cy - d, cx + d, cy + d);
                        g.DrawLine(xp, cx - d, cy + d, cx + d, cy - d);
                    }

                    // ---------- detail panel ----------
                    if (hasDetail)
                    {
                        RectangleF pr = new RectangleF(S.X + panelX, S.Y + panelTop, panelW, panelH);
                        using (GraphicsPath pp = Gfx.Round(pr, ctl))
                        {
                            using (SolidBrush pb = new SolidBrush(p.Panel)) g.FillPath(pb, pp);
                            using (Pen ppn = new Pen(p.PanelStroke, 1f)) g.DrawPath(ppn, pp);
                        }
                        float iy = pr.Y + 8 * k;
                        if (!string.IsNullOrEmpty(m.DetailLabel))
                        {
                            using (SolidBrush lb = new SolidBrush(p.Muted))
                                g.DrawString(Clean(m.DetailLabel, 60), capStrong12, lb, new RectangleF(pr.X + 10 * k, iy, pr.Width - 20 * k, 16 * k), sfLine);
                            iy += 18 * k;
                        }
                        using (SolidBrush db = new SolidBrush(p.Text))
                            g.DrawString(detail, mono12, db, new RectangleF(pr.X + 10 * k, iy, panelInner, bodyH), sfWrap);
                    }

                    // ---------- buttons ----------
                    if (hasButtons)
                    {
                        lay.Buttons = new Rectangle[btnW.Length];
                        float bx = S.X + ip;
                        for (int i = 0; i < btnW.Length; i++)
                        {
                            RectangleF br = new RectangleF(bx, S.Y + btnTop, btnW[i], btnH);
                            lay.Buttons[i] = Rectangle.Round(br);
                            bool primary = i == 0;
                            bool hot = hover == i;
                            Color fill = primary ? (hot ? p.AccentHover : p.Accent) : (hot ? p.BtnHover : p.Btn);
                            Color ink = primary ? p.AccentInk : p.Text;
                            using (GraphicsPath bp = Gfx.Round(br, ctl))
                            {
                                using (SolidBrush fb = new SolidBrush(fill)) g.FillPath(fb, bp);
                                if (!primary || p.HighContrast)
                                    using (Pen bpn = new Pen(p.BtnStroke, 1f)) g.DrawPath(bpn, bp);
                            }
                            using (SolidBrush inb = new SolidBrush(ink))
                            using (StringFormat cf = new StringFormat(StringFormat.GenericTypographic))
                            {
                                cf.Alignment = StringAlignment.Center; cf.LineAlignment = StringAlignment.Center;
                                g.DrawString(m.Buttons[i], strong14, inb, br, cf);
                            }
                            bx += btnW[i] + 8 * k;
                        }
                        if (!string.IsNullOrEmpty(m.Hint))
                        {
                            using (SolidBrush mb = new SolidBrush(p.Muted))
                            using (StringFormat rf = new StringFormat(StringFormat.GenericTypographic))
                            {
                                rf.Alignment = StringAlignment.Far; rf.LineAlignment = StringAlignment.Center;
                                rf.FormatFlags |= StringFormatFlags.NoWrap; rf.Trimming = StringTrimming.EllipsisCharacter;
                                g.DrawString(m.Hint, cap12, mb, new RectangleF(bx, S.Y + btnTop, S.Right - ip - bx, btnH), rf);
                            }
                        }
                    }
                }
                return bmp;
            }
        }

        static string Initial(string project)
        {
            if (string.IsNullOrEmpty(project)) return "C";
            foreach (char c in project) if (char.IsLetterOrDigit(c)) return char.ToUpperInvariant(c).ToString();
            return "C";
        }

        /// <summary>Single-run text: control characters out, tabs expanded, length capped. Newlines are kept.</summary>
        public static string Clean(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(Math.Min(s.Length, max + 1));
            foreach (char c in s)
            {
                if (sb.Length >= max) { sb.Append('\u2026'); break; }
                if (c == '\r') continue;
                if (c == '\t') { sb.Append("  "); continue; }
                if (c == '\n') { sb.Append('\n'); continue; }
                if (char.IsControl(c)) continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }
    }

    internal static class Gfx
    {
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            float d = Math.Max(0.01f, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static int Hash(string s)
        {
            unchecked
            {
                int h = 17;
                foreach (char c in s) h = h * 31 + c;
                return h & 0x7FFFFFFF;
            }
        }

        /// <summary>A pleasant, stable color for a hash: hue from the hash, fixed saturation/lightness per theme.</summary>
        public static Color FromHue(int hash, bool light)
        {
            double h = (hash % 360) / 360.0, s = 0.55, l = light ? 0.38 : 0.45;
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s, pp = 2 * l - q;
            return Color.FromArgb(255, Channel(pp, q, h + 1.0 / 3), Channel(pp, q, h), Channel(pp, q, h - 1.0 / 3));
        }

        static int Channel(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            double v = t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
            return (int)Math.Round(v * 255);
        }

        /// <summary>Small shape inside the status badge. Shapes differ per kind, so color is never the only signal.</summary>
        public static void DrawKindGlyph(Graphics g, CardKind kind, RectangleF b, Color ink, float k)
        {
            float cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2, u = b.Width / 20f;
            using (Pen pen = new Pen(ink, 1.7f * u))
            using (SolidBrush br = new SolidBrush(ink))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case CardKind.Done:
                        g.DrawLines(pen, new PointF[] { new PointF(cx - 4 * u, cy + 0.2f * u), new PointF(cx - 1.2f * u, cy + 3 * u), new PointF(cx + 4.2f * u, cy - 3 * u) });
                        break;
                    case CardKind.Error:
                        g.DrawLine(pen, cx - 3.2f * u, cy - 3.2f * u, cx + 3.2f * u, cy + 3.2f * u);
                        g.DrawLine(pen, cx - 3.2f * u, cy + 3.2f * u, cx + 3.2f * u, cy - 3.2f * u);
                        break;
                    case CardKind.Plan:
                        for (int i = -1; i <= 1; i++) g.DrawLine(pen, cx - 4 * u, cy + i * 3.4f * u, cx + 4 * u, cy + i * 3.4f * u);
                        break;
                    case CardKind.Waiting:
                        for (int i = -1; i <= 1; i++) g.FillEllipse(br, cx + i * 4 * u - 1.4f * u, cy - 1.4f * u, 2.8f * u, 2.8f * u);
                        break;
                    case CardKind.Question:
                        using (Font f = Fonts.Strong(13 * u))
                        using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                        {
                            sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                            g.DrawString("?", f, br, b, sf);
                        }
                        break;
                    case CardKind.Info:
                        g.FillEllipse(br, cx - 1.3f * u, cy - 5 * u, 2.6f * u, 2.6f * u);
                        g.DrawLine(pen, cx, cy - 1 * u, cx, cy + 5 * u);
                        break;
                    default: // Permission: exclamation mark
                        g.DrawLine(pen, cx, cy - 5 * u, cx, cy + 1.2f * u);
                        g.FillEllipse(br, cx - 1.4f * u, cy + 3 * u, 2.8f * u, 2.8f * u);
                        break;
                }
            }
        }
    }
}
