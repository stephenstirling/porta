using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Porta.Services;

/// <summary>Gets the real Windows icon for an app, file or shortcut, the same one Explorer shows.</summary>
public static class ShellIcons
{
    public sealed record Pixels(byte[] Bgra, int Width, int Height);

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHCreateItemFromParsingName")]
    private static extern int CreateShellItem(string path, IntPtr pbc, [In] ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    private interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid handler, ref Guid riid, out IntPtr result);
        void GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(int form, [MarshalAs(UnmanagedType.LPWStr)] out string? name);
    }

    /// <summary>The name Windows shows for an app, file or folder. Null when Windows doesn't know it. Call from an STA thread.</summary>
    public static string? NameOf(string parsingName)
    {
        var iid = typeof(IShellItem).GUID;
        if (CreateShellItem(parsingName, IntPtr.Zero, ref iid, out var item) != 0) return null;
        try { return item.GetDisplayName(0, out var name) == 0 && !string.IsNullOrWhiteSpace(name) ? name : null; }
        finally { Marshal.ReleaseComObject(item); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, biClrImportant;
        public uint c0, c1, c2, c3; // room for colour masks
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, [In] ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(IntPtr h, int c, out BITMAP bm);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, [Out] byte[] bits, ref BITMAPINFO bmi, uint usage);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    private const int SIIGBF_ICONONLY = 0x4, SIIGBF_THUMBNAILONLY = 0x8, SIIGBF_CROPTOSQUARE = 0x20;

    /// <summary>
    /// File Explorer's preview of a file (a photo, a video frame, a document's first page), cropped to a square of
    /// exactly <paramref name="size"/> pixels. Null when the file has none, so its row keeps the normal icon. Windows
    /// reads the file to make it: call only on the shared shell thread (<see cref="Sta.Shell{T}"/>).
    /// </summary>
    internal static Pixels? GetThumbnailPixels(string path, int size) => GetPixels(path, size, SIIGBF_THUMBNAILONLY | SIIGBF_CROPTOSQUARE);

    /// <summary>The whole picture, at most this many pixels across.</summary>
    internal static Pixels? GetWholeThumbnail(string path, int size) => GetPixels(path, size, SIIGBF_THUMBNAILONLY);

    /// <summary>
    /// The same for a tile that isn't square: the whole picture just large enough to fill it, cut to its shape. The first,
    /// small answer gives the picture's proportions. Call only on the shared shell thread.
    /// </summary>
    internal static Pixels? GetTilePixels(string path, int width, int height)
    {
        int box = 2 * Math.Max(width, height);
        var whole = GetPixels(path, box, SIIGBF_THUMBNAILONLY);
        if (whole is null) return null;
        double grow = Math.Max((double)width / whole.Width, (double)height / whole.Height);
        int exact = Math.Min(1024, (int)Math.Ceiling(Math.Max(whole.Width, whole.Height) * grow));
        // A picture smaller than the box came back at its own size, and isn't made larger here.
        if (exact != box && (exact < box || Math.Max(whole.Width, whole.Height) >= box - 1)) whole = GetPixels(path, exact, SIIGBF_THUMBNAILONLY) ?? whole;
        var (x, y, w, h) = Porta.Models.RecentPictures.Crop(whole.Width, whole.Height, width, height);
        var cut = new byte[w * h * 4];
        for (int row = 0; row < h; row++) Array.Copy(whole.Bgra, ((y + row) * whole.Width + x) * 4, cut, row * w * 4, w * 4);
        return new Pixels(cut, w, h);
    }

    /// <summary>Call from an STA thread. Returns null if Windows has no icon for the path.</summary>
    internal static Pixels? GetPixels(string parsingName, int size, int flags = SIIGBF_ICONONLY)
    {
        IntPtr hbmp = IntPtr.Zero;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var factory) != 0) return null;
            int hr = factory.GetImage(new SIZE { cx = size, cy = size }, flags, out hbmp);
            Marshal.ReleaseComObject(factory);
            if (hr != 0 || hbmp == IntPtr.Zero) return null;

            GetObject(hbmp, Marshal.SizeOf<BITMAP>(), out var bm);
            int w = bm.bmWidth, h = bm.bmHeight;
            var info = new BITMAPINFO
            {
                biSize = 40, biWidth = w, biHeight = -h, // negative = top-down rows
                biPlanes = 1, biBitCount = 32, biCompression = 0,
            };
            var data = new byte[w * h * 4];
            var hdc = GetDC(IntPtr.Zero);
            GetDIBits(hdc, hbmp, 0, (uint)h, data, ref info, 0);
            ReleaseDC(IntPtr.Zero, hdc);

            // Some older icons come back with no alpha at all; make them opaque instead of invisible.
            bool anyAlpha = false;
            for (int i = 3; i < data.Length; i += 4) if (data[i] != 0) { anyAlpha = true; break; }
            if (!anyAlpha) for (int i = 3; i < data.Length; i += 4) data[i] = 255;

            Premultiply(data);
            return new Pixels(data, w, h);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hbmp != IntPtr.Zero) DeleteObject(hbmp);
        }
    }

    /// <summary>
    /// Windows hands the icon over with straight alpha (each edge pixel's full colour plus how see-through it is), but
    /// WinUI's bitmaps take premultiplied alpha (the colour already scaled by it). Without this the soft edge pixels
    /// show at full colour and the outline looks hard and rough.
    /// </summary>
    public static void Premultiply(byte[] bgra)
    {
        for (int i = 0; i < bgra.Length; i += 4)
        {
            int a = bgra[i + 3];
            if (a == 255) continue;
            bgra[i] = (byte)((bgra[i] * a + 127) / 255);
            bgra[i + 1] = (byte)((bgra[i + 1] * a + 127) / 255);
            bgra[i + 2] = (byte)((bgra[i + 2] * a + 127) / 255);
        }
    }

    /// <summary>Call on the UI thread.</summary>
    internal static WriteableBitmap ToBitmap(Pixels px)
    {
        var bitmap = new WriteableBitmap(px.Width, px.Height);
        using (var stream = bitmap.PixelBuffer.AsStream())
        {
            stream.Write(px.Bgra, 0, px.Bgra.Length);
        }
        bitmap.Invalidate();
        return bitmap;
    }
}
