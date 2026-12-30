using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Bravo.Core.AnalysisServices;
using Bravo.Core.Files;
using Bravo.Core.PowerBI;
using LargeXlsx;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Exports tables of a model to the Excel workbook that the user picked, each one to a sheet of its own. The workbook
/// appears, or replaces the old one, only when it's complete.
/// </summary>
/// <param name="overwrite">Whether the user agreed to replace the file that was there.</param>
internal sealed class ExcelExport(
    IModelProvider modelProvider,
    string modelId,
    IReadOnlyList<TableSheet> sheets,
    string path,
    bool overwrite,
    bool includeSummary)
    : TableExport(modelProvider, modelId, [.. sheets.Select(sheet => sheet.TableName)])
{
    private readonly bool _includeSummary = includeSummary;
    private readonly bool _overwrite = overwrite;
    private readonly string _path = path;
    private readonly IReadOnlyList<TableSheet> _sheets = sheets;

    /// <summary>
    /// Gets the maximum number of rows to export from each table. A sheet has room for 48,576 more, but the page and the
    /// documentation say a million.
    /// </summary>
    public long MaxRowCount { get; init; } = 1_000_000;

    /// <summary>
    /// Determines whether an export can replace what is at this path, if anything.
    /// </summary>
    public static Result ValidatePath(string path)
    {
        try
        {
            LockOldFile(path)?.Dispose();

            return Result.Success;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ExportDataErrors.FileNotReplaceable(exception);
        }
    }

    public override Result Open(IFileLauncher launcher)
    {
        return launcher.LaunchFile(_path);
    }

    protected override string DescribeProgress()
    {
        return "No tables were exported.";
    }

    protected override Result<ExportedTable[]> ExportTables(
        TableReader reader,
        CancellationToken cancellationToken)
    {
        var folder = Path.GetDirectoryName(_path)!;

        try
        {
            Directory.CreateDirectory(folder);
            using var oldFile = LockOldFile(_path);
            if (oldFile is not null && !_overwrite)
            {
                throw new IOException("Another file with this name has appeared in the folder.");
            }

            using var temporaryFile = TemporaryFile.Create(folder);
            var tables = WriteWorkbook(temporaryFile.Content, reader, cancellationToken);
            if (tables.IsSuccess)
            {
                // This can take seconds, so do it while the old file is still locked and the user can still cancel.
                temporaryFile.Content.Flush(flushToDisk: true);
                cancellationToken.ThrowIfCancellationRequested();
                // Windows can't replace a file that is open, not even for the program that opened it.
                oldFile?.Dispose();
                temporaryFile.MoveTo(_path, _overwrite);
            }

            return tables;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            var hasReadAllTables = ExportedCount == _sheets.Count;
            var tableName = hasReadAllTables ? null : CurrentTable?.Name;

            return ExportDataErrors.WriteFailed(tableName, Path.GetFileName(_path), exception);
        }
    }

    /// <summary>
    /// Opens the file that the workbook will replace, or returns <see langword="null"/> if there is none. Throws an
    /// exception if the file can't be replaced. While it's open, no other program can open it and make the export fail
    /// at the very end.
    /// </summary>
    private static FileStream? LockOldFile(string path)
    {
        // This also finds a folder with the same name, which can't be opened.
        return Path.Exists(path) ? File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None) : null;
    }

    private Result<ExportedTable[]> WriteWorkbook(
        Stream stream,
        TableReader reader,
        CancellationToken cancellationToken)
    {
        using var writer = new XlsxWriter(stream);
        var tables = ExportEach(_sheets, reader, sheet => ExportTable(reader, writer, sheet), cancellationToken);
        if (tables.IsSuccess && _includeSummary)
        {
            ExcelSummaryWriter.Write(writer, _sheets, tables.Value);
        }

        return tables;
    }

    private Result<ExportedTable> ExportTable(TableReader reader, XlsxWriter writer, TableSheet sheet)
    {
        var tableWriter = new ExcelTableWriter(writer, sheet);
        var table = ReadTable(reader, sheet.TableName, MaxRowCount, tableWriter.WriteRows);
        if (!table.IsSuccess)
        {
            return table;
        }

        var hasMoreRows = HasMoreRows(reader, table.Value);
        if (!hasMoreRows.IsSuccess)
        {
            return hasMoreRows.Error;
        }

        return table.Value with
        {
            RowsTruncated = hasMoreRows.Value,
            TextTruncated = tableWriter.TextTruncated,
        };
    }

    private Result<bool> HasMoreRows(TableReader reader, ExportedTable table)
    {
        if (table.RowCount < MaxRowCount)
        {
            return false;
        }

        var rowCount = reader.CountRows(table.Name);

        return rowCount.IsSuccess ? rowCount.Value > MaxRowCount : rowCount.Error;
    }
}
