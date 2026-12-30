using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Bravo.Core;
using Bravo.Core.AnalysisServices;

namespace Bravo.Tests.Shared;

/// <summary>
/// Reads the tables of a <see cref="FakeEngineClient"/>, which answers the same queries as an engine.
/// </summary>
internal sealed partial class FakeTableReader(FakeEngineClient engineClient, CancellationToken cancellationToken)
    : TableReader(batchSize: 1000)
{
    private readonly CancellationToken _cancellationToken = cancellationToken;
    private readonly FakeEngineClient _engineClient = engineClient;

    public override IReadOnlyList<string> TableNames => [.. _engineClient.Tables.Select(table => table.TableName)];

    [GeneratedRegex(@"^EVALUATE \{COUNTROWS\('(?<table>.+)'\) \+ 0\}$")]
    private static partial Regex CountRegex { get; }

    [GeneratedRegex(@"^EVALUATE (TOPN(SKIP)?\((?<count>\d+), ((?<skip>\d+), )?)?'(?<table>.+)'\)?$")]
    private static partial Regex RowsRegex { get; }

    public override Result CheckForChanges(IEnumerable<string> tableNames)
    {
        _engineClient.OnRefreshCheck?.Invoke();

        return tableNames.FirstOrDefault(name => name == _engineClient.RefreshedTable) is { } tableName
            ? AnalysisServicesErrors.DataChanged(tableName)
            : Result.Success;
    }

    protected override IDataReader ExecuteReader(string query)
    {
        _engineClient.AddQuery(query);

        return CountRegex.Match(query) is { Success: true } match ? CountRows(match) : ReadRows(RowsRegex.Match(query));
    }

    protected override bool HasTable(string tableName)
    {
        return TableNames.Contains(tableName);
    }

    protected override bool SupportsBatches(string tableName)
    {
        return !_engineClient.DirectQueryTables.Contains(tableName);
    }

    private DataTableReader CountRows(Match query)
    {
        if (_engineClient.RowCountFailure is not null)
        {
            throw _engineClient.RowCountFailure;
        }

        using var result = new DataTable();
        result.Columns.Add("[Value]", typeof(long));
        result.Rows.Add(FindTable(query).Rows.Count);

        return result.CreateDataReader();
    }

    private IDataReader ReadRows(Match query)
    {
        var table = FindTable(query);
        var skipCount = query.Groups["skip"] is { Success: true } skip ? int.Parse(skip.ValueSpan) : 0;
        var rowCount = query.Groups["count"] is { Success: true } count ? long.Parse(count.ValueSpan) : long.MaxValue;
        using var result = table.Clone();
        foreach (var row in table.Rows.Cast<DataRow>().Skip(skipCount).Take((int)Math.Min(rowCount, int.MaxValue)))
        {
            result.ImportRow(row);
        }

        return RowReader.Create(
            result.CreateDataReader(),
            onDispose: () => _engineClient.CompleteQuery(table.TableName, _cancellationToken));
    }

    private DataTable FindTable(Match query)
    {
        var name = query.Groups["table"].Value.Replace("''", "'");

        return _engineClient.Tables.Single(table => table.TableName == name);
    }

    /// <summary>
    /// Adds an action to a reader, which runs when the caller has read all the rows and disposes it.
    /// </summary>
    private class RowReader : DispatchProxy
    {
        private Action _onDispose = null!;
        private IDataReader _reader = null!;

        public static IDataReader Create(IDataReader reader, Action onDispose)
        {
            var proxy = Create<IDataReader, RowReader>();
            var rowReader = (RowReader)proxy;
            rowReader._onDispose = onDispose;
            rowReader._reader = reader;

            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var result = targetMethod!.Invoke(_reader, args);
            if (targetMethod.Name == nameof(IDisposable.Dispose))
            {
                _onDispose();
            }

            return result;
        }
    }
}
