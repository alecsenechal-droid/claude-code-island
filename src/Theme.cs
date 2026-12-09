using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClaudeIsland
{
    /// <summary>
    /// Colors from the Windows 11 / Fluent palette (status fills, flyout surface, text ramp),
    /// resolved for light, dark, or Windows high-contrast mode.
    /// </summary>
    internal sealed class Palette
    {
        public bool Light;
        public Color Surface, Stroke, Text, Muted, Panel, PanelStroke;
        public Color Btn, BtnHover, BtnStroke, Accent, AccentHover, AccentInk;
        public Color Attention, Success, Critical, Neutral;
        public bool HighContrast;

        public Color KindColor(CardKind k)
        {
            switch (k)
            {
                case CardKind.Done: return Success;
                case CardKind.Error: return Critical;
                case CardKind.Waiting: return Neutral;
                default: return Attention; // Permission, Question, Plan, Info: "needs your attention"
            }
        }

        /// <summary>Text color to put on top of a filled color (white or near-black, whichever reads better).</summary>
        public static Color InkOn(Color fill)
        {
            double lum = (0.2126 * fill.R + 0.7152 * fill.G + 0.0722 * fill.B) / 255.0;
            return lum > 0.55 ? Color.FromArgb(255, 26, 26, 26) : Color.White;
        }

        public static Palette Resolve(string themeSetting)
        {
            bool light = !string.Equals(themeSetting, "dark", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(themeSetting, "auto", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(themeSetting))
                light = SystemUsesLightApps();

            Palette p = new Palette();
            p.Light = light;
            Color accent = SystemAccent(light);

            if (SystemInformation.HighContrast)
            {
                // Respect the user's contrast theme: only system colors, no translucency.
                p.HighContrast = true;
                p.Surface = SystemColors.Window; p.Stroke = SystemColors.WindowText;
                p.Text = SystemColors.WindowText; p.Muted = SystemColors.WindowText;
                p.Panel = SystemColors.Window; p.PanelStroke = SystemColors.WindowText;
                p.Btn = SystemColors.ButtonFace; p.BtnHover = SystemColors.Highlight; p.BtnStroke = SystemColors.WindowText;
                p.Accent = SystemColors.Highlight; p.AccentHover = SystemColors.Highlight; p.AccentInk = SystemColors.HighlightText;
                p.Attention = SystemColors.Highlight; p.Success = SystemColors.WindowText;
                p.Critical = SystemColors.WindowText; p.Neutral = SystemColors.WindowText;
                return p;
            }

            if (light)
            {
                p.Surface = Color.FromArgb(255, 249, 249, 249);
                p.Stroke = Color.FromArgb(26, 0, 0, 0);
                p.Text = Color.FromArgb(255, 26, 26, 26);              // TextFillColorPrimary (#E4000000 over white)
                p.Muted = Color.FromArgb(158, 0, 0, 0);                // TextFillColorSecondary #9E000000
                p.Panel = Color.FromArgb(255, 240, 240, 240);
                p.PanelStroke = Color.FromArgb(15, 0, 0, 0);
                p.Btn = Color.FromArgb(255, 254, 254, 254);
                p.BtnHover = Color.FromArgb(255, 245, 245, 245);
                p.BtnStroke = Color.FromArgb(26, 0, 0, 0);
                p.Attention = Color.FromArgb(255, 0, 95, 183);         // SystemFillColorAttention
                p.Success = Color.FromArgb(255, 15, 123, 15);          // SystemFillColorSuccess
                p.Critical = Color.FromArgb(255, 196, 43, 28);         // SystemFillColorCritical
                p.Neutral = Color.FromArgb(255, 110, 110, 110);
            }
            else
            {
                p.Surface = Color.FromArgb(255, 44, 44, 44);
                p.Stroke = Color.FromArgb(38, 255, 255, 255);
                p.Text = Color.FromArgb(255, 255, 255, 255);
                p.Muted = Color.FromArgb(197, 255, 255, 255);          // TextFillColorSecondary #C5FFFFFF
                p.Panel = Color.FromArgb(255, 36, 36, 36);
                p.PanelStroke = Color.FromArgb(20, 255, 255, 255);
                p.Btn = Color.FromArgb(255, 56, 56, 56);
                p.BtnHover = Color.FromArgb(255, 66, 66, 66);
                p.BtnStroke = Color.FromArgb(24, 255, 255, 255);
                p.Attention = Color.FromArgb(255, 96, 205, 255);
                p.Success = Color.FromArgb(255, 108, 203, 95);
                p.Critical = Color.FromArgb(255, 255, 153, 164);
                p.Neutral = Color.FromArgb(255, 160, 160, 160);
            }
            p.Accent = accent;
            p.AccentHover = Blend(accent, light ? Color.Black : Color.White, 0.12);
            p.AccentInk = InkOn(accent);
            return p;
        }

        static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb(255,
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        static bool SystemUsesLightApps()
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0);
                return v is int && (int)v == 1;
            }
            catch { return false; }
        }

        /// <summary>The user's Windows accent color (DWM stores it as ABGR), lightened/darkened to stay readable.</summary>
        static Color SystemAccent(bool light)
        {
            Color fallback = light ? Color.FromArgb(255, 0, 95, 184) : Color.FromArgb(255, 76, 194, 255);
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
                if (!(v is int)) return fallback;
                uint abgr = unchecked((uint)(int)v);
                Color c = Color.FromArgb(255, (int)(abgr & 0xFF), (int)((abgr >> 8) & 0xFF), (int)((abgr >> 16) & 0xFF));
                // Keep buttons legible against the surface: pull toward the Fluent default if too extreme.
                double lum = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
                if (light && lum > 0.6) c = Blend(c, Color.Black, 0.35);
                if (!light && lum < 0.3) c = Blend(c, Color.White, 0.35);
                return c;
            }
            catch { return fallback; }
        }
    }

    /// <summary>Fluent type ramp: Segoe UI Variable (semibold for emphasis), Cascadia/Consolas for code.</summary>
    internal static class Fonts
    {
        static string ui, uiStrong, mono;

        static HashSet<string> Installed()
        {
            HashSet<string> have = new HashSet<string>();
            foreach (FontFamily f in FontFamily.Families) have.Add(f.Name);
            return have;
        }

        static string First(HashSet<string> have, string[] options, string last)
        {
            foreach (string o in options) if (have.Contains(o)) return o;
            return last;
        }

        static void Init()
        {
            if (ui != null) return;
            HashSet<string> have = Installed();
            ui = First(have, new string[] { "Segoe UI Variable Text", "Segoe UI" }, "Arial");
            uiStrong = First(have, new string[] { "Segoe UI Variable Text Semibold", "Segoe UI Semibold", "Segoe UI Variable Text", "Segoe UI" }, "Arial");
            mono = First(have, new string[] { "Cascadia Mono", "Cascadia Code", "Consolas" }, "Courier New");
        }

        public static Font Body(float px) { Init(); return new Font(ui, px, FontStyle.Regular, GraphicsUnit.Pixel); }
        public static Font Strong(float px) { Init(); return new Font(uiStrong, px, FontStyle.Regular, GraphicsUnit.Pixel); }
        public static Font Mono(float px) { Init(); return new Font(mono, px, FontStyle.Regular, GraphicsUnit.Pixel); }
    }
}
