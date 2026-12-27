using Bravo.Core.DataModel;
using Xunit;

namespace Bravo.Core.Tests.DataModel;

public sealed class DaxExpressionTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("\n", "")]
    [InlineData("\r\n", "")]
    [InlineData("A", "A")]
    [InlineData("\nA", "A")]
    [InlineData("\r\nA", "A")]
    [InlineData("A\n", "A")]
    [InlineData("A ", "A")]
    [InlineData("A \n", "A")]
    [InlineData("\nA \r\n", "A")]
    [InlineData("IF (\r\n    A,\r\n    B\r\n)", "IF (\n    A,\n    B\n)")]
    public void Normalize_RemovesDifferencesThatUserDoesNotSee(string? expression, string expected)
    {
        Assert.Equal(expected, DaxExpression.Normalize(expression));
    }

    [Theory]
    [InlineData("\n\nA")]
    [InlineData("\n\n")]
    [InlineData(" A")]
    [InlineData("A\n\n")]
    [InlineData("A  ")]
    [InlineData("A\r")]
    [InlineData("\tA\t")]
    [InlineData("A  +  B")]
    public void Normalize_KeepsOtherDifferences(string expression)
    {
        Assert.Equal(expression, DaxExpression.Normalize(expression));
    }

    [Theory]
    [InlineData("\nA", true)]
    [InlineData("\n", true)]
    [InlineData("\n\nA", false)]
    [InlineData("A\nB", false)]
    [InlineData(" \nA", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void StartsOnNewLine_ReturnsWhetherExpressionBeginsWithOneLineBreak(string? expression, bool expected)
    {
        Assert.Equal(expected, DaxExpression.StartsOnNewLine(expression));
    }
}
