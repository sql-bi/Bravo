using System.IO;
using Bravo.Core;
using Bravo.Host;

namespace Bravo.Tests.Shared;

internal static class TestHostOptions
{
    /// <summary>
    /// Creates options with a unique data folder, so that tests never touch the real one. The folder doesn't exist
    /// until the host saves something.
    /// </summary>
    public static BravoHostOptions Create(int port = 0)
    {
        return new BravoHostOptions
        {
            DataFolder = new DataFolder(Path.Combine(Path.GetTempPath(), "Bravo.Tests", Path.GetRandomFileName())),
            Port = port,
        };
    }
}
