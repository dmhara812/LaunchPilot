using System.Runtime.InteropServices;

namespace LaunchPilot.Windows.Interop;

internal static class DisplayConfigNativeMethods
{
    internal const uint QueryOnlyActivePaths = 0x00000002;
    internal const uint PathActive = 0x00000001;

    internal const uint GetSourceName = 1;
    internal const uint GetTargetName = 2;

    internal const int ErrorSuccess = 0;
    internal const int ErrorAccessDenied = 5;
    internal const int ErrorGenFailure = 31;
    internal const int ErrorNotSupported = 50;
    internal const int ErrorInsufficientBuffer = 122;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rational
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PointL
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Region2D
    {
        public uint Width;
        public uint Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PathSourceInfo
    {
        public Luid AdapterId;
        public uint Id;

        // Native union of modeInfoIdx and the virtual-mode bitfields.
        // The union is not interpreted by this reader.
        public uint ModeInfoIndex;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PathTargetInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIndex;
        public uint OutputTechnology;
        public uint Rotation;
        public uint Scaling;
        public Rational RefreshRate;
        public uint ScanLineOrdering;

        // Win32 BOOL is 32 bits, not a one-byte managed bool.
        public int TargetAvailable;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PathInfo
    {
        public PathSourceInfo Source;
        public PathTargetInfo Target;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct VideoSignalInfo
    {
        public ulong PixelRate;
        public Rational HSyncFrequency;
        public Rational VSyncFrequency;
        public Region2D ActiveSize;
        public Region2D TotalSize;
        public uint VideoStandard;
        public uint ScanLineOrdering;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct TargetMode
    {
        public VideoSignalInfo TargetVideoSignalInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SourceMode
    {
        public uint Width;
        public uint Height;
        public uint PixelFormat;
        public PointL Position;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DesktopImageInfo
    {
        public PointL PathSourceSize;
        public DisplayNativeMethods.NativeRect DesktopImageRegion;
        public DisplayNativeMethods.NativeRect DesktopImageClip;
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct ModeUnion
    {
        [FieldOffset(0)] public TargetMode Target;
        [FieldOffset(0)] public SourceMode Source;
        [FieldOffset(0)] public DesktopImageInfo DesktopImage;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ModeInfo
    {
        public uint InfoType;
        public uint Id;
        public Luid AdapterId;
        public ModeUnion Mode;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DeviceInfoHeader
    {
        public uint Type;
        public uint Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct SourceDeviceName
    {
        public DeviceInfoHeader Header;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string GdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct TargetDeviceName
    {
        public DeviceInfoHeader Header;
        public uint Flags;
        public uint OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string FriendlyName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string MonitorDevicePath;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int GetDisplayConfigBufferSizes(
        uint flags,
        out uint pathCount,
        out uint modeCount);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int QueryDisplayConfig(
        uint flags,
        ref uint pathCount,
        [Out] PathInfo[] paths,
        ref uint modeCount,
        [Out] ModeInfo[] modes,
        nint currentTopologyId);

    [DllImport(
        "user32.dll",
        EntryPoint = "DisplayConfigGetDeviceInfo",
        ExactSpelling = true)]
    internal static extern int GetSourceDeviceName(
        [In, Out] ref SourceDeviceName request);

    [DllImport(
        "user32.dll",
        EntryPoint = "DisplayConfigGetDeviceInfo",
        ExactSpelling = true)]
    internal static extern int GetTargetDeviceName(
        [In, Out] ref TargetDeviceName request);
}