using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Vpax;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.DataModel;

internal sealed class Model
{
    /// <summary>
    /// Initializes the model from the one of VertiPaq Analyzer. A report also has its Tabular database, which holds
    /// what VertiPaq Analyzer leaves out.
    /// </summary>
    internal Model(Dax.Metadata.Model daxModel, Database? database = null)
    {
        Tables = [.. daxModel.Tables.Where(IsAnalyzed).Select(CreateTable)];
        var columns = Tables.SelectMany(table => table.Columns).ToList();
        TotalSize = columns.Sum(column => column.TotalSize);
        ColumnCount = columns.Count;
        UnreferencedColumnCount = columns.Count(column => !column.IsReferenced);
        IsObfuscated = daxModel.IsObfuscated;
        var daxMeasures = daxModel.Tables.SelectMany(table => table.Measures);
        Measures = [.. daxMeasures.Select(measure => new Measure(measure, database))];
        Source = new ModelSource(daxModel, database?.Server);
    }

    public IReadOnlyList<Table> Tables { get; }

    public long TotalSize { get; }

    public int ColumnCount { get; }

    public int UnreferencedColumnCount { get; }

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
        return !daxTable.IsPrivate && !daxTable.IsLocalDateTable && !daxTable.IsTemplateDateTable;
    }

    private Table CreateTable(Dax.Metadata.Table daxTable)
    {
        return new Table(this, daxTable);
    }
}
