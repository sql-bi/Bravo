using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Tests;

/// <summary>
/// Gives each test its own folder for the browser's data, and so its own browser processes: tests that end those
/// processes, or change what the browser remembers, can't affect the others.
/// </summary>
internal sealed class UserDataFolders
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "Bravo.Tests", Path.GetRandomFileName());

    public string Create()
    {
        return Directory.CreateDirectory(Path.Combine(_root, Path.GetRandomFileName())).FullName;
    }

    public async ValueTask DeleteAsync()
    {
        // The browsers of the last tests take a moment to exit, and their folders can't be deleted until they do.
        for (var attempt = 1; attempt <= 20 && Directory.Exists(_root); attempt++)
        {
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
            }
        }
    }
}
