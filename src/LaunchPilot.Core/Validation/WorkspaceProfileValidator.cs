using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models;

namespace LaunchPilot.Core.Validation;

public sealed class WorkspaceProfileValidator
{
    public IReadOnlyList<ProfileValidationError> Validate(
        WorkspaceProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var errors = new List<ProfileValidationError>();
        var applicationIds = new HashSet<Guid>();

        if (profile.Id == Guid.Empty)
        {
            errors.Add(new(
                "profile.id.invalid",
                "Id",
                "Profile identifier must not be empty."));
        }

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            errors.Add(new(
                "profile.name.required",
                "Name",
                "Profile name is required."));
        }

        if (profile.Applications is null)
        {
            errors.Add(new(
                "profile.applications.required",
                "Applications",
                "Application collection must not be null."));

            return errors.AsReadOnly();
        }

        for (var index = 0;
             index < profile.Applications.Count;
             index++)
        {
            var application = profile.Applications[index];
            var path = $"Applications[{index}]";

            if (application is null)
            {
                errors.Add(new(
                    "application.invalid",
                    path,
                    "Application must not be null."));

                continue;
            }

            if (application.Id == Guid.Empty)
            {
                errors.Add(new(
                    "application.id.invalid",
                    $"{path}.Id",
                    "Application identifier must not be empty."));
            }
            else if (!applicationIds.Add(application.Id))
            {
                errors.Add(new(
                    "application.id.duplicate",
                    $"{path}.Id",
                    "Application identifier must be unique."));
            }

            ValidateApplication(application, path, errors);
        }

        return errors.AsReadOnly();
    }

    private static void ValidateApplication(
        ApplicationLaunchItem application,
        string path,
        List<ProfileValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(application.Name))
        {
            errors.Add(new(
                "application.name.required",
                $"{path}.Name",
                "Application name is required."));
        }

        if (string.IsNullOrWhiteSpace(application.ExecutablePath))
        {
            errors.Add(new(
                "application.executable.required",
                $"{path}.ExecutablePath",
                "Executable path is required."));
        }

        if (application.WorkingDirectory is not null &&
            string.IsNullOrWhiteSpace(application.WorkingDirectory))
        {
            errors.Add(new(
                "application.workingDirectory.invalid",
                $"{path}.WorkingDirectory",
                "Working directory must not be empty."));
        }

        if (application.Arguments is null)
        {
            errors.Add(new(
                "application.arguments.required",
                $"{path}.Arguments",
                "Arguments collection must not be null."));
        }
        else
        {
            for (var index = 0;
                 index < application.Arguments.Count;
                 index++)
            {
                if (application.Arguments[index] is null)
                {
                    errors.Add(new(
                        "application.argument.invalid",
                        $"{path}.Arguments[{index}]",
                        "Application argument must not be null."));
                }
            }
        }

        if (application.DelayBeforeStart < TimeSpan.Zero)
        {
            errors.Add(new(
                "application.delay.invalid",
                $"{path}.DelayBeforeStart",
                "Startup delay must not be negative."));
        }

        if (application.Placement is not null)
        {
            ValidatePlacement(
                application.Placement,
                $"{path}.Placement",
                errors);
        }
    }

    private static void ValidatePlacement(
        WindowPlacement placement,
        string path,
        List<ProfileValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(placement.TargetDisplayId))
        {
            errors.Add(new(
                "placement.display.required",
                $"{path}.TargetDisplayId",
                "Target display identifier is required."));
        }

        if (!Enum.IsDefined(placement.Mode))
        {
            errors.Add(new(
                "placement.mode.invalid",
                $"{path}.Mode",
                "Window mode is invalid."));
        }

        if (!Enum.IsDefined(placement.OnMissingDisplay))
        {
            errors.Add(new(
                "placement.fallback.invalid",
                $"{path}.OnMissingDisplay",
                "Missing display behavior is invalid."));
        }

        var bounds = placement.Bounds;

        if (bounds is null)
        {
            return;
        }

        if (placement.Mode != WindowLaunchMode.Normal)
        {
            errors.Add(new(
                "placement.bounds.mode.invalid",
                $"{path}.Bounds",
                "Custom bounds require normal window mode."));
        }

        if (bounds.X < 0 || bounds.Y < 0)
        {
            errors.Add(new(
                "placement.bounds.position.invalid",
                $"{path}.Bounds",
                "Relative window coordinates must not be negative."));
        }

        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            errors.Add(new(
                "placement.bounds.size.invalid",
                $"{path}.Bounds",
                "Window dimensions must be positive."));
        }
    }
}