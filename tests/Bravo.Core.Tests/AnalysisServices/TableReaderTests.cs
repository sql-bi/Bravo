using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using Bravo.Tests.Shared;
using Microsoft.AnalysisServices;
using Xunit;

namespace Bravo.Core.Tests.AnalysisServices;

/// <summary>
/// Tests what all the readers have in common, with a batch size of 1,000 rows.
/// </summary>
public sealed class TableReaderTests
{
    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly List<decimal> _numbers = [];
    private readonly FakeTableReader _reader;

    public TableReaderTests()
    {
        _reader = new FakeTableReader(_engineClient, CancellationToken.None);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(999, 1)]
    // Only another query can tell that there are no more rows.
    [InlineData(1000, 2)]
    [InlineData(2500, 3)]
    public void ReadTable_ReadsEachRowOnce(int rowCount, int queryCount)
    {
        _engineClient.Tables = [SampleTable.Create("Sales", rowCount)];

        var result = _reader.ReadTable("Sales", maxRowCount: null, ReadNumbers);

        Assert.True(result.IsSuccess);
        Assert.Equal(Enumerable.Range(1, rowCount).Select(number => (decimal)number), _numbers);
        Assert.Equal(queryCount, _engineClient.Queries.Count);
        Assert.Equal("EVALUATE TOPNSKIP(1000, 0, 'Sales')", _engineClient.Queries[0]);
    }

    [Theory]
    [InlineData(1500, "EVALUATE TOPNSKIP(1000, 0, 'Sales')", "EVALUATE TOPNSKIP(500, 1000, 'Sales')")]
    [InlineData(1000, "EVALUATE TOPNSKIP(1000, 0, 'Sales')")]
    public void ReadTable_StopsAtMaximum(int maxRowCount, params string[] queries)
    {
        _engineClient.Tables = [SampleTable.Create("Sales", rowCount: 2500)];

        var result = _reader.ReadTable("Sales", maxRowCount, ReadNumbers);

        Assert.True(result.IsSuccess);
        Assert.Equal(maxRowCount, _numbers.Count);
        Assert.Equal(queries, _engineClient.Queries);
    }

    [Theory]
    [InlineData(null, "EVALUATE 'It''s odd'")]
    [InlineData(1500L, "EVALUATE TOPN(1500, 'It''s odd')")]
    public void ReadTable_UsesOneQueryWithoutBatches(long? maxRowCount, string query)
    {
        _engineClient.Tables = [SampleTable.Create("It's odd", rowCount: 2500)];
        _engineClient.DirectQueryTables = ["It's odd"];

        var result = _reader.ReadTable("It's odd", maxRowCount, ReadNumbers);

        Assert.True(result.IsSuccess);
        Assert.Equal(maxRowCount ?? 2500, _numbers.Count);
        Assert.Equal([query], _engineClient.Queries);
    }

    [Theory]
    [InlineData(999, true)]
    [InlineData(1000, false)]
    public void ReadTable_ReturnsErrorIfDataChangesBetweenBatches(int rowCount, bool isSuccess)
    {
        _engineClient.Tables = [SampleTable.Create("Sales", rowCount)];
        _engineClient.RefreshedTable = "Sales";

        var result = _reader.ReadTable("Sales", maxRowCount: null, ReadNumbers);

        Assert.Equal(isSuccess, result.IsSuccess);
        Assert.Equal(isSuccess ? null : "analysis-services/data-changed", result.Error?.Code);
    }

    [Fact]
    public void ReadTable_ReturnsErrorIfColumnIsDeletedBetweenBatches()
    {
        _engineClient.Tables = [SampleTable.Create("Sales", rowCount: 1500)];

        var result = _reader.ReadTable("Sales", maxRowCount: null, batch =>
        {
            var rowCount = ReadNumbers(batch);
            _engineClient.Tables[0].Columns.RemoveAt(1);

            return rowCount;
        });

        Assert.Equal("analysis-services/data-changed", result.Error?.Code);
        Assert.Equal("Table: Sales", result.Error?.Detail);
        Assert.Equal(1000, _numbers.Count);
    }

    [Fact]
    public void ReadTable_ReturnsErrorOfEngine()
    {
        _engineClient.QueryFailures = new Dictionary<string, Exception>
        {
            ["Sales"] = new AmoException("The source doesn't answer."),
        };

        var result = _reader.ReadTable("Sales", maxRowCount: null, ReadNumbers);

        Assert.Equal("analysis-services/query-failed", result.Error?.Code);
        Assert.Equal("Table: Sales\nThe source doesn't answer.", result.Error?.Detail);
    }

    private int ReadNumbers(IDataReader reader)
    {
        var rowCount = 0;
        while (reader.Read())
        {
            _numbers.Add(reader.GetDecimal(0));
            rowCount++;
        }

        return rowCount;
    }
}
