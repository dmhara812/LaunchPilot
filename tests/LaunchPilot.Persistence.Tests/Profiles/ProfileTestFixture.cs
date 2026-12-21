using System.Text.Json.Nodes;
using LaunchPilot.Core.Enums;
using LaunchPilot.Core.Models;
using LaunchPilot.Persistence.Profiles;

namespace LaunchPilot.Persistence.Tests.Profiles;

internal sealed class ProfileTestFixture : IDisposable
{
    public string Root { get; }
    public string StoreDirectory { get; }
    public string ExportDirectory { get; }

    public JsonWorkspaceProfileStore Store { get; }
    public JsonWorkspaceProfileFileService Files { get; } = new();

    public ProfileTestFixture()
    {
        Root = Path.GetFullPath(Path.Combine(
            Path.GetTempPath(), "LaunchPilot Tests", $"profiles-{Guid.NewGuid():N}"));

        StoreDirectory = Path.Combine(Root, "store");
        ExportDirectory = Path.Combine(Root, "exports");

        Directory.CreateDirectory(ExportDirectory);

        Store = new JsonWorkspaceProfileStore(StoreDirectory);
    }

    public string PathFor(Guid id) =>
        Path.Combine(StoreDirectory, $"{id:D}.json");

    public string ExportPath(string name = "profile.json") =>
        Path.Combine(ExportDirectory, name);

    public static WorkspaceProfile NewProfile(string name = "Development") =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            Applications = new[]
            {
                new ApplicationLaunchItem
                {
                    Id = Guid.NewGuid(),
                    Name = "Editor",
                    ExecutablePath = @"C:\Tools\example.exe",
                    Arguments = new[]
                    {
                        "", "hello world", "café 日本語", "quoted \"text\"", "trailing\\"
                    },
                    WorkingDirectory = @"C:\Projects\Example",
                    IsEnabled = true,
                    DelayBeforeStart = TimeSpan.FromSeconds(2.5),
                    Placement = new WindowPlacement
                    {
                        TargetDisplayId = "monitor:example",
                        Mode = WindowLaunchMode.Normal,
                        OnMissingDisplay = MissingDisplayBehavior.UsePrimaryDisplay,
                        Bounds = new WindowBounds(20, 30, 640, 480)
                    }
                },
                new ApplicationLaunchItem
                {
                    Id = Guid.NewGuid(),
                    Name = "Optional tool",
                    ExecutablePath = @"C:\Tools\optional.exe",
                    IsEnabled = false
                }
            }
        };

    public async Task<JsonObject> ExportDocumentAsync(
        WorkspaceProfile profile, string path)
    {
        await Files.ExportAsync(path, profile);

        return JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
    }

    public static void AssertEquivalent(
        WorkspaceProfile expected, WorkspaceProfile actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Applications.Count, actual.Applications.Count);

        // Record equality alone does not compare the contents of collection
        // properties. Check argument order and every application field.
        for (var i = 0; i < expected.Applications.Count; i++)
        {
            var left = expected.Applications[i];
            var right = actual.Applications[i];

            Assert.Equal(left.Id, right.Id);
            Assert.Equal(left.Name, right.Name);
            Assert.Equal(left.ExecutablePath, right.ExecutablePath);
            Assert.Equal(left.Arguments.ToArray(), right.Arguments.ToArray());
            Assert.Equal(left.WorkingDirectory, right.WorkingDirectory);
            Assert.Equal(left.IsEnabled, right.IsEnabled);
            Assert.Equal(left.DelayBeforeStart, right.DelayBeforeStart);
            Assert.Equal(left.Placement, right.Placement);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
