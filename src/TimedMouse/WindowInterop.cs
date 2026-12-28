using System.Runtime.InteropServices;

namespace TimedMouse;

internal static class WindowInterop
{
    private const int GwlExStyle = -20;
    private const uint SpiGetWorkArea = 0x0030;
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private static readonly nint WsExTransparent = 0x00000020;
    private static readonly nint WsExToolWindow = 0x00000080;

    [StructLayout(LayoutKind.Sequential)]
    public struct PixelRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;

        public readonly int Height => Bottom - Top;
    }

    public static void MakeToolWindow(nint windowHandle)
    {
        var style = GetExtendedStyle(windowHandle);
        SetExtendedStyle(windowHandle, style | WsExToolWindow);
    }

    /// <summary>Temporarily lets a click aimed at our own reticle fall through to the app beneath.</summary>
    public static void SetClickThrough(nint windowHandle, bool enabled)
    {
        if (windowHandle == 0)
        {
            return;
        }

        var style = GetExtendedStyle(windowHandle);
        var updated = enabled ? style | WsExTransparent : style & ~WsExTransparent;
        if (updated != style)
        {
            SetExtendedStyle(windowHandle, updated);
        }
    }

    /// <summary>
    /// Restores a saved physical-pixel position when it still overlaps the
    /// virtual desktop; otherwise places the widget inside the primary work
    /// area. Native pixels are used because WPF Window.Left/Top are DIPs while
    /// screen metrics and saved positions must survive per-monitor DPI changes.
    /// </summary>
    public static void PlaceWindowOnStartup(nint windowHandle, int? savedLeftPx, int? savedTopPx)
    {
        if (windowHandle == 0 || !TryGetWindowRect(windowHandle, out var current))
        {
            return;
        }

        if (savedLeftPx is int savedLeft
            && savedTopPx is int savedTop
            && HasUsefulVirtualScreenOverlap(savedLeft, savedTop, current.Width, current.Height))
        {
            SetWindowPos(
                windowHandle,
                0,
                savedLeft,
                savedTop,
                0,
                0,
                SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder);
            return;
        }

        if (!SystemParametersInfo(SpiGetWorkArea, 0, out var workArea, 0))
        {
            return;
        }

        var dpi = GetDpiForWindow(windowHandle);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        var marginX = (int)Math.Round(56 * scale);
        var marginY = (int)Math.Round(140 * scale);

        var x = workArea.Right - current.Width - marginX;
        x = Math.Clamp(x, workArea.Left, Math.Max(workArea.Left, workArea.Right - current.Width));
        var y = workArea.Top + marginY;
        y = Math.Clamp(y, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - current.Height));

        SetWindowPos(
            windowHandle,
            0,
            x,
            y,
            0,
            0,
            SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder);
    }

    public static bool TryGetWindowRect(nint windowHandle, out PixelRect rect)
    {
        return GetWindowRect(windowHandle, out rect);
    }

    private static bool HasUsefulVirtualScreenOverlap(int left, int top, int width, int height)
    {
        var virtualLeft = GetSystemMetrics(SmXVirtualScreen);
        var virtualTop = GetSystemMetrics(SmYVirtualScreen);
        var virtualRight = virtualLeft + GetSystemMetrics(SmCxVirtualScreen);
        var virtualBottom = virtualTop + GetSystemMetrics(SmCyVirtualScreen);

        var overlapWidth = Math.Min(left + width, virtualRight) - Math.Max(left, virtualLeft);
        var overlapHeight = Math.Min(top + height, virtualBottom) - Math.Max(top, virtualTop);
        return overlapWidth >= 120 && overlapHeight >= 70;
    }

    private static nint GetExtendedStyle(nint windowHandle)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(windowHandle, GwlExStyle)
            : GetWindowLong32(windowHandle, GwlExStyle);
    }

    private static nint SetExtendedStyle(nint windowHandle, nint style)
    {
        return IntPtr.Size == 8
            ? SetWindowLongPtr64(windowHandle, GwlExStyle, style)
            : SetWindowLong32(windowHandle, GwlExStyle, style);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr64(nint windowHandle, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr64(nint windowHandle, int index, nint newStyle);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern nint GetWindowLong32(nint windowHandle, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern nint SetWindowLong32(nint windowHandle, int index, nint newStyle);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(
        uint action,
        uint parameter,
        out PixelRect rect,
        uint winIni);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint windowHandle);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint windowHandle, out PixelRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint windowHandle,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);
}
