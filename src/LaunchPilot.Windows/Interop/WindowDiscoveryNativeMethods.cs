using System.Runtime.InteropServices;

namespace LaunchPilot.Windows.Interop;

internal static class WindowDiscoveryNativeMethods
{
    internal const uint GwOwner = 4;
    internal const int GwlExStyle = -20;
    internal const long WsExToolWindow = 0x00000080;
    internal const uint DwmwaCloaked = 14;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal delegate bool EnumWindowsProc(nint window, nint parameter);

    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumWindows(
        EnumWindowsProc callback,
        nint parameter);

    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    internal static extern uint GetWindowThreadProcessId(
        nint window,
        out uint processId);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern nint GetWindow(
        nint window,
        uint command);

    [DllImport(
        "user32.dll",
        EntryPoint = "GetWindowLongPtrW",
        SetLastError = true,
        ExactSpelling = true)]
    private static extern nint GetWindowLongPtr64(
        nint window,
        int index);

    [DllImport(
        "user32.dll",
        EntryPoint = "GetWindowLongW",
        SetLastError = true,
        ExactSpelling = true)]
    private static extern int GetWindowLong32(
        nint window,
        int index);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    internal static extern int DwmGetWindowAttribute(
        nint window,
        uint attribute,
        out uint value,
        uint valueSize);

    internal static bool TryGetExtendedStyle(
        nint window,
        out long extendedStyle)
    {
        // GetWindowLongPtr is a macro on 32-bit Windows. Use the
        // corresponding exported function for the current architecture.
        extendedStyle = IntPtr.Size == 8
            ? GetWindowLongPtr64(window, GwlExStyle).ToInt64()
            : GetWindowLong32(window, GwlExStyle);

        // A zero style is legitimate. Check the saved native error only
        // when the returned value is zero.
        return extendedStyle != 0 || Marshal.GetLastPInvokeError() == 0;
    }
}
