using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Validation;

namespace LaunchPilot.Core.Tests.Validation;

public sealed class WorkspaceProfileValidatorTests
{
    private readonly WorkspaceProfileValidator _validator = new();

    [Fact]
    public void Validate_ValidProfile_ReturnsNoErrors()
    {
        var profile = CreateProfile(CreateApplication());

        var errors = _validator.Validate(profile);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_EmptyProfile_ReturnsNoErrors()
    {
        var profile = CreateProfile();

        var errors = _validator.Validate(profile);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_EmptyProfileName_ReturnsError()
    {
        var profile = CreateProfile() with
        {
            Name = string.Empty
        };

        var errors = _validator.Validate(profile);

        Assert.Contains(errors,
            error => error.Code == "profile.name.required");
    }

    [Fact]
    public void Validate_DuplicateApplicationId_ReturnsError()
    {
        var application = CreateApplication();

        var profile = CreateProfile(
            application,
            application with { Name = "Second instance" });

        var errors = _validator.Validate(profile);

        Assert.Contains(errors,
            error => error.Code == "application.id.duplicate");
    }

    [Fact]
    public void Validate_SameExecutableWithDifferentIds_ReturnsNoErrors()
    {
        var first = CreateApplication();

        var second = first with
        {
            Id = Guid.NewGuid(),
            Name = "Second instance"
        };

        var profile = CreateProfile(first, second);

        var errors = _validator.Validate(profile);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_EmptyExecutablePath_ReturnsError()
    {
        var application = CreateApplication() with
        {
            ExecutablePath = string.Empty
        };

        var errors = _validator.Validate(
            CreateProfile(application));

        Assert.Contains(errors,
            error => error.Code == "application.executable.required");
    }

    [Fact]
    public void Validate_NegativeDelay_ReturnsError()
    {
        var application = CreateApplication() with
        {
            DelayBeforeStart = TimeSpan.FromSeconds(-1)
        };

        var errors = _validator.Validate(
            CreateProfile(application));

        Assert.Contains(errors,
            error => error.Code == "application.delay.invalid");
    }

    [Fact]
    public void Validate_MissingDisplayId_ReturnsError()
    {
        var application = CreateApplication() with
        {
            Placement = new WindowPlacement
            {
                TargetDisplayId = string.Empty
            }
        };

        var errors = _validator.Validate(
            CreateProfile(application));

        Assert.Contains(errors,
            error => error.Code == "placement.display.required");
    }

    [Fact]
    public void Validate_InvalidWindowDimensions_ReturnsError()
    {
        var application = CreateApplication() with
        {
            Placement = new WindowPlacement
            {
                TargetDisplayId = "display-1",
                Bounds = new WindowBounds(10, 10, 0, 600)
            }
        };

        var errors = _validator.Validate(
            CreateProfile(application));

        Assert.Contains(errors,
            error => error.Code == "placement.bounds.size.invalid");
    }

    [Fact]
    public void Validate_CustomBoundsWithMaximizedMode_ReturnsError()
    {
        var application = CreateApplication() with
        {
            Placement = new WindowPlacement
            {
                TargetDisplayId = "display-1",
                Mode = WindowLaunchMode.Maximized,
                Bounds = new WindowBounds(10, 10, 800, 600)
            }
        };

        var errors = _validator.Validate(
            CreateProfile(application));

        Assert.Contains(errors,
            error => error.Code == "placement.bounds.mode.invalid");
    }

    private static WorkspaceProfile CreateProfile(
        params ApplicationLaunchItem[] applications)
    {
        return new WorkspaceProfile
        {
            Id = Guid.NewGuid(),
            Name = "Development Workspace",
            Applications = applications
        };
    }

    private static ApplicationLaunchItem CreateApplication()
    {
        return new ApplicationLaunchItem
        {
            Id = Guid.NewGuid(),
            Name = "Example Application",
            ExecutablePath = @"C:\Example\Application.exe"
        };
    }
}