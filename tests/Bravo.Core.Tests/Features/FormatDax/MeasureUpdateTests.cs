using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Core.Features.FormatDax;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Core.Tests.Features.FormatDax;

public sealed class MeasureUpdateTests
{
    private static readonly FormattedMeasure s_averageAmount =
        new("Sales", "Average Amount", "AVERAGE ( Sales[Amount] )", "AVERAGE ( Sales[Amount] )");
    private static readonly FormattedMeasure s_totalAmount =
        new("Sales", "Total Amount", "SUM(Sales[Amount])", "SUM ( Sales[Amount] )");

    private readonly Model _model = SampleVpaxFile.CreateDatabase().Model;

    private MeasureCollection Measures => _model.Tables["Sales"].Measures;

    [Fact]
    public void Apply_ChangesOnlyExpressionsOfGivenMeasures()
    {
        Measures["Total Amount"].FormatString = "#,0";
        var others = Measures.Where(measure => measure.Name != "Total Amount").ToList();
        var otherExpressions = others.Select(measure => measure.Expression).ToList();

        var result = new MeasureUpdate([s_totalAmount], LineBreakStyle.SameLine).Apply(_model);

        Assert.Equal("Total Amount", Assert.Single(result.Value).Name);
        Assert.Equal("SUM ( Sales[Amount] )", Measures["Total Amount"].Expression);
        Assert.Equal("#,0", Measures["Total Amount"].FormatString);
        Assert.Equal(otherExpressions, others.Select(measure => measure.Expression));
    }

    [Theory]
    [InlineData(nameof(LineBreakStyle.SameLine), 3, "SUM ( Sales[Amount] )")]
    [InlineData(nameof(LineBreakStyle.NewLine), 0, "\nSUM ( Sales[Amount] )")]
    [InlineData(nameof(LineBreakStyle.Auto), 1, "SUM ( Sales[Amount] )")]
    [InlineData(nameof(LineBreakStyle.Auto), 2, "\nSUM ( Sales[Amount] )")]
    public void Apply_StartsExpressionWhereStyleSays(string style, int measuresOnNewLine, string expression)
    {
        foreach (var measure in Measures.Take(measuresOnNewLine))
        {
            measure.Expression = "\n" + measure.Expression;
        }

        var result = new MeasureUpdate([s_totalAmount], Enum.Parse<LineBreakStyle>(style)).Apply(_model);

        Assert.True(result.IsSuccess);
        Assert.Equal(expression, Measures["Total Amount"].Expression);
    }

    [Fact]
    public void Apply_IgnoresDifferencesThatUserDoesNotSee()
    {
        Measures["Total Amount"].Expression = "\nSUM(Sales[Amount])\n";

        var result = new MeasureUpdate([s_totalAmount], LineBreakStyle.SameLine).Apply(_model);

        Assert.True(result.IsSuccess);
        Assert.Equal("SUM ( Sales[Amount] )", Measures["Total Amount"].Expression);
    }

    [Fact]
    public void Apply_RemovesDifferencesThatUserDoesNotSee()
    {
        Measures["Average Amount"].Expression = "AVERAGE ( Sales[Amount] )\n";

        var result = new MeasureUpdate([s_averageAmount], LineBreakStyle.SameLine).Apply(_model);

        Assert.True(result.IsSuccess);
        Assert.Equal("AVERAGE ( Sales[Amount] )", Measures["Average Amount"].Expression);
    }

    [Fact]
    public void Apply_GivesLineBreakToMeasureWithoutExpression()
    {
        Measures["Total Amount"].Expression = "";
        var emptyMeasure = s_totalAmount with
        {
            Expression = "",
            FormattedExpression = "",
        };

        var result = new MeasureUpdate([emptyMeasure], LineBreakStyle.NewLine).Apply(_model);

        Assert.True(result.IsSuccess);
        Assert.Equal("\n", Measures["Total Amount"].Expression);
    }

    [Theory]
    [InlineData("change")]
    [InlineData("rename")]
    [InlineData("delete")]
    [InlineData("move")]
    public void Apply_ChangesNothingIfOneMeasureIsNotAsUserSawIt(string change)
    {
        var averageAmount = Measures["Average Amount"];
        switch (change)
        {
            case "change":
                averageAmount.Expression = "AVERAGE ( Sales[Amount] ) + 1";
                break;
            case "rename":
                averageAmount.Name = "Average";
                break;
            case "delete":
                Measures.Remove(averageAmount);
                break;
            case "move":
                Measures.Remove(averageAmount);
                _model.Tables.Add(new Table
                {
                    Name = "Budget",
                    Measures =
                    {
                        averageAmount.Clone(),
                    },
                });
                break;
        }

        var result = new MeasureUpdate([s_totalAmount, s_averageAmount], LineBreakStyle.NewLine).Apply(_model);

        Assert.Equal("format-dax/measures-changed", result.Error?.Code);
        Assert.Equal("'Sales'[Average Amount]", result.Error?.Detail);
        Assert.Equal("SUM(Sales[Amount])", Measures["Total Amount"].Expression);
    }

    [Fact]
    public void Apply_NamesEveryMeasureThatChanged()
    {
        Measures.Clear();

        var result = new MeasureUpdate([s_totalAmount, s_averageAmount], LineBreakStyle.NewLine).Apply(_model);

        Assert.Equal("'Sales'[Total Amount], 'Sales'[Average Amount]", result.Error?.Detail);
    }

    [Fact]
    public async Task NewError_IsSetOnlyIfMeasureWorkedBefore()
    {
        var engineClient = new FakeDesktopEngineClient
        {
            UpdateErrors = new Dictionary<string, string>
            {
                ["Total Amount"] = "Column 'Amount' cannot be found.",
            },
        };

        var firstErrors = await UpdateAsync(engineClient);
        var secondErrors = await UpdateAsync(engineClient);

        Assert.Equal(["Column 'Amount' cannot be found.", null], firstErrors);
        Assert.Equal([null, null], secondErrors);
    }

    /// <summary>
    /// Updates two measures without changing them, and returns their new errors.
    /// </summary>
    private static async Task<IEnumerable<string?>> UpdateAsync(FakeDesktopEngineClient engineClient)
    {
        var update = new MeasureUpdate(
            [s_totalAmount with { FormattedExpression = s_totalAmount.Expression }, s_averageAmount],
            LineBreakStyle.SameLine);
        var instance = new DesktopInstance(100, 1000, 50000, "Sales");

        var result = await engineClient.UpdateModelAsync(
            instance,
            update.Apply,
            TestContext.Current.CancellationToken);

        return result.Value.Select(measure => measure.NewError);
    }
}
