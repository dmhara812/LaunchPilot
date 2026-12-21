using System.Runtime.InteropServices;
using Native = LaunchPilot.Windows.Interop.DisplayConfigNativeMethods;

namespace LaunchPilot.Windows.Tests.Interop;

public sealed class DisplayConfigNativeMethodsTests
{
    [Fact]
    public void NativeStructures_MatchExpectedWindowsLayout()
    {
        Assert.Equal(8, Marshal.SizeOf<Native.Luid>());
        Assert.Equal(20, Marshal.SizeOf<Native.PathSourceInfo>());
        Assert.Equal(48, Marshal.SizeOf<Native.PathTargetInfo>());
        Assert.Equal(72, Marshal.SizeOf<Native.PathInfo>());
        Assert.Equal(48, Marshal.SizeOf<Native.VideoSignalInfo>());
        Assert.Equal(48, Marshal.SizeOf<Native.ModeUnion>());
        Assert.Equal(64, Marshal.SizeOf<Native.ModeInfo>());
        Assert.Equal(20, Marshal.SizeOf<Native.DeviceInfoHeader>());
        Assert.Equal(84, Marshal.SizeOf<Native.SourceDeviceName>());
        Assert.Equal(420, Marshal.SizeOf<Native.TargetDeviceName>());

        Assert.Equal(20, Marshal.OffsetOf<Native.PathInfo>(
            nameof(Native.PathInfo.Target)).ToInt32());
        Assert.Equal(16, Marshal.OffsetOf<Native.ModeInfo>(
            nameof(Native.ModeInfo.Mode)).ToInt32());
        Assert.Equal(36, Marshal.OffsetOf<Native.TargetDeviceName>(
            nameof(Native.TargetDeviceName.FriendlyName)).ToInt32());
        Assert.Equal(164, Marshal.OffsetOf<Native.TargetDeviceName>(
            nameof(Native.TargetDeviceName.MonitorDevicePath)).ToInt32());
    }
}