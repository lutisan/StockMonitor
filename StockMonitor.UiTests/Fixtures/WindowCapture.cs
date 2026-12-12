using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StockMonitor.UiTests.Fixtures;

/// <summary>
/// Saves a top-level window as a PNG with Win32 <c>PrintWindow</c> (<c>PW_RENDERFULLCONTENT</c>).
/// Unlike a screen copy, the image holds only the window's own pixels, so other windows covering it,
/// the mouse cursor and tooltips never end up in the screenshot.
/// </summary>
internal static class WindowCapture
{
    private const uint PwRenderFullContent = 0x00000002;
    private const int DwmwaExtendedFrameBounds = 9;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private static readonly IntPtr DpiAwarenessPerMonitorV2 = new(-4);

    /// <summary>
    /// Renders the window <paramref name="hwnd"/> into <paramref name="filePath"/> at physical pixel size,
    /// cropped to its visible frame (without the invisible resize borders) and to its monitor's work area.
    /// </summary>
    public static void SaveAsPng(IntPtr hwnd, string filePath)
    {
        // Work in physical pixels even if the test host process is not DPI aware.
        IntPtr previousDpiContext = SetThreadDpiAwarenessContext(DpiAwarenessPerMonitorV2);
        try
        {
            if (!GetWindowRect(hwnd, out Rect32 windowRect))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "GetWindowRect failed.");
            }

            Rect32 visibleRect = DwmGetWindowAttribute(hwnd, DwmwaExtendedFrameBounds, out Rect32 frameRect, Marshal.SizeOf<Rect32>()) == 0
                ? frameRect
                : windowRect;

            // A maximized window reaches past its monitor; keep only what the user sees.
            MonitorInfo monitorInfo = new() { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(MonitorFromWindow(hwnd, MonitorDefaultToNearest), ref monitorInfo))
            {
                visibleRect = Intersect(visibleRect, monitorInfo.WorkArea);
            }

            int fullWidth = windowRect.Right - windowRect.Left;
            int fullHeight = windowRect.Bottom - windowRect.Top;
            BitmapSource fullImage = RenderWindow(hwnd, fullWidth, fullHeight);

            Int32Rect crop = new(
                visibleRect.Left - windowRect.Left,
                visibleRect.Top - windowRect.Top,
                visibleRect.Right - visibleRect.Left,
                visibleRect.Bottom - visibleRect.Top);

            // Drop the alpha channel: PrintWindow leaves it undefined, which would make parts of the PNG transparent.
            BitmapSource opaque = new FormatConvertedBitmap(new CroppedBitmap(fullImage, crop), PixelFormats.Bgr24, null, 0);

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
            PngBitmapEncoder encoder = new();
            encoder.Frames.Add(BitmapFrame.Create(opaque));
            using FileStream stream = File.Create(filePath);
            encoder.Save(stream);
        }
        finally
        {
            if (previousDpiContext != IntPtr.Zero)
            {
                SetThreadDpiAwarenessContext(previousDpiContext);
            }
        }
    }

    private static BitmapSource RenderWindow(IntPtr hwnd, int width, int height)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memoryDc = CreateCompatibleDC(screenDc);
        IntPtr bitmap = CreateCompatibleBitmap(screenDc, width, height);
        IntPtr previousObject = SelectObject(memoryDc, bitmap);
        try
        {
            if (!PrintWindow(hwnd, memoryDc, PwRenderFullContent))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "PrintWindow failed.");
            }

            SelectObject(memoryDc, previousObject);
            BitmapSource image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memoryDc);
            _ = ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static Rect32 Intersect(Rect32 a, Rect32 b) => new()
    {
        Left = Math.Max(a.Left, b.Left),
        Top = Math.Max(a.Top, b.Top),
        Right = Math.Min(a.Right, b.Right),
        Bottom = Math.Min(a.Bottom, b.Bottom)
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect32 MonitorArea;
        public Rect32 WorkArea;
        public uint Flags;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect32 rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out Rect32 value, int size);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr gdiObject);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr gdiObject);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);
}
