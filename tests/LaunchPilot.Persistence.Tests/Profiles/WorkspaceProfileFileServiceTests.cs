using System.Text.Json;
using System.Text.Json.Nodes;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Persistence;

namespace LaunchPilot.Persistence.Tests.Profiles;

public sealed class WorkspaceProfileFileServiceTests
{
    [Fact]
    public async Task ExportImport_RoundTrip_PreservesFields()
    {
        using var fixture = new ProfileTestFixture();
        var original = ProfileTestFixture.NewProfile();
        var path = fixture.ExportPath();

        await fixture.Files.ExportAsync(path, original);
        var loaded = await fixture.Files.ImportAsync(path);

        ProfileTestFixture.AssertEquivalent(original, loaded);

        using var json = JsonDocument.Parse(await File.ReadAllBytesAsync(path));
        var root = json.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());

        var placement = root.GetProperty("profile")
            .GetProperty("applications")[0].GetProperty("placement");

        Assert.Equal("normal", placement.GetProperty("mode").GetString());
        Assert.Equal("usePrimaryDisplay",
            placement.GetProperty("onMissingDisplay").GetString());
    }

    [Fact]
    public async Task Import_OptionalFieldsOmitted_UsesDefaults()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();

        var document = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["profile"] = new JsonObject
            {
                ["id"] = Guid.NewGuid().ToString("D"),
                ["name"] = "Minimal",
                ["applications"] = new JsonArray(new JsonObject
                {
                    ["id"] = Guid.NewGuid().ToString("D"),
                    ["name"] = "Editor",
                    ["executablePath"] = @"C:\Tools\example.exe"
                })
            }
        };

        await File.WriteAllTextAsync(path, document.ToJsonString());

        var loaded = await fixture.Files.ImportAsync(path);
        var item = Assert.Single(loaded.Applications);

        Assert.Empty(item.Arguments);
        Assert.Null(item.WorkingDirectory);
        Assert.True(item.IsEnabled);
        Assert.Equal(TimeSpan.Zero, item.DelayBeforeStart);
        Assert.Null(item.Placement);
    }

    [Fact]
    public async Task Import_Utf8Bom_AcceptsDocument()
    {
        using var fixture = new ProfileTestFixture();
        var original = ProfileTestFixture.NewProfile();
        var path = fixture.ExportPath();

        await fixture.Files.ExportAsync(path, original);
        var bytes = await File.ReadAllBytesAsync(path);

        var withBom = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(bytes).ToArray();

        await File.WriteAllBytesAsync(path, withBom);

        ProfileTestFixture.AssertEquivalent(
            original, await fixture.Files.ImportAsync(path));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"profile\":{}}")]
    [InlineData("{\"schemaVersion\":1,\"schemaVersion\":1,\"profile\":null}")]
    [InlineData("{\"schemaVersion\":1,\"profile\":null}")]
    public async Task Import_InvalidDocument_Rejects(string json)
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        await File.WriteAllTextAsync(path, json);

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Files.ImportAsync(path));

        Assert.Equal(WorkspaceProfileFileError.InvalidDocument, error.Error);
    }

    [Fact]
    public async Task Import_UnsupportedVersion_RejectsBeforeDtoValidation()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();

        await File.WriteAllTextAsync(
            path, """{"schemaVersion":99,"futureData":{}}""");

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Files.ImportAsync(path));

        Assert.Equal(WorkspaceProfileFileError.UnsupportedSchemaVersion, error.Error);
    }

    [Theory]
    [InlineData("unknownProperty")]
    [InlineData("numericMode")]
    [InlineData("missingRequired")]
    public async Task Import_InvalidV1Structure_Rejects(string variation)
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        var document = await fixture.ExportDocumentAsync(
            ProfileTestFixture.NewProfile(), path);

        var profile = document["profile"]!.AsObject();
        var item = profile["applications"]!.AsArray()[0]!.AsObject();

        switch (variation)
        {
            case "unknownProperty":
                profile["unexpected"] = true;
                break;

            case "numericMode":
                item["placement"]!.AsObject()["mode"] = 1;
                break;

            case "missingRequired":
                item.Remove("executablePath");
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(variation));
        }

        await File.WriteAllTextAsync(path, document.ToJsonString());

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Files.ImportAsync(path));

        Assert.Equal(WorkspaceProfileFileError.InvalidDocument, error.Error);
    }

    [Fact]
    public async Task Import_DuplicateNestedProperty_Rejects()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        var document = await fixture.ExportDocumentAsync(
            ProfileTestFixture.NewProfile(), path);

        var json = document.ToJsonString();
        const string property = "\"name\":\"Development\"";

        Assert.Contains(property, json);

        await File.WriteAllTextAsync(path,
            json.Replace(property,
                property + ",\"name\":\"Duplicate\"",
                StringComparison.Ordinal));

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Files.ImportAsync(path));

        Assert.Equal(WorkspaceProfileFileError.InvalidDocument, error.Error);
    }

    [Fact]
    public async Task Import_InvalidDomainModel_ReturnsValidationErrors()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        var document = await fixture.ExportDocumentAsync(
            ProfileTestFixture.NewProfile(), path);

        document["profile"]!.AsObject()["name"] = "";
        await File.WriteAllTextAsync(path, document.ToJsonString());

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Files.ImportAsync(path));

        Assert.Equal(WorkspaceProfileFileError.InvalidProfile, error.Error);
        Assert.NotEmpty(error.ValidationErrors);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TransientDisplayIdentity_IsRejected(bool exporting)
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        var profile = ProfileTestFixture.NewProfile();

        WorkspaceProfileFileException error;

        if (exporting)
        {
            var item = profile.Applications[0];
            var invalid = profile with
            {
                Applications = new[]
                {
                    item with
                    {
                        Placement = item.Placement! with
                        {
                            TargetDisplayId = @"gdi:\\.\DISPLAY1"
                        }
                    }
                }
            };

            error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
                () => fixture.Files.ExportAsync(path, invalid));

            Assert.False(File.Exists(path));
        }
        else
        {
            var document = await fixture.ExportDocumentAsync(profile, path);
            var item = document["profile"]!["applications"]!.AsArray()[0]!;

            item["placement"]!.AsObject()["targetDisplayId"] = @"gdi:\\.\DISPLAY1";

            await File.WriteAllTextAsync(path, document.ToJsonString());

            error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
                () => fixture.Files.ImportAsync(path));
        }

        Assert.Equal(WorkspaceProfileFileError.InvalidProfile, error.Error);
        Assert.Contains(error.ValidationErrors,
            validation => validation.Code == "TransientDisplayIdentity");
    }

    [Fact]
    public async Task Import_OversizedFile_Rejects()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();

        await File.WriteAllBytesAsync(path, new byte[2 * 1024 * 1024 + 1]);

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Files.ImportAsync(path));

        Assert.Equal(WorkspaceProfileFileError.TooLarge, error.Error);
    }

    [Fact]
    public async Task Export_InvalidProfile_DoesNotCreateFile()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        var invalid = ProfileTestFixture.NewProfile() with { Name = "" };

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Files.ExportAsync(path, invalid));

        Assert.Equal(WorkspaceProfileFileError.InvalidProfile, error.Error);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Export_ExistingWithoutOverwrite_PreservesBytes()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        var original = ProfileTestFixture.NewProfile();

        await fixture.Files.ExportAsync(path, original);
        var before = await File.ReadAllBytesAsync(path);

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Files.ExportAsync(path, original with { Name = "Changed" }));

        Assert.Equal(WorkspaceProfileFileError.AlreadyExists, error.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(path));
        Assert.Empty(Directory.EnumerateFiles(fixture.ExportDirectory, "*.tmp"));
    }

    [Fact]
    public async Task Export_ExplicitOverwrite_UpdatesDocument()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        var original = ProfileTestFixture.NewProfile();

        await fixture.Files.ExportAsync(path, original);

        var updated = original with { Name = "Changed" };
        await fixture.Files.ExportAsync(path, updated, overwrite: true);

        ProfileTestFixture.AssertEquivalent(
            updated, await fixture.Files.ImportAsync(path));

        Assert.Empty(Directory.EnumerateFiles(fixture.ExportDirectory, "*.tmp"));
    }

    [Fact]
    public async Task Export_InvalidOverwrite_PreservesOriginal()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        var original = ProfileTestFixture.NewProfile();

        await fixture.Files.ExportAsync(path, original);
        var before = await File.ReadAllBytesAsync(path);

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Files.ExportAsync(
                path, original with { Name = "" }, overwrite: true));

        Assert.Equal(WorkspaceProfileFileError.InvalidProfile, error.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Export_PreCancelled_PreservesOriginal()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath();
        var original = ProfileTestFixture.NewProfile();

        await fixture.Files.ExportAsync(path, original);
        var before = await File.ReadAllBytesAsync(path);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => fixture.Files.ExportAsync(
                path,
                original with { Name = "Cancelled" },
                overwrite: true,
                cancellationToken: cancellation.Token));

        Assert.Equal(before, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Import_RelativePath_Rejects()
    {
        using var fixture = new ProfileTestFixture();

        await Assert.ThrowsAsync<ArgumentException>(
            () => fixture.Files.ImportAsync("relative.json"));
    }

    [Fact]
    public async Task Export_NonJsonPath_Rejects()
    {
        using var fixture = new ProfileTestFixture();
        var path = fixture.ExportPath("profile.txt");

        await Assert.ThrowsAsync<ArgumentException>(
            () => fixture.Files.ExportAsync(path, ProfileTestFixture.NewProfile()));

        Assert.False(File.Exists(path));
    }
}
