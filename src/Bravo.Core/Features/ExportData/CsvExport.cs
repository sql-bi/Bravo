using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Exports tables of a report to the folder that the user picked, each one to a CSV file of its own. Run it only once.
/// </summary>
internal sealed class CsvExport(string reportId, IReadOnlyList<TableFile> files, SaveFolder folder, CsvOptions options)
{
    private readonly List<ExportedTable> _exportedTables = [];
    private readonly IReadOnlyList<TableFile> _files = files;
    private readonly SaveFolder _folder = folder;
    private readonly CsvOptions _options = options;
    private readonly string _reportId = reportId;
    private volatile ExportedTable? _currentTable;

    /// <summary>
    /// Gets the table that is being exported, or <see langword="null"/> before the first one. Other threads can read it
    /// while the export is running.
    /// </summary>
    public ExportedTable? CurrentTable => _currentTable;

    public string FolderPath => _folder.Path;

    /// <summary>
    /// Exports the tables one after the other, and stops at the first error. The files that are already complete stay.
    /// </summary>
    public async Task<Result<ExportedTable[]>> RunAsync(
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var result = await reportProvider.ReadTablesAsync(
            _reportId,
            reader => ExportTables(reader, cancellationToken),
            cancellationToken);

        return result.IsSuccess ? result : AddProgress(result.Error);
    }

    /// <summary>
    /// Adds to an error how many tables were exported before it.
    /// </summary>
    private Error AddProgress(Error error)
    {
        // The export hasn't reached the first table yet.
        if (_currentTable is null)
        {
            return error;
        }

        var progress = DescribeProgress();

        return error with
        {
            Detail = string.IsNullOrEmpty(error.Detail) ? progress : $"{error.Detail}\n{progress}",
        };
    }

    private string DescribeProgress()
    {
        var exportedCount = _exportedTables.Count;
        if (exportedCount == 0)
        {
            return "No tables were exported.";
        }

        // The error comes from the check that follows the last file.
        if (exportedCount == _files.Count)
        {
            return "All the files were written, but some may contain older data than others.";
        }

        var verb = exportedCount == 1 ? "was" : "were";

        return $"{exportedCount} of {_files.Count} tables {verb} exported before this error. "
            + "The others were not exported.";
    }

    private Result<ExportedTable[]> ExportTables(IDesktopTableReader reader, CancellationToken cancellationToken)
    {
        var tableNames = _files.Select(file => file.TableName).ToList();
        // The report can change while the user picks the folder.
        var missingNames = tableNames.Except(reader.TableNames).ToList();
        if (missingNames.Count > 0)
        {
            return ExportDataErrors.TablesNotFound(missingNames);
        }

        foreach (var file in _files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var table = ExportTable(reader, file);
            if (!table.IsSuccess)
            {
                return table.Error;
            }

            _exportedTables.Add(table.Value);
        }

        // Each file is correct on its own, but files written before and after a refresh don't match each other.
        return reader.FindRefreshedTable(tableNames) is { } refreshedTable
            ? DesktopReportErrors.DataChanged(refreshedTable)
            : _exportedTables.ToArray();
    }

    private Result<ExportedTable> ExportTable(IDesktopTableReader reader, TableFile file)
    {
        var path = Path.Combine(_folder.Path, file.FileName);
        var overwrite = _folder.FilesToReplace.Contains(file.FileName);
        _currentTable = new ExportedTable(file.TableName, RowCount: 0);

        try
        {
            // Create the folder only for the first table. If it disappears later, the files that are already in it are
            // gone too, so the export must fail.
            if (_exportedTables.Count == 0)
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
            return ExportDataErrors.WriteFailed(file, exception);
        }
    }

    private Result<ExportedTable> WriteTable(IDesktopTableReader reader, string tableName, Stream stream)
    {
        using var writer = new CsvTableWriter(stream, tableName, _options);
        var result = reader.ReadTable(tableName, batch =>
        {
            var rowCount = writer.WriteRows(batch);
            _currentTable = new ExportedTable(tableName, writer.RowCount);

            return rowCount;
        });

        return result.IsSuccess ? new ExportedTable(tableName, writer.RowCount) : result.Error;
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
