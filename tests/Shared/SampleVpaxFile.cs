using System.IO;
using Dax.Vpax.Obfuscator;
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
    /// Creates an obfuscated file and the dictionary that restores its names.
    /// </summary>
    public static (byte[] File, byte[] Dictionary) CreateObfuscated()
    {
        var model = SampleDaxModel.Create();
        using var dictionary = new MemoryStream();
        new VpaxObfuscator().Obfuscate(model).WriteTo(dictionary, leaveOpen: true);
        using var file = new MemoryStream();
        VpaxTools.ExportVpax(file, model);

        return (file.ToArray(), dictionary.ToArray());
    }

    /// <summary>
    /// Creates what the engine client returns for a VPAX file, which also includes the Tabular database.
    /// </summary>
    public static VpaxTools.VpaxContent CreateContent()
    {
        return new VpaxTools.VpaxContent
        {
            DaxModel = SampleDaxModel.Create(),
            TomDatabase = CreateDatabase(),
        };
    }

    /// <summary>
    /// Creates a database that has only what the other model leaves out: the annotation of Manage Dates.
    /// </summary>
    public static Database CreateDatabase()
    {
        var measure = new Measure
        {
            Name = "YTD Amount",
            Annotations =
            {
                new Annotation
                {
                    Name = "SQLBI_Template",
                    Value = "TimeIntelligence",
                },
            },
        };
        var table = new Table
        {
            Name = "Sales",
            Measures =
            {
                measure,
            },
        };

        return new Database("Sales")
        {
            CompatibilityLevel = 1600,
            Model = new Model
            {
                Tables =
                {
                    table,
                },
            },
        };
    }
}
