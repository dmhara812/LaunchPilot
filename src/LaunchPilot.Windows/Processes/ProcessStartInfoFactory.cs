using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security;
using LaunchPilot.Core.Models.Runtime;

namespace LaunchPilot.Windows.Processes;

internal static class ProcessStartInfoFactory
{
    internal static bool TryCreate(
        ProcessLaunchRequest request,
        [NotNullWhen(true)] out ProcessStartInfo? startInfo,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(request);

        startInfo = null;
        error = string.Empty;

        if (!TryNormalizePath(request.ExecutablePath, out var executablePath))
        {
            error = "An absolute executable path with a drive letter is required.";
            return false;
        }

        if (!string.Equals(
                Path.GetExtension(executablePath),
                ".exe",
                StringComparison.OrdinalIgnoreCase))
        {
            error = "Only .exe files are supported.";
            return false;
        }

        if (!File.Exists(executablePath))
        {
            error = "The executable does not exist or is inaccessible.";
            return false;
        }

        string? workingDirectory;

        if (request.WorkingDirectory is null)
        {
            // Applications often resolve relative resources from their own folder.
            workingDirectory = Path.GetDirectoryName(executablePath);
        }
        else if (!TryNormalizePath(request.WorkingDirectory, out workingDirectory))
        {
            error = "An absolute working directory with a drive letter is required.";
            return false;
        }

        if (workingDirectory is null || !Directory.Exists(workingDirectory))
        {
            error = "The working directory does not exist or is inaccessible.";
            return false;
        }

        if (request.Arguments is null)
        {
            error = "The argument collection cannot be null.";
            return false;
        }

        var candidate = new ProcessStartInfo
        {
            FileName = executablePath,
            WorkingDirectory = workingDirectory,

            // Start the executable directly instead of using Windows Shell
            // file associations or elevation verbs.
            UseShellExecute = false
        };

        foreach (var argument in request.Arguments)
        {
            if (argument is null || argument.Contains('\0'))
            {
                error = "Arguments cannot contain null values or null characters.";
                return false;
            }

            // Keep each argument separate; .NET handles command-line escaping.
            // Empty strings are valid arguments.
            candidate.ArgumentList.Add(argument);
        }

        startInfo = candidate;
        return true;
    }

    private static bool TryNormalizePath(
        string? path,
        [NotNullWhen(true)] out string? normalizedPath)
    {
        normalizedPath = null;

        // The initial policy supports drive-rooted Windows paths only.
        // In particular, C:app.exe is drive-relative, not fully qualified.
        if (string.IsNullOrWhiteSpace(path) ||
            path.Length < 3 ||
            !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' ||
            (path[2] != '\\' && path[2] != '/') ||
            !Path.IsPathFullyQualified(path))
        {
            return false;
        }

        try
        {
            normalizedPath = Path.GetFullPath(path);
            return true;
        }
        catch (Exception exception) when (
            exception is ArgumentException or
            NotSupportedException or
            IOException or
            UnauthorizedAccessException or
            SecurityException)
        {
            return false;
        }
    }
}