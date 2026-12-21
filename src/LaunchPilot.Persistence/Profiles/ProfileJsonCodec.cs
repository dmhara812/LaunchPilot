using System.Text.Json;
using System.Text.Json.Serialization;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Persistence;
using LaunchPilot.Core.Validation;

namespace LaunchPilot.Persistence.Profiles;

internal static class ProfileJsonCodec
{
    internal const int SchemaVersion = 1;

    internal const int MaxDocumentBytes = 2 * 1024 * 1024;

    private static readonly JsonSerializerOptions SerializerOptions = CreateOptions();

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowDuplicateProperties = false,
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 32
    };

    internal static byte[] Encode(WorkspaceProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        // Build a detached DTO snapshot, preserving invalid values for
        // validation instead of silently replacing them with defaults.
        var document = new ProfileDocumentV1
        {
            SchemaVersion = SchemaVersion,
            Profile = ToDto(profile)
        };

        Validate(ToDomain(document.Profile!));

        var bytes = JsonSerializer.SerializeToUtf8Bytes(
            document, SerializerOptions);

        EnsureSize(bytes.Length);

        return bytes;
    }

    internal static WorkspaceProfile Decode(ReadOnlyMemory<byte> bytes)
    {
        EnsureSize(bytes.Length);

        // Windows editors may produce an optional UTF-8 BOM.
        if (bytes.Length >= 3 &&
            bytes.Span[0] == 0xEF &&
            bytes.Span[1] == 0xBB &&
            bytes.Span[2] == 0xBF)
        {
            bytes = bytes[3..];
        }

        try
        {
            using var header = JsonDocument.Parse(bytes, DocumentOptions);

            var root = header.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("schemaVersion", out var version) ||
                version.ValueKind != JsonValueKind.Number ||
                !version.TryGetInt32(out var schema))
            {
                throw InvalidDocument("The profile schema version is missing or invalid.");
            }

            // Inspect the version before applying version-specific DTO rules.
            if (schema != SchemaVersion)
            {
                throw new WorkspaceProfileFileException(
                    WorkspaceProfileFileError.UnsupportedSchemaVersion,
                    $"Profile schema version {schema} is not supported.");
            }

            var document = JsonSerializer.Deserialize<ProfileDocumentV1>(
                bytes.Span, SerializerOptions);

            if (document?.Profile is not { } dto)
            {
                throw InvalidDocument("The profile document does not contain a profile.");
            }

            var profile = ToDomain(dto);

            Validate(profile);

            return profile;
        }
        catch (JsonException)
        {
            // Do not return input fragments or potentially sensitive arguments.
            throw InvalidDocument("The profile JSON has an invalid structure or value.");
        }
    }

    internal static void EnsureSize(long length)
    {
        if (length > MaxDocumentBytes)
        {
            throw new WorkspaceProfileFileException(
                WorkspaceProfileFileError.TooLarge,
                "The profile document exceeds the 2 MiB size limit.");
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            WriteIndented = true,
            AllowDuplicateProperties = false,
            AllowTrailingCommas = false,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            MaxDepth = 32
        };

        options.Converters.Add(
            new JsonStringEnumConverter<WindowLaunchMode>(
                JsonNamingPolicy.CamelCase, allowIntegerValues: false));

        options.Converters.Add(
            new JsonStringEnumConverter<MissingDisplayBehavior>(
                JsonNamingPolicy.CamelCase, allowIntegerValues: false));

        return options;
    }

    private static void Validate(WorkspaceProfile profile)
    {
        var errors = new WorkspaceProfileValidator()
            .Validate(profile)
            .ToList();

        // A transient GDI source name is useful for the current session,
        // but is not a persistent monitor identity.
        if (profile.Applications is not null)
        {
            for (var index = 0; index < profile.Applications.Count; index++)
            {
                var id = profile.Applications[index]?.Placement?.TargetDisplayId;

                if (id?.StartsWith("gdi:", StringComparison.OrdinalIgnoreCase) == true)
                {
                    errors.Add(new ProfileValidationError(
                        "TransientDisplayIdentity",
                        $"Applications[{index}].Placement.TargetDisplayId",
                        "Transient display identities cannot be persisted."));
                }
            }
        }

        if (errors.Count != 0)
        {
            throw new WorkspaceProfileFileException(
                WorkspaceProfileFileError.InvalidProfile,
                "The workspace profile failed validation.",
                errors);
        }
    }

    private static ProfileV1 ToDto(WorkspaceProfile profile)
    {
        return new ProfileV1
        {
            Id = profile.Id,
            Name = profile.Name,
            Applications = profile.Applications?.Select(item =>
                item is null ? null : ToDto(item)).ToArray()
        };
    }

    private static ApplicationV1 ToDto(ApplicationLaunchItem item)
    {
        return new ApplicationV1
        {
            Id = item.Id,
            Name = item.Name,
            ExecutablePath = item.ExecutablePath,
            Arguments = item.Arguments?.ToArray(),
            WorkingDirectory = item.WorkingDirectory,
            IsEnabled = item.IsEnabled,
            DelayBeforeStart = item.DelayBeforeStart,
            Placement = item.Placement is { } placement
                ? new PlacementV1
                {
                    TargetDisplayId = placement.TargetDisplayId,
                    Mode = placement.Mode,
                    OnMissingDisplay = placement.OnMissingDisplay,
                    Bounds = placement.Bounds is { } bounds
                        ? new BoundsV1
                        {
                            X = bounds.X,
                            Y = bounds.Y,
                            Width = bounds.Width,
                            Height = bounds.Height
                        }
                        : null
                }
                : null
        };
    }

    private static WorkspaceProfile ToDomain(ProfileV1 dto)
    {
        var applications = dto.Applications?.Select(item =>
            item is null ? null! : ToDomain(item)).ToArray();

        return new WorkspaceProfile
        {
            Id = dto.Id,
            Name = dto.Name!,
            Applications = applications is null
                ? null!
                : Array.AsReadOnly(applications)
        };
    }

    private static ApplicationLaunchItem ToDomain(ApplicationV1 dto)
    {
        return new ApplicationLaunchItem
        {
            Id = dto.Id,
            Name = dto.Name!,
            ExecutablePath = dto.ExecutablePath!,
            Arguments = dto.Arguments is null
                ? null!
                : Array.AsReadOnly(dto.Arguments.Select(argument => argument!).ToArray()),
            WorkingDirectory = dto.WorkingDirectory,
            IsEnabled = dto.IsEnabled,
            DelayBeforeStart = dto.DelayBeforeStart,
            Placement = dto.Placement is { } placement
                ? new WindowPlacement
                {
                    TargetDisplayId = placement.TargetDisplayId!,
                    Mode = placement.Mode,
                    OnMissingDisplay = placement.OnMissingDisplay,
                    Bounds = placement.Bounds is { } bounds
                        ? new WindowBounds(
                            bounds.X, bounds.Y, bounds.Width, bounds.Height)
                        : null
                }
                : null
        };
    }

    private static WorkspaceProfileFileException InvalidDocument(string message) =>
        new(WorkspaceProfileFileError.InvalidDocument, message);
}