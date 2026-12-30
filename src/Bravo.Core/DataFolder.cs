using System;
using System.IO;
using System.Threading;

namespace Bravo.Core;

/// <summary>
/// Represents the folder where Bravo keeps the user's data.
/// </summary>
internal sealed class DataFolder(string path)
{
    // Keeps development builds away from the settings of an installed copy of Bravo.
#if DEBUG
    private const string DefaultName = "Bravo.Development";
#else
    private const string DefaultName = "Bravo";
#endif
    private const int MaxAttempts = 5;

    private static readonly TimeSpan s_retryDelay = TimeSpan.FromMilliseconds(100);

    private readonly string _path = path;

    /// <summary>
    /// Gets the folder of the current user, or the one in the <c>BRAVO_DATA_FOLDER</c> environment variable.
    /// </summary>
    public static DataFolder Default =>
        new(Environment.GetEnvironmentVariable("BRAVO_DATA_FOLDER") ?? GetDefaultPath());

    public void Create()
    {
        Directory.CreateDirectory(_path);
    }

    public string GetPath(string name)
    {
        return Path.Combine(_path, name);
    }

    /// <summary>
    /// Returns the content of a file, or <see langword="null"/> if it doesn't exist.
    /// </summary>
    public byte[]? ReadFile(string name)
    {
        var path = GetPath(name);
        byte[]? content = null;
        RunWithRetries(() => content = File.Exists(path) ? File.ReadAllBytes(path) : null);

        return content;
    }

    /// <summary>
    /// Replaces the content of a file. If this fails, the file keeps its old content.
    /// </summary>
    public void WriteFile(string name, byte[] content)
    {
        var temporaryPath = GetTemporaryPath(name);
        try
        {
            RunWithRetries(() =>
            {
                Create();
                // Writing straight to the file empties it first, so a full disk or a crash would lose the user's data.
                File.WriteAllBytes(temporaryPath, content);
                File.Move(temporaryPath, GetPath(name), overwrite: true);
            });
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            // Don't leave behind what the caller reports as not saved, such as the tokens of an account.
            TryDelete(temporaryPath);

            throw;
        }
    }

    public void DeleteFile(string name)
    {
        RunWithRetries(() =>
        {
            if (Directory.Exists(_path))
            {
                File.Delete(GetPath(name));
                // Bravo leaves this one behind if it's stopped while it writes.
                File.Delete(GetTemporaryPath(name));
            }
        });
    }

    private string GetTemporaryPath(string name)
    {
        return GetPath(Path.ChangeExtension(name, $".tmp{Path.GetExtension(name)}"));
    }

    private static void RunWithRetries(Action operation)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                operation();

                return;
            }
            catch (Exception exception)
                when (attempt < MaxAttempts && IsFileError(exception))
            {
                // Another program, such as antivirus software, can briefly have the file open.
                Thread.Sleep(s_retryDelay);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            // The caller reports the first error, which explains more.
        }
    }

    private static bool IsFileError(Exception exception)
    {
        return exception is IOException or UnauthorizedAccessException;
    }

    private static string GetDefaultPath()
    {
        // Without DoNotVerify, GetFolderPath returns an empty string on Linux if the folder doesn't exist.
        var localApplicationData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);

        return Path.Combine(localApplicationData, DefaultName);
    }
}
