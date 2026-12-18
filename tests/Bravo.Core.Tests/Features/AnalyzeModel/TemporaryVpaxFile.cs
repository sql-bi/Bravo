using System;
using System.IO;
using Dax.Vpax.Tools;

namespace Bravo.Core.Tests.Features.AnalyzeModel;

/// <summary>
/// A VPAX file in the temporary folder, deleted when the test disposes of it. The host's and the window's tests compile
/// this file too.
/// </summary>
internal sealed class TemporaryVpaxFile : IDisposable
{
    private TemporaryVpaxFile(string path)
    {
        Path = path;
    }

    public string Path { get; }

    public static TemporaryVpaxFile Create(Dax.Metadata.Model daxModel)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{Guid.NewGuid()}.vpax");
        VpaxTools.ExportVpax(path, daxModel);

        return new TemporaryVpaxFile(path);
    }

    public void Dispose()
    {
        File.Delete(Path);
    }
}
