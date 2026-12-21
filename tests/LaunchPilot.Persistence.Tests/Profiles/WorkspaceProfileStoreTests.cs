using LaunchPilot.Core.Models.Persistence;
using LaunchPilot.Persistence.Profiles;

namespace LaunchPilot.Persistence.Tests.Profiles;

public sealed class WorkspaceProfileStoreTests
{
    [Fact]
    public async Task List_NewStore_ReturnsEmptyCatalog()
    {
        using var fixture = new ProfileTestFixture();

        var catalog = await fixture.Store.ListAsync();

        Assert.Empty(catalog.Profiles);
        Assert.Empty(catalog.Issues);
        Assert.True(Directory.Exists(fixture.StoreDirectory));
    }

    [Fact]
    public async Task Create_FindInNewStore_PreservesProfileAndFileName()
    {
        using var fixture = new ProfileTestFixture();
        var profile = ProfileTestFixture.NewProfile();

        await fixture.Store.CreateAsync(profile);

        Assert.True(File.Exists(fixture.PathFor(profile.Id)));

        // Reopening the store demonstrates persistence outside the original
        // service instance, not an in-memory cache.
        var reopened = new JsonWorkspaceProfileStore(fixture.StoreDirectory);
        var loaded = await reopened.FindAsync(profile.Id);

        Assert.NotNull(loaded);
        ProfileTestFixture.AssertEquivalent(profile, loaded);
    }

    [Fact]
    public async Task Create_SameNameWithDistinctIds_PermitsBothAndSorts()
    {
        using var fixture = new ProfileTestFixture();
        var first = ProfileTestFixture.NewProfile("Zeta");
        var second = ProfileTestFixture.NewProfile("Alpha");
        var third = ProfileTestFixture.NewProfile("Alpha");

        await fixture.Store.CreateAsync(first);
        await fixture.Store.CreateAsync(second);
        await fixture.Store.CreateAsync(third);

        var catalog = await fixture.Store.ListAsync();

        var expected = new[] { first, second, third }
            .OrderBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(profile => profile.Id)
            .Select(profile => profile.Id)
            .ToArray();

        Assert.Equal(expected, catalog.Profiles.Select(profile => profile.Id).ToArray());
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public async Task Create_NameWithPathCharacters_UsesGuidFileName()
    {
        using var fixture = new ProfileTestFixture();
        var profile = ProfileTestFixture.NewProfile(@"..\Another Profile");

        await fixture.Store.CreateAsync(profile);

        var file = Assert.Single(Directory.EnumerateFiles(
            fixture.StoreDirectory, "*.json"));

        Assert.Equal(fixture.PathFor(profile.Id), file);
    }

    [Fact]
    public async Task Create_ExistingId_RejectsAndPreservesOriginal()
    {
        using var fixture = new ProfileTestFixture();
        var profile = ProfileTestFixture.NewProfile();

        await fixture.Store.CreateAsync(profile);

        var path = fixture.PathFor(profile.Id);
        var before = await File.ReadAllBytesAsync(path);

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Store.CreateAsync(profile with { Name = "Duplicate" }));

        Assert.Equal(WorkspaceProfileFileError.AlreadyExists, error.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(path));
        Assert.Empty(Directory.EnumerateFiles(fixture.StoreDirectory, "*.tmp"));
    }

    [Fact]
    public async Task Update_ExistingProfile_PublishesNewDocument()
    {
        using var fixture = new ProfileTestFixture();
        var profile = ProfileTestFixture.NewProfile();

        await fixture.Store.CreateAsync(profile);

        var changed = profile with { Name = "Updated" };
        await fixture.Store.UpdateAsync(changed);

        var reopened = new JsonWorkspaceProfileStore(fixture.StoreDirectory);
        var loaded = await reopened.FindAsync(profile.Id);

        Assert.NotNull(loaded);
        ProfileTestFixture.AssertEquivalent(changed, loaded);
        Assert.Empty(Directory.EnumerateFiles(fixture.StoreDirectory, "*.tmp"));
    }

    [Fact]
    public async Task Update_MissingProfile_DoesNotCreateFile()
    {
        using var fixture = new ProfileTestFixture();
        var profile = ProfileTestFixture.NewProfile();

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Store.UpdateAsync(profile));

