using LaunchPilot.Core.Interfaces;
using LaunchPilot.Core.Models;

namespace LaunchPilot.Persistence.Profiles;

public sealed class JsonWorkspaceProfileFileService : IWorkspaceProfileFileService
{
    public async Task<WorkspaceProfile> ImportAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var path = ProfileFileIO.NormalizeJsonPath(filePath);

        var bytes = await ProfileFileIO.ReadAsync(
            path, cancellationToken).ConfigureAwait(false);

        var profile = ProfileJsonCodec.Decode(bytes);

        cancellationToken.ThrowIfCancellationRequested();

        // The caller receives data for review. No store, launcher or
        // window manager is involved in reading an imported profile.
        return profile;
    }

    public async Task ExportAsync(
        string filePath,
        WorkspaceProfile profile,
        bool overwrite = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var path = ProfileFileIO.NormalizeJsonPath(filePath);

        var bytes = ProfileJsonCodec.Encode(profile);

        var mode = overwrite
            ? ProfileFileWriteMode.CreateOrReplace
            : ProfileFileWriteMode.CreateNew;

        await ProfileFileIO.WriteAsync(
            path, bytes, mode, cancellationToken).ConfigureAwait(false);
    }
}