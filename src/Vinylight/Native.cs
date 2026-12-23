using System.Runtime.InteropServices;

namespace Vinylight;

internal static partial class Native
{
    public const int WsExTopmost = 0x8, WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExLayered = 0x80000, WsExNoActivate = 0x8000000;
    public const int GwlExStyle = -20;
    public const uint SwpNoSize = 1, SwpNoMove = 2, SwpNoZOrder = 4, SwpNoActivate = 0x10, SwpNoOwnerZOrder = 0x200;
    public const int WsChild = 0x40000000, WsVisible = 0x10000000, WsPopup = unchecked((int)0x80000000);
    public const uint SpiSetDeskWallpaper = 0x14, SpiGetDeskWallpaper = 0x73;
    public const uint ModAlt = 1, ModControl = 2;
    public const int WmHotkey = 0x312;
    public const uint UlwAlpha = 2;
    public static readonly nint HwndTopmost = -1, HwndBottom = 1;

    /// <summary>Puts a window in front of all others or behind them.</summary>
    public static void Place(nint hwnd, bool front) =>
        SetWindowPos(hwnd, front ? HwndTopmost : HwndBottom, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);

    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Size { public int Cx, Cy; }
    [StructLayout(LayoutKind.Sequential)] public struct Edges { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BlendFunction { public byte Op, Flags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapInfoHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [LibraryImport("user32", EntryPoint = "GetWindowLongPtrW")] public static partial nint GetWindowLongPtr(nint hwnd, int index);
    [LibraryImport("user32", EntryPoint = "SetWindowLongPtrW")] public static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindowVisible(nint hwnd);
    [LibraryImport("user32", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)] public static partial nint FindWindowEx(nint parent, nint after, string? className, string? title);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetWindowRect(nint hwnd, out Edges edges);
    [LibraryImport("user32", EntryPoint = "SendMessageTimeoutW")] public static partial nint SendMessageTimeout(nint hwnd, uint message, nint wParam, nint lParam, uint flags, uint milliseconds, out nint result);
    [LibraryImport("user32", EntryPoint = "SystemParametersInfoW")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SystemParametersInfo(uint action, uint param, nint value, uint flags);
    [LibraryImport("user32", EntryPoint = "SystemParametersInfoW", StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SystemParametersInfo(uint action, uint param, [Out] char[] text, uint flags);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetCursorPos(out Point point);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnregisterHotKey(nint hwnd, int id);
    [LibraryImport("user32", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UpdateLayeredWindow(nint hwnd, nint hdcDst, in Point dst, in Size size, nint hdcSrc, in Point src, uint key, in BlendFunction blend, uint flags);
    [LibraryImport("gdi32")] public static partial nint CreateCompatibleDC(nint hdc);
    [LibraryImport("gdi32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteDC(nint hdc);
    [LibraryImport("gdi32")] public static partial nint SelectObject(nint hdc, nint obj);
    [LibraryImport("gdi32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteObject(nint obj);
    [LibraryImport("gdi32")] public static partial nint CreateDIBSection(nint hdc, in BitmapInfoHeader info, uint usage, out nint bits, nint section, uint offset);
}
