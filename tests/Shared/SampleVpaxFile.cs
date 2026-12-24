using System.IO;
using Dax.Vpax.Tools;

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
}
