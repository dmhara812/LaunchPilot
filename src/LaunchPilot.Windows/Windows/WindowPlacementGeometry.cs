using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Windows.Windows;

internal readonly record struct PlacementRectangle(
    int X,
    int Y,
    int Width,
    int Height)
{
    internal long Right => (long)X + Width;
    internal long Bottom => (long)Y + Height;

    internal bool IsValid =>
        Width > 0 &&
        Height > 0 &&
        Right <= int.MaxValue &&
        Bottom <= int.MaxValue;

    internal bool Contains(PlacementRectangle other)
    {
        return IsValid &&
               other.IsValid &&
               other.X >= X &&
               other.Y >= Y &&
               other.Right <= Right &&
               other.Bottom <= Bottom;
    }

    internal bool ApproximatelyEquals(
        PlacementRectangle other,
        int tolerance = 2)
    {
        return Math.Abs((long)X - other.X) <= tolerance &&
               Math.Abs((long)Y - other.Y) <= tolerance &&
               Math.Abs((long)Width - other.Width) <= tolerance &&
               Math.Abs((long)Height - other.Height) <= tolerance;
    }

    internal static bool TryFromEdges(
        int left,
        int top,
        int right,
        int bottom,
        out PlacementRectangle rectangle)
    {
        rectangle = default;

        var width = (long)right - left;
        var height = (long)bottom - top;

        if (width <= 0 || width > int.MaxValue ||
            height <= 0 || height > int.MaxValue)
        {
            return false;
        }

        rectangle = new PlacementRectangle(
            left, top, (int)width, (int)height);

        return rectangle.IsValid;
    }
}

internal static class WindowPlacementGeometry
{
    internal static PlacementRectangle GetDisplayBounds(DisplayInfo display)
    {
        return new PlacementRectangle(
            display.Bounds.X,
            display.Bounds.Y,
            display.Bounds.Width,
            display.Bounds.Height);
    }

    internal static PlacementRectangle GetWorkingArea(DisplayInfo display)
    {
        return new PlacementRectangle(
            display.WorkingArea.X,
            display.WorkingArea.Y,
            display.WorkingArea.Width,
            display.WorkingArea.Height);
    }

    internal static bool HasValidGeometry(DisplayInfo display)
    {
        return GetDisplayBounds(display).Contains(GetWorkingArea(display));
    }

    internal static bool TryBuildTarget(
        PlacementRectangle workingArea,
        WindowBounds? customBounds,
        PlacementRectangle currentWindow,
        out PlacementRectangle target)
    {
        target = default;

        if (!workingArea.IsValid)
        {
            return false;
        }

        if (customBounds is { } bounds)
        {
            // Offsets are relative to the target work area, not virtual
            // desktop coordinates. Use long arithmetic before narrowing.
            if (bounds.X < 0 || bounds.Y < 0 ||
                bounds.Width <= 0 || bounds.Height <= 0 ||
                (long)bounds.X + bounds.Width > workingArea.Width ||
                (long)bounds.Y + bounds.Height > workingArea.Height)
            {
                return false;
            }

            var x = (long)workingArea.X + bounds.X;
            var y = (long)workingArea.Y + bounds.Y;

            target = new PlacementRectangle(
                (int)x, (int)y, bounds.Width, bounds.Height);

            return workingArea.Contains(target);
        }

        if (!currentWindow.IsValid)
        {
            return false;
        }

        // Keep the restored window size whenever possible, then center it.
        var width = Math.Min(currentWindow.Width, workingArea.Width);
        var height = Math.Min(currentWindow.Height, workingArea.Height);

        target = new PlacementRectangle(
            workingArea.X + (workingArea.Width - width) / 2,
            workingArea.Y + (workingArea.Height - height) / 2,
            width,
            height);

        return workingArea.Contains(target);
    }
}
