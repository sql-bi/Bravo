using System;
using Bravo.Core.Features.ManageDates;
using Bravo.Tests.Shared;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class ModelExtensionsTests
{
    [Theory]
    [InlineData("Date", nameof(TableNameStatus.Available))]
    [InlineData("Date's", nameof(TableNameStatus.Available))]
    [InlineData("Calendar", nameof(TableNameStatus.Replaceable))]
    [InlineData("CALENDAR", nameof(TableNameStatus.Replaceable))]
    [InlineData("Sales", nameof(TableNameStatus.Taken))]
    [InlineData("sales", nameof(TableNameStatus.Taken))]
    [InlineData("", nameof(TableNameStatus.Invalid))]
    [InlineData(" ", nameof(TableNameStatus.Invalid))]
    [InlineData("Da\tte", nameof(TableNameStatus.Invalid))]
    public void CheckTableName_ReturnsStatus(string name, string status)
    {
        var model = SampleVpaxFile.CreateDatabase().Model;
        // Whoever created it.
        model.Tables.Add(new Table
        {
            Name = "Calendar",
            Partitions =
            {
                new Partition
                {
                    Source = new CalculatedPartitionSource
                    {
                        Expression = "CALENDARAUTO()",
                    },
                },
            },
        });

        Assert.Equal(Enum.Parse<TableNameStatus>(status), model.CheckTableName(name));
    }
}
