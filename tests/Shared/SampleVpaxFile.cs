using System.IO;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Tests.Shared;

/// <summary>
/// A VPAX file that holds <see cref="SampleDaxModel"/>.
/// </summary>
internal static class SampleVpaxFile
{
    public static byte[] Create()
    {
        using var stream = new MemoryStream();
        VpaxTools.ExportVpax(stream, SampleDaxModel.Create());

        return stream.ToArray();
    }

    /// <summary>
    /// Creates what the engine client returns for a VPAX file, which also includes the Tabular database.
    /// </summary>
    public static VpaxTools.VpaxContent CreateContent()
    {
        return new VpaxTools.VpaxContent
        {
            DaxModel = SampleDaxModel.Create(),
            TomDatabase = new Database("Sales")
            {
                CompatibilityLevel = 1600,
                Model = new Model(),
            },
        };
    }
}
