using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Bravo.Core.AnalysisServices;
using Bravo.Core.Files;
using Bravo.Core.PowerBI;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Exports tables of a model to the folder that the user picked, each one to a CSV file of its own. If the export
/// fails or is canceled, the files that are already complete stay.
/// </summary>
internal sealed class CsvExport(
    IModelProvider modelProvider,
    string modelId,
    IReadOnlyList<TableFile> files,
    SaveFolder folder,
    CsvOptions options)
    : TableExport(modelProvider, modelId, [.. files.Select(file => file.TableName)])
{
    private readonly IReadOnlyList<TableFile> _files = files;
    private readonly SaveFolder _folder = folder;
    private readonly CsvOptions _options = options;

    public override Result Open(IFileLauncher launcher)
    {
        return launcher.LaunchFolder(_folder.Path);
    }

    protected override string DescribeProgress()
    {
        if (ExportedCount == 0)
        {
            return "No tables were exported.";
        }

        // The error comes from the check that follows the last file.
        if (ExportedCount == _files.Count)
        {
            return "All the files were written, but some may contain older data than others.";
        }

        var verb = ExportedCount == 1 ? "was" : "were";

        return $"{ExportedCount} of {_files.Count} tables {verb} exported before this error. "
            + "The others were not exported.";
    }

    protected override Result<ExportedTable[]> ExportTables(
        TableReader reader,
        CancellationToken cancellationToken)
    {
        return ExportEach(_files, reader, file => ExportTable(reader, file), cancellationToken);
    }

    private Result<ExportedTable> ExportTable(TableReader reader, TableFile file)
    {
        var path = Path.Combine(_folder.Path, file.FileName);
        var overwrite = _folder.FilesToReplace.Contains(file.FileName);
        CurrentTable = new ExportedTable(file.TableName, RowCount: 0);

        try
        {
            // Create the folder only for the first table. If it disappears later, the files that are already in it are
            // gone too, so the export must fail.
            if (ExportedCount == 0)
            {
                Directory.CreateDirectory(_folder.Path);
            }

            if (overwrite)
            {
                EnsureWritable(path);
            }

            using var temporaryFile = TemporaryFile.Create(_folder.Path);
            var table = WriteTable(reader, file.TableName, temporaryFile.Content);
            if (table.IsSuccess)
            {
                temporaryFile.MoveTo(path, overwrite);
            }

            return table;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ExportDataErrors.WriteFailed(file.TableName, file.FileName, exception);
        }
    }

    private Result<ExportedTable> WriteTable(TableReader reader, string tableName, Stream stream)
    {
        using var writer = new CsvTableWriter(stream, tableName, _options);

        return ReadTable(reader, tableName, maxRowCount: null, writer.WriteRows);
    }

    /// <summary>
    /// Throws an exception if a file is read-only or open in another program. Otherwise, the user would find out only
    /// after Bravo has read the whole table.
    /// </summary>
    private static void EnsureWritable(string path)
    {
        if (File.Exists(path))
        {
            File.Open(path, FileMode.Open, FileAccess.Write).Dispose();
        }
    }
}
