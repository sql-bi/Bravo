using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Bravo.Tests.Shared;

internal static class TestDataFolder
{
    /// <summary>
    /// Runs before any test, so that one that forgets to set a data folder doesn't use the user's.
    /// </summary>
    [ModuleInitializer]
    internal static void ReplaceDefault()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Bravo.Tests", Path.GetRandomFileName());
        Environment.SetEnvironmentVariable("BRAVO_DATA_FOLDER", folder);
    }
}
