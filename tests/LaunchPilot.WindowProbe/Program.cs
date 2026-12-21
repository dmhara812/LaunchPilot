using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace LaunchPilot.WindowProbe;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 5 ||
            (args[4] != "single" && args[4] != "multiple"))
        {
            return 2;
        }

        var readyPath = args[0];
        var showPath = args[1];
        var snapshotPath = args[2];
        var releasePath = args[3];
        var multipleWindows = args[4] == "multiple";

        var application = new Application
        {
            // The hidden fixture must remain alive before any window is shown.
            ShutdownMode = ShutdownMode.OnExplicitShutdown
        };

        var lifetime = Stopwatch.StartNew();

        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };

        // Keep strong references for the lifetime of the fixture.
        var windows = new List<Window>();
        var visibleWindowsCreated = false;
        long hiddenHandle = 0;

        void Stop(int exitCode)
        {
            timer.Stop();
            application.Shutdown(exitCode);
        }

        application.Startup += (_, _) =>
        {
            try
            {
                var hidden = CreateWindow("LaunchPilot Probe - Hidden");
                hidden.ShowInTaskbar = false;
                windows.Add(hidden);

                // Create a real HWND without making the window visible.
                hiddenHandle = new WindowInteropHelper(hidden)
                    .EnsureHandle()
                    .ToInt64();

                File.WriteAllText(readyPath, string.Empty);
                timer.Start();
            }
            catch (Exception)
            {
                Stop(3);
            }
        };

        timer.Tick += (_, _) =>
        {
            try
            {
                if (File.Exists(releasePath))
                {
                    Stop(0);
                    return;
                }

                // Never leave an orphaned test fixture running indefinitely.
                if (lifetime.Elapsed >= TimeSpan.FromSeconds(45))
                {
                    Stop(4);
                    return;
                }

                if (visibleWindowsCreated || !File.Exists(showPath))
                {
                    return;
                }

                var main = CreateWindow("LaunchPilot Probe - Main");
                windows.Add(main);
                main.Show();

                var expected = new List<long> { GetHandle(main) };

                // This is a visible owned window. The locator must not
                // confuse it with an independent application window.
                var owned = CreateWindow("LaunchPilot Probe - Owned");
                owned.Owner = main;
                owned.ShowInTaskbar = false;
                owned.WindowStyle = WindowStyle.ToolWindow;
                windows.Add(owned);
                owned.Show();

                if (multipleWindows)
                {
                    var second = CreateWindow("LaunchPilot Probe - Second");
                    windows.Add(second);
                    second.Show();
                    expected.Add(GetHandle(second));
                }

                var snapshot = new ProbeWindowSnapshot(
                    Environment.ProcessId,
                    expected.ToArray(),
                    new[] { hiddenHandle, GetHandle(owned) });

                // Atomic publication avoids reading partially written JSON.
                var temporaryPath = snapshotPath + ".tmp";
                File.WriteAllText(
                    temporaryPath,
                    JsonSerializer.Serialize(snapshot));
                File.Move(temporaryPath, snapshotPath);

                visibleWindowsCreated = true;
            }
            catch (Exception)
            {
                Stop(3);
            }
        };

        return application.Run();
    }

    private static Window CreateWindow(string title)
    {
        return new Window
        {
            Title = title,
            Width = 360,
            Height = 160,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
    }

    private static long GetHandle(Window window)
    {
        return new WindowInteropHelper(window).Handle.ToInt64();
    }

    private sealed record ProbeWindowSnapshot(
        int ProcessId,
        long[] ExpectedHandles,
        long[] ExcludedHandles);
}
