using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Vpax;
using Dax.Template.Constants;
using Microsoft.AnalysisServices.Tabular;
using ReadWriteMode = Microsoft.AnalysisServices.ReadWriteMode;
using ServerLocation = Microsoft.AnalysisServices.ServerLocation;
using ServerMode = Microsoft.AnalysisServices.ServerMode;

namespace Bravo.Core.DataModel;

internal sealed class Model
{
    /// <summary>
    /// The annotation that Manage Dates adds to every table and measure that it creates.
    /// </summary>
    internal const string ManageDatesAnnotation = Attributes.SQLBI_TEMPLATE_ATTRIBUTE;

    /// <summary>
    /// Initializes the model from the one of VertiPaq Analyzer. A report also has its Tabular database, which holds
    /// what VertiPaq Analyzer leaves out.
    /// </summary>
    internal Model(Dax.Metadata.Model daxModel, Database? database = null)
    {
        Tables = [.. daxModel.Tables.Where(IsAnalyzed).Select(daxTable => new Table(this, daxTable, database))];
        var columns = Tables.SelectMany(table => table.Columns).ToList();
        TotalSize = columns.Sum(column => column.TotalSize);
        ColumnCount = columns.Count;
        UnreferencedColumnCount = columns.Count(column => !column.IsReferenced);
        Culture = daxModel.Culture;
        HasAutoDateTables = daxModel.Tables.Any(IsAutoDateTable);
        IsReadOnly = database?.ReadWriteMode == ReadWriteMode.ReadOnly;
        // The engine of the regular Power BI Desktop runs in SharePoint mode. The engines of the Power BI service don't,
        // but they're in the cloud.
        IsForReportServer = database?.Server is
        {
            ServerMode: not ServerMode.SharePoint,
            ServerLocation: not ServerLocation.Azure,
        };
        IsObfuscated = daxModel.IsObfuscated;
        var daxMeasures = daxModel.Tables.SelectMany(table => table.Measures);
        Measures = [.. daxMeasures.Select(measure => new Measure(measure, database))];
        Source = new ModelSource(daxModel, database?.Server);
    }

    public IReadOnlyList<Table> Tables { get; }

    public long TotalSize { get; }

    public int ColumnCount { get; }

    public int UnreferencedColumnCount { get; }

    /// <summary>
    /// Gets the name of the model's culture, such as <c>en-US</c>.
    /// </summary>
    public string? Culture { get; }

    /// <summary>
    /// Gets a value indicating whether the auto date/time option of Power BI Desktop has added its date tables to the
    /// model.
    /// </summary>
    public bool HasAutoDateTables { get; }

    public bool IsReadOnly { get; }

    /// <summary>
    /// Gets a value indicating whether the report is open in Power BI Desktop for Report Server.
    /// </summary>
    public bool IsForReportServer { get; }

    public bool IsObfuscated { get; }

    /// <summary>
    /// Gets the measures of every table, including the ones that <see cref="Tables"/> leaves out.
    /// </summary>
    public IReadOnlyList<Measure> Measures { get; }

    public ModelSource Source { get; }

    /// <summary>
    /// Determines whether the user designed a table. Power BI Desktop adds the others by itself: private tables, and
    /// the date tables of the auto date/time option.
    /// </summary>
    private static bool IsAnalyzed(Dax.Metadata.Table daxTable)
    {
        return !daxTable.IsPrivate && !IsAutoDateTable(daxTable);
    }

    private static bool IsAutoDateTable(Dax.Metadata.Table daxTable)
    {
        return daxTable.IsLocalDateTable || daxTable.IsTemplateDateTable;
    }
}
