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
    /// Creates a database with the table of <see cref="SampleDaxModel"/>, which isn't a calculated one. Unlike that
    /// model, it says which measure Manage Dates created.
    /// </summary>
    public static Database CreateDatabase()
    {
        var table = new Table
        {
            Name = "Sales",
            Columns =
            {
                CreateColumn("Amount", DataType.Decimal),
                CreateColumn("Order Date", DataType.DateTime),
            },
            Partitions =
            {
                new Partition
                {
                    Name = "Sales",
                    Source = new MPartitionSource
                    {
                        Expression = "let Source = ... in Source",
                    },
                },
            },
        };
        foreach (var measure in SampleDaxModel.Create().Tables[0].Measures)
        {
            table.Measures.Add(new Measure
            {
                Name = measure.MeasureName.Name,
                Expression = measure.MeasureExpression.Expression,
            });
        }

        table.Measures["YTD Amount"].Annotations.Add(new Annotation
        {
            Name = "SQLBI_Template",
            Value = "TimeIntelligence",
        });

        return new Database("Sales")
        {
            CompatibilityLevel = 1600,
            Model = new Model
            {
                Culture = "en-US",
                Tables =
                {
                    table,
                },
            },
        };
    }

    private static DataColumn CreateColumn(string name, DataType dataType)
    {
        return new DataColumn
        {
            Name = name,
            DataType = dataType,
            SourceColumn = name,
        };
    }
}
