using System.ComponentModel;
using System.Runtime.InteropServices;
using LaunchPilot.Windows.Interop;

namespace LaunchPilot.Windows.Windows;

internal static class WindowPlacementDpiContext
{
    private static readonly nint PerMonitorAwareV2 = new(-4);

    internal static T Run<T>(Func<T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var previous =
            WindowPlacementNativeMethods.SetThreadDpiAwarenessContext(
                PerMonitorAwareV2);

        if (previous == nint.Zero)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        try
        {
            // The entire operation must remain synchronous on this thread.
            return operation();
        }
        finally
        {
            if (WindowPlacementNativeMethods.SetThreadDpiAwarenessContext(
                    previous) == nint.Zero)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }
}