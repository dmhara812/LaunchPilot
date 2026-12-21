using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Interop;

namespace LaunchPilot.Windows.Windows;

internal static class NativeWindowScanner
{
    internal static WindowLookupResult Scan(ProcessIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);

        Process process;

        try
        {
            process = Process.GetProcessById(identity.ProcessId);
        }
        catch (Exception exception) when (IsProcessAccessError(exception))
        {
            return Unavailable();
        }

        using (process)
        {
            // Keep the Process wrapper during enumeration and confirm the
            // complete identity, not just a potentially reused PID.
            if (!MatchesIdentity(process, identity))
            {
                return Unavailable();
            }

            var handles = new List<nint>();

            // Collect first, then inspect outside the unmanaged callback.
            // Returning true lets EnumWindows finish the entire enumeration.
            WindowDiscoveryNativeMethods.EnumWindowsProc callback =
                (window, _) =>
                {
                    handles.Add(window);
                    return true;
                };

            if (!WindowDiscoveryNativeMethods.EnumWindows(callback, nint.Zero))
            {
                var error = Marshal.GetLastPInvokeError();

                return WindowLookupResult.Empty(
                    WindowLookupStatus.NativeFailure,
                    $"Windows window enumeration failed (error {error}).");
            }

            var eligible = new List<nint>();

            foreach (var handle in handles)
            {
                if (!TryReadCandidate(handle, identity.ProcessId, out var candidate))
                {
                    continue;
                }

                if (candidate.IsEligibleFor(identity.ProcessId))
                {
                    // Recheck the HWND's process ownership before returning it.
                    // A window may disappear or be recycled during enumeration.
                    var threadId =
                        WindowDiscoveryNativeMethods.GetWindowThreadProcessId(
                            handle,
                            out var currentProcessId);

                    if (threadId != 0 &&
                        currentProcessId == (uint)identity.ProcessId)
                    {
                        eligible.Add(handle);
                    }
                }
            }

            if (!MatchesIdentity(process, identity))
            {
                return Unavailable();
            }

            return WindowLookupResult.Found(eligible);
        }
    }

    private static bool TryReadCandidate(
        nint handle,
        int targetProcessId,
        out WindowCandidate candidate)
    {
        candidate = default;

        var threadId = WindowDiscoveryNativeMethods.GetWindowThreadProcessId(
            handle,
            out var processId);

        if (threadId == 0 || processId != (uint)targetProcessId)
        {
            return false;
        }

        var visible = WindowDiscoveryNativeMethods.IsWindowVisible(handle);
        var owner = WindowDiscoveryNativeMethods.GetWindow(
            handle,
            WindowDiscoveryNativeMethods.GwOwner);

        if (!WindowDiscoveryNativeMethods.TryGetExtendedStyle(
                handle,
                out var extendedStyle))
        {
            // Do not consider a window eligible when we cannot inspect it.
            return false;
        }

        var result = WindowDiscoveryNativeMethods.DwmGetWindowAttribute(
            handle,
            WindowDiscoveryNativeMethods.DwmwaCloaked,
            out var cloaked,
            sizeof(uint));

        // DWM returns HRESULT. A failed query is treated conservatively.
        if (result < 0)
        {
            return false;
        }

        candidate = new WindowCandidate(
            handle,
            processId,
            visible,
            owner != nint.Zero,
            (extendedStyle & WindowDiscoveryNativeMethods.WsExToolWindow) != 0,
            cloaked != 0);

        return true;
    }

    private static bool MatchesIdentity(
        Process process,
        ProcessIdentity identity)
    {
        try
        {
            return !process.HasExited &&
                   process.Id == identity.ProcessId &&
                   process.StartTime.ToUniversalTime() ==
                       identity.StartTimeUtc.UtcDateTime;
        }
        catch (Exception exception) when (IsProcessAccessError(exception))
        {
            return false;
        }
    }

    private static bool IsProcessAccessError(Exception exception)
    {
        return exception is ArgumentException or
            InvalidOperationException or
            Win32Exception or
            UnauthorizedAccessException or
            NotSupportedException or
            SecurityException;
    }

    private static WindowLookupResult Unavailable()
    {
        return WindowLookupResult.Empty(
            WindowLookupStatus.ProcessUnavailable,
            "The process is no longer available or its identity could not be verified.");
    }
}
