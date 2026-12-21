using System.Runtime.InteropServices;

namespace LaunchPilot.Windows.Interop;

internal static class DisplayNativeMethods
{
    internal const uint MonitorInfoPrimary = 0x00000001;

    internal static readonly nint PerMonitorAwareV2 = (nint)(-4);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(
        LayoutKind.Sequential,
        CharSet = CharSet.Unicode)]
    internal struct MonitorInfoEx
    {
        public uint Size;

        public NativeRect Monitor;

        public NativeRect WorkArea;

        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal delegate bool MonitorEnumProc(
        nint monitor,
        nint deviceContext,
        ref NativeRect monitorRect,
        nint data);

    [DllImport(
        "user32.dll",
        ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumDisplayMonitors(
        nint deviceContext,
        nint clippingRectangle,
        MonitorEnumProc callback,
        nint data);

    [DllImport(
        "user32.dll",
        EntryPoint = "GetMonitorInfoW",
        CharSet = CharSet.Unicode,
        ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetMonitorInfo(
        nint monitor,
        [In, Out] ref MonitorInfoEx monitorInfo);

    [DllImport(
        "user32.dll",
        ExactSpelling = true)]
    internal static extern nint SetThreadDpiAwarenessContext(
        nint dpiContext);
}