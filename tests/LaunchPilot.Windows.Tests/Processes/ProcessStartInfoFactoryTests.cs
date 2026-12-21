using LaunchPilot.Core.Models.Runtime;
using LaunchPilot.Windows.Processes;

namespace LaunchPilot.Windows.Tests.Processes;

public sealed class ProcessStartInfoFactoryTests
{
    [Fact]
    public void TryCreate_ValidRequest_PreservesArgumentsAndWorkingDirectory()
    {
        using var layout = new TestLayout();

        string[] arguments =
        [
            "",
            "hello world",
            "café 日本語",
            "quoted \"text\"",
            "trailing\\",
            "&"
        ];

        var request = new ProcessLaunchRequest
        {
            ExecutablePath = layout.ExecutablePath,
            WorkingDirectory = layout.WorkingDirectory,
            Arguments = arguments
        };

        var created = ProcessStartInfoFactory.TryCreate(
            request, out var startInfo, out var error);

        Assert.True(created, error);
        Assert.NotNull(startInfo);
        Assert.False(startInfo.UseShellExecute);
        Assert.Equal(layout.ExecutablePath, startInfo.FileName);
        Assert.Equal(layout.WorkingDirectory, startInfo.WorkingDirectory);
        Assert.Equal(arguments, startInfo.ArgumentList.ToArray());
        Assert.Empty(startInfo.Arguments);
    }

    [Fact]
    public void TryCreate_NoWorkingDirectory_UsesExecutableDirectory()
    {
        using var layout = new TestLayout();

        var request = new ProcessLaunchRequest
        {
            ExecutablePath = layout.ExecutablePath
        };

        var created = ProcessStartInfoFactory.TryCreate(
            request, out var startInfo, out var error);

        Assert.True(created, error);
        Assert.NotNull(startInfo);
        Assert.Equal(
            Path.GetDirectoryName(layout.ExecutablePath),
            startInfo.WorkingDirectory);
    }

    [Theory]
    [InlineData("app.exe")]
    [InlineData(@"C:app.exe")]
    [InlineData(@"\\server\share\app.exe")]
    public void TryCreate_UnsupportedPath_ReturnsFailure(string path)
    {
        AssertRejected(new ProcessLaunchRequest
        {
            ExecutablePath = path
        });
    }

    [Fact]
    public void TryCreate_NonExecutableExtension_ReturnsFailure()
    {
        using var layout = new TestLayout();
        var path = Path.Combine(layout.Root, "document.txt");
        File.WriteAllText(path, "test data");

        AssertRejected(new ProcessLaunchRequest
        {
            ExecutablePath = path
        });
    }

    [Fact]
    public void TryCreate_MissingExecutable_ReturnsFailure()
    {
        using var layout = new TestLayout();

        AssertRejected(new ProcessLaunchRequest
        {
            ExecutablePath = Path.Combine(layout.Root, "missing.exe")
        });
    }

    [Fact]
    public void TryCreate_MissingWorkingDirectory_ReturnsFailure()
    {
        using var layout = new TestLayout();

        AssertRejected(new ProcessLaunchRequest
        {
            ExecutablePath = layout.ExecutablePath,
            WorkingDirectory = Path.Combine(layout.Root, "missing-folder")
        });
    }

    [Fact]
    public void TryCreate_NullArgumentCollection_ReturnsFailure()
    {
        using var layout = new TestLayout();

        AssertRejected(new ProcessLaunchRequest
        {
            ExecutablePath = layout.ExecutablePath,
            Arguments = null!
        });
    }

    [Fact]
    public void TryCreate_NullArgument_ReturnsFailure()
    {
        using var layout = new TestLayout();

        AssertRejected(new ProcessLaunchRequest
        {
            ExecutablePath = layout.ExecutablePath,
            Arguments = new string[] { null! }
        });
    }

    [Fact]
    public void TryCreate_ArgumentWithNullCharacter_ReturnsFailure()
    {
        using var layout = new TestLayout();

        AssertRejected(new ProcessLaunchRequest
        {
            ExecutablePath = layout.ExecutablePath,
            Arguments = new[] { "invalid\0argument" }
        });
    }

    private static void AssertRejected(ProcessLaunchRequest request)
    {
        var created = ProcessStartInfoFactory.TryCreate(
            request, out var startInfo, out var error);

        Assert.False(created);
        Assert.Null(startInfo);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    private sealed class TestLayout : IDisposable
    {
        public string Root { get; }
        public string ExecutablePath { get; }
        public string WorkingDirectory { get; }

        public TestLayout()
        {
            Root = Path.GetFullPath(Path.Combine(
                Path.GetTempPath(),
                "LaunchPilot Tests",
                $"execução-{Guid.NewGuid():N}"));

            Directory.CreateDirectory(Root);

            WorkingDirectory = Path.Combine(Root, "working folder");
            Directory.CreateDirectory(WorkingDirectory);

            ExecutablePath = Path.Combine(Root, "test app.exe");

            // This file is never executed; it only exercises path validation.
            File.WriteAllText(ExecutablePath, "test fixture");
        }

        public void Dispose()
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
