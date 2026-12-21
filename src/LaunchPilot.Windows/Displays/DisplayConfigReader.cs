using System.ComponentModel;
using System.Runtime.InteropServices;
using Native = LaunchPilot.Windows.Interop.DisplayConfigNativeMethods;

namespace LaunchPilot.Windows.Displays;

internal static class DisplayConfigReader
{
    private const int MaxAttempts = 4;

    internal static IReadOnlyList<DisplayTargetMetadata>?
        TryReadActiveTargets(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = Native.GetDisplayConfigBufferSizes(
                Native.QueryOnlyActivePaths,
                out var pathCount,
                out var modeCount);

            if (result == Native.ErrorInsufficientBuffer)
            {
                continue;
            }

            if (IsUnavailable(result))
            {
                return null;
            }

            EnsureSuccess(result, "GetDisplayConfigBufferSizes");

            if (pathCount == 0 || modeCount == 0)
            {
                return null;
            }

            var paths = new Native.PathInfo[checked((int)pathCount)];
            var modes = new Native.ModeInfo[checked((int)modeCount)];

            result = Native.QueryDisplayConfig(
                Native.QueryOnlyActivePaths,
                ref pathCount,
                paths,
                ref modeCount,
                modes,
                nint.Zero);

            // A monitor may have been connected or removed between calls.
            // Reallocate both buffers instead of reusing stale capacities.
            if (result == Native.ErrorInsufficientBuffer)
            {
                continue;
            }

            if (IsUnavailable(result))
            {
                return null;
            }

            EnsureSuccess(result, "QueryDisplayConfig");

            if (pathCount > (uint)paths.Length ||
                modeCount > (uint)modes.Length)
            {
                throw new InvalidOperationException(
                    "DisplayConfig returned invalid buffer counts.");
            }

            return ReadTargets(paths, pathCount, cancellationToken);
        }

        // Topology did not settle within the retry limit.
        return null;
    }

    private static IReadOnlyList<DisplayTargetMetadata>? ReadTargets(
        Native.PathInfo[] paths,
        uint pathCount,
        CancellationToken cancellationToken)
    {
        var targets = new List<DisplayTargetMetadata>();

        for (var index = 0; index < (int)pathCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var path = paths[index];

            if ((path.Flags & Native.PathActive) == 0)
            {
                continue;
            }

            var sourceRequest = new Native.SourceDeviceName
            {
                Header = new Native.DeviceInfoHeader
                {
                    Type = Native.GetSourceName,
                    Size = (uint)Marshal.SizeOf<Native.SourceDeviceName>(),
                    AdapterId = path.Source.AdapterId,
                    Id = path.Source.Id
                },
                GdiDeviceName = string.Empty
            };

            var sourceResult = Native.GetSourceDeviceName(
                ref sourceRequest);

            if (sourceResult != Native.ErrorSuccess ||
                string.IsNullOrWhiteSpace(sourceRequest.GdiDeviceName))
            {
                // Incomplete source mapping is not safe for filtering
                // monitors or assigning persistent identities.
                return null;
            }

            if (path.Target.TargetAvailable == 0)
            {
                targets.Add(new DisplayTargetMetadata(
                    sourceRequest.GdiDeviceName,
                    DevicePath: null,
                    FriendlyName: null));

                continue;
            }

            var targetRequest = new Native.TargetDeviceName
            {
                Header = new Native.DeviceInfoHeader
                {
                    Type = Native.GetTargetName,
                    Size = (uint)Marshal.SizeOf<Native.TargetDeviceName>(),
                    AdapterId = path.Target.AdapterId,
                    Id = path.Target.Id
                },
                FriendlyName = string.Empty,
                MonitorDevicePath = string.Empty
            };

            var targetResult = Native.GetTargetDeviceName(
                ref targetRequest);

            if (targetResult != Native.ErrorSuccess)
            {
                // Keep the active source, but do not invent the target identity.
                targets.Add(new DisplayTargetMetadata(
                    sourceRequest.GdiDeviceName,
                    DevicePath: null,
                    FriendlyName: null));

                continue;
            }

            targets.Add(new DisplayTargetMetadata(
                sourceRequest.GdiDeviceName,
                targetRequest.MonitorDevicePath,
                targetRequest.FriendlyName));
        }

        return targets.AsReadOnly();
    }

    private static bool IsUnavailable(int errorCode) =>
        errorCode is Native.ErrorAccessDenied
            or Native.ErrorNotSupported
            or Native.ErrorGenFailure;

    private static void EnsureSuccess(int errorCode, string operation)
    {
        if (errorCode != Native.ErrorSuccess)
        {
            throw new Win32Exception(
                errorCode,
                $"{operation} failed with error code {errorCode}.");
        }
    }
}