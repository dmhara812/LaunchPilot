using System.Security.Cryptography;
using System.Text;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Windows.Displays;

internal static class DisplayIdentityResolver
{
    internal static IReadOnlyList<DisplayInfo> Resolve(
        IReadOnlyList<DisplayInfo> geometry,
        IReadOnlyList<DisplayTargetMetadata>? targets)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        if (geometry.Count == 0)
        {
            return Array.Empty<DisplayInfo>();
        }

        var sourceNames = geometry
            .Select(GetSystemName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (sourceNames.Count != geometry.Count)
        {
            throw new InvalidOperationException(
                "Duplicate GDI source names were detected.");
        }

        if (targets is null || targets.Count == 0 ||
            targets.Any(target => string.IsNullOrWhiteSpace(target.GdiName)))
        {
            return AsTransient(geometry);
        }

        var targetsBySource = targets
            .GroupBy(target => target.GdiName,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.ToArray(),
                StringComparer.OrdinalIgnoreCase);

        // If the active topology and the geometry snapshot disagree,
        // do not associate hardware IDs with potentially stale coordinates.
        if (targetsBySource.Keys.Any(name => !sourceNames.Contains(name)) ||
            geometry.Any(display => display.IsPrimary &&
                !targetsBySource.ContainsKey(GetSystemName(display))))
        {
            return AsTransient(geometry);
        }

        // A coherent active-source mapping lets us discard unrelated
        // GDI-only entries, such as legacy mirroring pseudo-monitors.
        var resolved = geometry
            .Where(display => targetsBySource.ContainsKey(
                GetSystemName(display)))
            .Select(display => ResolveDisplay(
                display,
                targetsBySource[GetSystemName(display)]))
            .ToList();

        // Never use a device-derived identity if more than one logical
        // display resolves to it. An ambiguous match is not persistent.
        var ambiguousIds = resolved
            .Where(display => display.CanPersistIdentity)
            .GroupBy(display => display.Id, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return resolved
            .Select(display => ambiguousIds.Contains(display.Id)
                ? AsTransient(display)
                : display)
            .ToList()
            .AsReadOnly();
    }

    private static DisplayInfo ResolveDisplay(
        DisplayInfo display,
        IReadOnlyList<DisplayTargetMetadata> targets)
    {
        var friendlyNames = targets
            .Select(target => target.FriendlyName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var namedDisplay = display with
        {
            SystemName = GetSystemName(display),
            Name = friendlyNames.Length > 0
                ? string.Join(" + ", friendlyNames)
                : display.Name
        };

        if (targets.Any(target => string.IsNullOrWhiteSpace(target.DevicePath)))
        {
            return AsTransient(namedDisplay);
        }

        var paths = targets
            .Select(target => target.DevicePath!.Trim().ToUpperInvariant())
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        if (paths.Length == 0 ||
            paths.Distinct(StringComparer.Ordinal).Count() != paths.Length)
        {
            return AsTransient(namedDisplay);
        }

        // Hash the complete normalized path set, never the GDI number,
        // friendly name, current resolution or monitor position.
        // Sorting makes mirrored-group identity independent of path order.
        var payload = string.Join(
            "\n",
            paths.Select(path => FormattableString.Invariant($"{path.Length}:{path}")));
        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(payload)))
            .ToLowerInvariant();

        var isMirrored = paths.Length > 1;

        return namedDisplay with
        {
            Id = $"{(isMirrored ? "clone" : "monitor")}:{hash}",
            IdentityKind = isMirrored
                ? DisplayIdentityKind.MirroredDevicePaths
                : DisplayIdentityKind.MonitorDevicePath
        };
    }

    private static string GetSystemName(DisplayInfo display) =>
        display.SystemName ?? display.Name;

    private static DisplayInfo AsTransient(DisplayInfo display)
    {
        var systemName = GetSystemName(display);

        return display with
        {
            Id = $"gdi:{systemName}",
            SystemName = systemName,
            IdentityKind = DisplayIdentityKind.Transient
        };
    }

    private static IReadOnlyList<DisplayInfo> AsTransient(
        IReadOnlyList<DisplayInfo> geometry) =>
        geometry.Select(AsTransient).ToList().AsReadOnly();
}