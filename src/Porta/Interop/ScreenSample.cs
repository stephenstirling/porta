using System.Runtime.InteropServices;
using Porta.Models;

namespace Porta.Interop;

/// <summary>
/// The colours behind the menu, read just before it opens for "Keep text readable on bright backgrounds": the area is
/// shrunk by Windows into <see cref="Grid"/> x <see cref="Grid"/> averaged patches, kept in memory only and never saved
/// or sent. Plain GDI, so Windows shows no screen-capture border. Null when the screen can't be read.
/// </summary>
internal static class ScreenSample
{
    public const int Grid = 16;

    public static Rgb[]? Behind(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0) return null;
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return null;
        IntPtr memory = IntPtr.Zero, bitmap = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            memory = CreateCompatibleDC(screen);
            var info = new BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = Grid, biHeight = -Grid, biPlanes = 1, biBitCount = 32,
            };
            bitmap = CreateDIBSection(screen, ref info, 0, out var bits, IntPtr.Zero, 0);
            if (memory == IntPtr.Zero || bitmap == IntPtr.Zero || bits == IntPtr.Zero) return null;
            old = SelectObject(memory, bitmap);
            SetStretchBltMode(memory, HALFTONE); // averages each patch, rather than picking single pixels
            SetBrushOrgEx(memory, 0, 0, IntPtr.Zero);
            if (!StretchBlt(memory, 0, 0, Grid, Grid, screen, x, y, width, height, SRCCOPY)) return null;
            GdiFlush();

            var pixels = new int[Grid * Grid];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return pixels.Select(p => new Rgb((byte)(p >> 16), (byte)(p >> 8), (byte)p)).ToArray();
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(memory, old);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private const int HALFTONE = 4;
    private const uint SRCCOPY = 0x00CC0020;

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr previous);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr dest, int xDest, int yDest, int wDest, int hDest, IntPtr src, int xSrc, int ySrc, int wSrc, int hSrc, uint rop);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
