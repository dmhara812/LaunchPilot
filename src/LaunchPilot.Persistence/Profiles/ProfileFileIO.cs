using LaunchPilot.Core.Models.Persistence;

namespace LaunchPilot.Persistence.Profiles;

internal enum ProfileFileWriteMode
{
    CreateNew,
    ReplaceExisting,
    CreateOrReplace
}

internal static class ProfileFileIO
{
    internal static string NormalizeJsonPath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!Path.IsPathFullyQualified(filePath))
        {
            throw new ArgumentException(
                "An absolute JSON file path is required.", nameof(filePath));
        }

        var normalized = Path.GetFullPath(filePath);

        if (!string.Equals(
                Path.GetExtension(normalized),
                ".json",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "The profile file must have a .json extension.", nameof(filePath));
        }

        return normalized;
    }

    internal static async Task<byte[]> ReadAsync(
        string path,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 8192,
            options: FileOptions.Asynchronous | FileOptions.SequentialScan);

        // Check the initial length and also bound each read; the file
        // may change while being read on some filesystems.
        ProfileJsonCodec.EnsureSize(stream.Length);

        using var output = new MemoryStream();

        var buffer = new byte[8192];

        while (true)
        {
            var count = await stream.ReadAsync(
                buffer.AsMemory(), cancellationToken).ConfigureAwait(false);

            if (count == 0)
            {
                break;
            }

            ProfileJsonCodec.EnsureSize(output.Length + count);

            output.Write(buffer, 0, count);
        }

        cancellationToken.ThrowIfCancellationRequested();

        return output.ToArray();
    }

    internal static async Task WriteAsync(
        string destination,
        byte[] bytes,
        ProfileFileWriteMode mode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ProfileJsonCodec.EnsureSize(bytes.Length);

        var directory = Path.GetDirectoryName(destination)
            ?? throw new ArgumentException("A destination directory is required.");

        // Write beside the target so publishing never needs a cross-volume
        // move. The caller must explicitly choose an existing directory.
        var temporary = Path.Combine(
            directory,
            $".launchpilot-{Guid.NewGuid():N}.tmp");

        var ownsTemporary = false;

        try
        {
            await using (var stream = new FileStream(
                temporary,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 8192,
                options: FileOptions.Asynchronous))
            {
                ownsTemporary = true;

                await stream.WriteAsync(
                    bytes.AsMemory(), cancellationToken).ConfigureAwait(false);

                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

                // Request a flush of intermediate OS buffers before publish.
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();

            var replace = mode == ProfileFileWriteMode.ReplaceExisting ||
                (mode == ProfileFileWriteMode.CreateOrReplace &&
                 File.Exists(destination));

            try
            {
                if (replace)
                {
                    // Never delete the existing document before replacing it.
                    // If it disappeared or cannot be replaced, fail rather
                    // than silently degrading into a destructive write.
                    File.Replace(temporary, destination, destinationBackupFileName: null);
                }
                else
                {
                    File.Move(temporary, destination, overwrite: false);
                }
            }
            catch (FileNotFoundException) when (replace)
            {
                throw new WorkspaceProfileFileException(
                    WorkspaceProfileFileError.NotFound,
                    "The destination profile no longer exists.");
            }
            catch (IOException) when (!replace && File.Exists(destination))
            {
                throw new WorkspaceProfileFileException(
                    WorkspaceProfileFileError.AlreadyExists,
                    "A file already exists at the destination.");
            }

            // The external commit has completed. Do not turn it into an
            // apparent cancellation after the destination was published.
            ownsTemporary = false;
        }
        finally
        {
            if (ownsTemporary)
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (IOException)
                {
                    // Keep the original failure. A later catalog ignores
                    // temporary files; cleanup can be handled separately.
                }
                catch (UnauthorizedAccessException)
                {
                    // Keep the original failure.
                }
            }
        }
    }
}