        Assert.Equal(WorkspaceProfileFileError.NotFound, error.Error);
        Assert.False(File.Exists(fixture.PathFor(profile.Id)));
    }

    [Fact]
    public async Task Update_CorruptedExistingProfile_PreservesOriginal()
    {
        using var fixture = new ProfileTestFixture();
        var profile = ProfileTestFixture.NewProfile();

        await fixture.Store.CreateAsync(profile);

        var path = fixture.PathFor(profile.Id);
        await File.WriteAllTextAsync(path, "{");
        var before = await File.ReadAllBytesAsync(path);

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Store.UpdateAsync(profile with { Name = "Changed" }));

        Assert.Equal(WorkspaceProfileFileError.InvalidDocument, error.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task List_MixedFiles_ReturnsValidProfilesAndIndividualIssues()
    {
        using var fixture = new ProfileTestFixture();
        var valid = ProfileTestFixture.NewProfile();

        await fixture.Store.CreateAsync(valid);

        var corruptedId = Guid.NewGuid();
        await File.WriteAllTextAsync(fixture.PathFor(corruptedId), "{");

        var wrongId = Guid.NewGuid();
        File.Copy(fixture.PathFor(valid.Id), fixture.PathFor(wrongId));

        await File.WriteAllTextAsync(
            Path.Combine(fixture.StoreDirectory, "unexpected.json"), "{}");

        // Simulate a temporary file left after an interrupted write.
        await File.WriteAllTextAsync(
            Path.Combine(fixture.StoreDirectory, ".launchpilot-test.tmp"), "{");

        var catalog = await fixture.Store.ListAsync();

        Assert.Equal(valid.Id, Assert.Single(catalog.Profiles).Id);
        Assert.Equal(3, catalog.Issues.Count);
        Assert.Contains(catalog.Issues, issue =>
            issue.Error == WorkspaceProfileFileError.InvalidDocument &&
            issue.FileName == $"{corruptedId:D}.json");
        Assert.Contains(catalog.Issues, issue =>
            issue.Error == WorkspaceProfileFileError.IdentityMismatch &&
            issue.FileName == $"{wrongId:D}.json");
        Assert.Contains(catalog.Issues, issue =>
            issue.Error == WorkspaceProfileFileError.InvalidFileName &&
            issue.FileName == "unexpected.json");
    }

    [Fact]
    public async Task Find_MissingReturnsNull_CorruptedThrows()
    {
        using var fixture = new ProfileTestFixture();
        var profile = ProfileTestFixture.NewProfile();

        Assert.Null(await fixture.Store.FindAsync(profile.Id));

        await fixture.Store.CreateAsync(profile);
        await File.WriteAllTextAsync(fixture.PathFor(profile.Id), "{");

        var error = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Store.FindAsync(profile.Id));

        Assert.Equal(WorkspaceProfileFileError.InvalidDocument, error.Error);
    }

    [Fact]
    public async Task Delete_ExistingThenMissing_DoesNotAffectOtherProfiles()
    {
        using var fixture = new ProfileTestFixture();
        var first = ProfileTestFixture.NewProfile();
        var second = ProfileTestFixture.NewProfile();

        await fixture.Store.CreateAsync(first);
        await fixture.Store.CreateAsync(second);

        Assert.True(await fixture.Store.DeleteAsync(first.Id));
        Assert.False(await fixture.Store.DeleteAsync(first.Id));
        Assert.Null(await fixture.Store.FindAsync(first.Id));

        var remaining = await fixture.Store.FindAsync(second.Id);
        Assert.NotNull(remaining);
        ProfileTestFixture.AssertEquivalent(second, remaining);
    }

    [Fact]
    public async Task Import_DoesNotSave_RequiresExplicitCreate()
    {
        using var fixture = new ProfileTestFixture();
        var original = ProfileTestFixture.NewProfile();
        var path = fixture.ExportPath();

        await fixture.Files.ExportAsync(path, original);
        var before = await File.ReadAllBytesAsync(path);

        var imported = await fixture.Files.ImportAsync(path);

        // Parsing external data has no side effects on local profiles.
        Assert.Empty((await fixture.Store.ListAsync()).Profiles);
        ProfileTestFixture.AssertEquivalent(original, imported);

        await fixture.Store.CreateAsync(imported);

        var conflict = await Assert.ThrowsAsync<WorkspaceProfileFileException>(
            () => fixture.Store.CreateAsync(imported));

        Assert.Equal(WorkspaceProfileFileError.AlreadyExists, conflict.Error);

        // An explicit new workspace ID preserves both profiles.
        await fixture.Store.CreateAsync(imported with { Id = Guid.NewGuid() });
        Assert.Equal(2, (await fixture.Store.ListAsync()).Profiles.Count);
        Assert.Equal(before, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Create_PreCancelled_DoesNotWriteFile()
    {
        using var fixture = new ProfileTestFixture();
        var profile = ProfileTestFixture.NewProfile();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => fixture.Store.CreateAsync(profile, cancellation.Token));

        Assert.False(File.Exists(fixture.PathFor(profile.Id)));
    }

    [Fact]
    public async Task Create_ConcurrentSameId_OnlyOneSucceeds()
    {
        using var fixture = new ProfileTestFixture();
        var profile = ProfileTestFixture.NewProfile();

        async Task<WorkspaceProfileFileError?> TryCreateAsync()
        {
            try
            {
                await fixture.Store.CreateAsync(profile);
                return null;
            }
            catch (WorkspaceProfileFileException error)
            {
                return error.Error;
            }
        }

        var results = await Task.WhenAll(TryCreateAsync(), TryCreateAsync());

        Assert.Single(results, result => result is null);
        Assert.Single(results, result => result == WorkspaceProfileFileError.AlreadyExists);

        var catalog = await fixture.Store.ListAsync();
        Assert.Single(catalog.Profiles);
        Assert.Empty(catalog.Issues);
    }
}
