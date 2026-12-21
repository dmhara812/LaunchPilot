using LaunchPilot.Core.Interfaces;
using LaunchPilot.Core.Models;
using LaunchPilot.Core.Models.Persistence;

namespace LaunchPilot.Persistence.Profiles;

public sealed class JsonWorkspaceProfileStore : IWorkspaceProfileStore
{
    private readonly string _directory;

    // Serialize operations within this store instance. Cross-process
    // coordination and optimistic revision checks are not part of V1.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonWorkspaceProfileStore(string storageDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageDirectory);

        if (!Path.IsPathFullyQualified(storageDirectory))
        {
            throw new ArgumentException(
                "An absolute profile storage directory is required.",
                nameof(storageDirectory));
        }

        _directory = Path.GetFullPath(storageDirectory);
    }

    public static JsonWorkspaceProfileStore CreateDefault()
    {
        var localData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrWhiteSpace(localData))
        {
            throw new InvalidOperationException(
                "The current user's local application data directory is unavailable.");
        }

        return new JsonWorkspaceProfileStore(
            Path.Combine(localData, "LaunchPilot", "Profiles"));
    }

    public async Task<WorkspaceProfileCatalog> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            Directory.CreateDirectory(_directory);

            var profiles = new List<WorkspaceProfile>();
            var issues = new List<WorkspaceProfileFileIssue>();

            // A global enumeration failure propagates. A broken individual
            // document is reported without hiding the remaining valid ones.
            foreach (var path in Directory.EnumerateFiles(
                _directory, "*.json", SearchOption.TopDirectoryOnly))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var fileName = Path.GetFileName(path);
                var stem = Path.GetFileNameWithoutExtension(path);

                if (!Guid.TryParseExact(stem, "D", out var id) ||
                    id == Guid.Empty ||
                    !string.Equals(fileName, FileName(id), StringComparison.Ordinal))
                {
                    issues.Add(new WorkspaceProfileFileIssue(
                        fileName,
                        WorkspaceProfileFileError.InvalidFileName,
                        "The file name is not a canonical workspace profile GUID."));

                    continue;
                }

                try
                {
                    profiles.Add(await ReadProfileAsync(
                        path, id, cancellationToken).ConfigureAwait(false));
                }
                catch (WorkspaceProfileFileException exception)
                {
                    issues.Add(new WorkspaceProfileFileIssue(
                        fileName, exception.Error, exception.Message));
                }
                catch (Exception exception) when (
                    exception is IOException or UnauthorizedAccessException)
                {
                    issues.Add(new WorkspaceProfileFileIssue(
                        fileName,
                        WorkspaceProfileFileError.ReadFailed,
                        "The workspace profile file could not be read."));
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            var sortedProfiles = profiles
                .OrderBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(profile => profile.Id)
                .ToArray();

            var sortedIssues = issues
                .OrderBy(issue => issue.FileName, StringComparer.Ordinal)
                .ToArray();

            return new WorkspaceProfileCatalog(
                Array.AsReadOnly(sortedProfiles),
                Array.AsReadOnly(sortedIssues));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<WorkspaceProfile?> FindAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var path = GetProfilePath(id);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await FindCoreAsync(
                path, id, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task CreateAsync(
        WorkspaceProfile profile,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var bytes = ProfileJsonCodec.Encode(profile);
        var path = GetProfilePath(profile.Id);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            Directory.CreateDirectory(_directory);

            // The final move rejects an existing destination, even when
            // another store happened to create it during the write.
            await ProfileFileIO.WriteAsync(
                path,
                bytes,
                ProfileFileWriteMode.CreateNew,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpdateAsync(
        WorkspaceProfile profile,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var bytes = ProfileJsonCodec.Encode(profile);
        var path = GetProfilePath(profile.Id);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var current = await FindCoreAsync(
                path, profile.Id, cancellationToken).ConfigureAwait(false);

            if (current is null)
            {
                throw new WorkspaceProfileFileException(
                    WorkspaceProfileFileError.NotFound,
                    "The workspace profile does not exist.");
            }

            // FindCoreAsync also confirms the existing file is valid and
            // its embedded ID matches the requested ID. Do not silently
            // overwrite a corrupted or mismatched file.
            await ProfileFileIO.WriteAsync(
                path,
                bytes,
                ProfileFileWriteMode.ReplaceExisting,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var path = GetProfilePath(id);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                // Unlike File.Exists, this distinguishes not-found from
                // access failures. Deletion is an explicit operation.
                _ = File.GetAttributes(path);
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();

            File.Delete(path);

            // No cancellation check after the external delete completed.
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task<WorkspaceProfile?> FindCoreAsync(
        string path,
        Guid id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            return await ReadProfileAsync(
                path, id, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static async Task<WorkspaceProfile> ReadProfileAsync(
        string path,
        Guid expectedId,
        CancellationToken cancellationToken)
    {
        var bytes = await ProfileFileIO.ReadAsync(
            path, cancellationToken).ConfigureAwait(false);

        var profile = ProfileJsonCodec.Decode(bytes);

        if (profile.Id != expectedId)
        {
            throw new WorkspaceProfileFileException(
                WorkspaceProfileFileError.IdentityMismatch,
                "The workspace profile ID does not match its file name.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        return profile;
    }

    private string GetProfilePath(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "A non-empty workspace profile ID is required.", nameof(id));
        }

        return Path.Combine(_directory, FileName(id));
    }

    private static string FileName(Guid id) => $"{id:D}.json";
}