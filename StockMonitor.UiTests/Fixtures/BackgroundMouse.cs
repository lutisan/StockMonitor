using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;

namespace StockMonitor.UiTests.Fixtures;

/// <summary>
/// Clicks a WPF element by posting mouse messages straight to its window. WPF reads mouse input from window
/// messages, so the click works while the window is in the background and the real cursor never moves.
/// Used for Syncfusion <c>TabItemExt</c>, whose automation peer offers no working selection or invoke pattern.
/// </summary>
internal static class BackgroundMouse
{
    private const uint WmMouseMove = 0x0200;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const int MkLButton = 0x0001;
    private static readonly IntPtr DpiAwarenessPerMonitorV2 = new(-4);

    /// <summary>Posts a left click at the center of <paramref name="element"/> to the top-level window <paramref name="hwnd"/>.</summary>
    public static void PostLeftClick(IntPtr hwnd, AutomationElement element)
    {
        // Read the element bounds and convert them in physical pixels, matching what the DPI-aware app expects.
        IntPtr previousDpiContext = SetThreadDpiAwarenessContext(DpiAwarenessPerMonitorV2);
        try
        {
            System.Drawing.Rectangle bounds = element.BoundingRectangle;
            Point32 point = new() { X = bounds.Left + (bounds.Width / 2), Y = bounds.Top + (bounds.Height / 2) };
            if (!ScreenToClient(hwnd, ref point))
            {
                throw new InvalidOperationException("ScreenToClient failed.");
            }

            IntPtr lParam = (IntPtr)((point.Y << 16) | (point.X & 0xFFFF));
            PostMessage(hwnd, WmMouseMove, IntPtr.Zero, lParam);
            PostMessage(hwnd, WmLButtonDown, (IntPtr)MkLButton, lParam);
            PostMessage(hwnd, WmLButtonUp, IntPtr.Zero, lParam);
        }
        finally
        {
            if (previousDpiContext != IntPtr.Zero)
            {
                SetThreadDpiAwarenessContext(previousDpiContext);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ScreenToClient(IntPtr hwnd, ref Point32 point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
}
