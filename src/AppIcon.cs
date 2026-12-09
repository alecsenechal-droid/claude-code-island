using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ClaudeIsland
{
    /// <summary>
    /// The Claude logo shown on the cards. It is NOT shipped in this repository: it is read at runtime from the
    /// user's own installed Claude desktop app (the icon Windows shows in the Start menu). If that app is not
    /// installed, or the icon cannot be read, cards fall back to the project's colored initial.
    /// </summary>
    internal static class AppIcon
    {
        // Claude desktop is an MSIX app; this is its Application User Model ID (publisher id + app id).
        const string AppUserModelId = "Claude_pzs8sxrjxfjjc!Claude";

        public static bool Enabled = true;     // previews turn it off so that no logo is ever committed to the repo

        static Bitmap cached;
        static bool tried;

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(Native.SIZE size, int flags, out IntPtr hbitmap);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public short bmPlanes, bmBitsPixel; public IntPtr bmBits; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, out IShellItemImageFactory ppv);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int cb, ref BITMAP bm);

        /// <summary>The logo as a 128 px bitmap with alpha, or null. The caller must not dispose it.</summary>
        public static Bitmap Get()
        {
            if (!Enabled) return null;
            if (tried) return cached;
            tried = true;
            try { cached = Load(128); }
            catch (Exception) { cached = null; }
            return cached;
        }

        static Bitmap Load(int px)
        {
            Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
            IShellItemImageFactory factory;
            SHCreateItemFromParsingName("shell:AppsFolder\\" + AppUserModelId, IntPtr.Zero, ref iid, out factory);
            Native.SIZE size = new Native.SIZE(); size.cx = px; size.cy = px;
            IntPtr hbm;
            // SIIGBF_BIGGERSIZEOK (1) | SIIGBF_ICONONLY (4): the app's icon, never a thumbnail of its content
            int hr = factory.GetImage(size, 1 | 4, out hbm);
            if (hr != 0 || hbm == IntPtr.Zero) return null;
            try
            {
                BITMAP bm = new BITMAP();
                if (GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), ref bm) == 0 || bm.bmBits == IntPtr.Zero || bm.bmBitsPixel != 32) return null;
                using (Bitmap raw = new Bitmap(bm.bmWidth, bm.bmHeight, bm.bmWidthBytes, PixelFormat.Format32bppPArgb, bm.bmBits))
                {
                    Bitmap result = new Bitmap(bm.bmWidth, bm.bmHeight, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(result))
                    {
                        g.Clear(Color.Transparent);
                        g.DrawImage(raw, 0, 0, bm.bmWidth, bm.bmHeight);
                    }
                    result.RotateFlip(RotateFlipType.RotateNoneFlipY);      // DIB sections are stored bottom-up
                    return result;
                }
            }
            finally { Native.DeleteObject(hbm); }
        }
    }
}
