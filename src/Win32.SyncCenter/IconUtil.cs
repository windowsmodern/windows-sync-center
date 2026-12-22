using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Win32.SyncCenter;

namespace Win32.SyncCenter
{
    public static class IconUtil
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "PrivateExtractIconsW")]
        private static extern uint PrivateExtractIcons(string lpszFile, int nIconIndex, int cxIcon, int cyIcon, IntPtr[] phicon, uint[] piconid, uint nIcons, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Bitmap ToBitmap(IntPtr hIcon, int size)
        {
            if (hIcon == IntPtr.Zero) return null;
            try
            {
                using (var icon = Icon.FromHandle(hIcon))
                using (var source = icon.ToBitmap())
                {
                    if (source.Width == size && source.Height == size) return new Bitmap(source);
                    var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(result))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        g.DrawImage(source, new Rectangle(0, 0, size, size));
                    }
                    return result;
                }
            }
            catch { return null; }
        }

        public static Bitmap TryLoadFromIconLocation(string location)
        {
            return TryLoadFromIconLocation(location, 16);
        }

        public static Bitmap TryLoadFromIconLocation(string location, int size)
        {
            if (string.IsNullOrEmpty(location)) return null;
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(location.Trim());
                string file = expanded;
                int index = 0;
                int comma = expanded.LastIndexOf(',');
                if (comma > 0)
                {
                    string idxText = expanded.Substring(comma + 1).Trim();
                    int parsed;
                    if (int.TryParse(idxText, out parsed))
                    {
                        index = parsed;
                        file = expanded.Substring(0, comma).Trim().Trim('"');
                    }
                }
                if (size > 16)
                {
                    // PrivateExtractIconsW is used for the modern, multi-resolution icon path.
                    // Keep Windows XP on the legacy ExtractIconEx behaviour it shipped with.
                    if (Environment.OSVersion.Version.Major >= 6)
                    try
                    {
                        var requested = new IntPtr[1];
                        var resourceIds = new uint[1];
                        uint requestedCount = PrivateExtractIcons(file, index, size, size, requested, resourceIds, 1, 0);
                        if (requestedCount > 0 && requested[0] != IntPtr.Zero)
                        {
                            try { return ToBitmap(requested[0], size); }
                            finally { DestroyIcon(requested[0]); }
                        }
                    }
                    catch { }
                    var large = new IntPtr[1];
                    uint largeCount = ExtractIconEx(file, index, large, null, 1);
                    if (largeCount == 0 || large[0] == IntPtr.Zero) return null;
                    try { return ToBitmap(large[0], size); }
                    finally { DestroyIcon(large[0]); }
                }
                var small = new IntPtr[1];
                uint count = ExtractIconEx(file, index, null, small, 1);
                if (count == 0 || small[0] == IntPtr.Zero)
                {
                    var large = new IntPtr[1];
                    count = ExtractIconEx(file, index, large, null, 1);
                    if (count == 0 || large[0] == IntPtr.Zero) return null;
                    try { return ToBitmap(large[0], 16); }
                    finally { DestroyIcon(large[0]); }
                }
                try { return ToBitmap(small[0], 16); }
                finally { DestroyIcon(small[0]); }
            }
            catch { return null; }
        }

        /// <summary>Returns a bitmap only when the source icon itself is at least the requested size.</summary>
        public static Bitmap ToBitmapIfNativeSize(IntPtr hIcon, int size)
        {
            if (hIcon == IntPtr.Zero) return null;
            try
            {
                using (var icon = Icon.FromHandle(hIcon))
                using (var source = icon.ToBitmap())
                {
                    if (source.Width < size || source.Height < size) return null;
                    if (source.Width == size && source.Height == size) return new Bitmap(source);
                    return ToBitmap(hIcon, size);
                }
            }
            catch { return null; }
        }

        public static Bitmap GetFallbackBitmap()
        {
            return GetFallbackBitmap(16);
        }

        public static Bitmap GetFallbackBitmap(int size)
        {
            try { return ToBitmap(SystemIcons.Application.Handle, size); }
            catch { return new Bitmap(size, size); }
        }
    }
}
